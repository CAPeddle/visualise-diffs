using System.Text;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Vdiff.Core.Extraction;
using Vdiff.Core.Extraction.CSharp;
using Vdiff.Core.Git;
using Vdiff.Core.Model;
using Vdiff.Core.Output;
using Vdiff.Core.Pipeline;
using Vdiff.Tests.Support;

namespace Vdiff.Tests.Extraction.CSharp;

/// <summary>
/// The complete C# syntax walker (R-06): partial types merged into one, and one case per declaration shape the
/// README Identity section lists. The merge is checked end to end on a synthetic SDK project and, with the walker
/// over inline sources, for the rules a repository run cannot reach cheaply. Every source is synthetic (D-09).
/// </summary>
[Trait("Category", "Extractors")]
public class CSharpWalkerTests
{
    static string Project() =>
        "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n  </PropertyGroup>\n</Project>\n";

    static PipelineResult Run(SyntheticRepo repo, string baseId, string headId)
    {
        using var workspace = TreeWorkspace.Create(Path.Combine(repo.Root, "trees"), _ => null);
        return TracerPipeline.Run(
            new GitObjectReader(repo.RepoDir), new TreeExporter(repo.RepoDir), baseId, headId, workspace.Roots, [], [],
            [new CSharpExtractor(ReferencePacks.FromEnvironment())]);
    }

    /// <summary>The types of one source file, straight from the walker.</summary>
    static IReadOnlyList<ExtractedType> Walk(string source, string path = "a.cs")
    {
        var offsets = Utf8Offsets.Build(Encoding.UTF8.GetBytes(source));
        var tree = CSharpSyntaxTree.ParseText(SourceText.From(offsets.Text), path: path);
        return CSharpSyntaxModel.Walk(tree, path, offsets);
    }

    /// <summary>The types of several files as the extractor outputs one project's: walked, then finished.</summary>
    static IReadOnlyList<ExtractedType> WalkProject(params (string Path, string Source)[] files) =>
        CSharpSyntaxModel.Finish([.. files.SelectMany(f => Walk(f.Source, f.Path))]);

    [Fact]
    public void A_partial_class_split_over_two_files_is_one_type_with_the_members_of_both_parts()
    {
        using var repo = new SyntheticRepo();
        repo.Write("P.csproj", Project());
        repo.Write("b/P1.cs", "namespace N;\n\npublic partial class P\n{\n    int a;\n}\n");
        repo.Write("a/P2.cs", "namespace N;\n\n\npartial class P\n{\n    void M() { }\n}\n");
        var baseId = repo.Commit("base");
        repo.Write("c/Other.cs", "namespace N;\n\nclass Other\n{\n}\n");
        var headId = repo.Commit("head");

        var type = Assert.Single(Run(repo, baseId, headId).Head.Types, t => t.Id == "class N.P");

        Assert.True(type.Partial);
        Assert.Equal(["a/P2.cs", "b/P1.cs"], type.Files);
        Assert.Equal("a/P2.cs", type.File);
        Assert.Equal("public", type.Access);
        Assert.Equal(["M()", "a"], type.Members.Select(m => m.Key).Order(StringComparer.Ordinal));
        // The span is the earliest part's, in the first file: P2.cs, whose declaration starts on line 4 (P1.cs's is on line 3).
        Assert.Equal(4, type.Span.StartLine);
    }

    [Fact]
    public void A_class_declared_in_two_files_without_partial_keeps_the_repeat_suffixes_and_the_duplicate_warning()
    {
        using var repo = new SyntheticRepo();
        repo.Write("Q.csproj", Project());
        repo.Write("a/Q1.cs", "namespace N;\n\nclass Q\n{\n    int a;\n}\n");
        repo.Write("b/Q2.cs", "namespace N;\n\nclass Q\n{\n    int b;\n}\n");
        var baseId = repo.Commit("base");
        repo.Write("c/Other.cs", "namespace N;\n\nclass Other\n{\n}\n");
        var headId = repo.Commit("head");

        var head = Run(repo, baseId, headId).Head;

        Assert.Equal(
            ["class N.Q#a/Q1.cs", "class N.Q#b/Q2.cs"],
            head.Types.Where(t => t.Fqn == "N.Q").Select(t => t.Id).Order(StringComparer.Ordinal));
        Assert.All(head.Types.Where(t => t.Fqn == "N.Q"), t => Assert.False(t.Partial));
        Assert.Contains("class N.Q (2 definitions)", head.Duplicates);
    }

