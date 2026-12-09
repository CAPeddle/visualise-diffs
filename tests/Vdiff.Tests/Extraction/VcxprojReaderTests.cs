using System.Text;
using Vdiff.Core.Extraction;

namespace Vdiff.Tests.Extraction;

/// <summary>
/// The C++/CLI candidate rules (D-10, research A15 and Pattern 4) and the reader's confinement (T-04-21): which
/// files a project makes candidates, which items are skipped and counted, and what a hostile project file cannot do.
/// Every tree is a temporary directory of synthetic files; no process runs.
/// </summary>
public class VcxprojReaderTests : IDisposable
{
    const string Namespace = "http://schemas.microsoft.com/developer/msbuild/2003";

    readonly string _root = Path.Combine(Path.GetTempPath(), "vdiff-vcx-" + Guid.NewGuid().ToString("N"));

    public VcxprojReaderTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    static string Project(string body) =>
        $"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<Project xmlns=\"{Namespace}\">\n{body}\n</Project>\n";

    static string Clr(string value) => $"<PropertyGroup><CLRSupport>{value}</CLRSupport></PropertyGroup>";

    static string Items(params string[] includes) =>
        "<ItemGroup>" + string.Concat(includes.Select(i => $"<ClInclude Include=\"{i}\" />")) + "</ItemGroup>";

    /// <summary>Writes the files, lists every one of them (so the headers count as exported) and reads the candidates.</summary>
    CandidateSet Read(IReadOnlyDictionary<string, string> files, params string[] extraExportedPaths)
    {
        foreach (var (path, content) in files)
        {
            Write(path, Encoding.UTF8.GetBytes(content));
        }

        return VcxprojReader.ReadCandidates(_root, new HashSet<string>(files.Keys.Concat(extraExportedPaths), StringComparer.Ordinal));
    }

    void Write(string path, byte[] bytes)
    {
        var full = Path.Combine(_root, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, bytes);
    }

    static Dictionary<string, string> Tree(string project, params string[] headers)
    {
        var files = new Dictionary<string, string> { ["p/p.vcxproj"] = project };
        foreach (var header in headers)
        {
            files[header] = "class A {};\n";
        }

        return files;
    }

    // ---- which projects make candidates ----

    [Theory]
    [InlineData("true")]
    [InlineData("True")]
    [InlineData("NetCore")]
    [InlineData("netcore")]
    [InlineData(" true ")]
    public void A_project_with_clr_support_true_or_netcore_makes_every_listed_file_a_candidate(string value)
    {
        var set = Read(Tree(Project(Clr(value) + Items("a.h") + "<ItemGroup><ClCompile Include=\"a.cpp\" /></ItemGroup>"), "p/a.h", "p/a.cpp"));

        Assert.Equal(["p/a.cpp", "p/a.h"], set.Paths.Order(StringComparer.Ordinal));
        Assert.Equal(0, set.SkippedItems);
    }

    [Theory]
    [InlineData("Pure")]
    [InlineData("Safe")]
    [InlineData("OldSyntax")]
    [InlineData("false")]
    [InlineData("")]
    public void A_project_with_any_other_clr_support_value_makes_no_candidate(string value)
    {
        var set = Read(Tree(Project(Clr(value) + Items("a.h")), "p/a.h"));

        Assert.Empty(set.Paths);
        Assert.Equal(0, set.SkippedItems);
    }

    [Fact]
    public void A_project_without_clr_support_makes_no_candidate()
    {
        var set = Read(Tree(Project("<PropertyGroup><ConfigurationType>Application</ConfigurationType></PropertyGroup>" + Items("a.h")), "p/a.h"));

        Assert.Empty(set.Paths);
    }

    [Fact]
    public void Clr_support_in_a_conditional_property_group_counts_for_the_whole_project()
    {
        var set = Read(Tree(
            Project("<PropertyGroup Condition=\"'$(Configuration)'=='Release'\"><CLRSupport>NetCore</CLRSupport></PropertyGroup>" + Items("a.h")),
            "p/a.h"));

        Assert.Equal(["p/a.h"], set.Paths);
    }

