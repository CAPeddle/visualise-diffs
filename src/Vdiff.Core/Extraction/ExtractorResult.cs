using Vdiff.Core.Config;
using Vdiff.Core.Git;
using Vdiff.Core.Model;
using Vdiff.Core.Scope;

namespace Vdiff.Core.Extraction;

// The one seam between the pipeline and the language extractors (research Pitfall 16). An extractor
// returns language-neutral records carrying the raw parts of a type's identity (kind, name, scope) and
// what it saw in the source. It never builds ids, repeat suffixes or edges: ModelBuilder computes those
// once for every language, so a rule such as "a repeated id carries its path" has one enforcement point.

/// <summary>
/// The run's time budget as an extractor sees it: <paramref name="Hard"/> cancels the work outright and
/// <paramref name="SoftExpired"/> reports that the soft limit has passed, so an extractor can degrade
/// before the hard stop. <see cref="None"/> never expires.
/// </summary>
public sealed record ExtractionBudget(CancellationToken Hard, Func<bool> SoftExpired)
{
    public static ExtractionBudget None { get; } = new(CancellationToken.None, () => false);
}

/// <summary>
/// One side (base or head) of the comparison as an extractor receives it. <paramref name="Paths"/> are the
/// changed, in-scope, readable files of that side the extractor claims by extension, ordinal order, each
/// present under <paramref name="TreeRoot"/>. <paramref name="Scope"/> lets an extractor ask about files it
/// reads beyond <paramref name="Paths"/>.
/// </summary>
public sealed record ExtractionSide(
    string Side,
    string TreeRoot,
    ExportResult Export,
    IReadOnlyList<string> Paths,
    EffectiveConfig Config,
    ScopeFilter Scope,
    ExtractionBudget Budget);

/// <summary>How one file was extracted. <paramref name="Language"/> and <paramref name="Mode"/> use <see cref="Languages"/> and <see cref="Modes"/>.</summary>
public sealed record ExtractedFile(
    string Path,
    string Language,
    string Mode,
    string? FallbackReason,
    int ErrorNodes,
    int? UnresolvedSymbols);

/// <summary>A base type as written, and the full id of the type it names when the extractor resolved it (semantic extractors only).</summary>
public sealed record ExtractedBase(string Written, string? ResolvedId);

/// <summary>
/// One member. <paramref name="FieldType"/> and <paramref name="FieldTypeResolvedId"/> are null for a member
/// that is not a field, or until the extractor can fill them.
/// </summary>
public sealed record ExtractedMember(
    string Name,
    string Kind,
    string Access,
    string Key,
    string Signature,
    SourceSpan Span,
    string? FieldType,
    string? FieldTypeResolvedId);

/// <summary>
/// One type of one language. <paramref name="Kind"/>, <paramref name="Name"/> and <paramref name="Scope"/>
/// are the raw parts of the id; the builder joins them. <paramref name="Files"/> is present exactly when
/// <paramref name="Partial"/> is true.
/// </summary>
public sealed record ExtractedType(
    string Language,
    string Kind,
    string Name,
    string Scope,
    string? Access,
    bool Partial,
    string File,
    IReadOnlyList<string>? Files,
    IReadOnlyList<string> Modifiers,
    IReadOnlyList<ExtractedBase> Bases,
    SourceSpan Span,
    IReadOnlyList<ExtractedMember> Members);

/// <summary>
/// What one extractor produced for one side. <paramref name="Notes"/> are fixed-text run-note lines the
/// pipeline appends to the run's notes in registration order, base side first, dropping duplicates.
/// </summary>
public sealed record ExtractorOutput(
    IReadOnlyList<ExtractedFile> Files,
    IReadOnlyList<ExtractedType> Types,
    IReadOnlyList<UnmodelledEntry> Unmodelled,
    IReadOnlyList<string> MacrosBlanked,
    string Extractor,
    IReadOnlyList<string> Notes);

/// <summary>A language extractor the pipeline runs once per comparison, over both sides.</summary>
public interface IExtractor
{
    string Name { get; }

    /// <summary>The file extensions this extractor claims (with the dot, compared case-insensitively). The first registered extractor claiming an extension wins.</summary>
    IReadOnlyCollection<string> Extensions { get; }

    /// <summary>The extractor and the tool versions it reported; complete once <see cref="Extract"/> has returned.</summary>
    ExtractorRun Run { get; }

    /// <summary>Both sides at once, so an extractor can decide its mode per project from both (research Pitfall 12).</summary>
    (ExtractorOutput Base, ExtractorOutput Head) Extract(ExtractionSide baseSide, ExtractionSide headSide);
}
