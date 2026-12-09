using System.Text.Json;
using Vdiff.Core.Cli;
using Vdiff.Core.Config;
using Vdiff.Core.Model;
using Vdiff.Tests.Support;

namespace Vdiff.Tests.Config;

/// <summary>
/// R-03: the default exclusions and the <c>exclude</c> globs, as a pure path classification and through the
/// real command line and sidecar. An excluded changed file is counted in one fixed stdout line and is never
/// extracted or listed as unmodelled; every rule can be turned off from the base commit's config.
/// </summary>
[Collection("sidecar")]
[Trait("Category", "Extractors")]
public class DefaultExclusionTests
{
    static readonly JsonSerializerOptions ReadOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    static readonly DefaultExclusionSet AllOff = new(false, false, false, false, false);

    static readonly string[] NoGlobs = [];

    [Theory]
    [InlineData("tests/a.h", "tests")]
    [InlineData("src/Foo.Tests/x.cs", "tests")]
    [InlineData("src/UnitTests/y.h", "tests")]
    [InlineData("Test/z.h", "tests")]
    [InlineData("Form1.Designer.cs", "designer")]
    [InlineData("ui/Form1.designer.CS", "designer")]
    [InlineData("Api.g.cs", "generated")]
    [InlineData("x.generated.cs", "generated")]
    [InlineData("Obj.g.i.cs", "generated")]
    [InlineData("TemporaryGeneratedFile_1.cs", "generated")]
    [InlineData("msg.pb.h", "generated")]
    [InlineData("msg.pb.cc", "generated")]
    [InlineData("moc_window.cpp", "generated")]
    [InlineData("types_generated.h", "generated")]
    [InlineData("types.generated.h", "generated")]
    [InlineData("build/bin/a.h", "build-output")]
    [InlineData("obj/x.cs", "build-output")]
    [InlineData("out/x64/a.h", "build-output")]
    [InlineData("out/Win32/a.h", "build-output")]
    [InlineData("third_party/z.h", "vendored")]
    [InlineData("web/dist/a.h", "vendored")]
    [InlineData("src/vendor/a.h", "vendored")]
    public void A_default_rule_names_the_path_it_excludes(string path, string rule) =>
        Assert.Equal(rule, DefaultExclusions.Classify(path, DefaultExclusionSet.AllOn, NoGlobs));

    [Theory]
    [InlineData("contest/a.h")]
    [InlineData("src/latest.h")]
    [InlineData("src/a.h")]
    [InlineData("src/testing.h")]
    [InlineData("src/Binary/a.h")]
    [InlineData("include/shop/export.h")]
    public void A_path_no_rule_matches_is_not_excluded(string path) =>
        Assert.Null(DefaultExclusions.Classify(path, DefaultExclusionSet.AllOn, NoGlobs));

    [Theory]
    [InlineData("tests/a.h")]
    [InlineData("src/Foo.Tests/x.cs")]
    [InlineData("Form1.Designer.cs")]
    [InlineData("Api.g.cs")]
    [InlineData("msg.pb.h")]
    [InlineData("build/bin/a.h")]
    [InlineData("third_party/z.h")]
    public void With_every_switch_off_no_default_rule_applies(string path) =>
        Assert.Null(DefaultExclusions.Classify(path, AllOff, NoGlobs));

    [Fact]
    public void The_first_matching_rule_in_order_names_the_path()
    {
        Assert.Equal("tests", DefaultExclusions.Classify("tests/Form1.Designer.cs", DefaultExclusionSet.AllOn, NoGlobs));
        Assert.Equal("designer", DefaultExclusions.Classify("obj/Form1.Designer.cs", DefaultExclusionSet.AllOn, NoGlobs));
        Assert.Equal("build-output", DefaultExclusions.Classify("obj/third_party/a.h", DefaultExclusionSet.AllOn, NoGlobs));
    }

    [Fact]
    public void An_exclude_glob_names_config_exclude_even_with_every_default_off()
    {
        string[] globs = ["**/legacy/**"];

        Assert.Equal("config-exclude", DefaultExclusions.Classify("src/legacy/a.h", AllOff, globs));
        Assert.Null(DefaultExclusions.Classify("src/modern/a.h", AllOff, globs));
        Assert.Equal("tests", DefaultExclusions.Classify("tests/legacy/a.h", DefaultExclusionSet.AllOn, globs));
    }

    [Fact]
    public void The_exclusion_line_lists_non_zero_rules_in_rule_order_and_never_a_path()
    {
        var counts = new Dictionary<string, int> { ["vendored"] = 3, ["tests"] = 1, ["designer"] = 0 };

        Assert.Equal(
            "vdiff: 4 changed file(s) excluded by scope rules (tests 1, vendored 3)\n",
            DefaultExclusions.ExclusionLine(counts));
        Assert.Equal("", DefaultExclusions.ExclusionLine(new Dictionary<string, int>()));
    }

    [Fact]
    public void An_include_glob_does_not_override_a_default_exclusion()
    {
        var config = EffectiveConfig.Defaults with { Include = ["tests/**"] };
        var scope = new Vdiff.Core.Scope.ScopeFilter(config, [".h"]);

        var decision = scope.Decide("tests/a.h");

        Assert.False(decision.InScope);
        Assert.Equal("tests", decision.Rule);
    }

