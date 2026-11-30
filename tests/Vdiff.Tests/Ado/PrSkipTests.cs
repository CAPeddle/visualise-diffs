using System.Text.Json;
using Vdiff.Core.Ado;
using Vdiff.Core.Cli;
using Vdiff.Core.Git;
using Vdiff.Core.Model;
using Vdiff.Core.Output;
using Vdiff.Tests.Contract;
using Vdiff.Tests.Support;

namespace Vdiff.Tests.Ado;

/// <summary>
/// A fork pull request is skipped before any network call and any history operation (R-04, D-14, D-16): exit 0, one
/// fixed stdout line, an empty stderr, and <c>skip.json</c> as the only file under <c>--out</c>. The variables reach the
/// CLI through <see cref="CliHooks.GetEnvironmentVariable"/>, and every repository is built by script (D-09).
/// </summary>
[Collection("sidecar")]
[Trait("Category", "Git")]
public class PrSkipTests
{
    readonly SidecarFixture _sidecar;

    public PrSkipTests(SidecarFixture sidecar) => _sidecar = sidecar;

    static int Run(string repoPath, string outDir, CliHooks hooks, out string stdout, out string stderr)
    {
        using var outWriter = new StringWriter();
        using var errWriter = new StringWriter();
        var exit = CliApp.Run(["--pr", "--repo", repoPath, "--out", outDir], outWriter, errWriter, hooks);
        stdout = outWriter.ToString();
        stderr = errWriter.ToString();
        return exit;
    }

    internal static string[] OutEntries(SyntheticRepo repo) =>
        [.. Directory.GetFileSystemEntries(repo.OutDir).Select(p => Path.GetFileName(p)!)];

    internal static void AssertSkipFile(SyntheticRepo repo, string reason)
    {
        Assert.Equal([SkipFile.FileName], OutEntries(repo));
        var text = File.ReadAllText(Path.Combine(repo.OutDir, SkipFile.FileName));
        Assert.Empty(SchemaSupport.Errors(SchemaSupport.SkipSchemaFile, text));
        using var document = JsonDocument.Parse(text);
        Assert.Equal(reason, document.RootElement.GetProperty("reason").GetString());
        Assert.Equal(SkipFile.SchemaName, document.RootElement.GetProperty("schema").GetString());
    }

    [Theory]
    [InlineData("True")]
    [InlineData("true")]
    [InlineData("TRUE")]
    public void A_fork_pull_request_exits_zero_with_skip_json_only(string isFork)
    {
        using var repo = new SyntheticRepo();
        var pr = PrAnalysisTests.BuildPrHistory(repo, advanceMain: true);
        var sandbox = PrAnalysisTests.NewSandbox(repo);
        var variables = PrAnalysisTests.PrVariables(pr, sandbox);
        variables[PrContext.IsForkVariable] = isFork;
        var before = RepoSnapshot.Take(repo.Root, repo.OutDir);

        var exit = Run(repo.RepoDir, repo.OutDir, PrAnalysisTests.PrHooks(variables), out var stdout, out var stderr);

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        Assert.Equal(CliApp.SkipLine(SkipReasons.Fork), stdout);
        AssertSkipFile(repo, SkipReasons.Fork);
        Assert.Empty(Directory.GetFileSystemEntries(sandbox));
        Assert.Equal(before, RepoSnapshot.Take(repo.Root, repo.OutDir));
    }

    [Fact]
    public void The_skip_line_is_fixed_text_for_each_reason()
    {
        Assert.Equal("vdiff: skipped: the pull request is from a fork; wrote skip.json and posted nothing\n", CliApp.SkipLine(SkipReasons.Fork));
        Assert.Equal("vdiff: skipped: the pull request is a draft; wrote skip.json and posted nothing\n", CliApp.SkipLine(SkipReasons.Draft));
    }

