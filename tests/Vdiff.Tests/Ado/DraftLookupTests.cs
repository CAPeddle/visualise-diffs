using System.Net;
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

    // ---- fail closed (D-15, T-03-27) ----

    /// <summary>The names of the lookup failures, one theory row each.</summary>
    public static TheoryData<string> Failures()
    {
        var data = new TheoryData<string>();
        foreach (var name in new[]
        {
            "no-token", "401", "403", "404", "500", "302-with-location", "203-html", "200-html", "200-not-json", "200-empty-body",
            "200-array-root", "200-over-2-MiB", "200-other-pull-request", "200-no-pull-request-id", "200-isDraft-string",
            "200-isDraft-null", "200-isDraft-number", "timeout", "network-error", "io-error",
        })
        {
            data.Add(name);
        }

        return data;
    }

    static (FakeAdoHandler Handler, string Message) FailureCase(string name)
    {
        static FakeAdoHandler Answer(HttpStatusCode status, string body, string mediaType = "application/json") =>
            FakeAdoHandler.Answering(status, body, mediaType);

        static string Failed(int status) => AdoPullRequestClient.LookupFailedMessage(status);

        return name switch
        {
            "no-token" => (FakeAdoHandler.NotDraft(), AdoPullRequestClient.MissingTokenMessage),
            "401" => (Answer(HttpStatusCode.Unauthorized, "{}"), Failed(401)),
            "403" => (Answer(HttpStatusCode.Forbidden, "{}"), Failed(403)),
            "404" => (Answer(HttpStatusCode.NotFound, "{}"), Failed(404)),
            "500" => (Answer(HttpStatusCode.InternalServerError, "{}"), Failed(500)),
            "302-with-location" => (new FakeAdoHandler(_ =>
            {
                var response = FakeAdoHandler.Response(HttpStatusCode.Found, "{}");
                response.Headers.Location = new Uri("https://elsewhere.invalid/collect");
                return response;
            }), Failed(302)),
            "203-html" => (Answer(HttpStatusCode.NonAuthoritativeInformation, FakeAdoHandler.NotDraftBody, "text/html"), Failed(203)),
            "200-html" => (Answer(HttpStatusCode.OK, FakeAdoHandler.NotDraftBody, "text/html"), Failed(200)),
            "200-not-json" => (Answer(HttpStatusCode.OK, "this is not json"), Failed(200)),
            "200-empty-body" => (Answer(HttpStatusCode.OK, ""), Failed(200)),
            "200-array-root" => (Answer(HttpStatusCode.OK, "[7]"), Failed(200)),
            "200-over-2-MiB" => (
                Answer(HttpStatusCode.OK, "{\"pullRequestId\": 7, \"pad\": \"" + new string('a', AdoPullRequestClient.MaxBodyBytes) + "\"}"),
                Failed(200)),
            "200-other-pull-request" => (Answer(HttpStatusCode.OK, "{\"pullRequestId\": 8, \"isDraft\": false}"), Failed(200)),
            "200-no-pull-request-id" => (Answer(HttpStatusCode.OK, "{\"isDraft\": false}"), Failed(200)),
            "200-isDraft-string" => (Answer(HttpStatusCode.OK, "{\"pullRequestId\": 7, \"isDraft\": \"yes\"}"), Failed(200)),
            "200-isDraft-null" => (Answer(HttpStatusCode.OK, "{\"pullRequestId\": 7, \"isDraft\": null}"), Failed(200)),
            "200-isDraft-number" => (Answer(HttpStatusCode.OK, "{\"pullRequestId\": 7, \"isDraft\": 1}"), Failed(200)),
            "timeout" => (FakeAdoHandler.Throwing(new TaskCanceledException("secret host detail")), AdoPullRequestClient.LookupFailedMessage(null)),
            "network-error" => (FakeAdoHandler.Throwing(new HttpRequestException("secret host detail")), AdoPullRequestClient.LookupFailedMessage(null)),
            "io-error" => (FakeAdoHandler.Throwing(new IOException("secret host detail")), AdoPullRequestClient.LookupFailedMessage(null)),
            _ => throw new ArgumentOutOfRangeException(nameof(name)),
        };
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public void A_lookup_that_cannot_be_read_exits_one_with_a_fixed_message_and_writes_nothing(string name)
    {
        using var repo = new SyntheticRepo();
        var scenario = NewScenario(repo);
        var (handler, message) = FailureCase(name);
        if (name == "no-token")
        {
            scenario.Variables.Remove(PrContext.AccessTokenVariable);
        }

        var exit = Run(scenario, handler, out var stdout, out var stderr);

        Assert.Equal(1, exit);
        Assert.Equal("vdiff: " + message + "\n", stderr);
        Assert.Equal("", stdout);
        Assert.Empty(PrSkipTests.OutEntries(repo));
        Assert.Empty(Directory.GetFileSystemEntries(scenario.Sandbox));
        Assert.Equal(name == "no-token" ? 0 : 1, handler.Requests.Count);
        Assert.DoesNotContain("secret host detail", stderr, StringComparison.Ordinal);
        Assert.DoesNotContain("example.invalid", stderr, StringComparison.Ordinal);
        Assert.DoesNotContain("elsewhere.invalid", stderr, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_token_is_the_same_as_no_token_and_sends_nothing()
    {
        using var repo = new SyntheticRepo();
        var scenario = NewScenario(repo);
        scenario.Variables[PrContext.AccessTokenVariable] = "";
        var handler = FakeAdoHandler.NotDraft();

        var exit = Run(scenario, handler, out _, out var stderr);

        Assert.Equal(1, exit);
        Assert.Equal("vdiff: " + AdoPullRequestClient.MissingTokenMessage + "\n", stderr);
        Assert.Empty(handler.Requests);
        Assert.Empty(PrSkipTests.OutEntries(repo));
    }

    [Fact]
    public void The_failure_messages_are_fixed_text_with_at_most_a_numeric_status()
    {
        Assert.Equal(
            "the pull request's draft state could not be read; vdiff fails closed and posts nothing",
            AdoPullRequestClient.LookupFailedMessage(null));
        Assert.Equal(
            "the pull request's draft state could not be read (HTTP 404); vdiff fails closed and posts nothing",
            AdoPullRequestClient.LookupFailedMessage(404));
        Assert.StartsWith("SYSTEM_ACCESSTOKEN is not set: ", AdoPullRequestClient.MissingTokenMessage, StringComparison.Ordinal);
    }

    // ---- the token never leaks (T-03-26) ----

    [Theory]
    [InlineData("draft")]
    [InlineData("analysis")]
    [InlineData("failed-lookup")]
    [InlineData("fork")]
    public void The_token_appears_in_no_stdout_stderr_or_output_file(string outcome)
    {
        using var repo = new SyntheticRepo();
        var scenario = NewScenario(repo);
        if (outcome == "fork")
        {
            scenario.Variables[PrContext.IsForkVariable] = "True";
        }

        var handler = outcome switch
        {
            "draft" => FakeAdoHandler.Json("{\"pullRequestId\": 7, \"isDraft\": true}"),
            "failed-lookup" => FakeAdoHandler.Answering(HttpStatusCode.InternalServerError, "{}"),
            _ => FakeAdoHandler.NotDraft(),
        };

        var exit = Run(scenario, handler, out var stdout, out var stderr);

        Assert.Equal(outcome == "failed-lookup" ? 1 : 0, exit);
        Assert.DoesNotContain(PrAnalysisTests.TokenMarker, stdout, StringComparison.Ordinal);
        Assert.DoesNotContain(PrAnalysisTests.TokenMarker, stderr, StringComparison.Ordinal);
        foreach (var file in Directory.GetFiles(repo.OutDir, "*", SearchOption.AllDirectories))
        {
            Assert.DoesNotContain(PrAnalysisTests.TokenMarker, File.ReadAllText(file), StringComparison.Ordinal);
        }

        if (outcome == "analysis")
        {
            Assert.Equal(PrAnalysisTests.TokenMarker, handler.Requests[0].Authorization?["Bearer ".Length..]);
        }
    }

    static readonly string FakeSidecarPath = Path.Combine(
        AppContext.BaseDirectory, "Vdiff.FakeSidecar" + (OperatingSystem.IsWindows() ? ".exe" : ""));

    [Fact]
    public void The_token_is_read_from_the_process_environment_cleared_and_never_reaches_a_child()
    {
        var marker = "token-" + Guid.NewGuid().ToString("N");
        var dumpFile = Path.Combine(Path.GetTempPath(), "vdiff-fake-env-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var repo = new SyntheticRepo();
            var scenario = NewScenario(repo);

            // The one case that needs the real process environment: the getter answers the token from it, so the test
            // proves the CLI reads it there, removes it, and that no child sees it. PrHooks would answer it from the dictionary.
            var variables = scenario.Variables;
            variables.Remove(PrContext.AccessTokenVariable);
            var handler = FakeAdoHandler.NotDraft();
            var hooks = new CliHooks(
                GetEnvironmentVariable: name => name == PrContext.AccessTokenVariable
                    ? Environment.GetEnvironmentVariable(name)
                    : variables.GetValueOrDefault(name),
                CreateAdoHandler: () => handler);

            using var scope = new EnvironmentScope(new Dictionary<string, string?>
            {
                [PrContext.AccessTokenVariable] = marker,
                ["VDIFF_CPP_TS"] = FakeSidecarPath,
                ["FAKE_SIDECAR_MODE"] = "dump-env",
                ["FAKE_SIDECAR_ENV_FILE"] = dumpFile,
            });

            using var outWriter = new StringWriter();
            using var errWriter = new StringWriter();
            var exit = CliApp.Run(["--pr", "--repo", repo.RepoDir, "--out", repo.OutDir], outWriter, errWriter, hooks);

            Assert.Equal("", errWriter.ToString());
            Assert.Equal(0, exit);
            Assert.Null(Environment.GetEnvironmentVariable(PrContext.AccessTokenVariable));
            var request = Assert.Single(handler.Requests);
            Assert.Equal("Bearer " + marker, request.Authorization);
            var dump = File.ReadAllText(dumpFile);
            Assert.DoesNotContain(PrContext.AccessTokenVariable, dump, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(marker, dump, StringComparison.Ordinal);
            Assert.Contains("FAKE_SIDECAR_MODE=dump-env", dump, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(dumpFile);
        }
    }
}
