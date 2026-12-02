using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Vdiff.Core.Process;
using Vdiff.Tests.Safety;
using Vdiff.Tests.Support;
using YamlDotNet.Core;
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

    static MergeCase BuildMerge(SyntheticRepo repo, bool originRef, bool swapParents = false)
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
        var merge = swapParents
            ? repo.CommitTree(tree, "merge", source, target)
            : repo.CommitTree(tree, "merge", target, source);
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

    [Fact]
    public void Git_facts_report_a_second_parent_that_is_not_the_source_commit_when_the_parents_are_swapped()
    {
        using var repo = new SyntheticRepo();
        var merge = BuildMerge(repo, originRef: true, swapParents: true);

        var result = RunStep(GitFacts, GitVariables(repo.RepoDir, merge));
        var lines = OutputLines(result);

        Assert.True(result.ExitCode == 0, Describe(result));
        Assert.Contains("probe: raw parent headers: " + merge.Source + " " + merge.Target, lines);
        Assert.Contains("probe: second parent equals source commit: no", lines);
        Assert.Equal("probe: done", lines[^1]);
    }

    [Fact]
    public void Git_facts_report_a_missing_origin_ref_and_an_empty_ref_listing()
    {
        using var repo = new SyntheticRepo();
        var merge = BuildMerge(repo, originRef: false);

        var result = RunStep(GitFacts, GitVariables(repo.RepoDir, merge));
        var lines = OutputLines(result);

        Assert.True(result.ExitCode == 0, Describe(result));
        Assert.Contains("probe: origin ref for target branch exists: no", lines);
        Assert.Contains("probe: origin refs: (none)", lines);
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

    // ---- static rules over the committed file ----

    // The tag of the remote-access rule is a constant, not a literal at a call site: the hygiene scan of this
    // very file flags a quoted string that starts with a remote verb directly after a bracket.
    const string RemoteTag = "remote";
    const string TokenMapping = "$(System.AccessToken)";
    const string TokenVariable = "SYSTEM_ACCESSTOKEN";

    // PipelineYamlTests tags that do not apply to this file. token: the probe's use of the job token is governed
    // by the stricter probe rule below. matrix: the probe is one single-leg diagnostic job. fixture-report: it has none.
    static readonly string[] DroppedTags = ["token", "matrix", "fixture-report"];

    // Exact case, ordinal: the tests run on Windows, where environment names are case-insensitive, but the
    // default image is Ubuntu, where they are not.
    static readonly string[] AllowedEnvironmentNames =
    [
        "BUILD_REASON",
        "BUILD_SOURCESDIRECTORY",
        "BUILD_SOURCEVERSION",
        "SYSTEM_PULLREQUEST_SOURCECOMMITID",
        "SYSTEM_PULLREQUEST_TARGETBRANCH",
        "SYSTEM_PULLREQUEST_PULLREQUESTID",
        "SYSTEM_PULLREQUEST_ISFORK",
        "SYSTEM_COLLECTIONURI",
        "SYSTEM_TEAMFOUNDATIONCOLLECTIONURI",
        "SYSTEM_TEAMPROJECTID",
        "BUILD_REPOSITORY_ID",
        "SYSTEM_ACCESSTOKEN",
    ];

    static readonly string[] ForbiddenNetworkText =
        ["Invoke-RestMethod", "WebClient", "HttpClient", "Net.Sockets"];

    static readonly string[] ForbiddenWriteText =
        ["Out-File", "Set-Content", "Add-Content", "Tee-Object", "Export-", "RawContent"];

    static readonly RegexOptions Flags = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    static readonly Regex NetworkWord = new(@"\b(iwr|irm|curl|wget)\b", Flags);
    static readonly Regex MethodArgument = new(@"-Method\s+(\S+)", Flags);
    static readonly Regex RedirectLimitZero = new(@"-MaximumRedirection\s+0\b", Flags);
    static readonly Regex BodyProperty = new(@"\.Content\b", Flags);
    static readonly Regex Macro = new(@"\$\((Build|System|Agent)\.", Flags);
    static readonly Regex EnvironmentReference = new(@"\$\{?env:([A-Za-z_][A-Za-z0-9_]*)", Flags);

    static bool HasKey(YamlMappingNode map, string key) => map.Children.ContainsKey(new YamlScalarNode(key));

    static string? ScalarOf(YamlMappingNode map, string key) =>
        map.Children.TryGetValue(new YamlScalarNode(key), out var node) && node is YamlScalarNode scalar ? scalar.Value : null;

    /// <summary>
    /// Returns one <c>tag: message</c> per violation of the probe's own rules; empty means the file passes. Passed through
    /// from <see cref="PipelineYamlTests.PipelineProblems"/> (minus <c>DroppedTags</c>): image, pool, identifier, checkout,
    /// cargo, npm, parse. The <c>remote</c> rule reuses <c>RepoHygieneTests.RemoteAccessProblems</c>, which already has
    /// both-direction tests, so it has no single-defect negative here (a sample would trip the hygiene scan of this file).
    /// </summary>
    public static IReadOnlyList<string> ProbeProblems(string yamlText)
    {
        var problems = new List<string>();
        problems.AddRange(PipelineYamlTests.PipelineProblems(yamlText)
            .Where(p => !DroppedTags.Any(t => p.StartsWith(t + ":", StringComparison.Ordinal))));

        var stream = new YamlStream();
        try
        {
            stream.Load(new StringReader(yamlText));
        }
        catch (YamlException)
        {
            return problems; // the parse rule has already said so
        }

        if (stream.Documents.Count != 1)
        {
            return problems;
        }

        var root = stream.Documents[0].RootNode;
        var mappings = AllMappings(root).ToList();

        // token: one mention, one mapping, in the right step, with the exact value.
        var mentions = Regex.Matches(yamlText, Regex.Escape("System.AccessToken"), Flags).Count;
        if (mentions != 1)
        {
            problems.Add($"token: the file mentions the job token {mentions} times, expected exactly 1");
        }

        var mapped = mappings
            .Where(m => m.Children.TryGetValue(new YamlScalarNode("env"), out var env)
                        && env is YamlMappingNode envMap
                        && envMap.Children.Keys.OfType<YamlScalarNode>().Any(k => string.Equals(k.Value, TokenVariable, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        if (mapped.Count != 1)
        {
            problems.Add($"token: {mapped.Count} steps map the job token into their env, expected exactly 1");
        }
        else
        {
            var step = mapped[0];
            var env = (YamlMappingNode)step.Children[new YamlScalarNode("env")];
            var value = env.Children
                .Where(p => p.Key is YamlScalarNode k && string.Equals(k.Value, TokenVariable, StringComparison.OrdinalIgnoreCase))
                .Select(p => (p.Value as YamlScalarNode)?.Value)
                .First();
            if (value != TokenMapping)
            {
                problems.Add($"token: the env mapping of the job token is not exactly '{TokenMapping}'");
            }

            if (ScalarOf(step, "name") != DraftFacts)
            {
                problems.Add($"token: the job token is mapped into a step that is not '{DraftFacts}'");
            }
        }

        if (mappings.Any(m => HasKey(m, "checkout")))
        {
            problems.Add("checkout: the probe has a checkout step; the default checkout is what it observes");
        }

        if (mappings.Any(m => HasKey(m, "task")))
        {
            problems.Add("task: the probe has a task step (no artifact publish, no other task)");
        }

        if (root is not YamlMappingNode top || ScalarOf(top, "trigger") != "none")
        {
            problems.Add("trigger: the top-level trigger is not the scalar 'none'");
        }

        var pwshSteps = mappings.Where(m => HasKey(m, "pwsh")).ToList();
        var stepNames = pwshSteps.Select(m => ScalarOf(m, "name") ?? "").ToArray();
        if (!stepNames.SequenceEqual([GitFacts, DraftFacts]))
        {
            problems.Add($"steps: expected exactly the pwsh steps '{GitFacts}' and '{DraftFacts}', found [{string.Join(", ", stepNames)}]");
        }

        if (mappings.Any(m => HasKey(m, "script") || HasKey(m, "bash") || HasKey(m, "powershell")))
        {
            problems.Add("steps: a script, bash or powershell step is present; only the two pwsh steps are allowed");
        }

        // Rules over the pwsh text only, so the header comments do not count.
        var code = string.Join('\n', pwshSteps.Select(m => ScalarOf(m, "pwsh") ?? ""));

        var calls = Regex.Matches(code, Regex.Escape("Invoke-WebRequest"), Flags).Count;
        if (calls != 1)
        {
            problems.Add($"http: the web cmdlet occurs {calls} times, expected exactly 1");
        }

        foreach (var text in ForbiddenNetworkText.Where(t => code.Contains(t, StringComparison.OrdinalIgnoreCase)))
        {
            problems.Add($"http: '{text}' is another way to reach the network");
        }

        foreach (Match word in NetworkWord.Matches(code))
        {
            problems.Add($"http: '{word.Value}' is another way to reach the network");
        }

        var methods = MethodArgument.Matches(code).Select(m => m.Groups[1].Value).ToList();
        if (methods.Count == 0 || methods.Any(m => !string.Equals(m, "Get", StringComparison.OrdinalIgnoreCase)))
        {
            problems.Add($"method: every -Method must be Get and at least one must exist, found [{string.Join(", ", methods)}]");
        }

        if (!RedirectLimitZero.IsMatch(code))
        {
            problems.Add("redirect: the call does not pass -MaximumRedirection 0");
        }

        if (code.Contains("##vso[", StringComparison.Ordinal))
        {
            problems.Add("vso: a logging command is present");
        }

        foreach (var text in ForbiddenWriteText.Where(t => code.Contains(t, StringComparison.OrdinalIgnoreCase)))
        {
            problems.Add($"write: '{text}' could write or keep the response");
        }

        var bodyReads = BodyProperty.Matches(code).Count;
        if (bodyReads != 1)
        {
            problems.Add($"body: the response body property is read {bodyReads} times, expected exactly 1");
        }

        if (Macro.IsMatch(code))
        {
            problems.Add("macro: an Azure Pipelines macro is expanded into script text");
        }

        foreach (Match reference in EnvironmentReference.Matches(code))
        {
            var name = reference.Groups[1].Value;
            if (!AllowedEnvironmentNames.Contains(name, StringComparer.Ordinal))
            {
                problems.Add($"env: '{name}' is not on the exact-case allow-list");
            }
        }

        foreach (var problem in RepoHygieneTests.RemoteAccessProblems(yamlText))
        {
            problems.Add($"{RemoteTag}: {problem}");
        }

        return problems;
    }

    [Fact]
    public void Committed_probe_has_no_problems()
    {
        var problems = ProbeProblems(ProbeText());

        Assert.True(problems.Count == 0, "pipelines/uat-probe-phase03.yml problems:\n" + string.Join("\n", problems));
    }

    [Fact]
    public void Committed_probe_is_lf_only_and_ends_with_a_line_feed()
    {
        var path = ProbePath();
        Assert.True(File.Exists(path), "pipelines/uat-probe-phase03.yml is missing");

        var bytes = File.ReadAllBytes(path);

        Assert.DoesNotContain((byte)'\r', bytes);
        Assert.NotEmpty(bytes);
        Assert.Equal((byte)'\n', bytes[^1]);
    }

    public static TheoryData<string, string, string, string> NegativeCases => new()
    {
        // name, text to find in the committed file, replacement, expected rule tag
        { "self-hosted image label", "    vmImage: ubuntu-24.04\n", "    vmImage: self-hosted-agent\n", "image" },
        { "an environment name in lower case", "$env:BUILD_REASON", "$env:build_reason", "env" },
        { "an environment name that is not allowed", "$env:BUILD_REASON", "$env:BUILD_REASONS", "env" },
        {
            "the job token mapped into the git step as well",
            "    displayName: Probe test 9 - merge-commit parents, shallow state, origin ref (D-17)\n",
            "    displayName: Probe test 9 - merge-commit parents, shallow state, origin ref (D-17)\n    env:\n      SYSTEM_ACCESSTOKEN: $(System.AccessToken)\n",
            "token"
        },
        { "the job token mapping with another value", "SYSTEM_ACCESSTOKEN: $(System.AccessToken)", "SYSTEM_ACCESSTOKEN: abc", "token" },
        { "a checkout step", "  steps:\n", "  steps:\n  - checkout: self\n    fetchDepth: 0\n", "checkout" },
        { "a publish task", "  steps:\n", "  steps:\n  - task: PublishBuildArtifacts@1\n", "task" },
        { "a trigger on main", "trigger: none\n", "trigger: main\n", "trigger" },
        { "a duplicate step name", "    name: draft_facts\n", "    name: git_facts\n", "steps" },
        { "the call renamed to another web cmdlet", "Invoke-WebRequest -Uri", "Invoke-RestMethod -Uri", "http" },
        { "a second call", "$captured = @($ov)\n", "$captured = @($ov)\n          $null = Invoke-WebRequest -Uri $address\n", "http" },
        { "the method changed to a write", "-Method Get", "-Method Post", "method" },
        { "the redirection limit removed", "-MaximumRedirection 0 ", "", "redirect" },
        { "a logging command", "$nl = [string][char]10\n", "$nl = [string][char]10\n      Write-Output '##vso[task.setvariable variable=x]y'\n", "vso" },
        { "the body piped to a file", "$isJson = $false\n", "$isJson = $false\n          $response | Out-File probe.txt\n", "write" },
        { "the body printed", "$captured = @($ov)\n", "$captured = @($ov)\n          Write-Output $response.Content\n", "body" },
        { "a macro expanded into script text", "$nl = [string][char]10\n", "$nl = [string][char]10\n      $x = '$(Build.SourceVersion)'\n", "macro" },
    };

    [Theory]
    [MemberData(nameof(NegativeCases))]
    public void Each_probe_rule_fires_on_a_single_defect(string name, string find, string replace, string rule)
    {
        var baseline = ProbeText().ReplaceLineEndings("\n");
        var mutated = baseline.Replace(find, replace, StringComparison.Ordinal);
        Assert.NotEqual(baseline, mutated);

        var problems = ProbeProblems(mutated);

        Assert.True(
            problems.Any(p => p.StartsWith(rule + ":", StringComparison.Ordinal)),
            $"case '{name}' did not raise a '{rule}' problem; got: [{string.Join(" | ", problems)}]");
    }
}
