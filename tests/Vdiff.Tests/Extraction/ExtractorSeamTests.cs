using Vdiff.Core.Extraction;
using Vdiff.Core.Git;
using Vdiff.Core.Model;
using Vdiff.Core.Output;
using Vdiff.Core.Pipeline;
using Vdiff.Tests.Support;

namespace Vdiff.Tests.Extraction;

/// <summary>
/// The extractor seam (R-09, research Pitfall 16): the pipeline iterates a list of extractors, routes each
/// side's paths by extension and builds the model from every extractor's output. Every repository is synthetic (D-09).
/// </summary>
[Collection("sidecar")]
public class ExtractorSeamTests
{
    readonly SidecarFixture _sidecar;

    public ExtractorSeamTests(SidecarFixture sidecar) => _sidecar = sidecar;

    static string Header(string name, string member = "size") =>
        $"namespace shop {{\nclass {name} {{\npublic:\n    int {member}() const;\n}};\n}}\n";

    /// <summary>
    /// A test-only extractor that claims <c>.fake</c>, records the paths it was given per side and reports one
    /// <c>csharp</c> type per path, in the semantic mode.
    /// </summary>
    sealed class FakeExtractor : IExtractor
    {
        public string Name => "aaa-fake";

        public IReadOnlyCollection<string> Extensions { get; } = [".fake"];

        public ExtractorRun Run => new(Name, [new ToolVersion("fake-tool", "1.0")]);

        public IReadOnlyList<string> BasePaths { get; private set; } = [];

        public IReadOnlyList<string> HeadPaths { get; private set; } = [];

        public (ExtractorOutput Base, ExtractorOutput Head) Extract(ExtractionSide baseSide, ExtractionSide headSide)
        {
            BasePaths = baseSide.Paths;
            HeadPaths = headSide.Paths;
            return (Output(baseSide), Output(headSide));
        }

        ExtractorOutput Output(ExtractionSide side) => new(
            [.. side.Paths.Select(p => new ExtractedFile(p, Languages.CSharp, Modes.Semantic, null, 0, 0))],
            [.. side.Paths.Select(p => new ExtractedType(
                Languages.CSharp, "class", Path.GetFileNameWithoutExtension(p), "Synthetic", "public", false, p, null, [], [],
                new SourceSpan(0, 10, 1, 1), []))],
            [],
            [],
            Name,
            ["fake note\n"]);
    }

    PipelineResult Run(SyntheticRepo repo, string baseId, string headId, params IExtractor[] extractors)
    {
        using var workspace = TreeWorkspace.Create(Path.Combine(repo.Root, "trees-" + Guid.NewGuid().ToString("N")), _ => null);
        return TracerPipeline.Run(
            new GitObjectReader(repo.RepoDir), new TreeExporter(repo.RepoDir), baseId, headId, workspace.Roots, [], [], extractors);
    }

    CppExtractor Cpp() => new(_sidecar.Command, SidecarLimits.Default);

    [Fact]
    public void A_cpp_only_run_through_the_extractor_list_gives_the_expected_types_and_spans()
    {
        using var repo = new SyntheticRepo();
        repo.Write("include/gadget.h", Header("Gadget"));
        var baseId = repo.Commit("base");
        repo.Write("include/gadget.h", Header("Gadget", "count"));
        var headId = repo.Commit("head");

        var result = Run(repo, baseId, headId, Cpp());

        var head = Assert.Single(result.Head.Types);
        Assert.Equal(("cpp", "class shop::Gadget", "include/gadget.h"), (head.Language, head.Id, head.File));
        Assert.Equal(new SourceSpan(17, 64, 2, 5), head.Span);
        var member = Assert.Single(head.Members);
        Assert.Equal("count() const", member.Key);
        var language = Assert.Single(result.Head.Extraction.Languages);
        Assert.Equal(("cpp", "cpp-ts", "syntax-only"), (language.Language, language.Extractor, language.Mode));
        var changed = Assert.Single(result.Diff.Types);
        Assert.Equal(("class shop::Gadget", "modified"), (changed.Id, changed.State));
    }

    [Fact]
    public void An_extractor_registered_after_the_cpp_one_receives_only_the_paths_it_claims()
    {
        using var repo = new SyntheticRepo();
        repo.Write("a.h", Header("Thing"));
        repo.Write("a.fake", "x");
        var baseId = repo.Commit("base");
        repo.Write("a.h", Header("Thing", "other"));
        repo.Write("a.fake", "y");
        var headId = repo.Commit("head");
        var fake = new FakeExtractor();

        var result = Run(repo, baseId, headId, Cpp(), fake);

        Assert.Equal(["a.fake"], fake.BasePaths);
        Assert.Equal(["a.fake"], fake.HeadPaths);
        Assert.Contains(result.Head.Types, t => t is { Language: "csharp", Id: "class Synthetic.a" });
        Assert.Contains(result.Head.Types, t => t is { Language: "cpp", Id: "class shop::Thing", File: "a.h" });
        Assert.Equal(["cpp", "csharp"], result.Head.Extraction.Languages.Select(l => l.Language));
        Assert.Equal(["a.h"], result.Head.Files.Where(f => f.Language == "cpp").Select(f => f.Path));

        // The config note comes first; the extractor's note follows once, though both sides gave it.
        Assert.Equal(2, result.Notes.Count);
        Assert.Equal("fake note\n", result.Notes[1]);
    }

    [Fact]
    public void A_cs_file_is_outside_the_scope_while_only_the_cpp_extractor_is_registered()
    {
        using var repo = new SyntheticRepo();
        repo.Write("Foo.cs", "class Foo {}\n");
        repo.Write("a.h", Header("Thing"));
        var baseId = repo.Commit("base");
        repo.Write("Foo.cs", "class Foo { int x; }\n");
        var headId = repo.Commit("head");

        var result = Run(repo, baseId, headId, Cpp());

        Assert.Empty(result.Base.Files);
        Assert.Empty(result.Head.Files);
        Assert.Empty(result.Head.Types);
        Assert.Empty(result.Base.Unmodelled);
        Assert.Empty(result.Head.Unmodelled);
    }

    [Fact]
    public void Meta_lists_the_extractors_in_registration_order_with_the_cpp_tool_versions()
    {
        using var repo = new SyntheticRepo();
        repo.Write("a.h", Header("Thing"));
        var baseId = repo.Commit("base");
        repo.Write("a.h", Header("Thing", "other"));
        var headId = repo.Commit("head");

        var result = Run(repo, baseId, headId, Cpp(), new FakeExtractor());

        Assert.Equal(["cpp-ts", "aaa-fake"], result.Meta.Extractors.Select(e => e.Name));
        Assert.Equal(
            [new ToolVersion("tree-sitter", "0.27.0"), new ToolVersion("tree-sitter-cpp", "0.23.4")],
            result.Meta.Extractors[0].Tools);
    }
}
