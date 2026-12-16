using System.Text;
using System.Text.Json;
using Vdiff.Core.Cli;
using Vdiff.Core.Config;
using Vdiff.Core.Git;
using Vdiff.Core.Model;
using Vdiff.Core.Output;
using Vdiff.Core.Pipeline;
using Vdiff.Core.Scope;
using Vdiff.Core.Extraction;
using Vdiff.Tests.Support;

namespace Vdiff.Tests.Git;

/// <summary>
/// The change set (D-18 to D-20): every changed path whatever its scope, git's rename pairs with their
/// similarity score under an explicit threshold and limit, the side kind and blob id of each side, and
/// the rename-limit notice on stdout. Every repository is synthetic (D-09); side kinds are named through
/// <see cref="SideKind"/>, never as literals.
/// </summary>
[Collection("sidecar")]
[Trait("Category", "Git")]
public class ChangeSetTests
{
    readonly SidecarFixture _sidecar;

    public ChangeSetTests(SidecarFixture sidecar) => _sidecar = sidecar;

    static string Oid(char c) => new(c, 40);

    static byte[] Raw(params object[] parts)
    {
        var bytes = new List<byte>();
        foreach (var part in parts)
        {
            switch (part)
            {
                case string s:
                    bytes.AddRange(Encoding.ASCII.GetBytes(s));
                    break;
                case byte[] b:
                    bytes.AddRange(b);
                    break;
                case byte single:
                    bytes.Add(single);
                    break;
            }
        }

        return bytes.ToArray();
    }

    /// <summary>Ten lines of a header, every line carrying the given name so two such files share no line.</summary>
    static string Header(string name, string areaReturn = "int")
    {
        var sb = new StringBuilder();
        sb.Append($"class {name} {{\n");
        sb.Append("public:\n");
        sb.Append($"    {name}();\n");
        sb.Append($"    int {name}_sides() const;\n");
        sb.Append($"    {areaReturn} {name}_area() const;\n");
        sb.Append($"    int {name}_width() const;\n");
        sb.Append($"    int {name}_height() const;\n");
        sb.Append($"    void {name}_scale(int factor);\n");
        sb.Append("private:\n");
        sb.Append($"    int {name}_sides_;\n");
        sb.Append("};\n");
        return sb.ToString();
    }

    static string BlobId(SyntheticRepo repo, string path) => repo.Git("rev-parse", "HEAD:" + path).Trim();

    // ---- renames ----

    [Fact]
    public void A_rename_with_one_line_edited_gives_one_entry_and_one_pair_with_git_s_score()
    {
        using var repo = new SyntheticRepo();
        repo.Write("include/shape.h", Header("Shape"));
        var baseId = repo.Commit("base");
        var oldBlob = BlobId(repo, "include/shape.h");
        repo.Delete("include/shape.h");
        repo.Write("include/geometry/shape.h", Header("Shape", "long"));
        var headId = repo.Commit("head");
        var reader = new GitObjectReader(repo.RepoDir);

        var changes = reader.ListChanges(baseId, headId);

        var entry = Assert.Single(changes.Entries);
        Assert.Equal("include/geometry/shape.h", entry.Path);
        Assert.Equal("include/shape.h", entry.OldPath);
        Assert.Equal("include/shape.h", entry.BasePath);
        Assert.Equal((SideKind.Regular, SideKind.Regular), (entry.BaseKind, entry.HeadKind));
        Assert.Equal(oldBlob, entry.BaseOid);
        Assert.Equal(BlobId(repo, "include/geometry/shape.h"), entry.HeadOid);
        Assert.InRange(entry.RenameScore!.Value, 50, 99);
        var pair = Assert.Single(changes.Renames);
        Assert.Equal(new RenamePair("include/shape.h", "include/geometry/shape.h", entry.RenameScore!.Value), pair);
        Assert.False(changes.RenameLimitHit);
    }

