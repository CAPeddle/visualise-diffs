using System.Text;
using System.Text.Json;
using Vdiff.Core.Cli;
using Vdiff.Core.Config;
using Vdiff.Core.Git;
using Vdiff.Core.Model;
using Vdiff.Tests.Contract;
using Vdiff.Tests.Support;

namespace Vdiff.Tests.Config;

/// <summary>
/// D-03 and D-04 through the real command line and the real sidecar on synthetic repositories: the
/// settings come from <c>.visualise-diffs.yml</c> in the base commit's exported tree and from nowhere
/// else, a missing file runs the defaults with a note, and an unreadable, unexported or invalid file
/// exits 1 with a fixed message that never echoes the file.
/// </summary>
[Collection("sidecar")]
[Trait("Category", "Extractors")]
public class ConfigFromBaseTreeTests
{
    const string HeaderPath = "include/shop/export.h";

    static readonly JsonSerializerOptions ReadOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    // The same sample as BlankingEndToEndTests, so the spans can be asserted against the committed bytes.
    const string BaseHeader =
        "// café 中文\n" +
        "#pragma once\n" +
        "#define EXPORT_API\n" +
        "namespace shop {\n" +
        "class EXPORT_API Foo : public Base {\n" +
        "public:\n" +
        "    int n_;\n" +
        "};\n" +
        "}\n";

    const string HeadHeader =
        "// café 中文\n" +
        "#pragma once\n" +
        "#define EXPORT_API\n" +
        "namespace shop {\n" +
        "class EXPORT_API Foo : public Base {\n" +
        "public:\n" +
        "    int n_;\n" +
        "    EXPORT_API int size() const;\n" +
        "};\n" +
        "}\n";

    static T ReadJson<T>(string path) => JsonSerializer.Deserialize<T>(File.ReadAllText(path), ReadOptions)!;

    static int RunCli(SyntheticRepo repo, string baseId, string headId, out string stdout, out string stderr, params string[] extra)
    {
        using var outWriter = new StringWriter();
        using var errWriter = new StringWriter();
        string[] args = ["--repo", repo.RepoDir, "--base", baseId, "--head", headId, "--out", repo.OutDir, .. extra];
        var exit = CliApp.Run(args, outWriter, errWriter);
        stdout = outWriter.ToString();
        stderr = errWriter.ToString();
        return exit;
    }

    static int IndexOf(byte[] haystack, string needle) => haystack.AsSpan().IndexOf(Encoding.UTF8.GetBytes(needle));

    [Fact]
    public void A_blank_list_in_the_base_commit_s_config_blanks_the_macro_and_keeps_exact_spans()
    {
        using var repo = new SyntheticRepo();
        repo.Write(ConfigLoader.FileName, "blank: [EXPORT_API]\n");
        repo.Write(HeaderPath, BaseHeader);
        var baseId = repo.Commit("base");
        repo.Write(HeaderPath, HeadHeader);
        var headId = repo.Commit("head");

        Assert.Equal(0, RunCli(repo, baseId, headId, out var stdout, out var stderr));

        Assert.Equal("", stderr);
        Assert.DoesNotContain(ConfigLoader.NoConfigLine, stdout);
        var head = ReadJson<ModelFile>(Path.Combine(repo.OutDir, "head.model.json"));
        Assert.Equal(["EXPORT_API"], head.Extraction.Languages[0].MacrosBlanked);
        var foo = Assert.Single(head.Types);
        Assert.Equal("class shop::Foo", foo.Id);
        var committed = new UTF8Encoding(false).GetBytes(HeadHeader);
        Assert.Equal(IndexOf(committed, "class EXPORT_API Foo"), foo.Span.StartByte);
        Assert.Equal(IndexOf(committed, "};\n}\n") + 1, foo.Span.EndByte);
        var size = foo.Members.Single(m => m.Key == "size() const");
        Assert.Equal(IndexOf(committed, "int size() const;"), size.Span.StartByte);
        var baseModel = ReadJson<ModelFile>(Path.Combine(repo.OutDir, "base.model.json"));
        Assert.Equal(["EXPORT_API"], baseModel.Extraction.Languages[0].MacrosBlanked);
    }

