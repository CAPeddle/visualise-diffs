using Vdiff.Core.Config;
using Vdiff.Core.Diff;
using Vdiff.Core.Extraction;
using Vdiff.Core.Git;
using Vdiff.Core.Model;
using Vdiff.Core.Scope;

namespace Vdiff.Core.Pipeline;

/// <summary>
/// The outputs of one run. <paramref name="Changes"/> carries the change list, git's rename pairs and the
/// whitespace-blind hunks as internal records; the differ uses them without exposing them in output (D-18).
/// <paramref name="BaseExport"/> and <paramref name="HeadExport"/> are what each side's export wrote and
/// skipped; the command line counts the skips outside the analysed scope from them.
/// <paramref name="Config"/> is the effective configuration (the base commit's <c>.visualise-diffs.yml</c>
/// merged with the command line) and <paramref name="Scope"/> the scope built from it.
/// <paramref name="Notes"/> are fixed-text stdout lines (LF-terminated, no paths) the command line prints after the run.
/// </summary>
public sealed record PipelineResult(
    ModelFile Base,
    ModelFile Head,
    DiffFile Diff,
    RunMeta Meta,
    ChangeSet Changes,
    ExportResult BaseExport,
    ExportResult HeadExport,
    EffectiveConfig Config,
    ScopeFilter Scope,
    IReadOnlyList<string> Notes);

/// <summary>
/// The tracer pipeline (D-10): both trees are listed and exported into the given tree roots, the
/// changed in-scope files of each side are read from that side's exported tree (a renamed file's base
/// side at its old path, its head side at its new path), one sidecar call
/// per commit builds a model per side, and the differ compares them. File content reaches the
/// sidecar only through the exported trees (D-01, D-03). The pipeline resolves no ids and writes
/// only into the tree roots it is given, never into the repository, so a test can drive it
/// without the command line.
/// <para>
/// Its settings come from <c>.visualise-diffs.yml</c> in the base commit's exported tree, read right after
/// the base export and merged with the command line's lists (D-03, D-05). The head tree never reaches the
/// settings, so a PR cannot change how its own diff is drawn. In pull request mode the base tree is the
/// comparison base the history step selected, so a config change on the target branch after that base takes
/// effect on the next pull request.
/// </para>
/// </summary>
public static class TracerPipeline
{
    /// <summary>The most bytes of source one side may send to the sidecar (Phase 1 C20); later files become unmodelled.</summary>
    public const long MaxSidecarInputBytes = 256L * 1024 * 1024;

