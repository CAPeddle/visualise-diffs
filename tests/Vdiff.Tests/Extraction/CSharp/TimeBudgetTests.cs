using Vdiff.Core;
using Vdiff.Core.Cli;
using Vdiff.Core.Config;
using Vdiff.Core.Extraction;
using Vdiff.Core.Extraction.CSharp;
using Vdiff.Core.Git;
using Vdiff.Core.Model;
using Vdiff.Core.Output;
using Vdiff.Core.Pipeline;
using Vdiff.Core.Scope;
using Vdiff.Tests.Support;

namespace Vdiff.Tests.Extraction.CSharp;

/// <summary>
/// The extraction time budget (D-02, R27, R-09, research Pitfall 15): over the soft budget the remaining C# projects
/// extract only their changed files, <c>syntax-only</c> with <c>time-budget</c>; at the hard budget the project in
/// progress is cancelled and degrades the same way; the run still publishes and exits 0 with one run note. The limits
/// reach the pipeline as <see cref="BudgetSettings"/> and the command line through its environment hook, so no test
/// changes the process environment that concurrent tests read. Every repository is synthetic (D-09).
/// </summary>
[Collection("sidecar")]
[Trait("Category", "Extractors")]
public class TimeBudgetTests
{
    readonly SidecarFixture _sidecar;

    public TimeBudgetTests(SidecarFixture sidecar) => _sidecar = sidecar;

    const string Project =
        "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n  </PropertyGroup>\n</Project>\n";

    static string Source(string space, string name, string body = "") =>
        $"namespace {space};\n\npublic class {name}\n{{\n{body}}}\n";

    static string Header(string member) => $"namespace shop {{\nclass Shape {{\npublic:\n    int {member}() const;\n}};\n}}\n";

    /// <summary>Two C# projects with a changed and an unchanged file each, and a changed C++ header.</summary>
    static (SyntheticRepo Repo, string BaseId, string HeadId) TwoProjectChange()
    {
        var repo = new SyntheticRepo();
        repo.Write("src/A/A.csproj", Project);
        repo.Write("src/A/Changed.cs", Source("Synthetic.A", "Changed"));
        repo.Write("src/A/Unchanged.cs", Source("Synthetic.A", "Unchanged"));
        repo.Write("src/B/B.csproj", Project);
        repo.Write("src/B/Changed.cs", Source("Synthetic.B", "Changed"));
        repo.Write("src/B/Unchanged.cs", Source("Synthetic.B", "Unchanged"));
        repo.Write("native/Shape.h", Header("area"));
        var baseId = repo.Commit("base");
        repo.Write("src/A/Changed.cs", Source("Synthetic.A", "Changed", "    public int Size;\n"));
        repo.Write("src/B/Changed.cs", Source("Synthetic.B", "Changed", "    public int Count() { return 1; }\n"));
        repo.Write("native/Shape.h", Header("perimeter"));
        return (repo, baseId, repo.Commit("head"));
    }

    PipelineResult Run(SyntheticRepo repo, string baseId, string headId, BudgetSettings settings)
    {
        using var workspace = TreeWorkspace.Create(Path.Combine(repo.Root, "trees"), _ => null);
        return TracerPipeline.Run(
            new GitObjectReader(repo.RepoDir),
            new TreeExporter(repo.RepoDir),
            baseId,
            headId,
            workspace.Roots,
            [],
            [],
            [new CppExtractor(_sidecar.Command, SidecarLimits.Default), new CSharpExtractor(ReferencePacks.FromEnvironment())],
            budgetSettings: settings);
    }

    static readonly string NoteForTwoProjects = CSharpExtractor.TimeBudgetNote(2);

    static void AssertDegradedToChangedFiles(PipelineResult result)
    {
        foreach (var model in new[] { result.Base, result.Head })
        {
            var files = model.Files.Where(f => f.Language == Languages.CSharp).OrderBy(f => f.Path, StringComparer.Ordinal).ToList();
            Assert.Equal(["src/A/Changed.cs", "src/B/Changed.cs"], files.Select(f => f.Path));
            Assert.All(files, f => Assert.Equal((Modes.SyntaxOnly, CSharpExtractor.ReasonTimeBudget), (f.Mode, f.FallbackReason)));
            Assert.Equal(
                ["class Synthetic.A.Changed", "class Synthetic.B.Changed"],
                model.Types.Where(t => t.Language == Languages.CSharp).Select(t => t.Id).Order(StringComparer.Ordinal));

            var language = Assert.Single(model.Extraction.Languages, l => l.Language == Languages.CSharp);
            Assert.Equal((Modes.SyntaxOnly, CSharpExtractor.ReasonTimeBudget, (int?)null), (language.Mode, language.FallbackReason, language.UnresolvedSymbols));

            // The C++ file is not touched by a C# budget.
            var native = Assert.Single(model.Files, f => f.Language == Languages.Cpp);
            Assert.Equal(("native/Shape.h", Modes.SyntaxOnly, (string?)null), (native.Path, native.Mode, native.FallbackReason));
        }

        Assert.Single(result.Notes, n => n == NoteForTwoProjects);
        Assert.Single(result.Head.Types, t => t.Language == Languages.Cpp);
    }

