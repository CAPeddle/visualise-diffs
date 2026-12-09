using Vdiff.Core.Config;
using Vdiff.Core.Diff;
using Vdiff.Core.Extraction;
using Vdiff.Core.Git;
using Vdiff.Core.Model;
using Vdiff.Core.Scope;

namespace Vdiff.Core.Pipeline;

/// <summary>
/// The outputs of one run. <paramref name="Changes"/> carries the change list, git's rename pairs and the
/// whitespace-blind hunks as internal records for Phase 5; no output file or schema reads them (D-18).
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

    public static PipelineResult Run(
        GitObjectReader reader,
        TreeExporter exporter,
        string baseId,
        string headId,
        TreeRoots roots,
        IReadOnlyList<string> cliInclude,
        IReadOnlyList<string> cliBlank,
        SidecarCommand command,
        SidecarLimits limits,
        long maxSidecarInputBytes = MaxSidecarInputBytes,
        int renameLimit = GitObjectReader.DefaultRenameLimit)
    {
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
        var blank = config.Blank;
        var scope = new ScopeFilter(config.Include);
        IReadOnlyList<string> notes = loaded.Note is null ? [] : [loaded.Note];

        // Only changed, in-scope C++ files are extracted, each side from its own exported tree (D-10).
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

        // The same list for both models, so the two list the same entries (the sidecar's own parse
        // timeouts and errors, which are one-sided, are added by the model builder).
        var unmodelled = MergeByPath([.. pathLevel, .. exclusions, .. budgetExcluded]);

        var (builtBase, _) = BuildSide(
            baseExport, baseSelection.Accepted.Where(p => !excluded.Contains(p)), unmodelled, blank, command, limits);
        var (builtHead, headResponse) = BuildSide(
            headExport, headSelection.Accepted.Where(p => !excluded.Contains(p)), unmodelled, blank, command, limits);

        // Every writer and the differ read canonical order (R-23).
        var baseModel = Canonical.Canonicalise(builtBase);
        var headModel = Canonical.Canonicalise(builtHead);

        // Versions come from the sidecar response, not from the model, so the model can drop them
        // without this code changing.
        var meta = new RunMeta(
            RunMeta.SchemaName,
            RunMeta.CurrentVdiffVersion,
            baseId,
            headId,
            [
                new ExtractorRun("cpp-ts",
                [
                    new ToolVersion("tree-sitter", headResponse.TreeSitter),
                    new ToolVersion("tree-sitter-cpp", headResponse.TreeSitterCpp),
                ]),
            ]);

        return new PipelineResult(baseModel, headModel, ModelDiffer.Diff(baseModel, headModel), meta, changes, baseExport, headExport, config, scope, notes);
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
        var partners = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in changes.Entries.Where(e => e.OldPath is not null))
        {
            partners[entry.Path] = entry.OldPath!;
            partners[entry.OldPath!] = entry.Path;
        }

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

    /// <summary>
    /// Reads the accepted files from the side's exported tree and builds its model. The unmodelled list is
    /// complete when it arrives (<see cref="Exclusions"/>, the budget and path-level entries).
    /// </summary>
    static (ModelFile Model, SidecarResponse Response) BuildSide(
        ExportResult export,
        IEnumerable<string> acceptedPaths,
        IReadOnlyList<UnmodelledFile> unmodelled,
        IReadOnlyList<string> blank,
        SidecarCommand command,
        SidecarLimits limits)
    {
        var inputs = new List<SidecarInput>();
        foreach (var path in acceptedPaths)
        {
            var full = Path.Combine(export.Root, path.Replace('/', Path.DirectorySeparatorChar));
            inputs.Add(new SidecarInput(path, File.ReadAllBytes(full)));
        }

        // Called even with no files, so the version metadata is always present (ADR-001).
        var response = CppSidecar.Extract(inputs, blank, command, limits);

        return (ModelBuilder.Build(response, unmodelled, blank), response);
    }
}
