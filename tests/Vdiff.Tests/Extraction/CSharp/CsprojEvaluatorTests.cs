using System.Text;
using Vdiff.Core.Extraction.CSharp;

namespace Vdiff.Tests.Extraction.CSharp;

/// <summary>
/// The D-06 subset of project evaluation (research Pattern 6): what the evaluator keeps, what it reports by reason
/// instead of guessing, and what it never reads. The project and props files are written to a temporary tree; the
/// other paths of the "exported tree" are only listed, because the evaluator looks paths up in the list and never
/// on disk.
/// </summary>
[Trait("Category", "Extractors")]
public sealed class CsprojEvaluatorTests : IDisposable
{
    const string Msbuild2003 = "http://schemas.microsoft.com/developer/msbuild/2003";

    readonly string _outer = Path.Combine(Path.GetTempPath(), "vdiff-csproj-" + Guid.NewGuid().ToString("N"));
    readonly List<string> _paths = [];

    public CsprojEvaluatorTests()
    {
        Directory.CreateDirectory(Tree);
    }

    /// <summary>The exported tree root. Its parent is outside the tree and may hold files the evaluator must never read.</summary>
    string Tree => Path.Combine(_outer, "tree");

    public void Dispose()
    {
        if (Directory.Exists(_outer))
        {
            Directory.Delete(_outer, recursive: true);
        }
    }

    void Write(string relative, string content)
    {
        var full = Path.Combine(Tree, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content, new UTF8Encoding(false));
        _paths.Add(relative);
    }

    static string Sdk(string body = "", string? framework = "net10.0", string sdk = "Microsoft.NET.Sdk") =>
        $"<Project Sdk=\"{sdk}\">\n"
        + (framework is null ? "" : $"  <PropertyGroup>\n    <TargetFramework>{framework}</TargetFramework>\n  </PropertyGroup>\n")
        + body
        + "</Project>\n";