    [Fact]
    public void An_identical_rename_gives_a_score_of_100_and_two_equal_blob_ids()
    {
        using var repo = new SyntheticRepo();
        repo.Write("a/moved.h", Header("Moved"));
        var baseId = repo.Commit("base");
        repo.Delete("a/moved.h");
        repo.Write("b/moved.h", Header("Moved"));
        var headId = repo.Commit("head");

        var changes = new GitObjectReader(repo.RepoDir).ListChanges(baseId, headId);

        var entry = Assert.Single(changes.Entries);
        Assert.Equal(100, entry.RenameScore);
        Assert.Equal(entry.BaseOid, entry.HeadOid);
        Assert.Equal([new RenamePair("a/moved.h", "b/moved.h", 100)], changes.Renames);
    }

    [Fact]
    public void A_user_configuration_cannot_turn_rename_detection_off_or_change_its_limit()
    {
        using var repo = new SyntheticRepo();
        repo.Git("config", "diff.renames", "false");
        repo.Git("config", "diff.renameLimit", "1");
        repo.Write("old/a.h", Header("A"));
        var baseId = repo.Commit("base");
        repo.Delete("old/a.h");
        repo.Write("new/b.h", Header("A", "long"));
        var headId = repo.Commit("head");

        var changes = new GitObjectReader(repo.RepoDir).ListChanges(baseId, headId);

        Assert.Equal(["old/a.h"], changes.Renames.Select(r => r.OldPath));
        Assert.False(changes.RenameLimitHit);
    }

    // ---- every changed file ----

    [Fact]
    public void A_whitespace_only_change_and_a_crlf_only_change_each_give_an_entry()
    {
        using var repo = new SyntheticRepo();
        repo.Write("ws.h", "class W {\npublic:\n    int a;\n};\n");
        repo.Write("crlf.h", "class C {\npublic:\n    int a;\n};\n");
        var baseId = repo.Commit("base");
        repo.Write("ws.h", "class W {\npublic:\n        int a;\n};\n");
        repo.Write("crlf.h", Encoding.UTF8.GetBytes("class C {\r\npublic:\r\n    int a;\r\n};\r\n"));
        var headId = repo.Commit("head");

        var changes = new GitObjectReader(repo.RepoDir).ListChanges(baseId, headId);

        Assert.Equal(["crlf.h", "ws.h"], changes.Entries.Select(e => e.Path));
        Assert.All(changes.Entries, e => Assert.NotEqual(e.BaseOid, e.HeadOid));
    }

    [Fact]
    public void A_regular_file_that_becomes_a_symlink_keeps_each_side_s_kind_and_blob()
    {
        using var repo = new SyntheticRepo();
        repo.Write("f.h", "regular\n");
        var baseId = repo.Commit("base");
        var oldBlob = BlobId(repo, "f.h");
        var target = repo.WriteBlob("elsewhere.h");
        repo.AddCacheInfo("120000", target, "f.h");
        var headId = repo.Commit("head");

        var entry = Assert.Single(new GitObjectReader(repo.RepoDir).ListChanges(baseId, headId).Entries);

        Assert.Equal((SideKind.Regular, SideKind.Symlink), (entry.BaseKind, entry.HeadKind));
        Assert.Equal((oldBlob, target), (entry.BaseOid, entry.HeadOid));
    }

    [Fact]
    public void A_gitlink_bump_gives_both_sides_the_submodule_kind()
    {
        using var repo = new SyntheticRepo();
        repo.AddCacheInfo("160000", Oid('1'), "vendor/lib");
        var baseId = repo.Commit("base");
        repo.AddCacheInfo("160000", Oid('2'), "vendor/lib");
        var headId = repo.Commit("head");

        var entry = Assert.Single(new GitObjectReader(repo.RepoDir).ListChanges(baseId, headId).Entries);

        Assert.Equal((SideKind.Submodule, SideKind.Submodule), (entry.BaseKind, entry.HeadKind));
        Assert.Equal((Oid('1'), Oid('2')), (entry.BaseOid, entry.HeadOid));
    }

