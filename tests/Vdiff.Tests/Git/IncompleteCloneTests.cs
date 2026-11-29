using Vdiff.Core.Cli;
using Vdiff.Core.Git;
using Vdiff.Tests.Support;

namespace Vdiff.Tests.Git;

/// <summary>
/// Incomplete clones (D-09, D-10, T-03-17, T-03-18): a partial, damaged or shallow clone fails the run
/// with exit 1 and a message that names the fix, writes nothing, leaves no exported tree behind and
/// fetches nothing. Every clone is scripted from a synthetic repository through the 03-03 helpers (D-09).
/// </summary>
[Collection("sidecar")]
[Trait("Category", "Git")]
public class IncompleteCloneTests
{
    readonly SidecarFixture _sidecar;

    public IncompleteCloneTests(SidecarFixture sidecar) => _sidecar = sidecar;

    static (string BaseId, string HeadId) BuildHistory(SyntheticRepo repo)
    {
        repo.Write("include/a.h", "class Alpha {\npublic:\n    int size() const;\n};\n");
        repo.Write("notes.txt", "plain notes, out of scope\n");
        var baseId = repo.Commit("base");
        repo.Write("include/a.h", "class Alpha {\npublic:\n    long size() const;\n    void grow(int by);\n};\n");
        var headId = repo.Commit("head");
        return (baseId, headId);
    }

    static string NewSandbox(SyntheticRepo repo)
    {
        var sandbox = Path.Combine(repo.Root, "trees-parent");
        Directory.CreateDirectory(sandbox);
        return sandbox;
    }

    static int RunCli(string repoPath, SyntheticRepo repo, string baseId, string headId, string treesParent, out string stderr)
    {
        using var outWriter = new StringWriter();
        using var errWriter = new StringWriter();
        var args = new List<string> { "--repo", repoPath, "--base", baseId, "--head", headId, "--out", repo.OutDir };
        var exit = CliApp.Run(args, outWriter, errWriter, new CliHooks(TreesParent: treesParent));
        stderr = errWriter.ToString();
        return exit;
    }

    /// <summary>Every blob id in the trees of the given commits of the source repository.</summary>
    static List<string> BlobIds(SyntheticRepo repo, params string[] commits)
    {
        var ids = new List<string>();
        foreach (var commit in commits)
        {
            foreach (var line in repo.Git("ls-tree", "-r", commit).Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                // "<mode> blob <oid>TAB<path>"
                var oid = line.Split('\t')[0].Split(' ')[2];
                if (!ids.Contains(oid))
                {
                    ids.Add(oid);
                }
            }
        }

        return ids;
    }

    static List<string> Missing(SyntheticRepo repo, string clone, IEnumerable<string> ids) =>
        [.. ids.Where(id => !repo.HasObject(clone, id))];

    /// <summary>Exit 1 with <paramref name="message"/>, nothing under --out, no exported tree left, and the clone unchanged.</summary>
    static void AssertRefusedWith(SyntheticRepo repo, string clone, string baseId, string headId, string message)
    {
        var sandbox = NewSandbox(repo);
        var before = RepoSnapshot.Take(repo.Root, repo.OutDir, [clone]);

        var exit = RunCli(clone, repo, baseId, headId, sandbox, out var stderr);

        Assert.Equal(1, exit);
        Assert.Equal("vdiff: " + message + "\n", stderr);
        Assert.Empty(Directory.GetFileSystemEntries(repo.OutDir));
        Assert.Empty(Directory.GetFileSystemEntries(sandbox));
        Assert.Equal(before, RepoSnapshot.Take(repo.Root, repo.OutDir, [clone]));
    }

    [Fact]
    public void A_blob_none_partial_clone_fails_with_the_full_clone_message_and_fetches_nothing()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = BuildHistory(repo);
        var clone = repo.CloneBare("partial.git", filter: "blob:none");
        var blobs = BlobIds(repo, baseId, headId);
        var missingBefore = Missing(repo, clone, blobs);
        Assert.NotEmpty(missingBefore);

        AssertRefusedWith(repo, clone, baseId, headId, TreeExporter.IncompleteCloneMessage);

        // Nothing was fetched: every blob that was missing is still missing.
        Assert.Equal(missingBefore, Missing(repo, clone, blobs));
    }

    [Fact]
    public void A_tree_zero_partial_clone_with_missing_trees_fails_with_the_full_clone_message_and_fetches_nothing()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = BuildHistory(repo);
        var clone = repo.CloneBare("treeless.git", filter: "tree:0");
        var trees = new[] { baseId, headId }.Select(c => repo.Git("rev-parse", c + "^{tree}").Trim()).ToList();
        var missingBefore = Missing(repo, clone, trees);
        Assert.Equal(trees, missingBefore);

        AssertRefusedWith(repo, clone, baseId, headId, TreeExporter.IncompleteCloneMessage);

        // Nothing was fetched: the commits' trees are still absent.
        Assert.Equal(missingBefore, Missing(repo, clone, trees));
    }

    [Fact]
    public void A_missing_object_for_an_unchanged_out_of_scope_file_fails_the_run_too()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = BuildHistory(repo);
        var notes = repo.Git("rev-parse", headId + ":notes.txt").Trim();
        var loose = Path.Combine(repo.RepoDir, ".git", "objects", notes[..2], notes[2..]);
        Assert.True(File.Exists(loose), "the blob should be a loose object in a fresh synthetic repository");
        File.SetAttributes(loose, FileAttributes.Normal);
        File.Delete(loose);

        AssertRefusedWith(repo, repo.RepoDir, baseId, headId, TreeExporter.IncompleteCloneMessage);

        Assert.False(File.Exists(loose));
    }

    [Fact]
    public void A_shallow_clone_missing_the_base_commit_fails_with_the_message_that_names_the_fix()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = BuildHistory(repo);
        var clone = repo.CloneShallow("shallow", depth: 1, branch: "main");
        Assert.False(repo.HasObject(clone, baseId));

        AssertRefusedWith(repo, clone, baseId, headId, GitObjectReader.ShallowCloneMessage);

        Assert.False(repo.HasObject(clone, baseId));
    }

    [Fact]
    public void An_unknown_commit_id_in_a_full_repository_still_gives_the_does_not_name_a_commit_message()
    {
        using var repo = new SyntheticRepo();
        var (_, headId) = BuildHistory(repo);
        var sandbox = NewSandbox(repo);

        var exit = RunCli(repo.RepoDir, repo, "deadbeefdeadbeefdeadbeefdeadbeefdeadbeef", headId, sandbox, out var stderr);

        Assert.Equal(1, exit);
        Assert.Equal("vdiff: the commit id does not name a commit in this repository\n", stderr);
        Assert.DoesNotContain("shallow", stderr);
        Assert.Empty(Directory.GetFileSystemEntries(repo.OutDir));
    }
}
