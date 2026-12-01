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
/// nothing is written to the repository. The reader never fetches (D-09): a commit missing from a
/// shallow clone is reported with <see cref="ShallowCloneMessage"/>, and a missing object anywhere
/// else with <see cref="TreeExporter.IncompleteCloneMessage"/>, each naming the fix.
/// </summary>
public sealed partial class GitObjectReader
{
    /// <summary>The rename limit passed to git (<c>-l</c>): above this many sources or destinations git skips its exhaustive rename pass (A6).</summary>
    public const int DefaultRenameLimit = 1000;

    /// <summary>
    /// The fixed message for a commit that is missing from a shallow clone: names the fix, never an id.
    /// vdiff never fetches (D-09), so the only remedy is a clone that holds the history.
    /// </summary>
    public const string ShallowCloneMessage =
        "the repository is a shallow clone and a commit vdiff needs is not in it; vdiff never fetches: use a full clone (in Azure Pipelines, check out with fetchDepth: 0)";

    const int MaxRenameLimit = 100_000;
    const long MaxListingBytes = 256L * 1024 * 1024;
    static readonly ProcessLimits SmallLimits = new(TimeSpan.FromSeconds(60), 1024 * 1024, 256 * 1024);
    static readonly UTF8Encoding StrictUtf8 = new(false, throwOnInvalidBytes: true);

    readonly string _repoPath;

