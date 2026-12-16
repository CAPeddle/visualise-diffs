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
    public void A_declaration_without_a_name_is_not_emitted()
    {
        // The syntax errors are counted by the extractor; the walker never emits an empty id or key (schema minLength 1).
        var source = "class { }\nclass A { int ; public void M() { } }\n";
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

    static string Project(string framework) =>
        $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{framework}</TargetFramework>\n  </PropertyGroup>\n</Project>\n";

    [Fact]
    public void Phase5_W3_cli_models()
    {
        using var repo = new SyntheticRepo();
        repo.Write("src/Alpha/Alpha.csproj", Project("net10.0"));
        repo.Write("src/Beta/Beta.csproj", Project("net10.0"));
        repo.Write("src/Alpha/Shared.cs", "namespace Demo; class Shared { }\n");
        repo.Write("src/Alpha/Hidden.cs", "// <auto-generated/>\nnamespace Demo; class Hidden { }\n");
        repo.Write("src/Alpha/Derived.cs", "namespace Demo; class Derived : Shared { } class Excluded : Hidden { }\n");
        repo.Write("src/Beta/Shared.cs", "namespace Demo; class Shared { } class Hidden { }\n");
        var baseId = repo.Commit("base");
        repo.Write("src/Alpha/Shared.cs", "namespace Demo; class Shared { int Added; }\n");
        repo.Write("src/Beta/Shared.cs", "namespace Demo; class Shared { int Added; } class Hidden { }\n");
        var headId = repo.Commit("head");

        var run = FixtureHarness.RunCli(
            ["--repo", repo.RepoDir, "--base", baseId, "--head", headId, "--out", repo.OutDir], repo.OutDir);
        Assert.Equal((0, ""), (run.ExitCode, run.Stderr));
        foreach (var name in new[] { "base.model.json", "head.model.json" })
        {
            var model = ReadJson<ModelFile>(Path.Combine(repo.OutDir, name));
            AssertEveryFileIsSemanticCSharp(model);
            Assert.Equal(["class Demo.Shared#src/Alpha/Shared.cs", "class Demo.Shared#src/Beta/Shared.cs"],
                model.Types.Where(t => t.Name == "Shared").Select(t => t.Id));
            Assert.Equal("src/Beta/Shared.cs", Assert.Single(model.Types, t => t.Name == "Hidden").File);
            var identities = model.Types.Select(t => new TypeRef(t.Language, t.Id)).ToHashSet();
            Assert.All(model.Edges.Where(e => e.To is not null), e => Assert.Contains(e.To!, identities));
            var derived = Assert.Single(model.Edges, e => e.From.Id == "class Demo.Derived");
            Assert.Equal("Shared", derived.ToName);
            Assert.Equal(new TypeRef(Languages.CSharp, "class Demo.Shared#src/Alpha/Shared.cs"), derived.To);
            var excluded = Assert.Single(model.Edges, e => e.From.Id == "class Demo.Excluded");
            Assert.Equal("Hidden", excluded.ToName);
            Assert.Null(excluded.To);
        }
    }

    /// <summary>Every id, key and signature of a model, in model order, to compare runs that differ only in mode.</summary>
    static List<string> Identity(ModelFile model) =>
        [.. model.Types.SelectMany(t => t.Members
            .Select(m => $"{t.Id} | {m.Key} | {m.Signature}")
            .Prepend($"{t.Id} | {t.Fqn} | {string.Join(",", t.Bases)}"))];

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

    [Fact]
    public void Each_semantic_file_reports_its_unresolved_count_and_the_language_entry_sums_them()
    {
        var fixture = FixtureLoader.Load(FixtureDirectory("csharp"), FixtureKind.Synthetic);
        var (repo, baseId, headId) = FixtureHarness.BuildSyntheticRepo(fixture);
        using (repo)
        {
            using var workspace = TreeWorkspace.Create(Path.Combine(repo.Root, "trees"), _ => null);
            var extractor = new CapturingExtractor(new CSharpExtractor(ReferencePacks.FromEnvironment()));
            var result = TracerPipeline.Run(
                new GitObjectReader(repo.RepoDir), new TreeExporter(repo.RepoDir), baseId, headId, workspace.Roots, [], [], [extractor]);

            var (baseOutput, headOutput) = extractor.Outputs!.Value;
            foreach (var (output, model) in new[] { (baseOutput, result.Base), (headOutput, result.Head) })
            {
                // The one unresolved reference is the parameter type Order of OrderService.Submit.
                var service = output.Files.Single(f => f.Path == "src/Synthetic.Orders/OrderService.cs");
                Assert.Equal(1, service.UnresolvedSymbols);
                Assert.All(output.Files.Where(f => f != service), f => Assert.Equal(0, f.UnresolvedSymbols));
                Assert.Equal(1, Assert.Single(model.Extraction.Languages, l => l.Language == Languages.CSharp).UnresolvedSymbols);
            }
        }
    }

    [Fact]
    public void A_declaration_level_reference_that_does_not_resolve_is_counted_once_wherever_it_appears()
    {
        using var repo = new SyntheticRepo();

        // 6 of the 8 references are unresolved on purpose; a share of 1 keeps the project semantic so the counts are read in that mode.
        repo.Write(".visualise-diffs.yml", "csharp:\n  max_unresolved_share: 1\n");
        repo.Write("lib/Lib.csproj", Project("net10.0"));
        repo.Write("lib/A.cs", "namespace Synthetic.Lib;\n\npublic class A { }\n");
        var baseId = repo.Commit("base");
        // Missing types in a base, a field, a property, a method return, a parameter and a constructor parameter; `int` and `A` resolve.
        repo.Write(
            "lib/B.cs",
            "namespace Synthetic.Lib;\n\npublic class B : Gone1, A\n{\n    public Gone2 F;\n    public Gone3 P { get; set; }\n"
            + "    public Gone4 M(int x, Gone5 y) { return null; }\n    public B(Gone6 z) { }\n}\n");
        var headId = repo.Commit("head");

        using var workspace = TreeWorkspace.Create(Path.Combine(repo.Root, "trees"), _ => null);
        var extractor = new CapturingExtractor(new CSharpExtractor(ReferencePacks.FromEnvironment()));
        var result = TracerPipeline.Run(
            new GitObjectReader(repo.RepoDir), new TreeExporter(repo.RepoDir), baseId, headId, workspace.Roots, [], [], [extractor]);

        var head = extractor.Outputs!.Value.Head;
        Assert.Equal(6, head.Files.Single(f => f.Path == "lib/B.cs").UnresolvedSymbols);
        Assert.Equal(0, head.Files.Single(f => f.Path == "lib/A.cs").UnresolvedSymbols);
        Assert.Equal(6, Assert.Single(result.Head.Extraction.Languages, l => l.Language == Languages.CSharp).UnresolvedSymbols);

        // A base that does not resolve has no `to`; one that does, has.
        var edges = result.Head.Edges.Where(e => e.From.Id == "class Synthetic.Lib.B").OrderBy(e => e.ToName, StringComparer.Ordinal).ToList();
        Assert.Equal(["A", "Gone1"], edges.Select(e => e.ToName));
        Assert.Equal(new TypeRef(Languages.CSharp, "class Synthetic.Lib.A"), edges[0].To);
        Assert.Null(edges[1].To);
    }

    [Fact]
    public void A_base_the_model_does_not_hold_resolves_no_type_and_is_not_an_unresolved_symbol()
    {
        using var repo = new SyntheticRepo();
        repo.Write("lib/Lib.csproj", Project("net10.0"));
        repo.Write("lib/A.cs", "namespace Synthetic.Lib;\n\npublic class A { }\n");
        var baseId = repo.Commit("base");
        repo.Write("lib/D.cs", "namespace Synthetic.Lib;\n\npublic class D : A, System.IDisposable\n{\n    public void Dispose() { }\n}\n");
        var headId = repo.Commit("head");

        using var workspace = TreeWorkspace.Create(Path.Combine(repo.Root, "trees"), _ => null);
        var result = TracerPipeline.Run(
            new GitObjectReader(repo.RepoDir), new TreeExporter(repo.RepoDir), baseId, headId, workspace.Roots, [], [], [new CSharpExtractor(ReferencePacks.FromEnvironment())]);

        // A framework type resolves, but it is not a type of the model, so the edge keeps its written name and has no `to`:
        // every `to` of a model names a type that model holds.
        var edges = result.Head.Edges.OrderBy(e => e.ToName, StringComparer.Ordinal).ToList();
        Assert.Equal(["A", "System.IDisposable"], edges.Select(e => e.ToName));
        Assert.Equal(new TypeRef(Languages.CSharp, "class Synthetic.Lib.A"), edges[0].To);
        Assert.Null(edges[1].To);
        Assert.Equal(0, Assert.Single(result.Head.Extraction.Languages, l => l.Language == Languages.CSharp).UnresolvedSymbols);
    }

    [Fact]
    public void Without_the_reference_pack_both_sides_are_syntax_only_with_the_same_ids_and_the_run_still_succeeds()
    {
        List<string>? semanticIdentity = null;
        WithModels("csharp", (_, head) => semanticIdentity = Identity(head));

        using var emptyCache = new SyntheticRepo();
        var cache = Path.Combine(emptyCache.Root, "empty-cache");
        Directory.CreateDirectory(cache);
        using var scope = new EnvironmentScope(new Dictionary<string, string?>
        {
            [ReferencePacks.CacheVariable] = cache,
            [ReferencePacks.OfflineVariable] = "1",
        });

        // WithModels asserts exit 0 and an empty stderr: a missing pack is a label, never a tool failure (R-07).
        WithModels("csharp", (baseModel, head) =>
        {
            AssertEveryFileIsSyntaxOnlyCSharp(baseModel, CSharpExtractor.ReasonReferencePackUnavailable);
            AssertEveryFileIsSyntaxOnlyCSharp(head, CSharpExtractor.ReasonReferencePackUnavailable);
            Assert.Null(Assert.Single(head.Edges).To);
            Assert.Equal(semanticIdentity, Identity(head));
        });
    }

    [Fact]
    public void A_target_framework_without_a_pin_row_is_syntax_only_with_unsupported_target_framework_on_both_sides()
    {
        using var repo = new SyntheticRepo();
        repo.Write("old/Old.csproj", Project("net5.0"));
        repo.Write("old/Legacy.cs", "namespace Synthetic.Old;\n\npublic class Legacy\n{\n    public int Count() { return 1; }\n}\n");
        var baseId = repo.Commit("base");
        repo.Write("old/Legacy.cs", "namespace Synthetic.Old;\n\npublic class Legacy\n{\n    public int Count() { return 1; }\n    public void Reset() { }\n}\n");
        var headId = repo.Commit("head");

        using var workspace = TreeWorkspace.Create(Path.Combine(repo.Root, "trees"), _ => null);
        var result = TracerPipeline.Run(
            new GitObjectReader(repo.RepoDir), new TreeExporter(repo.RepoDir), baseId, headId, workspace.Roots, [], [], [new CSharpExtractor(ReferencePacks.FromEnvironment())]);

        foreach (var model in new[] { result.Base, result.Head })
        {
            AssertEveryFileIsSyntaxOnlyCSharp(model, "unsupported-target-framework");
            Assert.Equal("class Synthetic.Old.Legacy", Assert.Single(model.Types).Id);
        }
    }

    [Fact]
    public void A_project_whose_framework_changes_between_the_sides_is_decided_once_for_both()
    {
        using var repo = new SyntheticRepo();
        repo.Write("app/App.csproj", Project("net10.0"));
        repo.Write("app/Base.cs", "namespace Synthetic.App;\n\npublic class Base\n{\n}\n");
        repo.Write("app/Derived.cs", "namespace Synthetic.App;\n\npublic class Derived : Base\n{\n}\n");
        var baseId = repo.Commit("base");
        repo.Write("app/App.csproj", Project("net5.0"));
        repo.Write("app/Derived.cs", "namespace Synthetic.App;\n\npublic class Derived : Base\n{\n    public int Size;\n}\n");
        var headId = repo.Commit("head");

        using var workspace = TreeWorkspace.Create(Path.Combine(repo.Root, "trees"), _ => null);
        var result = TracerPipeline.Run(
            new GitObjectReader(repo.RepoDir), new TreeExporter(repo.RepoDir), baseId, headId, workspace.Roots, [], [], [new CSharpExtractor(ReferencePacks.FromEnvironment())]);

        // The head framework has no pin row, so the base side, whose pack is cached, is syntax-only too: no `to` appears on one side only.
        foreach (var model in new[] { result.Base, result.Head })
        {
            AssertEveryFileIsSyntaxOnlyCSharp(model, "unsupported-target-framework");
            Assert.Null(Assert.Single(model.Edges).To);
        }
    }

    [Fact]
    public void Two_runs_over_the_same_commits_give_byte_identical_base_and_head_model_files()
    {
        var fixture = FixtureLoader.Load(FixtureDirectory("csharp"), FixtureKind.Synthetic);
        var (repo, baseId, headId) = FixtureHarness.BuildSyntheticRepo(fixture);
        using (repo)
        {
            var outputs = new[] { "run-1", "run-2" }.Select(name =>
            {
                var outDir = Path.Combine(repo.Root, name);
                var run = FixtureHarness.RunCli(FixtureHarness.CliArguments(fixture, repo.RepoDir, baseId, headId, outDir, configAsFlags: false), outDir);
                Assert.True(run.ExitCode == 0 && run.Stderr.Length == 0, $"exit {run.ExitCode}: {run.Stderr}");
                return outDir;
            }).ToList();

            foreach (var file in new[] { "base.model.json", "head.model.json" })
            {
                Assert.Equal(File.ReadAllBytes(Path.Combine(outputs[0], file)), File.ReadAllBytes(Path.Combine(outputs[1], file)));
            }
        }
    }

    [Fact]
    public void Every_member_signature_the_golden_lists_is_spelled_the_same_in_the_models()
    {
        var golden = JsonDocument.Parse(File.ReadAllText(Path.Combine(FixtureDirectory("csharp"), "expected", "diff.json")));
        var checkedCount = 0;
        WithModels("csharp", (baseModel, head) =>
        {
            foreach (var type in golden.RootElement.GetProperty("types").EnumerateArray())
            {
                foreach (var member in type.GetProperty("members").EnumerateArray())
                {
                    foreach (var (suffix, model) in new[] { ("before", baseModel), ("after", head) })
                    {
                        if (!member.TryGetProperty("signature_" + suffix, out var expected))
                        {
                            continue;
                        }

                        var actual = model.Types.Single(t => t.Id == type.GetProperty("id").GetString())
                            .Members.Single(m => m.Key == member.GetProperty("key").GetString());
                        Assert.Equal(expected.GetString(), actual.Signature);
                        checkedCount++;
                    }
                }
            }
        });

        // Added, removed and changed members all carry at least one side: nothing was skipped silently.
        Assert.Equal(10, checkedCount);
    }

    [Fact]
    public void A_signature_has_no_modifier_attribute_accessor_constraint_or_body_and_collapses_whitespace()
    {
        const string Source = """
            namespace N;
            public class C<T>
            {
                [Obsolete("old")] public int Count { get { return 1; } set { } }
                protected internal static readonly Dictionary<string,   int> Map = new(), Other = new();
                public static async Task<int> Run<TKey>(TKey   key,
                    int count) where TKey : class { return 1; }
                [DebuggerHidden] private C(int x) { }
                public int Total => 3;
            }
            """;
        var offsets = Utf8Offsets.Build(System.Text.Encoding.UTF8.GetBytes(Source));
        var tree = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(
            Microsoft.CodeAnalysis.Text.SourceText.From(offsets.Text), path: "c.cs");

        var members = Assert.Single(CSharpSyntaxModel.Walk(tree, "c.cs", offsets)).Members;

        Assert.Equal(
            [
                ("Count", "int Count"),
                ("Map", "Dictionary<string, int> Map"),
                ("Other", "Dictionary<string, int> Other"),
                ("Run<>(TKey key, int count)", "Task<int> Run<TKey>(TKey key, int count)"),
                ("C(int x)", "C(int x)"),
                ("Total", "int Total"),
            ],
            members.Select(m => (m.Key, m.Signature)));
    }
}
