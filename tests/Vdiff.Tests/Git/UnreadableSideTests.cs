using System.Text;
using System.Text.Json;
using Vdiff.Core.Cli;
using Vdiff.Core.Diff;
using Vdiff.Core.Extraction;
using Vdiff.Core.Git;
using Vdiff.Core.Model;
using Vdiff.Core.Output;
using Vdiff.Core.Pipeline;
using Vdiff.Core.Scope;
using Vdiff.Tests.Support;

namespace Vdiff.Tests.Git;

/// <summary>
/// A file that cannot be read on one side is excluded from both models and listed in both with a
/// side-coded reason, so its types are never reported added or removed (D-11, the Phase 2 UAT bug).
/// Every repository is synthetic (D-09). Reason codes are built through <see cref="ExclusionReasons.Code"/>
/// and <see cref="ExportReasons"/>, never as literals.
/// </summary>
[Collection("sidecar")]
[Trait("Category", "Git")]
public class UnreadableSideTests
{
    static readonly JsonSerializerOptions ReadOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    // One filler line is 15 bytes: 279,000 of them stay just under the 4 MiB per-file limit and 280,000 pass it.
    const int LinesJustUnderTheFileLimit = 279_000;
    const int LinesJustOverTheFileLimit = 280_000;

    readonly SidecarFixture _sidecar;

    public UnreadableSideTests(SidecarFixture sidecar) => _sidecar = sidecar;

    static string Oid(char c) => new(c, 40);

    static string Class(string name, string returnType = "int") =>
        $"class {name} {{\npublic:\n    {returnType} size() const;\n}};\n";

    /// <summary>A class on top and then <paramref name="lines"/> identical comment lines, so a file's size is set by the line count.</summary>
    static string Padded(string name, int lines, string returnType = "int")
    {
        var sb = new StringBuilder(Class(name, returnType), lines * 15 + 100);
        for (var i = 0; i < lines; i++)
        {
            sb.Append("// filler line\n");
        }

        return sb.ToString();
    }

    static int RunCli(IReadOnlyList<string> args, out string stdout, out string stderr)
    {
        using var outWriter = new StringWriter();
        using var errWriter = new StringWriter();
        var exit = CliApp.Run(args, outWriter, errWriter);
        stdout = outWriter.ToString();
        stderr = errWriter.ToString();
        return exit;
    }

    /// <summary>Runs the command line, expects exit 0, and returns both models and the diff as written.</summary>
    static (ModelFile Base, ModelFile Head, DiffFile Diff, string Stdout) Cli(SyntheticRepo repo, string baseId, string headId)
    {
        var exit = RunCli(
            ["--repo", repo.RepoDir, "--base", baseId, "--head", headId, "--out", repo.OutDir], out var stdout, out var stderr);
        Assert.Equal("", stderr);
        Assert.Equal(0, exit);
        return (Read<ModelFile>(repo, "base.model.json"), Read<ModelFile>(repo, "head.model.json"), Read<DiffFile>(repo, "diff.json"), stdout);
    }

