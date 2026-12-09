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

    public (ExtractorOutput Base, ExtractorOutput Head) Extract(ExtractionSide baseSide, ExtractionSide headSide)
    {
        var baseOutput = ExtractSide(baseSide, out _);
        var headOutput = ExtractSide(headSide, out var headResponse);
        _treeSitter = headResponse.TreeSitter;
        _treeSitterCpp = headResponse.TreeSitterCpp;
        return (baseOutput, headOutput);
    }

    ExtractorOutput ExtractSide(ExtractionSide side, out SidecarResponse response)
    {
        var inputs = new List<SidecarInput>();
        foreach (var path in side.Paths)
        {
            var full = Path.Combine(side.TreeRoot, path.Replace('/', Path.DirectorySeparatorChar));
            inputs.Add(new SidecarInput(path, File.ReadAllBytes(full)));
        }

        // Called even with no files, so the version metadata is always present (ADR-001).
        response = CppSidecar.Extract(inputs, side.Config.Blank, _command, _limits);
        return Map(response, side.Config.Blank);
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
                    files.Add(new ExtractedFile(file.Path, Languages.Cpp, Modes.SyntaxOnly, null, file.ErrorNodes, null));
                    types.AddRange(file.Types.Select(type => MapType(type, file.Path)));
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

    static ExtractedType MapType(SidecarType type, string file) => new(
        Languages.Cpp,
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
            member.Name, member.Kind, member.Access, member.Key, member.Signature,
            new SourceSpan(member.StartByte, member.EndByte, member.StartLine, member.EndLine), member.FieldType, null))]);
}
