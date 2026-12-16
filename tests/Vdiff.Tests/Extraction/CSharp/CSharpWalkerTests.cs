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
    public void Phase5_W3_roslyn_declaring_evidence()
    {
        using var repo = new SyntheticRepo();
        repo.Write("src/Alpha/Alpha.csproj", Project());
        repo.Write("src/Beta/Beta.csproj", Project());
        repo.Write("src/Alpha/Base1.cs", "namespace Demo; partial class Base { }\n");
        repo.Write("src/Alpha/Base2.cs", "// caf\u00e9\nnamespace Demo; partial class Base { }\n");
        repo.Write("src/Alpha/Left.cs", "using Chosen = Demo.Left; namespace Demo; interface Left { } partial class Conflict : Chosen { }\n");
        repo.Write("src/Alpha/Right.cs", "using Chosen = Demo.Right; namespace Demo; interface Right { } partial class Conflict : Chosen { }\n");
        repo.Write("src/Alpha/Derived.cs", "namespace Demo; class Derived : Base { }\n");
        repo.Write("src/Beta/Base.cs", "namespace Demo; class Base { }\n");
        var baseId = repo.Commit("base");
        repo.Write("src/Alpha/Derived.cs", "namespace Demo; class Derived : Base { int Added; }\n");
        repo.Write("src/Beta/Base.cs", "namespace Demo; class Base { int Added; }\n");
        var headId = repo.Commit("head");

        var result = Run(repo, baseId, headId);
        foreach (var model in new[] { result.Base, result.Head })
        {
            Assert.All(model.Files, f => Assert.Equal(Modes.Semantic, f.Mode));
            const string chosen = "class Demo.Base#src/Alpha/Base1.cs";
            var target = Assert.Single(model.Types, t => t.Id == chosen);
            Assert.Equal(["src/Alpha/Base1.cs", "src/Alpha/Base2.cs"], target.Files);
            var derived = Assert.Single(model.Edges, e => e.From.Id == "class Demo.Derived");
            Assert.Equal("Base", derived.ToName);
            Assert.Equal(new TypeRef(Languages.CSharp, chosen), derived.To);
            var conflict = Assert.Single(model.Edges, e => e.From.Id == "class Demo.Conflict");
            Assert.Equal("Chosen", conflict.ToName);
            Assert.Null(conflict.To);
        }
    }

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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_partial_member_takes_the_union_of_the_modifiers_both_declarations_write_whatever_the_file_order(bool definingFirst)
    {
        const string Defining = "partial class A\n{\n    partial void Log(string m);\n}\n";
        const string Implementing = "partial class A\n{\n    async partial void Log(string m) { }\n}\n";

        var type = Assert.Single(WalkProject(
            ("a.cs", definingFirst ? Defining : Implementing),
            ("b.cs", definingFirst ? Implementing : Defining)));

        Assert.Equal(["async", "partial"], Assert.Single(type.Members).Modifiers);
    }

    /// <summary>The modifiers of the member with <paramref name="key"/> in the type named <paramref name="type"/>.</summary>
    static IReadOnlyList<string> Modifiers(string source, string type, string key) =>
        Walk(source).Single(t => t.Name == type).Members.Single(m => m.Key == key).Modifiers;

    [Fact]
    public void Member_modifiers_are_the_written_ones_without_access_keywords_at_every_declaration_site()
    {
        const string Fields = "class C { static int a; const int b = 1; static readonly int c; volatile int d; public static int x, y; }";
        Assert.Equal(["static"], Modifiers(Fields, "C", "a"));
        Assert.Equal(["const"], Modifiers(Fields, "C", "b"));
        Assert.Equal(["readonly", "static"], Modifiers(Fields, "C", "c"));
        Assert.Equal(["volatile"], Modifiers(Fields, "C", "d"));
        Assert.Equal(["static"], Modifiers(Fields, "C", "x"));
        Assert.Equal(["static"], Modifiers(Fields, "C", "y"));

        const string Methods =
            "abstract class B { public abstract void A(); public virtual void V() { } protected internal sealed override string ToString() => \"\"; "
            + "static extern int F(); async void M() { } unsafe void P() { } partial void Q(); }";
        Assert.Equal(["abstract"], Modifiers(Methods, "B", "A()"));
        Assert.Equal(["virtual"], Modifiers(Methods, "B", "V()"));
        Assert.Equal(["override", "sealed"], Modifiers(Methods, "B", "ToString()"));
        Assert.Equal(["extern", "static"], Modifiers(Methods, "B", "F()"));
        Assert.Equal(["async"], Modifiers(Methods, "B", "M()"));
        Assert.Equal(["unsafe"], Modifiers(Methods, "B", "P()"));
        Assert.Equal(["partial"], Modifiers(Methods, "B", "Q()"));

        const string Derived = "class D : B { public new void V() { } public override void A() { } }";
        Assert.Equal(["new"], Modifiers(Derived, "D", "V()"));
        Assert.Equal(["override"], Modifiers(Derived, "D", "A()"));

        const string Others =
            "class E { static E() { } ~E() { } public virtual int this[int i] => 0; public static E operator +(E a, E b) => a; "
            + "public static implicit operator int(E e) => 0; public required string Name { get; init; } "
            + "public int Count { get; private set; } public static event System.Action Ping, Pong; "
            + "public virtual event System.Action Changed { add { } remove { } } }";
        Assert.Equal(["static"], Modifiers(Others, "E", "E()"));
        Assert.Equal([], Modifiers(Others, "E", "~E()"));
        Assert.Equal(["virtual"], Modifiers(Others, "E", "this[int]"));
        Assert.Equal(["static"], Modifiers(Others, "E", "operator +(E a, E b)"));
        Assert.Equal(["static"], Modifiers(Others, "E", "operator int(E e)"));
        Assert.Equal(["required"], Modifiers(Others, "E", "Name"));
        Assert.Equal([], Modifiers(Others, "E", "Count"));
        Assert.Equal(["static"], Modifiers(Others, "E", "Ping"));
        Assert.Equal(["static"], Modifiers(Others, "E", "Pong"));
        Assert.Equal(["virtual"], Modifiers(Others, "E", "Changed"));

        const string Interface = "interface I { void M(); int P { get; } static abstract void S(); }";
        Assert.Equal([], Modifiers(Interface, "I", "M()"));
        Assert.Equal([], Modifiers(Interface, "I", "P"));
        Assert.Equal(["abstract", "static"], Modifiers(Interface, "I", "S()"));

        const string Enum = "enum Color { Red, Green = 2 }";
        Assert.Equal([], Modifiers(Enum, "Color", "Red"));
        Assert.Equal([], Modifiers(Enum, "Color", "Green"));

        var unsafeDelegate = Assert.Single(Walk("public unsafe delegate void Dg(int* p);"));
        Assert.Equal(["unsafe"], unsafeDelegate.Modifiers);
        Assert.Equal(["unsafe"], Assert.Single(unsafeDelegate.Members).Modifiers);
        var plainDelegate = Assert.Single(Walk("delegate void Plain();"));
        Assert.Equal([], plainDelegate.Modifiers);
        Assert.Equal([], Assert.Single(plainDelegate.Members).Modifiers);

        // A repeated keyword is a syntax error that Roslyn keeps as two tokens, so the list must still hold it once.
        const string Repeated = "class Z { static static void M() { } }";
        var method = CSharpSyntaxTree.ParseText(Repeated).GetRoot().DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax>().Single();
        Assert.Equal(2, method.Modifiers.Count);
        Assert.Equal(["static"], Modifiers(Repeated, "Z", "M()"));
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

    [Fact]
    public void The_parts_of_a_partial_type_in_two_projects_stay_two_types()
    {
        // Finish runs once per project, so two projects' parts never reach one call.
        var inProjectOne = Assert.Single(WalkProject(("one/P.cs", "partial class P { int a; }\n")));
        var inProjectTwo = Assert.Single(WalkProject(("two/P.cs", "partial class P { int b; }\n")));

        Assert.Equal(["one/P.cs"], inProjectOne.Files);
        Assert.Equal(["two/P.cs"], inProjectTwo.Files);
    }

    [Fact]
    public void A_partial_types_base_resolves_to_the_one_merged_id_in_a_semantic_project()
    {
        using var repo = new SyntheticRepo();
        repo.Write("S.csproj", Project());
        repo.Write("a/Base.cs", "namespace N;\n\npublic class Base\n{\n}\n");
        repo.Write("b/P1.cs", "namespace N;\n\npublic partial class P : Base\n{\n    int a;\n}\n");
        repo.Write("c/P2.cs", "namespace N;\n\npartial class P\n{\n    int b;\n}\n");
        var baseId = repo.Commit("base");
        repo.Write("d/Other.cs", "namespace N;\n\nclass Other\n{\n}\n");
        var headId = repo.Commit("head");

        var head = Run(repo, baseId, headId).Head;

        // One type, so its id is plain and the base edge's `to` names it as it is.
        var edge = Assert.Single(head.Edges, e => e.From.Id == "class N.P");
        Assert.Equal(new TypeRef(Languages.CSharp, "class N.Base"), edge.To);
        Assert.Single(head.Types, t => t.Id == "class N.P");
    }

    /// <summary>The kind, key and signature of each member of the one type in <paramref name="source"/>, in source order.</summary>
    static List<(string Kind, string Key, string Signature)> Shapes(string source) =>
        [.. Assert.Single(Walk(source)).Members.Select(m => (m.Kind, m.Key, m.Signature))];

    [Fact]
    public void A_record_is_kind_record_and_its_positional_parameters_are_not_members()
    {
        var positional = Assert.Single(Walk("record R(int X);\n"));
        Assert.Equal("record", positional.Kind);
        Assert.Empty(positional.Members);

        var withBody = Assert.Single(Walk("record R(int X) { public int Y; public void M() { } }\n"));
        Assert.Equal(["Y", "M()"], withBody.Members.Select(m => m.Key));
    }

    [Fact]
    public void A_record_struct_is_kind_record_with_the_modifier_struct_and_a_record_class_has_none()
    {
        Assert.Equal(["struct"], Assert.Single(Walk("record struct S;\n")).Modifiers);
        Assert.Equal(["readonly", "struct"], Assert.Single(Walk("public readonly record struct S(int X);\n")).Modifiers);

        var recordClass = Assert.Single(Walk("public sealed record class C(int X);\n"));
        Assert.Equal("record", recordClass.Kind);
        Assert.Equal(["sealed"], recordClass.Modifiers);
    }

    [Fact]
    public void A_record_keeps_its_base_as_written_and_a_class_with_a_primary_constructor_has_no_parameter_members()
    {
        var derived = Assert.Single(Walk("record D(int X) : B(X);\n"));
        Assert.Equal("B", Assert.Single(derived.Bases).Written);

        var primary = Assert.Single(Walk("class P(int size) { int Other; }\n"));
        Assert.Equal(["Other"], primary.Members.Select(m => m.Key));
    }

    [Fact]
    public void A_delegate_is_kind_delegate_with_one_method_member_carrying_its_signature()
    {
        var type = Assert.Single(Walk("namespace N;\npublic delegate int D(string s);\n"));

        Assert.Equal(("delegate", "D", "N", "public"), (type.Kind, type.Name, type.Scope, type.Access));
        Assert.False(type.Partial);
        var member = Assert.Single(type.Members);
        Assert.Equal(("method", "D", "D(string s)", "int D(string s)", "public"), (member.Kind, member.Name, member.Key, member.Signature, member.Access));
    }

    [Fact]
    public void A_generic_delegate_carries_its_arity_in_the_name_and_the_key_and_its_parameters_in_the_signature()
    {
        var type = Assert.Single(Walk("delegate T F<T>(T x);\n"));

        Assert.Equal("F<>", type.Name);
        Assert.Equal("internal", type.Access);
        var member = Assert.Single(type.Members);
        Assert.Equal(("F<>(T x)", "T F<T>(T x)"), (member.Key, member.Signature));
    }

    [Fact]
    public void A_delegate_nested_in_a_type_takes_the_types_fqn_as_its_scope_and_the_default_access_of_a_nested_type()
    {
        var types = Walk("namespace N;\nclass C { delegate void Done(); }\ninterface I { delegate void Raised(); }\n");

        var nested = types.Single(t => t.Kind == "delegate" && t.Name == "Done");
        Assert.Equal(("N.C", "private"), (nested.Scope, nested.Access));
        var inInterface = types.Single(t => t.Kind == "delegate" && t.Name == "Raised");
        Assert.Equal(("N.I", "public"), (inInterface.Scope, inInterface.Access));
    }

    [Fact]
    public void The_members_of_an_enum_are_enumerators_with_access_none_and_the_value_as_written()
    {
        var type = Assert.Single(Walk("enum E { A, B = 2, C = A | B }\n"));

        Assert.Equal(("enum", "internal"), (type.Kind, type.Access));
        Assert.Equal(
            [("enumerator", "A", "A"), ("enumerator", "B", "B = 2"), ("enumerator", "C", "C = A | B")],
            type.Members.Select(m => (m.Kind, m.Key, m.Signature)));
        Assert.All(type.Members, m => Assert.Equal("none", m.Access));
    }

    [Fact]
    public void An_event_is_kind_event_keyed_by_its_name_whether_it_is_field_like_or_has_accessors()
    {
        var shapes = Shapes("class C { public event EventHandler Changed; event Action A, B; event Action<int> Custom { add { } remove { } } }\n");

        Assert.Equal(
            [
                ("event", "Changed", "event EventHandler Changed"),
                ("event", "A", "event Action A"),
                ("event", "B", "event Action B"),
                ("event", "Custom", "event Action<int> Custom"),
            ],
            shapes);
    }

    [Fact]
    public void An_indexer_is_a_property_keyed_this_with_its_parameter_types_as_written()
    {
        var type = Assert.Single(Walk("class C { public int this[int i] { get; } string this[int row,   in string name] { get { return null; } } }\n"));

        Assert.Equal(
            [("property", "this[int]", "int this[int i]"), ("property", "this[int, in string]", "string this[int row, in string name]")],
            type.Members.Select(m => (m.Kind, m.Key, m.Signature)));
        Assert.All(type.Members, m => Assert.Equal("this", m.Name));
        Assert.Equal("public", type.Members[0].Access);
        Assert.Equal("private", type.Members[1].Access);
    }

    [Fact]
    public void Operators_and_conversions_are_methods_named_operator_and_the_token_or_the_target_type()
    {
        var shapes = Shapes(
            "class C { public static C operator +(C a, C b) { return a; } public static bool operator ==(C a, C b) { return true; }"
            + " public static implicit operator int(C c) { return 0; } public static explicit operator Wrapper<int>(C c) { return null; } }\n");

        Assert.Equal(
            [
                ("method", "operator +(C a, C b)", "C operator +(C a, C b)"),
                ("method", "operator ==(C a, C b)", "bool operator ==(C a, C b)"),
                ("method", "operator int(C c)", "implicit operator int(C c)"),
                ("method", "operator Wrapper<int>(C c)", "explicit operator Wrapper<int>(C c)"),
            ],
            shapes);
    }

    [Fact]
    public void A_finalizer_is_a_method_keyed_with_a_tilde_and_the_types_plain_name()
    {
        Assert.Equal([("method", "~C()", "~C()")], Shapes("class C { ~C() { } }\n"));

        var generic = Assert.Single(Walk("class Foo<T> { ~Foo() { } Foo(int x) { } }\n"));
        Assert.Equal(["~Foo()", "Foo(int x)"], generic.Members.Select(m => m.Key));
        Assert.Equal("~Foo", generic.Members[0].Name);
    }

    [Fact]
    public void A_generic_method_carries_its_arity_in_the_key_and_its_type_parameters_in_the_signature()
    {
        Assert.Equal(
            [("method", "Map<>(int x)", "T Map<T>(int x)"), ("method", "Pair<,>()", "void Pair<A, B>()")],
            Shapes("class C { T Map<T>(int x) { return default; } void Pair<A, B>() { } }\n"));
    }

    [Fact]
    public void An_explicit_interface_implementation_is_named_with_the_interface_as_written_and_is_private()
    {
        var type = Assert.Single(Walk(
            "class C : IFoo { void IFoo.Bar(int x) { } int IFoo<int>.Size { get; } int IFoo.this[int i] { get { return 0; } }"
            + " event Action IFoo.Done { add { } remove { } } }\n"));

        Assert.Equal(
            [
                ("method", "IFoo.Bar(int x)", "void IFoo.Bar(int x)"),
                ("property", "IFoo<int>.Size", "int IFoo<int>.Size"),
                ("property", "IFoo.this[int]", "int IFoo.this[int i]"),
                ("event", "IFoo.Done", "event Action IFoo.Done"),
            ],
            type.Members.Select(m => (m.Kind, m.Key, m.Signature)));
        Assert.All(type.Members, m => Assert.Equal("private", m.Access));
        Assert.Equal(["IFoo.Bar", "IFoo<int>.Size", "IFoo.this", "IFoo.Done"], type.Members.Select(m => m.Name));
    }

    [Fact]
    public void An_explicit_implementation_does_not_collide_with_a_member_of_the_same_name()
    {
        var type = Assert.Single(Walk("class C : IFoo { public void Bar() { } void IFoo.Bar() { } }\n"));

        Assert.Equal(["Bar()", "IFoo.Bar()"], type.Members.Select(m => m.Key));
    }

    [Fact]
    public void A_type_nested_in_a_generic_type_has_the_generics_fqn_as_its_scope()
    {
        var types = Walk("namespace N;\nclass Outer<T> { class Inner { } }\n");

        Assert.Equal("N.Outer<>", types.Single(t => t.Name == "Inner").Scope);
    }

    [Fact]
    public void A_property_never_yields_accessor_or_backing_field_members()
    {
        var type = Assert.Single(Walk("class C { public int Count { get; set; } public string Name { get; init; } = \"\"; }\n"));

        Assert.Equal(["Count", "Name"], type.Members.Select(m => m.Key));
        Assert.All(type.Members, m => Assert.Equal("property", m.Kind));
    }

    [Fact]
    public void An_explicit_interface_member_with_no_name_and_a_declaration_with_no_name_are_not_emitted()
    {
        // The syntax errors are counted by the extractor; the walker never emits an empty id or key (schema minLength 1).
        var type = Assert.Single(Walk("class A { void IFoo.() { } int IFoo. { get; } public void M() { } }\n"));

        Assert.Equal("M()", Assert.Single(type.Members).Key);
    }

    static string Nest(int levels)
    {
        var text = new StringBuilder();
        for (var i = 0; i < levels; i++)
        {
            text.Append("class C").Append(i).Append(" { ");
        }

        text.Append('}', levels);
        return text.ToString();
    }

    [Fact]
    public void Declarations_nested_to_the_cap_are_walked()
    {
        Assert.Equal(CSharpSyntaxModel.MaxNesting, Walk(Nest(CSharpSyntaxModel.MaxNesting)).Count);
    }

    [Fact]
    public void Declarations_nested_past_the_cap_end_the_walk_with_the_exception_the_extractor_handles()
    {
        Assert.Throws<InsufficientExecutionStackException>(() => Walk(Nest(CSharpSyntaxModel.MaxNesting + 1)));
    }

    [Fact]
    public void A_file_nested_past_the_cap_reads_as_partial_and_the_run_still_succeeds()
    {
        using var repo = new SyntheticRepo();
        repo.Write("D.csproj", Project());
        repo.Write("Fine.cs", "namespace N;\n\nclass Fine\n{\n}\n");
        var baseId = repo.Commit("base");
        repo.Write("Deep.cs", Nest(CSharpSyntaxModel.MaxNesting + 1) + "\n");
        var headId = repo.Commit("head");

        var head = Run(repo, baseId, headId).Head;

        Assert.Equal(1, head.Files.Single(f => f.Path == "Deep.cs").ErrorNodes);
        Assert.DoesNotContain(head.Types, t => t.Name.StartsWith("C0", StringComparison.Ordinal));
        Assert.Contains(head.Types, t => t.Id == "class N.Fine");
    }

    [Fact]
    public void A_method_that_drops_static_is_a_modified_member_with_its_modifiers_before_and_after()
    {
        using var repo = new SyntheticRepo();
        repo.Write("P.csproj", Project());
        repo.Write("C.cs", "namespace N;\n\npublic class C\n{\n    public static int Count() => 0;\n}\n");
        var baseId = repo.Commit("base");
        repo.Write("C.cs", "namespace N;\n\npublic class C\n{\n    public int Count() => 0;\n}\n");
        var headId = repo.Commit("head");

        var result = Run(repo, baseId, headId);

        Assert.Equal(["static"], Assert.Single(result.Base.Types, t => t.Id == "class N.C").Members.Single(m => m.Key == "Count()").Modifiers);
        Assert.Equal([], Assert.Single(result.Head.Types, t => t.Id == "class N.C").Members.Single(m => m.Key == "Count()").Modifiers);

        var type = Assert.Single(result.Diff.Types);
        Assert.Equal(("class N.C", "modified"), (type.Id, type.State));
        var member = Assert.Single(type.Members);
        Assert.Equal(("Count()", "modified"), (member.Key, member.State));
        Assert.Equal(["static"], member.ModifiersBefore);
        Assert.Equal([], member.ModifiersAfter);
        Assert.Equal(("int Count()", "int Count()"), (member.SignatureBefore, member.SignatureAfter));
        Assert.Equal(("public", "public"), (member.AccessBefore, member.AccessAfter));
    }

    [Fact]
    public void Every_shape_the_walker_spells_is_listed_in_the_readme_identity_section()
    {
        var readme = File.ReadAllText(Path.Combine(RepoRoot.Find(), "docs", "schema", "README.md"));
        var identity = readme[readme.IndexOf("**`csharp`**", StringComparison.Ordinal)..];

        foreach (var shape in new[]
                 {
                     "record struct", "`delegate`", "`enumerator`", "`event`", "this[<parameter types as written>]", "operator +",
                     "operator int(C c)", "~Name()", "IFoo.Bar", "Map<>(int x)", "declared in one part and implemented in another", "at most 64",
                     "the modifiers written on its declaration",
                 })
        {
            Assert.Contains(shape, identity);
        }
    }
}
