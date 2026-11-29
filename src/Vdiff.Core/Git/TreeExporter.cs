using System.Text;
using Vdiff.Core.Process;

namespace Vdiff.Core.Git;

/// <summary>One entry of <c>git ls-tree -r -l</c>; <see cref="Size"/> is null for a gitlink.</summary>
/// <param name="PathIsUtf8">False when git gave a path that is not strict UTF-8; <see cref="Path"/> then holds the lossy text.</param>
public sealed record TreeEntry(string Path, string Mode, string ObjectType, string Oid, long? Size, bool PathIsUtf8);

/// <summary>The whole tree of one commit, entries in ordinal path order.</summary>
public sealed record TreeListing(string CommitOid, IReadOnlyList<TreeEntry> Entries);

/// <summary>The directories the base and head trees are exported into.</summary>
public sealed record TreeRoots(string BaseRoot, string HeadRoot);

/// <summary>
/// The limits of one export, per side: bytes per file, bytes in total and number of files ([ASSUMED A6],
/// reversible in this one record). The total and count default so a one-argument construction still means
/// "only the per-file limit".
/// </summary>
public sealed record ExportLimits(
    long MaxFileBytes,
    long MaxTotalBytes = ExportLimits.DefaultTotalBytesPerSide,
    int MaxFiles = ExportLimits.DefaultFilesPerSide)
{
    public const long DefaultTotalBytesPerSide = 1L << 30;
    public const int DefaultFilesPerSide = 200_000;

    public static ExportLimits Default { get; } = new(4L * 1024 * 1024);
}

/// <summary>A tree entry that was not written, with the reason code from <see cref="ExportReasons"/> (never content).</summary>
public sealed record ExportSkip(string Path, string Reason);

/// <summary>What an export wrote (path to size) and what it left out and why.</summary>
public sealed record ExportResult(string Root, IReadOnlyDictionary<string, long> Written, IReadOnlyList<ExportSkip> Skipped)
{
    /// <summary>
    /// The skip reason for a path that was not written. A path that is neither written nor skipped was
    /// never in the listing, which cannot happen for a path the diff of the same commits reported as a
    /// regular file, so it is an invariant break and fails the run rather than inventing a reason.
    /// </summary>
    public string ReasonFor(string path)
    {
        foreach (var skip in Skipped)
        {
            if (string.Equals(skip.Path, path, StringComparison.Ordinal))
            {
                return skip.Reason;
            }
        }

        throw new VdiffException("a changed file is missing from the exported tree");
    }
}

/// <summary>The kebab-case codes an export gives for an entry it did not write.</summary>
public static class ExportReasons
{
    public const string TooLarge = "too-large";
    public const string Symlink = "symlink";
    public const string Submodule = "submodule";
    public const string NotABlob = "not-a-blob";
    public const string PathUnsafe = "path-unsafe";
    public const string PathInvalidOnOs = "path-invalid-on-os";
    public const string NonUtf8Path = "non-utf8-path";
    public const string CaseCollision = "case-collision";
    public const string TotalTooLarge = "total-too-large";
}

/// <summary>What <c>TreeExporter.Plan</c> decided: the entries to write, in write order, and the skips in ordinal path order.</summary>
public sealed record ExportPlan(IReadOnlyList<TreeEntry> ToWrite, IReadOnlyList<ExportSkip> Skipped);

/// <summary>
/// Lists a commit's whole tree and writes every acceptable blob under a directory (D-01, D-03, D-04).
/// Content comes from <c>cat-file --batch</c> only, never from a checkout, so no filter, eol
/// conversion or attribute applies and every file holds the stored bytes. A symbolic link or
/// gitlink is never followed and never created. A missing object is not fetched: it fails the
/// run with <see cref="IncompleteCloneMessage"/> (D-09, D-10).
/// </summary>
public sealed class TreeExporter
{
    /// <summary>The fixed message for a missing object: names the fix, never a path or an id.</summary>
    public const string IncompleteCloneMessage =
        "the repository is missing objects (a partial or damaged clone) and vdiff never fetches them: use a full clone (in Azure Pipelines, check out with fetchDepth: 0)";

