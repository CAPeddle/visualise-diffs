using System.Text.RegularExpressions;
using Vdiff.Core.Diff;
using Vdiff.Core.Extraction;
using Vdiff.Core.Git;
using Vdiff.Core.Model;
using Vdiff.Core.Output;
using Vdiff.Core.Pipeline;
using Vdiff.Tests.Contract;
using Vdiff.Tests.Support;

namespace Vdiff.Tests.Extraction;

/// <summary>
/// Backlog 999.2 inside R-09: a file an extractor gave up on at either commit is excluded from both models with a
/// side-coded reason, so none of its types reads as added or removed. The extractor here is scripted, so each case
/// states exactly what each side reported; every repository is synthetic (D-09).
/// </summary>
public class OneSidedSidecarFailureTests
{
    static readonly Regex Kebab = new("^[a-z][a-z0-9-]*$", RegexOptions.CultureInvariant);

    /// <summary>
    /// Claims <c>.fake</c>. For each path it was given, a side either reports a parse failure (the reason given for
    /// that side and path) or models the path with one class named after the file. <c>ExtraTypes</c> adds types the
    /// script wants on a side, such as a partial type whose <c>Files</c> names another path.
    /// </summary>
    sealed class ScriptedExtractor : IExtractor
    {
        public Dictionary<string, string> BaseFailures { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, string> HeadFailures { get; } = new(StringComparer.Ordinal);

        public List<ExtractedType> BaseExtraTypes { get; } = [];

        public List<ExtractedType> HeadExtraTypes { get; } = [];

        public string Name => "aaa-scripted";

        public IReadOnlyCollection<string> Extensions { get; } = [".fake"];

        public ExtractorRun Run => new(Name, [new ToolVersion("scripted", "1.0")]);

        public (ExtractorOutput Base, ExtractorOutput Head) Extract(ExtractionSide baseSide, ExtractionSide headSide) =>
            (Output(baseSide, BaseFailures, BaseExtraTypes), Output(headSide, HeadFailures, HeadExtraTypes));

        ExtractorOutput Output(ExtractionSide side, Dictionary<string, string> failures, List<ExtractedType> extra)
        {
            var modelled = side.Paths.Where(p => !failures.ContainsKey(p)).ToList();
            return new ExtractorOutput(
                [.. modelled.Select(p => new ExtractedFile(p, Languages.CSharp, Modes.Semantic, null, 0, 0))],
                [.. modelled.Select(p => ClassIn(p)), .. extra],
                [.. side.Paths.Where(failures.ContainsKey).Select(p => new UnmodelledEntry(p, failures[p]))],
                [],
                Name,
                []);
        }
    }

    static ExtractedType ClassIn(string path, IReadOnlyList<string>? files = null, string? name = null) => new(
        Languages.CSharp, "class", name ?? Path.GetFileNameWithoutExtension(path), "Synthetic", "public", files is not null, path, files,
        [], [], new SourceSpan(0, 10, 1, 1), []);

    static PipelineResult Run(SyntheticRepo repo, string baseId, string headId, ScriptedExtractor extractor)
    {
        using var workspace = TreeWorkspace.Create(Path.Combine(repo.Root, "trees-" + Guid.NewGuid().ToString("N")), _ => null);
        return TracerPipeline.Run(
            new GitObjectReader(repo.RepoDir), new TreeExporter(repo.RepoDir), baseId, headId, workspace.Roots, [], [], [extractor]);
    }

    /// <summary>Two files, both changed in head, so both reach the extractor on both sides.</summary>
    static (string BaseId, string HeadId) TwoChangedFiles(SyntheticRepo repo)
    {
        repo.Write("a.fake", "one");
        repo.Write("b.fake", "one");
        var baseId = repo.Commit("base");
        repo.Write("a.fake", "two");
        repo.Write("b.fake", "two");
        return (baseId, repo.Commit("head"));
    }

    static void AssertExcludedEverywhere(PipelineResult result, string path, string reason)
    {
        foreach (var model in new[] { result.Base, result.Head })
        {
            Assert.DoesNotContain(model.Files, f => f.Path == path);
            Assert.DoesNotContain(model.Types, t => t.File == path || (t.Files?.Contains(path) ?? false));
            Assert.Single(model.Unmodelled, u => u.Path == path && u.Reason == reason);
            Assert.Single(model.Unmodelled, u => u.Path == path);
        }
    }

