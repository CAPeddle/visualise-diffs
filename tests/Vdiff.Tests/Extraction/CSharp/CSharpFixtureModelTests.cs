using System.Text.Json;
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
/// Model-level checks of the C# fixtures while their diff goldens wait for the differ (Phase 5): each fixture is run
/// through the real CLI and the base and head models are read back and compared with what the golden says should be
/// there. Every repository is synthetic (D-09).
/// </summary>
[Collection("sidecar")]
[Trait("Category", "Extractors")]
public class CSharpFixtureModelTests
{
    static readonly JsonSerializerOptions ReadOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    static T ReadJson<T>(string path) => JsonSerializer.Deserialize<T>(File.ReadAllText(path), ReadOptions)!;

    static string FixtureDirectory(string shape) => Path.Combine(RepoRoot.Find(), "tests", "fixtures", shape);

    static void WithModels(string shape, Action<ModelFile, ModelFile> check)
    {
        var fixture = FixtureLoader.Load(FixtureDirectory(shape), FixtureKind.Synthetic);
        var (repo, baseId, headId) = FixtureHarness.BuildSyntheticRepo(fixture);
        using (repo)
        {
            var outDir = Path.Combine(repo.Root, "fixture-out");
            var run = FixtureHarness.RunCli(FixtureHarness.CliArguments(fixture, repo.RepoDir, baseId, headId, outDir, configAsFlags: false), outDir);
            Assert.True(run.ExitCode == 0 && run.Stderr.Length == 0, $"{shape}: exit {run.ExitCode}: {run.Stderr}");
            check(
                ReadJson<ModelFile>(Path.Combine(outDir, "base.model.json")),
                ReadJson<ModelFile>(Path.Combine(outDir, "head.model.json")));
        }
    }

    static void AssertEveryFileIsSyntaxOnlyCSharp(ModelFile model, string reason)
    {
        var files = model.Files.Where(f => f.Language == Languages.CSharp).ToList();
        Assert.NotEmpty(files);
        Assert.All(files, f =>
        {
            Assert.Equal(Modes.SyntaxOnly, f.Mode);
            Assert.Equal(reason, f.FallbackReason);
        });
        var language = Assert.Single(model.Extraction.Languages, l => l.Language == Languages.CSharp);
        Assert.Equal(Modes.SyntaxOnly, language.Mode);
        Assert.Equal(reason, language.FallbackReason);
        Assert.Null(language.UnresolvedSymbols);
    }

    static void AssertEveryFileIsSemanticCSharp(ModelFile model)
    {
        var files = model.Files.Where(f => f.Language == Languages.CSharp).ToList();
        Assert.NotEmpty(files);
        Assert.All(files, f =>
        {
            Assert.Equal(Modes.Semantic, f.Mode);
            Assert.Null(f.FallbackReason);
        });
        var language = Assert.Single(model.Extraction.Languages, l => l.Language == Languages.CSharp);
        Assert.Equal(Modes.Semantic, language.Mode);
        Assert.Null(language.FallbackReason);
    }

    [Fact]
    public void The_csharp_fixture_models_hold_the_golden_ids_keys_and_signatures_and_label_every_file_semantic()
    {
        WithModels("csharp", (baseModel, head) =>
        {
            AssertEveryFileIsSemanticCSharp(baseModel);
            AssertEveryFileIsSemanticCSharp(head);

            // D-01: the project's unchanged Document.cs is extracted too, on both sides.
            Assert.Equal(
                ["src/Synthetic.Orders/Document.cs", "src/Synthetic.Orders/Foo.cs", "src/Synthetic.Orders/OrderService.cs"],
                baseModel.Files.Select(f => f.Path));
            Assert.Equal(
                [
                    "src/Synthetic.Orders/Document.cs",
                    "src/Synthetic.Orders/Foo.cs",
                    "src/Synthetic.Orders/Invoice.cs",
                    "src/Synthetic.Orders/OrderService.cs",
                ],
                head.Files.Select(f => f.Path));
            Assert.All(head.Files, f => Assert.Equal(0, f.ErrorNodes));

            Assert.Equal(
                [
                    "class Synthetic.Orders.Document",
                    "class Synthetic.Orders.Foo",
                    "class Synthetic.Orders.Foo<>",
                    "class Synthetic.Orders.Invoice",
                    "class Synthetic.Orders.OrderService",
                    "class Synthetic.Orders.OrderService.Receipt",
                ],
                head.Types.Select(t => t.Id).Order(StringComparer.Ordinal));
            Assert.Empty(head.Duplicates);

            var foo = head.Types.Single(t => t.Id == "class Synthetic.Orders.Foo");
            Assert.Equal(["Reset()", "Reset(int to)"], foo.Members.Select(m => m.Key));
            Assert.Equal("void Reset(int to)", foo.Members.Single(m => m.Key == "Reset(int to)").Signature);

            var generic = head.Types.Single(t => t.Id == "class Synthetic.Orders.Foo<>");
            Assert.Equal("Foo<>", generic.Name);
            Assert.Equal("T Value", generic.Members.Single(m => m.Key == "Value").Signature);

            var receipt = head.Types.Single(t => t.Id == "class Synthetic.Orders.OrderService.Receipt");
            Assert.Equal("Synthetic.Orders.OrderService", receipt.Scope);

            var service = head.Types.Single(t => t.Id == "class Synthetic.Orders.OrderService");
            var submit = service.Members.Single(m => m.Key == "Submit(Order order)");
            Assert.Equal("bool Submit(Order order)", submit.Signature);
            Assert.Equal("public", submit.Access);
            var retry = service.Members.Single(m => m.Key == "RetryCount");
            Assert.Equal("protected", retry.Access);
            Assert.Equal("int RetryCount", retry.Signature);
            Assert.DoesNotContain(service.Members, m => m.Key.Contains("get", StringComparison.Ordinal));

            // The base edge names the base as written and, from the semantic model, the full id of the type it resolves to.
            var edge = Assert.Single(head.Edges);
            Assert.Equal(EdgeKinds.Base, edge.Kind);
            Assert.Equal(new TypeRef(Languages.CSharp, "class Synthetic.Orders.Invoice"), edge.From);
            Assert.Equal("Document", edge.ToName);
            Assert.Equal(new TypeRef(Languages.CSharp, "class Synthetic.Orders.Document"), edge.To);
            Assert.Empty(baseModel.Edges);

            // Base side: the golden's removed member and the narrower access are on the base model.
            var baseService = baseModel.Types.Single(t => t.Id == "class Synthetic.Orders.OrderService");
            Assert.Equal("public", baseService.Members.Single(m => m.Key == "RetryCount").Access);
            Assert.Contains(baseService.Members, m => m.Key == "Cancel(int id)");
        });
    }