    /// <param name="extractors">
    /// The registered extractors in registration order. Each claims file extensions; a path goes to the first
    /// registered extractor that claims it, and the scope's extension set is the union of all of them.
    /// </param>
    /// <param name="budgetSettings">
    /// The soft and hard extraction limits (D-02); null reads <c>VDIFF_EXTRACT_SOFT_SECONDS</c> and
    /// <c>VDIFF_EXTRACT_HARD_SECONDS</c> from the process environment. One budget starts before the first extractor
    /// and both sides of every extractor share it.
    /// </param>
    public static PipelineResult Run(
        GitObjectReader reader,
        TreeExporter exporter,
        string baseId,
        string headId,
        TreeRoots roots,
        IReadOnlyList<string> cliInclude,
        IReadOnlyList<string> cliBlank,
        IReadOnlyList<IExtractor> extractors,
        long maxSidecarInputBytes = MaxSidecarInputBytes,
        int renameLimit = GitObjectReader.DefaultRenameLimit,
        BudgetSettings? budgetSettings = null)
    {
        // The extraction limits (D-02) are read first, so an invalid operator setting fails the run before any git work.
        var limits = budgetSettings ?? BudgetSettings.FromEnvironment();

        // Both trees first, so a missing object fails the run before any diff or extraction (D-10).
        var baseListing = exporter.List(baseId);
        var headListing = exporter.List(headId);

        var changes = reader.ListChanges(baseId, headId, renameLimit);

        // Every changed path, in every scope (D-20), is exported before any unchanged file when a size or
        // count limit bites (D-08); a rename contributes both of its paths.
        // The config path is a priority path too, so a size or count limit never skips it ahead of unchanged files.
        var priorityPaths = new HashSet<string>(StringComparer.Ordinal) { ConfigLoader.FileName };
        foreach (var entry in changes.Entries)
        {
            priorityPaths.Add(entry.Path);
            if (entry.OldPath is not null)
            {
                priorityPaths.Add(entry.OldPath);
            }
        }

        var baseExport = exporter.Export(baseListing, roots.BaseRoot, ExportLimits.Default, priorityPaths);
        var headExport = exporter.Export(headListing, roots.HeadRoot, ExportLimits.Default, priorityPaths);

        // D-03: the settings come from the base tree only. A config that is in the base tree but was not exported
        // fails here (D-04); the head tree's copy, if any, is never read.
        var loaded = ConfigLoader.Load(baseListing, baseExport, cliInclude, cliBlank);
        var config = loaded.Config;
        IReadOnlyList<PackageDiff> packages = config.PackageRules.Count == 0 ? [] :
            PackagePinReader.Compare(config.PackageRules, baseListing, baseExport, headListing, headExport);
        var scope = new ScopeFilter(config, [.. extractors.SelectMany(e => e.Extensions)]);
        var notes = new List<string>();
        if (loaded.Note is not null)
        {
            notes.Add(loaded.Note);
        }

        // R-03: the changed files a scope rule took out are counted, never listed (counts and rule names only).
        var exclusionLine = DefaultExclusions.ExclusionLine(CountRuleExclusions(changes, scope));
        if (exclusionLine.Length > 0)
        {
            notes.Add(exclusionLine);
        }

        // Only changed, in-scope files are extracted, each side from its own exported tree (D-10).
        // A side is read only when it is a regular file in scope, at its own path: a rename's base side at the
        // old path, its head side at the new one, so the result equals the delete-plus-add view. A regular-to-
        // regular change with one path and one blob is a mode change with nothing to re-extract.
        var extractable = changes.Entries.Where(e => !IsModeOnlyChange(e)).ToList();

        // A file that cannot be read on one side is excluded from both models (D-11), so none of its types
        // can read as added or removed. Excluded paths leave both sides' candidates.
        var exclusions = Exclusions.Build(changes, baseExport, headExport, scope);
        var excluded = new HashSet<string>(exclusions.Select(e => e.Path), StringComparer.Ordinal);

        var baseSelection = SelectWithinBudget(
            baseExport,
            extractable.Where(e => e.BaseKind == SideKind.Regular && scope.IsInScope(e.BasePath)).Select(e => e.BasePath)
                .Where(p => !excluded.Contains(p)),
            maxSidecarInputBytes);
        var headSelection = SelectWithinBudget(
            headExport,
            extractable.Where(e => e.HeadKind == SideKind.Regular && scope.IsInScope(e.Path)).Select(e => e.Path)
                .Where(p => !excluded.Contains(p)),
            maxSidecarInputBytes);

        // A file the sidecar budget left out on either side joins the exclusions too (D-11), and so does the
        // other path of its rename pair: left in, the other side would still model it and read as a removal
        // or an addition. Both sides' skips are decided before either side is read, then removed once; the
        // other side's budget is not recomputed, so a file kept in one budget only looks costlier than it ends up.
        var budgetExcluded = BudgetExclusions(changes, scope, baseSelection.Skipped, headSelection.Skipped);
        excluded.UnionWith(budgetExcluded.Select(e => e.Path));

        // A path git could not give as UTF-8 cannot be told apart by side, so it is unmodelled on both.
        var pathLevel = changes.Unmodelled.Where(u => scope.IsInScope(u.Path));

        // The same list for both models, so the two list the same entries (an extractor's own parse
        // timeouts and errors join it once both sides are extracted, below).
        var unmodelled = MergeByPath([.. pathLevel, .. exclusions, .. budgetExcluded]);

        // Each side's paths go to the first registered extractor that claims their extension; every
        // extractor sees both sides at once (Pitfall 12) and shares the one run budget, started here.
        using var budget = limits.Start();
        var baseAccepted = baseSelection.Accepted.Where(p => !excluded.Contains(p)).ToList();
        var headAccepted = headSelection.Accepted.Where(p => !excluded.Contains(p)).ToList();
        var baseParts = new List<ExtractorOutput>();
        var headParts = new List<ExtractorOutput>();
        for (var i = 0; i < extractors.Count; i++)
        {
            var (baseOutput, headOutput) = extractors[i].Extract(
                SideFor("base", baseExport, ClaimedBy(extractors, i, baseAccepted), config, scope, budget),
                SideFor("head", headExport, ClaimedBy(extractors, i, headAccepted), config, scope, budget));
            baseParts.Add(baseOutput);
            headParts.Add(headOutput);
        }

        // Run notes in registration order, base side first; a line already given is dropped.
        foreach (var line in baseParts.Concat(headParts).SelectMany(p => p.Notes))
        {
            if (!notes.Contains(line, StringComparer.Ordinal))
            {
                notes.Add(line);
            }
        }

        // A path an extractor gave up on at either commit is excluded from both models (999.2, R-09). This
        // runs once, after every extractor returned both sides and before any model is built, so no model is
        // built from a half-reconciled pair. The coded entries join the shared list; the builder then adds
        // only the extractors' other, non-parse unmodelled entries.
        var parseExcluded = ExcludeParseFailures(changes, scope, baseParts, headParts);

        // The same list for both models, so the two list the same entries.
        var unmodelledEntries = MergeByPath([.. unmodelled, .. parseExcluded])
            .Select(u => new UnmodelledEntry(u.Path, u.Reason)).ToList();

        // Every writer and the differ read canonical order (R-23).
        var baseModel = ModelBuilder.BuildWithEvidence(baseParts, unmodelledEntries);
        var headModel = ModelBuilder.BuildWithEvidence(headParts, unmodelledEntries);

        // Versions come from the extractors' own run records, not from the model, so the model can drop
        // them without this code changing.
        var meta = new RunMeta(
            RunMeta.SchemaName,
            RunMeta.CurrentVdiffVersion,
            baseId,
            headId,
            [.. extractors.Select(e => e.Run)]);

        return new PipelineResult(
            baseModel.Model, headModel.Model, ModelDiffer.Diff(baseModel, headModel, changes, config.RenameType, packages), meta, changes,
            baseExport, headExport, config, scope, notes);
    }

