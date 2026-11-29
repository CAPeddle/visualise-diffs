using System.Text.Json;
using Vdiff.Core.Ado;
using Vdiff.Core.Cli;
using Vdiff.Core.Model;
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
    sealed record Pr(string BranchPoint, string Source, string TargetTip, string Merge);

    /// <summary>
    /// main: c1, B (the branch point). feature: one commit H from B that changes a.h. With
    /// <paramref name="advanceMain"/>, main gets T, an unrelated change to b.h; otherwise the target tip is B itself.
    /// M merges H into the tip on a detached HEAD (--no-ff, the tip first), the way Azure Pipelines builds the merge
    /// of a pull request, and is left checked out with an uncommitted edit in the work tree.
    /// </summary>
    static Pr BuildPr(SyntheticRepo repo, bool advanceMain)
    {
        repo.Write("include/a.h", AlphaV1);
        repo.Write("include/b.h", BetaV1);
        repo.Commit("c1");
        repo.Write("README.md", "# Sample\n");
        var branchPoint = repo.Commit("branch point");

        repo.Branch("feature", branchPoint);
        repo.Checkout("feature");
        repo.Write("include/a.h", AlphaV2);
        var source = repo.Commit("pull request change");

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

    static string NewSandbox(SyntheticRepo repo)
    {
        var sandbox = Path.Combine(repo.Root, "agent-temp");
        Directory.CreateDirectory(sandbox);
        return sandbox;
    }

    static Dictionary<string, string> Variables(Pr pr, string agentTemp, string targetBranch = "refs/heads/main") => new()
    {
        [PrContext.PullRequestIdVariable] = "7",
        [PrContext.SourceCommitIdVariable] = pr.Source,
        [PrContext.TargetBranchVariable] = targetBranch,
        [PrContext.SourceVersionVariable] = pr.Merge,
        [PrContext.AgentTempDirectoryVariable] = agentTemp,
    };

    static int RunPr(SyntheticRepo repo, string repoPath, IReadOnlyDictionary<string, string> variables, out string stdout, out string stderr, params string[] extra)
    {
        using var outWriter = new StringWriter();
        using var errWriter = new StringWriter();
        var args = new List<string> { "--pr", "--repo", repoPath, "--out", repo.OutDir };
        args.AddRange(extra);
        var hooks = new CliHooks(GetEnvironmentVariable: name => variables.TryGetValue(name, out var value) ? value : null);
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
        var pr = BuildPr(repo, advanceMain: true);
        Assert.NotEqual(pr.BranchPoint, pr.TargetTip);
        var sandbox = NewSandbox(repo);
        var before = RepoSnapshot.Take(repo.Root, repo.OutDir);

        var exit = RunPr(repo, repo.RepoDir, Variables(pr, sandbox), out _, out var stderr);

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        using (var meta = ReadMeta(repo))
        {
            Assert.Equal(pr.Source, meta.RootElement.GetProperty("head_commit").GetString());
            Assert.Equal(pr.BranchPoint, meta.RootElement.GetProperty("base_commit").GetString());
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
        var pr = BuildPr(repo, advanceMain: false);
        Assert.Equal(pr.BranchPoint, pr.TargetTip);
        var sandbox = NewSandbox(repo);

        var exit = RunPr(repo, repo.RepoDir, Variables(pr, sandbox), out _, out var stderr);

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        using var meta = ReadMeta(repo);
        Assert.Equal(pr.TargetTip, meta.RootElement.GetProperty("base_commit").GetString());
        Assert.Equal(pr.Source, meta.RootElement.GetProperty("head_commit").GetString());
        Assert.Equal(["class Alpha"], ReadDiff(repo).Types.Select(t => t.Id));
    }

    [Fact]
    public void Keep_trees_in_pull_request_mode_keeps_them_under_the_agent_temp_directory()
    {
        using var repo = new SyntheticRepo();
        var pr = BuildPr(repo, advanceMain: true);
        var sandbox = NewSandbox(repo);

        var exit = RunPr(repo, repo.RepoDir, Variables(pr, sandbox), out var stdout, out var stderr, "--keep-trees");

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
        var pr = BuildPr(repo, advanceMain: true);
        var inside = Path.Combine(repo.RepoDir, "agent-temp");
        Directory.CreateDirectory(inside);
        var before = RepoSnapshot.Take(repo.Root, repo.OutDir);

        var exit = RunPr(repo, repo.RepoDir, Variables(pr, inside), out var stdout, out var stderr);

        Assert.Equal(1, exit);
        Assert.Equal("vdiff: " + CliApp.TreeRootRefusal + "\n", stderr);
        Assert.Equal("", stdout);
        Assert.Empty(Directory.GetFileSystemEntries(repo.OutDir));
        Assert.Empty(Directory.GetFileSystemEntries(inside));
        Assert.Equal(before, RepoSnapshot.Take(repo.Root, repo.OutDir));
    }
}
