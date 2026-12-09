namespace Vdiff.Core.Model;

/// <summary>
/// The side-coded unmodelled reasons of a file that could not be read or parsed on one side (D-11, 999.2). The
/// side goes into the reason as a prefix, <c>&lt;side&gt;-&lt;reason&gt;</c> (for example <c>head-symlink</c>,
/// <c>both-case-collision</c> or <c>head-parse-error</c>), so the model schema is unchanged: a reason is still
/// free kebab-case. The parse-timeout and parse-error codes are side-coded like export skips, by the pipeline once
/// both sides are extracted. Only <c>non-utf8-path</c>, which cannot be told apart by side, stays without one.
/// </summary>
public static class ExclusionReasons
{
    public const string Base = "base";
    public const string Head = "head";
    public const string Both = "both";

    /// <summary>The reason code for <paramref name="reason"/> on <paramref name="side"/>: the side, a hyphen, the reason.</summary>
    public static string Code(string side, string reason) => side + "-" + reason;

    /// <summary>True when <paramref name="reason"/> starts with <c>base-</c>, <c>head-</c> or <c>both-</c> (ordinal).</summary>
    public static bool IsSideCoded(string reason) =>
        reason.StartsWith(Base + "-", StringComparison.Ordinal)
        || reason.StartsWith(Head + "-", StringComparison.Ordinal)
        || reason.StartsWith(Both + "-", StringComparison.Ordinal);
}