    [Fact]
    public void Past_the_soft_budget_each_project_is_extracted_from_its_changed_files_syntax_only()
    {
        var (repo, baseId, headId) = TwoProjectChange();
        using (repo)
        {
            var result = Run(repo, baseId, headId, new BudgetSettings(TimeSpan.Zero, TimeSpan.FromMinutes(10)));

            AssertDegradedToChangedFiles(result);
        }
    }

    [Fact]
    public void Past_the_hard_budget_the_same_result_follows_and_the_cpp_files_are_extracted_as_usual()
    {
        var (repo, baseId, headId) = TwoProjectChange();
        using (repo)
        {
            // The hard token is cancelled before any C# work starts.
            var result = Run(repo, baseId, headId, new BudgetSettings(TimeSpan.FromMinutes(3), TimeSpan.Zero));

            AssertDegradedToChangedFiles(result);
        }
    }

    [Fact]
    public void Inside_the_budget_nothing_degrades_and_there_is_no_note()
    {
        var (repo, baseId, headId) = TwoProjectChange();
        using (repo)
        {
            var result = Run(repo, baseId, headId, BudgetSettings.Default);

            Assert.DoesNotContain(result.Notes, n => n.Contains("time budget", StringComparison.Ordinal));
            var csharp = result.Head.Files.Where(f => f.Language == Languages.CSharp).ToList();
            Assert.Equal(4, csharp.Count);
            Assert.All(csharp, f => Assert.Equal(Modes.Semantic, f.Mode));
        }
    }

