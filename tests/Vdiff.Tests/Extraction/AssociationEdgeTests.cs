using Vdiff.Core.Extraction;
using Vdiff.Core.Extraction.CSharp;
using Vdiff.Core.Git;
using Vdiff.Core.Model;
using Vdiff.Core.Output;
using Vdiff.Core.Pipeline;
using Vdiff.Tests.Support;

namespace Vdiff.Tests.Extraction;

/// <summary>
/// The association rule (D-11 as amended, D-13): a field produces an edge only when its type resolves to a
/// modelled type of the same language. Hand-made extractor outputs; no process and no repository.
/// </summary>
public class AssociationEdgeTests
{
    static readonly SourceSpan Span = new(0, 1, 1, 1);

    static TypeModel Type(string language, string id, string fqn, string kind = "class") =>
        new(language, id, fqn, kind, fqn[(fqn.LastIndexOfAny([':', '.']) + 1)..], "", null, false, "a.h", null, [], [], Span, []);

    static ExtractedMember Field(string key, string? type, string? resolvedId = null, string kind = "field") =>
        new(key, kind, "public", [], key, "signature", Span, type, resolvedId);

    static ExtractedType Extracted(string language, string kind, string scope, string name, params ExtractedMember[] members) =>
        new(language, kind, name, scope, null, false, "a.h", null, [], [], Span, members);

    static ModelFile Build(params ExtractedType[] types) =>
        ModelBuilder.Build(
            [new ExtractorOutput(
                [.. types.Select(t => t.File).Distinct().Select(f => new ExtractedFile(f, types[0].Language, Modes.SyntaxOnly, null, 0, null))],
                types, [], [], "test", [])],
            []);

    [Theory]
    [InlineData("Formatter", "Formatter")]
    [InlineData("const Formatter", "Formatter")]
    [InlineData("Formatter const", "Formatter")]
    [InlineData("Formatter*", "Formatter")]
    [InlineData("Formatter &", "Formatter")]
    [InlineData("const  Formatter *  const", "Formatter")]
    [InlineData("volatile Formatter*const", "Formatter")]
    [InlineData("Engine^", "Engine")]
    [InlineData("Engine%", "Engine")]
    [InlineData("gcroot<Engine^>", "Engine")]
    [InlineData("msclr::gcroot<Engine^>", "Engine")]
    [InlineData("gcroot<System::Object^>", "System::Object")]
    [InlineData("std::vector<Formatter>", "std::vector<Formatter>")]
    [InlineData("std::map<A,  B>", "std::map<A, B>")]
    [InlineData("constant_holder", "constant_holder")]
    [InlineData("gcroot<A>::inner", "gcroot<A>::inner")]
    public void ToName_removes_qualifiers_declarators_and_an_outer_gcroot(string written, string expected) =>
        Assert.Equal(expected, AssociationResolver.ToName(written));

    [Fact]
    public void A_field_of_a_modelled_type_gives_one_association_edge()
    {
        var report = Type(Languages.Cpp, "class synthetic::Report", "synthetic::Report");
        var formatter = Type(Languages.Cpp, "class synthetic::Formatter", "synthetic::Formatter");

        var edge = AssociationResolver.Resolve(Field("formatter", "Formatter"), report, [report, formatter]);

        Assert.Equal(
            new EdgeModel(
                EdgeKinds.Association,
                new TypeRef(Languages.Cpp, "class synthetic::Report"),
                new TypeRef(Languages.Cpp, "class synthetic::Formatter"),
                "Formatter",
                "formatter"),
            edge);
    }

    [Theory]
    [InlineData("std::vector<Formatter>")]
    [InlineData("int")]
    [InlineData("System::Object")]
    [InlineData("gcroot<System::Object^>")]
    [InlineData("Report")]
    [InlineData("Report*")]
    public void A_field_whose_type_resolves_to_nothing_modelled_or_to_itself_gives_no_edge(string written)
    {
        var report = Type(Languages.Cpp, "class synthetic::Report", "synthetic::Report");
        var formatter = Type(Languages.Cpp, "class synthetic::Formatter", "synthetic::Formatter");

        Assert.Null(AssociationResolver.Resolve(Field("f", written), report, [report, formatter]));
    }

