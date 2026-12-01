using System.Text.RegularExpressions;
using Vdiff.Core;
using Vdiff.Core.Process;

// The namespace is not Vdiff.Tests.Process: that name would shadow System.Diagnostics.Process
// for every other test class under Vdiff.Tests.
namespace Vdiff.Tests.ChildProcesses;

/// <summary>
/// Every git child is started by an absolute path taken from the fully qualified entries of PATH,
/// never by the bare name and never from the current directory, which in a pull-request build is
/// the pull request's checkout (review WR-05; D-01, D-02, T-03-36). No test here changes the
/// process's current directory or its PATH: other classes run in parallel and share both, so every
/// resolver fact injects PATH, the current directory and the file probe.
/// </summary>
[Trait("Category", "Git")]
public class GitExecutableTests
{
    static readonly string FileName = OperatingSystem.IsWindows() ? "git.exe" : "git";

    static readonly StringComparison NameComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    static readonly string Scratch = Path.Combine(Path.GetTempPath(), "vdiff-git-executable-tests");

    static string Dir(string name) => Path.Combine(Scratch, name);

    static string Candidate(string directory) => Path.Join(directory, FileName);

    static string PathOf(params string[] entries) => string.Join(Path.PathSeparator, entries);

    [Fact]
    public void Executable_is_fully_qualified_exists_and_is_named_git()
    {
        var executable = GitCommand.Executable;

        Assert.True(Path.IsPathFullyQualified(executable), executable);
        Assert.True(File.Exists(executable), executable);
        Assert.True(string.Equals(FileName, Path.GetFileName(executable), NameComparison), executable);
    }

    [Fact]
    public void FindExecutable_skips_empty_dot_and_relative_entries_and_never_probes_a_relative_path()
    {
        var a = Dir("a");
        var b = Dir("b");
        var path = PathOf("", ".", Path.Combine("tools", "bin"), a, b);
        var asked = new List<string>();

        var found = GitCommand.FindExecutable(path, Dir("cwd"), probed =>
        {
            asked.Add(probed);
            return true;
        });

        Assert.Equal(Candidate(a), found);
        Assert.NotEmpty(asked);
        Assert.All(asked, probed => Assert.True(Path.IsPathFullyQualified(probed), probed));
    }

    [Fact]
    public void FindExecutable_returns_the_candidate_of_the_directory_the_probe_accepts()
    {
        var a = Dir("a");
        var b = Dir("b");

        var found = GitCommand.FindExecutable(PathOf(a, b), Dir("cwd"), probed => probed == Candidate(b));

        Assert.Equal(Candidate(b), found);
    }

    [Fact]
    public void FindExecutable_skips_an_entry_equal_to_the_current_directory()
    {
        var cwd = Dir("cwd");
        var b = Dir("b");

        // The entry carries a trailing separator, so the comparison has to ignore it.
        var found = GitCommand.FindExecutable(
            PathOf(cwd + Path.DirectorySeparatorChar, b), cwd, _ => true);

        Assert.Equal(Candidate(b), found);
    }

    [Fact]
    public void FindExecutable_unquotes_an_entry_on_Windows_and_skips_it_elsewhere()
    {
        var a = Dir("a");
        var quoted = "\"" + a + "\"";

        var found = GitCommand.FindExecutable(quoted, Dir("cwd"), _ => true);

        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(Candidate(a), found);
        }
        else
        {
            Assert.Null(found);
        }
    }

    [Fact]
    public void FindExecutable_gives_null_for_no_path_an_empty_path_and_a_probe_that_finds_nothing()
    {
        Assert.Null(GitCommand.FindExecutable(null, Dir("cwd"), _ => true));
        Assert.Null(GitCommand.FindExecutable("", Dir("cwd"), _ => true));
        Assert.Null(GitCommand.FindExecutable(PathOf(Dir("a"), Dir("b")), Dir("cwd"), _ => false));
    }

    [Fact]
    public void IsExecutableFile_rejects_directories_and_missing_paths_and_checks_the_execute_bit_off_Windows()
    {
        var root = Path.Combine(Scratch, "probe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var directoryNamedLikeGit = Path.Combine(root, FileName);
            Directory.CreateDirectory(directoryNamedLikeGit);
            Assert.False(GitCommand.IsExecutableFile(directoryNamedLikeGit));
            Assert.False(GitCommand.IsExecutableFile(Path.Combine(root, "missing")));

            var file = Path.Combine(root, "tool");
            File.WriteAllText(file, "x");
            if (OperatingSystem.IsWindows())
            {
                Assert.True(GitCommand.IsExecutableFile(file));
            }
            else
            {
                File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                Assert.False(GitCommand.IsExecutableFile(file));

                File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                Assert.True(GitCommand.IsExecutableFile(file));
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void A_time_limit_names_the_program_git_and_not_its_install_path()
    {
        // The alias runs through sh, which starts sleep, as in SupportTests.
        var limits = new ProcessLimits(TimeSpan.FromSeconds(1), 1024 * 1024, 64 * 1024);

        var e = Assert.Throws<VdiffException>(() => BoundedProcess.Run(
            GitCommand.Executable, ["-c", "alias.slow=!sleep 60", "slow"], limits, displayName: "git"));

        Assert.StartsWith("'git' exceeded the time limit", e.Message);
        Assert.DoesNotContain(GitCommand.Executable, e.Message);
    }

    // The program argument of the bounded runner: an opening parenthesis, any white space or line
    // breaks, then a string literal that begins with git.
    static readonly Regex BareGitCall = new(@"BoundedProcess\s*\.\s*Run\s*\(\s*""git", RegexOptions.CultureInvariant);

    [Fact]
    public void No_source_file_starts_the_bounded_runner_on_a_literal_git_and_the_git_readers_do_not_call_it()
    {
        // The guard must be able to match: a two-line call written the way TreeExporter wrote it.
        var sample = "var batch = BoundedProcess.Run(\n            \"git\", Arguments(), limits, input, env);";
        Assert.Matches(BareGitCall, sample);
        Assert.Matches(BareGitCall, sample.Replace("\n", "\r\n"));

        var source = Path.Combine(RepositoryRoot(), "src");
        var files = Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories)
            .Where(file => !IsBuildOutput(file))
            .ToList();
        Assert.NotEmpty(files);

        var offenders = files.Where(file => BareGitCall.IsMatch(File.ReadAllText(file))).ToList();
        Assert.Empty(offenders);

        foreach (var name in new[] { "GitObjectReader.cs", "TreeExporter.cs" })
        {
            var file = files.Single(f => Path.GetFileName(f) == name);
            Assert.DoesNotContain("BoundedProcess.Run(", File.ReadAllText(file));
        }
    }

    static bool IsBuildOutput(string file)
    {
        var parts = file.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return parts.Contains("obj") || parts.Contains("bin");
    }

    static string RepositoryRoot()
    {
        for (var dir = Path.GetFullPath(AppContext.BaseDirectory); dir is not null; dir = Path.GetDirectoryName(dir))
        {
            if (File.Exists(Path.Combine(dir, "vdiff.sln")))
            {
                return dir;
            }
        }

        throw new InvalidOperationException("vdiff.sln was not found above the test assembly");
    }
}