    [Fact]
    public void A_path_outside_the_extensions_or_the_include_globs_has_no_rule()
    {
        var config = EffectiveConfig.Defaults with { Include = ["src/**"] };
        var scope = new Vdiff.Core.Scope.ScopeFilter(config, [".h"]);

        Assert.Equal(new Vdiff.Core.Scope.ScopeDecision(false, null), scope.Decide("tests/readme.md"));
        Assert.Equal(new Vdiff.Core.Scope.ScopeDecision(false, null), scope.Decide("tests/a.h"));
        Assert.Equal(new Vdiff.Core.Scope.ScopeDecision(true, null), scope.Decide("src/a.h"));
    }

    static string Header(string name, params string[] fields) =>
        $"#pragma once\nstruct {name} {{\n" + string.Concat(fields.Select(f => $"    int {f};\n")) + "};\n";

    static (string BaseId, string HeadId) BuildRepo(SyntheticRepo repo, string? config)
    {
        if (config is not null)
        {
            repo.Write(ConfigLoader.FileName, config);
        }

        repo.Write("src/a.h", Header("A", "x"));
        repo.Write("tests/b.h", Header("B", "x"));
        var baseId = repo.Commit("base");
        repo.Write("src/a.h", Header("A", "x", "y"));
        repo.Write("tests/b.h", Header("B", "x", "y"));
        var headId = repo.Commit("head");
        return (baseId, headId);
    }

    static int RunCli(SyntheticRepo repo, string baseId, string headId, string outDir, out string stdout, out string stderr)
    {
        using var outWriter = new StringWriter();
        using var errWriter = new StringWriter();
        string[] args = ["--repo", repo.RepoDir, "--base", baseId, "--head", headId, "--out", outDir];
        var exit = CliApp.Run(args, outWriter, errWriter);
        stdout = outWriter.ToString();
        stderr = errWriter.ToString();
        return exit;
    }

    static ModelFile ReadModel(string dir, string side) =>
        JsonSerializer.Deserialize<ModelFile>(File.ReadAllText(Path.Combine(dir, side + ".model.json")), ReadOptions)!;

    const string TestsExclusionLine = "vdiff: 1 changed file(s) excluded by scope rules (tests 1)\n";

    [Fact]
    public void A_changed_test_header_is_not_extracted_not_unmodelled_and_counted_once()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = BuildRepo(repo, null);

        var exit = RunCli(repo, baseId, headId, repo.OutDir, out var stdout, out var stderr);

        Assert.Equal(0, exit);
        Assert.Equal("", stderr);
        foreach (var side in new[] { "base", "head" })
        {
            var model = ReadModel(repo.OutDir, side);
            Assert.Equal(["src/a.h"], model.Files.Select(f => f.Path));
            Assert.DoesNotContain(model.Unmodelled, u => u.Path == "tests/b.h");
            Assert.Empty(model.Unmodelled);
        }

        Assert.Equal(1, CountOccurrences(stdout, TestsExclusionLine));
        Assert.DoesNotContain("tests/b.h", stdout);
    }

    [Fact]
    public void Turning_the_tests_rule_off_in_the_base_config_extracts_both_files_and_prints_no_line()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = BuildRepo(repo, "default_exclusions:\n  tests: false\n");

        var exit = RunCli(repo, baseId, headId, repo.OutDir, out var stdout, out var stderr);

        Assert.Equal(0, exit);
        Assert.Equal("", stderr);
        Assert.Equal(["src/a.h", "tests/b.h"], ReadModel(repo.OutDir, "head").Files.Select(f => f.Path));
        Assert.DoesNotContain("excluded by scope rules", stdout);
    }

    [Fact]
    public void An_exclude_glob_in_the_base_config_is_counted_under_config_exclude()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = BuildRepo(repo, "exclude: [\"src/**\"]\n");

        var exit = RunCli(repo, baseId, headId, repo.OutDir, out var stdout, out _);

        Assert.Equal(0, exit);
        Assert.Contains("vdiff: 2 changed file(s) excluded by scope rules (tests 1, config-exclude 1)\n", stdout);
        Assert.Empty(ReadModel(repo.OutDir, "head").Files);
    }

    [Fact]
    public void Two_runs_over_the_same_commits_give_byte_identical_models_and_the_same_line()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = BuildRepo(repo, null);
        var secondOut = Path.Combine(repo.Root, "out-second");
        Directory.CreateDirectory(secondOut);

        Assert.Equal(0, RunCli(repo, baseId, headId, repo.OutDir, out var firstStdout, out _));
        Assert.Equal(0, RunCli(repo, baseId, headId, secondOut, out var secondStdout, out _));

        foreach (var side in new[] { "base", "head" })
        {
            Assert.Equal(
                File.ReadAllBytes(Path.Combine(repo.OutDir, side + ".model.json")),
                File.ReadAllBytes(Path.Combine(secondOut, side + ".model.json")));
        }

        Assert.Equal(1, CountOccurrences(firstStdout, TestsExclusionLine));
        Assert.Equal(1, CountOccurrences(secondStdout, TestsExclusionLine));
    }

    static int CountOccurrences(string text, string needle)
    {
        var count = 0;
        for (var i = text.IndexOf(needle, StringComparison.Ordinal); i >= 0; i = text.IndexOf(needle, i + needle.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
}
