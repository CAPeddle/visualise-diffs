namespace Vdiff.Core.Model;

/// <summary>
/// The side-coded unmodelled reasons of a file that could not be read on one side (D-11). The side goes
/// into the reason as a prefix, <c>&lt;side&gt;-&lt;reason&gt;</c> (for example <c>head-symlink</c> or
/// <c>both-case-collision</c>), so the model schema is unchanged: a reason is still free kebab-case. The
/// reasons Phase 1 already wrote without a side (<c>non-utf8-path</c>, <c>parse-timeout</c>,
/// <c>parse-error</c>) stay as they are and are never side-coded.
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