    [Fact]
    public void A_fork_pull_request_on_a_depth_one_checkout_is_still_skipped_before_any_history_operation()
    {
        using var repo = new SyntheticRepo();
        var pr = PrAnalysisTests.BuildPrHistory(repo, advanceMain: true);
        repo.Branch("pr-merge", pr.Merge);
        var clone = repo.CloneShallow("shallow", depth: 1, branch: "pr-merge");
        var sandbox = PrAnalysisTests.NewSandbox(repo);
        var variables = PrAnalysisTests.PrVariables(pr, sandbox);
        variables[PrContext.IsForkVariable] = "True";

        var exit = Run(clone, repo.OutDir, PrAnalysisTests.PrHooks(variables), out var stdout, out var stderr);

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        Assert.Equal(CliApp.SkipLine(SkipReasons.Fork), stdout);
        AssertSkipFile(repo, SkipReasons.Fork);
        Assert.Empty(Directory.GetFileSystemEntries(sandbox));
    }

    [Fact]
    public void A_draft_on_a_depth_one_checkout_is_skipped_and_a_non_draft_on_it_fails_with_the_fetch_depth_message()
    {
        using var repo = new SyntheticRepo();
        var pr = PrAnalysisTests.BuildPrHistory(repo, advanceMain: true);
        repo.Branch("pr-merge", pr.Merge);
        var clone = repo.CloneShallow("shallow", depth: 1, branch: "pr-merge");
        var sandbox = PrAnalysisTests.NewSandbox(repo);
        var variables = PrAnalysisTests.PrVariables(pr, sandbox);

        var draft = FakeAdoHandler.Json("{\"pullRequestId\": 7, \"isDraft\": true}");
        var exit = Run(clone, repo.OutDir, PrAnalysisTests.PrHooks(variables, new CliHooks(CreateAdoHandler: () => draft)), out var stdout, out var stderr);

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        Assert.Equal(CliApp.SkipLine(SkipReasons.Draft), stdout);
        AssertSkipFile(repo, SkipReasons.Draft);
        Assert.Single(draft.Requests);

        var skipBytes = File.ReadAllBytes(Path.Combine(repo.OutDir, SkipFile.FileName));
        var notDraft = FakeAdoHandler.NotDraft();
        exit = Run(clone, repo.OutDir, PrAnalysisTests.PrHooks(variables, new CliHooks(CreateAdoHandler: () => notDraft)), out stdout, out stderr);

        Assert.Equal(1, exit);
        Assert.Equal("vdiff: " + GitObjectReader.ShallowCloneMessage + "\n", stderr);
        Assert.Equal("", stdout);
        // A failed run leaves --out as it was (T-01-28), so the exit code, not skip.json, reports the failure.
        Assert.Equal([SkipFile.FileName], OutEntries(repo));
        Assert.Equal(skipBytes, File.ReadAllBytes(Path.Combine(repo.OutDir, SkipFile.FileName)));
        Assert.Empty(Directory.GetFileSystemEntries(sandbox));
    }

    [Fact]
    public void A_fork_skip_after_a_full_run_into_the_same_out_directory_leaves_skip_json_only()
    {
        using var repo = new SyntheticRepo();
        var pr = PrAnalysisTests.BuildPrHistory(repo, advanceMain: true);
        var sandbox = PrAnalysisTests.NewSandbox(repo);
        var variables = PrAnalysisTests.PrVariables(pr, sandbox);

        var exit = Run(repo.RepoDir, repo.OutDir, PrAnalysisTests.PrHooks(variables), out _, out var stderr);

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        Assert.Equal(OutputWriter.FileNames.Order(StringComparer.Ordinal), OutEntries(repo).Order(StringComparer.Ordinal));

        variables[PrContext.IsForkVariable] = "True";
        exit = Run(repo.RepoDir, repo.OutDir, PrAnalysisTests.PrHooks(variables), out var stdout, out stderr);

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        Assert.Equal(CliApp.SkipLine(SkipReasons.Fork), stdout);
        AssertSkipFile(repo, SkipReasons.Fork);
    }

