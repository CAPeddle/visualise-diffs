using Microsoft.Extensions.FileSystemGlobbing;
using Vdiff.Core.Model;
using Vdiff.Core.Scope;

namespace Vdiff.Core.Extraction;

/// <summary>
/// The tree-sitter sidecar behind the extractor seam: syntax-only C++ (D-11). It reads each side's paths from
/// the exported tree, makes one sidecar call per side and maps the answer to neutral records. It never reads
/// the run budget: C++ is bounded by the sidecar's own per-file parse budget and process timeout, and the run
/// budget applies to C# only (D-02).
/// </summary>
public sealed class CppExtractor : IExtractor
{
    public const string ExtractorName = "cpp-ts";
    public const string ReasonParseTimeout = "parse-timeout";
    public const string ReasonParseError = "parse-error";

    readonly SidecarCommand _command;
    readonly SidecarLimits _limits;

    // The tool versions come from the head side's sidecar answer, so the model can drop them without this class changing.
    string _treeSitter = "";
    string _treeSitterCpp = "";

    public CppExtractor(SidecarCommand command, SidecarLimits limits)
    {
        _command = command;
        _limits = limits;
    }

    public string Name => ExtractorName;

    public IReadOnlyCollection<string> Extensions => ScopeFilter.CppExtensions;

    public ExtractorRun Run => new(
        ExtractorName,
        [
            new ToolVersion("tree-sitter", _treeSitter),
            new ToolVersion("tree-sitter-cpp", _treeSitterCpp),
        ]);

    /// <summary>The run note for project items the C++/CLI candidate search could not use; one line, a count only.</summary>
    public static string UnresolvedItemsNote(int count) =>
        $"vdiff: {count.ToString(System.Globalization.CultureInfo.InvariantCulture)} C++/CLI project item(s) could not be resolved\n";

    public (ExtractorOutput Base, ExtractorOutput Head) Extract(ExtractionSide baseSide, ExtractionSide headSide)
    {
        var baseOutput = ExtractSide(baseSide, out _, out var baseSkipped);
        var headOutput = ExtractSide(headSide, out var headResponse, out var headSkipped);
        _treeSitter = headResponse.TreeSitter;
        _treeSitterCpp = headResponse.TreeSitterCpp;

        // The larger side's count, not the sum: a project both sides hold unchanged counts once. Both sides get
        // the same line, so the pipeline's duplicate drop leaves one.
        var skipped = Math.Max(baseSkipped, headSkipped);
        IReadOnlyList<string> notes = skipped > 0 ? [UnresolvedItemsNote(skipped)] : [];
        return (baseOutput with { Notes = notes }, headOutput with { Notes = notes });
    }

    ExtractorOutput ExtractSide(ExtractionSide side, out SidecarResponse response, out int skippedItems)
    {
        var clrPaths = ClrCandidates(side, out skippedItems);
        var inputs = new List<SidecarInput>();
        foreach (var path in side.Paths)
        {
            var full = Path.Combine(side.TreeRoot, path.Replace('/', Path.DirectorySeparatorChar));
            inputs.Add(new SidecarInput(path, File.ReadAllBytes(full)));
        }

        // Called even with no files, so the version metadata is always present (ADR-001).
        response = CppSidecar.Extract(inputs, side.Config.Blank, _command, _limits, clrPaths);
        return Map(response, side.Config.Blank);
    }

    /// <summary>
    /// The side's paths to send as C++/CLI candidates (D-10): those a project of the exported tree builds with CLR
    /// support, plus those the base config's <c>cpp_cli.include</c> globs match, less those its <c>cpp_cli.exclude</c> globs match.
    /// An exclude glob wins over both. Project files are read only when there is something to send.
    /// </summary>
    static HashSet<string> ClrCandidates(ExtractionSide side, out int skippedItems)
    {
        skippedItems = 0;
        var result = new HashSet<string>(StringComparer.Ordinal);
        if (side.Paths.Count == 0)
        {
            return result;
        }

        var fromProjects = VcxprojReader.ReadCandidates(side.TreeRoot, new HashSet<string>(side.Export.Written.Keys, StringComparer.Ordinal));
        skippedItems = fromProjects.SkippedItems;
        var include = GlobMatcher(side.Config.CppCliInclude);
        var exclude = GlobMatcher(side.Config.CppCliExclude);
        foreach (var path in side.Paths)
        {
            var candidate = fromProjects.Paths.Contains(path) || include?.Match(path).HasMatches == true;
            if (candidate && exclude?.Match(path).HasMatches != true)
            {
                result.Add(path);
            }
        }

        return result;
    }

