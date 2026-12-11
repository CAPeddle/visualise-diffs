using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Vdiff.Core.Extraction;
using Vdiff.Core.Extraction.CSharp;
using Vdiff.Core.Git;
using Vdiff.Core.Model;
using Vdiff.Core.Output;
using Vdiff.Core.Pipeline;
using Vdiff.Tests.Fixtures;
using Vdiff.Tests.Support;

namespace Vdiff.Tests.Extraction.CSharp;

/// <summary>
/// Which C# projects a change touches, what a project's compilation sees and what the model leaves out (D-01,
/// research Pitfalls 7 and 9). Every repository is synthetic (D-09) and is run through the real pipeline with the
/// real Roslyn extractor. The sources avoid records, enums, delegates and explicit interface members so these
/// tests do not depend on how far the syntax walker has come.
/// </summary>
[Collection("sidecar")]
[Trait("Category", "Extractors")]
public class CSharpProjectScopeTests
{
    /// <summary>Delegates to an extractor and keeps what it returned, so a test can read what the model has no field for.</summary>
    sealed class CapturingExtractor(IExtractor inner) : IExtractor
    {
        public (ExtractorOutput Base, ExtractorOutput Head)? Outputs { get; private set; }

        public string Name => inner.Name;

        public IReadOnlyCollection<string> Extensions => inner.Extensions;

        public ExtractorRun Run => inner.Run;

        public (ExtractorOutput Base, ExtractorOutput Head) Extract(ExtractionSide baseSide, ExtractionSide headSide) =>
            (Outputs = inner.Extract(baseSide, headSide)).Value;
    }

    sealed record Run(PipelineResult Result, ExtractorOutput BaseOutput, ExtractorOutput HeadOutput);

    static string Sdk(string framework = "net10.0", string items = "", string properties = "") =>
        $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{framework}</TargetFramework>\n{properties}  </PropertyGroup>\n{items}</Project>\n";

    static string Props(string version) =>
        $"<Project>\n  <PropertyGroup>\n    <Version>{version}</Version>\n  </PropertyGroup>\n</Project>\n";

    static string Source(string space, string name, string body = "") =>
        $"namespace {space};\n\npublic class {name}\n{{\n{body}}}\n";

    static Run Execute(SyntheticRepo repo, string baseId, string headId)
    {
        using var workspace = TreeWorkspace.Create(Path.Combine(repo.Root, "trees"), _ => null);
        var extractor = new CapturingExtractor(new CSharpExtractor(ReferencePacks.FromEnvironment()));
        var result = TracerPipeline.Run(
            new GitObjectReader(repo.RepoDir), new TreeExporter(repo.RepoDir), baseId, headId, workspace.Roots, [], [], [extractor]);
        var (baseOutput, headOutput) = extractor.Outputs!.Value;
        return new Run(result, baseOutput, headOutput);
    }

    static List<string> CSharpFiles(ModelFile model) =>
        [.. model.Files.Where(f => f.Language == Languages.CSharp).Select(f => f.Path).Order(StringComparer.Ordinal)];

    [Fact]
    public void A_changed_directory_build_props_touches_every_project_under_it_and_the_diff_shows_no_type_change()
    {
        using var repo = new SyntheticRepo();
        repo.Write("src/Directory.Build.props", Props("1"));
        repo.Write("src/A/A.csproj", Sdk());
        repo.Write("src/A/A1.cs", Source("Synthetic.A", "A1", "    public int Size;\n"));
        repo.Write("src/B/B.csproj", Sdk());
        repo.Write("src/B/B1.cs", Source("Synthetic.B", "B1", "    public int Count() { return 1; }\n"));
        repo.Write("other/Other.csproj", Sdk());
        repo.Write("other/O1.cs", Source("Synthetic.Other", "O1"));
        var baseId = repo.Commit("base");
        repo.Write("src/Directory.Build.props", Props("2"));
        var headId = repo.Commit("head");

        var run = Execute(repo, baseId, headId);

        // Both projects under the props file are extracted whole on both sides; the project outside it is not.
        Assert.Equal(["src/A/A1.cs", "src/B/B1.cs"], CSharpFiles(run.Result.Base));
        Assert.Equal(["src/A/A1.cs", "src/B/B1.cs"], CSharpFiles(run.Result.Head));
        Assert.Equal(
            ["class Synthetic.A.A1", "class Synthetic.B.B1"],
            run.Result.Head.Types.Select(t => t.Id).Order(StringComparer.Ordinal));
        Assert.Empty(run.Result.Diff.Types);
    }