    [Fact]
    public void A_fork_skip_removes_hard_links_planted_at_the_run_file_names_and_leaves_their_targets_unchanged()
    {
        using var repo = new SyntheticRepo();
        using var links = new LinkScratch();
        var pr = PrAnalysisTests.BuildPrHistory(repo, advanceMain: true);
        var sandbox = PrAnalysisTests.NewSandbox(repo);
        var variables = PrAnalysisTests.PrVariables(pr, sandbox);
        variables[PrContext.IsForkVariable] = "True";
        var victimDir = Path.Combine(repo.Root, "victims");
        Directory.CreateDirectory(victimDir);
        var victims = new string[OutputWriter.FileNames.Count];
        for (var i = 0; i < victims.Length; i++)
        {
            victims[i] = Path.Combine(victimDir, $"victim-{i + 1}.txt");
            File.WriteAllText(victims[i], $"original {i + 1}");
            links.HardLink(Path.Combine(repo.OutDir, OutputWriter.FileNames[i]), victims[i]);
        }

        var exit = Run(repo.RepoDir, repo.OutDir, PrAnalysisTests.PrHooks(variables), out var stdout, out var stderr);

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        Assert.Equal(CliApp.SkipLine(SkipReasons.Fork), stdout);
        AssertSkipFile(repo, SkipReasons.Fork);
        for (var i = 0; i < victims.Length; i++)
        {
            Assert.Equal($"original {i + 1}", File.ReadAllText(victims[i]));
        }
    }

    [Fact]
    public void A_pull_request_that_is_not_from_a_fork_runs_the_analysis_and_writes_no_skip_file()
    {
        using var repo = new SyntheticRepo();
        var pr = PrAnalysisTests.BuildPrHistory(repo, advanceMain: true);
        var sandbox = PrAnalysisTests.NewSandbox(repo);
        var variables = PrAnalysisTests.PrVariables(pr, sandbox);
        variables[PrContext.IsForkVariable] = "False";

        var exit = Run(repo.RepoDir, repo.OutDir, PrAnalysisTests.PrHooks(variables), out _, out var stderr);

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        Assert.Equal(OutputWriter.FileNames.Order(StringComparer.Ordinal), OutEntries(repo).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(SkipFile.FileName, OutEntries(repo));
    }

    [Fact]
    public void A_full_run_after_a_skip_into_the_same_out_directory_leaves_the_run_files_and_no_skip_json()
    {
        using var repo = new SyntheticRepo();
        var pr = PrAnalysisTests.BuildPrHistory(repo, advanceMain: true);
        var sandbox = PrAnalysisTests.NewSandbox(repo);
        var variables = PrAnalysisTests.PrVariables(pr, sandbox);

        var draft = FakeAdoHandler.Json("{\"pullRequestId\": 7, \"isDraft\": true}");
        var exit = Run(repo.RepoDir, repo.OutDir, PrAnalysisTests.PrHooks(variables, new CliHooks(CreateAdoHandler: () => draft)), out _, out var stderr);

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        AssertSkipFile(repo, SkipReasons.Draft);

        var notDraft = FakeAdoHandler.NotDraft();
        exit = Run(repo.RepoDir, repo.OutDir, PrAnalysisTests.PrHooks(variables, new CliHooks(CreateAdoHandler: () => notDraft)), out _, out stderr);

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        Assert.Equal(OutputWriter.FileNames.Order(StringComparer.Ordinal), OutEntries(repo).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(SkipFile.FileName, OutEntries(repo));
    }

    [Fact]
    public void A_fork_skip_into_an_out_directory_inside_the_repository_is_still_refused_and_writes_nothing()
    {
        using var repo = new SyntheticRepo();
        var pr = PrAnalysisTests.BuildPrHistory(repo, advanceMain: true);
        var sandbox = PrAnalysisTests.NewSandbox(repo);
        var variables = PrAnalysisTests.PrVariables(pr, sandbox);
        variables[PrContext.IsForkVariable] = "True";
        var inside = Path.Combine(repo.RepoDir, "skip-out");

        var exit = Run(repo.RepoDir, inside, PrAnalysisTests.PrHooks(variables), out var stdout, out var stderr);

        Assert.Equal(1, exit);
        Assert.Equal("vdiff: --out must not lie inside the analysed repository\n", stderr);
        Assert.Equal("", stdout);
        Assert.False(Directory.Exists(inside));
        Assert.Empty(OutEntries(repo));
    }
}
