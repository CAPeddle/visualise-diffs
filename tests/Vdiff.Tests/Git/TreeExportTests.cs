using System.Text;
using System.Text.Json;
using Vdiff.Core;
using Vdiff.Core.Cli;
using Vdiff.Core.Extraction;
using Vdiff.Core.Git;
using Vdiff.Core.Model;
using Vdiff.Core.Output;
using Vdiff.Core.Pipeline;
using Vdiff.Core.Scope;
using Vdiff.Tests.Support;

namespace Vdiff.Tests.Git;

/// <summary>
/// The tree export (D-01, D-03, D-04, D-06, D-09, D-10): whole trees leave git objects as files holding
/// the stored bytes, links are never followed, the temporary directory is gone when the run ends, and
/// a missing object fails the run. Every repository is synthetic (D-09). Skip reasons are named through
/// <see cref="ExportReasons"/>, never as literals.
/// </summary>
[Collection("sidecar")]
[Trait("Category", "Git")]
public class TreeExportTests
{
    static readonly JsonSerializerOptions ReadOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    readonly SidecarFixture _sidecar;

    public TreeExportTests(SidecarFixture sidecar) => _sidecar = sidecar;

    static string Oid(char c) => new(c, 40);

    static byte[] Record(string mode, string type, string oid, string size, string path, byte[]? pathBytes = null)
    {
        var head = Encoding.ASCII.GetBytes($"{mode} {type} {oid} {size,7}\t");
        var body = pathBytes ?? Encoding.UTF8.GetBytes(path);
        return [.. head, .. body, 0];
    }

    static int RunCli(IReadOnlyList<string> args, CliHooks? hooks, out string stdout, out string stderr)
    {
        using var outWriter = new StringWriter();
        using var errWriter = new StringWriter();
        var exit = CliApp.Run(args, outWriter, errWriter, hooks);
        stdout = outWriter.ToString();
        stderr = errWriter.ToString();
        return exit;
    }

    static List<string> Args(SyntheticRepo repo, string baseId, string headId, params string[] extra)
    {
        var args = new List<string> { "--repo", repo.RepoDir, "--base", baseId, "--head", headId, "--out", repo.OutDir };
        args.AddRange(extra);
        return args;
    }

    static string NewSandbox(SyntheticRepo repo)
    {
        var sandbox = Path.Combine(repo.Root, "trees-parent");
        Directory.CreateDirectory(sandbox);
        return sandbox;
    }

    static void DeleteLooseObject(SyntheticRepo repo, string oid)
    {
        var loose = Path.Combine(repo.RepoDir, ".git", "objects", oid[..2], oid[2..]);
        Assert.True(File.Exists(loose), "the blob should be a loose object in a fresh synthetic repository");
        File.SetAttributes(loose, FileAttributes.Normal);
        File.Delete(loose);
    }

    // ---- ParseLsTree (pure) ----

    [Fact]
    public void ParseLsTree_reads_a_blob_a_gitlink_and_a_symlink_in_ordinal_path_order()
    {
        byte[] raw =
        [
            .. Record("120000", "blob", Oid('3'), "5", "link"),
            .. Record("160000", "commit", Oid('2'), "-", "lib"),
            .. Record("100644", "blob", Oid('1'), "12", "include/a.h"),
        ];

        var entries = TreeExporter.ParseLsTree(raw);

        Assert.Equal(
            [
                new TreeEntry("include/a.h", "100644", "blob", Oid('1'), 12, true),
                new TreeEntry("lib", "160000", "commit", Oid('2'), null, true),
                new TreeEntry("link", "120000", "blob", Oid('3'), 5, true),
            ],
            entries);
    }

    [Fact]
    public void ParseLsTree_throws_the_full_clone_message_for_a_BAD_size()
    {
        var raw = Record("100644", "blob", Oid('1'), "BAD", "a.h");

        var e = Assert.Throws<VdiffException>(() => TreeExporter.ParseLsTree(raw));

        Assert.Equal(TreeExporter.IncompleteCloneMessage, e.Message);
    }

