namespace Vdiff.Core.Model;

/// <summary>
/// Written instead of every other output when a pull request is skipped; Phases 8 and 9 read it to detect
/// a skip. It carries no pull-request id or other identifier.
/// </summary>
public sealed record SkipFile(string Schema, string VdiffVersion, string Reason)
{
    public const string SchemaName = "vdiff-skip/v1";

    /// <summary>The file name under the output directory.</summary>
    public const string FileName = "skip.json";
}

/// <summary>Why a pull request was skipped: the <c>reason</c> values of <see cref="SkipFile"/>.</summary>
public static class SkipReasons
{
    public const string Fork = "fork";
    public const string Draft = "draft";
}
