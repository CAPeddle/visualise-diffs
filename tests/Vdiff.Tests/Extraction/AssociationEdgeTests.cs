using Vdiff.Core.Extraction;
using Vdiff.Core.Model;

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
        new(key, kind, "public", key, "signature", Span, type, resolvedId);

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
