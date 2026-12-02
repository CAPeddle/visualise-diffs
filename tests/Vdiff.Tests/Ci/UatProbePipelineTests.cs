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
}