    /// <summary>The scope's glob rules (ordinal, case-sensitive, <c>/</c> separators); null when there are no globs.</summary>
    static Matcher? GlobMatcher(IReadOnlyList<string> globs)
    {
        if (globs.Count == 0)
        {
            return null;
        }

        var matcher = new Matcher(StringComparison.Ordinal);
        foreach (var glob in globs)
        {
            matcher.AddInclude(ScopeFilter.Normalise(glob));
        }

        return matcher;
    }

    /// <summary>
    /// The sidecar's answer as neutral records. A file the sidecar gave up on is never presented as modelled
    /// (C1c, D-11): it becomes an unmodelled entry with <see cref="ReasonParseTimeout"/> or <see cref="ReasonParseError"/>.
    /// <paramref name="macros"/> are the macro names requested for blanking; they are recorded together with what the sidecar reports.
    /// </summary>
    public static ExtractorOutput Map(SidecarResponse response, IReadOnlyList<string> macros)
    {
        var files = new List<ExtractedFile>();
        var types = new List<ExtractedType>();
        var unmodelled = new List<UnmodelledEntry>();
        foreach (var file in response.Files ?? [])
        {
            switch (file.Status)
            {
                case "ok":
                    // One entry per language the file holds. A CLR file with managed types is `cpp-cli`/`scanner`,
                    // and also `cpp`/`syntax-only` when it holds native types; both come from the same partial
                    // parse, so both carry its error nodes (D-12). Any other file keeps its single `cpp` entry.
                    var mapped = file.Types.Select(type => MapType(type, file.Path)).ToList();
                    var hasManaged = mapped.Any(type => type.Language == Languages.CppCli);
                    if (!hasManaged || mapped.Any(type => type.Language == Languages.Cpp))
                    {
                        files.Add(new ExtractedFile(file.Path, Languages.Cpp, Modes.SyntaxOnly, null, file.ErrorNodes, null));
                    }

                    if (hasManaged)
                    {
                        files.Add(new ExtractedFile(file.Path, Languages.CppCli, Modes.Scanner, null, file.ErrorNodes, null));
                    }

                    types.AddRange(mapped);
                    break;
                case "timeout":
                    unmodelled.Add(new UnmodelledEntry(file.Path, ReasonParseTimeout));
                    break;
                default:
                    unmodelled.Add(new UnmodelledEntry(file.Path, ReasonParseError));
                    break;
            }
        }

        return new ExtractorOutput(
            files,
            types,
            unmodelled,
            [.. response.MacrosBlanked.Concat(macros).Distinct(StringComparer.Ordinal)],
            ExtractorName,
            []);
    }

    // A type the sidecar marked managed is in the C++/CLI lane (D-11 as amended): ref, value and interface types,
    // enum class, and a native class that holds a gcroot<> or a ^ handle.
    static ExtractedType MapType(SidecarType type, string file) => new(
        type.Managed is null ? Languages.Cpp : Languages.CppCli,
        type.Kind,
        type.Name,
        type.Scope,
        null,
        false,
        file,
        null,
        [],
        [.. type.Bases.Select(written => new ExtractedBase(written, null))],
        new SourceSpan(type.StartByte, type.EndByte, type.StartLine, type.EndLine),
        [.. type.Members.Select(member => new ExtractedMember(
            member.Name, member.Kind, member.Access, [], member.Key, member.Signature,
            new SourceSpan(member.StartByte, member.EndByte, member.StartLine, member.EndLine), member.FieldType, null))]);
}
