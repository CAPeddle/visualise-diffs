using System.Text;
using Vdiff.Core;
using Vdiff.Core.Diff;
using Vdiff.Core.Git;
using Vdiff.Core.Model;
using Vdiff.Tests.Support;

namespace Vdiff.Tests.Diff;

public sealed class PackagePinReaderTests : IDisposable
{
    const string CentralPath = "Directory.Packages.props";
    const string Incomplete = "package pin inventory is incomplete or inconsistent";
    static readonly PackageRule CentralRule = new("nuget-central", "**/Directory.Packages.props");
    static readonly PackageRule TextRule = new("conan-text", "**/conanfile.txt");
    static readonly PackageRule PythonRule = new("conan-python", "**/conanfile.py");

    readonly string root = Path.Combine(Path.GetTempPath(), "vdiff-pins-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    static string Central(string version) => $"""
        <Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
          <ItemGroup><PackageVersion Include="Synthetic.Lib" Version="{version}"/></ItemGroup>
        </Project>
        """;

    static Dictionary<string, string> FileAt(string path, string content) => new() { [path] = content };

    (TreeListing Listing, ExportResult Export) Side(string side, IReadOnlyDictionary<string, string> files)
    {
        var path = Path.Combine(root, side);
        var entries = new List<TreeEntry>();
        var written = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var (relative, text) in files)
        {
            var file = Path.Combine(path, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var bytes = Encoding.UTF8.GetBytes(text);
            File.WriteAllBytes(file, bytes);
            entries.Add(new TreeEntry(relative, "100644", "blob", "", bytes.LongLength, true));
            written.Add(relative, bytes.LongLength);
        }

        return (new TreeListing("", entries), new ExportResult(path, written, []));
    }

    IReadOnlyList<PackageDiff> Compare(IReadOnlyList<PackageRule> rules,
        IReadOnlyDictionary<string, string> before, IReadOnlyDictionary<string, string> after)
    {
        var (baseListing, baseExport) = Side("base", before);
        var (headListing, headExport) = Side("head", after);
        return PackagePinReader.Compare(rules, baseListing, baseExport, headListing, headExport);
    }

    [Fact]
    public void Phase5_package_reader_central_reads_root_and_namespaced_nested_pins()
    {
        var before = FileAt(CentralPath, Central("1.0"));
        var after = FileAt("nested/Directory.Packages.props", Central("2.0").Replace("</Project>", """
            <ItemGroup>
              <PackageVersion Include="Computed" Version="$(SomeVersion)"/>
              <PackageReference Include="Unrelated" Version="9.0"/>
              <PackageVersion Include="Unversioned"/>
              <PackageVersion Include="@(ComputedNames)" Version="9.0"/>
            </ItemGroup></Project>
            """, StringComparison.Ordinal));

        Assert.Equal([new PackageDiff("Synthetic.Lib", "updated", "1.0", "2.0")], Compare([CentralRule], before, after));
    }

    [Fact]
    public void Phase5_package_reader_project_reads_version_attributes_and_elements_only()
    {
        const string path = "nested/Test.csproj";
        const string before = """
            <Project><ItemGroup>
              <PackageReference Include="Kept" Version="1.0"/>
              <PackageReference Include="Removed"><Version>1.0</Version></PackageReference>
            </ItemGroup></Project>
            """;
        const string after = """
            <Project><ItemGroup>
              <PackageReference Include="Kept"><Version>2.0</Version></PackageReference>
              <PackageReference Include="Added" Version="3.0"/>
              <PackageReference Include="CentrallyManaged"/>
              <PackageReference Include="Computed"><Version>$(Variable)</Version></PackageReference>
              <PackageReference Include="Nested"><Version><Value>1.0</Value></Version></PackageReference>
              <Other Include="Unrelated" Version="1.0"/>
            </ItemGroup></Project>
            """;

        Assert.Equal(
            [new("Added", "added", null, "3.0"), new("Kept", "updated", "1.0", "2.0"), new("Removed", "removed", "1.0", null)],
            Compare([new("nuget-project", "**/*.csproj")], FileAt(path, before), FileAt(path, after)));
    }

    [Fact]
    public void Phase5_package_reader_legacy_matches_id_and_version_ordinally()
    {
        const string path = "packages.config";
        const string before = """
            <packages><package id="Public.Pin" version="1.0"/>
              <package id="public.pin" version="1.0"/></packages>
            """;
        var after = "\uFEFF<packages><package id=\"Public.Pin\" version=\"1.0-\u00e9\"/>\r\n"
            + "<package id=\"public.pin\" version=\"1.0\"/><package id=\"Unversioned\"/></packages>";

        Assert.Equal([new("Public.Pin", "updated", "1.0", "1.0-\u00e9")],
            Compare([new("nuget-packages-config", path)], FileAt(path, before), FileAt(path, after)));
    }

    [Fact]
    public void Phase5_package_reader_python_finds_only_supported_literal_requirements()
    {
        const string before = """
            class Recipe:
                requires = 'single/1.0'
                def requirements(self):
                    self.requires('called/1.0')
            """;
        const string after = """"
            """The text self.requires('docstring/1') is not a call.
            requires = "not-a-pin/1"
            """
            class Recipe:
                requires = ('single/2.0', 'tuple/1.0',)
                def requirements(self):
                    self.requires(
                        "called/[>=1 <3]@Testing/Beta#revision",
                        headers=True,
                    )
                    self.requires("computed/1" + suffix)
                    self.requires(f"interpolated/{version}")
                    other.self.requires("other/1")
                    other.requires = "other-namespace/1"
                    # self.requires("ignored/1")
            class Another:
                requires = [
                    'list/1.0',  # same-line comment
                    "list-revision/1.0#rev",
                ]
                text = 'self.requires("quoted/1")'
                calls = options(
                    requires="keyword/1",
                )
                calls = (other.
                    self.requires("other-multiline/1"))
                requires = 'bare-tuple/1.0', 'tuple/1.0'
                setting = f"{ {'lookalike': '''self.requires("embedded/1")'''} }"
            """";

        Assert.Equal(
            [new("bare-tuple", "added", null, "1.0"), new("called", "updated", "1.0", "[>=1 <3]@Testing/Beta"), new("list", "added", null, "1.0"),
             new("list-revision", "added", null, "1.0"), new("single", "updated", "1.0", "2.0"),
             new("tuple", "added", null, "1.0")],
            Compare([PythonRule], FileAt("conanfile.py", before), FileAt("conanfile.py", after)));
    }

    [Fact]
    public void Phase5_package_reader_text_preserves_channel_ranges_and_ignores_revisions()
    {
        const string path = "nested/conanfile.txt";
        const string before = "[requires]\r\npin/[>=1 <2]@owner/Beta#before\r\nstable/1.0#before\r\n";
        const string after = """
            [requires] # literal requirements
            # commented/2.0
            "pin/[>=1 <3]@owner/beta#after" # description
            stable/1.0#after
            [tool_requires]
            tool/2.0
            """;

        Assert.Equal([new("pin", "updated", "[>=1 <2]@owner/Beta", "[>=1 <3]@owner/beta")],
            Compare([TextRule], FileAt(path, before), FileAt(path, after)));
    }

    [Fact]
    public void Phase5_package_reader_deduplicates_rules_and_compares_full_ordinal_inventories()
    {
        const string pin = "[requires]\nkept/1.0\n";
        var before = new Dictionary<string, string>
        {
            ["conanfile.txt"] = pin, ["other/conanfile.txt"] = pin, ["old/conanfile.txt"] = "[requires]\nmove/1.0\n",
        };
        var after = new Dictionary<string, string>
        {
            ["other/conanfile.txt"] = pin, ["new/conanfile.txt"] = before["old/conanfile.txt"],
            ["unselected/Conanfile.txt"] = "[requires]\nkept/9.0\n",
            ["conan.lock"] = "[requires]\nkept/9.0\n",
        };

        Assert.Empty(Compare([TextRule, TextRule, new("conan-text", "other/**"), new("conan-text", "conan.lock")], before, after));
    }

    [Fact]
    public void Phase5_package_reader_different_literals_for_one_name_fail_closed()
    {
        var head = FileAt(CentralPath, Central("2.0"));
        head["conanfile.txt"] = "[requires]\nSynthetic.Lib/3.0\n";
        Assert.Equal(Incomplete, Assert.Throws<VdiffException>(
            () => Compare([TextRule, CentralRule], FileAt(CentralPath, Central("1.0")), head)).Message);
    }

    [Fact]
    public void Phase5_package_reader_rejects_doctype()
    {
        Assert.Equal(Incomplete, Assert.Throws<VdiffException>(() => Compare([CentralRule],
            FileAt(CentralPath, Central("1.0")),
            FileAt(CentralPath, "<!DOCTYPE Project []>\n" + Central("2.0")))).Message);
    }

    [Theory]
    [InlineData("conan-python", "conanfile.py", "requires = 'kept/1.0'", "requires = ['kept/2.0'")]
    [InlineData("conan-text", "conanfile.txt", "[requires]\nkept/1.0\n", "[requires\nkept/2.0\n")]
    public void Phase5_package_reader_rejects_malformed_requirement_syntax(string kind, string path, string before, string after)
    {
        Assert.Equal(Incomplete, Assert.Throws<VdiffException>(() =>
            Compare([new(kind, path)], FileAt(path, before), FileAt(path, after))).Message);
    }

    [Fact]
    public void Phase5_package_reader_rejects_nonregular()
    {
        using var repo = new SyntheticRepo();
        repo.Write(CentralPath, Central("1.0"));
        var baseId = repo.Commit("base");
        repo.AddCacheInfo("120000", repo.WriteBlob("synthetic-link-label"), CentralPath);
        var headId = repo.Commit("head");
        var exporter = new TreeExporter(repo.RepoDir);
        var baseListing = exporter.List(baseId);
        var headListing = exporter.List(headId);
        Assert.Equal("120000", Assert.Single(headListing.Entries).Mode);
        var baseExport = exporter.Export(baseListing, Path.Combine(repo.Root, "base"), ExportLimits.Default, TreeExporter.NoPriorityPaths);
        var headExport = exporter.Export(headListing, Path.Combine(repo.Root, "head"), ExportLimits.Default, TreeExporter.NoPriorityPaths);
        Assert.Empty(headExport.Written);

        Assert.Equal(Incomplete, Assert.Throws<VdiffException>(() =>
            PackagePinReader.Compare([CentralRule], baseListing, baseExport, headListing, headExport)).Message);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("oversized")]
    [InlineData("invalid-utf8")]
    [InlineData("malformed-xml")]
    public void Phase5_package_reader_rejects_incomplete_actual_exports(string defect)
    {
        var (baseListing, baseExport) = Side("base", FileAt(CentralPath, Central("1.0")));
        var (headListing, headExport) = Side("head", FileAt(CentralPath, defect == "malformed-xml" ? "<Project>" : Central("2.0")));
        var path = Path.Combine(headExport.Root, CentralPath);
        switch (defect)
        {
            case "missing":
                File.Delete(path);
                break;
            case "oversized":
                using (var stream = File.OpenWrite(path))
                {
                    stream.SetLength(ExportLimits.Default.MaxFileBytes + 1);
                }
                break;
            case "invalid-utf8":
                using (var stream = File.OpenWrite(path))
                {
                    stream.WriteByte(0xFF);
                }
                break;
        }

        Assert.Equal(Incomplete, Assert.Throws<VdiffException>(() =>
            PackagePinReader.Compare([CentralRule], baseListing, baseExport, headListing, headExport)).Message);
    }
}