    [Fact]
    public void A_mode_only_change_gives_one_entry_with_equal_blob_ids()
    {
        using var repo = new SyntheticRepo();
        repo.Write("run.h", "same\n");
        var baseId = repo.Commit("base");
        repo.Git("update-index", "--chmod=+x", "run.h");
        var headId = repo.Commit("head");

        var entry = Assert.Single(new GitObjectReader(repo.RepoDir).ListChanges(baseId, headId).Entries);

        Assert.Equal((SideKind.Regular, SideKind.Regular), (entry.BaseKind, entry.HeadKind));
        Assert.Equal(entry.BaseOid, entry.HeadOid);
        Assert.Null(entry.OldPath);
    }

    [Fact]
    public void A_change_outside_every_scope_is_listed_all_the_same()
    {
        using var repo = new SyntheticRepo();
        repo.Write("docs/readme.md", "one\n");
        var baseId = repo.Commit("base");
        repo.Write("docs/readme.md", "two\n");
        var headId = repo.Commit("head");

        var changes = new GitObjectReader(repo.RepoDir).ListChanges(baseId, headId);

        Assert.Equal(["docs/readme.md"], changes.Entries.Select(e => e.Path));
        Assert.False(new ScopeFilter().IsInScope("docs/readme.md"));
    }

    // ---- ordering and unmodelled paths ----

    [Fact]
    public void Entries_renames_and_unmodelled_paths_are_in_ordinal_order_whatever_order_git_prints_them_in()
    {
        var a = Oid('a');
        var b = Oid('b');
        var raw = Raw(
            $":100644 100644 {a} {b} M\0z.h\0",
            $":100644 100644 {a} {b} R090\0old1.h\0m.h\0",
            $":100644 100644 {a} {b} M\0B.h\0",
            $":100644 100644 {a} {b} R075\0old2.h\0a.h\0",
            $":100644 100644 {a} {b} M\0",
            new byte[] { (byte)'y', 0xFF, (byte)'.', (byte)'h' },
            (byte)0,
            $":100644 100644 {a} {b} M\0",
            new byte[] { (byte)'c', 0xFF, (byte)'.', (byte)'h' },
            (byte)0);

        var changes = GitObjectReader.ParseDiffTree(raw);

        Assert.Equal(["B.h", "a.h", "m.h", "z.h"], changes.Entries.Select(e => e.Path));
        Assert.Equal(["a.h", "m.h"], changes.Renames.Select(r => r.NewPath));
        Assert.Equal(["c�.h", "y�.h"], changes.Unmodelled.Select(u => u.Path));
    }

    [Fact]
    public void A_rename_with_one_path_that_is_not_utf8_reports_both_paths_and_lists_no_entry()
    {
        var raw = Raw(
            $":100644 100644 {Oid('a')} {Oid('b')} R080\0",
            new byte[] { (byte)'o', 0xFF, (byte)'.', (byte)'h' },
            (byte)0,
            "new.h\0");

        var changes = GitObjectReader.ParseDiffTree(raw);

        Assert.Empty(changes.Entries);
        Assert.Empty(changes.Renames);
        Assert.Equal(["new.h", "o�.h"], changes.Unmodelled.Select(u => u.Path));
        Assert.All(changes.Unmodelled, u => Assert.Equal("non-utf8-path", u.Reason));
    }

    [Fact]
    public void A_path_that_is_not_utf8_lands_in_unmodelled_with_its_reason()
    {
        using var repo = new SyntheticRepo();
        var one = repo.WriteBlob("one\n");
        var two = repo.WriteBlob("two\n");
        byte[] Tree(string oid) => Raw(
            $"100644 blob {oid}\tok.h\0",
            $"100644 blob {oid}\tx",
            new byte[] { 0xFF, 0xFE },
            ".h\0");
        var baseId = repo.CommitTree(repo.WriteTreeRaw(Tree(one)), "base");
        var headId = repo.CommitTree(repo.WriteTreeRaw(Tree(two)), "head", baseId);

        var changes = new GitObjectReader(repo.RepoDir).ListChanges(baseId, headId);

        Assert.Equal(["ok.h"], changes.Entries.Select(e => e.Path));
        var skipped = Assert.Single(changes.Unmodelled);
        Assert.Equal("non-utf8-path", skipped.Reason);
    }

