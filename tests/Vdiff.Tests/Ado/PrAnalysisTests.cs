using System.Text.Json;
using Vdiff.Core.Ado;
using Vdiff.Core.Cli;
using Vdiff.Core.Git;
using Vdiff.Core.Model;
using Vdiff.Tests.Contract;
using Vdiff.Tests.Support;

namespace Vdiff.Tests.Ado;

/// <summary>
/// <c>vdiff --pr</c> end to end on scripted merge-commit histories (R-01, D-02, D-05, D-13, D-17): head is the
/// pull request's source commit, base the merge base of the target tip and head, whatever the agent has checked
/// out. The variables reach the CLI through <see cref="CliHooks.GetEnvironmentVariable"/>, never through the
/// process environment. Every repository is built by script (D-09).
/// </summary>
[Collection("sidecar")]
[Trait("Category", "Git")]
public class PrAnalysisTests
{
    readonly SidecarFixture _sidecar;

    public PrAnalysisTests(SidecarFixture sidecar) => _sidecar = sidecar;

    const string AlphaV1 = "class Alpha {\npublic:\n    int size() const;\n};\n";
    const string AlphaV2 = "class Alpha {\npublic:\n    long size() const;\n    void grow(int by);\n};\n";
    const string BetaV1 = "class Beta {\npublic:\n    int id() const;\n};\n";
    const string BetaV2 = "class Beta {\npublic:\n    long id() const;\n};\n";

    /// <summary>The commits of a scripted pull request: the branch point, the PR source, the target tip and the merge commit.</summary>
    internal sealed record Pr(string BranchPoint, string Source, string TargetTip, string Merge);

    /// <summary>
    /// main: c1, B (the branch point). feature: one commit H from B that changes a.h. With
    /// <paramref name="advanceMain"/>, main gets T, an unrelated change to b.h; otherwise the target tip is B itself.
    /// M merges H into the tip on a detached HEAD (--no-ff, the tip first), the way Azure Pipelines builds the merge
    /// of a pull request, and is left checked out with an uncommitted edit in the work tree.
    /// </summary>
    internal static Pr BuildPrHistory(SyntheticRepo repo, bool advanceMain)
    {
        repo.Write("include/a.h", AlphaV1);
        repo.Write("include/b.h", BetaV1);
        repo.Commit("c1");
        repo.Write("README.md", "# Sample\n");
        var branchPoint = repo.Commit("branch point");

        repo.Branch("feature", branchPoint);
        repo.Checkout("feature");
        repo.Write("include/a.h", AlphaV2);
        var source = repo.Commit("change on the PR branch");

        repo.Checkout("main");
        var tip = branchPoint;
        if (advanceMain)
        {
            repo.Write("include/b.h", BetaV2);
            tip = repo.Commit("target moved on");
        }

        repo.Checkout(tip, detach: true);
        var merge = repo.Merge("feature", "merge of the pull request");
        File.WriteAllText(Path.Combine(repo.RepoDir, "include", "a.h"), "// uncommitted edit that must never be analysed\n");
        return new Pr(branchPoint, source, tip, merge);
    }

    internal static string NewSandbox(SyntheticRepo repo)
    {
        var sandbox = Path.Combine(repo.Root, "agent-temp");
        Directory.CreateDirectory(sandbox);
        return sandbox;
    }

    /// <summary>The placeholder collection address of every test: a reserved name that never resolves, so a run that missed the fake handler fails closed instead of reaching a real host.</summary>
    internal const string CollectionUri = "https://example.invalid/example-org/";

    internal const string ProjectGuid = "11111111-2222-4333-8444-555555555555";

    internal const string RepositoryGuid = "66666666-7777-4888-9999-aaaaaaaaaaaa";

    /// <summary>The fake job token: tests assert that it appears in no output.</summary>
    internal const string TokenMarker = "vdiff-test-access-token-marker";

    /// <summary>
    /// Every variable a non-skipped pull-request run reads, keyed by the <see cref="PrContext"/> constants. The
    /// dictionary is mutable: a test overrides or removes the entry it is about. This is the one place a variable
    /// that becomes required is added, so no PR-mode test goes red for want of it.
    /// </summary>
    internal static Dictionary<string, string> PrVariables(
        string sourceCommit, string mergeCommit, string agentTemp, string targetBranch = "refs/heads/main") => new()
    {
        [PrContext.PullRequestIdVariable] = "7",
        [PrContext.IsForkVariable] = "False",
        [PrContext.SourceCommitIdVariable] = sourceCommit,
        [PrContext.TargetBranchVariable] = targetBranch,
        [PrContext.SourceVersionVariable] = mergeCommit,
        [PrContext.AgentTempDirectoryVariable] = agentTemp,
        [PrContext.CollectionUriVariable] = CollectionUri,
        [PrContext.ProjectIdVariable] = ProjectGuid,
        [PrContext.RepositoryIdVariable] = RepositoryGuid,
        [PrContext.AccessTokenVariable] = TokenMarker,
    };

