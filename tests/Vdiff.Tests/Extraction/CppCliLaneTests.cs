using System.Text;
using System.Text.Json;
using Vdiff.Core.Cli;
using Vdiff.Core.Config;
using Vdiff.Core.Extraction;
using Vdiff.Core.Model;
using Vdiff.Tests.Fixtures;
using Vdiff.Tests.Support;

namespace Vdiff.Tests.Extraction;

/// <summary>
/// The C++/CLI lane (D-10, D-11 as amended, D-12; R-08, R-09) through the real CLI and the real sidecar: the
/// lane comes from the project's CLR support or the base config's <c>cpp_cli</c> globs, the scanner is labelled
/// <c>scanner</c>, and a sidecar that cannot scan CLR files stops the run. Every repository is synthetic (D-09).
/// </summary>
[Collection("sidecar")]
[Trait("Category", "Extractors")]
public class CppCliLaneTests
{
    static readonly JsonSerializerOptions ReadOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    static readonly string FakeSidecarPath = Path.Combine(
        AppContext.BaseDirectory, "Vdiff.FakeSidecar" + (OperatingSystem.IsWindows() ? ".exe" : ""));

    static T ReadJson<T>(string path) => JsonSerializer.Deserialize<T>(File.ReadAllText(path), ReadOptions)!;

    static string FixtureDirectory(string shape) => Path.Combine(RepoRoot.Find(), "tests", "fixtures", shape);

    sealed record Outcome(int ExitCode, string Stderr, ModelFile Base, ModelFile Head, string OutDir);

    static string Project(string clrSupport, params string[] items) =>
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
        "<Project xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\">\n" +
        $"  <PropertyGroup><CLRSupport>{clrSupport}</CLRSupport></PropertyGroup>\n" +
        "  <ItemGroup>" + string.Concat(items.Select(i => $"<ClInclude Include=\"{i}\" />")) + "</ItemGroup>\n" +
        "</Project>\n";

    /// <summary>Two commits that differ only in a trailing comment of <paramref name="header"/>, so it is a changed file on both sides.</summary>
    static (SyntheticRepo Repo, string BaseId, string HeadId) TwoCommits(
        string headerPath, string header, IReadOnlyDictionary<string, string>? others = null, string? config = null)
    {
        var repo = new SyntheticRepo();
        if (config is not null)
        {
            repo.Write(ConfigLoader.FileName, config);
        }

        foreach (var (path, content) in others ?? new Dictionary<string, string>())
        {
            repo.Write(path, content);
        }

        repo.Write(headerPath, header + "// base\n");
        var baseId = repo.Commit("base");
        repo.Write(headerPath, header + "// head\n");
        return (repo, baseId, repo.Commit("head"));
    }