    [Fact]
    public void Only_members_of_kind_field_produce_an_edge()
    {
        var report = Type(Languages.Cpp, "class synthetic::Report", "synthetic::Report");
        var formatter = Type(Languages.Cpp, "class synthetic::Formatter", "synthetic::Formatter");

        Assert.Null(AssociationResolver.Resolve(Field("f", "Formatter", kind: "property"), report, [report, formatter]));
        Assert.Null(AssociationResolver.Resolve(Field("f", "Formatter", kind: "method"), report, [report, formatter]));
        Assert.Null(AssociationResolver.Resolve(Field("f", null), report, [report, formatter]));
    }

    [Fact]
    public void A_type_of_another_language_is_not_a_target()
    {
        var holder = Type(Languages.Cpp, "class Holder", "Holder");
        var managed = Type(Languages.CppCli, "class Formatter", "Formatter");

        Assert.Null(AssociationResolver.Resolve(Field("f", "Formatter"), holder, [holder, managed]));
    }

    [Fact]
    public void A_name_that_matches_two_types_is_ambiguous_and_gives_no_edge()
    {
        var holder = Type(Languages.Cpp, "class Holder", "Holder");
        var a = Type(Languages.Cpp, "class a::Formatter", "a::Formatter");
        var b = Type(Languages.Cpp, "class b::Formatter", "b::Formatter");

        Assert.Null(AssociationResolver.Resolve(Field("f", "Formatter"), holder, [holder, a, b]));
        Assert.NotNull(AssociationResolver.Resolve(Field("f", "a::Formatter"), holder, [holder, a, b]));
    }

    [Fact]
    public void A_csharp_field_takes_the_resolved_id_and_only_when_it_is_a_modelled_csharp_type()
    {
        var order = Type(Languages.CSharp, "class Shop.Order", "Shop.Order");
        var customer = Type(Languages.CSharp, "class Shop.Customer", "Shop.Customer");
        var native = Type(Languages.Cpp, "class Shop.Ghost", "Shop.Ghost");
        IReadOnlyList<TypeModel> all = [order, customer, native];

        var edge = AssociationResolver.Resolve(Field("customer", "Customer", "class Shop.Customer"), order, all);
        Assert.Equal(
            new EdgeModel(
                EdgeKinds.Association,
                new TypeRef(Languages.CSharp, "class Shop.Order"),
                new TypeRef(Languages.CSharp, "class Shop.Customer"),
                "Customer",
                "customer"),
            edge);

        Assert.Null(AssociationResolver.Resolve(Field("x", "Unknown", "class Elsewhere.Unknown"), order, all));
        Assert.Null(AssociationResolver.Resolve(Field("x", "Customer"), order, all));
        // The syntactic rule is never applied to C#, and a type of another language is no target.
        Assert.Null(AssociationResolver.Resolve(Field("x", "Customer", null), order, all));
        Assert.Null(AssociationResolver.Resolve(Field("x", "Ghost", "class Shop.Ghost"), order, all));
        Assert.Null(AssociationResolver.Resolve(Field("self", "Order", "class Shop.Order"), order, all));
    }

    [Fact]
    public void The_model_builder_adds_the_edge_with_the_final_member_key_and_no_edge_for_unresolved_fields()
    {
        var model = Build(
            Extracted(Languages.Cpp, "class", "synthetic", "Report", Field("formatter", "Formatter"), Field("n", "int"), Field("v", "std::vector<Formatter>")),
            Extracted(Languages.Cpp, "class", "synthetic", "Formatter"));

        var edge = Assert.Single(model.Edges);
        Assert.Equal(EdgeKinds.Association, edge.Kind);
        Assert.Equal("class synthetic::Report", edge.From.Id);
        Assert.Equal("class synthetic::Formatter", edge.To!.Id);
        Assert.Equal("Formatter", edge.ToName);
        Assert.Equal("formatter", edge.Via);
    }

