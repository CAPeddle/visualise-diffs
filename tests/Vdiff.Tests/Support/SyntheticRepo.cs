using System.Text;
using Vdiff.Core.Process;

namespace Vdiff.Tests.Support;

/// <summary>
/// A synthetic git sandbox in a temp directory (D-09: every test repository is built by
/// script, never cloned, and carries only generic content). Layout: <c>Root/repo</c> is the
/// work tree, <c>Root/out</c> is where a run may write. Git configuration is isolated from
/// the machine, so results do not depend on whoever runs the tests; this isolation belongs
/// here and never in production code.
/// </summary>
public sealed class SyntheticRepo : IDisposable
{
    static readonly DateTimeOffset FirstCommitTime = new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);

    readonly Dictionary<string, string?> _env;
    int _commitCount;

    public string Root { get; }
    public string RepoDir { get; }
    public string OutDir { get; }

    public SyntheticRepo()
    {
        Root = Path.Combine(Path.GetTempPath(), "vdiff-" + Guid.NewGuid().ToString("N"));
        RepoDir = Path.Combine(Root, "repo");
        OutDir = Path.Combine(Root, "out");
        Directory.CreateDirectory(RepoDir);
        Directory.CreateDirectory(OutDir);

        // An empty file, because /dev/null is not valid from .NET on Windows.
        var emptyConfig = Path.Combine(Root, "empty.gitconfig");
        File.WriteAllBytes(emptyConfig, []);

        _env = GitCommand.BuildEnvironment();
        _env["GIT_CONFIG_NOSYSTEM"] = "1";
        _env["GIT_CONFIG_GLOBAL"] = emptyConfig;
        _env["GIT_AUTHOR_NAME"] = "Synthetic Author";
        _env["GIT_AUTHOR_EMAIL"] = "author@example.invalid";
        _env["GIT_COMMITTER_NAME"] = "Synthetic Committer";
        _env["GIT_COMMITTER_EMAIL"] = "committer@example.invalid";
        _env["GIT_MERGE_AUTOEDIT"] = "no";

        Git("init", "-q", "-b", "main");
        Git("config", "core.autocrlf", "false");
        Git("config", "core.longpaths", "true");
    }

    /// <summary>Runs git in the work tree and returns stdout; a non-zero exit throws.</summary>
    public string Git(params string[] args) => GitIn(RepoDir, args);

    /// <summary>Runs git in another directory (a clone, say) with the same environment; a non-zero exit throws.</summary>
    public string GitIn(string directory, params string[] args) =>
        Checked(RunGit(directory, args, null), string.Join(' ', args));

    static string Checked(ProcessResult result, string what)
    {
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"git {what} exited {result.ExitCode}: {result.StderrTail}");
        }

        return result.StdoutText;
    }

    ProcessResult RunGit(string dir, IReadOnlyList<string> args, byte[]? stdin)
    {
        var full = new List<string>(GitCommand.Prefix) { "-C", dir };
        full.AddRange(args);
        var limits = new ProcessLimits(TimeSpan.FromSeconds(120), 256L * 1024 * 1024, 1024 * 1024);
        return BoundedProcess.Run("git", full, limits, stdin, _env);
    }

    /// <summary>Moves the synthetic clock one minute on, so every commit gets its own timestamp (distinct merge bases and ids).</summary>
    void AdvanceClock()
    {
        _commitCount++;
        var when = FirstCommitTime.AddMinutes(_commitCount).ToString("yyyy-MM-ddTHH:mm:sszzz");
        _env["GIT_AUTHOR_DATE"] = when;
        _env["GIT_COMMITTER_DATE"] = when;
    }

    /// <summary>Writes a file (LF content is stored as given) and stages it.</summary>
    public void Write(string relativePath, string content) =>
        Write(relativePath, new UTF8Encoding(false).GetBytes(content));

    public void Write(string relativePath, byte[] content)
    {
        var full = Path.Combine(RepoDir, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, content);
        Git("add", "--", relativePath);
    }

    /// <summary>Deletes a tracked file and stages the deletion.</summary>
    public void Delete(string relativePath)
    {
        File.Delete(Path.Combine(RepoDir, relativePath));
        Git("add", "-A", "--", relativePath);
    }

    /// <summary>
    /// Commits what is staged with fixed synthetic dates: two sandboxes built by the same
    /// calls get the same commit ids. Returns the full commit id.
    /// </summary>
    public string Commit(string message)
    {
        AdvanceClock();
        Git("commit", "-q", "--allow-empty", "-m", message);
        return Git("rev-parse", "HEAD").Trim();
    }

    /// <summary>Checks out a ref or commit id; detached when asked.</summary>
    public void Checkout(string refOrId, bool detach = false)
    {
        if (detach)
        {
            Git("checkout", "-q", "--detach", refOrId);
        }
        else
        {
            Git("checkout", "-q", refOrId);
        }
    }

    /// <summary>Stores a blob without a work tree (hash-object -w --stdin) and returns its id.</summary>
    public string WriteBlob(string content)
    {
        var result = RunGit(RepoDir, ["hash-object", "-w", "--stdin"], new UTF8Encoding(false).GetBytes(content));
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"hash-object exited {result.ExitCode}: {result.StderrTail}");
        }

        return result.StdoutText.Trim();
    }

    /// <summary>
    /// Adds an index entry by plumbing, with no file in the work tree. This is how symlink
    /// (120000), gitlink (160000) and over-long-path entries are made, because the Windows
    /// work tree cannot make them reliably.
    /// </summary>
    public void AddCacheInfo(string mode, string oid, string path) =>
        Git("update-index", "--add", "--cacheinfo", $"{mode},{oid},{path}");

    /// <summary>
    /// Stores a tree by plumbing (<c>mktree</c>) and returns its id. <paramref name="entries"/> holds one
    /// <c>&lt;mode&gt; &lt;type&gt; &lt;oid&gt;TAB&lt;name&gt;</c> line per entry, LF-separated; the names may be
    /// ones git's own checks would refuse (<c>..</c>, <c>.git</c>), which is the point.
    /// </summary>
    public string WriteTree(string entries)
    {
        var text = entries.EndsWith('\n') || entries.Length == 0 ? entries : entries + "\n";
        return Checked(RunGit(RepoDir, ["mktree"], new UTF8Encoding(false).GetBytes(text)), "mktree").Trim();
    }

    /// <summary>
    /// Stores a tree from raw <c>mktree -z</c> input: NUL-terminated <c>&lt;mode&gt; &lt;type&gt; &lt;oid&gt;TAB&lt;name&gt;</c>
    /// records, so a name can hold bytes that are not UTF-8.
    /// </summary>
    public string WriteTreeRaw(byte[] entries) =>
        Checked(RunGit(RepoDir, ["mktree", "-z"], entries), "mktree -z").Trim();

    /// <summary>Commits any tree with any parents, without touching the index or HEAD. The commit gets its own timestamp.</summary>
    public string CommitTree(string tree, string message, params string[] parents)
    {
        AdvanceClock();
        var args = new List<string> { "commit-tree", tree };
        foreach (var parent in parents)
        {
            args.Add("-p");
            args.Add(parent);
        }

        args.Add("-m");
        args.Add(message);
        return Checked(RunGit(RepoDir, args, null), "commit-tree").Trim();
    }

    /// <summary>Merges <paramref name="otherRef"/> into the checked-out branch with a merge commit of its own timestamp; returns the new HEAD.</summary>
    public string Merge(string otherRef, string message)
    {
        AdvanceClock();
        Git("merge", "--no-ff", "--no-edit", "-q", "-m", message, otherRef);
        return Git("rev-parse", "HEAD").Trim();
    }

    /// <summary>Creates a branch at <paramref name="startPoint"/> without checking it out.</summary>
    public void Branch(string name, string startPoint) => Git("branch", name, startPoint);

    /// <summary>Points a ref at an object id; <c>refs/remotes/origin/main</c> can be made without any remote.</summary>
    public void UpdateRef(string reference, string id) => Git("update-ref", reference, id);

    /// <summary>True when <c>cat-file -e</c> finds the object in <paramref name="directory"/>; never throws for a missing one (lazy fetch is off).</summary>
    public bool HasObject(string directory, string oid) =>
        RunGit(directory, ["cat-file", "-e", oid], null).ExitCode == 0;

    /// <summary>
    /// Damages one loose object so that git fails to read it with exit 128 (<c>fatal: loose object ... is corrupt</c>),
    /// the fixture for review WR-06: a git failure that is not an absent object. The file is replaced by bytes that are
    /// not a zlib stream. A packed object cannot be damaged this way, so a missing loose file throws.
    /// </summary>
    public void CorruptLooseObject(string oid)
    {
        var path = Path.Combine(RepoDir, ".git", "objects", oid[..2], oid[2..]);
        if (!File.Exists(path))
        {
            throw new InvalidOperationException("no loose object file for " + oid);
        }

        // Loose objects are read-only (mode 0444 on Linux, the read-only attribute on Windows).
        File.SetAttributes(path, FileAttributes.Normal);
        File.Delete(path);
        File.WriteAllBytes(path, Encoding.ASCII.GetBytes("not a zlib stream"));
    }

    /// <summary>
    /// A bare clone of the work tree through a <c>file://</c> address (a plain local path would ignore
    /// the filter), at <c>Root/&lt;name&gt;</c>. <paramref name="filter"/> such as <c>blob:none</c> makes it
    /// partial. The server side of the filter needs <c>uploadpack.allowFilter</c>, which goes into the
    /// sandbox's own global configuration, not the source repository's: a local clone strips
    /// <c>GIT_CONFIG_*</c> variables from the upload-pack child, so the environment cannot carry it,
    /// and the source repository stays byte-for-byte unchanged.
    /// </summary>
    public string CloneBare(string name, string? filter = null)
    {
        var target = Path.Combine(Root, name);
        var args = new List<string> { "clone", "-q", "--bare", "--no-local" };
        if (filter is not null)
        {
            Git("config", "--global", "uploadpack.allowFilter", "true");
            args.Add("--filter=" + filter);
        }

        args.Add(new Uri(RepoDir).AbsoluteUri);
        args.Add(target);
        Checked(RunGit(Root, args, null), "clone --bare");
        return target;
    }

    /// <summary>A depth-limited clone of one branch through a <c>file://</c> address, at <c>Root/&lt;name&gt;</c>.</summary>
    public string CloneShallow(string name, int depth, string branch)
    {
        var target = Path.Combine(Root, name);
        Checked(
            RunGit(Root, ["clone", "-q", "--depth=" + depth.ToString(System.Globalization.CultureInfo.InvariantCulture), "--branch", branch, new Uri(RepoDir).AbsoluteUri, target], null),
            "clone --depth");
        return target;
    }

    public void Dispose()
    {
        if (!Directory.Exists(Root))
        {
            return;
        }

        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                foreach (var entry in Directory.EnumerateFileSystemEntries(Root, "*", SearchOption.AllDirectories))
                {
                    File.SetAttributes(entry, FileAttributes.Normal);
                }

                Directory.Delete(Root, recursive: true);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100);
            }
        }
    }
}
