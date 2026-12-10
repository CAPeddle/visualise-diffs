using System.Runtime.InteropServices;
using System.Text;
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
/// The per-project unresolved threshold (D-08, R-07, research Pitfalls 11 and 12): a project stays <c>semantic</c> unless,
/// on either side, <c>unresolved &gt; max_unresolved_share x total</c> in decimal arithmetic; then both sides are
/// <c>syntax-only</c> with <c>unresolved-over-threshold</c> and still report the count. Every repository is synthetic
/// (D-09) and goes through the real pipeline and the real Roslyn extractor against the hermetic <c>net10.0</c> pack.
/// </summary>
[Collection("sidecar")]
[Trait("Category", "Extractors")]
public class UnresolvedShareTests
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

    const string Project =
        "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n  </PropertyGroup>\n</Project>\n";

    static string Config(string share) => $"csharp:\n  max_unresolved_share: {share}\n";

    /// <summary>
    /// A class with <paramref name="total"/> declaration-level references, its field types: the first
    /// <paramref name="unresolved"/> name a type nothing declares, the rest are <c>int</c>. A class without a base list
    /// has no other reference, so the share is exactly <paramref name="unresolved"/> of <paramref name="total"/>.
    /// </summary>
    static string Fields(int total, int unresolved)
    {
        var source = new StringBuilder("namespace Synthetic.Share;\n\npublic class Holder\n{\n");
        for (var i = 0; i < total; i++)
        {
            source.Append("    public ").Append(i < unresolved ? "Missing" : "int").Append(" F").Append(i).Append(";\n");
        }

        return source.Append("}\n").ToString();
    }

    /// <summary>A base and a class deriving from it (one resolved reference) with <paramref name="total"/> - 1 field references.</summary>
    static string Derived(int total, int unresolved)
    {
        var source = new StringBuilder("namespace Synthetic.Share;\n\npublic class Base\n{\n}\n\npublic class Holder : Base\n{\n");
        for (var i = 0; i < total - 1; i++)
        {
            source.Append("    public ").Append(i < unresolved ? "Missing" : "int").Append(" F").Append(i).Append(";\n");
        }

        return source.Append("}\n").ToString();
    }

    /// <summary>The base commit holds <paramref name="baseSource"/> (and the config, when given), the head commit <paramref name="headSource"/>.</summary>
    static Run Execute(string baseSource, string headSource, string? config = null, ReferencePacks? packs = null)
    {
        using var repo = new SyntheticRepo();
        if (config is not null)
        {
            repo.Write(".visualise-diffs.yml", config);
        }

        repo.Write("lib/Lib.csproj", Project);
        repo.Write("lib/Holder.cs", baseSource);
        var baseId = repo.Commit("base");
        repo.Write("lib/Holder.cs", headSource + "// head\n");
        var headId = repo.Commit("head");

        using var workspace = TreeWorkspace.Create(Path.Combine(repo.Root, "trees"), _ => null);
        var extractor = new CapturingExtractor(new CSharpExtractor(packs ?? ReferencePacks.FromEnvironment()));
        var result = TracerPipeline.Run(
            new GitObjectReader(repo.RepoDir), new TreeExporter(repo.RepoDir), baseId, headId, workspace.Roots, [], [], [extractor]);
        var (baseOutput, headOutput) = extractor.Outputs!.Value;
        return new Run(result, baseOutput, headOutput);
    }

    static (string Mode, string? Reason) Label(ExtractorOutput output)
    {
        var file = Assert.Single(output.Files);
        return (file.Mode, file.FallbackReason);
    }

    static void AssertBothSides(Run run, string mode, string? reason)
    {
        Assert.Equal((mode, reason), Label(run.BaseOutput));
        Assert.Equal((mode, reason), Label(run.HeadOutput));
        foreach (var model in new[] { run.Result.Base, run.Result.Head })
        {
            var language = Assert.Single(model.Extraction.Languages, l => l.Language == Languages.CSharp);
            Assert.Equal((mode, reason), (language.Mode, language.FallbackReason));
        }
    }

    [Theory]
    [InlineData(4, 1)]
    [InlineData(5, 1)]
    public void A_share_at_or_under_the_default_threshold_stays_semantic_and_reports_its_count(int total, int unresolved)
    {
        var run = Execute(Fields(total, 0), Fields(total, unresolved));

        AssertBothSides(run, Modes.Semantic, null);
        Assert.Equal(unresolved, Assert.Single(run.HeadOutput.Files).UnresolvedSymbols);
    }

    [Fact]
    public void A_share_over_the_default_threshold_falls_back_on_both_sides_and_every_file_keeps_its_count()
    {
        // 2 of 7 is 28.6%, over 25%; the base has none, so the head alone decides for both sides.
        var run = Execute(Fields(7, 0), Fields(7, 2));

        AssertBothSides(run, Modes.SyntaxOnly, CSharpExtractor.ReasonUnresolvedOverThreshold);
        Assert.Equal(0, Assert.Single(run.BaseOutput.Files).UnresolvedSymbols);
        Assert.Equal(2, Assert.Single(run.HeadOutput.Files).UnresolvedSymbols);
        Assert.Equal(2, Assert.Single(run.Result.Head.Extraction.Languages, l => l.Language == Languages.CSharp).UnresolvedSymbols);
    }

    [Fact]
    public void When_only_the_head_exceeds_the_base_edges_lose_their_to_the_same_as_head()
    {
        // Base 1 of 8 (12.5%) and head 3 of 8 (37.5%): the head exceeds, so both read as syntax-only.
        var run = Execute(Derived(8, 1), Derived(8, 3));

        AssertBothSides(run, Modes.SyntaxOnly, CSharpExtractor.ReasonUnresolvedOverThreshold);
        Assert.Equal(1, Assert.Single(run.BaseOutput.Files).UnresolvedSymbols);
        Assert.Equal(3, Assert.Single(run.HeadOutput.Files).UnresolvedSymbols);
        foreach (var model in new[] { run.Result.Base, run.Result.Head })
        {
            var edge = Assert.Single(model.Edges);
            Assert.Equal(("Base", null), (edge.ToName, edge.To));
        }
    }

    [Fact]
    public void When_only_the_base_exceeds_both_sides_fall_back_too()
    {
        var run = Execute(Derived(8, 3), Derived(8, 1));

        AssertBothSides(run, Modes.SyntaxOnly, CSharpExtractor.ReasonUnresolvedOverThreshold);
    }

    [Fact]
    public void Under_the_threshold_the_base_edge_resolves_on_both_sides()
    {
        var run = Execute(Derived(8, 0), Derived(8, 1));

        AssertBothSides(run, Modes.Semantic, null);
        foreach (var model in new[] { run.Result.Base, run.Result.Head })
        {
            Assert.Equal(new TypeRef(Languages.CSharp, "class Synthetic.Share.Base"), Assert.Single(model.Edges).To);
        }
    }

    [Fact]
    public void A_project_with_no_declaration_level_references_stays_semantic()
    {
        const string Source = "namespace Synthetic.Share;\n\npublic class Holder\n{\n}\n";
        var run = Execute(Source, Source, Config("0"));

        // A total of 0 is never over any threshold, 0 included.
        AssertBothSides(run, Modes.Semantic, null);
        Assert.Equal(0, Assert.Single(run.HeadOutput.Files).UnresolvedSymbols);
    }

    [Theory]
    [InlineData("0", 100, 1, true)]
    [InlineData("0", 100, 0, false)]
    [InlineData("1", 100, 100, false)]
    [InlineData("1", 100, 0, false)]
    public void The_threshold_bounds_zero_and_one_behave_as_stated(string share, int total, int unresolved, bool fallsBack)
    {
        var run = Execute(Fields(total, 0), Fields(total, unresolved), Config(share));

        if (fallsBack)
        {
            AssertBothSides(run, Modes.SyntaxOnly, CSharpExtractor.ReasonUnresolvedOverThreshold);
        }
        else
        {
            AssertBothSides(run, Modes.Semantic, null);
        }
    }

    [Theory]
    [InlineData("0.1", 10, 1)]
    [InlineData("0.3", 30, 9)]
    [InlineData("0.7", 70, 49)]
    [InlineData("0.25", 4, 1)]
    public void A_share_exactly_at_the_threshold_stays_semantic_and_one_reference_more_falls_back(string share, int total, int atThreshold)
    {
        // Equality is not over: decimal arithmetic with no division, so 0.1, 0.3 and 0.7 are exact.
        AssertBothSides(Execute(Fields(total, 0), Fields(total, atThreshold), Config(share)), Modes.Semantic, null);
        AssertBothSides(
            Execute(Fields(total, 0), Fields(total, atThreshold + 1), Config(share)),
            Modes.SyntaxOnly,
            CSharpExtractor.ReasonUnresolvedOverThreshold);
    }

    [Fact]
    public void The_csharp_fixture_stays_semantic_with_its_one_unresolved_reference()
    {
        var fixture = FixtureLoader.Load(Path.Combine(RepoRoot.Find(), "tests", "fixtures", "csharp"), FixtureKind.Synthetic);
        var (repo, baseId, headId) = FixtureHarness.BuildSyntheticRepo(fixture);
        using (repo)
        {
            using var workspace = TreeWorkspace.Create(Path.Combine(repo.Root, "trees"), _ => null);
            var extractor = new CapturingExtractor(new CSharpExtractor(ReferencePacks.FromEnvironment()));
            var result = TracerPipeline.Run(
                new GitObjectReader(repo.RepoDir), new TreeExporter(repo.RepoDir), baseId, headId, workspace.Roots, [], [], [extractor]);

            foreach (var model in new[] { result.Base, result.Head })
            {
                var language = Assert.Single(model.Extraction.Languages, l => l.Language == Languages.CSharp);
                Assert.Equal((Modes.Semantic, null, 1), (language.Mode, language.FallbackReason, language.UnresolvedSymbols));
            }
        }
    }

    /// <summary>A reference-pack cache whose <c>net10.0</c> folder holds one managed assembly, none of which defines <c>System.Object</c>.</summary>
    static ReferencePacks PackWithoutCoreLibrary(string cacheRoot)
    {
        var pin = ReferencePacks.Pins.Single(p => p.Tfm == "net10.0");
        var entry = ReferencePacks.EntryDirectory(cacheRoot, pin);
        var folder = Path.Combine(entry, pin.Folder.TrimEnd('/').Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(folder);
        File.Copy(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "System.Collections.dll"), Path.Combine(folder, "System.Collections.dll"));
        File.WriteAllBytes(Path.Combine(entry, ReferencePacks.CompleteMarker), []);
        return new ReferencePacks(cacheRoot, offline: true);
    }

    [Fact]
    public void A_pack_without_the_core_library_gives_core_library_missing_on_both_sides()
    {
        var cacheRoot = Path.Combine(Path.GetTempPath(), "vdiff-nocore-" + Guid.NewGuid().ToString("N"));
        try
        {
            var run = Execute(Fields(4, 0), Fields(4, 0), packs: PackWithoutCoreLibrary(cacheRoot));

            AssertBothSides(run, Modes.SyntaxOnly, CSharpExtractor.ReasonCoreLibraryMissing);
            Assert.Equal(4, Assert.Single(run.HeadOutput.Files).UnresolvedSymbols);
        }
        finally
        {
            Directory.Delete(cacheRoot, recursive: true);
        }
    }
}
