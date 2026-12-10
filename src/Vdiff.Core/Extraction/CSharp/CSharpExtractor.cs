using System.Globalization;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Vdiff.Core.Config;
using Vdiff.Core.Model;
using Vdiff.Core.Scope;

namespace Vdiff.Core.Extraction.CSharp;

/// <summary>
/// The Roslyn extractor behind the seam (R-06). It reads each side's <c>.csproj</c> files as XML data, takes the
/// compile items of every touched project, and parses them in process: no MSBuild, no analyzers and no source
/// generators, so nothing from the analysed repository runs (D14, T-04-17). A project is touched when a changed
/// <c>.cs</c> file is in its compile items, its <c>.csproj</c> changed, or the <c>Directory.Build.props</c> it imports
/// changed; every touched project is extracted whole, not only its changed files (D-01). A changed <c>.cs</c> file no
/// project holds is extracted alone as <c>no-project</c>. Files the scope rules or a generated-code marker exclude
/// stay in their project's compilation but give no file, type or member (research Pitfall 9), and a file in two
/// touched projects is output once, under the first by path, and compiled in both. The mode is decided per project from both
/// sides before any file is parsed (research Pitfall 12), so a project can never read as resolved on one side and
/// unresolved on the other. A project whose target framework's reference pack is in the local cache on both sides
/// is compiled in process against the pack's assemblies as metadata references only, with no analyzers, source
/// generators or emit (T-04-34), and is <c>semantic</c>: that adds each base's resolved id and the unresolved-symbol
/// count and changes no id, key or signature, which still come from the syntax walker.
/// </summary>
public sealed class CSharpExtractor : IExtractor
{
    public const string ExtractorName = "roslyn";

    /// <summary>The project's references could not be obtained: its target framework's reference pack is not in the cache.</summary>
    public const string ReasonReferencePackUnavailable = "reference-pack-unavailable";

    /// <summary>The project's target framework has no row in the reference-pack pin table.</summary>
    public const string ReasonUnsupportedTargetFramework = "unsupported-target-framework";

    /// <summary>The project file names an SDK other than <c>Microsoft.NET.Sdk</c>.</summary>
    public const string ReasonUnsupportedSdk = "unsupported-sdk";

    /// <summary>The project file is one the minimal reader does not handle.</summary>
    public const string ReasonUnsupportedProject = "unsupported-project";

    /// <summary>An item of a project file that the evaluator does not handle, or one that leaves the exported tree.</summary>
    public const string ReasonUnsupportedItem = "unsupported-item";

    /// <summary>An <c>Import</c> in a project or props file.</summary>
    public const string ReasonUnsupportedImport = "unsupported-import";

    /// <summary>A <c>Target</c> or <c>UsingTask</c> in a project or props file.</summary>
    public const string ReasonUnsupportedTarget = "unsupported-target";

    /// <summary>A <c>Condition</c> outside the subset, or one over a property the evaluator does not know.</summary>
    public const string ReasonUnsupportedCondition = "unsupported-condition";

    /// <summary>A property the evaluator needs whose value it cannot evaluate, or an unknown one in an item path.</summary>
    public const string ReasonUnsupportedProperty = "unsupported-property";

    /// <summary>A project or props file, or a count of its items, over a cap (T-04-23).</summary>
    public const string ReasonProjectTooLarge = "project-too-large";

    /// <summary>A changed <c>.cs</c> file that no project's compile items hold.</summary>
    public const string ReasonNoProject = "no-project";

    const string PackageName = "Microsoft.CodeAnalysis.CSharp";

    /// <summary>
    /// A mode and its reason, as decided for one project on both sides. A <c>semantic</c> project carries the
    /// reference assemblies each side compiles against (empty for a side the project is not on).
    /// </summary>
    internal sealed record ProjectMode(string Mode, string? Reason, IReadOnlyList<string> BaseReferences, IReadOnlyList<string> HeadReferences)
    {
        internal static ProjectMode SyntaxOnly(string reason) => new(Modes.SyntaxOnly, reason, [], []);
    }

