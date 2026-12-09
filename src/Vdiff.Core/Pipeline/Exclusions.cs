using Vdiff.Core.Git;
using Vdiff.Core.Model;
using Vdiff.Core.Scope;

namespace Vdiff.Core.Pipeline;

/// <summary>
/// Which in-scope files are excluded from both models (D-11). A file that cannot be read on one side
/// (a symlink or submodule there, over the per-file limit, path-unsafe or illegal on the operating system,
/// a case collision, left out by the total limit) is excluded from both models and listed as unmodelled
/// in both, with its reason and the side in the code (<see cref="ExclusionReasons"/>). Excluded paths are
/// listed in both models so the per-side counts match and no one-sided gap becomes an added or removed type.
/// </summary>
public static class Exclusions
{
    /// <summary>
    /// The entries to list as unmodelled in both models, in ordinal path order, one per path:
    /// <list type="number">
    /// <item>Every changed entry with an unreadable side (a side counts only when its path is in scope, because
    /// an out-of-scope side is never read). Both paths of a rename pair are listed, with the code of the side
    /// that could not be read: the side is Base when only the base side has a reason, Head when only the head
    /// side has one, Both when both do, and the reason is the head side's when it has one.</item>
    /// <item>Every other in-scope path either export left out, changed or not (D-07, D-08), because a path
    /// missing from one tree would otherwise come back as a false added or removed type once a later phase
    /// extracts the whole repository. The side is Base when only the base export skipped it, Head when only the
    /// head export did, Both when both did.</item>
    /// </list>
    /// A path that is not valid UTF-8 keeps the unprefixed <see cref="ExportReasons.NonUtf8Path"/> code: it
    /// cannot be told apart by side, and the change set already lists it that way.
    /// </summary>
    public static IReadOnlyList<UnmodelledFile> Build(
        ChangeSet changes, ExportResult baseExport, ExportResult headExport, ScopeFilter scope)
    {
        var listed = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var entry in changes.Entries)
        {
            var baseInScope = scope.IsInScope(entry.BasePath);
            var headInScope = scope.IsInScope(entry.Path);
            if (!baseInScope && !headInScope)
            {
                continue;
            }

            var baseReason = baseInScope ? SideReason(entry.BaseKind, entry.BasePath, baseExport) : null;
            var headReason = headInScope ? SideReason(entry.HeadKind, entry.Path, headExport) : null;
            if (baseReason is null && headReason is null)
            {
                continue;
            }

            var code = CodeFor(baseReason, headReason);
            foreach (var path in new[] { entry.BasePath, entry.Path }.Distinct(StringComparer.Ordinal))
            {
                if (scope.IsInScope(path))
                {
                    List(listed, path, code);
                }
            }
        }

        var baseSkips = SkipsByPath(baseExport);
        var headSkips = SkipsByPath(headExport);
        foreach (var path in baseSkips.Keys.Concat(headSkips.Keys).Distinct(StringComparer.Ordinal))
        {
            if (listed.ContainsKey(path) || !scope.IsInScope(path))
            {
                continue;
            }

            baseSkips.TryGetValue(path, out var baseReason);
            headSkips.TryGetValue(path, out var headReason);
            List(listed, path, CodeFor(baseReason, headReason));
        }

        return [.. listed
            .OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => new UnmodelledFile(p.Key, p.Value))];
    }

    /// <summary>
    /// The skips of one export by path. Two different non-UTF-8 paths can decode to the same lossy text, so
    /// a repeated path keeps its ordinally first reason instead of throwing.
    /// </summary>
    static Dictionary<string, string> SkipsByPath(ExportResult export)
    {
        var skips = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var skip in export.Skipped)
        {
            if (!skips.TryGetValue(skip.Path, out var existing) || string.CompareOrdinal(skip.Reason, existing) < 0)
            {
                skips[skip.Path] = skip.Reason;
            }
        }

        return skips;
    }

    /// <summary>The reason one side of a change cannot be read, or null when it can (or is absent).</summary>
    static string? SideReason(SideKind kind, string path, ExportResult export) => kind switch
    {
        SideKind.Symlink => ExportReasons.Symlink,
        SideKind.Submodule => ExportReasons.Submodule,
        SideKind.Regular => export.Written.ContainsKey(path) ? null : export.ReasonFor(path),
        _ => null,
    };

    /// <summary>
    /// The side-coded reason for the two sides' reasons, at least one of which is not null. Export skips and an
    /// extractor's parse failures (<c>parse-timeout</c>, <c>parse-error</c>) share this one rule, so head's reason
    /// wins when both sides fail.
    /// </summary>
    internal static string CodeFor(string? baseReason, string? headReason)
    {
        var reason = headReason ?? baseReason!;
        if (reason == ExportReasons.NonUtf8Path)
        {
            return reason;
        }

        var side = baseReason is not null && headReason is not null
            ? ExclusionReasons.Both
            : headReason is not null ? ExclusionReasons.Head : ExclusionReasons.Base;
        return ExclusionReasons.Code(side, reason);
    }

    /// <summary>Lists a path once; when it is listed twice the ordinally first code wins.</summary>
    static void List(Dictionary<string, string> listed, string path, string code)
    {
        if (!listed.TryGetValue(path, out var existing) || string.CompareOrdinal(code, existing) < 0)
        {
            listed[path] = code;
        }
    }
}
