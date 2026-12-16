using System.Globalization;
using Vdiff.Core.Config;
using Vdiff.Core.Git;
using Vdiff.Core.Model;

namespace Vdiff.Core.Diff;

/// <summary>
/// Diffs two models into a <c>vdiff-diff/v1</c> diff (D-02, D-07). Types are matched by language and id
/// (D-17), so a <c>cpp</c> and a <c>csharp</c> type with the same id are two types that diff separately;
/// members are matched by key (name plus parameter text). A type or member only on the head side is
/// added, only on the base side is removed, and in both a changed access, signature or set of modifiers
/// (R-13) is a modified member. A changed parameter list is a different key, so it reads as one member
/// removed and one added; so does an overload or a cv-qualifier change. Unmatched members of a paired
/// type can be renamed when their name-independent signature uniquely matches. An exact-key member
/// without a structural change is body-changed if a Git hunk overlaps a declaration on either side.
/// Unchanged types are counted, not listed.
/// <para>
/// The v1 diff reports no type-level attribute change (D-20). A type matched by language and id is
/// modified only when its bases or its members differ; a change to its <c>access</c>, <c>modifiers</c>,
/// <c>partial</c> or <c>files</c> alone leaves it unchanged, counted and not listed, and
/// <see cref="TypeDiff"/> carries no before and after pair for them.
/// </para>
/// <para>
/// Remaining types of the same language and kind can match as reciprocal, uniquely best renames
/// under the effective rename profile (R-14). Edges use their written identity after normalizing
/// the base endpoints of accepted type renames; resolution changes and endpoint renames are distinct.
/// </para>
/// <para>
/// The result never depends on the order of the input: every list is ordered with a total ordinal
/// order (C39), and when two entries share a key the first in that order is the one compared. The
/// model builder already makes ids unique with a path suffix (<c>#path</c>, and <c>@n</c> for a repeat
/// inside one file, D-21), so that case only arises for hand-built models.
/// </para>
/// </summary>
public static class ModelDiffer
{
    /// <summary>
    /// The one fixed warning for a run that excluded files because one side could not be read (D-11). It says
    /// what the exclusion cannot promise: a type that moved out of an excluded file can still be misjudged.
    /// </summary>
    public const string ExcludedFilesWarning =
        "some files were excluded from both models because one side could not be read; a type moved out of an excluded file can still show as added or removed";

    public static DiffFile Diff(ModelFile baseModel, ModelFile headModel) =>
        Diff(baseModel, headModel, null, [], TypeRenameProfile.Default, []);

    internal static DiffFile Diff(BuiltModel baseModel, BuiltModel headModel, ChangeSet changes,
        TypeRenameProfile? renameProfile = null, IReadOnlyList<PackageDiff>? packages = null)
    {
        var (baseHunks, headHunks) = IndexHunks(changes);
        return Diff(baseModel.Model, headModel.Model,
            new BodyEvidence(new BodySide(baseModel, baseHunks), new BodySide(headModel, headHunks)),
            changes.Renames, renameProfile ?? TypeRenameProfile.Default, packages ?? []);
    }