    internal static Dictionary<string, string> PrVariables(Pr pr, string agentTemp, string targetBranch = "refs/heads/main") =>
        PrVariables(pr.Source, pr.Merge, agentTemp, targetBranch);

    /// <summary>
    /// The hooks of a pull-request run: <paramref name="extra"/> (or none) with the environment reader replaced by
    /// one over <paramref name="variables"/>, so no variable comes from the process environment, and the network
    /// handler replaced by <paramref name="extra"/>'s or, when it has none, by a fake that answers not-draft. A
    /// test never falls back to <c>AdoPullRequestClient.CreateDefaultHandler</c>.
    /// </summary>
    internal static CliHooks PrHooks(IReadOnlyDictionary<string, string> variables, CliHooks? extra = null) =>
        (extra ?? new CliHooks()) with
        {
            GetEnvironmentVariable = name => variables.TryGetValue(name, out var value) ? value : null,
            CreateAdoHandler = extra?.CreateAdoHandler ?? (() => FakeAdoHandler.NotDraft()),
        };

    static int RunPr(SyntheticRepo repo, string repoPath, IReadOnlyDictionary<string, string> variables, out string stdout, out string stderr, params string[] extra)
    {
        using var outWriter = new StringWriter();
        using var errWriter = new StringWriter();
        var args = new List<string> { "--pr", "--repo", repoPath, "--out", repo.OutDir };
        args.AddRange(extra);
        var hooks = PrHooks(variables);
        var exit = CliApp.Run(args, outWriter, errWriter, hooks);
        stdout = outWriter.ToString();
        stderr = errWriter.ToString();
        return exit;
    }