    const int DefaultChunkEntries = 2000;
    const long DefaultChunkBytes = 64L * 1024 * 1024;
    const int PerObjectOutputOverhead = 160;
    const long MaxListingBytes = 256L * 1024 * 1024;
    static readonly UTF8Encoding StrictUtf8 = new(false, throwOnInvalidBytes: true);

    readonly string _repoPath;

    public TreeExporter(string repoPath) => _repoPath = repoPath ?? throw new ArgumentNullException(nameof(repoPath));

    /// <summary>
    /// <c>ls-tree -r -z -l --full-tree</c>: <c>--full-tree</c> because <c>--repo</c> may name a
    /// subdirectory and ls-tree is otherwise relative to it.
    /// </summary>
    public static IReadOnlyList<string> ListTreeArguments(string repoPath, string commitOid)
    {
        GitObjectReader.RequireFullId(commitOid);
        return GitCommand.Build(repoPath, ["ls-tree", "-r", "-z", "-l", "--full-tree", commitOid]);
    }

    /// <summary>
    /// Parses NUL-terminated <c>&lt;mode&gt; SP &lt;type&gt; SP &lt;oid&gt; SP+ &lt;size&gt; TAB &lt;path&gt;</c>
    /// records. A size of <c>BAD</c> is a missing object (partial clone with lazy fetch off) and throws
    /// <see cref="IncompleteCloneMessage"/>; a gitlink's size <c>-</c> is null.
    /// </summary>
    public static IReadOnlyList<TreeEntry> ParseLsTree(byte[] raw)
    {
        var entries = new List<TreeEntry>();
        var position = 0;
        while (position < raw.Length)
        {
            var end = Array.IndexOf(raw, (byte)0, position);
            if (end < 0)
            {
                throw Unexpected();
            }

            var record = raw.AsSpan(position, end - position);
            position = end + 1;

            var tab = record.IndexOf((byte)'\t');
            if (tab <= 0 || tab == record.Length - 1)
            {
                throw Unexpected();
            }

            var meta = Encoding.ASCII.GetString(record[..tab]).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (meta.Length != 4 || meta[0].Length == 0 || !meta[0].All(char.IsAsciiDigit)
                || meta[1].Length == 0 || !meta[1].All(char.IsAsciiLetter) || !GitObjectReader.IsFullId(meta[2]))
            {
                throw Unexpected();
            }

            long? size;
            if (meta[3] == "BAD")
            {
                throw new VdiffException(IncompleteCloneMessage);
            }
            else if (meta[3] == "-")
            {
                size = null;
            }
            else if (long.TryParse(meta[3], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
            {
                size = parsed;
            }
            else
            {
                throw Unexpected();
            }

            var pathBytes = record[(tab + 1)..];
            string path;
            var utf8 = true;
            try
            {
                path = StrictUtf8.GetString(pathBytes);
            }
            catch (DecoderFallbackException)
            {
                path = Encoding.UTF8.GetString(pathBytes);
                utf8 = false;
            }

            entries.Add(new TreeEntry(path, meta[0], meta[1], meta[2].ToLowerInvariant(), size, utf8));
        }

        entries.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
        return entries;

        static VdiffException Unexpected() => new("unexpected output from 'git ls-tree'");
    }

    /// <summary>
    /// Lists the whole tree of a full commit id. A non-zero exit means the commit's tree object
    /// could not be read, which after a successful commit resolution means a missing object (D-10).
    /// </summary>
    public TreeListing List(string commitOid)
    {
        var limits = new ProcessLimits(TimeSpan.FromMinutes(5), MaxListingBytes, 256 * 1024);
        var result = BoundedProcess.Run("git", ListTreeArguments(_repoPath, commitOid), limits, null, GitCommand.BuildEnvironment());
        if (result.ExitCode != 0)
        {
            throw new VdiffException(IncompleteCloneMessage);
        }

        return new TreeListing(commitOid, ParseLsTree(result.Stdout));
    }

    /// <summary>
    /// Decides, from the listing alone, which entries are written and which are skipped and why. No disk
    /// access. An entry is judged in this order: path not UTF-8, <see cref="PathRules"/>, symlink, gitlink,
    /// not a blob, over the per-file limit. Of the entries left, a path equal to an earlier one (in ordinal
    /// path order) ignoring case, or a file whose path is another entry's directory, is a
    /// <see cref="ExportReasons.CaseCollision"/>, so a collision is decided here and never by the file
    /// system and can never overwrite (T-03-15). Unicode spellings of one name fold together only where
    /// <see cref="CanNormalise"/> is true, which it is not under InvariantGlobalization (unmet, see the
    /// 03-05 SUMMARY). The rest are ordered changed paths first, then
    /// source and project files, then the rest (ordinal path order within a tier) and taken until the byte
    /// or file budget would be passed: that entry and every later one are
    /// <see cref="ExportReasons.TotalTooLarge"/> (D-08). A skipped entry consumes no budget.
    /// </summary>
    internal static ExportPlan Plan(
        TreeListing listing, IReadOnlySet<string> priorityPaths, ExportLimits limits, bool isWindows)
    {
        var skipped = new List<ExportSkip>();
        var judged = new List<TreeEntry>();
        foreach (var entry in listing.Entries.OrderBy(e => e.Path, StringComparer.Ordinal))
        {
            var reason = Judge(entry, limits, isWindows);
            if (reason is null)
            {
                judged.Add(entry);
            }
            else
            {
                skipped.Add(new ExportSkip(entry.Path, reason));
            }
        }

        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var survivors = new List<TreeEntry>();
        foreach (var entry in judged)
        {
            var key = entry.Path.Normalize(NormalizationForm.FormC);
            var prefixes = DirectoryPrefixes(key);
            if (files.Contains(key) || directories.Contains(key) || prefixes.Any(files.Contains))
            {
                skipped.Add(new ExportSkip(entry.Path, ExportReasons.CaseCollision));
                continue;
            }

            files.Add(key);
            directories.UnionWith(prefixes);
            survivors.Add(entry);
        }

        // Changed paths first, then source and project files, then the rest, each tier in ordinal path
        // order; the budget flag is sticky, so the same tree and limits always skip the same files (D-08).
        var toWrite = new List<TreeEntry>();
        var totalBytes = 0L;
        var exhausted = false;
        foreach (var entry in survivors
            .OrderBy(e => Tier(e.Path, priorityPaths))
            .ThenBy(e => e.Path, StringComparer.Ordinal))
        {
            var size = entry.Size ?? 0;
            if (exhausted || totalBytes + size > limits.MaxTotalBytes || toWrite.Count >= limits.MaxFiles)
            {
                exhausted = true;
                skipped.Add(new ExportSkip(entry.Path, ExportReasons.TotalTooLarge));
                continue;
            }

            totalBytes += size;
            toWrite.Add(entry);
        }

        skipped.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
        return new ExportPlan(toWrite, skipped);
    }

    /// <summary>The extensions (with the dot, compared ignoring case) of the files Phase 3 treats as source or project files.</summary>
    public static readonly IReadOnlySet<string> TierOneExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".h", ".hpp", ".hh", ".hxx", ".inl", ".ipp", ".c", ".cc", ".cpp", ".cxx", ".cs",
        ".csproj", ".vcxproj", ".filters", ".props", ".targets", ".sln", ".slnx", ".yml", ".yaml",
    };

    const string PackagesConfigName = "packages.config";

    /// <summary>0 for a changed path, 1 for a source or project file, 2 for everything else.</summary>
    static int Tier(string path, IReadOnlySet<string> priorityPaths)
    {
        if (priorityPaths.Contains(path))
        {
            return 0;
        }

        var name = path[(path.LastIndexOf('/') + 1)..];
        var dot = name.LastIndexOf('.');
        return string.Equals(name, PackagesConfigName, StringComparison.OrdinalIgnoreCase)
            || (dot >= 0 && TierOneExtensions.Contains(name[dot..]))
                ? 1
                : 2;
    }

    /// <summary>
    /// True when <see cref="string.Normalize()"/> composes non-ASCII text. Under InvariantGlobalization (Phase 1
    /// C22, set in every project here) it does not: the call returns the text unchanged, so two Unicode
    /// spellings of one name stay distinct keys and only case folding applies to them. File creation uses
    /// <see cref="FileMode.CreateNew"/>, so nothing is overwritten either way (T-03-15).
    /// </summary>
    internal static bool CanNormalise { get; } = "é".Normalize(NormalizationForm.FormC).Length == 1;

    static List<string> DirectoryPrefixes(string path)
    {
        var prefixes = new List<string>();
        for (var slash = path.IndexOf('/'); slash >= 0; slash = path.IndexOf('/', slash + 1))
        {
            prefixes.Add(path[..slash]);
        }

        return prefixes;
    }

    /// <summary>An empty path set for a caller with no changed files (a test, or an export outside a diff).</summary>
    public static readonly IReadOnlySet<string> NoPriorityPaths = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// Writes the acceptable blobs of <paramref name="listing"/> under <paramref name="root"/> as
    /// <see cref="Plan"/> decides; each is read in chunks and written with <see cref="FileMode.CreateNew"/>.
    /// <paramref name="priorityPaths"/> (the changed paths) is required so no caller can drop the
    /// changed-files-first tier by omission. <paramref name="isWindows"/> picks the path rule set and
    /// defaults to this machine, so a test can drive both on any host.
    /// </summary>
    public ExportResult Export(
        TreeListing listing,
        string root,
        ExportLimits limits,
        IReadOnlySet<string> priorityPaths,
        int maxChunkEntries = DefaultChunkEntries,
        long maxChunkBytes = DefaultChunkBytes,
        bool? isWindows = null)
    {
        var plan = Plan(listing, priorityPaths, limits, isWindows ?? OperatingSystem.IsWindows());
        var skipped = new List<ExportSkip>(plan.Skipped);
        var accepted = plan.ToWrite;
        foreach (var entry in accepted)
        {
            GitObjectReader.RequireFullId(entry.Oid);
            if (entry.Oid.All(c => c == '0'))
            {
                throw new VdiffException("an all-zero blob id is never read");
            }
        }

        var rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var written = new Dictionary<string, long>(StringComparer.Ordinal);

        // Each distinct blob id is read once and written to every path that carries it.
        var pathsById = new Dictionary<string, List<TreeEntry>>(StringComparer.Ordinal);
        var order = new List<string>();
        foreach (var entry in accepted)
        {
            if (!pathsById.TryGetValue(entry.Oid, out var list))
            {
                pathsById[entry.Oid] = list = [];
                order.Add(entry.Oid);
            }

            list.Add(entry);
        }

        foreach (var chunk in Chunk(order, pathsById, Math.Max(1, maxChunkEntries), Math.Max(1, maxChunkBytes)))
        {
            ReadAndWriteChunk(chunk, pathsById, rootFull, written, skipped);
        }

        skipped.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));
        return new ExportResult(root, written, skipped);
    }

    static string? Judge(TreeEntry entry, ExportLimits limits, bool isWindows)
    {
        if (!entry.PathIsUtf8)
        {
            return ExportReasons.NonUtf8Path;
        }

        var pathReason = PathRules.Check(entry.Path, isWindows);
        if (pathReason is not null)
        {
            return pathReason;
        }

        if (entry.Mode == "120000")
        {
            return ExportReasons.Symlink;
        }

        if (entry.Mode == "160000")
        {
            return ExportReasons.Submodule;
        }

        if (entry.ObjectType != "blob" || entry.Size is null)
        {
            return ExportReasons.NotABlob;
        }

        return entry.Size > limits.MaxFileBytes ? ExportReasons.TooLarge : null;
    }

    static IEnumerable<List<string>> Chunk(
        List<string> order, Dictionary<string, List<TreeEntry>> pathsById, int maxEntries, long maxBytes)
    {
        var current = new List<string>();
        var bytes = 0L;
        foreach (var id in order)
        {
            var size = pathsById[id][0].Size ?? 0;
            if (current.Count > 0 && (current.Count >= maxEntries || bytes + size > maxBytes))
            {
                yield return current;
                current = [];
                bytes = 0;
            }

            current.Add(id);
            bytes += size;
        }

        if (current.Count > 0)
        {
            yield return current;
        }
    }

    void ReadAndWriteChunk(
        List<string> ids,
        Dictionary<string, List<TreeEntry>> pathsById,
        string rootFull,
        Dictionary<string, long> written,
        List<ExportSkip> skipped)
    {
        var content = ids.Sum(id => pathsById[id][0].Size ?? 0);
        var input = Encoding.ASCII.GetBytes(string.Concat(ids.Select(id => id + "\n")));
        var processLimits = new ProcessLimits(
            TimeSpan.FromMinutes(5), content + ids.Count * (long)PerObjectOutputOverhead + 4096, 256 * 1024);
        var batch = BoundedProcess.Run(
            "git", GitObjectReader.CatFileBatchArguments(_repoPath), processLimits, input, GitCommand.BuildEnvironment());
        if (batch.ExitCode != 0)
        {
            var tail = batch.StderrTail.Trim();
            throw new VdiffException(
                $"git cat-file --batch failed (exit {batch.ExitCode})" + (tail.Length > 0 ? ": " + (tail.Length > 500 ? tail[^500..] : tail) : "."));
        }

        var position = 0;
        foreach (var id in ids)
        {
            var headerEnd = Array.IndexOf(batch.Stdout, (byte)'\n', position);
            if (headerEnd < 0)
            {
                throw new VdiffException("unexpected output from 'git cat-file --batch'");
            }

            var header = Encoding.ASCII.GetString(batch.Stdout, position, headerEnd - position).TrimEnd('\r').Split(' ');
            position = headerEnd + 1;
            if (header.Length < 2 || !string.Equals(header[0], id, StringComparison.OrdinalIgnoreCase))
            {
                throw new VdiffException("unexpected output from 'git cat-file --batch'");
            }

            if (header[1] == "missing")
            {
                throw new VdiffException(IncompleteCloneMessage);
            }

            var expected = pathsById[id][0].Size ?? 0;
            if (header.Length != 3 || header[1] != "blob"
                || !long.TryParse(header[2], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var size)
                || size != expected || position + size + 1 > batch.Stdout.Length || batch.Stdout[position + size] != (byte)'\n')
            {
                throw new VdiffException("unexpected output from 'git cat-file --batch'");
            }

            foreach (var entry in pathsById[id])
            {
                if (WriteFile(rootFull, entry.Path, batch.Stdout, position, (int)size))
                {
                    written[entry.Path] = size;
                }
                else
                {
                    skipped.Add(new ExportSkip(entry.Path, ExportReasons.PathInvalidOnOs));
                }
            }

            position += (int)size + 1;
        }
    }

    /// <summary>
    /// Writes one file. The destination must resolve under the root (a path that does not is a
    /// failure, not a skip); a file the operating system refuses to create is reported as false.
    /// No link is ever created and an existing file is never replaced.
    /// </summary>
    static bool WriteFile(string rootFull, string relativePath, byte[] buffer, int offset, int count)
    {
        string destination;
        try
        {
            destination = Path.GetFullPath(Path.Combine(rootFull, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }

        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!destination.StartsWith(rootFull + Path.DirectorySeparatorChar, comparison))
        {
            throw new VdiffException("a tree path resolved outside the export directory");
        }

        FileStream stream;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            stream = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }

        try
        {
            using (stream)
            {
                stream.Write(buffer, offset, count);
            }

            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try
            {
                File.Delete(destination);
            }
            catch (Exception d) when (d is IOException or UnauthorizedAccessException)
            {
                // the file stays; the tree is deleted as a whole when the run ends
            }

            return false;
        }
    }
}