    [Fact]
    public void A_changed_project_file_touches_only_that_project()
    {
        using var repo = new SyntheticRepo();
        repo.Write("src/A/A.csproj", Sdk());
        repo.Write("src/A/A1.cs", Source("Synthetic.A", "A1"));
        repo.Write("src/B/B.csproj", Sdk());
        repo.Write("src/B/B1.cs", Source("Synthetic.B", "B1"));
        var baseId = repo.Commit("base");
        repo.Write("src/A/A.csproj", Sdk(items: "  <ItemGroup>\n    <None Include=\"notes.txt\" />\n  </ItemGroup>\n"));
        var headId = repo.Commit("head");

        var run = Execute(repo, baseId, headId);

        Assert.Equal(["src/A/A1.cs"], CSharpFiles(run.Result.Base));
        Assert.Equal(["src/A/A1.cs"], CSharpFiles(run.Result.Head));
    }

    [Fact]
    public void A_props_file_that_appears_in_head_touches_the_projects_under_it()
    {
        using var repo = new SyntheticRepo();
        repo.Write("src/A/A.csproj", Sdk());
        repo.Write("src/A/A1.cs", Source("Synthetic.A", "A1"));
        var baseId = repo.Commit("base");
        repo.Write("src/Directory.Build.props", Props("1"));
        var headId = repo.Commit("head");

        var run = Execute(repo, baseId, headId);

        Assert.Equal(["src/A/A1.cs"], CSharpFiles(run.Result.Base));
        Assert.Equal(["src/A/A1.cs"], CSharpFiles(run.Result.Head));
    }

    [Fact]
    public void A_changed_file_no_project_owns_is_extracted_syntax_only_with_the_no_project_reason_and_its_types()
    {
        using var repo = new SyntheticRepo();
        repo.Write("src/A/A.csproj", Sdk());
        repo.Write("src/A/A1.cs", Source("Synthetic.A", "A1"));
        repo.Write("tools/Loose.cs", Source("Synthetic.Tools", "Loose"));
        var baseId = repo.Commit("base");
        repo.Write("tools/Loose.cs", Source("Synthetic.Tools", "Loose", "    public int Size;\n"));
        var headId = repo.Commit("head");

        var run = Execute(repo, baseId, headId);

        var file = Assert.Single(run.Result.Head.Files);
        Assert.Equal(("tools/Loose.cs", Languages.CSharp, Modes.SyntaxOnly, CSharpExtractor.ReasonNoProject), (file.Path, file.Language, file.Mode, file.FallbackReason));
        Assert.Equal("Size", Assert.Single(Assert.Single(run.Result.Head.Types).Members).Key);
    }

    [Fact]
    public void The_csharp_projects_globs_restrict_the_candidate_projects_and_the_rest_read_as_no_project()
    {
        using var repo = new SyntheticRepo();
        repo.Write(".visualise-diffs.yml", "csharp:\n  projects:\n    - \"src/A/**\"\n");
        repo.Write("src/A/A.csproj", Sdk());
        repo.Write("src/A/A1.cs", Source("Synthetic.A", "A1"));
        repo.Write("src/B/B.csproj", Sdk());
        repo.Write("src/B/B1.cs", Source("Synthetic.B", "B1"));
        repo.Write("src/B/B2.cs", Source("Synthetic.B", "B2"));
        var baseId = repo.Commit("base");
        repo.Write("src/A/A1.cs", Source("Synthetic.A", "A1", "    public int Size;\n"));
        repo.Write("src/B/B1.cs", Source("Synthetic.B", "B1", "    public int Size;\n"));
        var headId = repo.Commit("head");

        var run = Execute(repo, baseId, headId);

        var files = run.Result.Head.Files.OrderBy(f => f.Path, StringComparer.Ordinal).ToList();
        Assert.Equal(["src/A/A1.cs", "src/B/B1.cs"], files.Select(f => f.Path));
        Assert.Null(files[0].FallbackReason);
        Assert.Equal(CSharpExtractor.ReasonNoProject, files[1].FallbackReason);
        Assert.Equal(Modes.SyntaxOnly, files[1].Mode);
    }

