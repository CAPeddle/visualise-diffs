using Vdiff.Core;
using Vdiff.Core.Git;
using Vdiff.Tests.Support;

namespace Vdiff.Tests.Git;

/// <summary>
/// The history questions behind PR mode (D-12, D-17, T-03-23): parents, every merge base, the origin ref, and
/// the target-tip rule of <see cref="ComparisonResolver"/> on scripted histories (D-09). Reads only: no sidecar,
/// no process environment.
/// </summary>
[Trait("Category", "Git")]
public class MergeBaseTests
{
    const string Main = "refs/heads/main";

    /// <summary>
    /// c1, B (the branch point), feature with H, main with T, and a merge commit M of H into T made on a detached
    /// T (T first parent, H second); main and feature are left at T and H.
    /// </summary>
    static (string BranchPoint, string Source, string TargetTip, string Merge) BuildMerge(SyntheticRepo repo)
    {
        repo.Write("a.txt", "one\n");
        repo.Write("b.txt", "one\n");
        repo.Commit("c1");
        var branchPoint = repo.Commit("branch point");
        repo.Branch("feature", branchPoint);
        repo.Checkout("feature");
        repo.Write("a.txt", "changed on the pull request\n");
        var source = repo.Commit("change on the PR branch");
        repo.Checkout("main");
        repo.Write("b.txt", "changed on the target\n");
        var tip = repo.Commit("target moved on");
        repo.Checkout(tip, detach: true);
        var merge = repo.Merge("feature", "merge of the pull request");
        return (branchPoint, source, tip, merge);
    }

    /// <summary>
    /// A criss-cross: branches a and b each merge the other's earlier tip, so the two merge commits have two
    /// best common ancestors (A1 and B1). Distinct clocks (Pitfall 14) keep the ids apart.
    /// </summary>
    static (string A1, string B1, string MergeA, string MergeB) BuildCrissCross(SyntheticRepo repo)
    {
        repo.Write("a.txt", "zero\n");
        repo.Write("b.txt", "zero\n");
        var root = repo.Commit("root");
        repo.Branch("a", root);
        repo.Branch("b", root);
        repo.Checkout("a");
        repo.Write("a.txt", "from a\n");
        var a1 = repo.Commit("a1");
        repo.Checkout("b");
        repo.Write("b.txt", "from b\n");
        var b1 = repo.Commit("b1");
        repo.Checkout("a");
        var mergeA = repo.Merge(b1, "a takes b1");
        repo.Checkout("b");
        var mergeB = repo.Merge(a1, "b takes a1");
        return (a1, b1, mergeA, mergeB);
    }

    static string EmptyTree(SyntheticRepo repo) => repo.WriteTree("");

    [Fact]
    public void Parents_of_a_merge_commit_are_its_two_parents_first_parent_first()
    {
        using var repo = new SyntheticRepo();
        var (_, source, tip, merge) = BuildMerge(repo);

        Assert.Equal([tip, source], new GitObjectReader(repo.RepoDir).ParentsOf(merge));
    }

    [Fact]
    public void A_root_commit_has_no_parents()
    {
        using var repo = new SyntheticRepo();
        repo.Write("a.txt", "one\n");
        var root = repo.Commit("root");

        Assert.Empty(new GitObjectReader(repo.RepoDir).ParentsOf(root));
    }

    [Fact]
    public void The_tip_of_a_depth_one_shallow_clone_has_no_visible_parents()
    {
        using var repo = new SyntheticRepo();
        repo.Write("a.txt", "one\n");
        repo.Commit("first");
        repo.Write("a.txt", "two\n");
        var second = repo.Commit("second");
        var clone = repo.CloneShallow("shallow", depth: 1, branch: "main");

        Assert.Empty(new GitObjectReader(clone).ParentsOf(second));
    }

