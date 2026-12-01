using System.Text;
using Vdiff.Core;
using Vdiff.Core.Cli;
using Vdiff.Core.Git;
using Vdiff.Core.Process;
using Vdiff.Core.Scope;
using Vdiff.Tests.Support;

namespace Vdiff.Tests;

public class GitObjectReaderTests
{
    static readonly string Zero40 = new('0', 40);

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

    static string BlobId(SyntheticRepo repo, string path) => repo.Git("rev-parse", "HEAD:" + path).Trim();

    static string SamePath(string path) => FinalPath.Resolve(path).TrimEnd('\\', '/');

    // ---- ResolveCommit ----

    [Fact]
    public void ResolveCommit_accepts_seven_to_sixty_four_hex_characters_in_either_case()
    {
        using var repo = new SyntheticRepo();
        repo.Write("a.h", "x\n");
        var id = repo.Commit("one");
        var reader = new GitObjectReader(repo.RepoDir);

        Assert.Equal(id, reader.ResolveCommit(id));
        Assert.Equal(id, reader.ResolveCommit(id[..7]));
        Assert.Equal(id, reader.ResolveCommit(id[..12].ToUpperInvariant()));
    }

    [Theory]
    [InlineData("HEAD")]
    [InlineData("main")]
    [InlineData("--output=x")]
    [InlineData("abcdef")]
    [InlineData(" abcdef1")]
    [InlineData("abcdef1 ")]
    [InlineData("abcdef1\n")]
    [InlineData("abcdefg")]
    [InlineData("")]
    public void ResolveCommit_rejects_anything_but_hex_before_any_process_starts(string input)
    {
        Assert.Throws<VdiffException>(() => GitObjectReader.ValidateCommitInput(input));
    }

    [Fact]
    public void ResolveCommit_rejects_sixty_five_characters_and_accepts_sixty_four()
    {
        GitObjectReader.ValidateCommitInput(new string('a', 64));
        Assert.Throws<VdiffException>(() => GitObjectReader.ValidateCommitInput(new string('a', 65)));
    }

    [Fact]
    public void ResolveCommit_rejects_a_valid_looking_unknown_id_after_rev_parse()
    {
        using var repo = new SyntheticRepo();
        repo.Write("a.h", "x\n");
        repo.Commit("one");
        var reader = new GitObjectReader(repo.RepoDir);

        Assert.Throws<VdiffException>(() => reader.ResolveCommit("deadbeefdeadbeef"));
    }