    static T Read<T>(SyntheticRepo repo, string file) =>
        JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(repo.OutDir, file)), ReadOptions)!;

    PipelineResult Pipeline(SyntheticRepo repo, string baseId, string headId, long? maxSidecarInputBytes = null)
    {
        using var workspace = TreeWorkspace.Create(Path.Combine(repo.Root, "trees-" + Guid.NewGuid().ToString("N")), _ => null);
        return TracerPipeline.Run(
            new GitObjectReader(repo.RepoDir), new TreeExporter(repo.RepoDir), baseId, headId, workspace.Roots, new ScopeFilter(), [],
            _sidecar.Command, SidecarLimits.Default, maxSidecarInputBytes ?? TracerPipeline.MaxSidecarInputBytes);
    }

    static void AssertNothingAddedOrRemovedFrom(DiffFile diff, params string[] typeNames)
    {
        foreach (var type in diff.Types)
        {
            Assert.DoesNotContain(type.Fqn, typeNames);
        }
    }

    static void AssertListedInBoth(ModelFile baseModel, ModelFile headModel, string path, string code)
    {
        Assert.Contains(new UnmodelledEntry(path, code), baseModel.Unmodelled);
        Assert.Contains(new UnmodelledEntry(path, code), headModel.Unmodelled);
    }

    // ---- a changed file that cannot be read on one side ----

    [Fact]
    public void A_header_that_becomes_a_symlink_is_listed_in_both_models_and_none_of_its_types_is_removed()
    {
        using var repo = new SyntheticRepo();
        repo.Write("include/shape.h", Class("Shape"));
        repo.Write("include/alpha.h", Class("Alpha"));
        var baseId = repo.Commit("base");
        repo.AddCacheInfo("120000", repo.WriteBlob("alpha.h"), "include/shape.h");
        repo.Write("include/alpha.h", Class("Alpha", "long"));
        var headId = repo.Commit("head");

        var (baseModel, headModel, diff, _) = Cli(repo, baseId, headId);

        AssertListedInBoth(baseModel, headModel, "include/shape.h", ExclusionReasons.Code(ExclusionReasons.Head, ExportReasons.Symlink));
        Assert.Equal(diff.Summary.Unmodelled.Base, diff.Summary.Unmodelled.Head);
        Assert.Equal(1, diff.Summary.Unmodelled.Base);
        AssertNothingAddedOrRemovedFrom(diff, "Shape");
        Assert.Equal("Alpha", Assert.Single(diff.Types).Fqn);
        Assert.DoesNotContain(baseModel.Types, t => t.Fqn == "Shape");
        // The fixed D-11 warning reaches both reports.
        Assert.Single(diff.Warnings, ModelDiffer.ExcludedFilesWarning);
        Assert.Contains(ModelDiffer.ExcludedFilesWarning, File.ReadAllText(Path.Combine(repo.OutDir, "report.html")));
    }

    [Fact]
    public void A_header_that_grows_over_4_MiB_on_head_is_listed_in_both_models_as_head_too_large()
    {
        using var repo = new SyntheticRepo();
        repo.Write("include/big.h", Class("Big"));
        repo.Write("include/alpha.h", Class("Alpha"));
        var baseId = repo.Commit("base");
        repo.Write("include/big.h", Padded("Big", LinesJustOverTheFileLimit, "long"));
        repo.Write("include/alpha.h", Class("Alpha", "long"));
        var headId = repo.Commit("head");

        var (baseModel, headModel, diff, _) = Cli(repo, baseId, headId);

        AssertListedInBoth(baseModel, headModel, "include/big.h", ExclusionReasons.Code(ExclusionReasons.Head, ExportReasons.TooLarge));
        Assert.Equal(diff.Summary.Unmodelled.Base, diff.Summary.Unmodelled.Head);
        AssertNothingAddedOrRemovedFrom(diff, "Big");
        Assert.DoesNotContain(baseModel.Types, t => t.Fqn == "Big");
        Assert.DoesNotContain(headModel.Types, t => t.Fqn == "Big");
    }

    [Fact]
    public void A_head_file_that_collides_in_case_with_another_is_listed_in_both_models_and_adds_no_type()
    {
        using var repo = new SyntheticRepo();
        repo.Write("include/Widget.h", Class("Widget"));
        var baseId = repo.Commit("base");
        var widget = repo.Git("rev-parse", $"{baseId}:include/Widget.h").Trim();
        var gadget = repo.WriteBlob(Class("Gadget"));
        var include = repo.WriteTree($"100644 blob {widget}\tWidget.h\n100644 blob {gadget}\twidget.h");
        var root = repo.WriteTree($"040000 tree {include}\tinclude");
        var headId = repo.CommitTree(root, "head", baseId);

        var result = Pipeline(repo, baseId, headId);

        var code = ExclusionReasons.Code(ExclusionReasons.Head, ExportReasons.CaseCollision);
        Assert.Equal([new UnmodelledEntry("include/widget.h", code)], result.Base.Unmodelled);
        Assert.Equal([new UnmodelledEntry("include/widget.h", code)], result.Head.Unmodelled);
        Assert.Empty(result.Diff.Types);
        Assert.DoesNotContain(result.Head.Types, t => t.Fqn == "Gadget");
    }

    [Fact]
    public void A_rename_with_an_edit_whose_head_side_is_over_4_MiB_excludes_both_paths_from_both_models()
    {
        using var repo = new SyntheticRepo();
        repo.Write("include/old.h", Padded("Mover", LinesJustUnderTheFileLimit));
        var baseId = repo.Commit("base");
        repo.Delete("include/old.h");
        repo.Write("include/new.h", Padded("Mover", LinesJustOverTheFileLimit, "long"));
        var headId = repo.Commit("head");

        var result = Pipeline(repo, baseId, headId);

        var rename = Assert.Single(result.Changes.Renames);
        Assert.Equal(("include/old.h", "include/new.h"), (rename.OldPath, rename.NewPath));
        var code = ExclusionReasons.Code(ExclusionReasons.Head, ExportReasons.TooLarge);
        UnmodelledEntry[] expected = [new("include/new.h", code), new("include/old.h", code)];
        Assert.Equal(expected, result.Base.Unmodelled.OrderBy(u => u.Path, StringComparer.Ordinal));
        Assert.Equal(expected, result.Head.Unmodelled.OrderBy(u => u.Path, StringComparer.Ordinal));
        Assert.Empty(result.Base.Types);
        Assert.Empty(result.Head.Types);
        Assert.Empty(result.Diff.Types);
        Assert.Equal(result.Diff.Summary.Unmodelled.Base, result.Diff.Summary.Unmodelled.Head);
    }

    [Fact]
    public void A_header_replaced_by_a_gitlink_lists_the_head_side_submodule_code_in_both_models()
    {
        using var repo = new SyntheticRepo();
        repo.Write("include/dep.h", Class("Dep"));
        var baseId = repo.Commit("base");
        repo.AddCacheInfo("160000", Oid('1'), "include/dep.h");
        var headId = repo.Commit("head");

        var result = Pipeline(repo, baseId, headId);

        var code = ExclusionReasons.Code(ExclusionReasons.Head, ExportReasons.Submodule);
        Assert.Equal([new UnmodelledEntry("include/dep.h", code)], result.Base.Unmodelled);
        Assert.Equal([new UnmodelledEntry("include/dep.h", code)], result.Head.Unmodelled);
        Assert.Empty(result.Diff.Types);
    }

    [Fact]
    public void A_header_over_the_sidecar_budget_only_on_head_is_listed_in_both_models_as_head_total_too_large()
    {
        using var repo = new SyntheticRepo();
        var small = Class("Grow");
        repo.Write("include/a_ok.h", Class("Fine"));
        repo.Write("include/grow.h", small);
        var baseId = repo.Commit("base");
        repo.Write("include/a_ok.h", Class("Fine", "long"));
        repo.Write("include/grow.h", Padded("Grow", 40, "long"));
        var headId = repo.Commit("head");
        // Room for the first file and the small base side of the second, not for the grown head side.
        var budget = Encoding.UTF8.GetByteCount(Class("Fine", "long")) + Encoding.UTF8.GetByteCount(small) + 20;

        var result = Pipeline(repo, baseId, headId, budget);

        var code = ExclusionReasons.Code(ExclusionReasons.Head, ExportReasons.TotalTooLarge);
        Assert.Equal([new UnmodelledEntry("include/grow.h", code)], result.Base.Unmodelled);
        Assert.Equal([new UnmodelledEntry("include/grow.h", code)], result.Head.Unmodelled);
        Assert.Equal(["include/a_ok.h"], result.Head.Files.Select(f => f.Path));
        Assert.Equal(["include/a_ok.h"], result.Base.Files.Select(f => f.Path));
        Assert.DoesNotContain(result.Diff.Types, t => t.Fqn == "Grow");
        Assert.Equal("Fine", Assert.Single(result.Diff.Types).Fqn);
    }

    [Fact]
    public void A_rename_whose_head_side_is_left_out_by_the_sidecar_budget_excludes_its_base_path_too()
    {
        using var repo = new SyntheticRepo();
        var body = Padded("Mover", 40);
        repo.Write("include/old.h", body);
        var baseId = repo.Commit("base");
        repo.Delete("include/old.h");
        repo.Write("include/new.h", Padded("Mover", 45, "long"));
        var headId = repo.Commit("head");
        // The base side fits, the head side does not.
        var budget = Encoding.UTF8.GetByteCount(body) + 5;

        var result = Pipeline(repo, baseId, headId, budget);

        Assert.Single(result.Changes.Renames);
        var code = ExclusionReasons.Code(ExclusionReasons.Head, ExportReasons.TotalTooLarge);
        UnmodelledEntry[] expected = [new("include/new.h", code), new("include/old.h", code)];
        Assert.Equal(expected, result.Base.Unmodelled.OrderBy(u => u.Path, StringComparer.Ordinal));
        Assert.Equal(expected, result.Head.Unmodelled.OrderBy(u => u.Path, StringComparer.Ordinal));
        Assert.Empty(result.Diff.Types);
    }

    // ---- an unchanged file left out of a tree ----

    [Fact]
    public void An_unchanged_in_scope_header_over_4_MiB_in_both_commits_is_listed_in_both_models_and_an_out_of_scope_one_is_only_counted()
    {
        using var repo = new SyntheticRepo();
        repo.Write("include/huge.h", Padded("Huge", LinesJustOverTheFileLimit));
        repo.Write("docs/huge.txt", Padded("Huge", LinesJustOverTheFileLimit));
        repo.Write("include/alpha.h", Class("Alpha"));
        var baseId = repo.Commit("base");
        repo.Write("include/alpha.h", Class("Alpha", "long"));
        var headId = repo.Commit("head");

        var (baseModel, headModel, diff, stdout) = Cli(repo, baseId, headId);

        AssertListedInBoth(baseModel, headModel, "include/huge.h", ExclusionReasons.Code(ExclusionReasons.Both, ExportReasons.TooLarge));
        Assert.DoesNotContain(baseModel.Unmodelled, u => u.Path == "docs/huge.txt");
        Assert.DoesNotContain(headModel.Unmodelled, u => u.Path == "docs/huge.txt");
        Assert.Contains(CliApp.OutsideScopeLine(1, 1), stdout);
        Assert.Equal(diff.Summary.Unmodelled.Base, diff.Summary.Unmodelled.Head);
        AssertNothingAddedOrRemovedFrom(diff, "Huge");
    }

    [Fact]
    public void An_unchanged_in_scope_symlink_in_both_commits_is_listed_in_both_models_with_the_both_side_code()
    {
        using var repo = new SyntheticRepo();
        repo.AddCacheInfo("120000", repo.WriteBlob("alpha.h"), "include/link.h");
        repo.Write("include/alpha.h", Class("Alpha"));
        var baseId = repo.Commit("base");
        repo.Write("include/alpha.h", Class("Alpha", "long"));
        var headId = repo.Commit("head");

        var result = Pipeline(repo, baseId, headId);

        var code = ExclusionReasons.Code(ExclusionReasons.Both, ExportReasons.Symlink);
        Assert.Equal([new UnmodelledEntry("include/link.h", code)], result.Base.Unmodelled);
        Assert.Equal([new UnmodelledEntry("include/link.h", code)], result.Head.Unmodelled);
        Assert.Equal("Alpha", Assert.Single(result.Diff.Types).Fqn);
    }

    [Fact]
    public void A_header_left_out_of_only_the_base_tree_is_listed_in_both_models_with_the_base_side_code()
    {
        using var repo = new SyntheticRepo();
        // The base tree holds Widget.h and widget.h, so widget.h is a case collision there. The head tree
        // drops Widget.h: widget.h is unchanged, readable on head and left out of the base tree only.
        var widget = repo.WriteBlob(Class("Widget"));
        var gadget = repo.WriteBlob(Class("Gadget"));
        var baseInclude = repo.WriteTree($"100644 blob {widget}\tWidget.h\n100644 blob {gadget}\twidget.h");
        var baseId = repo.CommitTree(repo.WriteTree($"040000 tree {baseInclude}\tinclude"), "base");
        var headInclude = repo.WriteTree($"100644 blob {gadget}\twidget.h");
        var headId = repo.CommitTree(repo.WriteTree($"040000 tree {headInclude}\tinclude"), "head", baseId);

        var result = Pipeline(repo, baseId, headId);

        var code = ExclusionReasons.Code(ExclusionReasons.Base, ExportReasons.CaseCollision);
        Assert.Equal([new UnmodelledEntry("include/widget.h", code)], result.Base.Unmodelled);
        Assert.Equal([new UnmodelledEntry("include/widget.h", code)], result.Head.Unmodelled);
        // The deleted Widget.h is readable on base, so its type is genuinely removed; Gadget is not.
        var removed = Assert.Single(result.Diff.Types);
        Assert.Equal(("Widget", States.Removed), (removed.Fqn, removed.State));
    }

    // ---- nothing unreadable ----

    [Fact]
    public void A_change_whose_sides_read_fine_in_a_repository_with_no_export_skip_has_no_unmodelled_entry()
    {
        using var repo = new SyntheticRepo();
        repo.Write("include/alpha.h", Class("Alpha"));
        repo.Write("include/old.h", Class("Mover"));
        var baseId = repo.Commit("base");
        repo.Write("include/alpha.h", Class("Alpha", "long"));
        repo.Delete("include/old.h");
        repo.Write("include/new.h", Class("Mover", "long"));
        var headId = repo.Commit("head");

        var result = Pipeline(repo, baseId, headId);

        Assert.Empty(result.Base.Unmodelled);
        Assert.Empty(result.Head.Unmodelled);
        Assert.Equal(["include/alpha.h", "include/old.h"], result.Base.Files.Select(f => f.Path));
        Assert.Equal(["include/alpha.h", "include/new.h"], result.Head.Files.Select(f => f.Path));
    }
}