    [Fact]
    public void ParseLsTree_throws_for_a_truncated_or_malformed_record()
    {
        var whole = Record("100644", "blob", Oid('1'), "12", "a.h");
        var noTerminator = whole[..^1];
        var noTab = Encoding.ASCII.GetBytes($"100644 blob {Oid('1')} 12 a.h").Append((byte)0).ToArray();
        var shortOid = Encoding.ASCII.GetBytes("100644 blob abc 12\ta.h").Append((byte)0).ToArray();

        foreach (var raw in new[] { noTerminator, noTab, shortOid })
        {
            var e = Assert.Throws<VdiffException>(() => TreeExporter.ParseLsTree(raw));
            Assert.Equal("unexpected output from 'git ls-tree'", e.Message);
        }
    }

    [Fact]
    public void ParseLsTree_keeps_a_path_that_is_not_utf8_and_marks_it()
    {
        var raw = Record("100644", "blob", Oid('1'), "1", "", pathBytes: [(byte)'a', 0xFF, (byte)'.', (byte)'h']);

        var entry = Assert.Single(TreeExporter.ParseLsTree(raw));

        Assert.False(entry.PathIsUtf8);
    }

    [Fact]
    public void ListTreeArguments_names_the_full_tree_and_refuses_an_id_that_is_not_a_full_hex_id()
    {
        var args = TreeExporter.ListTreeArguments("repo", Oid('a'));

        Assert.Contains("--full-tree", args);
        Assert.Contains("-z", args);
        Assert.Contains("-l", args);
        Assert.Equal(Oid('a'), args[^1]);
        Assert.Throws<VdiffException>(() => TreeExporter.ListTreeArguments("repo", "main"));
    }

    // ---- Export: bytes ----

    [Fact]
    public void Export_writes_the_stored_bytes_whatever_autocrlf_attributes_and_filters_say()
    {
        using var repo = new SyntheticRepo();
        var lf = "struct Lf {\n    int id;\n};\n"u8.ToArray();
        var crlf = "struct Crlf {\r\n    int id;\r\n};\r\n"u8.ToArray();
        byte[] bom = [0xEF, 0xBB, 0xBF, .. "struct Bom {\n    int id;\n};\n"u8.ToArray()];
        var binary = new byte[4096];
        new Random(4711).NextBytes(binary);
        repo.Write("include/lf.h", lf);
        repo.Write("include/crlf.h", crlf);
        repo.Write("include/bom.h", bom);
        repo.Write("data/blob.bin", binary);
        repo.Commit("content");

        // Settings that would change a checkout are made after the content is stored, so the blobs hold the bytes above.
        repo.Git("config", "core.autocrlf", "true");
        repo.Git("config", "filter.upper.smudge", "tr a-z A-Z");
        repo.Git("config", "filter.upper.clean", "cat");
        repo.Write(".gitattributes", "* text eol=crlf\n*.h filter=upper\n");
        var commit = repo.Commit("attributes");
        var exporter = new TreeExporter(repo.RepoDir);
        var root = Path.Combine(repo.Root, "export");

        var result = exporter.Export(exporter.List(commit), root, ExportLimits.Default, TreeExporter.NoPriorityPaths);

        Assert.Empty(result.Skipped);
        Assert.Equal(lf, File.ReadAllBytes(Path.Combine(root, "include", "lf.h")));
        Assert.Equal(crlf, File.ReadAllBytes(Path.Combine(root, "include", "crlf.h")));
        Assert.Equal(bom, File.ReadAllBytes(Path.Combine(root, "include", "bom.h")));
        Assert.Equal(binary, File.ReadAllBytes(Path.Combine(root, "data", "blob.bin")));
        Assert.Equal(lf.Length, result.Written["include/lf.h"]);
        Assert.Equal(
            new[] { "data/blob.bin", "include/bom.h", "include/crlf.h", "include/lf.h", ".gitattributes" }.Order(StringComparer.Ordinal),
            result.Written.Keys.Order(StringComparer.Ordinal));
    }

    // ---- Export: skips ----

