using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Vdiff.Core.Model;

namespace Vdiff.Core.Extraction.CSharp;

/// <summary>
/// The Roslyn extractor behind the seam (R-06). It reads each side's <c>.csproj</c> files as XML data, takes the
/// compile items of every project a changed <c>.cs</c> file belongs to, and parses them in process: no MSBuild,
/// no analyzers and no source generators, so nothing from the analysed repository runs (D14, T-04-17). Every
/// touched project is extracted whole, not only its changed files (D-01). The mode is decided per project from both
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

    /// <summary>A file read and parsed; <c>Walked</c> is null when the walk gave up on hostile nesting.</summary>
    sealed record ParsedFile(string Path, SyntaxTree Tree, int ErrorNodes, IReadOnlyList<CSharpSyntaxModel.WalkedType>? Walked);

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
        // No changed C# file on either side: nothing is touched, so no project file is read (a C++-only run).
        if (baseSide.Paths.Count == 0 && headSide.Paths.Count == 0)
        {
            ExtractorOutput none = new([], [], [], [], ExtractorName, []);
            return (none, none);
        }

        var baseProjects = Evaluate(baseSide);
        var headProjects = Evaluate(headSide);

        // A project is touched when a changed file is in its compile items on either side; both sides then
        // extract all of it, so an unchanged type reads as unchanged (D-01).
        var touched = baseProjects.Keys.Concat(headProjects.Keys)
            .Distinct(StringComparer.Ordinal)
            .Where(p => IsTouched(baseProjects, baseSide, p) || IsTouched(headProjects, headSide, p))
            .Order(StringComparer.Ordinal)
            .ToList();

        // The one decision point: from both sides, before any file is parsed (Pitfall 12).
        var modes = DecideModes(touched, baseProjects, headProjects);

        // One metadata reference per assembly file for the whole run: a pack's files are opened once, not per project.
        var references = new Dictionary<string, MetadataReference>(StringComparer.Ordinal);
        return (
            ExtractSide(baseSide, baseProjects, touched, modes, m => m.BaseReferences, references),
            ExtractSide(headSide, headProjects, touched, modes, m => m.HeadReferences, references));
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

    /// <summary>Every <c>.csproj</c> of the side's exported tree, evaluated, by project path.</summary>
    static Dictionary<string, CsprojResult> Evaluate(ExtractionSide side)
    {
        var exported = side.Export.Written.Keys.ToList();
        var projects = new Dictionary<string, CsprojResult>(StringComparer.Ordinal);
        foreach (var path in exported
                     .Where(p => p.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
                     .Order(StringComparer.Ordinal))
        {
            side.Budget.Hard.ThrowIfCancellationRequested();
            projects[path] = CsprojEvaluator.Evaluate(side.TreeRoot, path, exported);
        }

        return projects;
    }

    static bool IsTouched(IReadOnlyDictionary<string, CsprojResult> projects, ExtractionSide side, string project) =>
        projects.TryGetValue(project, out var result) && side.Paths.Any(p => result.CompileItems.Contains(p, StringComparer.Ordinal));

    static ExtractorOutput ExtractSide(
        ExtractionSide side,
        IReadOnlyDictionary<string, CsprojResult> projects,
        IReadOnlyList<string> touched,
        IReadOnlyDictionary<string, ProjectMode> modes,
        Func<ProjectMode, IReadOnlyList<string>> referencesOf,
        Dictionary<string, MetadataReference> references)
    {
        var files = new List<ExtractedFile>();
        var types = new List<ExtractedType>();

        // A file in the compile items of two touched projects is output once, under the ordinally first project.
        var owned = new HashSet<string>(StringComparer.Ordinal);
        foreach (var project in touched.Where(projects.ContainsKey))
        {
            var result = projects[project];
            var mode = modes[project];
            var options = ParseOptions(result.Defines);
            var parsed = result.CompileItems.Where(owned.Add).Select(path => Parse(side, path, options)).ToList();

            var projectTypes = new List<ExtractedType>();
            if (mode.Mode == Modes.Semantic)
            {
                AddSemantic(side, parsed, referencesOf(mode), references, files, projectTypes);
            }
            else
            {
                AddSyntaxOnly(parsed, mode, files, projectTypes);
            }

            types.AddRange(CSharpSyntaxModel.Finish(projectTypes));
        }

        // A changed file no project holds is still extracted, alone, and labelled: it is never dropped silently.
        var noProject = new List<ExtractedType>();
        var noProjectOptions = ParseOptions(CsprojEvaluator.NoProjectDefines);
        AddSyntaxOnly(
            [.. side.Paths.Where(owned.Add).Select(path => Parse(side, path, noProjectOptions))],
            ProjectMode.SyntaxOnly(ReasonNoProject),
            files,
            noProject);

        types.AddRange(CSharpSyntaxModel.Finish(noProject));

        return new ExtractorOutput(files, types, [], [], ExtractorName, []);
    }

    static CSharpParseOptions ParseOptions(IReadOnlyList<string> defines) =>
        new(LanguageVersion.Latest, DocumentationMode.None, SourceCodeKind.Regular, defines);

    static ParsedFile Parse(ExtractionSide side, string path, CSharpParseOptions options)
    {
        var token = side.Budget.Hard;
        token.ThrowIfCancellationRequested();
        var bytes = File.ReadAllBytes(Path.Combine(side.TreeRoot, path.Replace('/', Path.DirectorySeparatorChar)));
        var offsets = Utf8Offsets.Build(bytes);

        // The text is the one the offset table was built with, so a tree position is a table position.
        var tree = CSharpSyntaxTree.ParseText(SourceText.From(offsets.Text), options, path, token);
        var errorNodes = tree.GetDiagnostics(token).Count(d => d.Severity == DiagnosticSeverity.Error);
        try
        {
            return new ParsedFile(path, tree, errorNodes, CSharpSyntaxModel.WalkDeclarations(tree, path, offsets));
        }
        catch (InsufficientExecutionStackException)
        {
            // Nesting too deep to walk: the file reads as partial rather than the run failing (R-07).
            return new ParsedFile(path, tree, errorNodes + 1, null);
        }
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
    /// the project's mode does not change for it.
    /// </summary>
    static void AddSemantic(
        ExtractionSide side,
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

        var compilation = CSharpCompilation.Create(
            "vdiff-project",
            parsed.Where(f => f.Walked is not null).Select(f => f.Tree),
            metadata,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, concurrentBuild: false));
        var modelledIds = parsed
            .SelectMany(f => f.Walked ?? [])
            .Select(w => CSharpSemantics.WalkedId(w.Type))
            .ToHashSet(StringComparer.Ordinal);

        foreach (var file in parsed)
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
