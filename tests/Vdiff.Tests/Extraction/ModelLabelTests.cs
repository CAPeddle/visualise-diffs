using System.Text.RegularExpressions;
using Vdiff.Core.Extraction;
using Vdiff.Core.Model;
using Vdiff.Core.Output;
using Vdiff.Tests.Contract;

namespace Vdiff.Tests.Extraction;

/// <summary>
/// R-09: a language's label is never stronger than its weakest file, the empty and cpp-only cases, and the
/// reason encoding. Hand-made extractor outputs; no process and no repository.
/// </summary>
public partial class ModelLabelTests
{
    [GeneratedRegex("^[a-z][a-z0-9-]*$")]
    private static partial Regex ReasonPattern();

    static ExtractedFile CsFile(string path, string mode, string? reason = null, int? unresolved = null) =>
        new(path, Languages.CSharp, mode, reason, 0, unresolved);

    static ExtractedFile CppFile(string path, string language = Languages.Cpp, string mode = Modes.SyntaxOnly) =>
        new(path, language, mode, null, 0, null);

    static ExtractorOutput Part(string extractor, params ExtractedFile[] files) =>
        new(files, [], [], [], extractor, []);

    static ModelFile Build(params ExtractorOutput[] parts) => ModelBuilder.Build(parts, []);

    static LanguageExtraction Entry(ModelFile model, string language) =>
        Assert.Single(model.Extraction.Languages, l => l.Language == language);

    [Fact]
    public void A_language_is_labelled_with_its_weakest_file_mode_and_the_first_reason_at_that_mode()
    {
        var model = Build(Part(
            "roslyn",
            CsFile("a.cs", Modes.Semantic),
            CsFile("c.cs", Modes.SyntaxOnly, "no-project"),
            CsFile("b.cs", Modes.SyntaxOnly, "load-failed")));

        var csharp = Entry(model, Languages.CSharp);
        Assert.Equal(Modes.SyntaxOnly, csharp.Mode);
        Assert.Equal("load-failed", csharp.FallbackReason);
    }

    [Fact]
    public void A_single_syntax_only_file_makes_the_language_syntax_only_with_its_reason()
    {
        var model = Build(Part("roslyn", CsFile("a.cs", Modes.Semantic), CsFile("b.cs", Modes.SyntaxOnly, "no-project")));

        var csharp = Entry(model, Languages.CSharp);
        Assert.Equal(Modes.SyntaxOnly, csharp.Mode);
        Assert.Equal("no-project", csharp.FallbackReason);
    }

    [Fact]
    public void A_language_whose_files_are_all_semantic_is_semantic_without_a_reason()
    {
        var model = Build(Part("roslyn", CsFile("a.cs", Modes.Semantic), CsFile("b.cs", Modes.Semantic)));

        var csharp = Entry(model, Languages.CSharp);
        Assert.Equal(Modes.Semantic, csharp.Mode);
        Assert.Null(csharp.FallbackReason);
    }

    [Fact]
    public void The_scanner_is_weaker_than_syntax_only()
    {
        var model = Build(Part("cpp-cli-scan", CppFile("a.h", Languages.CppCli, Modes.Scanner), CppFile("b.h", Languages.CppCli)));

        Assert.Equal(Modes.Scanner, Entry(model, Languages.CppCli).Mode);
    }

    [Fact]
    public void Unresolved_symbols_are_summed_over_the_files_that_report_one()
    {
        var model = Build(Part(
            "roslyn",
            CsFile("a.cs", Modes.Semantic, unresolved: 3),
            CsFile("b.cs", Modes.Semantic, unresolved: 4),
            CsFile("c.cs", Modes.Semantic)));

        Assert.Equal(7, Entry(model, Languages.CSharp).UnresolvedSymbols);
    }

    [Fact]
    public void Unresolved_symbols_are_absent_when_no_file_reports_one()
    {
        var model = Build(Part("roslyn", CsFile("a.cs", Modes.Semantic)));

        Assert.Null(Entry(model, Languages.CSharp).UnresolvedSymbols);
    }

    [Fact]
    public void A_side_with_no_in_scope_file_has_one_syntax_only_cpp_entry_and_nothing_else()
    {
        foreach (var model in new[] { Build(), Build(Part("cpp-ts")) })
        {
            var language = Assert.Single(model.Extraction.Languages);
            Assert.Equal((Languages.Cpp, Modes.SyntaxOnly, null), (language.Language, language.Mode, language.FallbackReason));
            Assert.Empty(model.Files);
            Assert.Empty(model.Types);
        }
    }

    [Fact]
    public void A_cpp_only_change_has_no_csharp_and_no_cpp_cli_entry()
    {
        var model = Build(Part("cpp-ts", CppFile("a.h")), Part("roslyn"));

        Assert.Equal([Languages.Cpp], model.Extraction.Languages.Select(l => l.Language));
    }

    [Fact]
    public void A_path_with_a_cpp_and_a_cpp_cli_file_entry_keeps_both_ordered_by_path_then_language_and_validates()
    {
        var model = Build(
            Part("cpp-cli-scan", CppFile("b.h", Languages.CppCli), CppFile("a.h", Languages.CppCli)),
            Part("cpp-ts", CppFile("b.h"), CppFile("a.h")));

        Assert.Equal(
            [("a.h", "cpp"), ("a.h", "cpp-cli"), ("b.h", "cpp"), ("b.h", "cpp-cli")],
            model.Files.Select(f => (f.Path, f.Language)));
        Assert.Empty(SchemaSupport.Errors(SchemaSupport.ModelSchemaFile, OutputWriter.Serialize(model)));
        Assert.Empty(ModelPresence.Problems(model));
    }

    [Fact]
    public void Every_reason_the_builder_emits_matches_the_schema_pattern()
    {
        var response = new SidecarResponse
        {
            Schema = "vdiff-cpp-ts/v0",
            Files =
            [
                new SidecarFile { Path = "a.h", Status = "timeout" },
                new SidecarFile { Path = "b.h", Status = "error" },
            ],
        };
        var model = ModelBuilder.Build(
            [CppExtractor.Map(response, []), Part("roslyn", CsFile("a.cs", Modes.SyntaxOnly, "no-project"))], []);

        var reasons = model.Unmodelled.Select(u => u.Reason)
            .Concat(model.Files.Select(f => f.FallbackReason).OfType<string>())
            .Concat(model.Extraction.Languages.Select(l => l.FallbackReason).OfType<string>())
            .ToList();
        Assert.Equal(4, reasons.Count);
        Assert.All(reasons, r => Assert.Matches(ReasonPattern(), r));
        Assert.Empty(SchemaSupport.Errors(SchemaSupport.ModelSchemaFile, OutputWriter.Serialize(model)));
    }
}