    [Fact]
    public void A_config_that_exists_only_in_head_has_no_effect_and_the_defaults_note_is_printed()
    {
        using var repo = new SyntheticRepo();
        repo.Write(HeaderPath, BaseHeader);
        var baseId = repo.Commit("base");
        repo.Write(ConfigLoader.FileName, "blank: [EXPORT_API]\n");
        repo.Write(HeaderPath, HeadHeader);
        var headId = repo.Commit("head");

        Assert.Equal(0, RunCli(repo, baseId, headId, out var stdout, out var stderr));

        Assert.Equal("", stderr);
        Assert.Contains(ConfigLoader.NoConfigLine, stdout);
        var head = ReadJson<ModelFile>(Path.Combine(repo.OutDir, "head.model.json"));
        Assert.Empty(head.Extraction.Languages[0].MacrosBlanked);
        Assert.DoesNotContain(head.Types, t => t.Id == "class shop::Foo");
    }

    [Fact]
    public void A_head_edit_of_the_config_does_not_change_which_files_are_analysed()
    {
        using var repo = new SyntheticRepo();
        repo.Write(ConfigLoader.FileName, "include: [\"src/**\"]\n");
        repo.Write("src/a.h", "struct A { int x; };\n");
        repo.Write("other/b.h", "struct B { int x; };\n");
        var baseId = repo.Commit("base");
        repo.Write(ConfigLoader.FileName, "include: [\"**\"]\n");
        repo.Write("src/a.h", "struct A { int x; int y; };\n");
        repo.Write("other/b.h", "struct B { int x; int y; };\n");
        var headId = repo.Commit("head");

        Assert.Equal(0, RunCli(repo, baseId, headId, out _, out var stderr));

        Assert.Equal("", stderr);
        var head = ReadJson<ModelFile>(Path.Combine(repo.OutDir, "head.model.json"));
        Assert.Equal(["src/a.h"], head.Files.Select(f => f.Path));
        var baseModel = ReadJson<ModelFile>(Path.Combine(repo.OutDir, "base.model.json"));
        Assert.Equal(["src/a.h"], baseModel.Files.Select(f => f.Path));
    }

    [Fact]
    public void A_config_in_the_base_tree_that_is_a_symlink_exits_1_and_never_falls_back_to_the_defaults()
    {
        using var repo = new SyntheticRepo();
        repo.AddCacheInfo("120000", repo.WriteBlob("somewhere-else.yml"), ConfigLoader.FileName);
        repo.Write(HeaderPath, BaseHeader);
        var baseId = repo.Commit("base");
        repo.Write(HeaderPath, HeadHeader);
        var headId = repo.Commit("head");

        var exit = RunCli(repo, baseId, headId, out var stdout, out var stderr);

        Assert.Equal(1, exit);
        Assert.Equal("vdiff: .visualise-diffs.yml in the base commit could not be exported (symlink); fix or remove it\n", stderr);
        Assert.DoesNotContain(ConfigLoader.NoConfigLine, stdout);
        Assert.Empty(Directory.GetFileSystemEntries(repo.OutDir));
    }

    [Fact]
    public void An_unknown_key_exits_1_with_a_category_and_position_and_never_echoes_the_key()
    {
        using var repo = new SyntheticRepo();
        repo.Write(ConfigLoader.FileName, "bogus: 1\n");
        repo.Write(HeaderPath, BaseHeader);
        var baseId = repo.Commit("base");
        repo.Write(HeaderPath, HeadHeader);
        var headId = repo.Commit("head");

        var exit = RunCli(repo, baseId, headId, out _, out var stderr);

        Assert.Equal(1, exit);
        Assert.Contains("line 1", stderr);
        Assert.Contains("unknown key", stderr);
        Assert.DoesNotContain("bogus", stderr);
        Assert.Empty(Directory.GetFileSystemEntries(repo.OutDir));
    }

    [Theory]
    [InlineData("rename_type: {threshold_milli: 1001}\n", "rename_type.threshold_milli")]
    [InlineData("rename_type: {threshold_milli: secret_payload}\n", "wrong value type")]
    [InlineData("rename_type: {weights: {member_jaccard: 1000}}\n", "rename_type.weights")]
    public void Phase5_rename_invalid_base_config(string yaml, string diagnostic)
    {
        using var repo = new SyntheticRepo();
        repo.Write(ConfigLoader.FileName, yaml);
        repo.Write(HeaderPath, BaseHeader);
        var baseId = repo.Commit("base");
        repo.Write(ConfigLoader.FileName, "rename_type: {threshold_milli: 600}\n");
        repo.Write(HeaderPath, HeadHeader);
        var headId = repo.Commit("head");

        var exit = RunCli(repo, baseId, headId, out var stdout, out var stderr);

        Assert.Equal(1, exit);
        Assert.Contains(diagnostic, stderr);
        Assert.DoesNotContain("secret_payload", stderr);
        Assert.DoesNotContain("vdiff: wrote ", stdout);
        Assert.Empty(Directory.GetFileSystemEntries(repo.OutDir));
    }