    [Fact]
    public void ResolveCommit_refuses_an_abbreviation_shadowed_by_a_branch_name()
    {
        using var repo = new SyntheticRepo();
        repo.Write("a.h", "x\n");
        var first = repo.Commit("one");
        repo.Write("b.h", "y\n");
        var second = repo.Commit("two");
        // A branch named like the 7-character abbreviation of the first commit, pointing elsewhere.
        repo.Git("branch", first[..7], second);
        var reader = new GitObjectReader(repo.RepoDir);

        var e = Assert.Throws<VdiffException>(() => reader.ResolveCommit(first[..7]));

        Assert.Contains("shadow", e.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(first, reader.ResolveCommit(first));
    }

    // ---- TryResolveCommit: only rev-parse exit 1 is "no such commit" (review WR-06, T-03-30) ----

    const string AbsentCommit = Vdiff.Tests.Ado.PrAnalysisTests.AbsentCommit;

    [Fact]
    public void TryResolveCommit_returns_null_only_when_git_finds_no_commit()
    {
        using var repo = new SyntheticRepo();
        repo.Write("a.h", "x\n");
        var id = repo.Commit("one");
        Assert.False(repo.HasObject(repo.RepoDir, AbsentCommit));
        var reader = new GitObjectReader(repo.RepoDir);

        // rev-parse --verify --quiet exits 1 for each of these: an absent id, an absent abbreviation, a blob id peeled to a commit.
        Assert.Null(reader.TryResolveCommit(AbsentCommit));
        Assert.Null(reader.TryResolveCommit("deadbeefdeadbeef"));
        Assert.Null(reader.TryResolveCommit(BlobId(repo, "a.h")));

        var error = Assert.Throws<VdiffException>(() => reader.ResolveCommit(AbsentCommit));
        Assert.Equal("the commit id does not name a commit in this repository", error.Message);
        Assert.Equal(id, reader.TryResolveCommit(id));
    }

    [Fact]
    public void TryResolveCommit_and_ResolveCommit_throw_gits_message_for_a_corrupt_commit_object()
    {
        using var repo = new SyntheticRepo();
        repo.Write("a.h", "x\n");
        var head = repo.Commit("one");
        var tree = repo.Git("rev-parse", head + "^{tree}").Trim();
        var broken = repo.CommitTree(tree, "a commit git cannot read", head);
        repo.CorruptLooseObject(broken);
        var reader = new GitObjectReader(repo.RepoDir);

        foreach (var error in new[]
        {
            Assert.Throws<VdiffException>(() => reader.TryResolveCommit(broken)),
            Assert.Throws<VdiffException>(() => reader.TryResolveCommit(broken[..7])),
            Assert.Throws<VdiffException>(() => reader.ResolveCommit(broken)),
        })
        {
            Assert.StartsWith("git rev-parse failed (exit 128)", error.Message);
            Assert.Contains("fatal:", error.Message);
        }

        var resolve = Assert.Throws<VdiffException>(() => reader.ResolveCommit(broken));
        Assert.NotEqual("the commit id does not name a commit in this repository", resolve.Message);
        Assert.NotEqual(GitObjectReader.ShallowCloneMessage, resolve.Message);
    }

    [Fact]
    public void TryResolveCommit_throws_gits_message_in_a_directory_that_is_not_a_repository()
    {
        using var repo = new SyntheticRepo();
        var directory = Path.Combine(repo.Root, "not-a-repository");
        Directory.CreateDirectory(directory);
        // A .git file stops git's upward search, so the result does not depend on the directories above Root.
        var missing = Path.Combine(repo.Root, "no-such-git-directory");
        Assert.False(Directory.Exists(missing));
        File.WriteAllText(Path.Combine(directory, ".git"), "gitdir: " + missing + "\n");
        var reader = new GitObjectReader(directory);

        var error = Assert.Throws<VdiffException>(() => reader.TryResolveCommit(AbsentCommit));

        Assert.StartsWith("git rev-parse failed (exit 128)", error.Message);
    }

    // ---- shallow clones and the incomplete-clone messages (D-09, D-10) ----

    [Fact]
    public void IsShallow_is_false_for_a_normal_repository_and_true_for_a_depth_one_clone()
    {
        using var repo = new SyntheticRepo();
        repo.Write("a.h", "x\n");
        repo.Commit("one");
        repo.Write("b.h", "y\n");
        repo.Commit("two");
        var shallow = repo.CloneShallow("shallow", depth: 1, branch: "main");

        Assert.False(new GitObjectReader(repo.RepoDir).IsShallow());
        Assert.True(new GitObjectReader(shallow).IsShallow());
    }

    [Theory]
    [InlineData(TreeExporter.IncompleteCloneMessage)]
    [InlineData(GitObjectReader.ShallowCloneMessage)]
    public void The_incomplete_clone_messages_name_the_fix_and_stay_short_and_fixed(string message)
    {
        Assert.Contains("never fetch", message);
        Assert.Contains("fetchDepth: 0", message);
        Assert.DoesNotContain("{", message);
        Assert.True(message.Length < 200, $"the message is {message.Length} characters");
    }

    // ---- git version gate ----

    [Fact]
    public void GitVersion_parses_a_windows_version_line()
    {
        var version = GitVersion.Parse("git version 2.55.0.windows.3");

        Assert.Equal(new GitVersion(2, 55, 0), version);
    }

    [Fact]
    public void GitVersion_minimum_is_2_45_and_older_git_is_refused_with_the_reason()
    {
        var e = Assert.Throws<VdiffException>(() => GitVersion.EnsureMinimum(new GitVersion(2, 44, 9)));

        Assert.Contains("2.45", e.Message);
        Assert.Contains("lazy", e.Message, StringComparison.OrdinalIgnoreCase);
        GitVersion.EnsureMinimum(new GitVersion(2, 45, 0));
        GitVersion.EnsureMinimum(new GitVersion(3, 0, 0));
    }

    [Fact]
    public void GitVersion_rejects_text_it_cannot_parse()
    {
        Assert.Throws<VdiffException>(() => GitVersion.Parse("not git"));
    }

    // ---- argument builders ----

    public static TheoryData<string> BuilderNames() => new() { "version", "resolve", "diff-tree", "ls-tree", "batch" };

    [Theory]
    [MemberData(nameof(BuilderNames))]
    public void Every_argument_list_starts_with_the_shared_read_only_prefix(string builder)
    {
        var id = new string('a', 40);
        IReadOnlyList<string> args = builder switch
        {
            "version" => GitObjectReader.VersionArguments(),
            "resolve" => GitObjectReader.ResolveCommitArguments("repo", id),
            "diff-tree" => GitObjectReader.DiffTreeArguments("repo", id, id, GitObjectReader.DefaultRenameLimit),
            "ls-tree" => TreeExporter.ListTreeArguments("repo", id),
            _ => GitObjectReader.CatFileBatchArguments("repo"),
        };

        Assert.Equal(GitCommand.Prefix, args.Take(GitCommand.Prefix.Count).ToArray());
    }

    [Fact]
    public void The_resolve_and_diff_arguments_are_hardened()
    {
        var id = new string('a', 40);

        var resolve = GitObjectReader.ResolveCommitArguments("repo", id);
        Assert.Contains("--end-of-options", resolve);
        Assert.Equal(id + "^{commit}", resolve[^1]);
        Assert.True(resolve.ToList().IndexOf("--end-of-options") < resolve.ToList().IndexOf(id + "^{commit}"));

        var diff = GitObjectReader.DiffTreeArguments("repo", id, id, GitObjectReader.DefaultRenameLimit);
        Assert.Contains("diff-tree", diff);
        Assert.Contains("--raw", diff);
        Assert.Contains("-z", diff);
        Assert.Contains("-M50%", diff);
        Assert.Contains("-l1000", diff);
        Assert.DoesNotContain("--no-renames", diff);
        Assert.Contains("--no-abbrev", diff);
        Assert.DoesNotContain("-w", diff); // -w would drop whitespace-only changes from the raw list
    }

    [Fact]
    public void The_diff_arguments_carry_the_rename_limit_and_refuse_one_out_of_range()
    {
        var id = new string('a', 40);

        Assert.Contains("-l7", GitObjectReader.DiffTreeArguments("repo", id, id, 7));
        Assert.Contains("-l100000", GitObjectReader.DiffTreeArguments("repo", id, id, 100_000));
        Assert.Throws<VdiffException>(() => GitObjectReader.DiffTreeArguments("repo", id, id, 0));
        Assert.Throws<VdiffException>(() => GitObjectReader.DiffTreeArguments("repo", id, id, 100_001));
    }

    [Fact]
    public void The_diff_arguments_refuse_anything_but_a_full_hex_id()
    {
        const int limit = GitObjectReader.DefaultRenameLimit;
        Assert.Throws<VdiffException>(() => GitObjectReader.DiffTreeArguments("repo", "HEAD", new string('a', 40), limit));
        Assert.Throws<VdiffException>(() => GitObjectReader.DiffTreeArguments("repo", new string('a', 40), "--output=x", limit));
    }

    // ---- ListChanges / ParseDiffTree ----

    [Fact]
    public void ListChanges_returns_added_modified_and_deleted_files_sorted_by_ordinal_path()
    {
        using var repo = new SyntheticRepo();
        repo.Write("b.h", "b1\n");
        repo.Write("a.h", "a1\n");
        repo.Write("Z.h", "z1\n");
        repo.Write("gone.cpp", "g\n");
        repo.Write("same.h", "s\n");
        var baseId = repo.Commit("base");
        var oldB = BlobId(repo, "b.h");
        var oldGone = BlobId(repo, "gone.cpp");
        repo.Write("b.h", "b2\n");
        repo.Write("new.h", "n\n");
        repo.Delete("gone.cpp");
        var headId = repo.Commit("head");
        var reader = new GitObjectReader(repo.RepoDir);

        var changes = reader.ListChanges(baseId, headId);

        Assert.Equal(["b.h", "gone.cpp", "new.h"], changes.Entries.Select(f => f.Path));
        var b = changes.Entries[0];
        Assert.Equal(oldB, b.BaseOid);
        Assert.Equal(BlobId(repo, "b.h"), b.HeadOid);
        Assert.Equal((SideKind.Regular, SideKind.Regular), (b.BaseKind, b.HeadKind));
        var gone = changes.Entries[1];
        Assert.Equal(oldGone, gone.BaseOid);
        Assert.Null(gone.HeadOid);
        Assert.Equal((SideKind.Regular, SideKind.Absent), (gone.BaseKind, gone.HeadKind));
        var added = changes.Entries[2];
        Assert.Null(added.BaseOid);
        Assert.Equal(BlobId(repo, "new.h"), added.HeadOid);
        Assert.Equal((SideKind.Absent, SideKind.Regular), (added.BaseKind, added.HeadKind));
        Assert.Empty(changes.Unmodelled);
        Assert.Empty(changes.Renames);
        Assert.False(changes.RenameLimitHit);
    }

    [Fact]
    public void ListChanges_orders_upper_case_before_lower_case_by_ordinal_comparison()
    {
        using var repo = new SyntheticRepo();
        repo.Write("keep.h", "k\n");
        var baseId = repo.Commit("base");
        repo.Write("a.h", "a\n");
        repo.Write("B.h", "b\n");
        repo.Write("sub/c.h", "c\n");
        repo.Write("Z.h", "z\n");
        var headId = repo.Commit("head");
        var reader = new GitObjectReader(repo.RepoDir);

        var paths = reader.ListChanges(baseId, headId).Entries.Select(f => f.Path).ToArray();

        Assert.Equal(["B.h", "Z.h", "a.h", "sub/c.h"], paths);
    }

    [Fact]
    public void ListChanges_judges_each_side_by_its_own_mode()
    {
        using var repo = new SyntheticRepo();
        repo.Write("f.h", "regular\n");
        var baseId = repo.Commit("base");
        var oldBlob = BlobId(repo, "f.h");
        var linkTarget = repo.WriteBlob("f.h.real");
        repo.AddCacheInfo("120000", linkTarget, "f.h"); // regular file turned into a symlink
        var headId = repo.Commit("head");
        var reader = new GitObjectReader(repo.RepoDir);

        var changes = reader.ListChanges(baseId, headId);

        var file = Assert.Single(changes.Entries);
        Assert.Equal("f.h", file.Path);
        Assert.Equal(oldBlob, file.BaseOid);
        Assert.Equal(linkTarget, file.HeadOid);
        Assert.Equal((SideKind.Regular, SideKind.Symlink), (file.BaseKind, file.HeadKind));
    }

    [Fact]
    public void ListChanges_keeps_mode_only_changes_gitlinks_and_symlinks_with_their_kinds()
    {
        using var repo = new SyntheticRepo();
        repo.Write("run.h", "same\n");
        var baseId = repo.Commit("base");
        repo.Git("update-index", "--chmod=+x", "run.h"); // mode-only change
        var blob = repo.WriteBlob("target");
        repo.AddCacheInfo("120000", blob, "link.h");
        repo.AddCacheInfo("160000", "0123456789abcdef0123456789abcdef01234567", "module");
        var headId = repo.Commit("head");
        var reader = new GitObjectReader(repo.RepoDir);

        var changes = reader.ListChanges(baseId, headId);

        Assert.Equal(["link.h", "module", "run.h"], changes.Entries.Select(e => e.Path));
        Assert.Equal((SideKind.Absent, SideKind.Symlink), (changes.Entries[0].BaseKind, changes.Entries[0].HeadKind));
        Assert.Equal((SideKind.Absent, SideKind.Submodule), (changes.Entries[1].BaseKind, changes.Entries[1].HeadKind));
        var modeOnly = changes.Entries[2];
        Assert.Equal((SideKind.Regular, SideKind.Regular), (modeOnly.BaseKind, modeOnly.HeadKind));
        Assert.Equal(modeOnly.BaseOid, modeOnly.HeadOid);
        Assert.Empty(changes.Unmodelled);
    }

    [Fact]
    public void ListChanges_of_identical_commits_is_empty()
    {
        using var repo = new SyntheticRepo();
        repo.Write("a.h", "a\n");
        var id = repo.Commit("one");
        var reader = new GitObjectReader(repo.RepoDir);

        Assert.Empty(reader.ListChanges(id, id).Entries);
    }

    [Fact]
    public void ParseDiffTree_reads_each_record_kind_and_never_keeps_a_zero_id()
    {
        var a = new string('a', 40);
        var b = new string('b', 40);
        var raw = Raw(
            $":000000 100644 {Zero40} {a} A\0new.h\0",
            $":100644 100755 {a} {b} M\0mod.h\0",
            $":100644 000000 {a} {Zero40} D\0del.h\0",
            $":100644 120000 {a} {b} T\0type.h\0");

        var changes = GitObjectReader.ParseDiffTree(raw);

        Assert.Equal(["del.h", "mod.h", "new.h", "type.h"], changes.Entries.Select(f => f.Path));
        Assert.Equal((a, (string?)null), (changes.Entries[0].BaseOid!, changes.Entries[0].HeadOid));
        Assert.Equal((a, b), (changes.Entries[1].BaseOid!, changes.Entries[1].HeadOid!));
        Assert.Equal(((string?)null, a), (changes.Entries[2].BaseOid, changes.Entries[2].HeadOid));
        Assert.Equal((a, b), (changes.Entries[3].BaseOid!, changes.Entries[3].HeadOid!));
        Assert.Equal((SideKind.Regular, SideKind.Symlink), (changes.Entries[3].BaseKind, changes.Entries[3].HeadKind));
        Assert.DoesNotContain(changes.Entries, f => f.BaseOid == Zero40 || f.HeadOid == Zero40);
    }

    [Fact]
    public void ParseDiffTree_reads_a_rename_record_with_its_score_and_both_paths()
    {
        var a = new string('a', 40);
        var b = new string('b', 40);
        var raw = Raw($":100644 100644 {a} {b} R084\0old/name.h\0new/name.h\0");

        var changes = GitObjectReader.ParseDiffTree(raw);

        var entry = Assert.Single(changes.Entries);
        Assert.Equal(new ChangeEntry("new/name.h", "old/name.h", SideKind.Regular, SideKind.Regular, a, b, 84), entry);
        Assert.Equal("old/name.h", entry.BasePath);
        Assert.Equal([new RenamePair("old/name.h", "new/name.h", 84)], changes.Renames);
    }

    [Theory]
    [InlineData("100664")]
    [InlineData("040000")]
    public void ParseDiffTree_rejects_a_mode_it_does_not_know(string mode)
    {
        var a = new string('a', 40);
        var b = new string('b', 40);

        Assert.Throws<VdiffException>(() => GitObjectReader.ParseDiffTree(Raw($":100644 {mode} {a} {b} M\0x.h\0")));
    }

    [Theory]
    [InlineData("C100")]
    [InlineData("R101")]
    [InlineData("R10")]
    [InlineData("U")]
    [InlineData("X")]
    public void ParseDiffTree_rejects_a_status_it_does_not_know(string status)
    {
        var a = new string('a', 40);
        var b = new string('b', 40);

        Assert.Throws<VdiffException>(() => GitObjectReader.ParseDiffTree(Raw($":100644 100644 {a} {b} {status}\0x.h\0y.h\0")));
    }

    [Fact]
    public void ParseDiffTree_reports_a_path_that_is_not_valid_utf8_as_unmodelled()
    {
        var a = new string('a', 40);
        var b = new string('b', 40);
        var raw = Raw(
            $":100644 100644 {a} {b} M\0",
            new byte[] { (byte)'x', 0xFF, 0xFE, (byte)'.', (byte)'h' },
            (byte)0,
            $":100644 100644 {a} {b} M\0ok.h\0");

        var changes = GitObjectReader.ParseDiffTree(raw);

        Assert.Equal(["ok.h"], changes.Entries.Select(f => f.Path));
        var skipped = Assert.Single(changes.Unmodelled);
        Assert.Equal("non-utf8-path", skipped.Reason);
    }

    [Fact]
    public void ParseDiffTree_rejects_a_truncated_record()
    {
        Assert.Throws<VdiffException>(() => GitObjectReader.ParseDiffTree(Raw($":100644 100644 {new string('a', 40)} ")));
    }

    // ---- ToplevelOrGitDir ----

    [Fact]
    public void ToplevelOrGitDir_is_the_absolute_work_tree_root_for_a_repository_and_a_subdirectory()
    {
        using var repo = new SyntheticRepo();
        repo.Write("sub/dir/a.h", "a\n");
        repo.Commit("one");

        var fromRoot = new GitObjectReader(repo.RepoDir).ToplevelOrGitDir();
        var fromSub = new GitObjectReader(Path.Combine(repo.RepoDir, "sub", "dir")).ToplevelOrGitDir();

        Assert.True(Path.IsPathRooted(fromRoot));
        Assert.Equal(SamePath(repo.RepoDir), SamePath(fromRoot), ignoreCase: OperatingSystem.IsWindows());
        Assert.Equal(fromRoot, fromSub);
    }

    [Fact]
    public void ToplevelOrGitDir_from_a_linked_worktree_is_that_worktree_and_the_common_dir_is_the_main_git_dir()
    {
        using var repo = new SyntheticRepo();
        repo.Write("a.h", "a\n");
        repo.Commit("one");
        var linked = Path.Combine(repo.Root, "linked");
        repo.Git("worktree", "add", "-q", linked, "-b", "linked");

        var location = new GitObjectReader(linked).Locate();

        Assert.Equal(SamePath(linked), SamePath(location.Root), ignoreCase: OperatingSystem.IsWindows());
        Assert.Equal(SamePath(Path.Combine(repo.RepoDir, ".git")), SamePath(location.CommonDir), ignoreCase: OperatingSystem.IsWindows());
        Assert.NotEqual(SamePath(location.GitDir), SamePath(location.CommonDir));
        Assert.False(location.IsBare);
    }

    [Fact]
    public void ToplevelOrGitDir_for_a_bare_repository_is_the_git_directory()
    {
        using var repo = new SyntheticRepo();
        repo.Write("a.h", "a\n");
        repo.Commit("one");
        var bare = Path.Combine(repo.Root, "bare.git");
        repo.Git("clone", "-q", "--bare", repo.RepoDir, bare);

        var reader = new GitObjectReader(bare);

        Assert.Equal(SamePath(bare), SamePath(reader.ToplevelOrGitDir()), ignoreCase: OperatingSystem.IsWindows());
        Assert.True(reader.Locate().IsBare);
    }

    // ---- ScopeFilter ----

    [Theory]
    [InlineData("a.h", true)]
    [InlineData("dir/a.hpp", true)]
    [InlineData("a.hh", true)]
    [InlineData("a.hxx", true)]
    [InlineData("a.cpp", true)]
    [InlineData("a.cc", true)]
    [InlineData("a.cxx", true)]
    [InlineData("DIR/A.HPP", true)]
    [InlineData("a.Cpp", true)]
    [InlineData("a.c", false)]
    [InlineData("a.cs", false)]
    [InlineData("a.txt", false)]
    [InlineData("Makefile", false)]
    [InlineData("dir.h/readme", false)]
    public void ScopeFilter_without_globs_takes_every_cpp_extension_case_insensitively(string path, bool expected)
    {
        Assert.Equal(expected, new ScopeFilter().IsInScope(path));
    }

    [Fact]
    public void ScopeFilter_with_globs_needs_a_match_and_matches_case_sensitively()
    {
        var filter = new ScopeFilter(["include/a/**", "src/*.cpp"]);

        Assert.True(filter.IsInScope("include/a/x.h"));
        Assert.True(filter.IsInScope("include/a/deep/er/x.hpp"));
        Assert.True(filter.IsInScope("src/main.cpp"));
        Assert.False(filter.IsInScope("Include/A/x.h"));
        Assert.False(filter.IsInScope("include/b/x.h"));
        Assert.False(filter.IsInScope("include/a/x.txt"), "extension is still required");
        Assert.False(filter.IsInScope("src/deep/main.cpp"));
    }

    [Fact]
    public void ScopeFilter_with_an_empty_glob_list_behaves_like_no_globs()
    {
        Assert.True(new ScopeFilter([]).IsInScope("anywhere/x.h"));
    }
}