    [Fact]
    public void A_generic_and_a_non_generic_type_of_one_name_stay_two_unsuffixed_types()
    {
        using var repo = new SyntheticRepo();
        repo.Write("F.csproj", Project());
        repo.Write("a/Foo.cs", "namespace N;\n\npartial class Foo\n{\n}\n");
        repo.Write("b/FooT.cs", "namespace N;\n\npartial class Foo<T>\n{\n}\n");
        var baseId = repo.Commit("base");
        repo.Write("c/Other.cs", "namespace N;\n\nclass Other\n{\n}\n");
        var headId = repo.Commit("head");

        var head = Run(repo, baseId, headId).Head;

        Assert.Equal(
            ["class N.Foo", "class N.Foo<>"],
            head.Types.Where(t => t.Name.StartsWith("Foo", StringComparison.Ordinal)).Select(t => t.Id).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(head.Duplicates, d => d.Contains("Foo", StringComparison.Ordinal));
    }

    [Fact]
    public void The_parts_of_a_partial_type_in_one_file_list_that_file_once()
    {
        var type = Assert.Single(WalkProject(("a.cs", "partial class A { int x; }\npartial class A { int y; }\n")));

        Assert.True(type.Partial);
        Assert.Equal(["a.cs"], type.Files);
        Assert.Equal(["x", "y"], type.Members.Select(m => m.Key));
    }

    [Fact]
    public void A_partial_types_access_is_the_first_part_that_declares_one_whatever_the_file_order()
    {
        // a.cs sorts first and declares none; b.cs declares public: the type is public, not the default.
        var type = Assert.Single(WalkProject(("a.cs", "partial class A { }\n"), ("b.cs", "public partial class A { }\n")));

        Assert.Equal("public", type.Access);
    }

    [Fact]
    public void A_partial_types_access_defaults_like_any_type_when_no_part_declares_one()
    {
        var types = WalkProject(
            ("a.cs", "partial class Outer { partial class Inner { } }\n"),
            ("b.cs", "partial class Outer { partial class Inner { } }\npartial interface IFace { partial class InFace { } }\n"));

        Assert.Equal("internal", types.Single(t => t.Name == "Outer").Access);
        Assert.Equal("private", types.Single(t => t.Name == "Inner").Access);
        Assert.Equal("public", types.Single(t => t.Name == "InFace").Access);
    }

    [Fact]
    public void A_nested_partial_type_declared_protected_in_one_part_is_protected_when_the_other_part_names_nothing()
    {
        var type = Assert.Single(
            WalkProject(("a.cs", "class O { partial class I { } }\n"), ("b.cs", "class O { protected partial class I { } }\n")),
            t => t.Name == "I");

        Assert.Equal("protected", type.Access);
    }

    [Fact]
    public void The_merged_type_has_the_union_of_the_parts_modifiers_and_bases_with_a_resolved_id_kept()
    {
        List<ExtractedType> parts =
        [
            .. Walk("static partial class S : B1 { }\n", "a.cs"),
            .. Walk("unsafe partial class S : B2, B1 { }\n", "b.cs"),
        ];
        // The semantic pass resolves a base on one part only; the merge must keep it.
        parts[1] = parts[1] with { Bases = [.. parts[1].Bases.Select(b => b.Written == "B1" ? b with { ResolvedId = "class N.B1" } : b)] };

        var type = Assert.Single(CSharpSyntaxModel.Finish(parts));

        Assert.Equal(["static", "unsafe"], type.Modifiers);
        Assert.Equal(["B1", "B2"], type.Bases.Select(b => b.Written));
        Assert.Equal("class N.B1", type.Bases.Single(b => b.Written == "B1").ResolvedId);
        Assert.Null(type.Bases.Single(b => b.Written == "B2").ResolvedId);
    }

    [Fact]
    public void A_partial_method_declared_in_one_part_and_implemented_in_another_is_one_member()
    {
        var type = Assert.Single(WalkProject(
            ("a.cs", "partial class A\n{\n    partial void Log(string m);\n}\n"),
            ("b.cs", "partial class A\n{\n\n    partial void Log(string m) { }\n    void Other() { }\n}\n")));

        Assert.Equal(["Log(string m)", "Other()"], type.Members.Select(m => m.Key));
        // The first part in file order is kept, so the choice does not depend on the order the parts were read.
        Assert.Equal(3, type.Members.Single(m => m.Key == "Log(string m)").Span.StartLine);
    }

    [Fact]
    public void The_merge_does_not_depend_on_the_order_the_parts_are_read()
    {
        var a = ("a.cs", "namespace N;\npartial class P { int one; }\n");
        var b = ("b.cs", "namespace N;\npartial class P { int two; }\n");

        var forward = Assert.Single(WalkProject(a, b));
        var backward = Assert.Single(WalkProject(b, a));

        Assert.Equal(forward.Files, backward.Files);
        Assert.Equal(forward.Span, backward.Span);
        Assert.Equal(forward.Members.Select(m => m.Key), backward.Members.Select(m => m.Key));
    }

    [Fact]
    public void Types_that_are_not_partial_pass_through_and_a_partial_type_stays_where_its_first_part_was()
    {
        var types = WalkProject(
            ("a.cs", "class First { }\npartial class P { }\n"),
            ("b.cs", "class Last { }\npartial class P { }\n"));

        Assert.Equal(["First", "P", "Last"], types.Select(t => t.Name));
        Assert.All(types.Where(t => t.Name != "P"), t => Assert.False(t.Partial));
    }

    [Fact]
    public void A_non_partial_type_of_the_same_id_as_a_partial_one_is_not_merged_into_it()
    {
        var types = WalkProject(("a.cs", "partial class P { }\n"), ("b.cs", "class P { }\n"));

        Assert.Equal(2, types.Count);
        Assert.Single(types, t => t.Partial);
        Assert.Single(types, t => !t.Partial);
    }
}
