using Vdiff.Core.Cli;
using Vdiff.Core.Output;
using Vdiff.Tests.Support;

namespace Vdiff.Tests.Git;

/// <summary>
/// Where the exported trees may live (D-05) and how <c>--keep-trees</c> keeps them (D-06). The tree directory
/// is judged with the same checks as <c>--out</c>: a location inside the analysed repository, inside a directory
/// named by VDIFF_PROTECTED_DIRS, or reached through a link into either is refused with a fixed message, and
/// nothing is created there. Every repository is synthetic (D-09).
/// </summary>
[Collection("sidecar")]
[Trait("Category", "Git")]
public class TreeLocationTests
{
    const string KeptPrefix = "vdiff: kept the exported trees in ";
    const string BaseSource = "class Alpha {\npublic:\n    int size() const;\n};\n";
    const string HeadSource = "class Alpha {\r\npublic:\r\n    long size() const;\r\n};\r\n";

    readonly SidecarFixture _sidecar;

    public TreeLocationTests(SidecarFixture sidecar) => _sidecar = sidecar;

    static (string BaseId, string HeadId) BuildHistory(SyntheticRepo repo)
    {
        repo.Write("include/a.h", BaseSource);
        var baseId = repo.Commit("base");
        // CRLF is stored as given: SyntheticRepo turns autocrlf off, and the kept file must hold these bytes.
        repo.Write("include/a.h", System.Text.Encoding.UTF8.GetBytes(HeadSource));
        var headId = repo.Commit("head");
        return (baseId, headId);
    }

    static int RunCli(SyntheticRepo repo, string baseId, string headId, CliHooks hooks, out string stdout, out string stderr, params string[] extra)
    {
        var args = new List<string> { "--repo", repo.RepoDir, "--base", baseId, "--head", headId, "--out", repo.OutDir };
        args.AddRange(extra);
        using var outWriter = new StringWriter();
        using var errWriter = new StringWriter();
        var exit = CliApp.Run(args, outWriter, errWriter, hooks);
        stdout = outWriter.ToString();
        stderr = errWriter.ToString();
        return exit;
    }

    static void AssertRefusedAndUntouched(SyntheticRepo repo, RepoSnapshot before, int exit, string stdout, string stderr)
    {
        Assert.Equal(1, exit);
        Assert.Equal("vdiff: " + CliApp.TreeRootRefusal + "\n", stderr);
        Assert.Equal("", stdout);
        Assert.Empty(Directory.GetFileSystemEntries(repo.OutDir));
        Assert.Empty(Directory.EnumerateFileSystemEntries(repo.RepoDir, TreeWorkspace.DirectoryPrefix + "*", SearchOption.AllDirectories));
        Assert.Equal(before, RepoSnapshot.Take(repo.Root, repo.OutDir));
    }

    static void DeleteTree(string path)
    {
        if (!Directory.Exists(path))
        {
            return;
        }

        foreach (var entry in Directory.EnumerateFileSystemEntries(path, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(entry, FileAttributes.Normal);
        }

        Directory.Delete(path, recursive: true);
    }

    // ---- refused locations ----

    [Fact]
    public void A_tree_parent_inside_the_work_tree_is_refused_and_nothing_is_created()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = BuildHistory(repo);
        var before = RepoSnapshot.Take(repo.Root, repo.OutDir);

        var exit = RunCli(repo, baseId, headId, new CliHooks(TreesParent: Path.Combine(repo.RepoDir, "scratch")), out var stdout, out var stderr);

        AssertRefusedAndUntouched(repo, before, exit, stdout, stderr);
        Assert.False(Directory.Exists(Path.Combine(repo.RepoDir, "scratch")));
    }

    [Fact]
    public void A_tree_parent_inside_the_git_directory_is_refused_and_nothing_is_created()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = BuildHistory(repo);
        var before = RepoSnapshot.Take(repo.Root, repo.OutDir);

        var exit = RunCli(repo, baseId, headId, new CliHooks(TreesParent: Path.Combine(repo.RepoDir, ".git", "vdiff")), out var stdout, out var stderr);