    static string Group(string properties, string condition = "") =>
        $"  <PropertyGroup{(condition.Length > 0 ? $" Condition=\"{condition}\"" : "")}>\n{properties}  </PropertyGroup>\n";

    static string Items(string items) => $"  <ItemGroup>\n{items}  </ItemGroup>\n";

    /// <summary>Writes the project, lists the given extra paths (files that exist only in the list) and evaluates.</summary>
    CsprojResult Evaluate(string project, string content, params string[] listed)
    {
        Write(project, content);
        return CsprojEvaluator.Evaluate(Tree, project, [.. _paths, .. listed]);
    }

    [Fact]
    public void The_sdk_default_glob_keeps_cs_files_and_leaves_out_bin_obj_dot_folders_and_other_files()
    {
        var result = Evaluate(
            "p/P.csproj",
            Sdk(),
            "p/Program.cs", "p/x/a.cs", "p/bin/b.cs", "p/obj/c.cs", "p/.hidden/d.cs", "p/e.cs.user", "p/readme.txt", "q/other.cs");

        Assert.Null(result.FallbackReason);
        Assert.Equal(["p/Program.cs", "p/x/a.cs"], result.CompileItems);
        Assert.Equal("net10.0", result.TargetFramework);
    }

    [Fact]
    public void Turning_the_default_compile_items_off_leaves_only_the_explicit_items()
    {
        var result = Evaluate(
            "p/P.csproj",
            Sdk(Group("    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>\n") + Items("    <Compile Include=\"one.cs\" />\n")),
            "p/one.cs", "p/two.cs");

        Assert.Null(result.FallbackReason);
        Assert.Equal(["p/one.cs"], result.CompileItems);
    }

    [Fact]
    public void Compile_remove_takes_items_out_and_compile_update_changes_nothing_in_the_set()
    {
        var result = Evaluate(
            "p/P.csproj",
            Sdk(Items("    <Compile Remove=\"Old/**\" />\n    <Compile Update=\"New/b.cs\"><Link>b</Link></Compile>\n")),
            "p/Old/a.cs", "p/Old/deep/a2.cs", "p/New/b.cs");

        Assert.Null(result.FallbackReason);
        Assert.Equal(["p/New/b.cs"], result.CompileItems);
    }

    [Fact]
    public void A_legacy_project_lists_only_its_explicit_compile_items()
    {
        var project =
            $"<Project ToolsVersion=\"15.0\" xmlns=\"{Msbuild2003}\">\n"
            + "  <PropertyGroup>\n    <TargetFrameworkVersion>v4.8</TargetFrameworkVersion>\n  </PropertyGroup>\n"
            + "  <ItemGroup>\n    <Compile Include=\"a.cs\" />\n    <Compile Include=\"sub\\b.cs\" />\n  </ItemGroup>\n</Project>\n";

        var result = Evaluate("p/P.csproj", project, "p/a.cs", "p/sub/b.cs", "p/c.cs");

        Assert.Null(result.FallbackReason);
        Assert.Equal(["p/a.cs", "p/sub/b.cs"], result.CompileItems);
        Assert.Empty(result.GlobalUsings);
    }

    [Fact]
    public void A_condition_on_the_debug_configuration_applies_and_one_on_release_does_not()
    {
        var result = Evaluate(
            "p/P.csproj",
            Sdk(
                Group("    <DefineConstants>FOR_DEBUG</DefineConstants>\n", "'$(Configuration)' == 'Debug'")
                + Group("    <DefineConstants>FOR_RELEASE</DefineConstants>\n", "'$(Configuration)' == 'Release'")
                + Group("    <DefineConstants>$(DefineConstants);FOR_BOTH</DefineConstants>\n", "'$(Configuration)|$(Platform)' == 'Debug|AnyCPU' And !Exists('nope.props')")));

        Assert.Null(result.FallbackReason);
        Assert.Contains("FOR_DEBUG", result.Defines);
        Assert.Contains("FOR_BOTH", result.Defines);
        Assert.DoesNotContain("FOR_RELEASE", result.Defines);
    }

    [Fact]
    public void Exists_follows_the_exported_paths_only()
    {
        // A file on disk that is not in the exported list does not exist for the evaluator.
        File.WriteAllText(Path.Combine(Tree, "unlisted.props"), "<Project />");

        var result = Evaluate(
            "p/P.csproj",
            Sdk(
                Group("    <DefineConstants>HAS_LISTED</DefineConstants>\n", "Exists('listed.props')")
                + Group("    <DefineConstants>$(DefineConstants);HAS_UNLISTED</DefineConstants>\n", "Exists('..\\unlisted.props')")),
            "p/listed.props");

        Assert.Null(result.FallbackReason);
        Assert.Contains("HAS_LISTED", result.Defines);
        Assert.DoesNotContain("HAS_UNLISTED", result.Defines);
    }

    [Theory]
    [InlineData("  <PropertyGroup Condition=\"'$(Unknown)' == 'x'\">\n    <DefineConstants>X</DefineConstants>\n  </PropertyGroup>\n", "unsupported-condition")]
    [InlineData("  <PropertyGroup Condition=\"$(Configuration) &gt; 1\">\n    <DefineConstants>X</DefineConstants>\n  </PropertyGroup>\n", "unsupported-condition")]
    [InlineData("  <Import Project=\"other.targets\" />\n", "unsupported-import")]
    [InlineData("  <Target Name=\"Build\">\n    <Message Text=\"x\" />\n  </Target>\n", "unsupported-target")]
    [InlineData("  <ItemGroup>\n    <Compile Include=\"$(Unknown)\\a.cs\" />\n  </ItemGroup>\n", "unsupported-property")]
    [InlineData("  <ItemGroup>\n    <Compile Include=\"%(Identity)\" />\n  </ItemGroup>\n", "unsupported-item")]
    [InlineData("  <ItemGroup>\n    <Compile Include=\"@(Other)\" />\n  </ItemGroup>\n", "unsupported-item")]
    public void A_construct_outside_the_subset_gives_its_reason_instead_of_a_guess(string body, string reason)
    {
        var result = Evaluate("p/P.csproj", Sdk(body), "p/a.cs");

        Assert.Equal(reason, result.FallbackReason);

        // The project is still listed: the default glob stands, so the types can be shown syntax-only.
        Assert.Contains("p/a.cs", result.CompileItems);
    }

    [Fact]
    public void An_sdk_other_than_the_plain_one_is_unsupported_and_still_lists_the_default_glob()
    {
        var result = Evaluate("p/P.csproj", Sdk(sdk: "Microsoft.NET.Sdk.Web"), "p/a.cs");

        Assert.Equal("unsupported-sdk", result.FallbackReason);
        Assert.Equal(["p/a.cs"], result.CompileItems);
    }

    [Fact]
    public void An_unknown_property_that_nothing_consults_is_not_a_fallback()
    {
        // The usual NoWarn append: its value cannot be evaluated, and no compile item or define depends on it.
        var result = Evaluate("p/P.csproj", Sdk(Group("    <NoWarn>$(NoWarn);CS1591</NoWarn>\n    <RootNamespace>$(Elsewhere).X</RootNamespace>\n")), "p/a.cs");

        Assert.Null(result.FallbackReason);
    }

    [Fact]
    public void Target_frameworks_gives_way_to_target_framework_and_otherwise_the_first_is_evaluated()
    {
        var plural = Evaluate(
            "p/P.csproj",
            Sdk(Group("    <TargetFrameworks>net8.0;net48</TargetFrameworks>\n"), framework: null),
            "p/a.cs");
        Assert.Null(plural.FallbackReason);
        Assert.Equal("net8.0", plural.TargetFramework);
        Assert.Contains("NET8_0", plural.Defines);
        Assert.DoesNotContain("NETFRAMEWORK", plural.Defines);

        var both = Evaluate(
            "q/Q.csproj",
            Sdk(Group("    <TargetFrameworks>net48;net8.0</TargetFrameworks>\n")),
            "q/a.cs");
        Assert.Equal("net10.0", both.TargetFramework);
    }

    [Fact]
    public void A_condition_on_the_target_framework_sees_the_first_framework_of_a_plural_only_project()
    {
        // The inner build of a multi-targeted project has TargetFramework from the start, so conditions on it in the
        // project body hold for the evaluated (first listed) framework, not against an empty value.
        var result = Evaluate(
            "p/P.csproj",
            Sdk(
                Group("    <TargetFrameworks>net8.0;net48</TargetFrameworks>\n")
                + Group("    <DefineConstants>FOR_NET8</DefineConstants>\n", "'$(TargetFramework)' == 'net8.0'")
                + Group("    <DefineConstants>$(DefineConstants);FOR_NET48</DefineConstants>\n", "'$(TargetFramework)' == 'net48'")
                + Group("    <TargetFramework>net48</TargetFramework>\n", "'$(TargetFramework)' == 'net8.0'"),
                framework: null),
            "p/a.cs");

        Assert.Null(result.FallbackReason);
        Assert.Equal("net8.0", result.TargetFramework);
        Assert.Contains("FOR_NET8", result.Defines);
        Assert.DoesNotContain("FOR_NET48", result.Defines);
    }

    [Fact]
    public void Define_constants_add_symbols_after_the_configuration_and_framework_symbols()
    {
        var result = Evaluate("p/P.csproj", Sdk(Group("    <DefineConstants>$(DefineConstants);ONE;TWO</DefineConstants>\n")));

        Assert.Null(result.FallbackReason);
        Assert.Equal(["DEBUG", "TRACE"], result.Defines.Take(2));
        Assert.Equal(["ONE", "TWO"], result.Defines.TakeLast(2));
        Assert.Contains("NET10_0_OR_GREATER", result.Defines);
    }

    [Theory]
    [InlineData("net8.0", new[] { "NET", "NET8_0", "NET8_0_OR_GREATER", "NET5_0_OR_GREATER", "NETCOREAPP", "NETCOREAPP3_1_OR_GREATER" }, new[] { "NET9_0_OR_GREATER", "NETFRAMEWORK", "NETSTANDARD" })]
    [InlineData("net48", new[] { "NETFRAMEWORK", "NET48", "NET48_OR_GREATER", "NET472_OR_GREATER", "NET40_OR_GREATER" }, new[] { "NET", "NET481_OR_GREATER", "NETCOREAPP" })]
    [InlineData("netstandard2.0", new[] { "NETSTANDARD", "NETSTANDARD2_0", "NETSTANDARD2_0_OR_GREATER", "NETSTANDARD1_6_OR_GREATER" }, new[] { "NETSTANDARD2_1", "NET", "NETFRAMEWORK" })]
    [InlineData("netcoreapp3.1", new[] { "NETCOREAPP", "NETCOREAPP3_1", "NETCOREAPP3_1_OR_GREATER", "NETCOREAPP3_0_OR_GREATER" }, new[] { "NET5_0_OR_GREATER", "NET" })]
    public void The_framework_symbols_are_those_the_sdk_generates_for_the_target(string framework, string[] present, string[] absent)
    {
        var result = Evaluate("p/P.csproj", Sdk(framework: framework));

        Assert.Null(result.FallbackReason);
        Assert.All(present, symbol => Assert.Contains(symbol, result.Defines));
        Assert.All(absent, symbol => Assert.DoesNotContain(symbol, result.Defines));
    }

    [Fact]
    public void Implicit_usings_give_the_seven_sdk_namespaces_and_using_items_add_more()
    {
        var enabled = Evaluate(
            "p/P.csproj",
            Sdk(
                Group("    <ImplicitUsings>enable</ImplicitUsings>\n")
                + Items("    <Using Include=\"X.Y\" />\n    <Using Include=\"System.Text\" Alias=\"Txt\" />\n    <Using Include=\"System.Math\" Static=\"true\" />\n    <Using Remove=\"System.Threading\" />\n")));

        Assert.Null(enabled.FallbackReason);
        Assert.Equal(
            ["System", "System.Collections.Generic", "System.IO", "System.Linq", "System.Net.Http", "System.Threading.Tasks", "X.Y", "Txt = System.Text", "static System.Math"],
            enabled.GlobalUsings);

        var disabled = Evaluate("q/Q.csproj", Sdk(), "q/a.cs");
        Assert.Empty(disabled.GlobalUsings);

        var framework = Evaluate("r/R.csproj", Sdk(Group("    <ImplicitUsings>enable</ImplicitUsings>\n"), framework: "net48"));
        Assert.Equal(
            ["System", "System.Collections.Generic", "System.IO", "System.Linq", "System.Threading", "System.Threading.Tasks"],
            framework.GlobalUsings);
    }

    [Fact]
    public void An_unsafe_using_name_is_refused_and_never_reaches_the_generated_file()
    {
        var result = Evaluate("p/P.csproj", Sdk(Items("    <Using Include=\"X class Evil {}\" />\n")));

        Assert.Equal("unsupported-item", result.FallbackReason);
        Assert.Empty(result.GlobalUsings);
    }

    [Fact]
    public void Language_version_and_nullable_are_read_as_written()
    {
        var result = Evaluate("p/P.csproj", Sdk(Group("    <LangVersion>12.0</LangVersion>\n    <Nullable>enable</Nullable>\n")));

        Assert.Equal("12.0", result.LangVersion);
        Assert.Equal("enable", result.Nullable);
        Assert.Null(Evaluate("q/Q.csproj", Sdk()).LangVersion);
    }

    [Fact]
    public void The_nearest_directory_build_props_is_imported_and_its_properties_apply_before_the_projects()
    {
        Write("Directory.Build.props", "<Project>\n  <PropertyGroup>\n    <DefineConstants>FROM_ROOT</DefineConstants>\n  </PropertyGroup>\n</Project>\n");
        Write("p/Directory.Build.props", "<Project>\n  <PropertyGroup>\n    <TargetFramework>net8.0</TargetFramework>\n    <DefineConstants>FROM_P;$(DefineConstants)</DefineConstants>\n  </PropertyGroup>\n</Project>\n");

        var result = Evaluate("p/sub/P.csproj", Sdk(framework: null), "p/sub/a.cs");

        Assert.Null(result.FallbackReason);
        Assert.Equal(["p/Directory.Build.props"], result.ImportedProps);
        Assert.Equal("net8.0", result.TargetFramework);
        Assert.Contains("FROM_P", result.Defines);
        Assert.DoesNotContain("FROM_ROOT", result.Defines);

        // The project's own value wins over the props file's.
        var overridden = Evaluate("p/sub/Q.csproj", Sdk(framework: "net10.0"));
        Assert.Equal("net10.0", overridden.TargetFramework);
    }

    [Fact]
    public void A_directory_build_props_above_the_tree_root_is_never_read()
    {
        File.WriteAllText(
            Path.Combine(_outer, "Directory.Build.props"),
            "<Project>\n  <PropertyGroup>\n    <DefineConstants>LEAKED</DefineConstants>\n  </PropertyGroup>\n</Project>\n");

        var result = Evaluate("p/P.csproj", Sdk(), "p/a.cs");

        Assert.Empty(result.ImportedProps);
        Assert.DoesNotContain("LEAKED", result.Defines);
    }

    [Fact]
    public void A_props_file_that_imports_another_is_reported_unsupported()
    {
        Write("Directory.Build.props", "<Project>\n  <Import Project=\"..\\Directory.Build.props\" />\n</Project>\n");

        var result = Evaluate("p/P.csproj", Sdk(), "p/a.cs");

        Assert.Equal("unsupported-import", result.FallbackReason);
        Assert.Equal(["Directory.Build.props"], result.ImportedProps);
    }

    [Fact]
    public void A_compile_include_that_leaves_the_tree_is_dropped_and_reported()
    {
        File.WriteAllText(Path.Combine(_outer, "outside.cs"), "class Outside { }");

        var result = Evaluate(
            "p/P.csproj",
            Sdk(Items("    <Compile Include=\"..\\..\\..\\outside.cs\" />\n    <Compile Include=\"C:\\elsewhere\\x.cs\" />\n    <Compile Include=\"..\\shared\\ok.cs\" />\n")),
            "shared/ok.cs", "p/a.cs");

        Assert.Equal("unsupported-item", result.FallbackReason);
        Assert.Equal(["p/a.cs", "shared/ok.cs"], result.CompileItems);
    }

    [Fact]
    public void A_glob_reaching_outside_the_project_folder_matches_exported_paths_only()
    {
        var result = Evaluate(
            "p/P.csproj",
            Sdk(Items("    <Compile Include=\"..\\shared\\**\\*.cs\" Exclude=\"..\\shared\\gen\\**\" />\n")),
            "shared/a.cs", "shared/deep/b.cs", "shared/gen/c.cs", "other/d.cs");

        Assert.Null(result.FallbackReason);
        Assert.Equal(["shared/a.cs", "shared/deep/b.cs"], result.CompileItems);
    }

    [Fact]
    public void A_document_type_declaration_is_refused_and_nothing_is_expanded()
    {
        var project =
            "<!DOCTYPE Project [<!ENTITY secret \"expanded\">]>\n"
            + "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n    <DefineConstants>&secret;</DefineConstants>\n  </PropertyGroup>\n</Project>\n";

        var result = Evaluate("p/P.csproj", project, "p/a.cs");

        Assert.Equal("unsupported-project", result.FallbackReason);
        Assert.DoesNotContain("expanded", result.Defines);
    }

    [Fact]
    public void A_project_file_over_the_size_cap_is_reported_too_large()
    {
        var padding = new string('x', (int)CsprojEvaluator.MaxProjectBytes);
        var result = Evaluate("p/P.csproj", Sdk($"  <!-- {padding} -->\n"), "p/a.cs");

        Assert.Equal("project-too-large", result.FallbackReason);
    }

    [Fact]
    public void Elements_nested_sixty_thousand_deep_neither_crash_the_evaluator_nor_count_as_its_value()
    {
        // Two files of about 420 KB, each under the cap on its own. Reading a property's text through its
        // descendants would recurse once per level.
        const int depth = 60_000;
        var nested = string.Concat(Enumerable.Repeat("<a>", depth)) + "INNER" + string.Concat(Enumerable.Repeat("</a>", depth));
        var props = "<Project>\n  <PropertyGroup>\n    <DefineConstants>FROM_PROPS" + nested + "</DefineConstants>\n  </PropertyGroup>\n</Project>\n";
        var project = Sdk(Group("    <LangVersion>12" + nested + "</LangVersion>\n"));
        Assert.True(Encoding.UTF8.GetByteCount(props) < CsprojEvaluator.MaxProjectBytes);
        Assert.True(Encoding.UTF8.GetByteCount(project) < CsprojEvaluator.MaxProjectBytes);
        Write("p/Directory.Build.props", props);

        var result = Evaluate("p/P.csproj", project, "p/a.cs");

        Assert.Null(result.FallbackReason);
        Assert.Equal(["p/Directory.Build.props"], result.ImportedProps);
        Assert.Equal(["p/a.cs"], result.CompileItems);
        Assert.Equal("net10.0", result.TargetFramework);
        Assert.Equal("12", result.LangVersion);
        Assert.Contains("FROM_PROPS", result.Defines);
        Assert.DoesNotContain("INNER", result.Defines);
        Assert.DoesNotContain("FROM_PROPSINNER", result.Defines);
    }

    [Fact]
    public void A_target_framework_with_an_oversized_or_non_ascii_version_neither_throws_nor_loops_and_gets_no_framework_symbols()
    {
        // The first moniker overflows an int and the second would loop once per version, so the overflow comes first.
        // The third uses Arabic-Indic digits, which a bare \d matches and int.Parse rejects.
        string[] monikers = ["net99999999999.0", "net900000000.0", "net١٠.٠"];
        for (var folder = 0; folder < monikers.Length; folder++)
        {
            var result = Evaluate($"f{folder}/P.csproj", Sdk(framework: monikers[folder]), $"f{folder}/a.cs");

            Assert.Null(result.FallbackReason);
            Assert.Equal(monikers[folder], result.TargetFramework);
            Assert.Equal([$"f{folder}/a.cs"], result.CompileItems);
            Assert.Equal(["DEBUG", "TRACE"], result.Defines);
        }
    }

    [Fact]
    public void A_condition_nested_past_the_nesting_cap_is_unsupported_instead_of_overflowing_the_stack()
    {
        var nots = new string('!', 200_000) + "true";
        var opens = new string('(', 100_000) + "true" + new string(')', 100_000);
        string[] hostile = [nots, opens];
        for (var i = 0; i < hostile.Length; i++)
        {
            var result = Evaluate($"h{i}/P.csproj", Sdk(Group("    <DefineConstants>NOT_REACHED</DefineConstants>\n", hostile[i])), $"h{i}/a.cs");

            Assert.Equal("unsupported-condition", result.FallbackReason);
            Assert.Equal("net10.0", result.TargetFramework);
            Assert.Equal([$"h{i}/a.cs"], result.CompileItems);
            Assert.DoesNotContain("NOT_REACHED", result.Defines);
        }

        // Control: many terms, each nested half the cap, are wide, not deep, so the condition still holds.
        var open = new string('(', CsprojEvaluator.MaxConditionNesting / 2);
        var close = new string(')', CsprojEvaluator.MaxConditionNesting / 2);
        var wide = string.Join(" And ", Enumerable.Repeat($"{open}'a' == 'a'{close}", 100));

        var control = Evaluate("c/P.csproj", Sdk(Group("    <DefineConstants>CONTROL</DefineConstants>\n", wide)), "c/a.cs");

        Assert.Null(control.FallbackReason);
        Assert.Contains("CONTROL", control.Defines);
    }

    [Fact]
    public void Property_expansion_past_the_expansion_cap_reads_as_unsupported_property_instead_of_exhausting_memory()
    {
        // Each project ends in DefineConstants, because a property that cannot be evaluated gives a reason only when
        // something reads it. The 20-link chain comes first so that HEAD fails before it builds gigabytes.
        static string Doubling(int links) =>
            "    <A>" + new string('x', 10) + "</A>\n"
            + string.Concat(Enumerable.Range(1, links).Select(i =>
            {
                var previous = i == 1 ? "A" : $"P{i - 1}";
                return $"    <P{i}>$({previous})$({previous})</P{i}>\n";
            }))
            + $"    <DefineConstants>$(P{links})</DefineConstants>\n";

        var copies = CsprojEvaluator.MaxExpandedChars / 50_000 + 2;
        var fanOut = "    <A>" + new string('x', 50_000) + "</A>\n"
            + string.Concat(Enumerable.Range(1, copies).Select(i => $"    <B{i}>$(A)</B{i}>\n"))
            + $"    <DefineConstants>$(B{copies})</DefineConstants>\n";

        string[] projects = [Doubling(20), fanOut, Doubling(40)];
        for (var i = 0; i < projects.Length; i++)
        {
            var result = Evaluate($"x{i}/P.csproj", Sdk(Group(projects[i])), $"x{i}/a.cs");

            Assert.Equal("unsupported-property", result.FallbackReason);
            Assert.Equal("net10.0", result.TargetFramework);
            Assert.Equal([$"x{i}/a.cs"], result.CompileItems);
        }
    }

    [Fact]
    public void A_project_with_more_glob_items_than_the_cap_is_reported_too_large()
    {
        var items = string.Concat(Enumerable.Range(0, CsprojEvaluator.MaxGlobItems + 1)
            .Select(i => $"    <Compile Include=\"g{i}/**/*.cs\" />\n"));

        var result = Evaluate("p/P.csproj", Sdk(Items(items)), "p/a.cs");

        Assert.Equal("project-too-large", result.FallbackReason);
    }

    [Fact]
    public void A_project_with_more_compile_items_than_the_cap_is_reported_too_large_and_keeps_the_cap()
    {
        var many = Enumerable.Range(0, CsprojEvaluator.MaxCompileItems + 5).Select(i => $"p/f{i:D6}.cs").ToArray();

        var result = Evaluate("p/P.csproj", Sdk(), many);

        Assert.Equal("project-too-large", result.FallbackReason);
        Assert.Equal(CsprojEvaluator.MaxCompileItems, result.CompileItems.Count);
    }
}