    [Fact]
    public void Compile_as_managed_true_on_one_item_of_a_native_project_makes_only_that_item_a_candidate()
    {
        var project = Project(
            "<ItemGroup><ClCompile Include=\"managed.cpp\"><CompileAsManaged>true</CompileAsManaged></ClCompile>" +
            "<ClCompile Include=\"native.cpp\"><CompileAsManaged>false</CompileAsManaged></ClCompile>" +
            "<ClCompile Include=\"pure.cpp\"><CompileAsManaged>Pure</CompileAsManaged></ClCompile>" +
            "<ClCompile Include=\"plain.cpp\" /></ItemGroup>");

        var set = Read(Tree(project, "p/managed.cpp", "p/native.cpp", "p/pure.cpp", "p/plain.cpp"));

        Assert.Equal(["p/managed.cpp"], set.Paths);
    }

    [Fact]
    public void A_project_without_the_msbuild_namespace_is_read_the_same_way()
    {
        var project = "<Project><PropertyGroup><CLRSupport>true</CLRSupport></PropertyGroup><ItemGroup><ClInclude Include=\"a.h\" /></ItemGroup></Project>";

        Assert.Equal(["p/a.h"], Read(Tree(project, "p/a.h")).Paths);
    }

    [Fact]
    public void Only_vcxproj_files_are_read_and_every_project_of_the_tree_contributes()
    {
        var files = Tree(Project(Clr("true") + Items("a.h")), "p/a.h");
        files["q/q.vcxproj"] = Project(Clr("true") + Items("b.h"));
        files["q/b.h"] = "class B {};\n";
        files["r/r.csproj"] = Project(Clr("true") + Items("c.h"));
        files["r/c.h"] = "class C {};\n";

        var set = Read(files);

        Assert.Equal(["p/a.h", "q/b.h"], set.Paths.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void An_item_that_is_not_an_exported_path_is_no_candidate_and_is_not_counted()
    {
        var set = Read(Tree(Project(Clr("true") + Items("a.h", "missing.h")), "p/a.h"));

        Assert.Equal(["p/a.h"], set.Paths);
        Assert.Equal(0, set.SkippedItems);
    }

    // ---- item paths ----

    [Fact]
    public void Backslash_paths_and_parent_segments_resolve_against_the_project_directory()
    {
        var files = Tree(Project(Clr("true") + Items("inc\\a.h", "..\\core\\b.h", ".\\c.h", "inc\\..\\d.h")), "p/inc/a.h", "core/b.h", "p/c.h", "p/d.h");

        var set = Read(files);

        Assert.Equal(["core/b.h", "p/c.h", "p/d.h", "p/inc/a.h"], set.Paths.Order(StringComparer.Ordinal));
        Assert.Equal(0, set.SkippedItems);
    }

    [Fact]
    public void A_semicolon_separated_include_gives_each_entry()
    {
        var set = Read(Tree(Project(Clr("true") + Items("a.h;b.h; c.h ;")), "p/a.h", "p/b.h", "p/c.h"));

        Assert.Equal(["p/a.h", "p/b.h", "p/c.h"], set.Paths.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("..\\..\\outside.h")]
    [InlineData("../../outside.h")]
    [InlineData("sub\\..\\..\\..\\outside.h")]
    [InlineData("C:\\elsewhere\\x.h")]
    [InlineData("\\\\server\\share\\x.h")]
    [InlineData("\\rooted.h")]
    [InlineData("/rooted.h")]
    [InlineData("$(SrcDir)a.h")]
    [InlineData("inc\\$(Name).h")]
    [InlineData("*.h")]
    [InlineData("inc\\?.h")]
    public void An_item_outside_the_tree_holding_a_property_or_a_wildcard_is_skipped_and_counted(string include)
    {
        // The headers named by the safe-looking tail of each item are exported, so only the rule can keep them out.
        var set = Read(Tree(Project(Clr("true") + Items(include)), "p/a.h", "outside.h", "a.h", "x.h", "rooted.h"));

        Assert.Empty(set.Paths);
        Assert.Equal(1, set.SkippedItems);
    }

    [Fact]
    public void Skipped_items_of_several_entries_and_projects_add_up_and_the_good_entries_are_kept()
    {
        var files = Tree(Project(Clr("true") + Items("a.h;$(X).h;*.h")), "p/a.h");
        files["q/q.vcxproj"] = Project(Clr("true") + Items("..\\..\\up.h"));

        var set = Read(files);

        Assert.Equal(["p/a.h"], set.Paths);
        Assert.Equal(3, set.SkippedItems);
    }

    // ---- hostile or broken project files ----

    [Fact]
    public void A_project_with_a_doctype_is_refused_and_counted_and_no_entity_is_expanded()
    {
        var project =
            "<?xml version=\"1.0\"?>\n" +
            "<!DOCTYPE Project [<!ENTITY header \"a.h\">]>\n" +
            $"<Project xmlns=\"{Namespace}\"><PropertyGroup><CLRSupport>true</CLRSupport></PropertyGroup>" +
            "<ItemGroup><ClInclude Include=\"&header;\" /></ItemGroup></Project>\n";

        var set = Read(Tree(project, "p/a.h"));

        Assert.Empty(set.Paths);
        Assert.Equal(1, set.SkippedItems);
    }

    [Fact]
    public void An_external_entity_is_neither_resolved_nor_read()
    {
        var secret = Path.Combine(_root, "secret.txt");
        File.WriteAllText(secret, "a.h");
        var project =
            "<?xml version=\"1.0\"?>\n" +
            $"<!DOCTYPE Project [<!ENTITY header SYSTEM \"{new Uri(secret).AbsoluteUri}\">]>\n" +
            $"<Project xmlns=\"{Namespace}\"><PropertyGroup><CLRSupport>true</CLRSupport></PropertyGroup>" +
            "<ItemGroup><ClInclude Include=\"&header;\" /></ItemGroup></Project>\n";

        var set = Read(Tree(project, "p/a.h"));

        Assert.Empty(set.Paths);
        Assert.Equal(1, set.SkippedItems);
    }

    [Fact]
    public void A_project_that_is_not_xml_is_skipped_and_counted_and_the_other_projects_still_contribute()
    {
        var files = Tree("this is not xml <", "p/a.h");
        files["q/q.vcxproj"] = Project(Clr("true") + Items("b.h"));
        files["q/b.h"] = "class B {};\n";

        var set = Read(files);

        Assert.Equal(["q/b.h"], set.Paths);
        Assert.Equal(1, set.SkippedItems);
    }

    [Fact]
    public void Elements_nested_sixty_thousand_deep_inside_a_value_element_neither_crash_the_reader_nor_count_as_a_value()
    {
        // Two copies of about 420 KB, under the cap together. Reading an element's text through its descendants
        // would recurse once per level.
        const int depth = 60_000;
        var nested = string.Concat(Enumerable.Repeat("<a>", depth)) + "true" + string.Concat(Enumerable.Repeat("</a>", depth));
        var project = Project(
            $"<PropertyGroup><CLRSupport>{nested}</CLRSupport></PropertyGroup>" + Items("a.h") +
            $"<ItemGroup><ClCompile Include=\"b.cpp\"><CompileAsManaged>{nested}</CompileAsManaged></ClCompile></ItemGroup>");
        Assert.True(Encoding.UTF8.GetByteCount(project) < VcxprojReader.MaxProjectBytes);

        var set = Read(Tree(project, "p/a.h", "p/b.cpp"));

        Assert.Empty(set.Paths);
        Assert.Equal(0, set.SkippedItems);
    }

    [Fact]
    public void An_exported_project_that_is_missing_from_the_disk_is_skipped_and_counted()
    {
        var set = VcxprojReader.ReadCandidates(_root, new HashSet<string>(StringComparer.Ordinal) { "gone/g.vcxproj" });

        Assert.Empty(set.Paths);
        Assert.Equal(1, set.SkippedItems);
    }

    [Fact]
    public void A_project_one_byte_over_the_cap_is_skipped_and_counted_without_being_read()
    {
        var valid = Project(Clr("true") + Items("a.h"));
        var padding = new string(' ', (int)VcxprojReader.MaxProjectBytes + 1 - Encoding.UTF8.GetByteCount(valid));
        var files = Tree(valid + padding, "p/a.h");

        var set = Read(files);

        Assert.Equal(VcxprojReader.MaxProjectBytes + 1, new FileInfo(Path.Combine(_root, "p", "p.vcxproj")).Length);
        Assert.Empty(set.Paths);
        Assert.Equal(1, set.SkippedItems);
    }

    [Fact]
    public void A_project_of_exactly_the_cap_is_read()
    {
        var valid = Project(Clr("true") + Items("a.h"));
        var padding = new string(' ', (int)VcxprojReader.MaxProjectBytes - Encoding.UTF8.GetByteCount(valid));
        var files = Tree(valid + padding, "p/a.h");

        var set = Read(files);

        Assert.Equal(VcxprojReader.MaxProjectBytes, new FileInfo(Path.Combine(_root, "p", "p.vcxproj")).Length);
        Assert.Equal(["p/a.h"], set.Paths);
        Assert.Equal(0, set.SkippedItems);
    }
}