    [Fact]
    public void The_cross_stack_fixture_models_hold_the_dashboard_class_on_both_sides()
    {
        WithModels("cross-stack", (baseModel, head) =>
        {
            foreach (var model in new[] { baseModel, head })
            {
                AssertEveryFileIsSemanticCSharp(model);
                var dashboard = Assert.Single(model.Types, t => t.Id == "class Synthetic.App.Dashboard");
                Assert.Equal(Languages.CSharp, dashboard.Language);
                var refresh = Assert.Single(dashboard.Members);
                Assert.Equal("Refresh()", refresh.Key);
                Assert.Equal("int Refresh()", refresh.Signature);
            }
        });
    }

    [Fact]
    public void A_web_sdk_project_is_syntax_only_with_unsupported_sdk_on_both_sides_and_still_lists_its_types()
    {
        using var repo = new SyntheticRepo();
        const string Project = "<Project Sdk=\"Microsoft.NET.Sdk.Web\">\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n  </PropertyGroup>\n</Project>\n";
        repo.Write("web/Web.csproj", Project);
        repo.Write("web/Handler.cs", "namespace Synthetic.Web;\n\npublic class Handler\n{\n    public int Count() { return 1; }\n}\n");
        var baseId = repo.Commit("base");
        repo.Write("web/Handler.cs", "namespace Synthetic.Web;\n\npublic class Handler\n{\n    public int Count() { return 1; }\n    public void Reset() { }\n}\n");
        var headId = repo.Commit("head");

        using var workspace = TreeWorkspace.Create(Path.Combine(repo.Root, "trees"), _ => null);
        var result = TracerPipeline.Run(
            new GitObjectReader(repo.RepoDir), new TreeExporter(repo.RepoDir), baseId, headId, workspace.Roots, [], [], [new CSharpExtractor(ReferencePacks.FromEnvironment())]);

        foreach (var model in new[] { result.Base, result.Head })
        {
            AssertEveryFileIsSyntaxOnlyCSharp(model, CSharpExtractor.ReasonUnsupportedSdk);
            Assert.Equal("class Synthetic.Web.Handler", Assert.Single(model.Types).Id);
        }

        Assert.Equal(["Count()", "Reset()"], result.Head.Types.Single().Members.Select(m => m.Key));
    }

    [Fact]
    public void A_declaration_without_a_name_and_an_explicit_interface_member_are_not_emitted()
    {
        // The syntax errors are counted by the extractor; the walker never emits an empty id or key (schema minLength 1).
        var source = "class { }\nclass A { int ; public void M() { } void IFoo.Bar() { } int IFoo.Size { get; } }\n";
        var offsets = Utf8Offsets.Build(System.Text.Encoding.UTF8.GetBytes(source));
        var tree = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(
            Microsoft.CodeAnalysis.Text.SourceText.From(offsets.Text), path: "a.cs");

        var types = CSharpSyntaxModel.Walk(tree, "a.cs", offsets);

        var type = Assert.Single(types);
        Assert.Equal("A", type.Name);
        Assert.Equal("M()", Assert.Single(type.Members).Key);
    }

    [Fact]
    public void A_changed_file_no_project_holds_is_extracted_alone_and_labelled_no_project()
    {
        using var repo = new SyntheticRepo();
        repo.Write("tools/Loose.cs", "namespace Synthetic.Tools;\n\npublic class Loose\n{\n}\n");
        var baseId = repo.Commit("base");
        repo.Write("tools/Loose.cs", "namespace Synthetic.Tools;\n\npublic class Loose\n{\n    public int Size;\n}\n");
        var headId = repo.Commit("head");

        using var workspace = TreeWorkspace.Create(Path.Combine(repo.Root, "trees"), _ => null);
        var result = TracerPipeline.Run(
            new GitObjectReader(repo.RepoDir), new TreeExporter(repo.RepoDir), baseId, headId, workspace.Roots, [], [], [new CSharpExtractor(ReferencePacks.FromEnvironment())]);

        var file = Assert.Single(result.Head.Files);
        Assert.Equal(("tools/Loose.cs", Languages.CSharp, Modes.SyntaxOnly, CSharpExtractor.ReasonNoProject), (file.Path, file.Language, file.Mode, file.FallbackReason));
        Assert.Equal("Size", Assert.Single(Assert.Single(result.Head.Types).Members).Key);
    }
}