    [Fact]
    public void Export_skips_a_symlink_and_a_gitlink_and_creates_neither()
    {
        using var repo = new SyntheticRepo();
        repo.Write("include/a.h", "struct A {\n    int id;\n};\n");
        repo.AddCacheInfo("120000", repo.WriteBlob("include/a.h"), "link.h");
        repo.AddCacheInfo("160000", Oid('1'), "vendor/lib");
        var commit = repo.Commit("links");
        var exporter = new TreeExporter(repo.RepoDir);
        var root = Path.Combine(repo.Root, "export");

        var result = exporter.Export(exporter.List(commit), root, ExportLimits.Default, TreeExporter.NoPriorityPaths);

        Assert.Equal(
            [new ExportSkip("link.h", ExportReasons.Symlink), new ExportSkip("vendor/lib", ExportReasons.Submodule)],
            result.Skipped);
        Assert.Equal(["include/a.h"], result.Written.Keys);
        Assert.False(File.Exists(Path.Combine(root, "link.h")));
        Assert.False(Directory.Exists(Path.Combine(root, "vendor")));
        Assert.Equal(ExportReasons.Symlink, result.ReasonFor("link.h"));
    }

    [Fact]
    public void Export_skips_a_file_over_the_limit_without_reading_it()
    {
        using var repo = new SyntheticRepo();
        repo.Write("include/small.h", "struct S;\n");
        var bigBlob = repo.WriteBlob(new string('x', 200));
        repo.AddCacheInfo("100644", bigBlob, "include/big.h");
        var commit = repo.Commit("big");
        var exporter = new TreeExporter(repo.RepoDir);
        var listing = exporter.List(commit);
        // A read of the big object would now fail, so a pass proves it was never read.
        DeleteLooseObject(repo, bigBlob);
        var root = Path.Combine(repo.Root, "export");

        var result = exporter.Export(listing, root, new ExportLimits(MaxFileBytes: 50), TreeExporter.NoPriorityPaths);

        Assert.Equal([new ExportSkip("include/big.h", ExportReasons.TooLarge)], result.Skipped);
        Assert.Equal(["include/small.h"], result.Written.Keys);
        Assert.False(File.Exists(Path.Combine(root, "include", "big.h")));
    }

    [Fact]
    public void Export_writes_nothing_for_a_path_that_would_leave_the_root_or_enter_dot_git()
    {
        using var repo = new SyntheticRepo();
        var blob = repo.WriteBlob("payload\n");
        repo.Commit("seed");
        var parent = Path.Combine(repo.Root, "sandbox");
        var root = Path.Combine(parent, "export");
        Directory.CreateDirectory(root);
        var hostile = new[] { "..", "a/../../x.h", ".git/hooks/pre-commit", ".GIT/config" };
        var listing = new TreeListing(
            Oid('a'), hostile.Select(p => new TreeEntry(p, "100644", "blob", blob, 8, true)).ToList());

        var result = new TreeExporter(repo.RepoDir).Export(listing, root, ExportLimits.Default, TreeExporter.NoPriorityPaths);

        Assert.Empty(result.Written);
        Assert.Equal(hostile.Order(StringComparer.Ordinal), result.Skipped.Select(s => s.Path));
        Assert.All(result.Skipped, s => Assert.Equal(ExportReasons.PathUnsafe, s.Reason));
        Assert.Equal([root], Directory.GetFileSystemEntries(parent));
        Assert.Empty(Directory.GetFileSystemEntries(root));
    }

    const string HeaderText = "struct Ok {\n    int id;\n};\n";

