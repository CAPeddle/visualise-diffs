using System.Text;
using Vdiff.Core;
using Vdiff.Core.Config;

namespace Vdiff.Tests.Config;

/// <summary>
/// <c>ConfigLoader.Parse</c> and <c>ConfigLoader.Merge</c> without a repository (D-04): every Phase 4 key is
/// accepted and typed, the empty document is the defaults (R-02), and each rule violation exits 1 with a fixed
/// message that names the key or the position and never echoes a value from the file.
/// </summary>
[Trait("Category", "Extractors")]
public class ConfigLoaderTests
{
    const string EveryKey =
        "include: [\"src/**\", \"inc/*.h\"]\n" +
        "exclude: [\"gen/**\"]\n" +
        "blank: [EXPORT_API, LIB_CALL]\n" +
        "default_exclusions:\n" +
        "  tests: false\n" +
        "  designer: true\n" +
        "  generated: false\n" +
        "  build_output: true\n" +
        "  vendored: false\n" +
        "csharp:\n" +
        "  projects: [\"app/*.csproj\"]\n" +
        "  max_unresolved_share: 0.5\n" +
        "cpp_cli:\n" +
        "  include: [\"cli/**\"]\n" +
        "  exclude: [\"cli/old/**\"]\n";

    static EffectiveConfig Effective(string yaml, string[]? cliInclude = null, string[]? cliBlank = null) =>
        ConfigLoader.Merge(ConfigLoader.Parse(new UTF8Encoding(false).GetBytes(yaml)), cliInclude ?? [], cliBlank ?? []);

    static string Failure(string yaml, string[]? cliInclude = null, string[]? cliBlank = null) =>
        Assert.Throws<VdiffException>(() => Effective(yaml, cliInclude, cliBlank)).Message;

    [Fact]
    public void A_file_with_every_key_parses_and_each_key_reaches_the_effective_config()
    {
        var config = Effective(EveryKey);

        Assert.Equal(["src/**", "inc/*.h"], config.Include);
        Assert.Equal(["gen/**"], config.Exclude);
        Assert.Equal(["EXPORT_API", "LIB_CALL"], config.Blank);
        Assert.Equal(new DefaultExclusionSet(Tests: false, Designer: true, Generated: false, BuildOutput: true, Vendored: false), config.DefaultExclusions);
        Assert.Equal(["app/*.csproj"], config.CsharpProjects);
        Assert.Equal(0.5m, config.MaxUnresolvedShare);
        Assert.Equal(["cli/**"], config.CppCliInclude);
        Assert.Equal(["cli/old/**"], config.CppCliExclude);
        Assert.True(config.FromFile);
    }

    [Theory]
    [InlineData("CSharp:\n  projects: [a]\n")]
    [InlineData("Default_Exclusions:\n  tests: false\n")]
    [InlineData("csharp:\n  bogus: 1\n")]
    [InlineData("secret_key_name: 1\n")]
    public void An_unknown_key_exits_with_the_unknown_key_category_and_never_echoes_it(string yaml)
    {
        var message = Failure(yaml);

        Assert.StartsWith(".visualise-diffs.yml in the base commit is not valid at line ", message);
        Assert.EndsWith(": unknown key", message);
        Assert.DoesNotContain("secret_key_name", message);
        Assert.DoesNotContain("bogus", message);
        Assert.DoesNotContain("CSharp", message);
    }