    [Theory]
    [InlineData(null, false, 750)]
    [InlineData(751, false, null)]
    [InlineData(null, true, 650)]
    [InlineData(650, true, 650)]
    [InlineData(651, true, null)]
    public void Phase5_type_rename_real_config(int? threshold, bool overrideWeights, int? expectedScore)
    {
        using var repo = new SyntheticRepo();
        const string oldPath = "include/old.h";
        const string newPath = "include/new.h";
        const string stablePath = "include/stable.h";
        var padding = string.Concat(Enumerable.Range(0, 20).Select(i => $"// Unchanged synthetic header line {i}\n"));
        string Header(string name, string extra) => padding +
            $"namespace shop {{\nstruct {name} : public Base {{\n    int a;\n    int b;\n    int c;\n{extra}}};\n}}\n";
        if (threshold.HasValue || overrideWeights)
        {
            var weights = overrideWeights
                ? "  weights: {member_jaccard: 700, same_file_or_rename_pair: 100, same_namespace: 100, same_bases: 100}\n"
                : "";
            repo.Write(ConfigLoader.FileName, "rename_type:\n"
                + (threshold is int value ? FormattableString.Invariant($"  threshold_milli: {value}\n") : "") + weights);
        }

        repo.Write(oldPath, Header("Before", "    int old1;\n    int old2;\n"));
        repo.Write(stablePath, "struct Stable { int value; };\n");
        var baseId = repo.Commit("base");
        repo.Delete(oldPath);
        repo.Write(newPath, Header("After", "    int replacement;\n"));
        repo.Write(stablePath, "struct Stable { int value; bool flag; };\n");
        repo.Write(ConfigLoader.FileName, "rename_type: {threshold_milli: head_override}\n");
        var headId = repo.Commit("head");
        File.WriteAllText(Path.Combine(repo.RepoDir, ConfigLoader.FileName), "rename_type: {weights: working_tree_override}\n");
        var pair = Assert.Single(new GitObjectReader(repo.RepoDir).ListChanges(baseId, headId).Renames);
        Assert.Equal((oldPath, newPath), (pair.OldPath, pair.NewPath));

        Assert.Equal(0, RunCli(repo, baseId, headId, out _, out var stderr));
        Assert.Empty(stderr);
        var text = new UTF8Encoding(false, true).GetString(File.ReadAllBytes(Path.Combine(repo.OutDir, "diff.json")));
        Assert.Empty(SchemaSupport.Errors(SchemaSupport.DiffSchemaFile, text));
        var diff = JsonSerializer.Deserialize<DiffFile>(text, ReadOptions);
        Assert.NotNull(diff);
        Assert.Empty(diff.Warnings);

        var profile = overrideWeights
            ? new DiffPresence.ScoreProfile(threshold ?? 600, 700, 100, 100, 100)
            : new DiffPresence.ScoreProfile(threshold ?? 600, 500, 200, 200, 100);
        Assert.Empty(DiffPresence.Problems(diff, profile));
        using var json = JsonDocument.Parse(text);
        var types = json.RootElement.GetProperty("types").EnumerateArray().ToArray();
        JsonElement CheckTypeFiles(string state, string? baseFile, string? headFile)
        {
            var type = Assert.Single(types, type => type.GetProperty("state").GetString() == state);
            Assert.Equal(baseFile is not null, type.TryGetProperty("base_file", out var before));
            Assert.Equal(headFile is not null, type.TryGetProperty("head_file", out var after));
            if (baseFile is not null)
            {
                Assert.Equal(baseFile, before.GetString());
            }

            if (headFile is not null)
            {
                Assert.Equal(headFile, after.GetString());
            }

            return type;
        }

        CheckTypeFiles(States.Modified, stablePath, stablePath);
        if (expectedScore is not int score)
        {
            Assert.Equal(new TypeCounts(1, 1, 1, 0, 0), diff.Summary.Types);
            Assert.All(diff.Types, type => Assert.Null(type.Rename));
            CheckTypeFiles(States.Added, null, newPath);
            CheckTypeFiles(States.Removed, oldPath, null);
            return;
        }

        var rename = Assert.Single(diff.Types, type => type.State == States.Renamed);
        Assert.Equal(new TypeCounts(0, 0, 1, 1, 0), diff.Summary.Types);
        Assert.Equal(("struct shop::After", States.Renamed, oldPath, newPath), (rename.Id, rename.State, rename.BaseFile, rename.HeadFile));
        Assert.Equal(new RenameSource("struct shop::Before", "shop::Before"), rename.RenamedFrom);
        Assert.Equal(new RenameScore(score, new MemberJaccard(3, 6), true, true, true), rename.Rename);
        if (overrideWeights)
        {
            Assert.StartsWith("score-milli:", Assert.Single(DiffPresence.Problems(diff)), StringComparison.Ordinal);
        }

        Assert.StartsWith("score-threshold:", Assert.Single(DiffPresence.Problems(diff, profile with { ThresholdMilli = score + 1 })),
            StringComparison.Ordinal);
        Assert.Equal(
            ["score_milli", "member_jaccard", "same_file_or_rename_pair", "same_namespace", "same_bases"],
            CheckTypeFiles(States.Renamed, oldPath, newPath).GetProperty("rename").EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public void Phase5_package_only_cli()
    {
        using var repo = new SyntheticRepo();
        const string manifest = "Directory.Packages.props";
        repo.Write(ConfigLoader.FileName, "packages: [{kind: nuget-central, path: '**/Directory.Packages.props'}]\n");
        repo.Write(manifest, CentralPackage("1.0.0"));
        var baseId = repo.Commit("base");
        repo.Write(ConfigLoader.FileName, "packages: [{kind: head_override, path: '**'}]\n");
        repo.Write(manifest, CentralPackage("1.1.0"));
        var headId = repo.Commit("head");
        File.WriteAllText(Path.Combine(repo.RepoDir, ConfigLoader.FileName), "packages: working_tree_override\n");
        File.WriteAllText(Path.Combine(repo.RepoDir, manifest), CentralPackage("9.0.0"));

        var exit = RunCli(repo, baseId, headId, out _, out var stderr);

        Assert.True(exit == 0, stderr);
        Assert.Empty(stderr);
        var diff = CheckPackageRows(repo, new PackageDiff("Synthetic.Package", "updated", "1.0.0", "1.1.0"));
        Assert.Equal(new TypeCounts(0, 0, 0, 0, 0), diff.Summary.Types);
        Assert.Empty(diff.Types);
        Assert.Empty(diff.Edges);
    }

    static string CentralPackage(string version) =>
        $"<Project><ItemGroup><PackageVersion Include=\"Synthetic.Package\" Version=\"{version}\"/></ItemGroup></Project>\n";

    static DiffFile CheckPackageRows(SyntheticRepo repo, params PackageDiff[] expected)
    {
        var text = new UTF8Encoding(false, true).GetString(File.ReadAllBytes(Path.Combine(repo.OutDir, "diff.json")));
        Assert.Empty(SchemaSupport.Errors(SchemaSupport.DiffSchemaFile, text));
        var diff = JsonSerializer.Deserialize<DiffFile>(text, ReadOptions);
        Assert.NotNull(diff);
        Assert.Empty(DiffPresence.Problems(diff));
        Assert.Equal(expected, diff.Packages);

        using var json = JsonDocument.Parse(text);
        var rows = json.RootElement.GetProperty("packages");
        Assert.Equal(expected.Length, rows.GetArrayLength());
        for (var i = 0; i < expected.Length; i++)
        {
            var (name, state, oldVersion, newVersion) = expected[i];
            var row = rows[i];
            var keys = new List<string> { "name", "state" };
            if (oldVersion is not null)
            {
                keys.Add("old_version");
                Assert.Equal(oldVersion, row.GetProperty("old_version").GetString());
            }

            if (newVersion is not null)
            {
                keys.Add("new_version");
                Assert.Equal(newVersion, row.GetProperty("new_version").GetString());
            }

            Assert.Equal(name, row.GetProperty("name").GetString());
            Assert.Equal(state, row.GetProperty("state").GetString());
            Assert.Equal(keys, row.EnumerateObject().Select(e => e.Name));
        }

        return diff;
    }
}