    [Fact]
    public void A_repeated_member_key_makes_the_edge_name_the_suffixed_member()
    {
        var model = Build(
            Extracted(Languages.Cpp, "class", "", "Holder", Field("f", "Part"), Field("f", "int")),
            Extracted(Languages.Cpp, "class", "", "Part"));

        var edge = Assert.Single(model.Edges);
        var holder = model.Types.Single(t => t.Id == "class Holder");
        Assert.Contains(holder.Members, m => m.Key == edge.Via);
        Assert.Equal("f#a.h", edge.Via);
    }

    [Fact]
    public void The_model_builder_never_emits_an_association_to_a_type_that_is_not_modelled()
    {
        var model = Build(Extracted(Languages.Cpp, "class", "", "Holder", Field("a", "Missing"), Field("b", "gcroot<System::Object^>")));

        Assert.Empty(model.Edges);
    }

    [Fact]
    public void Resolution_stays_a_lookup_not_a_scan_over_a_large_model()
    {
        var types = Enumerable.Range(0, 3000)
            .Select(i => Extracted(Languages.Cpp, "class", "ns", "T" + i, Field("next", "T" + ((i + 1) % 3000))))
            .ToArray();

        var model = Build(types);

        Assert.Equal(3000, model.Edges.Count(e => e.Kind == EdgeKinds.Association));
    }
}

/// <summary>
/// D-13 for C#: a field whose type resolves semantically to a modelled <c>csharp</c> type gets an association edge, and
/// only then. Run through the real pipeline against the hermetic <c>net10.0</c> pack; the class is in the sidecar
/// collection because other classes of it swap the reference-pack variables for a moment. Every repository is synthetic (D-09).
/// </summary>
[Collection("sidecar")]
[Trait("Category", "Extractors")]
public class CSharpAssociationEdgeTests
{
    const string Project =
        "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n    <Nullable>enable</Nullable>\n  </PropertyGroup>\n</Project>\n";

    /// <summary>
    /// Seven references resolve to a modelled type or a framework one, one does not (<c>Missing</c>), so the
    /// project stays under the default threshold. <c>Box&lt;B&gt;</c> is a constructed generic of a modelled type.
    /// </summary>
    const string Source = """
        using System.Collections.Generic;

        namespace N;

        public class B { }

        public struct S { }

        public class Box<T> { }

        public class A
        {
            B b;
            B? maybe;
            B[] many;
            B[][] jagged;
            B[,] grid;
            B p, q;
            S? nullableValue;
            List<B> list;
            Box<B> boxed;
            int n;
            Missing m;
            public B Prop { get; set; }
        }
        """;

    static ModelFile Head(string source, string? config = null)
    {
        using var repo = new SyntheticRepo();
        if (config is not null)
        {
            repo.Write(".visualise-diffs.yml", config);
        }

        repo.Write("lib/Lib.csproj", Project);
        repo.Write("lib/A.cs", "namespace N;\n\npublic class Other { }\n");
        var baseId = repo.Commit("base");
        repo.Write("lib/A.cs", source);
        var headId = repo.Commit("head");

        using var workspace = TreeWorkspace.Create(Path.Combine(repo.Root, "trees"), _ => null);
        return TracerPipeline.Run(
            new GitObjectReader(repo.RepoDir),
            new TreeExporter(repo.RepoDir),
            baseId,
            headId,
            workspace.Roots,
            [],
            [],
            [new CSharpExtractor(ReferencePacks.FromEnvironment())]).Head;
    }

