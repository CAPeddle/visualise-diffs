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
/// The run's time budget as an extractor sees it (D-02): <paramref name="Hard"/> cancels the work outright and
/// <paramref name="SoftExpired"/> reports that the soft limit has passed, so an extractor can degrade
/// before the hard stop. <see cref="None"/> never expires. A budget made by <see cref="Start"/> owns the timer
/// behind <paramref name="Hard"/>, so its owner disposes it after the last extractor.
/// </summary>
public sealed record ExtractionBudget(CancellationToken Hard, Func<bool> SoftExpired) : IDisposable
{
    IDisposable? _owner;

    public static ExtractionBudget None { get; } = new(CancellationToken.None, () => false);

    /// <summary>
    /// A budget that starts now: <c>SoftExpired</c> is true once <paramref name="soft"/> has elapsed on a stopwatch, and
    /// <c>Hard</c> is cancelled once <paramref name="hard"/> has elapsed. A limit of zero has already passed.
    /// </summary>
    public static ExtractionBudget Start(TimeSpan soft, TimeSpan hard)
    {
        var timer = new CancellationTokenSource();
        if (hard <= TimeSpan.Zero)
        {
            timer.Cancel();
        }
        else
        {
            timer.CancelAfter(hard);
        }

        var clock = System.Diagnostics.Stopwatch.StartNew();
        return new ExtractionBudget(timer.Token, () => clock.Elapsed >= soft) { _owner = timer };
    }

    public void Dispose() => _owner?.Dispose();
}

/// <summary>
/// The two extraction limits (D-02, research A9): <paramref name="Soft"/>, after which the remaining C# projects
/// extract only their changed files <c>syntax-only</c>, and <paramref name="Hard"/>, which cancels the project in
/// progress. The operator overrides them with <see cref="SoftVariable"/> and <see cref="HardVariable"/>.
/// </summary>
public sealed record BudgetSettings(TimeSpan Soft, TimeSpan Hard)
{
    /// <summary>Whole seconds, 0 to <see cref="MaxSeconds"/>; 0 means the limit has already passed. Default 180.</summary>
    public const string SoftVariable = "VDIFF_EXTRACT_SOFT_SECONDS";

    /// <summary>Whole seconds, 0 to <see cref="MaxSeconds"/>; 0 means the limit has already passed. Default 600.</summary>
    public const string HardVariable = "VDIFF_EXTRACT_HARD_SECONDS";

    /// <summary>The largest value either variable takes: one day.</summary>
    public const int MaxSeconds = 86_400;

    public static BudgetSettings Default { get; } = new(TimeSpan.FromSeconds(180), TimeSpan.FromSeconds(600));

    /// <summary>The settings of the process environment.</summary>
    public static BudgetSettings FromEnvironment() => FromEnvironment(Environment.GetEnvironmentVariable);

    /// <summary>
    /// The defaults with the two variables applied. An unset or empty variable keeps its default; one that is not a whole
    /// number from 0 to <see cref="MaxSeconds"/> is a <see cref="VdiffException"/> with a fixed message that names the
    /// variable and never echoes its value, so a misspelt limit is never silently ignored.
    /// </summary>
    public static BudgetSettings FromEnvironment(Func<string, string?> getEnvironmentVariable) =>
        new(
            Read(getEnvironmentVariable, SoftVariable, Default.Soft),
            Read(getEnvironmentVariable, HardVariable, Default.Hard));

    /// <summary>The message for an invalid value of <paramref name="variable"/>.</summary>
    public static string InvalidMessage(string variable) =>
        $"{variable} must be a whole number of seconds from 0 to {MaxSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture)}";

    /// <summary>A budget that starts now with these limits; the caller disposes it.</summary>
    public ExtractionBudget Start() => ExtractionBudget.Start(Soft, Hard);

    static TimeSpan Read(Func<string, string?> getEnvironmentVariable, string variable, TimeSpan fallback)
    {
        var text = getEnvironmentVariable(variable);
        if (string.IsNullOrEmpty(text))
        {
            return fallback;
        }

        if (!int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var seconds)
            || seconds > MaxSeconds)
        {
            throw new VdiffException(InvalidMessage(variable));
        }

        return TimeSpan.FromSeconds(seconds);
    }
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
public sealed record ExtractedBase(string Written, string? ResolvedId)
{
    internal IReadOnlyList<MemberDeclaration>? TargetDeclarations { get; init; }
}

/// <summary>
/// One member. <paramref name="FieldType"/> and <paramref name="FieldTypeResolvedId"/> are null for a member
/// that is not a field, or until the extractor can fill them. <paramref name="Modifiers"/> are the declaration
/// modifiers the extractor reports (README Identity); empty for a language whose signature keeps them.
/// </summary>
public sealed record ExtractedMember(
    string Name,
    string Kind,
    string Access,
    IReadOnlyList<string> Modifiers,
    string Key,
    string Signature,
    SourceSpan Span,
    string? FieldType,
    string? FieldTypeResolvedId)
{
    internal IReadOnlyList<MemberDeclaration> Declarations { get; init; } = [];
}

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
    IReadOnlyList<ExtractedMember> Members)
{
    internal string? DeclaredNamespace { get; init; }

    internal IReadOnlyList<MemberDeclaration> TypeDeclarations { get; init; } = [];
}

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
