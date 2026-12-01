namespace Vdiff.Core.Git;

/// <summary>
/// The two commits a pull-request run compares, and the history facts behind them.
/// </summary>
/// <param name="BaseId">The first line of <c>git merge-base --all</c> for the target tip and the head (D-12).</param>
/// <param name="HeadId">The pull request's source commit (D-02), never the merge commit.</param>
/// <param name="TargetTip">The target branch tip the merge base was taken against (D-17).</param>
/// <param name="OtherMergeBases">The other merge bases, ordered ordinally; null when git found exactly one (D-12).</param>
public sealed record Comparison(string BaseId, string HeadId, string TargetTip, IReadOnlyList<string>? OtherMergeBases);

/// <summary>
/// Turns the Azure Pipelines pull-request variables into a comparison (D-02, D-12, D-17). Head is the
/// source commit. The target tip is the merge commit's first parent, but only when the merge commit is in the
/// clone and its second parent is the source commit, which is what a merge of this pull request looks like;
/// otherwise it is <c>refs/remotes/origin/&lt;target&gt;</c>; otherwise the run fails. When the merge commit is
/// absent (for example a checkout that fetched the PR source and the target branch but not the merge ref) the
/// tip comes from <c>refs/remotes/origin/&lt;target&gt;</c>, and the base is then
/// not pinned across re-runs of one build because it follows origin/target as the checkout fetched it
/// (D-17 as amended 2026-11-30, UAT G-03-11). A git failure on the merge-commit lookup fails the run with git's
/// message; it never counts as an absent merge commit (review WR-06). Base is the first merge base of the tip
/// and head, so a target branch that moved after the branch point does not leak its own changes into the
/// diff. Research's order-independent variant of the parent rule is not adopted (D-17 as written).
/// A shallow clone fails with <see cref="GitObjectReader.ShallowCloneMessage"/> and nothing is fetched (D-09).
/// </summary>
public static class ComparisonResolver
{
    /// <summary>The refusal when neither the merge commit's parents nor an origin ref give the target tip.</summary>
    public const string NoTargetTipMessage =
        "the pull request's target branch tip could not be found: Build.SourceVersion is not in the clone or is not a merge commit whose second parent is System.PullRequest.SourceCommitId, and the clone has no refs/remotes/origin branch for the target";

    /// <summary>The refusal when the source commit and the target tip share no history.</summary>
    public const string NoMergeBaseMessage =
        "the pull request's source commit and its target branch have no common ancestor (no merge base)";

    const string BranchPrefix = "refs/heads/";

    /// <param name="reader">The repository reader; every call is a local read.</param>
    /// <param name="sourceCommitId"><c>System.PullRequest.SourceCommitId</c>, 7 to 64 hexadecimal characters.</param>
    /// <param name="sourceVersion"><c>Build.SourceVersion</c>, the merge commit, 7 to 64 hexadecimal characters.</param>
    /// <param name="targetBranch"><c>System.PullRequest.TargetBranch</c>, <c>refs/heads/&lt;name&gt;</c>, already validated.</param>
    public static Comparison ResolvePullRequest(GitObjectReader reader, string sourceCommitId, string sourceVersion, string targetBranch)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (targetBranch is null || !targetBranch.StartsWith(BranchPrefix, StringComparison.Ordinal))
        {
            throw new VdiffException("the target branch must be a refs/heads/ name");
        }

        // A shallow miss is mapped to ShallowCloneMessage inside ResolveCommit.
        var head = reader.ResolveCommit(sourceCommitId);
        // The merge commit is optional (D-17 as amended 2026-11-30): only "no such commit" (rev-parse exit 1) skips
        // the parent check. A git failure on the lookup throws with git's message instead of falling back (review WR-06).
        var merge = reader.TryResolveCommit(sourceVersion);

        IReadOnlyList<string> parents = merge is null ? [] : reader.ParentsOf(merge);
        var tip = parents.Count == 2 && string.Equals(parents[1], head, StringComparison.Ordinal)
            ? parents[0]
            : reader.ResolveRemoteBranch(targetBranch[BranchPrefix.Length..]);
        if (tip is null)
        {
            throw new VdiffException(reader.IsShallow() ? GitObjectReader.ShallowCloneMessage : NoTargetTipMessage);
        }

        var bases = reader.MergeBases(tip, head);
        if (bases.Count == 0)
        {
            throw new VdiffException(reader.IsShallow() ? GitObjectReader.ShallowCloneMessage : NoMergeBaseMessage);
        }

        IReadOnlyList<string>? others = bases.Count > 1
            ? [.. bases.Skip(1).Order(StringComparer.Ordinal)]
            : null;
        return new Comparison(bases[0], head, tip, others);
    }
}
