using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Vdiff.Core.Model;

namespace Vdiff.Core.Extraction.CSharp;

/// <summary>
/// The Roslyn extractor behind the seam (R-06). It reads each side's <c>.csproj</c> files as XML data, takes the
/// compile items of every project a changed <c>.cs</c> file belongs to, and parses them in process: no MSBuild,
/// no analyzers, no source generators and no compilation, so nothing from the analysed repository runs (D14,
/// T-04-17). Every touched project is extracted whole, not only its changed files (D-01). The mode is decided per
/// project from both sides before any file is parsed (research Pitfall 12), so a project can never read as
/// resolved on one side and unresolved on the other.
/// </summary>
public sealed class CSharpExtractor : IExtractor
{
    public const string ExtractorName = "roslyn";

    /// <summary>The project's references could not be obtained; every touched project has this reason until 04-15 adds the reference source.</summary>
    public const string ReasonReferencePackUnavailable = "reference-pack-unavailable";

    /// <summary>The project file names an SDK other than <c>Microsoft.NET.Sdk</c>.</summary>
    public const string ReasonUnsupportedSdk = "unsupported-sdk";

    /// <summary>The project file is one the minimal reader does not handle.</summary>
    public const string ReasonUnsupportedProject = "unsupported-project";

    /// <summary>A changed <c>.cs</c> file that no project's compile items hold.</summary>
    public const string ReasonNoProject = "no-project";

    const string PackageName = "Microsoft.CodeAnalysis.CSharp";

    /// <summary>A mode and its reason, as decided for one project on both sides.</summary>
    internal sealed record ProjectMode(string Mode, string? Reason);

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

        return (
            ExtractSide(baseSide, baseProjects, touched, modes),
            ExtractSide(headSide, headProjects, touched, modes));
    }

    /// <summary>
    /// The mode of each touched project, decided once from both sides. A project the evaluator declined on
    /// either side gets that reason on both (the ordinally first when the sides differ). Otherwise, with no
    /// reference source yet, it is <c>syntax-only</c> with <see cref="ReasonReferencePackUnavailable"/> on both
    /// sides. 04-15 adds the cache read and the semantic branch here and changes none of the callers.
    /// </summary>
    internal static Dictionary<string, ProjectMode> DecideModes(
        IReadOnlyList<string> touched,
        IReadOnlyDictionary<string, CsprojResult> baseProjects,
        IReadOnlyDictionary<string, CsprojResult> headProjects)
    {
        var modes = new Dictionary<string, ProjectMode>(StringComparer.Ordinal);
        foreach (var project in touched)
        {
            var refusal = new[]
                {
                    baseProjects.GetValueOrDefault(project)?.FallbackReason,
                    headProjects.GetValueOrDefault(project)?.FallbackReason,
                }
                .OfType<string>()
                .Order(StringComparer.Ordinal)
                .FirstOrDefault();
            modes[project] = new ProjectMode(Modes.SyntaxOnly, refusal ?? ReasonReferencePackUnavailable);
        }

        return modes;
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

    ExtractorOutput ExtractSide(
        ExtractionSide side,
        IReadOnlyDictionary<string, CsprojResult> projects,
        IReadOnlyList<string> touched,
        IReadOnlyDictionary<string, ProjectMode> modes)
    {
        var files = new List<ExtractedFile>();
        var types = new List<ExtractedType>();

        // A file in the compile items of two touched projects is output once, under the ordinally first project.
        var owned = new HashSet<string>(StringComparer.Ordinal);
        foreach (var project in touched.Where(projects.ContainsKey))
        {
            var result = projects[project];
            var mode = modes[project];
            var projectTypes = new List<ExtractedType>();
            var options = ParseOptions(result.Defines);
            foreach (var path in result.CompileItems.Where(owned.Add))
            {
                Parse(side, path, options, mode, files, projectTypes);
            }

            types.AddRange(CSharpSyntaxModel.Finish(projectTypes));
        }

        // A changed file no project holds is still extracted, alone, and labelled: it is never dropped silently.
        var noProject = new List<ExtractedType>();
        var noProjectOptions = ParseOptions(CsprojEvaluator.NoProjectDefines);
        foreach (var path in side.Paths.Where(owned.Add))
        {
            Parse(side, path, noProjectOptions, new ProjectMode(Modes.SyntaxOnly, ReasonNoProject), files, noProject);
        }

        types.AddRange(CSharpSyntaxModel.Finish(noProject));

        return new ExtractorOutput(files, types, [], [], ExtractorName, []);
    }

    static CSharpParseOptions ParseOptions(IReadOnlyList<string> defines) =>
        new(LanguageVersion.Latest, DocumentationMode.None, SourceCodeKind.Regular, defines);

    static void Parse(
        ExtractionSide side,
        string path,
        CSharpParseOptions options,
        ProjectMode mode,
        List<ExtractedFile> files,
        List<ExtractedType> types)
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
            types.AddRange(CSharpSyntaxModel.Walk(tree, path, offsets));
        }
        catch (InsufficientExecutionStackException)
        {
            // Nesting too deep to walk: the file reads as partial rather than the run failing (R-07).
            errorNodes++;
        }

        files.Add(new ExtractedFile(path, Languages.CSharp, mode.Mode, mode.Reason, errorNodes, null));
    }
}