    [Fact]
    public void A_criss_cross_has_two_merge_bases_and_the_first_is_the_one_plain_merge_base_prints()
    {
        using var repo = new SyntheticRepo();
        var (a1, b1, mergeA, mergeB) = BuildCrissCross(repo);
        Assert.NotEqual(mergeA, mergeB);

        var bases = new GitObjectReader(repo.RepoDir).MergeBases(mergeA, mergeB);

        Assert.Equal(2, bases.Count);
        Assert.Equal(new[] { a1, b1 }.Order(StringComparer.Ordinal), bases.Order(StringComparer.Ordinal));
        Assert.Equal(repo.Git("merge-base", mergeA, mergeB).Trim(), bases[0]);
        Assert.Equal(
            repo.Git("merge-base", "--all", mergeA, mergeB).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()),
            bases);
    }

    [Fact]
    public void One_merge_base_is_the_branch_point()
    {
        using var repo = new SyntheticRepo();
        var (branchPoint, source, tip, _) = BuildMerge(repo);

        Assert.Equal([branchPoint], new GitObjectReader(repo.RepoDir).MergeBases(tip, source));
    }

    [Fact]
    public void Two_unrelated_root_commits_have_no_merge_base_and_that_is_an_empty_list_not_an_error()
    {
        using var repo = new SyntheticRepo();
        var tree = EmptyTree(repo);
        var first = repo.CommitTree(tree, "first root");
        var second = repo.CommitTree(tree, "second root");

        Assert.Empty(new GitObjectReader(repo.RepoDir).MergeBases(first, second));
    }

    [Fact]
    public void A_remote_branch_resolves_when_its_ref_exists_and_is_null_without_it()
    {
        using var repo = new SyntheticRepo();
        repo.Write("a.txt", "one\n");
        var id = repo.Commit("first");
        var reader = new GitObjectReader(repo.RepoDir);

        Assert.Null(reader.ResolveRemoteBranch("main"));

        repo.UpdateRef("refs/remotes/origin/main", id);
        repo.UpdateRef("refs/remotes/origin/release/2026.11", id);

        Assert.Equal(id, reader.ResolveRemoteBranch("main"));
        Assert.Equal(id, reader.ResolveRemoteBranch("release/2026.11"));
        Assert.Null(reader.ResolveRemoteBranch("other"));
    }

    [Theory]
    [InlineData("release/1.0+hotfix")]
    [InlineData("users/alice/fix#123")]
    [InlineData("feature/ünï")]
    [InlineData("x;y")]
    public void A_remote_branch_with_a_name_git_accepts_resolves(string name)
    {
        using var repo = new SyntheticRepo();
        repo.Write("a.txt", "one\n");
        var id = repo.Commit("first");
        repo.UpdateRef("refs/remotes/origin/" + name, id);

        Assert.Equal(id, new GitObjectReader(repo.RepoDir).ResolveRemoteBranch(name));
    }

    [Theory]
    [InlineData("")]
    [InlineData("-x")]
    [InlineData("/x")]
    [InlineData("a..b")]
    [InlineData("a b")]
    [InlineData("a:b")]
    [InlineData("x^{commit}")]
    [InlineData("a~b")]
    [InlineData("a@{b")]
    [InlineData(".hidden")]
    public void A_branch_name_that_is_not_plain_is_refused_before_git_is_asked(string name)
    {
        using var repo = new SyntheticRepo();
        repo.Write("a.txt", "one\n");
        repo.Commit("first");

        Assert.Throws<VdiffException>(() => new GitObjectReader(repo.RepoDir).ResolveRemoteBranch(name));
    }

    [Fact]
    public void The_normal_merge_order_gives_the_first_parent_as_target_tip_and_the_branch_point_as_base()
    {
        using var repo = new SyntheticRepo();
        var (branchPoint, source, tip, merge) = BuildMerge(repo);

        var comparison = ComparisonResolver.ResolvePullRequest(new GitObjectReader(repo.RepoDir), source, merge, Main);

        Assert.Equal(new Comparison(branchPoint, source, tip, null), comparison);
        Assert.NotEqual(tip, comparison.BaseId);
    }

    [Fact]
    public void A_merge_with_the_source_as_first_parent_falls_back_to_the_origin_ref_and_gives_the_same_base()
    {
        using var repo = new SyntheticRepo();
        var (branchPoint, source, tip, normal) = BuildMerge(repo);
        var reader = new GitObjectReader(repo.RepoDir);
        var expected = ComparisonResolver.ResolvePullRequest(reader, source, normal, Main);

        // The merge made the other way round: the source branch takes main, so the source is the first parent.
        repo.Checkout("feature");
        var reversed = repo.Merge("main", "reversed merge");
        Assert.Equal([source, tip], reader.ParentsOf(reversed));
        repo.UpdateRef("refs/remotes/origin/main", tip);

        var comparison = ComparisonResolver.ResolvePullRequest(reader, source, reversed, Main);

        Assert.Equal(branchPoint, comparison.BaseId);
        Assert.Equal(expected, comparison);
    }

    [Fact]
    public void A_reversed_merge_without_an_origin_ref_is_refused_with_the_no_target_tip_message()
    {
        using var repo = new SyntheticRepo();
        var (_, source, _, _) = BuildMerge(repo);
        repo.Checkout("feature");
        var reversed = repo.Merge("main", "reversed merge");

        var error = Assert.Throws<VdiffException>(
            () => ComparisonResolver.ResolvePullRequest(new GitObjectReader(repo.RepoDir), source, reversed, Main));

        Assert.Equal(ComparisonResolver.NoTargetTipMessage, error.Message);
    }

    [Fact]
    public void A_merge_whose_second_parent_is_another_commit_is_not_trusted_for_its_first_parent()
    {
        using var repo = new SyntheticRepo();
        var (branchPoint, source, tip, merge) = BuildMerge(repo);

        // The source id the pipeline names is not the merge's second parent: the first parent must not be used.
        var other = branchPoint;
        var error = Assert.Throws<VdiffException>(
            () => ComparisonResolver.ResolvePullRequest(new GitObjectReader(repo.RepoDir), other, merge, Main));
        Assert.Equal(ComparisonResolver.NoTargetTipMessage, error.Message);

        var reader = new GitObjectReader(repo.RepoDir);
        repo.UpdateRef("refs/remotes/origin/main", tip);
        var fallback = ComparisonResolver.ResolvePullRequest(reader, other, merge, Main);
        Assert.Equal(tip, fallback.TargetTip);
        Assert.Equal(branchPoint, fallback.BaseId);
        Assert.NotEqual(source, fallback.HeadId);
    }

    [Fact]
    public void A_build_source_version_equal_to_the_source_commit_falls_back_to_the_origin_ref()
    {
        using var repo = new SyntheticRepo();
        var (branchPoint, source, tip, _) = BuildMerge(repo);
        var reader = new GitObjectReader(repo.RepoDir);

        var error = Assert.Throws<VdiffException>(() => ComparisonResolver.ResolvePullRequest(reader, source, source, Main));
        Assert.Equal(ComparisonResolver.NoTargetTipMessage, error.Message);

        repo.UpdateRef("refs/remotes/origin/main", tip);
        Assert.Equal(new Comparison(branchPoint, source, tip, null), ComparisonResolver.ResolvePullRequest(reader, source, source, Main));
    }

    [Fact]
    public void Unrelated_histories_are_refused_with_the_no_merge_base_message()
    {
        using var repo = new SyntheticRepo();
        var tree = EmptyTree(repo);
        var targetRoot = repo.CommitTree(tree, "target root");
        var sourceRoot = repo.CommitTree(tree, "source root");
        var merge = repo.CommitTree(tree, "merge of unrelated histories", targetRoot, sourceRoot);

        var error = Assert.Throws<VdiffException>(
            () => ComparisonResolver.ResolvePullRequest(new GitObjectReader(repo.RepoDir), sourceRoot, merge, Main));

        Assert.Equal(ComparisonResolver.NoMergeBaseMessage, error.Message);
    }

    [Fact]
    public void Several_merge_bases_give_the_first_as_base_and_the_others_sorted()
    {
        using var repo = new SyntheticRepo();
        var (a1, b1, mergeA, mergeB) = BuildCrissCross(repo);
        var tree = repo.Git("rev-parse", mergeA + "^{tree}").Trim();
        // M merges the source branch tip (mergeB) into the target tip (mergeA), the first parent being the target.
        var merge = repo.CommitTree(tree, "merge of the pull request", mergeA, mergeB);
        var reader = new GitObjectReader(repo.RepoDir);

        var comparison = ComparisonResolver.ResolvePullRequest(reader, mergeB, merge, Main);

        var gitOrder = repo.Git("merge-base", "--all", mergeA, mergeB).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()).ToArray();
        Assert.Equal(gitOrder[0], comparison.BaseId);
        Assert.Equal(mergeA, comparison.TargetTip);
        Assert.Equal([gitOrder[1]], comparison.OtherMergeBases);
        Assert.Equal(new[] { a1, b1 }.Order(StringComparer.Ordinal), new[] { comparison.BaseId, gitOrder[1] }.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void A_shallow_clone_that_misses_the_source_commit_is_refused_with_the_fetch_depth_message()
    {
        using var repo = new SyntheticRepo();
        var (_, source, _, merge) = BuildMerge(repo);
        repo.Branch("pr-merge", merge);
        var clone = repo.CloneShallow("shallow", depth: 1, branch: "pr-merge");
        Assert.False(repo.HasObject(clone, source));

        var error = Assert.Throws<VdiffException>(
            () => ComparisonResolver.ResolvePullRequest(new GitObjectReader(clone), source, merge, Main));

        Assert.Equal(GitObjectReader.ShallowCloneMessage, error.Message);
        Assert.False(repo.HasObject(clone, source));
    }

    const string AbsentCommit = Vdiff.Tests.Ado.PrAnalysisTests.AbsentCommit;

    [Fact]
    public void A_merge_commit_that_is_absent_from_the_clone_falls_back_to_the_origin_ref_and_gives_the_present_merge_comparison()
    {
        using var repo = new SyntheticRepo();
        var (branchPoint, source, tip, merge) = BuildMerge(repo);
        Assert.False(repo.HasObject(repo.RepoDir, AbsentCommit));
        repo.UpdateRef("refs/remotes/origin/main", tip);
        var reader = new GitObjectReader(repo.RepoDir);

        var comparison = ComparisonResolver.ResolvePullRequest(reader, source, AbsentCommit, Main);

        Assert.Equal(new Comparison(branchPoint, source, tip, null), comparison);
        Assert.Equal(comparison, ComparisonResolver.ResolvePullRequest(reader, source, merge, Main));
    }

    [Fact]
    public void A_merge_commit_git_cannot_read_fails_with_gits_message_even_with_an_origin_ref()
    {
        using var repo = new SyntheticRepo();
        var (branchPoint, source, tip, merge) = BuildMerge(repo);
        var tree = repo.Git("rev-parse", merge + "^{tree}").Trim();
        var unreadable = repo.CommitTree(tree, "an unreadable merge", tip, source);
        repo.UpdateRef("refs/remotes/origin/main", tip);
        repo.CorruptLooseObject(unreadable);
        var reader = new GitObjectReader(repo.RepoDir);

        var error = Assert.Throws<VdiffException>(
            () => ComparisonResolver.ResolvePullRequest(reader, source, unreadable, Main));

        Assert.StartsWith("git rev-parse failed (exit 128)", error.Message);
        Assert.NotEqual(ComparisonResolver.NoTargetTipMessage, error.Message);
        // Only the unreadable object fails: the real merge commit still resolves with the same reader.
        Assert.Equal(new Comparison(branchPoint, source, tip, null), ComparisonResolver.ResolvePullRequest(reader, source, merge, Main));
    }

    [Fact]
    public void A_merge_commit_that_is_absent_without_an_origin_ref_is_refused_with_the_no_target_tip_message()
    {
        using var repo = new SyntheticRepo();
        var (_, source, _, _) = BuildMerge(repo);
        Assert.False(repo.HasObject(repo.RepoDir, AbsentCommit));

        var error = Assert.Throws<VdiffException>(
            () => ComparisonResolver.ResolvePullRequest(new GitObjectReader(repo.RepoDir), source, AbsentCommit, Main));

        Assert.Equal(ComparisonResolver.NoTargetTipMessage, error.Message);
    }

    [Fact]
    public void A_shallow_clone_without_the_merge_commit_and_without_an_origin_ref_for_the_target_gets_the_fetch_depth_message()
    {
        using var repo = new SyntheticRepo();
        var (_, source, _, merge) = BuildMerge(repo);
        var clone = repo.CloneShallow("shallow", depth: 1, branch: "feature");
        Assert.True(repo.HasObject(clone, source));
        Assert.False(repo.HasObject(clone, merge));

        var error = Assert.Throws<VdiffException>(
            () => ComparisonResolver.ResolvePullRequest(new GitObjectReader(clone), source, merge, Main));

        Assert.Equal(GitObjectReader.ShallowCloneMessage, error.Message);
        Assert.False(repo.HasObject(clone, merge));
    }

    [Fact]
    public void A_build_source_version_shadowed_by_a_branch_name_fails_and_does_not_fall_back()
    {
        using var repo = new SyntheticRepo();
        var (branchPoint, source, tip, merge) = BuildMerge(repo);
        Assert.All(new[] { branchPoint, source, tip, merge }, id => Assert.False(id.StartsWith("deadbee", StringComparison.Ordinal)));
        repo.Branch("deadbee", tip);
        repo.UpdateRef("refs/remotes/origin/main", tip);

        var error = Assert.Throws<VdiffException>(
            () => ComparisonResolver.ResolvePullRequest(new GitObjectReader(repo.RepoDir), source, "deadbee", Main));

        Assert.Equal("the commit id is shadowed by a branch or tag of the same name; pass the full 40-character id", error.Message);
    }
}
