using System.Text.Json;
using Vdiff.Core.Model;
using Vdiff.Tests.Fixtures;
using Vdiff.Tests.Support;

namespace Vdiff.Tests.Extraction;

/// <summary>
/// Model-level checks of the committed C++ fixtures, while their diff goldens wait for the differ (Phase 5):
/// each fixture is run through the real CLI and sidecar, and the base and head models are read back and
/// compared with what the golden says should be there.
/// </summary>
[Collection("sidecar")]
[Trait("Category", "Extractors")]
public class CppFixtureModelTests
{
    static readonly JsonSerializerOptions ReadOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    static T ReadJson<T>(string path) => JsonSerializer.Deserialize<T>(File.ReadAllText(path), ReadOptions)!;

    static string FixtureDirectory(string shape) => Path.Combine(RepoRoot.Find(), "tests", "fixtures", shape);

    /// <summary>Runs the fixture's CLI and hands the base model, the head model and the fixture's expected diff to <paramref name="check"/>.</summary>
    static void WithModels(string shape, Action<ModelFile, ModelFile, DiffFile> check)
    {
        var fixture = FixtureLoader.Load(FixtureDirectory(shape), FixtureKind.Synthetic);
        var (repo, baseId, headId) = FixtureHarness.BuildSyntheticRepo(fixture);
        using (repo)
        {
            var outDir = Path.Combine(repo.Root, "fixture-out");
            var run = FixtureHarness.RunCli(FixtureHarness.CliArguments(fixture, repo.RepoDir, baseId, headId, outDir), outDir);
            Assert.True(run.ExitCode == 0 && run.Stderr.Length == 0, $"{shape}: exit {run.ExitCode}: {run.Stderr}");

            check(
                ReadJson<ModelFile>(Path.Combine(outDir, "base.model.json")),
                ReadJson<ModelFile>(Path.Combine(outDir, "head.model.json")),
                ReadJson<DiffFile>(Path.Combine(FixtureDirectory(shape), "expected", "diff.json")));
        }
    }

    [Fact]
    public void Extract_class_head_model_holds_exactly_the_golden_association_edge_and_the_base_model_none()
    {
        WithModels("extract-class", (baseModel, head, golden) =>
        {
            var expected = Assert.Single(golden.Edges);
            Assert.Equal(EdgeKinds.Association, expected.Kind);

            var edge = Assert.Single(head.Edges, e => e.Kind == EdgeKinds.Association);
            Assert.Equal(expected.From, edge.From);
            Assert.Equal(expected.To, edge.To);
            Assert.Equal(expected.ToName, edge.ToName);
            Assert.Equal(expected.Via, edge.Via);
            Assert.Equal("formatter", edge.Via);
            Assert.Equal("Formatter", edge.ToName);
            Assert.Equal("class synthetic::Formatter", edge.To!.Id);

            Assert.DoesNotContain(baseModel.Edges, e => e.Kind == EdgeKinds.Association);
        });
    }
}