    static JsonDocument ReadMeta(SyntheticRepo repo) =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(repo.OutDir, "run.meta.json")));

    static readonly JsonSerializerOptions ReadOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    static DiffFile ReadDiff(SyntheticRepo repo) =>
        JsonSerializer.Deserialize<DiffFile>(File.ReadAllText(Path.Combine(repo.OutDir, "diff.json")), ReadOptions)!;

    [Fact]
    public void A_pull_request_is_compared_from_its_branch_point_and_not_from_the_moved_target_or_the_merge_commit()
    {
        using var repo = new SyntheticRepo();
        var pr = BuildPrHistory(repo, advanceMain: true);
        Assert.NotEqual(pr.BranchPoint, pr.TargetTip);
        var sandbox = NewSandbox(repo);
        var before = RepoSnapshot.Take(repo.Root, repo.OutDir);

        var exit = RunPr(repo, repo.RepoDir, PrVariables(pr, sandbox), out _, out var stderr);

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        using (var meta = ReadMeta(repo))
        {
            Assert.Equal(pr.Source, meta.RootElement.GetProperty("head_commit").GetString());
            Assert.Equal(pr.BranchPoint, meta.RootElement.GetProperty("base_commit").GetString());
            Assert.False(meta.RootElement.TryGetProperty("other_merge_bases", out _));
        }

        // Only the pull request's own change: the target's change to b.h and the uncommitted edit are not in it.
        var diff = ReadDiff(repo);
        Assert.Equal(["class Alpha"], diff.Types.Select(t => t.Id));
        Assert.Equal("modified", diff.Types[0].State);
        Assert.Equal(["grow(int by)", "size() const"], diff.Types[0].Members.Select(m => m.Key));

        // The checkout, the index, the refs and the sandbox for the trees are as they were.
        Assert.Equal(before, RepoSnapshot.Take(repo.Root, repo.OutDir));
        Assert.Empty(Directory.GetFileSystemEntries(sandbox));
    }

    [Fact]
    public void When_the_target_did_not_move_the_base_is_the_target_tip_itself()
    {
        using var repo = new SyntheticRepo();
        var pr = BuildPrHistory(repo, advanceMain: false);
        Assert.Equal(pr.BranchPoint, pr.TargetTip);
        var sandbox = NewSandbox(repo);

        var exit = RunPr(repo, repo.RepoDir, PrVariables(pr, sandbox), out _, out var stderr);

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        using var meta = ReadMeta(repo);
        Assert.Equal(pr.TargetTip, meta.RootElement.GetProperty("base_commit").GetString());
        Assert.Equal(pr.Source, meta.RootElement.GetProperty("head_commit").GetString());
        Assert.False(meta.RootElement.TryGetProperty("other_merge_bases", out _));
        Assert.Equal(["class Alpha"], ReadDiff(repo).Types.Select(t => t.Id));
    }

    [Fact]
    public void Keep_trees_in_pull_request_mode_keeps_them_under_the_agent_temp_directory()
    {
        using var repo = new SyntheticRepo();
        var pr = BuildPrHistory(repo, advanceMain: true);
        var sandbox = NewSandbox(repo);

        var exit = RunPr(repo, repo.RepoDir, PrVariables(pr, sandbox), out var stdout, out var stderr, "--keep-trees");

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        const string marker = "vdiff: kept the exported trees in ";
        var line = stdout.Split('\n').Single(l => l.StartsWith(marker, StringComparison.Ordinal));
        var kept = line[marker.Length..];
        Assert.True(Directory.Exists(kept));
        Assert.True(CliApp.IsSameOrUnder(FinalPath.Resolve(kept), FinalPath.Resolve(sandbox)), "the kept trees must lie under Agent.TempDirectory");
        Assert.Single(Directory.GetDirectories(sandbox));
    }

    [Fact]
    public void An_agent_temp_directory_inside_the_work_tree_is_refused_like_a_tree_root_in_the_repository()
    {
        using var repo = new SyntheticRepo();
        var pr = BuildPrHistory(repo, advanceMain: true);
        var inside = Path.Combine(repo.RepoDir, "agent-temp");
        Directory.CreateDirectory(inside);
        var before = RepoSnapshot.Take(repo.Root, repo.OutDir);

        var exit = RunPr(repo, repo.RepoDir, PrVariables(pr, inside), out var stdout, out var stderr);

        Assert.Equal(1, exit);
        Assert.Equal("vdiff: " + CliApp.TreeRootRefusal + "\n", stderr);
        Assert.Equal("", stdout);
        Assert.Empty(Directory.GetFileSystemEntries(repo.OutDir));
        Assert.Empty(Directory.GetFileSystemEntries(inside));
        Assert.Equal(before, RepoSnapshot.Take(repo.Root, repo.OutDir));
    }

    /// <summary>
    /// A criss-cross pull request: main and feature each merge the other's earlier tip (T1 and H1), so the target
    /// tip and the source tip have two best common ancestors. M merges the source tip into the target tip on a detached HEAD.
    /// </summary>
    static (Pr Pr, string FirstBase, string OtherBase) BuildCrissCrossPr(SyntheticRepo repo)
    {
        repo.Write("include/a.h", AlphaV1);
        repo.Write("include/b.h", BetaV1);
        var root = repo.Commit("root");
        repo.Branch("feature", root);
        repo.Checkout("feature");
        repo.Write("include/a.h", AlphaV2);
        var h1 = repo.Commit("change on the PR branch");
        repo.Checkout("main");
        repo.Write("include/b.h", BetaV2);
        var t1 = repo.Commit("target change");
        var targetTip = repo.Merge(h1, "target takes the pull request's first commit");
        repo.Checkout("feature");
        var source = repo.Merge(t1, "pull request takes the target's change");

        repo.Checkout(targetTip, detach: true);
        var merge = repo.Merge("feature", "merge of the pull request");
        var gitOrder = repo.Git("merge-base", "--all", targetTip, source)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()).ToArray();
        Assert.Equal(2, gitOrder.Length);
        Assert.Equal(new[] { h1, t1 }.Order(StringComparer.Ordinal), gitOrder.Order(StringComparer.Ordinal));
        return (new Pr(root, source, targetTip, merge), gitOrder[0], gitOrder[1]);
    }

    [Fact]
    public void Several_merge_bases_give_the_first_as_base_and_record_the_other_in_the_run_meta()
    {
        using var repo = new SyntheticRepo();
        var (pr, firstBase, otherBase) = BuildCrissCrossPr(repo);
        var sandbox = NewSandbox(repo);

        var exit = RunPr(repo, repo.RepoDir, PrVariables(pr, sandbox), out _, out var stderr);

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        using (var meta = ReadMeta(repo))
        {
            Assert.Equal(firstBase, meta.RootElement.GetProperty("base_commit").GetString());
            Assert.Equal(pr.Source, meta.RootElement.GetProperty("head_commit").GetString());
            Assert.Equal([otherBase], meta.RootElement.GetProperty("other_merge_bases").EnumerateArray().Select(e => e.GetString()));
        }

        Assert.Empty(SchemaSupport.ValidateOutputs(repo.OutDir));
        Assert.Empty(Directory.GetFileSystemEntries(sandbox));
    }

    [Fact]
    public void A_shallow_pull_request_clone_fails_with_the_fetch_depth_message_and_writes_nothing()
    {
        using var repo = new SyntheticRepo();
        var pr = BuildPrHistory(repo, advanceMain: true);
        repo.Branch("pr-merge", pr.Merge);
        var clone = repo.CloneShallow("shallow", depth: 1, branch: "pr-merge");
        var sandbox = NewSandbox(repo);
        var before = RepoSnapshot.Take(repo.Root, repo.OutDir, [clone]);

        var exit = RunPr(repo, clone, PrVariables(pr, sandbox), out var stdout, out var stderr);

        Assert.Equal(1, exit);
        Assert.Equal("vdiff: " + GitObjectReader.ShallowCloneMessage + "\n", stderr);
        Assert.Equal("", stdout);
        Assert.Empty(Directory.GetFileSystemEntries(repo.OutDir));
        Assert.Empty(Directory.GetFileSystemEntries(sandbox));
        Assert.Equal(before, RepoSnapshot.Take(repo.Root, repo.OutDir, [clone]));
    }

    [Fact]
    public void A_build_source_version_that_is_not_the_merge_commit_and_no_origin_ref_fail_with_the_no_target_tip_message()
    {
        using var repo = new SyntheticRepo();
        var pr = BuildPrHistory(repo, advanceMain: true);
        var sandbox = NewSandbox(repo);
        var variables = PrVariables(pr, sandbox);
        variables[PrContext.SourceVersionVariable] = pr.Source;

        var exit = RunPr(repo, repo.RepoDir, variables, out _, out var stderr);

        Assert.Equal(1, exit);
        Assert.Equal("vdiff: " + ComparisonResolver.NoTargetTipMessage + "\n", stderr);
        Assert.Empty(Directory.GetFileSystemEntries(repo.OutDir));
        Assert.Empty(Directory.GetFileSystemEntries(sandbox));
    }

    /// <summary>
    /// A 40-hex commit id that no scripted repository holds. Every test that uses it asserts that with
    /// <see cref="SyntheticRepo.HasObject"/> first, so the id stays absent whatever the history looks like.
    /// </summary>
    internal const string AbsentCommit = "1234567890abcdef1234567890abcdef12345678";

    [Fact]
    public void A_merge_commit_that_is_absent_from_a_complete_clone_falls_back_to_the_origin_ref_of_the_target()
    {
        using var repo = new SyntheticRepo();
        var pr = BuildPrHistory(repo, advanceMain: true);
        Assert.False(repo.HasObject(repo.RepoDir, AbsentCommit));
        repo.UpdateRef("refs/remotes/origin/main", pr.TargetTip);
        var sandbox = NewSandbox(repo);
        var before = RepoSnapshot.Take(repo.Root, repo.OutDir);
        var variables = PrVariables(pr, sandbox);
        variables[PrContext.SourceVersionVariable] = AbsentCommit;

        var exit = RunPr(repo, repo.RepoDir, variables, out _, out var stderr);

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        using (var meta = ReadMeta(repo))
        {
            Assert.Equal(pr.Source, meta.RootElement.GetProperty("head_commit").GetString());
            Assert.Equal(pr.BranchPoint, meta.RootElement.GetProperty("base_commit").GetString());
            Assert.False(meta.RootElement.TryGetProperty("other_merge_bases", out _));
        }

        Assert.Equal(["class Alpha"], ReadDiff(repo).Types.Select(t => t.Id));
        Assert.Equal(before, RepoSnapshot.Take(repo.Root, repo.OutDir));
        Assert.Empty(Directory.GetFileSystemEntries(sandbox));
    }

    [Fact]
    public void A_merge_commit_that_git_cannot_read_fails_the_run_with_gits_message_and_does_not_fall_back_to_the_origin_ref()
    {
        using var repo = new SyntheticRepo();
        var pr = BuildPrHistory(repo, advanceMain: true);
        // A second merge commit that no ref names: the checkout (HEAD stays on pr.Merge) and every ref stay readable.
        var tree = repo.Git("rev-parse", pr.Merge + "^{tree}").Trim();
        var unreadable = repo.CommitTree(tree, "a merge commit git cannot read", pr.TargetTip, pr.Source);
        Assert.NotEqual(pr.Merge, unreadable);
        repo.UpdateRef("refs/remotes/origin/main", pr.TargetTip);
        repo.CorruptLooseObject(unreadable);
        var sandbox = NewSandbox(repo);
        var before = RepoSnapshot.Take(repo.Root, repo.OutDir);
        var variables = PrVariables(pr, sandbox);
        variables[PrContext.SourceVersionVariable] = unreadable;

        var exit = RunPr(repo, repo.RepoDir, variables, out var stdout, out var stderr);

        Assert.Equal(1, exit);
        Assert.Equal("", stdout);
        Assert.StartsWith("vdiff: git rev-parse failed (exit 128): ", stderr);
        Assert.Contains("fatal:", stderr);
        Assert.DoesNotContain(ComparisonResolver.NoTargetTipMessage, stderr);
        Assert.Empty(Directory.GetFileSystemEntries(repo.OutDir));
        Assert.Empty(Directory.GetFileSystemEntries(sandbox));
        Assert.Equal(before, RepoSnapshot.Take(repo.Root, repo.OutDir));
    }

    [Fact]
    public void A_pull_request_into_a_target_branch_with_a_plus_in_its_name_runs_through_the_merge_commit()
    {
        using var repo = new SyntheticRepo();
        var pr = BuildPrHistory(repo, advanceMain: true);
        var sandbox = NewSandbox(repo);

        var exit = RunPr(repo, repo.RepoDir, PrVariables(pr, sandbox, "refs/heads/release/1.0+hotfix"), out _, out var stderr);

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        using var meta = ReadMeta(repo);
        Assert.Equal(pr.Source, meta.RootElement.GetProperty("head_commit").GetString());
        Assert.Equal(pr.BranchPoint, meta.RootElement.GetProperty("base_commit").GetString());
    }

    [Fact]
    public void A_pull_request_into_a_target_branch_with_a_plus_in_its_name_runs_through_the_origin_fallback()
    {
        using var repo = new SyntheticRepo();
        var pr = BuildPrHistory(repo, advanceMain: true);
        Assert.False(repo.HasObject(repo.RepoDir, AbsentCommit));
        repo.UpdateRef("refs/remotes/origin/release/1.0+hotfix", pr.TargetTip);
        var sandbox = NewSandbox(repo);
        var variables = PrVariables(pr, sandbox, "refs/heads/release/1.0+hotfix");
        variables[PrContext.SourceVersionVariable] = AbsentCommit;

        var exit = RunPr(repo, repo.RepoDir, variables, out _, out var stderr);

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        using var meta = ReadMeta(repo);
        Assert.Equal(pr.Source, meta.RootElement.GetProperty("head_commit").GetString());
        Assert.Equal(pr.BranchPoint, meta.RootElement.GetProperty("base_commit").GetString());
    }

    [Fact]
    public void A_merge_commit_that_is_absent_and_no_origin_ref_fail_with_the_no_target_tip_message()
    {
        using var repo = new SyntheticRepo();
        var pr = BuildPrHistory(repo, advanceMain: true);
        Assert.False(repo.HasObject(repo.RepoDir, AbsentCommit));
        var sandbox = NewSandbox(repo);
        var variables = PrVariables(pr, sandbox);
        variables[PrContext.SourceVersionVariable] = AbsentCommit;

        var exit = RunPr(repo, repo.RepoDir, variables, out _, out var stderr);

        Assert.Equal(1, exit);
        Assert.Equal("vdiff: " + ComparisonResolver.NoTargetTipMessage + "\n", stderr);
        Assert.Empty(Directory.GetFileSystemEntries(repo.OutDir));
        Assert.Empty(Directory.GetFileSystemEntries(sandbox));
    }

    [Fact]
    public void Without_the_pull_request_variables_a_hand_queued_run_exits_one_before_any_git_call()
    {
        using var repo = new SyntheticRepo();
        _ = BuildPrHistory(repo, advanceMain: true);
        var before = RepoSnapshot.Take(repo.Root, repo.OutDir);

        var exit = RunPr(repo, repo.RepoDir, new Dictionary<string, string>(), out var stdout, out var stderr);

        Assert.Equal(1, exit);
        Assert.Equal("vdiff: " + PrContext.NotAPullRequestBuildMessage + "\n", stderr);
        Assert.Equal("", stdout);
        Assert.Empty(Directory.GetFileSystemEntries(repo.OutDir));
        Assert.Equal(before, RepoSnapshot.Take(repo.Root, repo.OutDir));
    }
}
