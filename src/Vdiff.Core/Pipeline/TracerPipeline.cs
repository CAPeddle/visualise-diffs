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
/// </summary>
public sealed record PipelineResult(
    ModelFile Base, ModelFile Head, DiffFile Diff, RunMeta Meta, ChangeSet Changes, ExportResult BaseExport, ExportResult HeadExport);

/// <summary>
/// The tracer pipeline (D-10): both trees are listed and exported into the given tree roots, the
/// changed in-scope files of each side are read from that side's exported tree (a renamed file's base
/// side at its old path, its head side at its new path), one sidecar call
/// per commit builds a model per side, and the differ compares them. File content reaches the
/// sidecar only through the exported trees (D-01, D-03). The pipeline resolves no ids and writes
/// only into the tree roots it is given, never into the repository, so a test can drive it
/// without the command line.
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
        ScopeFilter scope,
        IReadOnlyList<string> blank,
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
        var priorityPaths = new HashSet<string>(StringComparer.Ordinal);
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

        // Only changed, in-scope C++ files are extracted, each side from its own exported tree (D-10).
        // A side is read only when it is a regular file in scope, at its own path: a rename's base side at the
        // old path, its head side at the new one, so the result equals the delete-plus-add view. A regular-to-
        // regular change with one path and one blob is a mode change with nothing to re-extract.
        var extractable = changes.Entries.Where(e => !IsModeOnlyChange(e)).ToList();
        // A path git could not give as UTF-8 cannot be told apart by side, so it is unmodelled on both.
        var pathLevel = changes.Unmodelled.Where(u => scope.IsInScope(u.Path)).ToList();

        var (builtBase, _) = BuildSide(
            baseExport,
            extractable.Where(e => e.BaseKind == SideKind.Regular && scope.IsInScope(e.BasePath)).Select(e => e.BasePath),
            pathLevel, blank, command, limits, maxSidecarInputBytes);
        var (builtHead, headResponse) = BuildSide(
            headExport,
            extractable.Where(e => e.HeadKind == SideKind.Regular && scope.IsInScope(e.Path)).Select(e => e.Path),
            pathLevel, blank, command, limits, maxSidecarInputBytes);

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

        return new PipelineResult(baseModel, headModel, ModelDiffer.Diff(baseModel, headModel), meta, changes, baseExport, headExport);
    }

    static bool IsModeOnlyChange(ChangeEntry entry) =>
        entry.OldPath is null
        && entry.BaseKind == SideKind.Regular
        && entry.HeadKind == SideKind.Regular
        && string.Equals(entry.BaseOid, entry.HeadOid, StringComparison.Ordinal);

    static (ModelFile Model, SidecarResponse Response) BuildSide(
        ExportResult export,
        IEnumerable<string> changedPaths,
        IReadOnlyList<UnmodelledFile> pathLevel,
        IReadOnlyList<string> blank,
        SidecarCommand command,
        SidecarLimits limits,
        long maxSidecarInputBytes)
    {
        var inputs = new List<SidecarInput>();
        var unmodelled = new List<UnmodelledFile>(pathLevel);

        // A path the export left out is unmodelled with the export's reason. Ordinal path order and a
        // sticky budget flag: once one file would pass the budget it and every later file are
        // reported, so one large change cannot make the sidecar refuse the whole run (C20).
        var total = 0L;
        var budgetExhausted = false;
        foreach (var path in changedPaths.OrderBy(p => p, StringComparer.Ordinal))
        {
            if (!export.Written.TryGetValue(path, out var size))
            {
                unmodelled.Add(new UnmodelledFile(path, export.ReasonFor(path)));
            }
            else if (budgetExhausted || total + size > maxSidecarInputBytes)
            {
                budgetExhausted = true;
                unmodelled.Add(new UnmodelledFile(path, "total-too-large"));
            }
            else
            {
                total += size;
                var full = Path.Combine(export.Root, path.Replace('/', Path.DirectorySeparatorChar));
                inputs.Add(new SidecarInput(path, File.ReadAllBytes(full)));
            }
        }

        // Called even with no files, so the version metadata is always present (ADR-001).
        var response = CppSidecar.Extract(inputs, blank, command, limits);

        return (ModelBuilder.Build(response, unmodelled, blank), response);
    }
}