    static DiffFile Diff(ModelFile baseModel, ModelFile headModel, BodyEvidence? body,
        IReadOnlyList<RenamePair> gitRenames, TypeRenameProfile renameProfile, IReadOnlyList<PackageDiff> packages)
    {
        var baseTypes = Index(baseModel.Types, TypeKey, Canonical.Types);
        var headTypes = Index(headModel.Types, TypeKey, Canonical.Types);
        var renames = TypeRenameMatcher.Match(baseTypes, headTypes, body?.Base.Model.Namespaces,
            body?.Head.Model.Namespaces, gitRenames, renameProfile);
        var renamedBaseKeys = renames.Select(r => TypeKey(r.Before)).ToHashSet(StringComparer.Ordinal);
        var renamesByHeadKey = renames.ToDictionary(r => TypeKey(r.After), StringComparer.Ordinal);
        var keys = baseTypes.Keys.Concat(headTypes.Keys).Distinct(StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal);

        var changed = new List<TypeDiff>();
        var unchanged = 0;
        foreach (var key in keys)
        {
            if (renamedBaseKeys.Contains(key))
            {
                continue;
            }

            if (renamesByHeadKey.TryGetValue(key, out var rename))
            {
                changed.Add(DiffType(rename.Before, rename.After, body) with
                {
                    State = States.Renamed,
                    RenamedFrom = new RenameSource(rename.Before.Id, rename.Before.Fqn),
                    Rename = rename.Score,
                });
                continue;
            }

            baseTypes.TryGetValue(key, out var before);
            headTypes.TryGetValue(key, out var after);
            var diff = DiffType(before, after, body);
            if (diff.State == States.Unchanged)
            {
                unchanged++;
            }
            else
            {
                changed.Add(diff);
            }
        }

        var (edges, edgeCounts) = EdgeDiffer.Compare(baseModel.Edges, headModel.Edges, renames);
        var members = changed.SelectMany(t => t.Members).ToList();
        var summary = new DiffSummary(
            new TypeCounts(
                changed.Count(t => t.State == States.Added),
                changed.Count(t => t.State == States.Removed),
                changed.Count(t => t.State == States.Modified),
                renames.Count,
                unchanged),
            new MemberCounts(
                members.Count(m => m.State == States.Added),
                members.Count(m => m.State == States.Removed),
                members.Count(m => m.State == States.Modified),
                members.Count(m => m.State == States.Renamed),
                members.Count(m => m.State == States.BodyChanged)),
            edgeCounts,
            new UnmodelledCounts(baseModel.Unmodelled.Count, headModel.Unmodelled.Count));

        var warnings = new List<string>();
        AddWarnings(warnings, "base", baseModel);
        AddWarnings(warnings, "head", headModel);

        // Once, whatever the number of excluded files; the per-side counts above already report how many.
        if (baseModel.Unmodelled.Concat(headModel.Unmodelled).Any(u => ExclusionReasons.IsSideCoded(u.Reason)))
        {
            warnings.Add(ExcludedFilesWarning);
        }

        return Canonical.Canonicalise(new DiffFile(DiffFile.SchemaName, summary, warnings, packages, changed, edges));
    }

    static string TypeKey(TypeModel type) => type.Language + '\u0000' + type.Id;