    // ---- the rename limit ----

    /// <summary>
    /// Three headers deleted and three added under different base names with one line edited each, so neither
    /// git's exact-rename pass nor its same-basename pass pairs them: only the exhaustive pass can, and the
    /// limit decides whether it runs.
    /// </summary>
    static (string BaseId, string HeadId) BuildRenamesToOtherNames(SyntheticRepo repo)
    {
        string[] oldNames = ["include/shape.h", "include/color.h", "include/size.h"];
        string[] newNames = ["include/geometry/figure.h", "include/paint/tint.h", "include/metrics/extent.h"];
        string[] classes = ["Shape", "Color", "Size"];
        for (var i = 0; i < 3; i++)
        {
            repo.Write(oldNames[i], Header(classes[i]));
        }

        var baseId = repo.Commit("base");
        for (var i = 0; i < 3; i++)
        {
            repo.Delete(oldNames[i]);
            repo.Write(newNames[i], Header(classes[i], "long"));
        }

        return (baseId, repo.Commit("head"));
    }

    [Fact]
    public void With_the_default_limit_renames_to_other_names_are_paired_and_the_limit_is_not_hit()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = BuildRenamesToOtherNames(repo);

        var changes = new GitObjectReader(repo.RepoDir).ListChanges(baseId, headId);