    static (int Exit, string Stdout, string Stderr) RunCli(SyntheticRepo repo, string baseId, string headId, Dictionary<string, string?> variables)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var hooks = new CliHooks(GetEnvironmentVariable: name => variables.TryGetValue(name, out var value) ? value : Environment.GetEnvironmentVariable(name));
        var exit = CliApp.Run(
            ["--repo", repo.RepoDir, "--base", baseId, "--head", headId, "--out", Path.Combine(repo.Root, "cli-out")],
            stdout,
            stderr,
            hooks);
        return (exit, stdout.ToString(), stderr.ToString());
    }

    [Theory]
    [InlineData(BudgetSettings.SoftVariable)]
    [InlineData(BudgetSettings.HardVariable)]
    public void Through_the_command_line_a_spent_budget_still_publishes_exits_0_and_prints_one_note(string variable)
    {
        var (repo, baseId, headId) = TwoProjectChange();
        using (repo)
        {
            var (exit, stdout, stderr) = RunCli(repo, baseId, headId, new() { [variable] = "0" });

            Assert.Equal((0, ""), (exit, stderr));
            Assert.Contains("vdiff: wrote ", stdout, StringComparison.Ordinal);
            Assert.Equal(1, Occurrences(stdout, NoteForTwoProjects));
        }
    }

    static int Occurrences(string text, string needle) =>
        (text.Length - text.Replace(needle, "", StringComparison.Ordinal).Length) / needle.Length;

    [Theory]
    [InlineData(BudgetSettings.SoftVariable, "-1")]
    [InlineData(BudgetSettings.SoftVariable, "abc")]
    [InlineData(BudgetSettings.HardVariable, "-1")]
    [InlineData(BudgetSettings.HardVariable, "abc")]
    [InlineData(BudgetSettings.HardVariable, "86401")]
    public void An_invalid_limit_exits_1_with_a_fixed_message_naming_the_variable(string variable, string value)
    {
        var (repo, baseId, headId) = TwoProjectChange();
        using (repo)
        {
            var (exit, stdout, stderr) = RunCli(repo, baseId, headId, new() { [variable] = value });

            Assert.Equal(1, exit);
            Assert.Equal($"vdiff: {variable} must be a whole number of seconds from 0 to 86400\n", stderr);
            Assert.DoesNotContain(value, stderr.Replace(variable, "", StringComparison.Ordinal), StringComparison.Ordinal);
            Assert.False(Directory.Exists(Path.Combine(repo.Root, "cli-out")));
            Assert.Equal("", stdout);
        }
    }

    [Fact]
    public void The_limits_default_to_three_and_ten_minutes_and_read_whole_seconds_with_zero_valid()
    {
        Assert.Equal(new BudgetSettings(TimeSpan.FromSeconds(180), TimeSpan.FromSeconds(600)), BudgetSettings.FromEnvironment(_ => null));
        Assert.Equal(BudgetSettings.Default, BudgetSettings.FromEnvironment(_ => ""));
        Assert.Equal(
            new BudgetSettings(TimeSpan.Zero, TimeSpan.FromSeconds(86_400)),
            BudgetSettings.FromEnvironment(n => n == BudgetSettings.SoftVariable ? "0" : n == BudgetSettings.HardVariable ? "86400" : null));
        Assert.Throws<VdiffException>(() => BudgetSettings.FromEnvironment(n => n == BudgetSettings.SoftVariable ? " 5" : null));
        Assert.Throws<VdiffException>(() => BudgetSettings.FromEnvironment(n => n == BudgetSettings.HardVariable ? "1.5" : null));
    }

    [Fact]
    public void A_started_budget_expires_by_its_limits_and_a_zero_limit_has_already_passed()
    {
        using var open = ExtractionBudget.Start(TimeSpan.FromHours(1), TimeSpan.FromHours(2));
        Assert.False(open.SoftExpired());
        Assert.False(open.Hard.IsCancellationRequested);

        using var spent = ExtractionBudget.Start(TimeSpan.Zero, TimeSpan.Zero);
        Assert.True(spent.SoftExpired());
        Assert.True(spent.Hard.IsCancellationRequested);
    }

    /// <summary>A tree with two projects, built by hand: the same on both sides, with a changed file and an unchanged one in each.</summary>
    static ExtractionSide HandBuiltSide(string root, ExtractionBudget budget)
    {
        var written = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var (project, name) in new[] { ("A", "Synthetic.A"), ("B", "Synthetic.B") })
        {
            Directory.CreateDirectory(Path.Combine(root, project));
            File.WriteAllText(Path.Combine(root, project, project + ".csproj"), Project);
            File.WriteAllText(Path.Combine(root, project, "Changed.cs"), Source(name, "Changed", "    public int Size;\n"));
            File.WriteAllText(Path.Combine(root, project, "Unchanged.cs"), Source(name, "Unchanged"));
            written[$"{project}/{project}.csproj"] = 1;
            written[$"{project}/Changed.cs"] = 1;
            written[$"{project}/Unchanged.cs"] = 1;
        }

        var config = EffectiveConfig.Defaults;
        return new ExtractionSide(
            "head", root, new ExportResult(root, written, []), ["A/Changed.cs", "B/Changed.cs"], config, new ScopeFilter(config, [".cs"]), budget);
    }

    [Fact]
    public void An_interrupted_extraction_never_yields_a_model_labelled_stronger_than_what_completed()
    {
        var root = Path.Combine(Path.GetTempPath(), "vdiff-budget-" + Guid.NewGuid().ToString("N"));
        try
        {
            // Control: with no budget the same trees are semantic, so the degradation below is the budget's doing.
            var control = HandBuiltSide(root, ExtractionBudget.None);
            var (controlBase, _) = new CSharpExtractor(ReferencePacks.FromEnvironment()).Extract(control with { Side = "base" }, control);
            Assert.Equal(4, controlBase.Files.Count);
            Assert.All(controlBase.Files, f => Assert.Equal(Modes.Semantic, f.Mode));

            // The soft check says no, and on its first call cancels the hard token: the first project's semantic work is interrupted.
            using var cancellation = new CancellationTokenSource();
            var calls = 0;
            var budget = new ExtractionBudget(
                cancellation.Token,
                () =>
                {
                    if (calls++ == 0)
                    {
                        cancellation.Cancel();
                    }

                    return false;
                });
            var side = HandBuiltSide(root, budget);

            var (baseOutput, headOutput) = new CSharpExtractor(ReferencePacks.FromEnvironment()).Extract(side with { Side = "base" }, side);

            AssertDegraded(baseOutput);
            AssertDegraded(headOutput);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void A_project_only_the_head_side_cannot_finish_is_degraded_on_the_base_side_too()
    {
        var root = Path.Combine(Path.GetTempPath(), "vdiff-budget-" + Guid.NewGuid().ToString("N"));
        try
        {
            // The base side's budget is open and the head side's hard token is already cancelled: the base side's semantic
            // result must not be output on its own, or base and head would disagree (research Pitfall 12).
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            var baseSide = HandBuiltSide(root, ExtractionBudget.None) with { Side = "base" };
            var headSide = HandBuiltSide(root, new ExtractionBudget(cancelled.Token, () => false));

            var (baseOutput, headOutput) = new CSharpExtractor(ReferencePacks.FromEnvironment()).Extract(baseSide, headSide);

            AssertDegraded(baseOutput);
            AssertDegraded(headOutput);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    static void AssertDegraded(ExtractorOutput output)
    {
        var files = output.Files.OrderBy(f => f.Path, StringComparer.Ordinal).ToList();
        Assert.Equal(["A/Changed.cs", "B/Changed.cs"], files.Select(f => f.Path));
        Assert.All(files, f => Assert.Equal((Modes.SyntaxOnly, CSharpExtractor.ReasonTimeBudget, (int?)null), (f.Mode, f.FallbackReason, f.UnresolvedSymbols)));
        Assert.Equal(["class Synthetic.A.Changed", "class Synthetic.B.Changed"], output.Types.Select(t => CSharpIds(t)).Order(StringComparer.Ordinal));
        Assert.Equal([CSharpExtractor.TimeBudgetNote(2)], output.Notes);
    }

    static string CSharpIds(ExtractedType type) => type.Kind + " " + type.Scope + "." + type.Name;
}
