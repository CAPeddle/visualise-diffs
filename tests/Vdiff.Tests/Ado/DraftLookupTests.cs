using Vdiff.Core.Ado;
using Vdiff.Core.Cli;
using Vdiff.Core.Model;
using Vdiff.Core.Output;
using Vdiff.Tests.Support;

namespace Vdiff.Tests.Ado;

/// <summary>
/// The draft state of a non-fork pull request comes from one read-only GET with the job token (R-04, D-14, D-15,
/// D-22). Every test runs against <see cref="FakeAdoHandler"/>: no organisation is connected, so the draft path is
/// verified against a local fake endpoint only. Variables come from <see cref="PrAnalysisTests.PrVariables(string, string, string, string)"/>,
/// never from the process environment, except where a test says it needs the real one.
/// </summary>
[Collection("sidecar")]
[Trait("Category", "Git")]
public class DraftLookupTests
{
    readonly SidecarFixture _sidecar;

    public DraftLookupTests(SidecarFixture sidecar) => _sidecar = sidecar;

    internal const string ExpectedUri =
        "https://example.invalid/example-org/" + PrAnalysisTests.ProjectGuid + "/_apis/git/repositories/" + PrAnalysisTests.RepositoryGuid
        + "/pullrequests/7?api-version=7.1";

    /// <summary>A scripted pull request ready to run: the repository, the variables and the sandbox for the trees.</summary>
    sealed record Scenario(SyntheticRepo Repo, Dictionary<string, string> Variables, string Sandbox);

    static Scenario NewScenario(SyntheticRepo repo)
    {
        var pr = PrAnalysisTests.BuildPrHistory(repo, advanceMain: true);
        var sandbox = PrAnalysisTests.NewSandbox(repo);
        return new Scenario(repo, PrAnalysisTests.PrVariables(pr, sandbox), sandbox);
    }

    static int Run(Scenario scenario, FakeAdoHandler handler, out string stdout, out string stderr)
    {
        using var outWriter = new StringWriter();
        using var errWriter = new StringWriter();
        var hooks = PrAnalysisTests.PrHooks(scenario.Variables, new CliHooks(CreateAdoHandler: () => handler));
        var exit = CliApp.Run(["--pr", "--repo", scenario.Repo.RepoDir, "--out", scenario.Repo.OutDir], outWriter, errWriter, hooks);
        stdout = outWriter.ToString();
        stderr = errWriter.ToString();
        return exit;
    }

    static void AssertFullAnalysis(Scenario scenario, int exit, string stderr)
    {
        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        var entries = PrSkipTests.OutEntries(scenario.Repo);
        Assert.Equal(OutputWriter.FileNames.Order(StringComparer.Ordinal), entries.Order(StringComparer.Ordinal));
        Assert.DoesNotContain(SkipFile.FileName, entries);
    }

    [Fact]
    public void A_draft_pull_request_is_skipped_after_one_lookup_with_skip_json_only()
    {
        using var repo = new SyntheticRepo();
        var scenario = NewScenario(repo);
        var handler = FakeAdoHandler.Json("{\"pullRequestId\": 7, \"isDraft\": true}");

        var exit = Run(scenario, handler, out var stdout, out var stderr);

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        Assert.Equal(CliApp.SkipLine(SkipReasons.Draft), stdout);
        PrSkipTests.AssertSkipFile(repo, SkipReasons.Draft);
        Assert.Empty(Directory.GetFileSystemEntries(scenario.Sandbox));
        Assert.Single(handler.Requests);
    }

    [Fact]
    public void The_lookup_is_one_read_only_get_with_the_bearer_token_and_no_body()
    {
        using var repo = new SyntheticRepo();
        var scenario = NewScenario(repo);
        var handler = FakeAdoHandler.NotDraft();

        var exit = Run(scenario, handler, out _, out var stderr);

        AssertFullAnalysis(scenario, exit, stderr);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(ExpectedUri, request.Uri);
        Assert.Equal("Bearer " + PrAnalysisTests.TokenMarker, request.Authorization);
        Assert.Equal("application/json", request.Accept);
        Assert.False(request.HasBody);
    }

    [Fact]
    public void A_pull_request_with_isDraft_false_gets_the_full_analysis()
    {
        using var repo = new SyntheticRepo();
        var scenario = NewScenario(repo);

        var exit = Run(scenario, FakeAdoHandler.Json("{\"pullRequestId\": 7, \"isDraft\": false}"), out _, out var stderr);

        AssertFullAnalysis(scenario, exit, stderr);
    }

    [Fact]
    public void A_body_without_an_isDraft_key_means_not_a_draft_and_the_analysis_runs()
    {
        using var repo = new SyntheticRepo();
        var scenario = NewScenario(repo);

        // A3, owner decision 2026-11-26: an absent isDraft is not a draft; the first connected run confirms the real body.
        var exit = Run(scenario, FakeAdoHandler.Json("{\"pullRequestId\": 7, \"status\": \"active\"}"), out _, out var stderr);

        AssertFullAnalysis(scenario, exit, stderr);
    }

    [Fact]
    public void A_response_with_a_forkSource_object_skips_the_pull_request_as_a_fork()
    {
        using var repo = new SyntheticRepo();
        var scenario = NewScenario(repo);
        var handler = FakeAdoHandler.Json("{\"pullRequestId\": 7, \"isDraft\": false, \"forkSource\": {\"name\": \"refs/heads/topic\"}}");

        var exit = Run(scenario, handler, out var stdout, out var stderr);

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        Assert.Equal(CliApp.SkipLine(SkipReasons.Fork), stdout);
        PrSkipTests.AssertSkipFile(repo, SkipReasons.Fork);
        Assert.Empty(Directory.GetFileSystemEntries(scenario.Sandbox));
    }

    [Fact]
    public void A_null_forkSource_is_not_a_fork_signal()
    {
        using var repo = new SyntheticRepo();
        var scenario = NewScenario(repo);

        var exit = Run(scenario, FakeAdoHandler.Json("{\"pullRequestId\": 7, \"isDraft\": false, \"forkSource\": null}"), out _, out var stderr);

        AssertFullAnalysis(scenario, exit, stderr);
    }

    [Theory]
    [InlineData("{\"pullRequestId\": 7, \"isDraft\": true}")]
    [InlineData("{\"pullRequestId\": 7, \"isDraft\": false}")]
    public void A_fork_pull_request_makes_no_request_at_all_even_when_the_script_says_draft(string body)
    {
        using var repo = new SyntheticRepo();
        var scenario = NewScenario(repo);
        scenario.Variables[PrContext.IsForkVariable] = "True";
        var handler = FakeAdoHandler.Json(body);

        var exit = Run(scenario, handler, out var stdout, out var stderr);

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        Assert.Equal(CliApp.SkipLine(SkipReasons.Fork), stdout);
        PrSkipTests.AssertSkipFile(repo, SkipReasons.Fork);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public void The_default_handler_follows_no_redirect_and_the_client_constants_are_the_planned_ones()
    {
        using var handler = Assert.IsType<SocketsHttpHandler>(AdoPullRequestClient.CreateDefaultHandler());

        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseCookies);
        Assert.Equal(30, AdoPullRequestClient.TimeoutSeconds);
        Assert.Equal(2 * 1024 * 1024, AdoPullRequestClient.MaxBodyBytes);
        Assert.Equal("7.1", AdoPullRequestClient.ApiVersion);
    }
}