    /// <summary>
    /// A file read and parsed; <c>Walked</c> is null when the walk gave up on hostile nesting. <c>Emit</c> is false for
    /// a file that only feeds its project's compilation. <c>Suppressed</c> is the part of that which is about the file
    /// itself (a scope rule or a generated-code marker excludes it); a file an earlier project already outputs is not
    /// suppressed, so its types still count as modelled for this project's base resolution.
    /// </summary>
    sealed record ParsedFile(string Path, SyntaxTree Tree, int ErrorNodes, IReadOnlyList<CSharpSyntaxModel.WalkedType>? Walked, bool Emit, bool Suppressed);

    readonly ReferencePacks _packs;

    public CSharpExtractor(ReferencePacks packs)
    {
        _packs = packs;
    }

    public string Name => ExtractorName;

    public IReadOnlyCollection<string> Extensions { get; } = [".cs"];

    public ExtractorRun Run { get; } = new(ExtractorName, [new ToolVersion(PackageName, RoslynVersion())]);

    static string RoslynVersion()
    {
        var assembly = typeof(CSharpSyntaxTree).Assembly;
        return assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString()
            ?? "";
    }

    public (ExtractorOutput Base, ExtractorOutput Head) Extract(ExtractionSide baseSide, ExtractionSide headSide)
    {
        // The project files and the props files that differ between the two trees: the pipeline hands over only
        // changed .cs paths, so a project or props change is read off the exports (a path on one side only, or other bytes).
        var changedInputs = ChangedProjectInputs(baseSide, headSide);

        // Nothing changed that C# reads: no project file is evaluated (a C++-only run reads no project).
        if (baseSide.Paths.Count == 0 && headSide.Paths.Count == 0 && changedInputs.Count == 0)
        {
            ExtractorOutput none = new([], [], [], [], ExtractorName, []);
            return (none, none);
        }

        var baseProjects = Evaluate(baseSide);
        var headProjects = Evaluate(headSide);

        // A project is touched when a changed file is in its compile items, or its project file or an imported props
        // file changed, on either side; both sides then extract all of it, so an unchanged type reads as unchanged (D-01).
        var baseChanged = baseSide.Paths.ToHashSet(StringComparer.Ordinal);
        var headChanged = headSide.Paths.ToHashSet(StringComparer.Ordinal);
        var touched = baseProjects.Projects.Keys.Concat(headProjects.Projects.Keys)
            .Distinct(StringComparer.Ordinal)
            .Where(p => IsTouched(baseProjects, baseChanged, changedInputs, p) || IsTouched(headProjects, headChanged, changedInputs, p))
            .Order(StringComparer.Ordinal)
            .ToList();

        // The one decision point: from both sides, before any file is parsed (Pitfall 12).
        var modes = DecideModes(touched, baseProjects.Projects, headProjects.Projects);

        // One metadata reference per assembly file for the whole run: a pack's files are opened once, not per project.
        var references = new Dictionary<string, MetadataReference>(StringComparer.Ordinal);
        var (baseOutput, baseSkipped) = ExtractSide(baseSide, baseProjects, touched, modes, m => m.BaseReferences, references);
        var (headOutput, headSkipped) = ExtractSide(headSide, headProjects, touched, modes, m => m.HeadReferences, references);

        // Fixed text, counts only: the same lines on both sides, which the pipeline de-duplicates.
        var notes = new List<string>();
        if (baseProjects.Capped || headProjects.Capped)
        {
            notes.Add(ProjectCapNote);
        }

        var skipped = baseSkipped.Union(headSkipped, StringComparer.Ordinal).Count();
        if (skipped > 0)
        {
            notes.Add(string.Create(CultureInfo.InvariantCulture, $"vdiff: {skipped} changed C# file(s) in test projects skipped (tests rule)\n"));
        }

        return (baseOutput with { Notes = notes }, headOutput with { Notes = notes });
    }

