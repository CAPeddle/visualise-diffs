using System.Text;
using Vdiff.Core;
using Vdiff.Core.Config;

namespace Vdiff.Tests.Config;

/// <summary>
/// The union of the file's <c>include</c> and <c>blank</c> lists with the command line's (D-05, R-02):
/// the file's values in file order, then the command line's values not already present in command line
/// order, each once, and the caps of 256 names and 64 globs hold for the union.
/// </summary>
[Trait("Category", "Extractors")]
public class ConfigUnionTests
{
    static EffectiveConfig Merge(string yaml, string[] cliInclude, string[] cliBlank) =>
        ConfigLoader.Merge(ConfigLoader.Parse(new UTF8Encoding(false).GetBytes(yaml)), cliInclude, cliBlank);

    [Fact]
    public void Blank_names_in_the_file_and_the_flags_appear_once_file_first_then_new_flag_names_in_flag_order()
    {
        var config = Merge("blank: [B, A, B]\n", [], ["A", "C"]);

        Assert.Equal(["B", "A", "C"], config.Blank);
    }

    [Fact]
    public void Include_globs_follow_the_same_rule()
    {
        var config = Merge("include: [\"b/**\", \"a/**\", \"b/**\"]\n", ["a/**", "c/**"], []);

        Assert.Equal(["b/**", "a/**", "c/**"], config.Include);
    }

    [Fact]
    public void A_repeated_flag_collapses_to_its_first_occurrence()
    {
        var config = Merge("{}", ["x/**", "y/**", "x/**"], ["Z", "Y", "Z"]);

        Assert.Equal(["x/**", "y/**"], config.Include);
        Assert.Equal(["Z", "Y"], config.Blank);
    }

    [Fact]
    public void Without_a_file_the_flags_alone_make_the_lists()
    {
        var config = ConfigLoader.Merge(null, ["x/**"], ["Z"]);

        Assert.Equal(["x/**"], config.Include);
        Assert.Equal(["Z"], config.Blank);
        Assert.False(config.FromFile);
    }

    [Fact]
    public void Names_are_compared_ordinally_so_case_makes_a_different_name()
    {
        var config = Merge("blank: [Foo]\n", [], ["FOO", "Foo"]);

        Assert.Equal(["Foo", "FOO"], config.Blank);
    }

    static string Names(int count) => string.Join(", ", Enumerable.Range(0, count).Select(i => "F" + i));

    static string[] CliNames(int count) => [.. Enumerable.Range(0, count).Select(i => "C" + i)];

    [Fact]
    public void A_union_of_more_than_256_names_exits_1_and_exactly_256_is_accepted()
    {
        var over = Assert.Throws<VdiffException>(() => Merge("blank: [" + Names(200) + "]\n", [], CliNames(57)));
        Assert.Equal("at most 256 macro names are allowed across .visualise-diffs.yml and --blank", over.Message);

        Assert.Equal(256, Merge("blank: [" + Names(200) + "]\n", [], CliNames(56)).Blank.Count);
    }

    [Fact]
    public void Names_present_in_both_count_once_towards_the_cap()
    {
        // 200 file names plus 100 flag names of which 60 repeat the file's: 240 distinct.
        string[] cli = [.. Enumerable.Range(0, 60).Select(i => "F" + i), .. CliNames(40)];

        Assert.Equal(240, Merge("blank: [" + Names(200) + "]\n", [], cli).Blank.Count);
    }

    [Fact]
    public void A_union_of_more_than_64_globs_exits_1_and_exactly_64_is_accepted()
    {
        string Globs(int count, string prefix) => string.Join(", ", Enumerable.Range(0, count).Select(i => prefix + i + "/**"));
        string[] Cli(int count) => [.. Enumerable.Range(0, count).Select(i => "c" + i + "/**")];

        var over = Assert.Throws<VdiffException>(() => Merge("include: [" + Globs(60, "f") + "]\n", Cli(5), []));
        Assert.Equal("at most 64 include globs are allowed across .visualise-diffs.yml and --include", over.Message);

        Assert.Equal(64, Merge("include: [" + Globs(60, "f") + "]\n", Cli(4), []).Include.Count);
    }
}