    static TypeDiff DiffType(TypeModel? before, TypeModel? after, BodyEvidence? body)
    {
        if (before is null && after is not null)
        {
            return new TypeDiff(
                after.Language, after.Id, after.Fqn, after.Kind, States.Added, null, after.File, null, null,
                new BaseChanges(Sorted(after.Bases), []),
                after.Members.OrderBy(m => m, Canonical.Members).Select(Added).ToList());
        }

        if (before is not null && after is null)
        {
            return new TypeDiff(
                before.Language, before.Id, before.Fqn, before.Kind, States.Removed, before.File, null, null, null,
                new BaseChanges([], Sorted(before.Bases)),
                before.Members.OrderBy(m => m, Canonical.Members).Select(Removed).ToList());
        }

        var b = before!;
        var a = after!;
        var basesAdded = Sorted(a.Bases.Except(b.Bases, StringComparer.Ordinal));
        var basesRemoved = Sorted(b.Bases.Except(a.Bases, StringComparer.Ordinal));

        var beforeMembers = Index(b.Members, m => m.Key, Canonical.Members);
        var afterMembers = Index(a.Members, m => m.Key, Canonical.Members);
        var memberRenames = MemberRenameMatcher.Match(a.Language, beforeMembers, afterMembers);
        var renamedKeys = memberRenames.Values.Select(m => m.Before.Key).ToHashSet(StringComparer.Ordinal);
        var memberKeys = beforeMembers.Keys.Concat(afterMembers.Keys).Distinct(StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal);
        var memberDiffs = new List<MemberDiff>();
        foreach (var key in memberKeys)
        {
            if (renamedKeys.Contains(key))
            {
                continue;
            }

            if (memberRenames.TryGetValue(key, out var rename))
            {
                memberDiffs.Add(new MemberDiff(key, rename.After.Name, States.Renamed,
                    rename.Before.Access, rename.After.Access, rename.Before.Signature, rename.After.Signature,
                    Sorted(rename.Before.Modifiers), Sorted(rename.After.Modifiers), rename.Before.Key));
                continue;
            }

            beforeMembers.TryGetValue(key, out var mb);
            afterMembers.TryGetValue(key, out var ma);
            if (mb is null)
            {
                memberDiffs.Add(Added(ma!));
            }
            else if (ma is null)
            {
                memberDiffs.Add(Removed(mb));
            }
            else
            {
                var beforeModifiers = Sorted(mb.Modifiers);
                var afterModifiers = Sorted(ma.Modifiers);
                var structural = !string.Equals(mb.Kind, ma.Kind, StringComparison.Ordinal)
                                 || !string.Equals(mb.Access, ma.Access, StringComparison.Ordinal)
                                 || !string.Equals(mb.Signature, ma.Signature, StringComparison.Ordinal)
                                 || !beforeModifiers.SequenceEqual(afterModifiers, StringComparer.Ordinal);
                var memberState = structural ? States.Modified :
                    body is not null && (body.Base.Overlaps(b, key) || body.Head.Overlaps(a, key)) ? States.BodyChanged : null;
                if (memberState is not null)
                {
                    memberDiffs.Add(new MemberDiff(
                        key, ma.Name, memberState, mb.Access, ma.Access, mb.Signature, ma.Signature,
                        beforeModifiers, afterModifiers, null));
                }
            }
        }

        // D-20: a type is modified by its bases or members only; its access, modifiers, partial and files are not compared.
        var state = basesAdded.Count > 0 || basesRemoved.Count > 0 || memberDiffs.Count > 0 ? States.Modified : States.Unchanged;
        return new TypeDiff(
            a.Language, a.Id, a.Fqn, a.Kind, state, b.File, a.File, null, null,
            new BaseChanges(basesAdded, basesRemoved), memberDiffs);
    }

    readonly record struct LineRange(long Start, long End);

    sealed record BodyEvidence(BodySide Base, BodySide Head);

    sealed record BodySide(BuiltModel Model, Dictionary<string, LineRange[]> Hunks)
    {
        public bool Overlaps(TypeModel type, string key)
        {
            if (!Model.MemberLocations.TryGetValue((type.Language, type.Id, key), out var declarations))
            {
                return false;
            }

            foreach (var declaration in declarations)
            {
                if (!Hunks.TryGetValue(declaration.Path, out var ranges))
                {
                    continue;
                }

                // Find the first disjoint interval that can reach the declaration.
                var first = 0;
                var past = ranges.Length;
                while (first < past)
                {
                    var mid = first + (past - first) / 2;
                    if (ranges[mid].End < declaration.Span.StartLine)
                    {
                        first = mid + 1;
                    }
                    else
                    {
                        past = mid;
                    }
                }

                if (first < ranges.Length && ranges[first].Start <= declaration.Span.EndLine)
                {
                    return true;
                }
            }

            return false;
        }
    }

