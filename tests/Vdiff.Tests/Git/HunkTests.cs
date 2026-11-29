using System.Text;
using Vdiff.Core;
using Vdiff.Core.Git;
using Vdiff.Core.Process;
using Vdiff.Tests.Support;

namespace Vdiff.Tests.Git;

/// <summary>
/// The hunks of a change (D-21): zero-context line ranges for both sides, whitespace-blind and immune to
/// attributes, text conversion drivers and user configuration, joined to the change entries by blob ids and
/// never by a path read from a patch header. The pure parser is tested on byte fixtures; the rest runs on
/// scripted repositories (D-09).
/// </summary>
[Trait("Category", "Git")]
public class HunkTests
{
    static string Oid(char c) => new(c, 40);

    static readonly string Zero = new('0', 40);

    static byte[] Raw(params object[] parts)
    {
        var bytes = new List<byte>();
        foreach (var part in parts)
        {
            switch (part)
            {
                case string s:
                    bytes.AddRange(Encoding.UTF8.GetBytes(s));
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

    static string Block(string oldOid, string newOid, params string[] lines) =>
        "diff --git a/x.h b/x.h\n" +
        $"index {oldOid}..{newOid} 100644\n" +
        "--- a/x.h\n" +
        "+++ b/x.h\n" +
        string.Concat(lines.Select(l => l + "\n"));

    // ---- ParseHunks on byte fixtures ----

    [Fact]
    public void A_pure_insertion_keeps_the_old_side_as_a_position_with_count_zero()
    {
        var files = GitObjectReader.ParseHunks(Raw(Block(Oid('a'), Oid('b'), "@@ -3,0 +4 @@", "+added")));

        var file = Assert.Single(files);
        Assert.Equal([new Hunk(3, 0, 4, 1)], file.Hunks);
    }

    [Fact]
    public void A_pure_deletion_keeps_the_new_side_as_a_position_with_count_zero()
    {
        var files = GitObjectReader.ParseHunks(Raw(Block(Oid('a'), Oid('b'), "@@ -2 +1,0 @@", "-gone")));

        Assert.Equal([new Hunk(2, 1, 1, 0)], Assert.Single(files).Hunks);
    }

    [Fact]
    public void A_whole_file_addition_has_a_null_base_id_and_the_range_0_0_1_n()
    {
        var files = GitObjectReader.ParseHunks(Raw(Block(Zero, Oid('b'), "@@ -0,0 +1,5 @@", "+1", "+2", "+3", "+4", "+5")));

        var file = Assert.Single(files);
        Assert.Null(file.BaseOid);
        Assert.Equal(Oid('b'), file.HeadOid);
        Assert.Equal([new Hunk(0, 0, 1, 5)], file.Hunks);
    }

    [Fact]
    public void A_whole_file_deletion_has_a_null_head_id()
    {
        var files = GitObjectReader.ParseHunks(Raw(Block(Oid('a'), Zero, "@@ -1,2 +0,0 @@", "-1", "-2")));

        var file = Assert.Single(files);
        Assert.Equal((Oid('a'), (string?)null), (file.BaseOid!, file.HeadOid));
        Assert.Equal([new Hunk(1, 2, 0, 0)], file.Hunks);
    }

    [Fact]
    public void A_block_is_keyed_by_both_ids_and_a_trailing_mode_on_the_index_line_is_ignored()
    {
        var files = GitObjectReader.ParseHunks(Raw(Block(Oid('a'), Oid('b'), "@@ -1 +1 @@", "-x", "+y")));

        var file = Assert.Single(files);
        Assert.Equal((Oid('a'), Oid('b')), (file.BaseOid, file.HeadOid));
    }

    [Fact]
    public void A_block_without_an_index_line_yields_no_file_hunks()
    {
        var identicalRename = "diff --git a/a.h b/b.h\nsimilarity index 100%\nrename from a.h\nrename to b.h\n";
        var modeOnly = "diff --git a/c.h b/c.h\nold mode 100644\nnew mode 100755\n";

        Assert.Empty(GitObjectReader.ParseHunks(Raw(identicalRename, modeOnly)));
    }

    [Fact]
    public void A_block_with_an_index_line_and_no_hunk_yields_no_file_hunks()
    {
        Assert.Empty(GitObjectReader.ParseHunks(Raw(Block(Oid('a'), Oid('b')))));
    }

    [Fact]
    public void Content_lines_cannot_be_mistaken_for_block_or_hunk_boundaries()
    {
        var evil = Raw(
            "diff --git a/x.h b/x.h\n",
            $"index {Oid('a')}..{Oid('b')} 100644\n",
            "--- a/x.h\n",
            "+++ b/x.h\n",
            "@@ -1,3 +1,4 @@ void f()\n",
            "-diff --git a/evil.h b/evil.h\n",
            "+diff --git a/evil.h b/evil.h\n",
            " diff --git a/evil.h b/evil.h\n",
            $"-index {Oid('c')}..{Oid('d')} 100644\n",
            "+@@ -9 +9 @@\n",
            "+bytes that are not UTF-8: ",
            new byte[] { 0xFF, 0xFE, 0xC3 },
            "\n",
            "\\ No newline at end of file\n");

        var file = Assert.Single(GitObjectReader.ParseHunks(evil));

        Assert.Equal((Oid('a'), Oid('b')), (file.BaseOid, file.HeadOid));
        Assert.Equal([new Hunk(1, 3, 1, 4)], file.Hunks);
    }

    [Fact]
    public void A_hunk_header_whose_function_context_is_not_utf8_is_still_read()
    {
        var raw = Raw(
            $"diff --git a/x.h b/x.h\nindex {Oid('a')}..{Oid('b')} 100644\n--- a/x.h\n+++ b/x.h\n",
            "@@ -4 +4 @@ int caf",
            new byte[] { 0xE9, 0xFF },
            "\n-a\n+b\n");

        Assert.Equal([new Hunk(4, 1, 4, 1)], Assert.Single(GitObjectReader.ParseHunks(raw)).Hunks);
    }

    [Fact]
    public void Blocks_with_the_same_id_pair_are_merged_and_everything_is_in_order()
    {
        var raw = Raw(
            Block(Oid('c'), Oid('d'), "@@ -7 +7 @@", "-z", "+y", "@@ -2 +2 @@", "-b", "+a"),
            Block(Oid('a'), Zero, "@@ -1 +0,0 @@", "-q"),
            Block(Oid('c'), Oid('d'), "@@ -4,0 +5 @@", "+n"));

        var files = GitObjectReader.ParseHunks(raw);

        Assert.Equal([(Oid('a'), (string?)null), (Oid('c'), Oid('d'))], files.Select(f => (f.BaseOid!, f.HeadOid)));
        Assert.Equal([new Hunk(2, 1, 2, 1), new Hunk(4, 0, 5, 1), new Hunk(7, 1, 7, 1)], files[1].Hunks);
    }

    [Theory]
    [InlineData("@@ -99999999999 +1 @@")]
    [InlineData("@@ -1,99999999999 +1 @@")]
    public void A_hunk_range_that_does_not_fit_an_int_fails_the_run(string header)
    {
        Assert.Throws<VdiffException>(() => GitObjectReader.ParseHunks(Raw(Block(Oid('a'), Oid('b'), header))));
    }

    [Fact]
    public void A_malformed_index_line_fails_the_run()
    {
        var raw = Raw("diff --git a/x.h b/x.h\nindex abc..def 100644\n@@ -1 +1 @@\n");

        Assert.Throws<VdiffException>(() => GitObjectReader.ParseHunks(raw));
    }

    [Fact]
    public void Output_without_any_block_has_no_hunks()
    {
        Assert.Empty(GitObjectReader.ParseHunks([]));
    }

    // ---- the argument builder ----

    [Fact]
    public void The_hunk_arguments_neutralise_attributes_drivers_and_colour_and_keep_the_rename_options_of_call_A()
    {
        var args = GitObjectReader.HunkArguments("repo", Oid('a'), Oid('b'), 1000);

        Assert.Equal(GitCommand.Prefix, args.Take(GitCommand.Prefix.Count).ToArray());
        foreach (var expected in new[]
                 {
                     "diff-tree", "-r", "-p", "-U0", "-w", "--ignore-blank-lines", "--text", "--no-textconv",
                     "--no-ext-diff", "--no-color", "--diff-algorithm=myers", "--full-index", "-M50%", "-l1000",
                 })
        {
            Assert.Contains(expected, args);
        }

        Assert.Equal([Oid('a'), Oid('b')], args.TakeLast(2).ToArray());
        Assert.Throws<VdiffException>(() => GitObjectReader.HunkArguments("repo", "HEAD", Oid('b'), 1000));
        Assert.Throws<VdiffException>(() => GitObjectReader.HunkArguments("repo", Oid('a'), Oid('b'), 0));
    }

    // ---- scripted repositories ----

    static string Numbered(int count, Func<int, string?>? change = null)
    {
        var sb = new StringBuilder();
        for (var i = 1; i <= count; i++)
        {
            var line = change?.Invoke(i) ?? $"int line{i}();";
            if (line.Length > 0)
            {
                sb.Append(line).Append('\n');
            }
        }

        return sb.ToString();
    }

    static (ChangeSet Changes, ChangeEntry Entry) Changes(SyntheticRepo repo, string baseId, string headId, string path)
    {
        var changes = new GitObjectReader(repo.RepoDir).ListChanges(baseId, headId);
        return (changes, Assert.Single(changes.Entries, e => e.Path == path));
    }

    static IReadOnlyList<Hunk> HunksOf(SyntheticRepo repo, string baseId, string headId, string path)
    {
        var (changes, entry) = Changes(repo, baseId, headId, path);
        return changes.HunksFor(entry);
    }

    [Fact]
    public void An_insertion_gives_a_zero_count_old_side_positioned_after_the_preceding_line()
    {
        using var repo = new SyntheticRepo();
        repo.Write("a.h", Numbered(8));
        var baseId = repo.Commit("base");
        repo.Write("a.h", Numbered(8, i => i == 3 ? "int line3();\nint inserted();" : null));
        var headId = repo.Commit("head");

        Assert.Equal([new Hunk(3, 0, 4, 1)], HunksOf(repo, baseId, headId, "a.h"));
    }

    [Fact]
    public void A_deletion_gives_a_zero_count_new_side_positioned_after_the_preceding_line()
    {
        using var repo = new SyntheticRepo();
        repo.Write("a.h", Numbered(8));
        var baseId = repo.Commit("base");
        repo.Write("a.h", Numbered(8, i => i == 5 ? "" : null));
        var headId = repo.Commit("head");

        Assert.Equal([new Hunk(5, 1, 4, 0)], HunksOf(repo, baseId, headId, "a.h"));
    }

    [Fact]
    public void A_replacement_gives_both_counts_and_several_hunks_come_out_in_old_start_order()
    {
        using var repo = new SyntheticRepo();
        repo.Write("a.h", Numbered(12));
        var baseId = repo.Commit("base");
        repo.Write("a.h", Numbered(12, i => i switch { 2 => "long line2();", 6 => "int six();\nint six_b();", 11 => "long line11();", _ => null }));
        var headId = repo.Commit("head");

        var hunks = HunksOf(repo, baseId, headId, "a.h");

        Assert.Equal([new Hunk(2, 1, 2, 1), new Hunk(6, 1, 6, 2), new Hunk(11, 1, 12, 1)], hunks);
        Assert.Equal(hunks.OrderBy(h => h.OldStart), hunks);
    }

    [Fact]
    public void A_whole_file_addition_gives_the_range_0_0_1_n()
    {
        using var repo = new SyntheticRepo();
        repo.Write("keep.h", "x\n");
        var baseId = repo.Commit("base");
        repo.Write("new.h", Numbered(6));
        var headId = repo.Commit("head");

        Assert.Equal([new Hunk(0, 0, 1, 6)], HunksOf(repo, baseId, headId, "new.h"));
    }

    [Fact]
    public void Re_indenting_a_block_gives_an_entry_and_no_hunk()
    {
        using var repo = new SyntheticRepo();
        repo.Write("a.h", Numbered(8));
        var baseId = repo.Commit("base");
        repo.Write("a.h", Numbered(8, i => i is >= 3 and <= 5 ? $"\t\t  int line{i}();" : null));
        var headId = repo.Commit("head");

        var (changes, entry) = Changes(repo, baseId, headId, "a.h");

        Assert.NotEqual(entry.BaseOid, entry.HeadOid);
        Assert.Empty(changes.HunksFor(entry));
    }

    [Fact]
    public void A_crlf_only_change_gives_an_entry_and_no_hunk()
    {
        using var repo = new SyntheticRepo();
        repo.Write("a.h", Numbered(6));
        var baseId = repo.Commit("base");
        repo.Write("a.h", Encoding.UTF8.GetBytes(Numbered(6).Replace("\n", "\r\n")));
        var headId = repo.Commit("head");

        var (changes, entry) = Changes(repo, baseId, headId, "a.h");

        Assert.NotEqual(entry.BaseOid, entry.HeadOid);
        Assert.Empty(changes.HunksFor(entry));
    }

    [Fact]
    public void A_blank_line_only_insertion_gives_an_entry_and_no_hunk()
    {
        using var repo = new SyntheticRepo();
        repo.Write("a.h", Numbered(6));
        var baseId = repo.Commit("base");
        repo.Write("a.h", "int line1();\nint line2();\nint line3();\n\nint line4();\nint line5();\nint line6();\n");
        var headId = repo.Commit("head");

        var (changes, entry) = Changes(repo, baseId, headId, "a.h");

        Assert.NotEqual(entry.BaseOid, entry.HeadOid);
        Assert.Empty(changes.HunksFor(entry));
    }

    [Fact]
    public void A_binary_file_gives_line_hunks_not_a_binary_notice()
    {
        using var repo = new SyntheticRepo();
        repo.Write("blob.h", Raw("first\0\nsecond\nthird\n"));
        var baseId = repo.Commit("base");
        repo.Write("blob.h", Raw("first\0\nSECOND\nthird\n"));
        var headId = repo.Commit("head");

        Assert.Equal([new Hunk(2, 1, 2, 1)], HunksOf(repo, baseId, headId, "blob.h"));
    }

    // ---- attributes, drivers and configuration cannot hide a hunk ----

    static (SyntheticRepo Repo, string BaseId, string HeadId) EditedHeader(Action<SyntheticRepo>? beforeBase = null, Action<SyntheticRepo>? afterBase = null)
    {
        var repo = new SyntheticRepo();
        beforeBase?.Invoke(repo);
        repo.Write("include/a.h", Numbered(6));
        var baseId = repo.Commit("base");
        afterBase?.Invoke(repo);
        repo.Write("include/a.h", Numbered(6, i => i == 3 ? "long line3();" : null));
        var headId = repo.Commit("head");
        return (repo, baseId, headId);
    }

    static readonly Hunk EditedLine = new(3, 1, 3, 1);

    [Fact]
    public void A_committed_diff_attribute_does_not_hide_the_hunks()
    {
        var (repo, baseId, headId) = EditedHeader(r => r.Write(".gitattributes", "*.h -diff\n"));
        using (repo)
        {
            Assert.Equal([EditedLine], HunksOf(repo, baseId, headId, "include/a.h"));
        }
    }

    [Fact]
    public void A_diff_attribute_in_info_attributes_does_not_hide_the_hunks()
    {
        var (repo, baseId, headId) = EditedHeader(r =>
        {
            var info = Path.Combine(r.RepoDir, ".git", "info");
            Directory.CreateDirectory(info);
            File.WriteAllText(Path.Combine(info, "attributes"), "*.h -diff\n");
        });
        using (repo)
        {
            Assert.Equal([EditedLine], HunksOf(repo, baseId, headId, "include/a.h"));
        }
    }

    [Fact]
    public void A_diff_attribute_in_core_attributes_file_does_not_hide_the_hunks()
    {
        var (repo, baseId, headId) = EditedHeader(r =>
        {
            var attributes = Path.Combine(r.Root, "global-attributes");
            File.WriteAllText(attributes, "*.h -diff\n");
            r.Git("config", "core.attributesFile", attributes.Replace('\\', '/'));
        });
        using (repo)
        {
            Assert.Equal([EditedLine], HunksOf(repo, baseId, headId, "include/a.h"));
        }
    }

    [Fact]
    public void A_textconv_driver_that_would_make_both_sides_equal_does_not_hide_the_hunks()
    {
        var (repo, baseId, headId) = EditedHeader(r =>
        {
            r.Write(".gitattributes", "*.h diff=flatten\n");
            r.Git("config", "diff.flatten.textconv", "echo constant");
        });
        using (repo)
        {
            Assert.Equal([EditedLine], HunksOf(repo, baseId, headId, "include/a.h"));
        }
    }

    [Fact]
    public void A_user_diff_algorithm_and_colour_setting_does_not_change_the_hunks()
    {
        var (repo, baseId, headId) = EditedHeader(r =>
        {
            r.Git("config", "diff.algorithm", "patience");
            r.Git("config", "color.diff", "always");
            r.Git("config", "color.ui", "always");
        });
        using (repo)
        {
            Assert.Equal([EditedLine], HunksOf(repo, baseId, headId, "include/a.h"));
        }
    }

    // ---- the join ----

    [Fact]
    public void A_rename_with_an_edit_finds_its_hunks_through_the_blob_ids_of_the_rename_entry()
    {
        using var repo = new SyntheticRepo();
        repo.Write("include/shape.h", Numbered(10));
        var baseId = repo.Commit("base");
        repo.Delete("include/shape.h");
        repo.Write("include/geometry/shape.h", Numbered(10, i => i == 4 ? "long line4();" : null));
        var headId = repo.Commit("head");

        var (changes, entry) = Changes(repo, baseId, headId, "include/geometry/shape.h");

        Assert.Equal("include/shape.h", entry.OldPath);
        Assert.Equal([new Hunk(4, 1, 4, 1)], changes.HunksFor(entry));
    }

    [Fact]
    public void Two_paths_with_identical_old_and_new_content_share_one_file_hunks_and_both_find_it()
    {
        using var repo = new SyntheticRepo();
        repo.Write("a/one.h", Numbered(6));
        repo.Write("b/two.h", Numbered(6));
        var baseId = repo.Commit("base");
        repo.Write("a/one.h", Numbered(6, i => i == 2 ? "long line2();" : null));
        repo.Write("b/two.h", Numbered(6, i => i == 2 ? "long line2();" : null));
        var headId = repo.Commit("head");

        var changes = new GitObjectReader(repo.RepoDir).ListChanges(baseId, headId);

        Assert.Single(changes.Hunks);
        Assert.Equal(2, changes.Entries.Count);
        Assert.All(changes.Entries, e => Assert.Equal([new Hunk(2, 1, 2, 1)], changes.HunksFor(e)));
    }

    [Fact]
    public void A_change_that_is_not_in_the_hunk_output_finds_an_empty_list()
    {
        var changes = new ChangeSet([], [], [], false, [new FileHunks(Oid('a'), Oid('b'), [new Hunk(1, 1, 1, 1)])]);
        var other = new ChangeEntry("x.h", null, SideKind.Regular, SideKind.Regular, Oid('c'), Oid('d'), null);
        var added = new ChangeEntry("y.h", null, SideKind.Absent, SideKind.Regular, null, Oid('b'), null);

        Assert.Empty(changes.HunksFor(other));
        Assert.Empty(changes.HunksFor(added));
        Assert.Single(changes.HunksFor(new ChangeEntry("z.h", null, SideKind.Regular, SideKind.Regular, Oid('a'), Oid('b'), null)));
    }

    [Fact]
    public void A_type_change_is_printed_by_git_as_a_deletion_and_an_addition_so_its_hunks_are_keyed_by_one_id_each()
    {
        using var repo = new SyntheticRepo();
        repo.Write("f.h", "regular\n");
        var baseId = repo.Commit("base");
        var oldBlob = BlobIdOf(repo, "f.h");
        var target = repo.WriteBlob("elsewhere.h");
        repo.AddCacheInfo("120000", target, "f.h");
        var headId = repo.Commit("head");

        var (changes, entry) = Changes(repo, baseId, headId, "f.h");

        Assert.Equal((SideKind.Regular, SideKind.Symlink), (entry.BaseKind, entry.HeadKind));
        Assert.Equal([((string?)null, target), (oldBlob, (string?)null)], changes.Hunks.Select(f => (f.BaseOid, f.HeadOid)));
        Assert.Empty(changes.HunksFor(entry));
    }

    static string BlobIdOf(SyntheticRepo repo, string path) => repo.Git("rev-parse", "HEAD:" + path).Trim();
}