    /// <summary>
    /// A commit whose tree holds names git's own checks refuse: blobs <c>ok.h</c>, <c>Upper.h</c>,
    /// <c>upper.h</c>, <c>.git</c> and <c>git~1</c>, and a subtree named <c>..</c> holding <c>x.h</c>.
    /// </summary>
    static string HostileCommit(SyntheticRepo repo, params string[] parents)
    {
        var blob = repo.WriteBlob(HeaderText);
        var inner = repo.WriteTree($"100644 blob {blob}\tx.h");
        var root = repo.WriteTree(
            $"100644 blob {blob}\tok.h\n100644 blob {blob}\tUpper.h\n100644 blob {blob}\tupper.h\n"
            + $"100644 blob {blob}\t.git\n100644 blob {blob}\tgit~1\n040000 tree {inner}\t..");
        return repo.CommitTree(root, "hostile", parents);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Export_of_a_hostile_tree_writes_only_the_safe_names_and_leaves_the_parent_untouched(bool isWindows)
    {
        using var repo = new SyntheticRepo();
        var commit = HostileCommit(repo);
        var parent = Path.Combine(repo.Root, "sandbox");
        var root = Path.Combine(parent, "export");
        Directory.CreateDirectory(root);
        var exporter = new TreeExporter(repo.RepoDir);

        var result = exporter.Export(exporter.List(commit), root, ExportLimits.Default, TreeExporter.NoPriorityPaths, isWindows: isWindows);

        Assert.Equal(["Upper.h", "ok.h"], result.Written.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(
            [
                new ExportSkip("../x.h", ExportReasons.PathUnsafe),
                new ExportSkip(".git", ExportReasons.PathUnsafe),
                new ExportSkip("git~1", ExportReasons.PathUnsafe),
                new ExportSkip("upper.h", ExportReasons.CaseCollision),
            ],
            result.Skipped);
        Assert.Equal([root], Directory.GetFileSystemEntries(parent));
        Assert.Equal(
            ["Upper.h", "ok.h"],
            Directory.GetFileSystemEntries(root).Select(p => Path.GetFileName(p)!).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void A_file_and_a_directory_that_differ_only_in_case_collide_and_the_first_in_ordinal_order_is_written()
    {
        using var repo = new SyntheticRepo();
        var blob = repo.WriteBlob(HeaderText);
        var inner = repo.WriteTree($"100644 blob {blob}\tb.h");
        var tree = repo.WriteTree($"100644 blob {blob}\ta\n040000 tree {inner}\tA");
        var commit = repo.CommitTree(tree, "file and directory");
        var root = Path.Combine(repo.Root, "export");
        var exporter = new TreeExporter(repo.RepoDir);

        var result = exporter.Export(exporter.List(commit), root, ExportLimits.Default, TreeExporter.NoPriorityPaths);

        Assert.Equal(["A/b.h"], result.Written.Keys);
        Assert.Equal([new ExportSkip("a", ExportReasons.CaseCollision)], result.Skipped);
        Assert.True(File.Exists(Path.Combine(root, "A", "b.h")));
    }

    [Fact]
    public void Two_spellings_of_one_accented_name_collide_where_the_runtime_normalises_and_never_overwrite_each_other()
    {
        using var repo = new SyntheticRepo();
        var blob = repo.WriteBlob(HeaderText);
        const string composed = "é.h";
        const string decomposed = "é.h";
        var tree = repo.WriteTree($"100644 blob {blob}\t{composed}\n100644 blob {blob}\t{decomposed}");
        var commit = repo.CommitTree(tree, "two spellings");
        var root = Path.Combine(repo.Root, "export");
        var exporter = new TreeExporter(repo.RepoDir);

        var result = exporter.Export(exporter.List(commit), root, ExportLimits.Default, TreeExporter.NoPriorityPaths);

        if (TreeExporter.CanNormalise)
        {
            // 'e' sorts before U+00E9 in ordinal order, so the decomposed spelling is the one written.
            Assert.Equal([decomposed], result.Written.Keys);
            Assert.Equal([new ExportSkip(composed, ExportReasons.CaseCollision)], result.Skipped);
        }
        else
        {
            // InvariantGlobalization (a Phase 1 decision, C22) turns string.Normalize into a no-op for
            // non-ASCII text, so the two spellings stay two paths here; CreateNew still never overwrites.
            Assert.Equal(2, result.Written.Count);
            Assert.Empty(result.Skipped);
        }
    }

    [Fact]
    public void Case_folding_of_non_ascii_names_works_without_normalisation_support()
    {
        using var repo = new SyntheticRepo();
        var blob = repo.WriteBlob(HeaderText);
        var tree = repo.WriteTree($"100644 blob {blob}\tÉ.h\n100644 blob {blob}\té.h");
        var commit = repo.CommitTree(tree, "two cases");
        var exporter = new TreeExporter(repo.RepoDir);

        var result = exporter.Export(exporter.List(commit), Path.Combine(repo.Root, "export"), ExportLimits.Default, TreeExporter.NoPriorityPaths);

        Assert.Equal(["É.h"], result.Written.Keys);
        Assert.Equal([new ExportSkip("é.h", ExportReasons.CaseCollision)], result.Skipped);
    }

    [Fact]
    public void A_run_whose_head_is_a_hostile_tree_exits_0_and_writes_nothing_outside_or_under_dot_git()
    {
        using var repo = new SyntheticRepo();
        repo.Write("ok.h", "struct Old {\n    int id;\n};\n");
        var baseId = repo.Commit("base");
        var headId = HostileCommit(repo, baseId);
        var sandbox = NewSandbox(repo);
        var before = RepoSnapshot.Take(repo.Root, repo.OutDir);
        List<string> names = [];
        var hooks = new CliHooks(
            TreesParent: sandbox,
            AfterPipeline: () =>
            {
                names = [.. Directory.EnumerateFileSystemEntries(sandbox, "*", SearchOption.AllDirectories)
                    .Select(p => Path.GetFileName(p)!)];
            });

        var exit = RunCli(Args(repo, baseId, headId), hooks, out _, out var stderr);

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        Assert.Contains("ok.h", names);
        Assert.DoesNotContain(names, n => n.Equals(".git", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(names, n => n.Equals("hooks", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(Directory.GetFileSystemEntries(sandbox));
        Assert.Equal(before, RepoSnapshot.Take(repo.Root, repo.OutDir));
    }

    [Fact]
    public void Export_skips_a_path_that_is_not_utf8_with_its_reason()
    {
        using var repo = new SyntheticRepo();
        var blob = repo.WriteBlob("payload\n");
        repo.Commit("seed");
        var listing = new TreeListing(Oid('a'), [new TreeEntry("bad�.h", "100644", "blob", blob, 8, false)]);
        var root = Path.Combine(repo.Root, "export");

        var result = new TreeExporter(repo.RepoDir).Export(listing, root, ExportLimits.Default, TreeExporter.NoPriorityPaths);

        Assert.Equal([new ExportSkip("bad�.h", ExportReasons.NonUtf8Path)], result.Skipped);
        Assert.Empty(result.Written);
    }

    [Fact]
    public void Export_skips_an_entry_that_is_not_a_blob_and_never_replaces_an_existing_file()
    {
        using var repo = new SyntheticRepo();
        var blob = repo.WriteBlob("from git\n");
        repo.Commit("seed");
        var root = Path.Combine(repo.Root, "export");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "taken.h"), "already here\n");
        var listing = new TreeListing(
            Oid('a'),
            [
                new TreeEntry("odd", "040000", "tree", blob, 9, true),
                new TreeEntry("taken.h", "100644", "blob", blob, 9, true),
            ]);

        var result = new TreeExporter(repo.RepoDir).Export(listing, root, ExportLimits.Default, TreeExporter.NoPriorityPaths);

        Assert.Equal(
            [new ExportSkip("odd", ExportReasons.NotABlob), new ExportSkip("taken.h", ExportReasons.PathInvalidOnOs)],
            result.Skipped);
        Assert.Empty(result.Written);
        Assert.Equal("already here\n", File.ReadAllText(Path.Combine(root, "taken.h")));
    }

    // ---- Export: chunks, ids, missing objects ----

    [Theory]
    [InlineData(2, long.MaxValue)]
    [InlineData(int.MaxValue, 1)]
    public void Export_writes_every_file_when_the_reads_are_split_into_small_chunks(int maxEntries, long maxBytes)
    {
        using var repo = new SyntheticRepo();
        repo.Write("a/one.h", "struct One;\n");
        repo.Write("a/two.h", "struct Two;\n");
        repo.Write("b/shared1.h", "struct Shared;\n");
        repo.Write("b/shared2.h", "struct Shared;\n");
        repo.Write("c/empty.h", "");
        var commit = repo.Commit("chunks");
        var exporter = new TreeExporter(repo.RepoDir);
        var root = Path.Combine(repo.Root, "export");

        var result = exporter.Export(exporter.List(commit), root, ExportLimits.Default, TreeExporter.NoPriorityPaths, maxChunkEntries: maxEntries, maxChunkBytes: maxBytes);

        Assert.Empty(result.Skipped);
        Assert.Equal(5, result.Written.Count);
        Assert.Equal("struct One;\n", File.ReadAllText(Path.Combine(root, "a", "one.h")));
        Assert.Equal("struct Two;\n", File.ReadAllText(Path.Combine(root, "a", "two.h")));
        Assert.Equal("struct Shared;\n", File.ReadAllText(Path.Combine(root, "b", "shared1.h")));
        Assert.Equal("struct Shared;\n", File.ReadAllText(Path.Combine(root, "b", "shared2.h")));
        Assert.Empty(File.ReadAllBytes(Path.Combine(root, "c", "empty.h")));
    }

    [Fact]
    public void Export_fails_with_the_full_clone_message_when_an_object_vanished_after_the_listing()
    {
        using var repo = new SyntheticRepo();
        repo.Write("include/gone.h", "struct Gone {\n    int unique_marker_4711;\n};\n");
        var commit = repo.Commit("gone");
        var exporter = new TreeExporter(repo.RepoDir);
        var listing = exporter.List(commit);
        DeleteLooseObject(repo, listing.Entries.Single().Oid);

        var e = Assert.Throws<VdiffException>(() => exporter.Export(listing, Path.Combine(repo.Root, "export"), ExportLimits.Default, TreeExporter.NoPriorityPaths));

        Assert.Equal(TreeExporter.IncompleteCloneMessage, e.Message);
    }

    [Theory]
    [InlineData("not-hex")]
    [InlineData("0000000000000000000000000000000000000000")]
    public void Export_refuses_an_id_that_is_not_hex_or_is_all_zero(string oid)
    {
        using var repo = new SyntheticRepo();
        repo.Commit("seed");
        var listing = new TreeListing(Oid('a'), [new TreeEntry("a.h", "100644", "blob", oid, 1, true)]);

        Assert.Throws<VdiffException>(() =>
            new TreeExporter(repo.RepoDir).Export(listing, Path.Combine(repo.Root, "export"), ExportLimits.Default, TreeExporter.NoPriorityPaths));
    }

    [Fact]
    public void List_of_a_commit_with_an_empty_tree_has_no_entries_and_exports_nothing()
    {
        using var repo = new SyntheticRepo();
        var commit = repo.Commit("empty");
        var exporter = new TreeExporter(repo.RepoDir);
        var root = Path.Combine(repo.Root, "export");
        Directory.CreateDirectory(root);

        var listing = exporter.List(commit);
        var result = exporter.Export(listing, root, ExportLimits.Default, TreeExporter.NoPriorityPaths);

        Assert.Empty(listing.Entries);
        Assert.Empty(result.Written);
        Assert.Empty(result.Skipped);
        Assert.Empty(Directory.GetFileSystemEntries(root));
    }

    [Fact]
    public void List_uses_the_whole_tree_even_when_the_repo_path_is_a_subdirectory()
    {
        using var repo = new SyntheticRepo();
        repo.Write("include/a.h", "struct A;\n");
        repo.Write("src/b.cpp", "int b;\n");
        var commit = repo.Commit("two dirs");

        var listing = new TreeExporter(Path.Combine(repo.RepoDir, "include")).List(commit);

        Assert.Equal(["include/a.h", "src/b.cpp"], listing.Entries.Select(e => e.Path));
    }

    // ---- pipeline: the sidecar-input budget ----

    [Fact]
    public void The_pipeline_reports_the_later_files_as_total_too_large_once_the_sidecar_budget_is_spent()
    {
        using var repo = new SyntheticRepo();
        repo.Write("include/seed.h", "struct Seed;\n");
        var baseId = repo.Commit("base");
        const string body = "struct S {\n    int id;\n};\n";
        foreach (var name in new[] { "a", "b", "c", "d" })
        {
            repo.Write($"include/{name}.h", body.Replace("S ", name.ToUpperInvariant() + " "));
        }

        var headId = repo.Commit("head");
        var reader = new GitObjectReader(repo.RepoDir);
        using var workspace = TreeWorkspace.Create(Path.Combine(repo.Root, "trees"), _ => null);
        var budget = 2L * Encoding.UTF8.GetByteCount(body);

        var result = TracerPipeline.Run(
            reader, new TreeExporter(repo.RepoDir), baseId, headId, workspace.Roots, new ScopeFilter(), [],
            _sidecar.Command, SidecarLimits.Default, budget);

        Assert.Equal(["include/a.h", "include/b.h"], result.Head.Files.Select(f => f.Path));
        // The budget left the files out of the head side only; both models list them with the head side's code (D-11).
        var code = ExclusionReasons.Code(ExclusionReasons.Head, ExportReasons.TotalTooLarge);
        UnmodelledEntry[] expected = [new("include/c.h", code), new("include/d.h", code)];
        Assert.Equal(expected, result.Head.Unmodelled);
        Assert.Equal(expected, result.Base.Unmodelled);
    }

    // ---- CLI: the tree directory's lifetime ----

    [Fact]
    public void A_run_exports_both_trees_and_deletes_them_afterwards_leaving_the_repository_unchanged()
    {
        using var repo = new SyntheticRepo();
        repo.Write("include/a.h", "class Alpha {\npublic:\n    int size() const;\n};\n");
        var baseId = repo.Commit("base");
        repo.Write("include/a.h", "class Alpha {\npublic:\n    long size() const;\n};\n");
        var headId = repo.Commit("head");
        var sandbox = NewSandbox(repo);
        var before = RepoSnapshot.Take(repo.Root, repo.OutDir);
        List<string> directories = [];
        List<string> sides = [];
        string? headBytes = null;
        var hooks = new CliHooks(
            TreesParent: sandbox,
            AfterPipeline: () =>
            {
                directories = [.. Directory.GetDirectories(sandbox).Select(d => Path.GetFileName(d)!)];
                var tree = Directory.GetDirectories(sandbox).Single();
                sides = [.. Directory.GetDirectories(tree).Select(d => Path.GetFileName(d)!).Order(StringComparer.Ordinal)];
                headBytes = File.ReadAllText(Path.Combine(tree, "head", "include", "a.h"));
            });

        var exit = RunCli(Args(repo, baseId, headId), hooks, out var stdout, out var stderr);

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        var name = Assert.Single(directories);
        Assert.StartsWith(TreeWorkspace.DirectoryPrefix, name);
        Assert.Equal(["base", "head"], sides);
        Assert.Contains("long size() const", headBytes);
        Assert.DoesNotContain("exported trees", stdout);
        Assert.Empty(Directory.GetFileSystemEntries(sandbox));
        Assert.Equal(before, RepoSnapshot.Take(repo.Root, repo.OutDir));
    }

    [Fact]
    public void An_out_of_scope_symlink_is_counted_on_one_stdout_line_after_the_success_line()
    {
        using var repo = new SyntheticRepo();
        repo.Write("include/a.h", "struct A {\n    int id;\n};\n");
        var baseId = repo.Commit("base");
        repo.Write("include/b.h", "struct B {\n    int id;\n};\n");
        repo.AddCacheInfo("120000", repo.WriteBlob("include/a.h"), "docs/link.md");
        var headId = repo.Commit("head");
        var sandbox = NewSandbox(repo);

        var exit = RunCli(Args(repo, baseId, headId), new CliHooks(TreesParent: sandbox), out var stdout, out var stderr);

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        const string line = "vdiff: 1 file(s) outside the analysed scope were not exported (base 0, head 1)\n";
        Assert.Equal(line, CliApp.OutsideScopeLine(0, 1));
        Assert.EndsWith(line, stdout);
        Assert.StartsWith("vdiff: wrote ", stdout);
        Assert.Equal(1, stdout.Split("outside the analysed scope").Length - 1);
    }

    [Fact]
    public void A_run_with_no_out_of_scope_skip_prints_no_count_line()
    {
        using var repo = new SyntheticRepo();
        repo.Write("include/a.h", "struct A {\n    int id;\n};\n");
        var baseId = repo.Commit("base");
        repo.Write("include/a.h", "struct A {\n    long id;\n};\n");
        var headId = repo.Commit("head");

        var exit = RunCli(Args(repo, baseId, headId), new CliHooks(TreesParent: NewSandbox(repo)), out var stdout, out var stderr);

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        Assert.DoesNotContain("outside the analysed scope", stdout);
    }

    [Fact]
    public void The_count_line_names_both_sides_and_formats_with_the_invariant_culture()
    {
        Assert.Equal(
            "vdiff: 1234567 file(s) outside the analysed scope were not exported (base 1000000, head 234567)\n",
            CliApp.OutsideScopeLine(1_000_000, 234_567));
    }

    [Fact]
    public void A_hook_that_throws_after_the_pipeline_gives_exit_1_and_still_deletes_the_trees()
    {
        using var repo = new SyntheticRepo();
        repo.Write("include/a.h", "struct A;\n");
        var baseId = repo.Commit("base");
        repo.Write("include/a.h", "struct A;\nstruct B;\n");
        var headId = repo.Commit("head");
        var sandbox = NewSandbox(repo);
        var hooks = new CliHooks(TreesParent: sandbox, AfterPipeline: () => throw new InvalidOperationException("stop"));

        var exit = RunCli(Args(repo, baseId, headId), hooks, out _, out var stderr);

        Assert.Equal(1, exit);
        Assert.StartsWith("vdiff: ", stderr);
        Assert.Empty(Directory.GetFileSystemEntries(sandbox));
        Assert.Empty(Directory.GetFileSystemEntries(repo.OutDir));
    }

    [Fact]
    public void A_base_equal_to_the_head_finds_no_change_and_exits_0()
    {
        using var repo = new SyntheticRepo();
        repo.Write("include/a.h", "struct A {\n    int id;\n};\n");
        var commit = repo.Commit("only");
        var sandbox = NewSandbox(repo);

        var exit = RunCli(Args(repo, commit, commit), new CliHooks(TreesParent: sandbox), out _, out var stderr);

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        var diff = JsonSerializer.Deserialize<DiffFile>(File.ReadAllText(Path.Combine(repo.OutDir, "diff.json")), ReadOptions)!;
        Assert.Empty(diff.Types);
        Assert.Empty(Directory.GetFileSystemEntries(sandbox));
    }

    [Fact]
    public void A_base_commit_with_an_empty_tree_exports_an_empty_base_directory_and_exits_0()
    {
        using var repo = new SyntheticRepo();
        var baseId = repo.Commit("empty");
        repo.Write("include/a.h", "struct A {\n    int id;\n};\n");
        var headId = repo.Commit("head");
        var sandbox = NewSandbox(repo);
        string[]? baseEntries = null;
        var hooks = new CliHooks(
            TreesParent: sandbox,
            AfterPipeline: () =>
            {
                var tree = Directory.GetDirectories(sandbox).Single();
                baseEntries = Directory.GetFileSystemEntries(Path.Combine(tree, "base"));
            });

        var exit = RunCli(Args(repo, baseId, headId), hooks, out _, out var stderr);

        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        Assert.NotNull(baseEntries);
        Assert.Empty(baseEntries);
        var diff = JsonSerializer.Deserialize<DiffFile>(File.ReadAllText(Path.Combine(repo.OutDir, "diff.json")), ReadOptions)!;
        Assert.Equal("added", Assert.Single(diff.Types).State);
    }
}