    static List<(string Via, string To, string ToName)> Associations(ModelFile model) =>
        [.. model.Edges
            .Where(e => e.Kind == EdgeKinds.Association)
            .Select(e => (e.Via!, e.To!.Id, e.ToName))
            .OrderBy(e => e.Item1, StringComparer.Ordinal)];

    [Fact]
    public void Fields_of_a_modelled_type_get_an_edge_arrays_and_nullables_unwrap_and_the_rest_get_none()
    {
        var model = Head(Source);

        Assert.Equal(
            [
                ("b", "class N.B", "B"),
                ("grid", "class N.B", "B"),
                ("jagged", "class N.B", "B"),
                ("many", "class N.B", "B"),
                ("maybe", "class N.B", "B"),
                ("nullableValue", "struct N.S", "S"),
                ("p", "class N.B", "B"),
                ("q", "class N.B", "B"),
            ],
            Associations(model));

        // Every edge starts at the declaring type, and the language entry says the project stayed semantic.
        Assert.All(model.Edges.Where(e => e.Kind == EdgeKinds.Association), e => Assert.Equal(new TypeRef(Languages.CSharp, "class N.A"), e.From));
        Assert.Equal(Modes.Semantic, Assert.Single(model.Extraction.Languages, l => l.Language == Languages.CSharp).Mode);
    }

    [Fact]
    public void An_auto_property_a_constructed_generic_and_an_unresolved_type_give_no_edge()
    {
        var model = Head(Source);

        var vias = Associations(model).Select(e => e.Via).ToList();
        Assert.DoesNotContain("Prop", vias);
        Assert.DoesNotContain("list", vias);
        Assert.DoesNotContain("boxed", vias);
        Assert.DoesNotContain("n", vias);
        Assert.DoesNotContain("m", vias);
    }

    [Fact]
    public void The_same_project_forced_syntax_only_gives_no_csharp_edge_and_the_same_member_keys()
    {
        var semantic = Head(Source);

        // Threshold 0 with the one unresolved reference (`Missing`) forces the fallback on both sides.
        var syntaxOnly = Head(Source, "csharp:\n  max_unresolved_share: 0\n");

        var language = Assert.Single(syntaxOnly.Extraction.Languages, l => l.Language == Languages.CSharp);
        Assert.Equal((Modes.SyntaxOnly, "unresolved-over-threshold"), (language.Mode, language.FallbackReason));
        Assert.DoesNotContain(syntaxOnly.Edges, e => e.Kind == EdgeKinds.Association);
        Assert.Equal(MemberKeys(semantic), MemberKeys(syntaxOnly));
    }

    static List<string> MemberKeys(ModelFile model) =>
        [.. model.Types.SelectMany(t => t.Members.Select(m => $"{t.Id} | {m.Key}"))];

    [Fact]
    public void The_walker_records_a_field_type_without_a_trailing_question_mark_or_array_ranks()
    {
        const string Text = "namespace N;\nclass A\n{\n    B b;\n    B? maybe;\n    B[] many;\n    B?[,][] mixed;\n    System.Collections.Generic.List<B> list;\n    int*  ptr;\n    N.B  qualified, other;\n}\n";
        var offsets = Utf8Offsets.Build(System.Text.Encoding.UTF8.GetBytes(Text));
        var tree = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(Microsoft.CodeAnalysis.Text.SourceText.From(offsets.Text), path: "a.cs");

        var members = CSharpSyntaxModel.Walk(tree, "a.cs", offsets).Single().Members;

        Assert.Equal(
            [
                ("b", "B"),
                ("maybe", "B"),
                ("many", "B"),
                ("mixed", "B"),
                ("list", "System.Collections.Generic.List<B>"),
                ("ptr", "int*"),
                ("qualified", "N.B"),
                ("other", "N.B"),
            ],
            members.Select(m => (m.Key, m.FieldType!)));
        Assert.All(members, m => Assert.Null(m.FieldTypeResolvedId));
    }
}