    static Outcome Execute(SyntheticRepo repo, string baseId, string headId)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var exit = CliApp.Run(["--repo", repo.RepoDir, "--base", baseId, "--head", headId, "--out", repo.OutDir], stdout, stderr);
        return exit == 0
            ? new Outcome(
                exit, stderr.ToString(),
                ReadJson<ModelFile>(Path.Combine(repo.OutDir, "base.model.json")),
                ReadJson<ModelFile>(Path.Combine(repo.OutDir, "head.model.json")),
                repo.OutDir)
            : new Outcome(exit, stderr.ToString(), null!, null!, repo.OutDir);
    }

    static Outcome Run(string headerPath, string header, IReadOnlyDictionary<string, string>? others = null, string? config = null)
    {
        var (repo, baseId, headId) = TwoCommits(headerPath, header, others, config);
        using (repo)
        {
            var outcome = Execute(repo, baseId, headId);
            Assert.True(outcome.ExitCode == 0 && outcome.Stderr.Length == 0, $"exit {outcome.ExitCode}: {outcome.Stderr}");
            return outcome;
        }
    }

    static IReadOnlyDictionary<string, string> InteropProject(string clrSupport = "true") =>
        new Dictionary<string, string> { ["interop/Synthetic.Interop.vcxproj"] = Project(clrSupport, "mixed.h") };

    // ---- the cross-stack fixture (criterion 3) ----

    [Fact]
    public void Cross_stack_puts_the_wrapper_types_in_the_cpp_cli_lane_labelled_scanner_and_the_native_type_stays_cpp()
    {
        var fixture = FixtureLoader.Load(FixtureDirectory("cross-stack"), FixtureKind.Synthetic);
        var (repo, baseId, headId) = FixtureHarness.BuildSyntheticRepo(fixture);
        using (repo)
        {
            var outcome = Execute(repo, baseId, headId);
            Assert.True(outcome.ExitCode == 0 && outcome.Stderr.Length == 0, $"exit {outcome.ExitCode}: {outcome.Stderr}");

            foreach (var model in new[] { outcome.Base, outcome.Head })
            {
                var wrapper = Assert.Single(model.Types, t => t.Id == "class Synthetic::Interop::EngineWrapper");
                Assert.Equal(Languages.CppCli, wrapper.Language);
                Assert.Equal(Languages.Cpp, Assert.Single(model.Types, t => t.Id == "class synthetic::Engine").Language);
            }

            var events = Assert.Single(outcome.Head.Types, t => t.Id == "class Synthetic::Interop::EngineEvents");
            Assert.Equal(Languages.CppCli, events.Language);
            var payload = Assert.Single(events.Members);
            Assert.Equal(("payload", "gcroot<System::Object^> payload"), (payload.Key, payload.Signature));

            var file = Assert.Single(outcome.Head.Files, f => f.Path == "interop/EngineWrapper.h");
            Assert.Equal((Languages.CppCli, Modes.Scanner), (file.Language, file.Mode));
            var cppCli = Assert.Single(outcome.Head.Extraction.Languages, l => l.Language == Languages.CppCli);
            Assert.Equal(Modes.Scanner, cppCli.Mode);
            Assert.Equal(Modes.SyntaxOnly, Assert.Single(outcome.Head.Extraction.Languages, l => l.Language == Languages.Cpp).Mode);

            // The field is a gcroot of a type this model does not hold, so no edge exists on either side.
            Assert.Empty(outcome.Head.Edges);
            Assert.Empty(outcome.Base.Edges);
        }
    }

    // ---- fail closed on a stale sidecar (T-04-20) ----

    [Fact]
    public void A_response_without_the_clr_feature_for_a_request_that_sent_a_clr_file_exits_1_with_the_fixed_message_and_writes_nothing()
    {
        var (repo, baseId, headId) = TwoCommits(
            "mixed.h", "ref class A {};\n", new Dictionary<string, string> { ["a.vcxproj"] = Project("true", "mixed.h") });
        using (repo)
        {
            // The fake answers ok-empty: a valid response with no `features` entry, as an older sidecar would give.
            using var environment = new EnvironmentScope(new Dictionary<string, string?>
            {
                ["VDIFF_CPP_TS"] = FakeSidecarPath,
                ["FAKE_SIDECAR_MODE"] = "ok-empty",
            });

            var outcome = Execute(repo, baseId, headId);

            Assert.Equal(1, outcome.ExitCode);
            Assert.Contains(CppSidecar.MissingClrFeatureMessage, outcome.Stderr);
            Assert.Empty(Directory.GetFileSystemEntries(outcome.OutDir));
        }
    }

    [Fact]
    public void The_same_response_is_accepted_when_no_file_was_sent_as_clr()
    {
        var (repo, baseId, headId) = TwoCommits("plain.h", "class A {};\n");
        using (repo)
        {
            using var environment = new EnvironmentScope(new Dictionary<string, string?>
            {
                ["VDIFF_CPP_TS"] = FakeSidecarPath,
                ["FAKE_SIDECAR_MODE"] = "ok-empty",
            });

            var outcome = Execute(repo, baseId, headId);

            Assert.True(outcome.ExitCode == 0 && outcome.Stderr.Length == 0, $"exit {outcome.ExitCode}: {outcome.Stderr}");
        }
    }

    [Fact]
    public void A_response_that_lists_the_clr_feature_is_accepted_for_a_clr_request()
    {
        var response = CppSidecar.ParseResponse(
            Encoding.UTF8.GetBytes("{\"schema\":\"vdiff-cpp-ts/v0\",\"tree_sitter\":\"t\",\"tree_sitter_cpp\":\"c\",\"macros_blanked\":[],\"files\":[],\"features\":[\"clr\"]}"),
            1024);

        Assert.Equal(["clr"], response.Features);
    }

    [Fact]
    public void The_request_marks_only_the_clr_candidates_and_a_request_without_candidates_is_unchanged()
    {
        SidecarInput[] files = [new("a.h", Encoding.UTF8.GetBytes("x")), new("b.h", Encoding.UTF8.GetBytes("y"))];

        var marked = Encoding.UTF8.GetString(CppSidecar.BuildRequest(files, [], TimeSpan.FromSeconds(1), new HashSet<string> { "b.h" }));
        Assert.Contains("{\"path\":\"a.h\",\"len\":1},{\"path\":\"b.h\",\"len\":1,\"clr\":true}", marked);

        Assert.Equal(
            CppSidecar.BuildRequest(files, [], TimeSpan.FromSeconds(1)),
            CppSidecar.BuildRequest(files, [], TimeSpan.FromSeconds(1), new HashSet<string>()));
        Assert.DoesNotContain("clr", Encoding.UTF8.GetString(CppSidecar.BuildRequest(files, [], TimeSpan.FromSeconds(1))));
    }
}
