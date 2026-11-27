using Vdiff.Core.Git;

namespace Vdiff.Core.Output;

/// <summary>
/// The temporary directory the exported trees live in, held for the run and deleted when it ends
/// unless the operator asked to keep it (D-05, D-06). The root is held through
/// <see cref="HeldDirectory"/> with the same judge as <c>--out</c>, so a location inside the
/// analysed repository or a protected directory is refused before anything is created; under it
/// are the two side directories <c>base</c> and <c>head</c>.
/// </summary>
public sealed class TreeWorkspace : IDisposable
{
    /// <summary>The name prefix of the directory the trees are created in.</summary>
    public const string DirectoryPrefix = "vdiff-trees-";

    const int DeleteAttempts = 5;

    readonly HeldDirectory _held;
    bool _finished;

    TreeWorkspace(HeldDirectory held)
    {
        _held = held;
        Root = held.Path;
        Roots = new TreeRoots(Path.Combine(Root, "base"), Path.Combine(Root, "head"));
    }

    /// <summary>The held directory the two side directories are under.</summary>
    public string Root { get; }

    public TreeRoots Roots { get; }

    /// <summary>
    /// Creates and holds <paramref name="resolvedRoot"/> (already resolved by the caller) and the
    /// <c>base</c> and <c>head</c> directories under it. <paramref name="findRefusal"/> returns the
    /// fixed refusal text for a final path that must not be used, or null.
    /// </summary>
    public static TreeWorkspace Create(string resolvedRoot, Func<string, string?> findRefusal)
    {
        var held = HeldDirectory.Create(resolvedRoot, findRefusal);
        var workspace = new TreeWorkspace(held);
        try
        {
            Directory.CreateDirectory(workspace.Roots.BaseRoot);
            Directory.CreateDirectory(workspace.Roots.HeadRoot);
            return workspace;
        }
        catch
        {
            workspace.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Ends the workspace. The hold is released first (a held directory cannot be deleted, and on
    /// Windows neither can its parent). With <paramref name="keep"/> the directory stays and the
    /// stdout line naming it is returned; otherwise it is deleted and null is returned, or a warning
    /// line when it could not be deleted. A second call does nothing and returns null.
    /// </summary>
    public string? Finish(bool keep)
    {
        if (_finished)
        {
            return null;
        }

        _finished = true;
        _held.Dispose();
        if (keep)
        {
            return $"vdiff: kept the exported trees in {Root}\n";
        }

        return Delete(Root) ? null : $"vdiff: warning: could not delete the exported trees in {Root}\n";
    }

    /// <summary>Deletes the trees and drops any warning.</summary>
    public void Dispose() => _ = Finish(false);

    /// <summary>
    /// Deletes a directory tree with the retry loop the test sandbox uses: five attempts, read-only
    /// attributes cleared, 100 ms apart, because a scanner or an indexer can hold a freshly written file.
    /// </summary>
    static bool Delete(string root)
    {
        for (var attempt = 0; attempt < DeleteAttempts; attempt++)
        {
            try
            {
                if (!Directory.Exists(root))
                {
                    return true;
                }

                foreach (var entry in Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories))
                {
                    File.SetAttributes(entry, FileAttributes.Normal);
                }

                Directory.Delete(root, recursive: true);
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100);
            }
        }

        return !Directory.Exists(root);
    }
}