    static (Dictionary<string, LineRange[]> Base, Dictionary<string, LineRange[]> Head) IndexHunks(ChangeSet changes)
    {
        var byPair = new Dictionary<(string? Base, string? Head), IReadOnlyList<Hunk>>();
        foreach (var file in changes.Hunks)
        {
            byPair.TryAdd((file.BaseOid, file.HeadOid), file.Hunks);
        }

        var normalized = new Dictionary<(string? Base, string? Head), (LineRange[] Base, LineRange[] Head)>();
        var basePaths = new Dictionary<string, HashSet<LineRange[]>>(StringComparer.Ordinal);
        var headPaths = new Dictionary<string, HashSet<LineRange[]>>(StringComparer.Ordinal);
        foreach (var change in changes.Entries)
        {
            var pair = (change.BaseOid, change.HeadOid);
            if (!normalized.TryGetValue(pair, out var ranges))
            {
                if (!byPair.TryGetValue(pair, out var hunks))
                {
                    continue;
                }

                ranges = (
                    MergeRanges(hunks.Where(h => h.OldCount > 0).Select(h => Range(h.OldStart, h.OldCount))),
                    MergeRanges(hunks.Where(h => h.NewCount > 0).Select(h => Range(h.NewStart, h.NewCount))));
                normalized.Add(pair, ranges);
            }

            AddRanges(basePaths, change.BasePath, ranges.Base);
            AddRanges(headPaths, change.Path, ranges.Head);
        }

        return (ByPath(basePaths), ByPath(headPaths));
    }

    static LineRange Range(int start, int count) => new(start, (long)start + count - 1);

    static void AddRanges(Dictionary<string, HashSet<LineRange[]>> paths, string path, LineRange[] ranges)
    {
        if (ranges.Length == 0)
        {
            return;
        }

        if (!paths.TryGetValue(path, out var sources))
        {
            sources = [];
            paths.Add(path, sources);
        }

        sources.Add(ranges);
    }

    static Dictionary<string, LineRange[]> ByPath(Dictionary<string, HashSet<LineRange[]>> paths) =>
        paths.ToDictionary(p => p.Key, p => p.Value.Count == 1 ? p.Value.Single() : MergeRanges(p.Value.SelectMany(r => r)),
            StringComparer.Ordinal);

    static LineRange[] MergeRanges(IEnumerable<LineRange> ranges)
    {
        var merged = new List<LineRange>();
        foreach (var range in ranges.OrderBy(r => r.Start).ThenBy(r => r.End))
        {
            if (merged.Count == 0 || range.Start > merged[^1].End + 1)
            {
                merged.Add(range);
            }
            else if (range.End > merged[^1].End)
            {
                merged[^1] = merged[^1] with { End = range.End };
            }
        }

        return [.. merged];
    }

    static MemberDiff Added(MemberModel m) =>
        new(m.Key, m.Name, States.Added, null, m.Access, null, m.Signature, null, Sorted(m.Modifiers), null);

    static MemberDiff Removed(MemberModel m) =>
        new(m.Key, m.Name, States.Removed, m.Access, null, m.Signature, null, Sorted(m.Modifiers), null, null);

    static List<string> Sorted(IEnumerable<string> values) =>
        values.OrderBy(v => v, StringComparer.Ordinal).ToList();

    /// <summary>
    /// Per side, in a fixed order: files with parse errors, files not modelled, then each repeated
    /// definition. Nothing is written for a zero count. <see cref="Canonical"/> sorts the whole list ordinally.
    /// </summary>
    static void AddWarnings(List<string> warnings, string side, ModelFile model)
    {
        var withErrors = model.Files.Count(f => f.ErrorNodes > 0);
        if (withErrors > 0)
        {
            warnings.Add(string.Create(CultureInfo.InvariantCulture, $"{side}: {withErrors} file(s) with parse errors"));
        }

        if (model.Unmodelled.Count > 0)
        {
            warnings.Add(string.Create(CultureInfo.InvariantCulture, $"{side}: {model.Unmodelled.Count} file(s) not modelled"));
        }

        foreach (var duplicate in model.Duplicates.OrderBy(d => d, StringComparer.Ordinal))
        {
            warnings.Add($"{side}: duplicate {duplicate}");
        }
    }

    /// <summary>
    /// Keyed lookup in canonical order in which the first entry wins, so a repeated key can neither
    /// throw nor depend on the order of the input.
    /// </summary>
    static Dictionary<string, T> Index<T>(IEnumerable<T> items, Func<T, string> key, IComparer<T> order)
    {
        var index = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (var item in items.OrderBy(i => i, order))
        {
            index.TryAdd(key(item), item);
        }

        return index;
    }
}