    /// <summary>
    /// How many changed files each scope rule excluded. A changed file counts once, under the rule that excluded
    /// its head side or, when that side is not excluded, its base side; a mode-only change is not extracted and
    /// is not counted.
    /// </summary>
    static Dictionary<string, int> CountRuleExclusions(ChangeSet changes, ScopeFilter scope)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var entry in changes.Entries.Where(e => !IsModeOnlyChange(e)))
        {
            var rule = (entry.HeadKind == SideKind.Regular ? scope.Decide(entry.Path).Rule : null)
                ?? (entry.BaseKind == SideKind.Regular ? scope.Decide(entry.BasePath).Rule : null);
            if (rule is not null)
            {
                counts[rule] = counts.GetValueOrDefault(rule) + 1;
            }
        }

        return counts;
    }

    static bool IsModeOnlyChange(ChangeEntry entry) =>
        entry.OldPath is null
        && entry.BaseKind == SideKind.Regular
        && entry.HeadKind == SideKind.Regular
        && string.Equals(entry.BaseOid, entry.HeadOid, StringComparison.Ordinal);

    /// <summary>
    /// Ordinal path order and a sticky budget flag: once one file would pass the budget it and every later
    /// file are skipped, so one large change cannot make the sidecar refuse the whole run (C20). Every path
    /// given is a candidate that <see cref="Exclusions"/> found readable, so it is in the export's
    /// written set; one that is not is an invariant break and fails the run.
    /// </summary>
    static (List<string> Accepted, List<string> Skipped) SelectWithinBudget(
        ExportResult export, IEnumerable<string> candidates, long maxSidecarInputBytes)
    {
        var accepted = new List<string>();
        var skipped = new List<string>();
        var total = 0L;
        var budgetExhausted = false;
        foreach (var path in candidates.OrderBy(p => p, StringComparer.Ordinal))
        {
            if (!export.Written.TryGetValue(path, out var size))
            {
                throw new VdiffException("a changed file is missing from the exported tree");
            }

            if (budgetExhausted || total + size > maxSidecarInputBytes)
            {
                budgetExhausted = true;
                skipped.Add(path);
            }
            else
            {
                total += size;
                accepted.Add(path);
            }
        }

        return (accepted, skipped);
    }

    /// <summary>
    /// The exclusions for the files each side's sidecar budget left out: the side's own path with the
    /// side-coded <see cref="ExportReasons.TotalTooLarge"/>, and the other path of its rename pair with the
    /// same code, which is Both for a path both sides left out.
    /// </summary>
    static List<UnmodelledFile> BudgetExclusions(
        ChangeSet changes, ScopeFilter scope, IReadOnlyList<string> baseSkipped, IReadOnlyList<string> headSkipped)
    {
        var partners = RenamePartners(changes);

        var sides = new Dictionary<string, (bool Base, bool Head)>(StringComparer.Ordinal);
        void Mark(string path, bool onBase, bool onHead)
        {
            var paths = new List<string> { path };
            if (partners.TryGetValue(path, out var partner) && scope.IsInScope(partner))
            {
                paths.Add(partner);
            }

            foreach (var p in paths)
            {
                sides.TryGetValue(p, out var seen);
                sides[p] = (seen.Base || onBase, seen.Head || onHead);
            }
        }

        foreach (var path in baseSkipped)
        {
            Mark(path, true, false);
        }

        foreach (var path in headSkipped)
        {
            Mark(path, false, true);
        }

        return [.. sides.Select(s => new UnmodelledFile(
            s.Key,
            ExclusionReasons.Code(
                s.Value.Base && s.Value.Head ? ExclusionReasons.Both : s.Value.Head ? ExclusionReasons.Head : ExclusionReasons.Base,
                ExportReasons.TotalTooLarge)))];
    }

    /// <summary>Each path of a rename pair mapped to the other path of its pair.</summary>
    static Dictionary<string, string> RenamePartners(ChangeSet changes)
    {
        var partners = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in changes.Entries.Where(e => e.OldPath is not null))
        {
            partners[entry.Path] = entry.OldPath!;
            partners[entry.OldPath!] = entry.Path;
        }

        return partners;
    }

    static bool IsParseFailure(string reason) =>
        reason is CppExtractor.ReasonParseTimeout or CppExtractor.ReasonParseError;

    /// <summary>
    /// Removes every path an extractor gave up on at either commit from both sides' outputs: its files, every type
    /// whose <c>File</c> or any <c>Files</c> entry is such a path, and the extractor's uncoded entry. The paths come
    /// back as unmodelled files whose reason is side-coded by <see cref="Exclusions.CodeFor"/> (head's reason wins
    /// when both sides failed), for the caller to list in both models. The other path of a rename pair is excluded
    /// with it, as for a budget skip: left in, it would read as a removed or added type. The items of both lists are
    /// replaced in place.
    /// </summary>
    static List<UnmodelledFile> ExcludeParseFailures(
        ChangeSet changes, ScopeFilter scope, List<ExtractorOutput> baseParts, List<ExtractorOutput> headParts)
    {
        var partners = RenamePartners(changes);
        var failures = new Dictionary<string, (string? Base, string? Head)>(StringComparer.Ordinal);

        void Mark(string path, string reason, bool onBase)
        {
            var paths = new List<string> { path };
            if (partners.TryGetValue(path, out var partner) && scope.IsInScope(partner))
            {
                paths.Add(partner);
            }

            foreach (var p in paths)
            {
                failures.TryGetValue(p, out var seen);
                var existing = onBase ? seen.Base : seen.Head;
                if (existing is null || string.CompareOrdinal(reason, existing) < 0)
                {
                    failures[p] = onBase ? (reason, seen.Head) : (seen.Base, reason);
                }
            }
        }

        foreach (var u in baseParts.SelectMany(p => p.Unmodelled).Where(u => IsParseFailure(u.Reason)))
        {
            Mark(u.Path, u.Reason, onBase: true);
        }

        foreach (var u in headParts.SelectMany(p => p.Unmodelled).Where(u => IsParseFailure(u.Reason)))
        {
            Mark(u.Path, u.Reason, onBase: false);
        }

        if (failures.Count == 0)
        {
            return [];
        }

        ExtractorOutput Strip(ExtractorOutput part) => part with
        {
            Files = [.. part.Files.Where(f => !failures.ContainsKey(f.Path))],
            Types = [.. part.Types.Where(t => !failures.ContainsKey(t.File) && !(t.Files?.Any(failures.ContainsKey) ?? false))],
            Unmodelled = [.. part.Unmodelled.Where(u => !IsParseFailure(u.Reason))],
        };

        for (var i = 0; i < baseParts.Count; i++)
        {
            baseParts[i] = Strip(baseParts[i]);
        }

        for (var i = 0; i < headParts.Count; i++)
        {
            headParts[i] = Strip(headParts[i]);
        }

        return [.. failures.Select(f => new UnmodelledFile(f.Key, Exclusions.CodeFor(f.Value.Base, f.Value.Head)))];
    }

    /// <summary>One entry per path, the ordinally first code when a path repeats, in ordinal path order.</summary>
    static List<UnmodelledFile> MergeByPath(IEnumerable<UnmodelledFile> files)
    {
        var byPath = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            if (!byPath.TryGetValue(file.Path, out var existing) || string.CompareOrdinal(file.Reason, existing) < 0)
            {
                byPath[file.Path] = file.Reason;
            }
        }

        return [.. byPath.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => new UnmodelledFile(p.Key, p.Value))];
    }

    static ExtractionSide SideFor(
        string side, ExportResult export, IReadOnlyList<string> paths, EffectiveConfig config, ScopeFilter scope, ExtractionBudget budget) =>
        new(side, export.Root, export, paths, config, scope, budget);

    /// <summary>The paths the extractor at <paramref name="index"/> receives: those it claims that no earlier extractor claims.</summary>
    static List<string> ClaimedBy(IReadOnlyList<IExtractor> extractors, int index, IEnumerable<string> paths) =>
        [.. paths.Where(p =>
            ScopeFilter.Claims(extractors[index], p)
            && !extractors.Take(index).Any(earlier => ScopeFilter.Claims(earlier, p)))];
}