        Assert.False(changes.RenameLimitHit);
        Assert.Equal(
            [
                ("include/color.h", "include/paint/tint.h"),
                ("include/shape.h", "include/geometry/figure.h"),
                ("include/size.h", "include/metrics/extent.h"),
            ],
            changes.Renames.OrderBy(r => r.OldPath, StringComparer.Ordinal).Select(r => (r.OldPath, r.NewPath)));
        Assert.Equal(3, changes.Entries.Count);
    }

    [Fact]
    public void A_rename_limit_of_one_sets_the_flag_and_lists_the_files_as_plain_deletions_and_additions()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = BuildRenamesToOtherNames(repo);

        var changes = new GitObjectReader(repo.RepoDir).ListChanges(baseId, headId, renameLimit: 1);

        Assert.True(changes.RenameLimitHit);
        Assert.Empty(changes.Renames);
        Assert.Equal(6, changes.Entries.Count);
        Assert.Equal(3, changes.Entries.Count(e => e.HeadKind == SideKind.Absent));
        Assert.Equal(3, changes.Entries.Count(e => e.BaseKind == SideKind.Absent));
        Assert.All(changes.Entries, e => Assert.Null(e.OldPath));
    }

    // ---- the pipeline and the command line ----

    static string[] CliArgs(SyntheticRepo repo, string baseId, string headId, string outDir) =>
        ["--repo", repo.RepoDir, "--base", baseId, "--head", headId, "--out", outDir];

    static int RunCli(IReadOnlyList<string> args, CliHooks? hooks, out string stdout, out string stderr)
    {
        using var outWriter = new StringWriter();
        using var errWriter = new StringWriter();
        var exit = CliApp.Run(args, outWriter, errWriter, hooks);
        stdout = outWriter.ToString();
        stderr = errWriter.ToString();
        return exit;
    }

    [Fact]
    public void The_pipeline_reads_a_rename_s_base_side_at_the_old_path_and_its_head_side_at_the_new_one()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = BuildRenamesToOtherNames(repo);
        var reader = new GitObjectReader(repo.RepoDir);
        using var workspace = TreeWorkspace.Create(Path.Combine(repo.Root, "trees"), _ => null);

        var result = TracerPipeline.Run(
            reader, new TreeExporter(repo.RepoDir), baseId, headId, workspace.Roots, [], [],
            [new CppExtractor(_sidecar.Command, SidecarLimits.Default)]);

        Assert.Equal(["include/color.h", "include/shape.h", "include/size.h"], result.Base.Files.Select(f => f.Path));
        Assert.Equal(
            ["include/geometry/figure.h", "include/metrics/extent.h", "include/paint/tint.h"],
            result.Head.Files.Select(f => f.Path));
        Assert.Equal(3, result.Changes.Renames.Count);
        Assert.Empty(result.Base.Unmodelled);
        Assert.Empty(result.Head.Unmodelled);
    }

    [Fact]
    public void A_mode_only_change_is_not_extracted_again()
    {
        using var repo = new SyntheticRepo();
        repo.Write("include/run.h", Header("Run"));
        var baseId = repo.Commit("base");
        repo.Git("update-index", "--chmod=+x", "include/run.h");
        var headId = repo.Commit("head");
        var reader = new GitObjectReader(repo.RepoDir);
        using var workspace = TreeWorkspace.Create(Path.Combine(repo.Root, "trees"), _ => null);

        var result = TracerPipeline.Run(
            reader, new TreeExporter(repo.RepoDir), baseId, headId, workspace.Roots, [], [],
            [new CppExtractor(_sidecar.Command, SidecarLimits.Default)]);

        Assert.Empty(result.Base.Files);
        Assert.Empty(result.Head.Files);
        Assert.Single(result.Changes.Entries);
    }

    [Fact]
    public void Rename_limit_preserves_extraction_but_uses_the_hunks_Git_supplies()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = BuildRenamesToOtherNames(repo);
        var outRenamed = Path.Combine(repo.Root, "out-renamed");
        var outPlain = Path.Combine(repo.Root, "out-plain");

        var exitA = RunCli(CliArgs(repo, baseId, headId, outRenamed), null, out var stdoutA, out var stderrA);
        var exitB = RunCli(CliArgs(repo, baseId, headId, outPlain), new CliHooks(RenameLimit: 1), out var stdoutB, out var stderrB);

        Assert.Equal((0, 0), (exitA, exitB));
        Assert.Equal("", stderrA);
        Assert.Equal("", stderrB);
        Assert.DoesNotContain(CliApp.RenameLimitLine, stdoutA);
        Assert.Equal($"vdiff: wrote {OutputWriter.FileNames.Count} files to {outPlain}\n" + ConfigLoader.NoConfigLine + CliApp.RenameLimitLine, stdoutB);
        foreach (var directory in new[] { outRenamed, outPlain })
        {
            Assert.Equal(OutputWriter.FileNames.Order(StringComparer.Ordinal),
                Directory.GetFiles(directory).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        }

        foreach (var name in new[] { "base.model.json", "head.model.json", "run.meta.json" })
        {
            Assert.Equal(File.ReadAllBytes(Path.Combine(outRenamed, name)), File.ReadAllBytes(Path.Combine(outPlain, name)));
        }

        var reader = new GitObjectReader(repo.RepoDir);
        var paired = reader.ListChanges(baseId, headId);
        var limited = reader.ListChanges(baseId, headId, renameLimit: 1);
        Assert.False(paired.RenameLimitHit);
        Assert.True(limited.RenameLimitHit);
        Assert.Equal(3, paired.Hunks.Count);
        Assert.Equal(6, limited.Hunks.Count);
        Assert.Equal(3, paired.Entries.Count);
        Assert.Equal(6, limited.Entries.Count);
        Assert.All(paired.Entries, entry =>
        {
            Assert.NotNull(entry.OldPath);
            Assert.Equal([new Hunk(5, 1, 5, 1)], paired.HunksFor(entry));
        });
        Assert.All(limited.Entries, entry =>
        {
            Assert.Null(entry.OldPath);
            var expected = entry.BaseKind == SideKind.Absent
                ? new Hunk(0, 0, 1, 11)
                : new Hunk(1, 11, 0, 0);
            Assert.Equal([expected], limited.HunksFor(entry));
        });

        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
        T Read<T>(string dir, string name) =>
            JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(dir, name)), options)!;

        var before = Read<ModelFile>(outRenamed, "base.model.json");
        var after = Read<ModelFile>(outRenamed, "head.model.json");
        var expectedTypes = new[]
        {
            (Name: "Color", OldFile: "include/color.h", NewFile: "include/paint/tint.h"),
            (Name: "Shape", OldFile: "include/shape.h", NewFile: "include/geometry/figure.h"),
            (Name: "Size", OldFile: "include/size.h", NewFile: "include/metrics/extent.h"),
        };
        foreach (var (directory, bodyChanged) in new[] { (outRenamed, 0), (outPlain, 18) })
        {
            var diff = Read<DiffFile>(directory, "diff.json");
            Assert.Equal(new TypeCounts(0, 0, 3, 0, 0), diff.Summary.Types);
            Assert.Equal(new MemberCounts(0, 0, 3, 0, bodyChanged), diff.Summary.Members);
            Assert.Equal(expectedTypes.Select(t => (Languages.Cpp, "class " + t.Name, States.Modified, (string?)t.OldFile, (string?)t.NewFile)),
                diff.Types.Select(t => (t.Language, t.Id, t.State, t.BaseFile, t.HeadFile)));
            foreach (var (type, expected) in diff.Types.Zip(expectedTypes))
            {
                var name = expected.Name;
                var area = $"{name}_area() const";
                string[] expectedKeys = bodyChanged == 0 ? [area] :
                    [$"{name}()", area, $"{name}_height() const", $"{name}_scale(int factor)", $"{name}_sides() const", $"{name}_sides_", $"{name}_width() const"];
                Assert.Equal(expectedKeys, type.Members.Select(m => m.Key));
                var beforeMembers = before.Types.Single(t => t.Id == type.Id).Members;
                var afterMembers = after.Types.Single(t => t.Id == type.Id).Members;
                foreach (var row in type.Members)
                {
                    var old = beforeMembers.Single(m => m.Key == row.Key);
                    var current = afterMembers.Single(m => m.Key == row.Key);
                    Assert.Equal((old.Access, old.Signature), (row.AccessBefore, row.SignatureBefore));
                    Assert.Equal((current.Access, current.Signature), (row.AccessAfter, row.SignatureAfter));
                    Assert.Equal(old.Modifiers, row.ModifiersBefore);
                    Assert.Equal(current.Modifiers, row.ModifiersAfter);
                    if (row.Key == area)
                    {
                        Assert.Equal((States.Modified, "int " + area, "long " + area),
                            (row.State, row.SignatureBefore, row.SignatureAfter));
                    }
                    else
                    {
                        Assert.Equal((States.BodyChanged, row.AccessBefore, row.SignatureBefore),
                            (row.State, row.AccessAfter, row.SignatureAfter));
                        Assert.Equal(row.ModifiersBefore, row.ModifiersAfter);
                    }
                }
            }
        }
    }

    [Fact]
    public void A_rename_with_an_edit_changes_no_output_against_the_same_history_read_as_deletion_and_addition()
    {
        using var repo = new SyntheticRepo();
        repo.Write("include/shape.h", Header("Shape"));
        var baseId = repo.Commit("base");
        repo.Delete("include/shape.h");
        repo.Write("include/geometry/shape.h", Header("Shape", "long"));
        var headId = repo.Commit("head");
        var reader = new GitObjectReader(repo.RepoDir);
        using var workspace = TreeWorkspace.Create(Path.Combine(repo.Root, "trees"), _ => null);

        var result = TracerPipeline.Run(
            reader, new TreeExporter(repo.RepoDir), baseId, headId, workspace.Roots, [], [],
            [new CppExtractor(_sidecar.Command, SidecarLimits.Default)]);

        Assert.Equal(["include/shape.h"], result.Base.Files.Select(f => f.Path));
        Assert.Equal(["include/geometry/shape.h"], result.Head.Files.Select(f => f.Path));
        Assert.Equal(["include/shape.h"], result.Changes.Renames.Select(r => r.OldPath));
        var changed = Assert.Single(result.Diff.Types);
        Assert.Equal((States.Modified, "include/shape.h", "include/geometry/shape.h"), (changed.State, changed.BaseFile, changed.HeadFile));
    }
}