    static (string BaseId, string HeadId) BuildDesignerRepo(SyntheticRepo repo, string config)
    {
        if (config.Length > 0)
        {
            repo.Write(".visualise-diffs.yml", config);
        }

        repo.Write("src/A/A.csproj", Sdk());
        repo.Write("src/A/Form1.cs", Source("Synthetic.A", "Form1", "    public Widget W;\n").Replace("public class", "public partial class"));
        repo.Write("src/A/Form1.Designer.cs", Source("Synthetic.A", "Form1", "    private int count;\n").Replace("public class", "public partial class"));
        repo.Write("src/A/Gen.cs", "// <auto-generated/>\n" + Source("Synthetic.A", "Widget", "    public int Size;\n"));
        var baseId = repo.Commit("base");
        repo.Write("src/A/Form1.cs", Source("Synthetic.A", "Form1", "    public Widget W;\n    public int Added;\n").Replace("public class", "public partial class"));
        return (baseId, repo.Commit("head"));
    }

    [Fact]
    public void Designer_and_generated_files_are_compiled_but_leave_no_file_type_or_member_in_the_model()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = BuildDesignerRepo(repo, "");

        var run = Execute(repo, baseId, headId);

        foreach (var (model, output) in new[] { (run.Result.Base, run.BaseOutput), (run.Result.Head, run.HeadOutput) })
        {
            Assert.Equal(["src/A/Form1.cs"], CSharpFiles(model));
            var form = Assert.Single(model.Types);
            Assert.Equal("class Synthetic.A.Form1", form.Id);
            Assert.Equal("src/A/Form1.cs", form.File);
            Assert.DoesNotContain(form.Members, m => m.Key == "count");

            // No type's file, files or the extractor's own records name either excluded path.
            Assert.All(model.Types, t => Assert.DoesNotContain(t.Files ?? [], f => f != "src/A/Form1.cs"));
            Assert.DoesNotContain(output.Files, f => f.Path != "src/A/Form1.cs");
            Assert.DoesNotContain(output.Types, t => t.File != "src/A/Form1.cs");

            // The generated half still helps the compilation: Widget resolves, so nothing is unresolved.
            Assert.Equal(0, Assert.Single(output.Files).UnresolvedSymbols);
        }
    }

    [Fact]
    public void With_the_designer_and_generated_rules_off_both_files_are_modelled()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = BuildDesignerRepo(repo, "default_exclusions:\n  designer: false\n  generated: false\n");

        var run = Execute(repo, baseId, headId);

        Assert.Equal(["src/A/Form1.Designer.cs", "src/A/Form1.cs", "src/A/Gen.cs"], CSharpFiles(run.Result.Head));
        Assert.Contains(run.Result.Head.Types, t => t.Name == "Widget");
    }

    [Fact]
    public void A_changed_file_the_generated_code_marker_excludes_is_counted_in_a_run_note_without_its_path()
    {
        const string note = "vdiff: 1 changed C# file(s) excluded by a generated-code marker (generated rule)\n";
        const string marker = "// <auto-generated/>\n";

        // A new head file with the marker (config written before the base commit: it is read from the base tree only).
        foreach (var (config, counted) in new[] { ("", true), ("default_exclusions:\n  generated: false\n", false) })
        {
            using var repo = new SyntheticRepo();
            if (config.Length > 0)
            {
                repo.Write(".visualise-diffs.yml", config);
            }

            repo.Write("src/A/A.csproj", Sdk());
            repo.Write("src/A/Form1.cs", Source("Synthetic.A", "Form1"));
            var baseId = repo.Commit("base");
            repo.Write("src/A/New.cs", marker + Source("Synthetic.A", "Fresh"));
            var headId = repo.Commit("head");

            var run = Execute(repo, baseId, headId);

            Assert.Equal(run.BaseOutput.Notes, run.HeadOutput.Notes);
            Assert.DoesNotContain(run.Result.Notes, n => n.Contains("New.cs"));
            if (counted)
            {
                Assert.Contains(note, run.Result.Notes);
                Assert.DoesNotContain("src/A/New.cs", CSharpFiles(run.Result.Head));
            }
            else
            {
                Assert.DoesNotContain(run.Result.Notes, n => n.Contains("(generated rule)"));
                Assert.Contains("src/A/New.cs", CSharpFiles(run.Result.Head));
            }
        }

        // A changed file with the marker on both sides is counted once, not once per side.
        using (var repo = new SyntheticRepo())
        {
            repo.Write("src/A/A.csproj", Sdk());
            repo.Write("src/A/Gen.cs", marker + Source("Synthetic.A", "Gen", "    public int Size;\n"));
            var baseId = repo.Commit("base");
            repo.Write("src/A/Gen.cs", marker + Source("Synthetic.A", "Gen", "    public int Size;\n    public int Added;\n"));
            var headId = repo.Commit("head");

            var run = Execute(repo, baseId, headId);

            Assert.Equal(run.BaseOutput.Notes, run.HeadOutput.Notes);
            Assert.Contains(note, run.Result.Notes);
            Assert.DoesNotContain(run.Result.Notes, n => n.Contains("Gen.cs"));
        }

        // An unchanged marker file in a touched project is not a change the PR made: nothing is counted.
        using (var repo = new SyntheticRepo())
        {
            var (baseId, headId) = BuildDesignerRepo(repo, "");

            var run = Execute(repo, baseId, headId);

            Assert.DoesNotContain(run.Result.Notes, n => n.Contains("(generated rule)"));
        }
    }

    [Fact]
    public void A_test_project_is_not_extracted_unless_the_tests_rule_is_off()
    {
        foreach (var (config, extracted) in new[] { ("", false), ("default_exclusions:\n  tests: false\n", true) })
        {
            using var repo = new SyntheticRepo();
            if (config.Length > 0)
            {
                repo.Write(".visualise-diffs.yml", config);
            }

            // One project is a test project by its folder, the other by its name alone.
            repo.Write("src/A.Tests/A.Tests.csproj", Sdk());
            repo.Write("src/A.Tests/T1.cs", Source("Synthetic.A", "T1"));
            repo.Write("lib/Core.Tests.csproj", Sdk());
            repo.Write("lib/X1.cs", Source("Synthetic.Core", "X1"));
            var baseId = repo.Commit("base");
            repo.Write("src/A.Tests/T1.cs", Source("Synthetic.A", "T1", "    public int Size;\n"));
            repo.Write("lib/X1.cs", Source("Synthetic.Core", "X1", "    public int Size;\n"));
            var headId = repo.Commit("head");

            var run = Execute(repo, baseId, headId);

            if (extracted)
            {
                Assert.Equal(["lib/X1.cs", "src/A.Tests/T1.cs"], CSharpFiles(run.Result.Head));
                Assert.DoesNotContain(run.Result.Head.Files, f => f.FallbackReason == CSharpExtractor.ReasonNoProject);
            }
            else
            {
                // Not extracted, and not read as a project-less file either; the one changed file the rule took out is counted.
                Assert.DoesNotContain(run.Result.Head.Files, f => f.Language == Languages.CSharp);
                Assert.Empty(run.Result.Head.Types);
                Assert.Contains("vdiff: 1 changed C# file(s) in test projects skipped (tests rule)\n", run.Result.Notes);
            }
        }
    }

    [Fact]
    public void A_file_in_two_touched_projects_is_output_once_under_the_first_project_and_compiled_in_both()
    {
        using var repo = new SyntheticRepo();
        repo.Write("shared/Common.cs", Source("Synthetic.Shared", "Common"));
        var link = "  <ItemGroup>\n    <Compile Include=\"..\\..\\shared\\Common.cs\" />\n  </ItemGroup>\n";
        repo.Write("src/A/A.csproj", Sdk(items: link));
        repo.Write("src/A/A1.cs", Source("Synthetic.A", "A1"));
        repo.Write("src/B/B.csproj", Sdk(items: link));
        repo.Write("src/B/B1.cs", "using Synthetic.Shared;\n\nnamespace Synthetic.B;\n\npublic class B1\n{\n    public Common Link;\n}\n");
        repo.Write("src/B/B2.cs", "using Synthetic.Shared;\n\nnamespace Synthetic.B;\n\npublic class B2 : Common\n{\n}\n");
        var baseId = repo.Commit("base");
        repo.Write("shared/Common.cs", Source("Synthetic.Shared", "Common", "    public int Size;\n"));
        var headId = repo.Commit("head");

        var run = Execute(repo, baseId, headId);

        foreach (var (model, output) in new[] { (run.Result.Base, run.BaseOutput), (run.Result.Head, run.HeadOutput) })
        {
            Assert.Equal(["shared/Common.cs", "src/A/A1.cs", "src/B/B1.cs", "src/B/B2.cs"], CSharpFiles(model));
            Assert.Single(model.Types, t => t.Id == "class Synthetic.Shared.Common");
            Assert.Empty(model.Duplicates);

            // B still compiles the shared file, so the field type in B1 resolves, and B2's base resolves to the
            // shared type the model holds (output under A) although B does not output the file.
            Assert.Equal(0, output.Files.Single(f => f.Path == "src/B/B1.cs").UnresolvedSymbols);
            var edge = Assert.Single(model.Edges, e => e.From.Id == "class Synthetic.B.B2");
            Assert.Equal(new TypeRef(Languages.CSharp, "class Synthetic.Shared.Common"), edge.To);
        }
    }

    static int Unresolved(ExtractorOutput output, string path) => output.Files.Single(f => f.Path == path).UnresolvedSymbols!.Value;

    [Fact]
    public void Implicit_usings_reach_the_compilation_and_the_synthetic_file_is_never_output()
    {
        foreach (var (properties, expected) in new[] { ("    <ImplicitUsings>enable</ImplicitUsings>\n", 0), ("", 1) })
        {
            using var repo = new SyntheticRepo();
            repo.Write("lib/Lib.csproj", Sdk(properties: properties));
            repo.Write("lib/A.cs", Source("Synthetic.Lib", "A"));
            var baseId = repo.Commit("base");
            repo.Write("lib/A.cs", Source("Synthetic.Lib", "A", "    public List<int> Items;\n"));
            var headId = repo.Commit("head");

            var run = Execute(repo, baseId, headId);

            // List<> resolves only with the SDK's generated global usings; nothing but the real file is listed.
            Assert.Equal(expected, Unresolved(run.HeadOutput, "lib/A.cs"));
            Assert.Equal(["lib/A.cs"], CSharpFiles(run.Result.Head));
            Assert.Equal("class Synthetic.Lib.A", Assert.Single(run.Result.Head.Types).Id);
        }
    }

    [Fact]
    public void A_using_item_in_the_project_file_reaches_the_compilation()
    {
        using var repo = new SyntheticRepo();
        repo.Write("lib/Lib.csproj", Sdk(items: "  <ItemGroup>\n    <Using Include=\"System.Collections.Generic\" />\n  </ItemGroup>\n"));
        repo.Write("lib/A.cs", Source("Synthetic.Lib", "A"));
        var baseId = repo.Commit("base");
        repo.Write("lib/A.cs", Source("Synthetic.Lib", "A", "    public List<int> Items;\n"));
        var headId = repo.Commit("head");

        var run = Execute(repo, baseId, headId);

        Assert.Equal(0, Unresolved(run.HeadOutput, "lib/A.cs"));
    }

    [Fact]
    public void The_framework_symbols_reach_the_parse_so_the_conditional_member_follows_the_target()
    {
        const string Body = "#if NETFRAMEWORK\n    public int Legacy;\n#endif\n#if NET\n    public int Modern;\n#endif\n";
        foreach (var (framework, member) in new[] { ("net48", "Legacy"), ("net10.0", "Modern") })
        {
            using var repo = new SyntheticRepo();
            repo.Write("lib/Lib.csproj", Sdk(framework));
            repo.Write("lib/A.cs", Source("Synthetic.Lib", "A"));
            var baseId = repo.Commit("base");
            repo.Write("lib/A.cs", Source("Synthetic.Lib", "A", Body));
            var headId = repo.Commit("head");

            var run = Execute(repo, baseId, headId);

            // Only the member is asserted: the mode of a net48 project depends on which reference packs are cached.
            Assert.Equal([member], Assert.Single(run.Result.Head.Types).Members.Select(m => m.Key));
        }
    }

    [Theory]
    [InlineData("9.0", LanguageVersion.CSharp9)]
    [InlineData("12", LanguageVersion.CSharp12)]
    [InlineData("latest", LanguageVersion.Latest)]
    [InlineData("preview", LanguageVersion.Preview)]
    [InlineData("not-a-version", LanguageVersion.Latest)]
    [InlineData(null, LanguageVersion.Latest)]
    public void The_language_version_property_becomes_the_parse_option_and_the_defines_travel_with_it(string? value, LanguageVersion expected)
    {
        var options = CSharpExtractor.ParseOptions(["DEBUG", "NET10_0"], value);

        Assert.Equal(expected, options.SpecifiedLanguageVersion);
        Assert.Equal(["DEBUG", "NET10_0"], options.PreprocessorSymbolNames);
    }

    [Theory]
    [InlineData("enable", NullableContextOptions.Enable)]
    [InlineData("Warnings", NullableContextOptions.Warnings)]
    [InlineData("annotations", NullableContextOptions.Annotations)]
    [InlineData("disable", NullableContextOptions.Disable)]
    [InlineData("nonsense", NullableContextOptions.Disable)]
    [InlineData(null, NullableContextOptions.Disable)]
    public void The_nullable_property_becomes_the_compilation_option(string? value, NullableContextOptions expected) =>
        Assert.Equal(expected, CSharpExtractor.NullableContext(value));

    [Fact]
    public void Nullable_annotations_do_not_change_the_unresolved_count()
    {
        using var repo = new SyntheticRepo();
        repo.Write("lib/Lib.csproj", Sdk(properties: "    <Nullable>enable</Nullable>\n"));
        repo.Write("lib/A.cs", Source("Synthetic.Lib", "A"));
        var baseId = repo.Commit("base");
        repo.Write("lib/A.cs", Source("Synthetic.Lib", "A", "    public string? Name;\n"));
        var headId = repo.Commit("head");

        var run = Execute(repo, baseId, headId);

        Assert.Equal(0, Unresolved(run.HeadOutput, "lib/A.cs"));
    }

    [Fact]
    public void A_touched_project_with_no_compile_items_gives_no_files_and_no_types_and_no_error()
    {
        using var repo = new SyntheticRepo();
        var off = "    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>\n";
        repo.Write("lib/Lib.csproj", Sdk(properties: off));
        repo.Write("lib/A.cs", Source("Synthetic.Lib", "A"));
        var baseId = repo.Commit("base");
        repo.Write("lib/Lib.csproj", Sdk(properties: off, items: "  <ItemGroup>\n    <None Include=\"notes.txt\" />\n  </ItemGroup>\n"));
        var headId = repo.Commit("head");

        var run = Execute(repo, baseId, headId);

        Assert.DoesNotContain(run.Result.Head.Files, f => f.Language == Languages.CSharp);
        Assert.Empty(run.Result.Head.Types);
        Assert.Empty(run.Result.Base.Types);
    }

    [Fact]
    public void An_empty_cs_file_gives_a_file_entry_and_no_types()
    {
        using var repo = new SyntheticRepo();
        repo.Write("lib/Lib.csproj", Sdk());
        repo.Write("lib/A.cs", Source("Synthetic.Lib", "A"));
        var baseId = repo.Commit("base");
        repo.Write("lib/Empty.cs", "");
        var headId = repo.Commit("head");

        var run = Execute(repo, baseId, headId);

        var empty = Assert.Single(run.Result.Head.Files, f => f.Path == "lib/Empty.cs");
        Assert.Equal(0, empty.ErrorNodes);
        Assert.All(run.Result.Head.Types, t => Assert.NotEqual("lib/Empty.cs", t.File));
    }

    static (int ExitCode, string Stderr, ModelFile Base, ModelFile Head) RunCli(SyntheticRepo repo, string baseId, string headId)
    {
        var outDir = Path.Combine(repo.Root, "cli-out");
        var run = FixtureHarness.RunCli(["--repo", repo.RepoDir, "--base", baseId, "--head", headId, "--out", outDir], outDir);
        var options = new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.SnakeCaseLower };
        ModelFile Read(string name) =>
            System.Text.Json.JsonSerializer.Deserialize<ModelFile>(File.ReadAllText(Path.Combine(outDir, name)), options)!;
        return (run.ExitCode, run.Stderr, Read("base.model.json"), Read("head.model.json"));
    }

    [Fact]
    public void Through_the_command_line_a_props_only_change_still_extracts_the_projects_under_it()
    {
        // No changed file is in scope here, which is where a command-line short cut would skip the run.
        using var repo = new SyntheticRepo();
        repo.Write("src/Directory.Build.props", Props("1"));
        repo.Write("src/A/A.csproj", Sdk());
        repo.Write("src/A/A1.cs", Source("Synthetic.A", "A1"));
        repo.Write("src/B/B.csproj", Sdk());
        repo.Write("src/B/B1.cs", Source("Synthetic.B", "B1"));
        var baseId = repo.Commit("base");
        repo.Write("src/Directory.Build.props", Props("2"));
        var headId = repo.Commit("head");

        var (exit, stderr, baseModel, headModel) = RunCli(repo, baseId, headId);

        Assert.Equal((0, ""), (exit, stderr));
        Assert.Equal(["src/A/A1.cs", "src/B/B1.cs"], CSharpFiles(baseModel));
        Assert.Equal(["src/A/A1.cs", "src/B/B1.cs"], CSharpFiles(headModel));
    }

    [Fact]
    public void Through_the_command_line_a_project_file_only_change_extracts_that_project()
    {
        using var repo = new SyntheticRepo();
        repo.Write("src/A/A.csproj", Sdk());
        repo.Write("src/A/A1.cs", Source("Synthetic.A", "A1"));
        repo.Write("src/B/B.csproj", Sdk());
        repo.Write("src/B/B1.cs", Source("Synthetic.B", "B1"));
        var baseId = repo.Commit("base");
        repo.Write("src/A/A.csproj", Sdk(items: "  <ItemGroup>\n    <None Include=\"notes.txt\" />\n  </ItemGroup>\n"));
        var headId = repo.Commit("head");

        var (exit, stderr, baseModel, headModel) = RunCli(repo, baseId, headId);

        Assert.Equal((0, ""), (exit, stderr));
        Assert.Equal(["src/A/A1.cs"], CSharpFiles(baseModel));
        Assert.Equal(["src/A/A1.cs"], CSharpFiles(headModel));
    }

    [Fact]
    public void Only_the_first_512_project_files_of_a_tree_are_read_and_a_run_note_says_so()
    {
        // Built by hand, not through git: 513 tiny project files and one changed file in the last of them.
        var root = Path.Combine(Path.GetTempPath(), "vdiff-cap-" + Guid.NewGuid().ToString("N"));
        try
        {
            var written = new Dictionary<string, long>(StringComparer.Ordinal);
            for (var i = 0; i <= CsprojEvaluator.MaxProjects; i++)
            {
                var directory = $"p{i:D3}";
                Directory.CreateDirectory(Path.Combine(root, directory));
                File.WriteAllText(Path.Combine(root, directory, "P.csproj"), Sdk());
                written[$"{directory}/P.csproj"] = 1;
            }

            var last = $"p{CsprojEvaluator.MaxProjects:D3}/A.cs";
            File.WriteAllText(Path.Combine(root, last.Replace('/', Path.DirectorySeparatorChar)), Source("Synthetic.Last", "A"));
            written[last] = 1;
            var config = Vdiff.Core.Config.EffectiveConfig.Defaults;
            var side = new ExtractionSide(
                "head", root, new ExportResult(root, written, []), [last], config,
                new Vdiff.Core.Scope.ScopeFilter(config, [".cs"]), ExtractionBudget.None);

            var (baseOutput, headOutput) = new CSharpExtractor(ReferencePacks.FromEnvironment()).Extract(side, side with { Side = "base" });

            // The 513th project (by path) is never read, so its changed file belongs to no project the run knows.
            var file = Assert.Single(headOutput.Files);
            Assert.Equal((last, CSharpExtractor.ReasonNoProject), (file.Path, file.FallbackReason));
            Assert.Contains("vdiff: only the first 512 C# project files of a tree were read\n", headOutput.Notes);
            Assert.Equal(headOutput.Notes, baseOutput.Notes);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
