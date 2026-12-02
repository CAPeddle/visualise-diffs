using System.Globalization;
using System.Text;
using Vdiff.Core.Process;
using Vdiff.Tests.Support;
using YamlDotNet.RepresentationModel;

namespace Vdiff.Tests.Ci;

/// <summary>
/// Guard and offline proof for <c>pipelines/uat-probe-phase03.yml</c>, the temporary Azure Pipelines
/// probe that answers Phase 03 UAT tests 6, 8 and 9 on a real agent (quick task 261202-l5h).
/// <para>
/// Guard decision (deliberate): <c>PipelineYamlTests</c> reads only <c>azure-pipelines.yml</c> by fixed path
/// and its <c>token</c> rule forbids the System access token anywhere in that file, and
/// <c>RepoHygieneTests.Test_and_script_sources_cannot_reach_a_remote</c> scans <c>tests/**/*.cs</c> and
/// <c>scripts/</c> for git remote verbs and remote addresses, not for HTTP. A new file under
/// <c>pipelines/</c> therefore trips neither guard and needs no exemption, and nothing else would check it.
/// Both existing classes stay byte-for-byte unchanged; this class guards the probe file instead, with
/// offline runs of its two <c>pwsh</c> steps and static rules (each with a single-defect negative).
/// The main pipeline's token ban is untouched: the probe's narrow allowance (exactly one mapping, in
/// exactly one step's <c>env:</c>) lives only here.
/// </para>
/// <para>
/// This source file is itself scanned by the hygiene test, so it holds no git remote-verb literal and
/// no remote address.
/// </para>
/// </summary>
[Trait("Category", "Contract")]
public sealed class UatProbePipelineTests
{
    const string GitFacts = "git_facts";

    static readonly string[] AgentVariablePrefixes = ["BUILD_", "SYSTEM_", "AGENT_"];

    // ---- harness: extract a step's pwsh text and run it unmodified in a child pwsh ----

    static string ProbePath() => Path.Combine(RepoRoot.Find(), "pipelines", "uat-probe-phase03.yml");

    static string ProbeText()
    {
        var path = ProbePath();
        Assert.True(File.Exists(path), "pipelines/uat-probe-phase03.yml is missing");
        return File.ReadAllText(path);
    }

    static IEnumerable<YamlMappingNode> AllMappings(YamlNode node)
    {
        switch (node)
        {
            case YamlMappingNode map:
                yield return map;
                foreach (var child in map.Children.Values.SelectMany(AllMappings))
                {
                    yield return child;
                }

                break;
            case YamlSequenceNode seq:
                foreach (var child in seq.Children.SelectMany(AllMappings))
                {
                    yield return child;
                }

                break;
        }
    }

    /// <summary>The <c>pwsh</c> scalar of the step whose <c>name</c> is <paramref name="stepName"/>.</summary>
    static string StepScript(string yamlText, string stepName)
    {
        var stream = new YamlStream();
        stream.Load(new StringReader(yamlText));
        foreach (var map in AllMappings(stream.Documents[0].RootNode))
        {
            if (map.Children.TryGetValue(new YamlScalarNode("name"), out var name)
                && name is YamlScalarNode { Value: { } value }
                && value == stepName
                && map.Children.TryGetValue(new YamlScalarNode("pwsh"), out var script)
                && script is YamlScalarNode { Value: { } text })
            {
                return text;
            }
        }

        throw new Xunit.Sdk.XunitException($"the probe has no pwsh step named '{stepName}'");
    }

    /// <summary>
    /// The child environment: the inherited one, with every agent variable removed (a test running on a real
    /// agent must never see that agent's variables), then only this case's variables.
    /// </summary>
    static Dictionary<string, string?> CaseEnvironment(IReadOnlyDictionary<string, string> variables)
    {
        var env = GitCommand.BuildEnvironment();
        foreach (var key in env.Keys.ToList())
        {
            if (AgentVariablePrefixes.Any(p => key.StartsWith(p, StringComparison.OrdinalIgnoreCase))
                || string.Equals(key, "TF_BUILD", StringComparison.OrdinalIgnoreCase))
            {
                env.Remove(key);
            }
        }

        env["GIT_CONFIG_NOSYSTEM"] = "1";
        foreach (var (key, value) in variables)
        {
            env[key] = value;
        }

        return env;
    }

