using Vdiff.Core;
using Vdiff.Core.Cli;
using Vdiff.Tests.Support;

namespace Vdiff.Tests;

/// <summary>The command line surface (D-03): arguments are checked before git or the file system is touched.</summary>
[Collection("sidecar")]
public class CliOptionsTests
{
    const string Hex = "0123456789abcdef0123456789abcdef01234567";

    static string[] Valid(params string[] extra) =>
        ["--repo", "r", "--base", Hex, "--head", "abcdef1", "--out", "o", .. extra];

    [Fact]
    public void Help_prints_usage_to_stdout_and_exits_zero()
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        var exit = CliApp.Run(["--help"], stdout, stderr);

        Assert.Equal(0, exit);
        Assert.Contains("--repo", stdout.ToString());
        Assert.Equal("", stderr.ToString());
    }

    [Fact]
    public void Valid_arguments_parse_with_repeatable_blank_and_include()
    {
        var options = CliOptions.Parse(Valid("--blank", "EXPORT_API", "--blank", "_X1", "--include", "include/**"));

        Assert.Equal("r", options.Repo);
        Assert.Equal(Hex, options.Base);
        Assert.Equal("abcdef1", options.Head);
        Assert.Equal("o", options.Out);
        Assert.Equal(["EXPORT_API", "_X1"], options.Blank);
        Assert.Equal(["include/**"], options.Include);
        Assert.False(options.Help);
    }

    [Theory]
    [InlineData("--repo")]
    [InlineData("--base")]
    [InlineData("--head")]
    [InlineData("--out")]
    public void A_missing_required_flag_is_an_error(string flag)
    {
        var args = Valid().ToList();
        var at = args.IndexOf(flag);
        args.RemoveRange(at, 2);

        var error = Assert.Throws<VdiffException>(() => CliOptions.Parse(args));
        Assert.Contains(flag, error.Message);
    }

    [Theory]
    [InlineData("--base", "main")]
    [InlineData("--base", "abc12")]
    [InlineData("--head", "--upload-pack=x")]
    [InlineData("--head", "abcdefg")]
    public void A_commit_id_must_be_seven_to_sixty_four_hexadecimal_characters(string flag, string value)
    {
        var args = Valid().ToList();
        args[args.IndexOf(flag) + 1] = value;

        Assert.Throws<VdiffException>(() => CliOptions.Parse(args));
    }

    [Fact]
    public void Unknown_duplicate_and_valueless_arguments_are_errors()
    {
        Assert.Throws<VdiffException>(() => CliOptions.Parse(Valid("--verbose")));
        Assert.Throws<VdiffException>(() => CliOptions.Parse(Valid("--out", "again")));
        Assert.Throws<VdiffException>(() => CliOptions.Parse(["--repo"]));
        Assert.Throws<VdiffException>(() => CliOptions.Parse(["--repo", "--base", Hex]));
    }

    [Fact]
    public void Keep_trees_is_a_flag_without_a_value_and_defaults_to_false()
    {
        Assert.False(CliOptions.Parse(Valid()).KeepTrees);
        Assert.True(CliOptions.Parse(Valid("--keep-trees")).KeepTrees);

        // Anywhere on the line, between other flags too: it consumes nothing that follows.
        var args = new[] { "--repo", "r", "--keep-trees", "--base", Hex, "--head", "abcdef1", "--out", "o" };
        var options = CliOptions.Parse(args);
        Assert.True(options.KeepTrees);
        Assert.Equal("r", options.Repo);
        Assert.Equal(Hex, options.Base);
    }

    [Fact]
    public void Keep_trees_given_twice_or_followed_by_a_stray_token_is_an_error()
    {
        var twice = Assert.Throws<VdiffException>(() => CliOptions.Parse(Valid("--keep-trees", "--keep-trees")));
        Assert.Equal("--keep-trees may be given only once", twice.Message);

        var stray = Assert.Throws<VdiffException>(() => CliOptions.Parse(Valid("--keep-trees", "stray")));
        Assert.StartsWith("unknown argument 'stray'", stray.Message);
    }

    [Fact]
    public void A_flag_that_needs_a_value_is_not_given_keep_trees_as_its_value()
    {
        var args = new[] { "--repo", "r", "--base", Hex, "--head", "abcdef1", "--out", "--keep-trees" };

        var error = Assert.Throws<VdiffException>(() => CliOptions.Parse(args));

        Assert.Equal("--out needs a value", error.Message);
    }

    [Fact]
    public void The_usage_text_names_keep_trees()
    {
        Assert.Contains("--keep-trees", CliOptions.Usage);
    }

    [Fact]
    public void Pr_is_a_flag_without_a_value_that_replaces_base_and_head()
    {
        var options = CliOptions.Parse(["--pr", "--repo", "r", "--out", "o"]);

        Assert.True(options.Pr);
        Assert.Equal("", options.Base);
        Assert.Equal("", options.Head);
        Assert.Equal("r", options.Repo);
        Assert.Equal("o", options.Out);
        Assert.False(options.KeepTrees);

        // Anywhere on the line, and next to --keep-trees: it consumes nothing that follows.
        var spread = CliOptions.Parse(["--repo", "r", "--pr", "--keep-trees", "--out", "o"]);
        Assert.True(spread.Pr);
        Assert.True(spread.KeepTrees);
        Assert.False(CliOptions.Parse(Valid()).Pr);
    }

    [Theory]
    [InlineData("--base")]
    [InlineData("--head")]
    public void Pr_together_with_base_or_head_is_an_error_naming_pr(string flag)
    {
        var args = new[] { "--pr", "--repo", "r", "--out", "o", flag, Hex };

        var error = Assert.Throws<VdiffException>(() => CliOptions.Parse(args));

        Assert.Equal("--pr cannot be combined with --base or --head", error.Message);
    }

    [Fact]
    public void Pr_together_with_both_base_and_head_is_an_error_even_when_they_are_valid()
    {
        var error = Assert.Throws<VdiffException>(() => CliOptions.Parse(Valid("--pr")));

        Assert.Contains("--pr", error.Message);
    }

    [Fact]
    public void Pr_given_twice_is_an_error_and_pr_still_needs_repo_and_out()
    {
        var twice = Assert.Throws<VdiffException>(() => CliOptions.Parse(["--pr", "--pr", "--repo", "r", "--out", "o"]));
        Assert.Equal("--pr may be given only once", twice.Message);

        Assert.Contains("--repo", Assert.Throws<VdiffException>(() => CliOptions.Parse(["--pr", "--out", "o"])).Message);
        Assert.Contains("--out", Assert.Throws<VdiffException>(() => CliOptions.Parse(["--pr", "--repo", "r"])).Message);
    }

    [Fact]
    public void Offline_mode_still_needs_base_and_head_and_the_usage_names_pr()
    {
        var withoutBase = Valid().ToList();
        withoutBase.RemoveRange(withoutBase.IndexOf("--base"), 2);
        Assert.Contains("--base", Assert.Throws<VdiffException>(() => CliOptions.Parse(withoutBase)).Message);

        var withoutHead = Valid().ToList();
        withoutHead.RemoveRange(withoutHead.IndexOf("--head"), 2);
        Assert.Contains("--head", Assert.Throws<VdiffException>(() => CliOptions.Parse(withoutHead)).Message);

        Assert.Contains("--pr", CliOptions.Usage);
    }

    [Fact]
    public void Azure_devops_variables_never_change_an_offline_run()
    {
        var variables = new Dictionary<string, string>
        {
            ["SYSTEM_PULLREQUEST_PULLREQUESTID"] = "7",
            ["SYSTEM_PULLREQUEST_SOURCECOMMITID"] = Hex,
            ["SYSTEM_PULLREQUEST_TARGETBRANCH"] = "refs/heads/main",
            ["BUILD_SOURCEVERSION"] = Hex,
        };
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        // No --pr and no --base: still the offline error, whatever the pipeline variables say (D-13).
        var exit = CliApp.Run(
            ["--repo", "r", "--out", "o"], stdout, stderr,
            new CliHooks(GetEnvironmentVariable: name => variables.TryGetValue(name, out var value) ? value : null));

        Assert.Equal(1, exit);
        Assert.Equal("vdiff: --base is required; try --help\n", stderr.ToString());
    }

    [Fact]
    public void Blank_names_must_be_ascii_identifiers_and_limits_hold()
    {
        Assert.Throws<VdiffException>(() => CliOptions.Parse(Valid("--blank", "1ABC")));
        Assert.Throws<VdiffException>(() => CliOptions.Parse(Valid("--blank", "A-B")));
        Assert.Throws<VdiffException>(() => CliOptions.Parse(Valid("--blank", "ÄX")));
        Assert.Throws<VdiffException>(() =>
            CliOptions.Parse(Valid([.. Enumerable.Range(0, 257).SelectMany(i => new[] { "--blank", "M" + i })])));
        Assert.Throws<VdiffException>(() =>
            CliOptions.Parse(Valid([.. Enumerable.Range(0, 65).SelectMany(i => new[] { "--include", "g" + i })])));
        Assert.Throws<VdiffException>(() => CliOptions.Parse(Valid("--include", new string('a', 513))));
        Assert.Throws<VdiffException>(() => CliOptions.Parse(Valid("--include", "a\0b")));
        Assert.Throws<VdiffException>(() => CliOptions.Parse(Valid("--include", "")));
    }

    [Theory]
    [InlineData("FOO\n")]
    [InlineData("FOO\r\n")]
    [InlineData("\nFOO")]
    public void A_blank_name_with_a_line_feed_is_refused_with_the_name_message_WR_06(string name)
    {
        var e = Assert.Throws<VdiffException>(() => CliOptions.Parse(Valid("--blank", name)));

        Assert.StartsWith("a --blank name must be an ASCII identifier of at most 128 characters", e.Message);
        Assert.False(CliOptions.IsMacroName(name));
        Assert.True(CliOptions.IsMacroName("FOO"));
        Assert.False(CliOptions.IsMacroName(""));
        Assert.False(CliOptions.IsMacroName(new string('A', 129)));
        Assert.True(CliOptions.IsMacroName(new string('A', 128)));
    }

    [Fact]
    public void A_failure_exits_one_with_a_vdiff_message_on_stderr_and_nothing_on_stdout()
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        var exit = CliApp.Run(["--repo", "r"], stdout, stderr);

        Assert.Equal(1, exit);
        Assert.StartsWith("vdiff: ", stderr.ToString());
        Assert.Equal("", stdout.ToString());
    }

    [Fact]
    public void Containment_is_checked_on_directory_boundaries()
    {
        var root = Path.Combine(Path.GetTempPath(), "vdiff-contain", "repo");

        Assert.True(CliApp.IsSameOrUnder(root, root));
        Assert.True(CliApp.IsSameOrUnder(Path.Combine(root, "out"), root));
        Assert.True(CliApp.IsSameOrUnder(Path.Combine(root, "a", "..", "b"), root));
        Assert.False(CliApp.IsSameOrUnder(root + "-out", root));
        Assert.False(CliApp.IsSameOrUnder(Path.Combine(root, "..", "out"), root));
        Assert.Equal(OperatingSystem.IsWindows(), CliApp.IsSameOrUnder(root.ToUpperInvariant() + Path.DirectorySeparatorChar + "x", root));
    }
}