    [Fact]
    public void A_head_parse_error_removes_the_path_and_its_type_from_both_models_with_no_added_or_removed_type()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = TwoChangedFiles(repo);
        var extractor = new ScriptedExtractor();
        extractor.HeadFailures["a.fake"] = CppExtractor.ReasonParseError;

        var result = Run(repo, baseId, headId, extractor);

        AssertExcludedEverywhere(result, "a.fake", "head-parse-error");
        Assert.DoesNotContain(result.Diff.Types, t => t.State is States.Added or States.Removed);
        Assert.Equal(0, result.Diff.Summary.Types.Added);
        Assert.Equal(0, result.Diff.Summary.Types.Removed);
        Assert.Single(result.Diff.Warnings, ModelDiffer.ExcludedFilesWarning);
    }

    [Fact]
    public void A_base_parse_timeout_removes_the_path_from_both_models_so_the_head_type_does_not_read_as_added()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = TwoChangedFiles(repo);
        var extractor = new ScriptedExtractor();
        extractor.BaseFailures["a.fake"] = CppExtractor.ReasonParseTimeout;

        var result = Run(repo, baseId, headId, extractor);

        AssertExcludedEverywhere(result, "a.fake", "base-parse-timeout");
        Assert.Equal(0, result.Diff.Summary.Types.Added);
        Assert.Equal(0, result.Diff.Summary.Types.Removed);
        Assert.Single(result.Diff.Warnings, ModelDiffer.ExcludedFilesWarning);
    }

    [Fact]
    public void A_timeout_in_base_and_an_error_in_head_for_one_path_give_both_parse_error()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = TwoChangedFiles(repo);
        var extractor = new ScriptedExtractor();
        extractor.BaseFailures["a.fake"] = CppExtractor.ReasonParseTimeout;
        extractor.HeadFailures["a.fake"] = CppExtractor.ReasonParseError;

        var result = Run(repo, baseId, headId, extractor);

        AssertExcludedEverywhere(result, "a.fake", "both-parse-error");
        Assert.Single(result.Diff.Warnings, ModelDiffer.ExcludedFilesWarning);
    }

    [Fact]
    public void The_same_reason_on_both_sides_gives_both_parse_timeout()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = TwoChangedFiles(repo);
        var extractor = new ScriptedExtractor();
        extractor.BaseFailures["a.fake"] = CppExtractor.ReasonParseTimeout;
        extractor.HeadFailures["a.fake"] = CppExtractor.ReasonParseTimeout;

        var result = Run(repo, baseId, headId, extractor);

        AssertExcludedEverywhere(result, "a.fake", "both-parse-timeout");
    }

    [Fact]
    public void A_file_only_in_head_that_fails_is_listed_as_head_parse_error_in_both_models()
    {
        using var repo = new SyntheticRepo();
        repo.Write("b.fake", "one");
        var baseId = repo.Commit("base");
        repo.Write("a.fake", "new");
        var headId = repo.Commit("head");
        var extractor = new ScriptedExtractor();
        extractor.HeadFailures["a.fake"] = CppExtractor.ReasonParseError;

        var result = Run(repo, baseId, headId, extractor);

        AssertExcludedEverywhere(result, "a.fake", "head-parse-error");
        Assert.Single(result.Diff.Warnings, ModelDiffer.ExcludedFilesWarning);
    }

    [Fact]
    public void A_type_whose_files_list_names_the_failed_path_is_removed_from_both_models()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = TwoChangedFiles(repo);
        var extractor = new ScriptedExtractor();
        extractor.HeadFailures["a.fake"] = CppExtractor.ReasonParseError;

        // A partial type declared in b.fake and a.fake: it can only be complete if both files parsed.
        extractor.BaseExtraTypes.Add(ClassIn("b.fake", ["a.fake", "b.fake"], "Split"));
        extractor.HeadExtraTypes.Add(ClassIn("b.fake", ["a.fake", "b.fake"], "Split"));

        var result = Run(repo, baseId, headId, extractor);

        AssertExcludedEverywhere(result, "a.fake", "head-parse-error");
        Assert.DoesNotContain(result.Base.Types, t => t.Name == "Split");
        Assert.DoesNotContain(result.Head.Types, t => t.Name == "Split");
        Assert.Equal(0, result.Diff.Summary.Types.Removed);
    }

    [Fact]
    public void A_failure_in_one_path_leaves_another_paths_types_on_both_sides_untouched()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = TwoChangedFiles(repo);
        var extractor = new ScriptedExtractor();
        extractor.HeadFailures["a.fake"] = CppExtractor.ReasonParseError;

        var result = Run(repo, baseId, headId, extractor);

        Assert.Equal(["b"], result.Base.Types.Select(t => t.Name));
        Assert.Equal(["b"], result.Head.Types.Select(t => t.Name));
        Assert.Equal(["b.fake"], result.Base.Files.Select(f => f.Path));
        Assert.Equal(["b.fake"], result.Head.Files.Select(f => f.Path));
        Assert.Equal(["a.fake"], result.Base.Unmodelled.Select(u => u.Path));
    }

    [Fact]
    public void Failures_of_two_paths_on_different_sides_are_each_coded_once_and_listed_in_both_models()
    {
        using var repo = new SyntheticRepo();
        var (baseId, headId) = TwoChangedFiles(repo);
        var extractor = new ScriptedExtractor();
        extractor.BaseFailures["a.fake"] = CppExtractor.ReasonParseTimeout;
        extractor.HeadFailures["b.fake"] = CppExtractor.ReasonParseError;

        var result = Run(repo, baseId, headId, extractor);

        AssertExcludedEverywhere(result, "a.fake", "base-parse-timeout");
        AssertExcludedEverywhere(result, "b.fake", "head-parse-error");
        Assert.Empty(result.Base.Types);
        Assert.Empty(result.Head.Types);
        Assert.Single(result.Diff.Warnings, ModelDiffer.ExcludedFilesWarning);
    }

    [Fact]
    public void The_failed_path_of_a_rename_pair_takes_the_other_path_with_it()
    {
        using var repo = new SyntheticRepo();
        repo.Write("old.fake", "the same content in both names, long enough for rename detection to pair them\n");
        repo.Write("b.fake", "one");
        var baseId = repo.Commit("base");
        repo.Delete("old.fake");
        repo.Write("new.fake", "the same content in both names, long enough for rename detection to pair them\n");
        var headId = repo.Commit("head");
        var extractor = new ScriptedExtractor();
        extractor.HeadFailures["new.fake"] = CppExtractor.ReasonParseError;

        var result = Run(repo, baseId, headId, extractor);

        AssertExcludedEverywhere(result, "new.fake", "head-parse-error");
        AssertExcludedEverywhere(result, "old.fake", "head-parse-error");
        Assert.Equal(0, result.Diff.Summary.Types.Removed);
        Assert.Equal(0, result.Diff.Summary.Types.Added);
    }

    [Fact]
    public void Every_reason_in_both_written_models_is_kebab_case_and_both_models_validate_against_the_schema()
    {
        using var repo = new SyntheticRepo();
        repo.Write("a.fake", "one");
        repo.Write("b.fake", "one");
        repo.Write("c.fake", "one");
        var baseId = repo.Commit("base");
        repo.Write("a.fake", "two");
        repo.Write("b.fake", "two");
        repo.Write("c.fake", "two");
        var headId = repo.Commit("head");
        var extractor = new ScriptedExtractor();
        extractor.BaseFailures["a.fake"] = CppExtractor.ReasonParseTimeout;
        extractor.HeadFailures["b.fake"] = CppExtractor.ReasonParseError;
        extractor.BaseFailures["c.fake"] = CppExtractor.ReasonParseTimeout;
        extractor.HeadFailures["c.fake"] = CppExtractor.ReasonParseError;

        var result = Run(repo, baseId, headId, extractor);

        foreach (var model in new[] { result.Base, result.Head })
        {
            Assert.Equal(3, model.Unmodelled.Count);
            Assert.All(model.Unmodelled, u => Assert.Matches(Kebab, u.Reason));
            Assert.Equal(["base-parse-timeout", "head-parse-error", "both-parse-error"], model.Unmodelled.Select(u => u.Reason));
            Assert.Empty(SchemaSupport.Errors(SchemaSupport.ModelSchemaFile, OutputWriter.Serialize(model)));
        }

        Assert.Empty(SchemaSupport.Errors(SchemaSupport.DiffSchemaFile, OutputWriter.Serialize(result.Diff)));
    }
}