    [Theory]
    [InlineData("include: 5\n", "wrong value type")]
    [InlineData("include: [a, [b]]\n", "wrong value type")]
    [InlineData("include: {a: b}\n", "wrong value type")]
    [InlineData("csharp: {max_unresolved_share: not-a-number}\n", "wrong value type")]
    [InlineData("default_exclusions: {tests: maybe}\n", "wrong value type")]
    [InlineData("include: [a\n", "invalid YAML")]
    [InlineData("a: b: c\n", "invalid YAML")]
    public void A_wrong_value_type_or_malformed_yaml_exits_with_a_fixed_category_and_a_position(string yaml, string category)
    {
        var message = Failure(yaml);

        Assert.StartsWith(".visualise-diffs.yml in the base commit is not valid at line ", message);
        Assert.Matches(@"line \d+, column \d+: ", message);
        Assert.EndsWith(": " + category, message);
        Assert.DoesNotContain("not-a-number", message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("# only a comment\n")]
    [InlineData("{}")]
    [InlineData("blank: []\n")]
    [InlineData("include: []\nexclude: []\ncsharp: {}\ncpp_cli: {}\ndefault_exclusions: {}\n")]
    public void An_empty_document_is_the_defaults_without_an_error(string yaml)
    {
        var config = Effective(yaml);

        Assert.Equal(EffectiveConfig.Defaults with { FromFile = true }, config, new ConfigComparer());
        Assert.Empty(config.Include);
        Assert.Empty(config.Blank);
        Assert.Equal(ConfigLoader.DefaultMaxUnresolvedShare, config.MaxUnresolvedShare);
        Assert.Equal(DefaultExclusionSet.AllOn, config.DefaultExclusions);
    }

    [Fact]
    public void An_empty_blank_list_equals_an_absent_blank_key()
    {
        Assert.Equal(Effective("blank: []\n").Blank, Effective("{}").Blank);
        Assert.Equal(Effective("include: []\n").Include, Effective("{}").Include);
    }

    [Theory]
    [InlineData("blank: [\"FOO\\n\"]\n", "blank")]
    [InlineData("blank: [\"9X\"]\n", "blank")]
    [InlineData("blank: [\"A-B\"]\n", "blank")]
    [InlineData("blank: [null]\n", "blank")]
    [InlineData("include: [\"\"]\n", "include")]
    [InlineData("include: [null]\n", "include")]
    [InlineData("include: [\"a\\u0000b\"]\n", "include")]
    [InlineData("include: [\"./\"]\n", "include")]
    [InlineData("exclude: [\"\"]\n", "exclude")]
    [InlineData("cpp_cli: {include: [\"\"]}\n", "cpp_cli.include")]
    [InlineData("cpp_cli: {exclude: [null]}\n", "cpp_cli.exclude")]
    [InlineData("csharp: {projects: [\"\"]}\n", "csharp.projects")]
    [InlineData("csharp: {max_unresolved_share: 1.5}\n", "csharp.max_unresolved_share")]
    [InlineData("csharp: {max_unresolved_share: -0.1}\n", "csharp.max_unresolved_share")]
    public void A_value_that_breaks_a_rule_exits_with_a_message_naming_the_key(string yaml, string key)
    {
        var message = Failure(yaml);

        Assert.Contains(key + " in .visualise-diffs.yml", message);
    }

    [Fact]
    public void A_macro_name_of_129_characters_and_a_513_character_glob_are_refused()
    {
        Assert.Contains("blank in .visualise-diffs.yml", Failure("blank: [" + new string('A', 129) + "]\n"));
        Assert.Contains("include in .visualise-diffs.yml", Failure("include: [\"" + new string('a', 513) + "\"]\n"));
        Assert.Equal([new string('A', 128)], Effective("blank: [" + new string('A', 128) + "]\n").Blank);
        Assert.Equal([new string('a', 512)], Effective("include: [\"" + new string('a', 512) + "\"]\n").Include);
    }

    [Fact]
    public void The_share_bounds_zero_and_one_are_accepted()
    {
        Assert.Equal(0m, Effective("csharp: {max_unresolved_share: 0}\n").MaxUnresolvedShare);
        Assert.Equal(1m, Effective("csharp: {max_unresolved_share: 1}\n").MaxUnresolvedShare);
    }

    [Theory]
    [InlineData("{}", 600, 500, 200, 200, 100)]
    [InlineData("rename_type: {}", 600, 500, 200, 200, 100)]
    [InlineData("rename_type: {threshold_milli: 0}", 0, 500, 200, 200, 100)]
    [InlineData("rename_type: {threshold_milli: 1000}", 1000, 500, 200, 200, 100)]
    [InlineData("rename_type: {weights: {member_jaccard: 700, same_file_or_rename_pair: 100, same_namespace: 100, same_bases: 100}}",
        600, 700, 100, 100, 100)]
    public void Phase5_rename_profile_settings(string yaml, int threshold, int members, int file, int ns, int bases)
    {
        Assert.Equal(new TypeRenameProfile(threshold, members, file, ns, bases), Effective(yaml).RenameType);
    }

    [Theory]
    [InlineData("rename_type: {threshold_milli: -1}", "threshold_milli in .visualise-diffs.yml")]
    [InlineData("rename_type: {threshold_milli: 1001}", "threshold_milli in .visualise-diffs.yml")]
    [InlineData("rename_type: {threshold_milli: null}", "threshold_milli in .visualise-diffs.yml")]
    [InlineData("rename_type: {threshold_milli: 0.6}", "wrong value type")]
    [InlineData("rename_type: {threshold_milli: 2147483648}", "wrong value type")]
    [InlineData("rename_type: {threshold_milli: secret_payload}", "wrong value type")]
    [InlineData("rename_type: {weights: null}", "weights in .visualise-diffs.yml")]
    [InlineData("rename_type: {weights: {member_jaccard: 1000}}", "weights in .visualise-diffs.yml")]
    [InlineData("rename_type: {weights: {member_jaccard: 1000, same_file_or_rename_pair: 0, same_namespace: 0, same_bases: null}}", "weights in .visualise-diffs.yml")]
    [InlineData("rename_type: {weights: {member_jaccard: 500, same_file_or_rename_pair: 200, same_namespace: 200, same_bases: 99}}", "weights in .visualise-diffs.yml")]
    [InlineData("rename_type: {weights: {member_jaccard: 1001, same_file_or_rename_pair: 0, same_namespace: 0, same_bases: -1}}", "weights in .visualise-diffs.yml")]
    [InlineData("rename_type: {weights: {member_jaccard: 0, same_file_or_rename_pair: 0, same_namespace: 0, same_bases: 0}}", "weights in .visualise-diffs.yml")]
    [InlineData("rename_type: {weights: {member_jaccard: 2147483647, same_file_or_rename_pair: 2147483647, same_namespace: 1002, same_bases: 0}}", "weights in .visualise-diffs.yml")]
    [InlineData("rename_type: {weights: {member_jaccard: 2147483648, same_file_or_rename_pair: 0, same_namespace: 0, same_bases: 0}}", "wrong value type")]
    [InlineData("rename_type: {weights: {secret_key: 10}}", "unknown key")]
    public void Phase5_rename_profile_settings_reject_invalid_values_without_echoing_them(string yaml, string expected)
    {
        var message = Failure(yaml);

        Assert.Contains(expected, message);
        Assert.DoesNotContain("secret_payload", message);
        Assert.DoesNotContain("secret_key", message);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("packages: []")]
    [InlineData("packages: null")]
    public void Phase5_package_rules_config_disables_empty_rules(string yaml) => Assert.Empty(Effective(yaml).PackageRules);

    [Fact]
    public void Phase5_package_rules_config_accepts_each_kind_and_deduplicates_normalized_paths()
    {
        var config = Effective("""
            packages:
              - {kind: nuget-central, path: './**/Directory.Packages.props'}
              - {kind: nuget-central, path: '**/Directory.Packages.props'}
              - {kind: nuget-project, path: 'src/**/*.csproj'}
              - {kind: nuget-packages-config, path: packages.config}
              - {kind: conan-python, path: conanfile.py}
              - {kind: conan-text, path: 'nested/conanfile.txt'}
            """);

        Assert.Equal(
            [("nuget-central", "**/Directory.Packages.props"), ("nuget-project", "src/**/*.csproj"),
             ("nuget-packages-config", "packages.config"), ("conan-python", "conanfile.py"), ("conan-text", "nested/conanfile.txt")],
            config.PackageRules.Select(rule => (rule.Kind, rule.Path)));
    }

    [Theory]
    [InlineData("packages: [null]", "packages in .visualise-diffs.yml")]
    [InlineData("packages: [private_sentinel]", "wrong value type")]
    [InlineData("packages: {kind: nuget-central, path: props}", "wrong value type")]
    [InlineData("packages: [{kind: null, path: props}]", "packages.kind")]
    [InlineData("packages: [{kind: Nuget-central, path: props}]", "packages.kind")]
    [InlineData("packages: [{kind: private_sentinel, path: props}]", "packages.kind")]
    [InlineData("packages: [{kind: [nuget-central], path: props}]", "wrong value type")]
    [InlineData("packages: [{kind: nuget-central, private_sentinel: bad}]", "unknown key")]
    [InlineData("packages: [{kind: nuget-central, path: null}]", "packages.path")]
    [InlineData("packages: [{kind: nuget-central, path: './'}]", "packages.path")]
    [InlineData("packages: [{kind: nuget-central, path: './nested/../private_sentinel'}]", "packages.path")]
    [InlineData("packages: [{kind: nuget-central, path: '/private_sentinel'}]", "packages.path")]
    [InlineData("packages: [{kind: nuget-central, path: 'C:/private_sentinel'}]", "packages.path")]
    [InlineData("packages: [{kind: nuget-central, path: 'C:private_sentinel'}]", "packages.path")]
    public void Phase5_package_rules_config_sanitizes_invalid_values(string yaml, string expected)
    {
        var message = Failure(yaml);

        Assert.Contains(expected, message);
        Assert.DoesNotContain("private_sentinel", message);
    }

    [Fact]
    public void Phase5_package_rules_config_rejects_over_limit_paths_and_lists()
    {
        string Rules(int count) => "packages:\n" + string.Concat(Enumerable.Repeat("  - {kind: conan-text, path: conanfile.txt}\n", count));

        Assert.Single(Effective(Rules(64)).PackageRules);
        Assert.Contains("packages in .visualise-diffs.yml", Failure(Rules(65)));
        Assert.Contains("packages.path", Failure("packages: [{kind: conan-text, path: '" + new string('a', 513) + "'}]"));
    }

    [Fact]
    public void A_list_over_its_cap_in_the_file_is_refused()
    {
        var names = string.Join(", ", Enumerable.Range(0, 257).Select(i => "M" + i));
        var globs = string.Join(", ", Enumerable.Range(0, 65).Select(i => "g" + i));

        Assert.Contains("blank in .visualise-diffs.yml", Failure("blank: [" + names + "]\n"));
        Assert.Contains("include in .visualise-diffs.yml", Failure("include: [" + globs + "]\n"));
        Assert.Contains("exclude in .visualise-diffs.yml", Failure("exclude: [" + globs + "]\n"));
    }

    [Fact]
    public void A_file_over_64_kib_exits_with_the_size_message()
    {
        var bytes = new byte[ConfigLoader.MaxConfigBytes + 1];
        Array.Fill(bytes, (byte)'#');

        var e = Assert.Throws<VdiffException>(() => ConfigLoader.Parse(bytes));

        Assert.Equal(".visualise-diffs.yml in the base commit is larger than 64 KiB", e.Message);
    }

    [Fact]
    public void A_file_of_exactly_64_kib_is_read()
    {
        var bytes = new byte[ConfigLoader.MaxConfigBytes];
        Array.Fill(bytes, (byte)'#');

        Assert.NotNull(ConfigLoader.Parse(bytes));
    }

    [Fact]
    public void A_leading_byte_order_mark_is_dropped_and_a_lone_invalid_byte_exits_with_the_utf8_message()
    {
        byte[] bom = [0xEF, 0xBB, 0xBF];
        byte[] withBom = [.. bom, .. new UTF8Encoding(false).GetBytes("blank: [EXPORT_API]\n")];

        Assert.Equal(["EXPORT_API"], ConfigLoader.Merge(ConfigLoader.Parse(withBom), [], []).Blank);

        var e = Assert.Throws<VdiffException>(() => ConfigLoader.Parse([0xFF]));
        Assert.Equal(".visualise-diffs.yml in the base commit is not valid UTF-8", e.Message);
    }

    // Records compare list members by reference; this compares the lists by content.
    sealed class ConfigComparer : IEqualityComparer<EffectiveConfig>
    {
        public bool Equals(EffectiveConfig? x, EffectiveConfig? y) =>
            x is not null && y is not null
            && x.Include.SequenceEqual(y.Include) && x.Exclude.SequenceEqual(y.Exclude) && x.Blank.SequenceEqual(y.Blank)
            && x.DefaultExclusions == y.DefaultExclusions && x.CsharpProjects.SequenceEqual(y.CsharpProjects)
            && x.MaxUnresolvedShare == y.MaxUnresolvedShare
            && x.CppCliInclude.SequenceEqual(y.CppCliInclude) && x.CppCliExclude.SequenceEqual(y.CppCliExclude)
            && x.FromFile == y.FromFile;

        public int GetHashCode(EffectiveConfig obj) => obj.FromFile.GetHashCode();
    }
}