    static readonly string ProjectCapNote =
        $"vdiff: only the first {CsprojEvaluator.MaxProjects.ToString(CultureInfo.InvariantCulture)} C# project files of a tree were read\n";

    static bool IsProjectInput(string path)
    {
        var name = path[(path.LastIndexOf('/') + 1)..];
        return name.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Directory.Build.props", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Every project file and <c>Directory.Build.props</c> that exists on one side only or reads differently on the two.</summary>
    static HashSet<string> ChangedProjectInputs(ExtractionSide baseSide, ExtractionSide headSide)
    {
        var changed = new HashSet<string>(StringComparer.Ordinal);
        var candidates = baseSide.Export.Written.Keys.Concat(headSide.Export.Written.Keys)
            .Where(IsProjectInput)
            .Distinct(StringComparer.Ordinal);
        foreach (var path in candidates)
        {
            baseSide.Budget.Hard.ThrowIfCancellationRequested();
            var inBase = baseSide.Export.Written.TryGetValue(path, out var baseSize);
            var inHead = headSide.Export.Written.TryGetValue(path, out var headSize);
            if (inBase != inHead || (inBase && (baseSize != headSize || !SameBytes(baseSide.TreeRoot, headSide.TreeRoot, path))))
            {
                changed.Add(path);
            }
        }

        return changed;
    }

    static bool SameBytes(string baseRoot, string headRoot, string path)
    {
        var relative = path.Replace('/', Path.DirectorySeparatorChar);
        try
        {
            return File.ReadAllBytes(Path.Combine(baseRoot, relative)).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(headRoot, relative)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// The mode of each touched project, decided once from both sides. A project the evaluator declined on
    /// either side gets that reason on both (the ordinally first when the sides differ). Otherwise it is
    /// <c>semantic</c> only when its target framework's reference pack is in the cache for every side it is on;
    /// else it is <c>syntax-only</c> on both sides with the failing side's reason, head's when both fail
    /// (<see cref="ReasonUnsupportedTargetFramework"/> or <see cref="ReasonReferencePackUnavailable"/>).
    /// </summary>
    internal Dictionary<string, ProjectMode> DecideModes(
        IReadOnlyList<string> touched,
        IReadOnlyDictionary<string, CsprojResult> baseProjects,
        IReadOnlyDictionary<string, CsprojResult> headProjects)
    {
        var modes = new Dictionary<string, ProjectMode>(StringComparer.Ordinal);
        foreach (var project in touched)
        {
            var baseResult = baseProjects.GetValueOrDefault(project);
            var headResult = headProjects.GetValueOrDefault(project);
            var refusal = new[] { baseResult?.FallbackReason, headResult?.FallbackReason }
                .OfType<string>()
                .Order(StringComparer.Ordinal)
                .FirstOrDefault();
            if (refusal is not null)
            {
                modes[project] = ProjectMode.SyntaxOnly(refusal);
                continue;
            }

            var (baseReferences, baseReason) = References(baseResult);
            var (headReferences, headReason) = References(headResult);
            var reason = headReason ?? baseReason;
            modes[project] = reason is null
                ? new ProjectMode(Modes.Semantic, null, baseReferences, headReferences)
                : ProjectMode.SyntaxOnly(reason);
        }

        return modes;
    }

    /// <summary>The reference assemblies for one side's project, or why there are none. A side without the project needs none.</summary>
    (IReadOnlyList<string> Dlls, string? Reason) References(CsprojResult? project)
    {
        if (project is null)
        {
            return ([], null);
        }

        return _packs.TryGetReferences(project.TargetFramework ?? "", out var dlls, out var reason) ? (dlls, null) : ([], reason);
    }

    /// <summary>
    /// What one side's evaluation found: <paramref name="Projects"/> by project path (a project the tests rule skips
    /// is not among them), <paramref name="TestItems"/> the compile items of the skipped test projects, and
    /// <paramref name="Capped"/> whether the project count passed <see cref="CsprojEvaluator.MaxProjects"/>.
    /// </summary>
    sealed record SideProjects(Dictionary<string, CsprojResult> Projects, HashSet<string> TestItems, bool Capped);

    /// <summary>
    /// The side's candidate projects, evaluated: the exported <c>.csproj</c> files that match
    /// <c>csharp.projects</c> (all when it is empty), in path order, at most <see cref="CsprojEvaluator.MaxProjects"/>.
    /// A project whose name or folder matches the tests rule keeps only its compile items, so a changed file of it is
    /// not read as a project-less one, and is not otherwise extracted.
    /// </summary>
    static SideProjects Evaluate(ExtractionSide side)
    {
        var exported = side.Export.Written.Keys.ToList();
        var index = new PathIndex(exported);
        var restriction = side.Config.CsharpProjects.Count > 0 ? new ScopeFilter(side.Config.CsharpProjects, [".csproj"]) : null;
        var candidates = exported
            .Where(p => p.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) && (restriction?.IsInScope(p) ?? true))
            .Order(StringComparer.Ordinal)
            .ToList();

        var projects = new Dictionary<string, CsprojResult>(StringComparer.Ordinal);
        var testItems = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in candidates.Take(CsprojEvaluator.MaxProjects))
        {
            side.Budget.Hard.ThrowIfCancellationRequested();
            var result = CsprojEvaluator.Evaluate(side.TreeRoot, path, index);
            if (IsTestProject(side, path))
            {
                testItems.UnionWith(result.CompileItems);
            }
            else
            {
                projects[path] = result;
            }
        }

        return new SideProjects(projects, testItems, candidates.Count > CsprojEvaluator.MaxProjects);
    }

    static readonly DefaultExclusionSet TestsRuleOnly = new(true, false, false, false, false);

    /// <summary>
    /// Whether the tests rule excludes the project as a whole: it is on and the rule's own test-folder spelling
    /// matches a folder of the project's path or the project's name, read as a folder of its own. The rule's
    /// spelling stays in <see cref="DefaultExclusions"/>; the probe path is only how a name is put to it.
    /// </summary>
    static bool IsTestProject(ExtractionSide side, string projectPath)
    {
        if (!side.Config.DefaultExclusions.Tests)
        {
            return false;
        }

        var slash = projectPath.LastIndexOf('/');
        var name = Path.GetFileNameWithoutExtension(projectPath);
        var probe = projectPath[..(slash + 1)] + name + "/" + name + ".cs";
        return DefaultExclusions.Classify(probe, TestsRuleOnly, []) is not null;
    }

    static bool IsTouched(SideProjects side, IReadOnlySet<string> changedPaths, IReadOnlySet<string> changedInputs, string project)
    {
        if (!side.Projects.TryGetValue(project, out var result))
        {
            return false;
        }

        if (changedInputs.Contains(project) || result.ImportedProps.Any(changedInputs.Contains))
        {
            return true;
        }

        return result.CompileItems.Any(changedPaths.Contains);
    }

    static (ExtractorOutput Output, HashSet<string> TestSkipped) ExtractSide(
        ExtractionSide side,
        SideProjects sideProjects,
        IReadOnlyList<string> touched,
        IReadOnlyDictionary<string, ProjectMode> modes,
        Func<ProjectMode, IReadOnlyList<string>> referencesOf,
        Dictionary<string, MetadataReference> references)
    {
        var files = new List<ExtractedFile>();
        var types = new List<ExtractedType>();

        // A file in the compile items of two touched projects is output once, under the ordinally first project
        // path, but it is parsed and compiled in each project that holds it.
        var owned = new HashSet<string>(StringComparer.Ordinal);
        foreach (var project in touched.Where(sideProjects.Projects.ContainsKey))
        {
            var result = sideProjects.Projects[project];
            var mode = modes[project];
            var options = ParseOptions(result.Defines, result.LangVersion);
            var parsed = result.CompileItems.Select(path => Parse(side, path, options, firstOwner: owned.Add(path))).ToList();

            var projectTypes = new List<ExtractedType>();
            if (mode.Mode == Modes.Semantic)
            {
                AddSemantic(side, result, options, parsed, referencesOf(mode), references, files, projectTypes);
            }
            else
            {
                AddSyntaxOnly([.. parsed.Where(f => f.Emit)], mode, files, projectTypes);
            }

            types.AddRange(CSharpSyntaxModel.Finish(projectTypes));
        }

        // A changed file no touched project holds is still extracted, alone, and labelled: it is never dropped
        // silently. One that a skipped test project holds is the tests rule's, so it is counted, not extracted.
        var unowned = side.Paths.Where(p => !owned.Contains(p)).ToList();
        var testSkipped = unowned.Where(sideProjects.TestItems.Contains).ToHashSet(StringComparer.Ordinal);
        var noProject = new List<ExtractedType>();
        var noProjectOptions = ParseOptions(CsprojEvaluator.NoProjectDefines);
        AddSyntaxOnly(
            [.. unowned.Where(p => !testSkipped.Contains(p)).Select(path => Parse(side, path, noProjectOptions, firstOwner: true)).Where(f => f.Emit)],
            ProjectMode.SyntaxOnly(ReasonNoProject),
            files,
            noProject);

        types.AddRange(CSharpSyntaxModel.Finish(noProject));

        return (new ExtractorOutput(files, types, [], [], ExtractorName, []), testSkipped);
    }

    internal static CSharpParseOptions ParseOptions(IReadOnlyList<string> defines, string? langVersion = null) =>
        new(
            langVersion is not null && LanguageVersionFacts.TryParse(langVersion, out var version) ? version : LanguageVersion.Latest,
            DocumentationMode.None,
            SourceCodeKind.Regular,
            defines);

    /// <summary>The <c>Nullable</c> property as a compilation option; anything but the four values is the default, disabled.</summary>
    internal static NullableContextOptions NullableContext(string? nullable) => nullable?.ToLowerInvariant() switch
    {
        "enable" => NullableContextOptions.Enable,
        "warnings" => NullableContextOptions.Warnings,
        "annotations" => NullableContextOptions.Annotations,
        _ => NullableContextOptions.Disable,
    };

    static ParsedFile Parse(ExtractionSide side, string path, CSharpParseOptions options, bool firstOwner)
    {
        var token = side.Budget.Hard;
        token.ThrowIfCancellationRequested();
        var bytes = File.ReadAllBytes(Path.Combine(side.TreeRoot, path.Replace('/', Path.DirectorySeparatorChar)));
        var offsets = Utf8Offsets.Build(bytes);

        // The text is the one the offset table was built with, so a tree position is a table position.
        var tree = CSharpSyntaxTree.ParseText(SourceText.From(offsets.Text), options, path, token);
        var errorNodes = tree.GetDiagnostics(token).Count(d => d.Severity == DiagnosticSeverity.Error);
        var suppressed = IsSuppressed(side, path, tree, token);
        var emit = firstOwner && !suppressed;
        try
        {
            return new ParsedFile(path, tree, errorNodes, CSharpSyntaxModel.WalkDeclarations(tree, path, offsets), emit, suppressed);
        }
        catch (InsufficientExecutionStackException)
        {
            // Nesting too deep to walk: the file reads as partial rather than the run failing (R-07).
            return new ParsedFile(path, tree, errorNodes + 1, null, emit, suppressed);
        }
    }

    /// <summary>
    /// Whether a file's output is suppressed (R-03, research Pitfall 9): a scope rule excludes its path (the scope's
    /// own decision, so the rules and the <c>exclude</c> globs live in one place), or, with the <c>generated</c> rule
    /// on, a comment before its first token holds <c>&lt;auto-generated</c> or <c>&lt;autogenerated</c>. Such a file is
    /// still compiled with its project.
    /// </summary>
    static bool IsSuppressed(ExtractionSide side, string path, SyntaxTree tree, CancellationToken token)
    {
        if (side.Scope.Decide(path).Rule is not null)
        {
            return true;
        }

        if (!side.Config.DefaultExclusions.Generated)
        {
            return false;
        }

        foreach (var trivia in tree.GetRoot(token).GetFirstToken(includeZeroWidth: true).LeadingTrivia)
        {
            if (trivia.Kind() is SyntaxKind.SingleLineCommentTrivia or SyntaxKind.MultiLineCommentTrivia
                && (trivia.ToString().Contains("<auto-generated", StringComparison.OrdinalIgnoreCase)
                    || trivia.ToString().Contains("<autogenerated", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }

    static void AddSyntaxOnly(IReadOnlyList<ParsedFile> parsed, ProjectMode mode, List<ExtractedFile> files, List<ExtractedType> types)
    {
        foreach (var file in parsed)
        {
            types.AddRange(file.Walked?.Select(w => w.Type) ?? []);
            files.Add(new ExtractedFile(file.Path, Languages.CSharp, mode.Mode, mode.Reason, file.ErrorNodes, null));
        }
    }

    /// <summary>
    /// The semantic branch: one metadata-only compilation of the project's parsed trees (no analyzers, generators or
    /// emit; every call that takes a token gets the side's hard one), then each walked type gets its bases' resolved
    /// ids and each file its unresolved-reference count. A file whose walk gave up stays out of the compilation, so
    /// the project's mode does not change for it. The SDK's generated global usings (research Pitfall 7) are one
    /// more tree in the compilation, parsed with the project's options and never walked or output.
    /// </summary>
    static void AddSemantic(
        ExtractionSide side,
        CsprojResult project,
        CSharpParseOptions options,
        IReadOnlyList<ParsedFile> parsed,
        IReadOnlyList<string> referencePaths,
        Dictionary<string, MetadataReference> references,
        List<ExtractedFile> files,
        List<ExtractedType> types)
    {
        var token = side.Budget.Hard;
        var metadata = new List<MetadataReference>(referencePaths.Count);
        foreach (var path in referencePaths)
        {
            token.ThrowIfCancellationRequested();
            if (!references.TryGetValue(path, out var reference))
            {
                reference = MetadataReference.CreateFromFile(path);
                references[path] = reference;
            }

            metadata.Add(reference);
        }

        var trees = parsed.Where(f => f.Walked is not null).Select(f => f.Tree).ToList();
        if (project.GlobalUsings.Count > 0)
        {
            var usings = string.Concat(project.GlobalUsings.Select(u => $"global using {u};\n"));
            trees.Add(CSharpSyntaxTree.ParseText(SourceText.From(usings), options, "vdiff-implicit-usings.cs", token));
        }

        var compilation = CSharpCompilation.Create(
            "vdiff-project",
            trees,
            metadata,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, concurrentBuild: false)
                .WithNullableContextOptions(NullableContext(project.Nullable)));
        var modelledIds = parsed
            .Where(f => !f.Suppressed)
            .SelectMany(f => f.Walked ?? [])
            .Select(w => CSharpSemantics.WalkedId(w.Type))
            .ToHashSet(StringComparer.Ordinal);

        foreach (var file in parsed.Where(f => f.Emit))
        {
            if (file.Walked is null)
            {
                files.Add(new ExtractedFile(file.Path, Languages.CSharp, Modes.Semantic, null, file.ErrorNodes, 0));
                continue;
            }

            var model = compilation.GetSemanticModel(file.Tree);
            types.AddRange(CSharpSemantics.ResolveBases(model, file.Walked, modelledIds, token));
            var unresolved = CSharpSemantics.CountUnresolved(model, (CompilationUnitSyntax)file.Tree.GetRoot(token), token);
            files.Add(new ExtractedFile(file.Path, Languages.CSharp, Modes.Semantic, null, file.ErrorNodes, unresolved));
        }
    }
}