        AssertRefusedAndUntouched(repo, before, exit, stdout, stderr);
        Assert.False(Directory.Exists(Path.Combine(repo.RepoDir, ".git", "vdiff")));
    }

    [Fact]
    public void A_tree_parent_inside_a_protected_directory_is_refused_and_nothing_is_created()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = BuildHistory(repo);
        var protectedDir = Path.Combine(repo.Root, "protected");
        Directory.CreateDirectory(protectedDir);
        var before = RepoSnapshot.Take(repo.Root, repo.OutDir);
        var hooks = new CliHooks(
            TreesParent: Path.Combine(protectedDir, "below"),
            GetEnvironmentVariable: name => name == CliApp.ProtectedDirectoriesVariable ? protectedDir : null);

        var exit = RunCli(repo, baseId, headId, hooks, out var stdout, out var stderr);

        AssertRefusedAndUntouched(repo, before, exit, stdout, stderr);
        Assert.Empty(Directory.GetFileSystemEntries(protectedDir));
    }

    [Fact]
    public void A_tree_parent_reached_through_a_link_into_the_work_tree_is_refused_and_nothing_is_created()
    {
        using var repo = new SyntheticRepo();
        using var links = new LinkScratch();
        var (baseId, headId) = BuildHistory(repo);
        var alias = links.Link("alias", repo.RepoDir);
        var before = RepoSnapshot.Take(repo.Root, repo.OutDir);

        var exit = RunCli(repo, baseId, headId, new CliHooks(TreesParent: alias), out var stdout, out var stderr);

        AssertRefusedAndUntouched(repo, before, exit, stdout, stderr);
    }

    [Fact]
    public void A_tree_parent_reached_through_a_link_into_a_protected_directory_is_refused_and_nothing_is_created()
    {
        using var repo = new SyntheticRepo();
        using var links = new LinkScratch();
        var (baseId, headId) = BuildHistory(repo);
        var protectedDir = Path.Combine(repo.Root, "protected");
        Directory.CreateDirectory(protectedDir);
        var alias = links.Link("alias", protectedDir);
        var before = RepoSnapshot.Take(repo.Root, repo.OutDir);
        var hooks = new CliHooks(
            TreesParent: alias,
            GetEnvironmentVariable: name => name == CliApp.ProtectedDirectoriesVariable ? protectedDir : null);

        var exit = RunCli(repo, baseId, headId, hooks, out var stdout, out var stderr);

        AssertRefusedAndUntouched(repo, before, exit, stdout, stderr);
        Assert.Empty(Directory.GetFileSystemEntries(protectedDir));
    }

    // ---- --keep-trees ----

    [Fact]
    public void Keep_trees_on_a_successful_run_prints_the_path_on_stdout_and_keeps_both_trees()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = BuildHistory(repo);
        var sandbox = Path.Combine(repo.Root, "trees-parent");
        Directory.CreateDirectory(sandbox);
        string? kept = null;
        try
        {
            var exit = RunCli(repo, baseId, headId, new CliHooks(TreesParent: sandbox), out var stdout, out var stderr, "--keep-trees");

            Assert.Equal("", stderr);
            Assert.Equal(0, exit);
            var line = Assert.Single(stdout.Split('\n'), l => l.StartsWith(KeptPrefix, StringComparison.Ordinal));
            kept = line[KeptPrefix.Length..];
            var onlyEntry = Assert.Single(Directory.GetDirectories(sandbox));
            Assert.Equal(Path.GetFileName(onlyEntry), Path.GetFileName(kept));
            Assert.StartsWith(TreeWorkspace.DirectoryPrefix, Path.GetFileName(kept));
            Assert.Equal(BaseSource, File.ReadAllText(Path.Combine(onlyEntry, "base", "include", "a.h")));
            Assert.Equal(
                System.Text.Encoding.UTF8.GetBytes(HeadSource), File.ReadAllBytes(Path.Combine(onlyEntry, "head", "include", "a.h")));
        }
        finally
        {
            DeleteTree(sandbox);
        }
    }

    [Fact]
    public void Keep_trees_on_a_failed_run_keeps_the_trees_and_prints_the_same_line_while_a_run_without_the_flag_deletes_them()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = BuildHistory(repo);
        var sandbox = Path.Combine(repo.Root, "trees-parent");
        Directory.CreateDirectory(sandbox);
        var hooks = new CliHooks(TreesParent: sandbox, AfterPipeline: () => throw new InvalidOperationException("stop"));

        var keptExit = RunCli(repo, baseId, headId, hooks, out var keptOut, out var keptErr, "--keep-trees");

        Assert.Equal(1, keptExit);
        Assert.StartsWith("vdiff: ", keptErr);
        Assert.Contains(KeptPrefix, keptOut);
        var kept = Assert.Single(Directory.GetDirectories(sandbox));
        Assert.True(Directory.Exists(Path.Combine(kept, "base")));
        Assert.True(Directory.Exists(Path.Combine(kept, "head")));
        DeleteTree(kept);

        var plainExit = RunCli(repo, baseId, headId, hooks, out var plainOut, out _);

        Assert.Equal(1, plainExit);
        Assert.Equal("", plainOut);
        Assert.Empty(Directory.GetFileSystemEntries(sandbox));
    }
}
