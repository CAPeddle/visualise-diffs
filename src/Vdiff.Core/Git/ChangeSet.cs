namespace Vdiff.Core.Git;

/// <summary>
/// What one side of a change holds, judged by its git mode: regular files are 100644 and 100755,
/// a symlink is 120000 and a submodule (gitlink) is 160000. A side that is not <see cref="Regular"/>
/// and not <see cref="Absent"/> is unreadable as source but present: a regular file that becomes a
/// symlink is never read as deleted (research Pitfall 2).
/// </summary>
public enum SideKind
{
    Absent,
    Regular,
    Symlink,
    Submodule,
}

/// <summary>
/// One changed path between two commits. <paramref name="Path"/> is the path in the head tree (the
/// base tree for a deletion); <paramref name="OldPath"/> is set only for a git rename and names the
/// base side's path. A side that is <see cref="SideKind.Absent"/> has a null blob id; every other side
/// keeps its own. <paramref name="RenameScore"/> is git's similarity percentage for a rename.
/// </summary>
public sealed record ChangeEntry(
    string Path,
    string? OldPath,
    SideKind BaseKind,
    SideKind HeadKind,
    string? BaseOid,
    string? HeadOid,
    int? RenameScore)
{
    /// <summary>The path to read the base side at: the old path of a rename, otherwise <see cref="Path"/>.</summary>
    public string BasePath => OldPath ?? Path;
}

/// <summary>A rename git found, with its similarity score as a percentage (50 to 100).</summary>
public sealed record RenamePair(string OldPath, string NewPath, int ScorePercent);

/// <summary>
/// A zero-context line range on both sides. A count of 0 on one side means a pure insertion or
/// deletion: that side's start is the position after which the other side's lines belong (an old
/// start of 0 is the top of the file).
/// </summary>
public sealed record Hunk(int OldStart, int OldCount, int NewStart, int NewCount);

/// <summary>The hunks of one file, keyed by the blob ids of its two sides (a null id is an absent side).</summary>
public sealed record FileHunks(string? BaseOid, string? HeadOid, IReadOnlyList<Hunk> Hunks);

/// <summary>
/// Every changed path between two commits whatever its scope (D-20), the rename pairs git found,
/// the paths that could not be modelled, and the whitespace-blind hunks of each changed file. These
/// are internal records (D-18): no output file carries them. Entries, renames and unmodelled paths
/// are in ordinal path order; hunks in each file are in old-start order.
/// </summary>
/// <param name="RenameLimitHit">True when git stopped rename detection at its limit, so some renames are plain deletions and additions.</param>
public sealed record ChangeSet(
    IReadOnlyList<ChangeEntry> Entries,
    IReadOnlyList<RenamePair> Renames,
    IReadOnlyList<UnmodelledFile> Unmodelled,
    bool RenameLimitHit,
    IReadOnlyList<FileHunks> Hunks)
{
    /// <summary>
    /// The hunks of a change, found by its base and head blob ids and never by a path parsed from a
    /// patch header (research Pattern 1). Empty for a change with no hunk: a whitespace-only change,
    /// a mode-only change or an identical rename.
    /// </summary>
    public IReadOnlyList<Hunk> HunksFor(ChangeEntry entry)
    {
        foreach (var file in Hunks)
        {
            if (string.Equals(file.BaseOid, entry.BaseOid, StringComparison.Ordinal)
                && string.Equals(file.HeadOid, entry.HeadOid, StringComparison.Ordinal))
            {
                return file.Hunks;
            }
        }

        return [];
    }
}
