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
            var run = FixtureHarness.RunCli(FixtureHarness.CliArguments(fixture, repo.RepoDir, baseId, headId, outDir, configAsFlags: false), outDir);
            Assert.True(run.ExitCode == 0 && run.Stderr.Length == 0, $"{shape}: exit {run.ExitCode}: {run.Stderr}");

            check(
                ReadJson<ModelFile>(Path.Combine(outDir, "base.model.json")),
                ReadJson<ModelFile>(Path.Combine(outDir, "head.model.json")),
                ReadJson<DiffFile>(Path.Combine(FixtureDirectory(shape), "expected", "diff.json")));
        }
    }

    /// <summary>Every golden type that exists on a side is in that side's model (by its id, or for a rename the old id on the base side).</summary>
    static void AssertGoldenTypesArePresent(ModelFile baseModel, ModelFile head, DiffFile golden)
    {
        var baseIds = baseModel.Types.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        var headIds = head.Types.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        Assert.NotEmpty(golden.Types);
        foreach (var type in golden.Types)
        {
            if (type.State is not States.Added)
            {
                var onBase = type.RenamedFrom?.Id ?? type.Id;
                Assert.True(baseIds.Contains(onBase), $"{type.State} {type.Id}: {onBase} is missing from the base model");
            }

            if (type.State is not States.Removed)
            {
                Assert.True(headIds.Contains(type.Id), $"{type.State} {type.Id} is missing from the head model");
            }
        }
    }

    static void AssertEveryFileIsSyntaxOnlyCpp(ModelFile model)
    {
        Assert.NotEmpty(model.Files);
        Assert.All(model.Files, f =>
        {
            Assert.Equal(Languages.Cpp, f.Language);
            Assert.Equal(Modes.SyntaxOnly, f.Mode);
        });
        var cpp = Assert.Single(model.Extraction.Languages);
        Assert.Equal(Languages.Cpp, cpp.Language);
        Assert.Equal(Modes.SyntaxOnly, cpp.Mode);
        Assert.Empty(model.Unmodelled);
    }

    [Fact]
    public void Phase5_W4_real_constructor_kind_and_key()
    {
        const string header = """
            // Before
            struct Plain {
                Plain();
                ~Plain();
                int read() const;
            };
            """;
        const string source = """
            // Before
            struct Outer {
                template <class T> struct Nested {
                    explicit Nested(T value) : stored(value) {}
                    int read() const { return 1; }
                    T stored;
                };
            };
            """;
        const string headerPath = "include/plain.h";
        const string inlinePath = "src/nested.cpp";
        const string outOfLinePath = "src/remote.cpp";
        using var repo = new SyntheticRepo();
        repo.Write(headerPath, header.ReplaceLineEndings("\n") + "\n");
        repo.Write(inlinePath, source.ReplaceLineEndings("\n") + "\n");
        repo.Write("include/remote.h", "struct Remote { Remote(); int value; };\n");
        repo.Write(outOfLinePath, "#include \"remote.h\"\nRemote::Remote() { value = 1; }\n");
        var baseId = repo.Commit("base");
        repo.Write(headerPath, header.ReplaceLineEndings("\n").Replace("// Before", "// After", StringComparison.Ordinal) + "\n");
        repo.Write(inlinePath, source.ReplaceLineEndings("\n").Replace("// Before", "// After", StringComparison.Ordinal) + "\n");
        repo.Write(outOfLinePath, "#include \"remote.h\"\nRemote::Remote() { value = 2; }\n");
        var headId = repo.Commit("head");

        var run = FixtureHarness.RunCli(
            ["--repo", repo.RepoDir, "--base", baseId, "--head", headId, "--out", repo.OutDir], repo.OutDir);
        Assert.Equal((0, ""), (run.ExitCode, run.Stderr));
        foreach (var name in new[] { "base.model.json", "head.model.json" })
        {
            var model = ReadJson<ModelFile>(Path.Combine(repo.OutDir, name));
            AssertEveryFileIsSyntaxOnlyCpp(model);
            Assert.Equal([headerPath, inlinePath, outOfLinePath], model.Files.Select(f => f.Path));
            Assert.Equal(["struct Outer", "struct Outer::Nested", "struct Plain"], model.Types.Select(t => t.Id));
            var plain = model.Types.Single(t => t.Id == "struct Plain");
            Assert.Equal(
                [("Plain()", "constructor", "Plain()"), ("read() const", "method", "int read() const"), ("~Plain()", "method", "~Plain()")],
                plain.Members.Select(m => (m.Key, m.Kind, m.Signature)));
            var nested = model.Types.Single(t => t.Id == "struct Outer::Nested");
            Assert.Equal(
                [("Nested(T value)", "constructor", "explicit Nested(T value)"), ("read() const", "method", "int read() const"), ("stored", "field", "T stored")],
                nested.Members.Select(m => (m.Key, m.Kind, m.Signature)));
        }
    }

    [Fact]
    public void Small_cpp_models_are_syntax_only_cpp_record_the_blanked_macro_and_hold_the_golden_types()
    {
        WithModels("small-cpp", (baseModel, head, golden) =>
        {
            foreach (var model in new[] { baseModel, head })
            {
                AssertEveryFileIsSyntaxOnlyCpp(model);
                Assert.Equal(["SYNTH_API"], Assert.Single(model.Extraction.Languages).MacrosBlanked);
                Assert.All(model.Files, f => Assert.Equal(0, f.ErrorNodes));
            }

            AssertGoldenTypesArePresent(baseModel, head, golden);
        });
    }

    [Fact]
    public void Rename_models_are_syntax_only_cpp_and_the_moved_header_yields_the_renamed_type_in_head()
    {
        WithModels("rename", (baseModel, head, golden) =>
        {
            AssertEveryFileIsSyntaxOnlyCpp(baseModel);
            AssertEveryFileIsSyntaxOnlyCpp(head);
            Assert.Empty(Assert.Single(head.Extraction.Languages).MacrosBlanked);
            AssertGoldenTypesArePresent(baseModel, head, golden);

            var renamed = golden.Types.Single(t => t.State == States.Renamed);
            Assert.Equal("class synthetic::Disc", renamed.Id);
            Assert.Equal(renamed.HeadFile, head.Types.Single(t => t.Id == renamed.Id).File);
            Assert.Equal(renamed.BaseFile, baseModel.Types.Single(t => t.Id == renamed.RenamedFrom!.Id).File);
            Assert.DoesNotContain(head.Types, t => t.Id == renamed.RenamedFrom!.Id);
        });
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