    /// <summary>Reads <c>git --version</c> once, before any other call, and refuses git older than 2.45.</summary>
    public GitObjectReader(string repoPath)
    {
        _repoPath = repoPath ?? throw new ArgumentNullException(nameof(repoPath));
        var result = GitCommand.Start(VersionArguments(), SmallLimits);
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
    /// Resolves a validated hexadecimal id to the full commit id, or null when git says the id names no commit,
    /// which <c>rev-parse --verify --quiet</c> reports with exit 1 (an absent id, a blob or tree id, a commit
    /// beyond a shallow cut-off). It does not ask <see cref="IsShallow"/>: the caller decides what an absent
    /// commit means. Any other exit is a git failure (a corrupt object, an unreadable or invalid repository, an
    /// ownership refusal) and throws with git's message, so a broken repository is never mistaken for an absent
    /// commit (review WR-06, T-03-30). Malformed input, output that is not a full id and an abbreviation shadowed
    /// by a branch or tag still throw (T-01-31, T-03-30).
    /// </summary>
    public string? TryResolveCommit(string hex)
    {
        ValidateCommitInput(hex);
        var result = Run(ResolveCommitArguments(_repoPath, hex), SmallLimits);
        if (result.ExitCode == 1)
        {
            // --verify --quiet: "not a valid object name".
            return null;
        }

        if (result.ExitCode != 0)
        {
            throw Failure("rev-parse", result);
        }

        var full = result.StdoutText.Trim();
        if (full.Length == 0)
        {
            return null;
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

    /// <summary>
    /// Resolves a validated hexadecimal id to the full commit id. A branch or tag named like
    /// an abbreviation would otherwise win over the commit, so the full id must start with
    /// the input (T-01-31). A git failure surfaces as git's message through <see cref="TryResolveCommit"/>.
    /// </summary>
    public string ResolveCommit(string hex) =>
        // In a shallow clone the commit may simply be beyond the cut-off: say so and name the fix.
        TryResolveCommit(hex)
        ?? throw new VdiffException(IsShallow() ? ShallowCloneMessage : "the commit id does not name a commit in this repository");

    const string IsShallowFlag = "--is-shallow-repository";

    /// <summary>
    /// True when the repository is a shallow clone (a local <c>rev-parse</c> question, never a fetch).
    /// Any answer other than <c>true</c> or <c>false</c> is a failure.
    /// </summary>
    public bool IsShallow()
    {
        var result = Run(GitCommand.Build(_repoPath, ["rev-parse", IsShallowFlag]), SmallLimits);
        if (result.ExitCode != 0)
        {
            throw Failure("rev-parse " + IsShallowFlag, result);
        }

        return result.StdoutText.Trim() switch
        {
            "true" => true,
            "false" => false,
            _ => throw Failure("rev-parse " + IsShallowFlag, result),
        };
    }

    // ---- history (PR mode, D-12, D-17) ----

    /// <summary>
    /// The parents of a full commit id, lowercase, in the commit's own order (first parent first); empty for a
    /// root commit and for the tip of a shallow clone, whose parents are cut off.
    /// </summary>
    public IReadOnlyList<string> ParentsOf(string commitOid)
    {
        RequireFullId(commitOid);
        var result = Run(GitCommand.Build(_repoPath, ["rev-list", "--parents", "-n", "1", "--end-of-options", commitOid]), SmallLimits);
        if (result.ExitCode != 0)
        {
            throw Failure("rev-list --parents", result);
        }

        var ids = result.StdoutText.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (ids.Length == 0 || !ids.All(IsFullId) || !string.Equals(ids[0], commitOid, StringComparison.OrdinalIgnoreCase))
        {
            throw new VdiffException("unexpected output from 'git rev-list --parents'");
        }

        return [.. ids.Skip(1).Select(id => id.ToLowerInvariant())];
    }

    /// <summary>
    /// Every best common ancestor of two full commit ids (<c>merge-base --all</c>), lowercase, in git's order:
    /// the first is the one plain <c>merge-base</c> prints. Empty when the two share no history (git exits 1);
    /// any other failure is an error.
    /// </summary>
    public IReadOnlyList<string> MergeBases(string commitA, string commitB)
    {
        RequireFullId(commitA);
        RequireFullId(commitB);
        var result = Run(GitCommand.Build(_repoPath, ["merge-base", "--all", commitA, commitB]), SmallLimits);
        if (result.ExitCode == 1)
        {
            return [];
        }

        if (result.ExitCode != 0)
        {
            throw Failure("merge-base", result);
        }

        var lines = result.StdoutText.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()).ToArray();
        if (lines.Length == 0 || !lines.All(IsFullId))
        {
            throw new VdiffException("unexpected output from 'git merge-base'");
        }

        return [.. lines.Select(id => id.ToLowerInvariant())];
    }

    const string RemoteBranchPrefix = "refs/remotes/origin/";

    /// <summary>
    /// Whether <paramref name="name"/> (the part after <c>refs/heads/</c>) is a branch name by the rules of
    /// <c>git check-ref-format --branch</c>: pure, no git call. Refused: empty, <c>@</c> alone, <c>HEAD</c>, a
    /// leading <c>-</c>, a leading or trailing <c>/</c>, <c>//</c>, a trailing <c>.</c>, <c>..</c>, <c>@{</c>, a control
    /// character or DEL, space, <c>~ ^ : ? * [</c> and backslash, an unpaired UTF-16 surrogate (it cannot become the
    /// UTF-8 bytes git receives), and any <c>/</c>-separated component that starts with <c>.</c> or ends with
    /// <c>.lock</c>. Everything else is accepted, non-ASCII letters included. The name becomes one argument of a git
    /// call, after <c>--end-of-options</c>, between a fixed prefix and the <c>^{commit}</c> suffix, and never appears
    /// in a message; these rules keep it from being an option or a different revision expression (T-03-34).
    /// </summary>
    public static bool IsValidBranchName(string? name)
    {
        if (string.IsNullOrEmpty(name)
            || name is "@" or "HEAD"
            || name[0] is '-' or '/'
            || name[^1] is '/' or '.'
            || name.Contains("//", StringComparison.Ordinal)
            || name.Contains("..", StringComparison.Ordinal)
            || name.Contains("@{", StringComparison.Ordinal))
        {
            return false;
        }

        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (c < ' ' || c == '\u007f' || c is ' ' or '~' or '^' or ':' or '?' or '*' or '[' or '\\')
            {
                return false;
            }

            if (char.IsHighSurrogate(c))
            {
                if (i + 1 >= name.Length || !char.IsLowSurrogate(name[i + 1]))
                {
                    return false;
                }

                i++;
            }
            else if (char.IsLowSurrogate(c))
            {
                return false;
            }
        }

        foreach (var component in name.Split('/'))
        {
            if (component.StartsWith('.') || component.EndsWith(".lock", StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The full lowercase commit id <c>refs/remotes/origin/&lt;branchName&gt;</c> points at, or null when the clone
    /// has no such ref. Nothing is fetched. The name comes from a validated pipeline variable; it is checked
    /// again here by <see cref="IsValidBranchName"/> because it becomes part of a ref the reader looks up.
    /// </summary>
    public string? ResolveRemoteBranch(string branchName)
    {
        if (!IsValidBranchName(branchName))
        {
            throw new VdiffException("the target branch name is not a valid git branch name");
        }

        var result = Run(
            GitCommand.Build(_repoPath, ["rev-parse", "--verify", "--quiet", "--end-of-options", RemoteBranchPrefix + branchName + "^{commit}"]),
            SmallLimits);
        var full = result.StdoutText.Trim();
        return result.ExitCode == 0 && IsFullId(full) ? full.ToLowerInvariant() : null;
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
        var changes = ParseDiffTree(result.Stdout) with { RenameLimitHit = limitHit };

        // Call B runs over every changed file, like call A (D-20), with the same 5-minute and 256 MiB bounds. A
        // breach fails the run through BoundedProcess rather than continuing with hunks missing: Phase 5 would
        // read a changed member as unchanged. Owner-accepted trade-off (D-24, [ASSUMED] research open question 2).
        var patch = Run(HunkArguments(_repoPath, baseOid, headOid, renameLimit), limits);
        if (patch.ExitCode != 0)
        {
            throw Failure("diff-tree -p", patch);
        }

        return changes with { Hunks = ParseHunks(patch.Stdout) };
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

    // ---- hunks ----

    /// <summary>
    /// Call B (research Pattern 1): zero-context, whitespace-blind hunks. The whitespace option and the
    /// blank-line option hide re-indenting, CRLF and blank-line-only changes ([ASSUMED A7] for the blank-line
    /// option); the text option and the two that switch text conversion and external diff off stop a
    /// <c>-diff</c> attribute, a conversion driver or an external diff from hiding or rewriting a hunk
    /// (Pitfall 5); the rename threshold and limit are call A's, so the blob pairs of both calls match.
    /// </summary>
    public static IReadOnlyList<string> HunkArguments(string repoPath, string baseOid, string headOid, int renameLimit)
    {
        RequireFullId(baseOid);
        RequireFullId(headOid);
        return GitCommand.Build(
            repoPath,
            [
                "diff-tree", "-r", "-p", "-U0", "-w", "--ignore-blank-lines", "--text", "--no-textconv",
                "--no-ext-diff", "--no-color", "--diff-algorithm=myers", "--full-index",
                RenameThreshold, RenameLimitArgument(renameLimit), baseOid, headOid,
            ]);
    }

    /// <summary>
    /// Reads the hunks of <c>diff-tree -p -U0 --full-index</c> output line by line without decoding content.
    /// A block opens at a line starting <c>diff --git </c>; its first <c>index &lt;old&gt;..&lt;new&gt;</c> line
    /// gives the blob ids (all zeros means absent) and each <c>@@ -</c> line one hunk, a missing count meaning
    /// 1. No path is ever read from a header (T-03-12): content lines always start with a space, <c>+</c>,
    /// <c>-</c> or a backslash, so they cannot be mistaken for headers. A block without an index line
    /// (identical rename, mode-only change) or without a hunk gives nothing. Blocks with the same id pair are
    /// merged (the same ids mean the same content, so a repeated hunk is kept once); the result is sorted by
    /// (base id, head id) and each file's hunks by old start.
    /// </summary>
    public static IReadOnlyList<FileHunks> ParseHunks(byte[] raw)
    {
        var byIds = new Dictionary<(string? Base, string? Head), List<Hunk>>();
        var inBlock = false;
        var haveIndex = false;
        var seenHunk = false;
        (string? Base, string? Head) ids = default;
        var position = 0;
        while (position < raw.Length)
        {
            var newline = Array.IndexOf(raw, (byte)'\n', position);
            var end = newline < 0 ? raw.Length : newline;
            var line = raw.AsSpan(position, end - position);
            position = newline < 0 ? raw.Length : newline + 1;

            if (line.StartsWith("diff --git "u8))
            {
                inBlock = true;
                haveIndex = false;
                seenHunk = false;
            }
            else if (inBlock && !haveIndex && !seenHunk && line.StartsWith("index "u8))
            {
                ids = ReadIndexLine(line);
                haveIndex = true;
            }
            else if (inBlock && haveIndex && line.StartsWith("@@ -"u8))
            {
                seenHunk = true;
                if (!byIds.TryGetValue(ids, out var hunks))
                {
                    hunks = [];
                    byIds[ids] = hunks;
                }

                hunks.Add(ReadHunkHeader(line));
            }
        }

        return byIds
            .OrderBy(e => e.Key.Base, StringComparer.Ordinal)
            .ThenBy(e => e.Key.Head, StringComparer.Ordinal)
            .Select(e => new FileHunks(
                e.Key.Base,
                e.Key.Head,
                e.Value.Distinct().OrderBy(h => h.OldStart).ThenBy(h => h.NewStart).ToList()))
            .ToList();
    }

    static (string? Base, string? Head) ReadIndexLine(ReadOnlySpan<byte> line)
    {
        // "index <old>..<new>" with an optional " <mode>" after it; the ids are ASCII hex.
        var text = Encoding.ASCII.GetString(line["index ".Length..]);
        var token = text.Split(' ', 2)[0];
        var parts = token.Split("..", StringSplitOptions.None);
        if (parts.Length != 2 || !IsFullId(parts[0]) || !IsFullId(parts[1]))
        {
            throw new VdiffException("unexpected diff-tree patch header");
        }

        return (IsZeroId(parts[0]) ? null : parts[0], IsZeroId(parts[1]) ? null : parts[1]);
    }

    static Hunk ReadHunkHeader(ReadOnlySpan<byte> line)
    {
        // Only the range part is read; the function context after it can hold any bytes, so Latin-1 is used
        // to decode losslessly, and only the first bytes are looked at.
        var text = Encoding.Latin1.GetString(line[..Math.Min(line.Length, 96)]);
        var match = HunkHeaderPattern().Match(text);
        if (!match.Success)
        {
            throw new VdiffException("unexpected diff-tree hunk header");
        }

        return new Hunk(
            HunkNumber(match.Groups[1], 0),
            HunkNumber(match.Groups[2], 1),
            HunkNumber(match.Groups[3], 0),
            HunkNumber(match.Groups[4], 1));
    }

    static int HunkNumber(System.Text.RegularExpressions.Group group, int whenMissing)
    {
        if (!group.Success)
        {
            return whenMissing;
        }

        if (!int.TryParse(group.Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var value))
        {
            throw new VdiffException("unexpected diff-tree hunk header");
        }

        return value;
    }

    [GeneratedRegex(@"^@@ -(\d+)(?:,(\d+))? \+(\d+)(?:,(\d+))? @@", RegexOptions.CultureInvariant)]
    private static partial Regex HunkHeaderPattern();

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
        GitCommand.Start(args, limits, stdin);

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