    /// <summary>Writes <paramref name="prelude"/> + the step text, unmodified, to a script outside any repository and runs it.</summary>
    static ProcessResult RunStep(string stepName, IReadOnlyDictionary<string, string> variables, string prelude = "")
    {
        var script = StepScript(ProbeText(), stepName);
        var directory = Path.Combine(Path.GetTempPath(), "vdiff-probe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var file = Path.Combine(directory, "step.ps1");
            File.WriteAllText(file, prelude + script, new UTF8Encoding(false));
            return BoundedProcess.Run(
                "pwsh",
                ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", file],
                new ProcessLimits(TimeSpan.FromMinutes(2), 1024 * 1024, 1024 * 1024),
                null,
                CaseEnvironment(variables));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    static string[] OutputLines(ProcessResult result) =>
        result.StdoutText.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToArray();

    static string Describe(ProcessResult result) =>
        $"exit {result.ExitCode}\nstdout:\n{result.StdoutText}\nstderr:\n{result.StderrTail}";

    // ---- git_facts (test 9, D-17) ----

    /// <summary>History: root, a source commit on a side branch, a target tip on main, and a merge commit with parents (target tip, source).</summary>
    sealed record MergeCase(string Source, string Target, string Merge);

    static MergeCase BuildMerge(SyntheticRepo repo, bool originRef)
    {
        repo.Write("base.txt", "base\n");
        repo.Commit("root");
        repo.Git("checkout", "-q", "-b", "side");
        repo.Write("source.txt", "source\n");
        var source = repo.Commit("source");
        repo.Git("checkout", "-q", "main");
        repo.Write("target.txt", "target\n");
        var target = repo.Commit("target");
        var tree = repo.Git("rev-parse", "HEAD^{tree}").Trim();
        var merge = repo.CommitTree(tree, "merge", target, source);
        if (originRef)
        {
            repo.UpdateRef("refs/remotes/origin/main", target);
        }

        return new MergeCase(source, target, merge);
    }

    static Dictionary<string, string> GitVariables(string directory, MergeCase merge) => new()
    {
        ["BUILD_REASON"] = "PullRequest",
        ["BUILD_SOURCESDIRECTORY"] = directory,
        ["BUILD_SOURCEVERSION"] = merge.Merge,
        ["SYSTEM_PULLREQUEST_SOURCECOMMITID"] = merge.Source,
        ["SYSTEM_PULLREQUEST_TARGETBRANCH"] = "refs/heads/main",
    };

    [Fact]
    public void Git_facts_on_a_full_clone_merge_report_both_parents_and_the_origin_ref()
    {
        using var repo = new SyntheticRepo();
        var merge = BuildMerge(repo, originRef: true);

        var result = RunStep(GitFacts, GitVariables(repo.RepoDir, merge));
        var lines = OutputLines(result);
        var both = merge.Target + " " + merge.Source;

        Assert.True(result.ExitCode == 0, Describe(result));
        Assert.Contains("probe: shallow repository: false", lines);
        Assert.Contains("probe: merge commit present: yes", lines);
        Assert.Contains("probe: git log -1 --format=%P: " + both, lines);
        Assert.Contains("probe: rev-list --parents (product view): " + both, lines);
        Assert.Contains("probe: raw parent headers: " + both, lines);
        Assert.Contains("probe: parent 1 present: yes", lines);
        Assert.Contains("probe: parent 2 present: yes", lines);
        Assert.Contains("probe: second parent equals source commit: yes", lines);
        Assert.Contains("probe: origin ref for target branch exists: yes", lines);
        Assert.Contains("probe: origin ref: refs/remotes/origin/main", lines);
        Assert.Equal("probe: done", lines[^1]);
    }

    [Fact]
    public void Git_facts_on_a_depth_one_clone_still_show_the_raw_parent_headers_and_exit_zero()
    {
        using var repo = new SyntheticRepo();
        var merge = BuildMerge(repo, originRef: false);
        repo.UpdateRef("refs/heads/main", merge.Merge);
        var clone = repo.CloneShallow("shallow-clone", depth: 1, branch: "main");

        var result = RunStep(GitFacts, GitVariables(clone, merge));
        var lines = OutputLines(result);

        Assert.True(result.ExitCode == 0, Describe(result));
        Assert.Contains("probe: shallow repository: true", lines);
        Assert.Contains("probe: merge commit present: yes", lines);
        Assert.Contains("probe: git log -1 --format=%P: (none)", lines);
        Assert.Contains("probe: rev-list --parents (product view): (none)", lines);
        Assert.Contains("probe: raw parent headers: " + merge.Target + " " + merge.Source, lines);
        Assert.Contains("probe: parent 1 present: no", lines);
        Assert.Contains("probe: parent 2 present: no", lines);
        Assert.Contains("probe: second parent equals source commit: yes", lines);
        Assert.Equal("probe: done", lines[^1]);
    }

    // ---- draft_facts (tests 6 and 8, D-22) ----

    const string DraftFacts = "draft_facts";
    const string ProjectId = "11111111-1111-1111-1111-111111111111";
    const string RepositoryId = "22222222-2222-2222-2222-222222222222";
    const string Collection = "https://host.invalid/coll/";
    const string Token = "CANARY-TOKEN-0001";
    const string PullRequestId = "4242";
    const string FakeCall = "fake-iwr:";

    static readonly string ExpectedCall =
        $"{FakeCall} method=Get redirection=0 retry=0 auth=bearer uri={Collection}{ProjectId}/_apis/git/repositories/{RepositoryId}/pullrequests/{PullRequestId}?api-version=7.1";

    /// <summary>
    /// A stand-in for the web cmdlet, prepended to the extracted step text (a function outranks a cmdlet, so the probe text
    /// stays unmodified). It prints one line per call and never the token. Its shapes follow what the real cmdlet was observed
    /// to do on pwsh 7.7 against a local listener: an answer of any status (the 401 included) is returned with an integer
    /// StatusCode, a string-array Content-Type header and a string body; a 302 under a redirection limit of zero is returned
    /// AND raised as an error (FullyQualifiedErrorId MaximumRedirectExceeded, no response on the exception), so only an output
    /// variable still carries its status.
    /// </summary>
    const string FakeWebRequest = """
        function Invoke-WebRequest {
            [CmdletBinding()]
            param(
                [Parameter(Mandatory)][string]$Uri,
                [string]$Method,
                [hashtable]$Headers,
                [int]$MaximumRedirection = -1,
                [int]$MaximumRetryCount = -1,
                [int]$TimeoutSec = -1,
                [switch]$SkipHttpErrorCheck
            )
            $auth = 'none'
            if ($null -ne $Headers -and $Headers.ContainsKey('Authorization')) {
                $auth = 'other'
                if (([string]$Headers['Authorization']).StartsWith('Bearer ')) { $auth = 'bearer' }
            }
            Write-Host ('fake-iwr: method=' + $Method + ' redirection=' + $MaximumRedirection + ' retry=' + $MaximumRetryCount + ' auth=' + $auth + ' uri=' + $Uri)
            if ($env:FAKE_IWR_MODE -eq 'throw') { throw [System.InvalidOperationException]::new('CANARY-EXC') }
            $answer = [pscustomobject]@{
                StatusCode = [int]$env:FAKE_IWR_STATUS
                Headers = @{ 'Content-Type' = [string[]]@($env:FAKE_IWR_TYPE) }
                Content = $env:FAKE_IWR_BODY
            }
            $PSCmdlet.WriteObject($answer)
            if ($env:FAKE_IWR_MODE -eq 'refused-redirect') {
                $record = [System.Management.Automation.ErrorRecord]::new(
                    [System.InvalidOperationException]::new('CANARY-EXC'),
                    'MaximumRedirectExceeded,Microsoft.PowerShell.Commands.InvokeWebRequestCommand',
                    [System.Management.Automation.ErrorCategory]::InvalidOperation,
                    $null)
                $PSCmdlet.WriteError($record)
            }
        }

        """;

    sealed record DraftRun(ProcessResult Result, string[] Lines, string[] Calls);

    static Dictionary<string, string> DraftVariables(
        string mode, int status, string mediaType, string body, string token, string collection, string idText) => new()
    {
        ["BUILD_REASON"] = "PullRequest",
        ["SYSTEM_PULLREQUEST_PULLREQUESTID"] = idText,
        ["SYSTEM_PULLREQUEST_ISFORK"] = "False",
        ["SYSTEM_TEAMPROJECTID"] = ProjectId,
        ["BUILD_REPOSITORY_ID"] = RepositoryId,
        ["SYSTEM_COLLECTIONURI"] = collection,
        ["SYSTEM_ACCESSTOKEN"] = token,
        ["FAKE_IWR_MODE"] = mode,
        ["FAKE_IWR_STATUS"] = status.ToString(CultureInfo.InvariantCulture),
        ["FAKE_IWR_TYPE"] = mediaType,
        ["FAKE_IWR_BODY"] = body,
    };

    static DraftRun RunDraft(
        string mode,
        int status = 200,
        string mediaType = "application/json; charset=utf-8",
        string body = "{}",
        string token = Token,
        string collection = Collection,
        string idText = PullRequestId)
    {
        var result = RunStep(DraftFacts, DraftVariables(mode, status, mediaType, body, token, collection, idText), FakeWebRequest);
        var lines = OutputLines(result);
        return new DraftRun(result, lines, lines.Where(l => l.StartsWith(FakeCall, StringComparison.Ordinal)).ToArray());
    }

    static void AssertExitedCleanly(DraftRun run) => Assert.True(run.Result.ExitCode == 0, Describe(run.Result));

    static void AssertOneGet(DraftRun run) =>
        Assert.True(
            run.Calls.Length == 1 && run.Calls[0] == ExpectedCall,
            $"expected exactly one call '{ExpectedCall}' but saw:\n{string.Join('\n', run.Calls)}\n{Describe(run.Result)}");

    static void AssertNoSecretOrCanary(DraftRun run)
    {
        foreach (var text in new[] { run.Result.StdoutText, run.Result.StderrTail })
        {
            Assert.DoesNotContain("CANARY", text, StringComparison.Ordinal);
            Assert.DoesNotContain(Token, text, StringComparison.Ordinal);
        }
    }

    static void AssertProbeLines(DraftRun run, string expectedJoined)
    {
        foreach (var expected in expectedJoined.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            Assert.True(run.Lines.Contains("probe: " + expected), $"missing 'probe: {expected}'\n{Describe(run.Result)}");
        }
    }

    static string DraftBody(string draftJson) =>
        "{\"pullRequestId\":4242," + draftJson + "\"title\":\"CANARY-TITLE\",\"description\":\"CANARY-DESC\",\"sourceRefName\":\"refs/heads/CANARY-BRANCH\"}";

    public static TheoryData<string, int, string, string, string> AnswerCases => new()
    {
        // name, status, media type, body, expected probe lines (joined with '|')
        {
            "draft true",
            200, "application/json; charset=utf-8", DraftBody("\"isDraft\":true,"),
            "HTTP status: 200|media type is application/json: yes|pullRequestId matches: yes|isDraft present: yes|isDraft JSON kind: True|isDraft value: true|System.PullRequest.IsFork: False|done"
        },
        {
            "draft false",
            200, "application/json; charset=utf-8", DraftBody("\"isDraft\":false,"),
            "HTTP status: 200|pullRequestId matches: yes|isDraft present: yes|isDraft JSON kind: False|isDraft value: false"
        },
        {
            "draft null",
            200, "application/json", DraftBody("\"isDraft\":null,"),
            "isDraft present: yes|isDraft JSON kind: Null|isDraft value: null"
        },
        {
            "draft absent",
            200, "application/json", DraftBody(""),
            "pullRequestId matches: yes|isDraft present: no|isDraft JSON kind: (absent)|isDraft value: (absent)"
        },
        {
            "draft is a string",
            200, "application/json", DraftBody("\"isDraft\":\"CANARY-DRAFT\","),
            "isDraft present: yes|isDraft JSON kind: String|isDraft value: (not printed)"
        },
        {
            "draft is a number",
            200, "application/json", DraftBody("\"isDraft\":1,"),
            "isDraft present: yes|isDraft JSON kind: Number|isDraft value: (not printed)"
        },
        {
            "draft key in a different letter case",
            200, "application/json", DraftBody("\"IsDraft\":true,"),
            "isDraft present: no|isDraft JSON kind: (absent)"
        },
        {
            "a different pull request id",
            200, "application/json", "{\"pullRequestId\":9,\"isDraft\":true}",
            "pullRequestId matches: no|isDraft present: yes|isDraft value: true"
        },
        {
            "no pull request id",
            200, "application/json", "{\"isDraft\":true}",
            "pullRequestId matches: no|isDraft present: yes"
        },
        {
            "sign-in page with status 203",
            203, "text/html; charset=utf-8", "<html>CANARY-HTML</html>",
            "HTTP status: 203|media type is application/json: no|body examined: no"
        },
        {
            "status 401 as plain text",
            401, "text/plain", "CANARY-DENIED",
            "HTTP status: 401|media type is application/json: no|body examined: no"
        },
        {
            "status 404 with a json body",
            404, "application/json", DraftBody("\"isDraft\":true,"),
            "HTTP status: 404|media type is application/json: yes|body examined: no"
        },
        {
            "a 302 that the cmdlet returns",
            302, "text/html", "",
            "HTTP status: 302|media type is application/json: no|body examined: no"
        },
        {
            "status 200 with an html media type",
            200, "text/html", DraftBody("\"isDraft\":true,"),
            "HTTP status: 200|media type is application/json: no|body examined: no"
        },
        {
            "status 200 json that is not json",
            200, "application/json", "CANARY-NOT-JSON",
            "HTTP status: 200|media type is application/json: yes|body is JSON: no"
        },
        {
            "status 200 json whose root is an array",
            200, "application/json", "[1,2]",
            "HTTP status: 200|body is JSON: no"
        },
    };

    [Theory]
    [MemberData(nameof(AnswerCases))]
    public void Draft_facts_sends_one_get_and_prints_only_fixed_facts(string name, int status, string mediaType, string body, string expected)
    {
        _ = name;
        var run = RunDraft("answer", status, mediaType, body);

        AssertExitedCleanly(run);
        AssertOneGet(run);
        AssertProbeLines(run, expected);
        AssertNoSecretOrCanary(run);
        if (expected.Contains("body examined: no", StringComparison.Ordinal))
        {
            Assert.DoesNotContain(run.Lines, l => l.StartsWith("probe: isDraft", StringComparison.Ordinal));
            Assert.DoesNotContain(run.Lines, l => l.StartsWith("probe: pullRequestId", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Draft_facts_prints_the_status_of_a_redirect_the_cmdlet_refuses_by_raising_an_error()
    {
        var run = RunDraft("refused-redirect", status: 302, mediaType: "text/html", body: "");

        AssertExitedCleanly(run);
        AssertOneGet(run);
        AssertProbeLines(run, "HTTP status: 302|media type is application/json: no|request failed: System.InvalidOperationException|body examined: no");
        AssertNoSecretOrCanary(run);
    }

    [Fact]
    public void Draft_facts_names_only_the_exception_type_when_the_call_fails_without_an_answer()
    {
        var run = RunDraft("throw");

        AssertExitedCleanly(run);
        AssertOneGet(run);
        AssertProbeLines(run, "request failed: System.InvalidOperationException|body examined: no|done");
        Assert.DoesNotContain(run.Lines, l => l.StartsWith("probe: HTTP status", StringComparison.Ordinal));
        AssertNoSecretOrCanary(run);
    }

    [Fact]
    public void Draft_facts_sends_nothing_without_a_token()
    {
        var run = RunDraft("answer", token: "");

        AssertExitedCleanly(run);
        Assert.Empty(run.Calls);
        AssertProbeLines(run, "SYSTEM_ACCESSTOKEN is empty; no request sent|System.PullRequest.IsFork: False|done");
        AssertNoSecretOrCanary(run);
    }

    [Theory]
    [InlineData("http://host.invalid/coll/")]
    [InlineData("https://host.invalid/coll")]
    [InlineData("https://user:pw@host.invalid/coll/")]
    [InlineData("https://host.invalid/coll/?x=1")]
    [InlineData("ftp://host.invalid/coll/")]
    [InlineData("not an address")]
    public void Draft_facts_sends_nothing_to_an_address_that_is_not_a_clean_https_collection(string collection)
    {
        var run = RunDraft("answer", collection: collection);

        AssertExitedCleanly(run);
        Assert.Empty(run.Calls);
        AssertProbeLines(run, "collection address is not https; no request sent|done");
        AssertNoSecretOrCanary(run);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("1234567890")]
    public void Draft_facts_sends_nothing_for_a_malformed_pull_request_id(string idText)
    {
        var run = RunDraft("answer", idText: idText);

        AssertExitedCleanly(run);
        Assert.Empty(run.Calls);
        AssertProbeLines(run, "a pull-request variable is missing or malformed; no request sent|done");
        AssertNoSecretOrCanary(run);
    }

    [Theory]
    [InlineData(GitFacts)]
    [InlineData(DraftFacts)]
    public void Each_step_prints_exactly_one_skip_line_outside_a_pull_request_build(string step)
    {
        var variables = DraftVariables("answer", 200, "application/json", "{}", Token, Collection, PullRequestId);
        variables["BUILD_REASON"] = "Manual";
        variables["BUILD_SOURCESDIRECTORY"] = Path.GetTempPath();

        var result = RunStep(step, variables, FakeWebRequest);
        var lines = OutputLines(result);

        Assert.True(result.ExitCode == 0, Describe(result));
        Assert.Equal(["probe: skipped: Build.Reason is 'Manual', not PullRequest"], lines);
        Assert.DoesNotContain("CANARY", result.StdoutText + result.StderrTail, StringComparison.Ordinal);
    }
}
