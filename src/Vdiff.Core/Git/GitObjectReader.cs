using System.Text;
using System.Text.RegularExpressions;
using Vdiff.Core.Process;

namespace Vdiff.Core.Git;

/// <summary>A git version, compared by major, minor and patch.</summary>
public readonly partial record struct GitVersion(int Major, int Minor, int Patch)
{
    /// <summary>The lowest supported git: 2.45 introduced <c>GIT_NO_LAZY_FETCH</c> (D-11).</summary>
    public static GitVersion Minimum => new(2, 45, 0);

    /// <summary>Reads <c>git version 2.55.0.windows.3</c> as 2.55.0.</summary>
    public static GitVersion Parse(string text)
    {
        var match = VersionPattern().Match(text);
        if (!match.Success)
        {
            throw new VdiffException("could not read the git version from the output of 'git --version'");
        }

        var patch = match.Groups[3].Success ? int.Parse(match.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
        return new GitVersion(
            int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture),
            int.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture),
            patch);
    }

    /// <summary>
    /// Refuses a git older than <see cref="Minimum"/>: older versions ignore
    /// <c>GIT_NO_LAZY_FETCH</c>, so a partial clone could fetch objects into the repository (T-01-08).
    /// </summary>
    public static void EnsureMinimum(GitVersion version)
    {
        if (version.CompareKey() < Minimum.CompareKey())
        {
            throw new VdiffException(
                $"git {version} is too old: vdiff needs git {Minimum.Major}.{Minimum.Minor} or newer, " +
                "because older versions cannot be told not to lazy-fetch missing objects into the repository (lazy-fetch protection)");
        }
    }

    long CompareKey() => ((long)Major * 1_000_000 + Minor) * 1_000_000 + Patch;

    public override string ToString() => $"{Major}.{Minor}.{Patch}";

    [GeneratedRegex(@"git version (\d+)\.(\d+)(?:\.(\d+))?", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();
}

/// <summary>A file that could not be modelled, with the reason (never file content).</summary>
public sealed record UnmodelledFile(string Path, string Reason);

/// <summary>Absolute locations of a repository; <see cref="Root"/> is the work-tree root, or the git directory for a bare repository.</summary>
public sealed record RepoLocation(string Root, string GitDir, string CommonDir, bool IsBare);

/// <summary>
/// Resolves commits, lists the changes between two of them and locates the repository, from git
/// objects only (D-02): <c>rev-parse</c> and <c>diff-tree</c>, every call an argument array through
/// <see cref="BoundedProcess"/> with the shared read-only prefix and environment of
/// <see cref="GitCommand"/>. File content is not read here: it comes from <see cref="TreeExporter"/>,
/// whose exported trees are the only way source reaches the sidecar. Nothing is checked out and
/// nothing is written to the repository.
/// </summary>
public sealed class GitObjectReader
{
    /// <summary>The rename limit passed to git (<c>-l</c>): above this many sources or destinations git skips its exhaustive rename pass (A6).</summary>
    public const int DefaultRenameLimit = 1000;

    const int MaxRenameLimit = 100_000;
    const long MaxListingBytes = 256L * 1024 * 1024;
    static readonly ProcessLimits SmallLimits = new(TimeSpan.FromSeconds(60), 1024 * 1024, 256 * 1024);
    static readonly UTF8Encoding StrictUtf8 = new(false, throwOnInvalidBytes: true);

    readonly string _repoPath;

    /// <summary>Reads <c>git --version</c> once, before any other call, and refuses git older than 2.45.</summary>
    public GitObjectReader(string repoPath)
    {
        _repoPath = repoPath ?? throw new ArgumentNullException(nameof(repoPath));
        var result = BoundedProcess.Run("git", VersionArguments(), SmallLimits, null, GitCommand.BuildEnvironment());
        if (result.ExitCode != 0)
        {
            throw new VdiffException("'git --version' failed; is git installed and on the PATH?");
        }

        GitVersion.EnsureMinimum(GitVersion.Parse(result.StdoutText));
    }

    // ---- pure argument builders (every list starts with GitCommand.Prefix) ----

    public static IReadOnlyList<string> VersionArguments() => [.. GitCommand.Prefix, "--version"];

    public static IReadOnlyList<string> ResolveCommitArguments(string repoPath, string hex)
    {
        ValidateCommitInput(hex);
        return GitCommand.Build(repoPath, ["rev-parse", "--verify", "--quiet", "--end-of-options", hex + "^{commit}"]);
    }

    /// <summary>
    /// Call A (research Pattern 1): every changed path with its modes and blob ids, no whitespace option
    /// (<c>-w</c> would drop whitespace-only changes from the raw list, Pitfall 1). The similarity
    /// threshold and the rename limit are ours, so a user's <c>diff.renames</c> or <c>diff.renameLimit</c>
    /// cannot change the pairs (T-03-11).
    /// </summary>
    public static IReadOnlyList<string> DiffTreeArguments(string repoPath, string baseOid, string headOid, int renameLimit)
    {
        RequireFullId(baseOid);
        RequireFullId(headOid);
        return GitCommand.Build(
            repoPath,
            ["diff-tree", "-r", "-z", "--raw", RenameThreshold, RenameLimitArgument(renameLimit), "--no-abbrev", baseOid, headOid]);
    }

    const string RenameThreshold = "-M50%";

    static string RenameLimitArgument(int renameLimit)
    {
        if (renameLimit < 1 || renameLimit > MaxRenameLimit)
        {
            throw new VdiffException($"the rename limit must be between 1 and {MaxRenameLimit}");
        }

        return "-l" + renameLimit.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public static IReadOnlyList<string> CatFileBatchArguments(string repoPath) =>
        GitCommand.Build(repoPath, ["cat-file", "--batch"]);

    // ---- commit ids ----

    /// <summary>A commit id is 7 to 64 hexadecimal characters, nothing else (T-01-01).</summary>
    public static void ValidateCommitInput(string hex)
    {
        if (hex is null || hex.Length < 7 || hex.Length > 64 || !hex.All(char.IsAsciiHexDigit))
        {
            throw new VdiffException("a commit id must be 7 to 64 hexadecimal characters (no branch names, no options)");
        }
    }

    /// <summary>
    /// Resolves a validated hexadecimal id to the full commit id. A branch or tag named like
    /// an abbreviation would otherwise win over the commit, so the full id must start with
    /// the input (T-01-31).
    /// </summary>
    public string ResolveCommit(string hex)
    {
        ValidateCommitInput(hex);
        var result = Run(ResolveCommitArguments(_repoPath, hex), SmallLimits);
        var full = result.StdoutText.Trim();
        if (result.ExitCode != 0 || full.Length == 0)
        {
            throw new VdiffException("the commit id does not name a commit in this repository");
        }

        if (!IsFullId(full))
        {
            throw new VdiffException("git returned something other than a commit id");
        }

        if (!full.StartsWith(hex, StringComparison.OrdinalIgnoreCase))
        {
            throw new VdiffException(
                "the commit id is shadowed by a branch or tag of the same name; pass the full 40-character id");
        }

        return full.ToLowerInvariant();
    }

    // ---- changes between two commits ----

    /// <summary>
    /// Every changed path between two full commit ids (D-20): additions, deletions, modifications, type
    /// changes, mode-only changes, whitespace-only changes and git's rename pairs, in ordinal path order.
    /// Entries are not filtered by scope; consumers do that. Git's rename limit is passed explicitly, and
    /// <see cref="ChangeSet.RenameLimitHit"/> records that git stopped rename detection at it (T-03-10).
    /// </summary>
    public ChangeSet ListChanges(string baseOid, string headOid, int renameLimit = DefaultRenameLimit)
    {
        var limits = new ProcessLimits(TimeSpan.FromMinutes(5), MaxListingBytes, 256 * 1024);
        var result = Run(DiffTreeArguments(_repoPath, baseOid, headOid, renameLimit), limits);
        if (result.ExitCode != 0)
        {
            throw Failure("diff-tree", result);
        }

        // The warning is English because the child runs with LC_ALL=C; one ordinal substring covers both the
        // "exhaustive" and the "inexact" wording.
        var limitHit = result.StderrTail.Contains(RenameLimitWarning, StringComparison.Ordinal);
        return ParseDiffTree(result.Stdout) with { RenameLimitHit = limitHit };
    }

    const string RenameLimitWarning = "rename detection was skipped";

    /// <summary>
    /// Parses <c>diff-tree -r -z --raw -M50%</c> output: records <c>:mode mode oid oid status NUL path NUL</c>,
    /// and for a rename <c>R&lt;score&gt;</c> followed by the old and then the new path. Each side keeps its own
    /// <see cref="SideKind"/> from its mode and the blob id of every present side, so a regular file that
    /// becomes a symlink is a change, never a deletion (Pitfall 2). Mode-only changes are kept. Entries,
    /// renames and unmodelled paths are sorted by ordinal path here rather than trusting git's order
    /// (<c>diff.orderFile</c> can change it). Hunks are not read here.
    /// </summary>
    public static ChangeSet ParseDiffTree(byte[] raw)
    {
        var entries = new List<ChangeEntry>();
        var renames = new List<RenamePair>();
        var unmodelled = new List<UnmodelledFile>();
        var position = 0;
        while (position < raw.Length)
        {
            var meta = ReadField(raw, ref position);
            var fields = meta.StartsWith(':') ? meta[1..].Split(' ') : Array.Empty<string>();
            if (fields.Length != 5 || !IsFullId(fields[2]) || !IsFullId(fields[3]))
            {
                throw new VdiffException("unexpected diff-tree record");
            }

            var status = fields[4];
            var isRename = status.Length == 4 && status[0] == 'R' && status[1..].All(char.IsAsciiDigit);
            if (!isRename && (status.Length != 1 || "ADMT".IndexOf(status[0]) < 0))
            {
                throw new VdiffException("unexpected diff-tree record");
            }

            var firstPath = ReadFieldBytes(raw, ref position);
            var secondPath = isRename ? ReadFieldBytes(raw, ref position) : null;

            var baseKind = KindOf(fields[0], fields[2]);
            var headKind = KindOf(fields[1], fields[3]);
            var baseOid = baseKind == SideKind.Absent ? null : fields[2];
            var headOid = headKind == SideKind.Absent ? null : fields[3];

            var paths = secondPath is null ? new[] { firstPath } : [firstPath, secondPath];
            var decoded = new List<string>(paths.Length);
            var allUtf8 = true;
            foreach (var bytes in paths)
            {
                try
                {
                    decoded.Add(StrictUtf8.GetString(bytes));
                }
                catch (DecoderFallbackException)
                {
                    allUtf8 = false;
                    decoded.Add(Encoding.UTF8.GetString(bytes));
                }
            }

            if (!allUtf8)
            {
                // Both paths of a rename are reported: neither side can be told apart by path.
                unmodelled.AddRange(decoded.Select(p => new UnmodelledFile(p, "non-utf8-path")));
                continue;
            }

            if (isRename)
            {
                var score = int.Parse(status[1..], System.Globalization.CultureInfo.InvariantCulture);
                if (score > 100)
                {
                    throw new VdiffException("unexpected diff-tree record");
                }

                entries.Add(new ChangeEntry(decoded[1], decoded[0], baseKind, headKind, baseOid, headOid, score));
                renames.Add(new RenamePair(decoded[0], decoded[1], score));
            }
            else
            {
                entries.Add(new ChangeEntry(decoded[0], null, baseKind, headKind, baseOid, headOid, null));
            }
        }

        return new ChangeSet(
            entries.OrderBy(e => e.Path, StringComparer.Ordinal).ToList(),
            renames.OrderBy(r => r.NewPath, StringComparer.Ordinal).ToList(),
            unmodelled.OrderBy(u => u.Path, StringComparer.Ordinal).ToList(),
            RenameLimitHit: false,
            Hunks: []);
    }

    static byte[] ReadFieldBytes(byte[] raw, ref int position)
    {
        var end = Array.IndexOf(raw, (byte)0, position);
        if (end < 0)
        {
            throw new VdiffException("truncated diff-tree record");
        }

        var bytes = raw.AsSpan(position, end - position).ToArray();
        position = end + 1;
        return bytes;
    }

    static string ReadField(byte[] raw, ref int position) => Encoding.ASCII.GetString(ReadFieldBytes(raw, ref position));

    static SideKind KindOf(string mode, string oid)
    {
        if (mode == "000000" || IsZeroId(oid))
        {
            return SideKind.Absent;
        }

        return mode switch
        {
            "100644" or "100755" => SideKind.Regular,
            "120000" => SideKind.Symlink,
            "160000" => SideKind.Submodule,
            _ => throw new VdiffException("unexpected diff-tree record"),
        };
    }

    public static IReadOnlyList<string> HunkArguments(string repoPath, string baseOid, string headOid, int renameLimit) => throw new NotImplementedException();

    public static IReadOnlyList<FileHunks> ParseHunks(byte[] raw) => throw new NotImplementedException();

    // ---- repository location ----

    /// <summary>
    /// The absolute work-tree root, or the git directory of a bare repository: the root a
    /// <c>--out</c> directory must stay clear of (plan 01-03).
    /// </summary>
    public string ToplevelOrGitDir() => Locate().Root;

    /// <summary>
    /// Absolute locations from <c>rev-parse --path-format=absolute</c> (without the flag a
    /// subdirectory gets relative answers, C16), normalised with <see cref="Path.GetFullPath(string)"/>.
    /// </summary>
    public RepoLocation Locate()
    {
        var info = Run(
            GitCommand.Build(_repoPath, ["rev-parse", "--path-format=absolute", "--is-bare-repository", "--absolute-git-dir", "--git-common-dir"]),
            SmallLimits);
        if (info.ExitCode != 0)
        {
            throw Failure("rev-parse", info);
        }

        var lines = info.StdoutText.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r')).ToArray();
        if (lines.Length != 3 || (lines[0] != "true" && lines[0] != "false"))
        {
            throw new VdiffException("unexpected output from 'git rev-parse'");
        }

        var isBare = lines[0] == "true";
        var gitDir = Path.GetFullPath(lines[1]);
        var commonDir = Path.GetFullPath(lines[2]);
        if (isBare)
        {
            return new RepoLocation(gitDir, gitDir, commonDir, true);
        }

        var top = Run(GitCommand.Build(_repoPath, ["rev-parse", "--path-format=absolute", "--show-toplevel"]), SmallLimits);
        var root = top.StdoutText.Trim();
        if (top.ExitCode != 0 || root.Length == 0)
        {
            throw Failure("rev-parse --show-toplevel", top);
        }

        return new RepoLocation(Path.GetFullPath(root), gitDir, commonDir, false);
    }

    // ---- helpers ----

    ProcessResult Run(IReadOnlyList<string> args, ProcessLimits limits, byte[]? stdin = null) =>
        BoundedProcess.Run("git", args, limits, stdin, GitCommand.BuildEnvironment());

    static VdiffException Failure(string what, ProcessResult result)
    {
        var tail = result.StderrTail.Trim();
        return new VdiffException(
            $"git {what} failed (exit {result.ExitCode})" + (tail.Length > 0 ? ": " + (tail.Length > 500 ? tail[^500..] : tail) : "."));
    }

    internal static bool IsFullId(string id) => (id.Length == 40 || id.Length == 64) && id.All(char.IsAsciiHexDigit);

    static bool IsZeroId(string id) => id.All(c => c == '0');

    internal static void RequireFullId(string id)
    {
        if (id is null || !IsFullId(id))
        {
            throw new VdiffException("expected a full 40- or 64-character hexadecimal object id");
        }
    }
}
