using Vdiff.Core;
using Vdiff.Core.Ado;

namespace Vdiff.Tests.Ado;

/// <summary>
/// Every pull-request variable fails closed (R-01 empty edge, T-03-21, T-03-22): the message names the
/// variable and never the value. The reader is a dictionary, so nothing here touches the process environment.
/// </summary>
[Trait("Category", "Git")]
public sealed class PrContextTests : IDisposable
{
    const string Source = "0123456789abcdef0123456789abcdef01234567";
    const string Merge = "89abcdef0123456789abcdef0123456789abcdef";

    readonly string _temp;

    public PrContextTests()
    {
        _temp = Path.Combine(Path.GetTempPath(), "vdiff-prctx-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_temp);
    }

    public void Dispose() => Directory.Delete(_temp, recursive: true);

    Dictionary<string, string> Valid() => PrAnalysisTests.PrVariables(Source, Merge, _temp);

    static PrContext Read(Dictionary<string, string> variables) =>
        PrContext.FromEnvironment(name => variables.TryGetValue(name, out var value) ? value : null);

    // environment name, Azure DevOps name, a broken value ("{TEMP}" stands for a path that does not exist)
    public static TheoryData<string, string, string> Broken()
    {
        var data = new TheoryData<string, string, string>();
        foreach (var value in new[] { "", "abc", "0", "-1", "1234567890", "+7", " 7", "٧" })
        {
            data.Add(PrContext.PullRequestIdVariable, "System.PullRequest.PullRequestId", value);
        }

        foreach (var value in new[] { "", "yes", "1", "0", "False ", " True", "true\n", "Fals" })
        {
            data.Add(PrContext.IsForkVariable, "System.PullRequest.IsFork", value);
        }

        foreach (var value in new[] { "", "main", "abc12", "--upload-pack=x", Source + "0000000000000000000000000000000000000000000000000000000000" })
        {
            data.Add(PrContext.SourceCommitIdVariable, "System.PullRequest.SourceCommitId", value);
        }

        foreach (var value in new[] { "", "HEAD" })
        {
            data.Add(PrContext.SourceVersionVariable, "Build.SourceVersion", value);
        }

        foreach (var value in new[]
        {
            "", "main", "refs/tags/v1", "refs/heads/", "refs/heads/../x", "refs/heads/-x", "refs/heads/a b",
            "refs/heads/x.lock", "refs/heads/a//b", "refs/heads//x", "refs/heads/x/", "refs/heads/x.",
            "refs/heads/a..b", "refs/remotes/origin/main",
            "refs/heads/a~b", "refs/heads/a^b", "refs/heads/a:b", "refs/heads/a?b", "refs/heads/a*b", "refs/heads/a[b",
            "refs/heads/a\\b", "refs/heads/a@{b", "refs/heads/@", "refs/heads/.hidden", "refs/heads/a/.b",
            "refs/heads/a.lock/b", "refs/heads/HEAD",
        })
        {
            data.Add(PrContext.TargetBranchVariable, "System.PullRequest.TargetBranch", value);
        }

        foreach (var value in new[] { "", "relative/dir", "{TEMP}" })
        {
            data.Add(PrContext.AgentTempDirectoryVariable, "Agent.TempDirectory", value);
        }

        foreach (var value in new[]
        {
            "", "http://example.invalid/example-org/", "https://example.invalid/example-org", "https://user@example.invalid/example-org/",
            "https://user:pw@example.invalid/example-org/", "https://example.invalid/example-org/?x=1", "https://example.invalid/example-org/#top",
            "https://example.invalid/example-org/?", "example.invalid/example-org/", "ftp://example.invalid/example-org/",
            "https://exa mple.invalid/example-org/", "https://example.invalid/example-org/\n", "https:\\\\example.invalid\\example-org\\",
        })
        {
            data.Add(PrContext.CollectionUriVariable, "System.CollectionUri", value);
        }

        foreach (var value in new[]
        {
            "", "abc", "11111111222243338444555555555555", "{11111111-2222-4333-8444-555555555555}", "11111111-2222-4333-8444-555555555555\n",
            "1111111-2222-4333-8444-555555555555", "gggggggg-2222-4333-8444-555555555555",
        })
        {
            data.Add(PrContext.ProjectIdVariable, "System.TeamProjectId", value);
            data.Add(PrContext.RepositoryIdVariable, "Build.Repository.Id", value);
        }

        return data;
    }

    [Fact]
    public void A_complete_valid_set_parses_into_the_record()
    {
        var context = Read(Valid());

        Assert.Equal(
            new PrContext(7, false, Source, "refs/heads/main", Merge, _temp, PrAnalysisTests.CollectionUri, PrAnalysisTests.ProjectGuid, PrAnalysisTests.RepositoryGuid),
            context);
        Assert.Equal("main", context.TargetBranchName);
    }

    [Fact]
    public void With_no_pull_request_variable_at_all_the_message_says_this_is_not_a_pull_request_build()
    {
        var error = Assert.Throws<VdiffException>(() => Read([]));

        Assert.Equal(PrContext.NotAPullRequestBuildMessage, error.Message);
    }

    [Fact]
    public void The_variables_every_build_has_do_not_make_it_a_pull_request_build()
    {
        var variables = new Dictionary<string, string>
        {
            [PrContext.SourceVersionVariable] = Merge,
            [PrContext.AgentTempDirectoryVariable] = _temp,
            [PrContext.PullRequestIdVariable] = "",
        };

        var error = Assert.Throws<VdiffException>(() => Read(variables));

        Assert.Equal(PrContext.NotAPullRequestBuildMessage, error.Message);
    }

    [Theory]
    [MemberData(nameof(Broken))]
    public void A_missing_or_malformed_variable_fails_closed_naming_the_variable_and_not_the_value(string environmentName, string azureDevOpsName, string value)
    {
        var variables = Valid();
        variables[environmentName] = value == "{TEMP}" ? Path.Combine(_temp, "missing") : value;

        var error = Assert.Throws<VdiffException>(() => Read(variables));

        Assert.Contains(azureDevOpsName, error.Message, StringComparison.Ordinal);
        Assert.Contains(environmentName, error.Message, StringComparison.Ordinal);
        Assert.EndsWith("is missing or malformed", error.Message, StringComparison.Ordinal);
        if (value.Length > 0 && value != "{TEMP}")
        {
            Assert.DoesNotContain(value, error.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(PrContext.PullRequestIdVariable)]
    [InlineData(PrContext.IsForkVariable)]
    [InlineData(PrContext.SourceCommitIdVariable)]
    [InlineData(PrContext.TargetBranchVariable)]
    [InlineData(PrContext.SourceVersionVariable)]
    [InlineData(PrContext.AgentTempDirectoryVariable)]
    [InlineData(PrContext.CollectionUriVariable)]
    [InlineData(PrContext.ProjectIdVariable)]
    [InlineData(PrContext.RepositoryIdVariable)]
    public void A_variable_that_is_absent_while_the_others_are_set_fails_closed(string environmentName)
    {
        var variables = Valid();
        variables.Remove(environmentName);

        var error = Assert.Throws<VdiffException>(() => Read(variables));

        Assert.Contains(environmentName, error.Message, StringComparison.Ordinal);
        Assert.NotEqual(PrContext.NotAPullRequestBuildMessage, error.Message);
    }

    [Fact]
    public void Nested_branch_names_and_mixed_case_hexadecimal_commit_ids_are_accepted()
    {
        var variables = Valid();
        variables[PrContext.TargetBranchVariable] = "refs/heads/release/2026.11";
        variables[PrContext.SourceCommitIdVariable] = "ABCDEF0123456789abcdef0123456789ABCDEF01";

        var context = Read(variables);

        Assert.Equal("refs/heads/release/2026.11", context.TargetBranch);
        Assert.Equal("release/2026.11", context.TargetBranchName);
        Assert.Equal("ABCDEF0123456789abcdef0123456789ABCDEF01", context.SourceCommitId);
    }

    [Theory]
    [InlineData("refs/heads/x;y")]
    [InlineData("refs/heads/release/1.0+hotfix")]
    [InlineData("refs/heads/users/alice/fix#123")]
    [InlineData("refs/heads/feature/ünï")]
    [InlineData("refs/heads/a@b")]
    [InlineData("refs/heads/wow!")]
    [InlineData("refs/heads/%,=$&()'")]
    [InlineData("refs/heads/@x")]
    public void Branch_names_git_accepts_are_accepted(string target)
    {
        var variables = Valid();
        variables[PrContext.TargetBranchVariable] = target;

        var context = Read(variables);

        Assert.Equal(target, context.TargetBranch);
        Assert.Equal(target["refs/heads/".Length..], context.TargetBranchName);
    }

    [Fact]
    public void A_trailing_line_feed_or_a_NUL_character_does_not_slip_past_the_shape_checks()
    {
        foreach (var (name, value) in new[]
        {
            (PrContext.PullRequestIdVariable, "7\n"),
            (PrContext.TargetBranchVariable, "refs/heads/x\n"),
            (PrContext.TargetBranchVariable, "refs/heads/x\0y"),
            (PrContext.TargetBranchVariable, "refs/heads/a\tb"),
            (PrContext.TargetBranchVariable, "refs/heads/a\u0001b"),
            (PrContext.TargetBranchVariable, "refs/heads/a\u007fb"),
            (PrContext.TargetBranchVariable, "refs/heads/a\ud800b"),
            (PrContext.TargetBranchVariable, "refs/heads/a\udc00b"),
            (PrContext.SourceCommitIdVariable, Source + "\n"),
            (PrContext.AgentTempDirectoryVariable, _temp + "\0"),
        })
        {
            var variables = Valid();
            variables[name] = value;

            var error = Assert.Throws<VdiffException>(() => Read(variables));

            Assert.Contains(name, error.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("True", true)]
    [InlineData("true", true)]
    [InlineData("TRUE", true)]
    [InlineData("False", false)]
    [InlineData("false", false)]
    [InlineData("FALSE", false)]
    public void IsFork_is_true_or_false_in_any_letter_case(string value, bool expected)
    {
        var variables = Valid();
        variables[PrContext.IsForkVariable] = value;

        Assert.Equal(expected, Read(variables).IsFork);
    }

    [Fact]
    public void The_team_foundation_collection_address_is_used_when_the_collection_address_is_not_set()
    {
        var variables = Valid();
        variables.Remove(PrContext.CollectionUriVariable);
        variables[PrContext.TeamFoundationCollectionUriVariable] = "https://fallback.invalid/fallback-org/";

        Assert.Equal("https://fallback.invalid/fallback-org/", Read(variables).CollectionUri);
    }

    [Fact]
    public void The_collection_address_wins_over_the_team_foundation_one_and_a_malformed_fallback_names_itself()
    {
        var both = Valid();
        both[PrContext.TeamFoundationCollectionUriVariable] = "https://fallback.invalid/fallback-org/";
        Assert.Equal(PrAnalysisTests.CollectionUri, Read(both).CollectionUri);

        var malformedPrimary = Valid();
        malformedPrimary[PrContext.CollectionUriVariable] = "http://example.invalid/example-org/";
        malformedPrimary[PrContext.TeamFoundationCollectionUriVariable] = "https://fallback.invalid/fallback-org/";
        var primaryError = Assert.Throws<VdiffException>(() => Read(malformedPrimary));
        Assert.Contains(PrContext.CollectionUriVariable, primaryError.Message, StringComparison.Ordinal);

        var malformedFallback = Valid();
        malformedFallback.Remove(PrContext.CollectionUriVariable);
        malformedFallback[PrContext.TeamFoundationCollectionUriVariable] = "http://fallback.invalid/fallback-org/";
        var fallbackError = Assert.Throws<VdiffException>(() => Read(malformedFallback));
        Assert.Contains(PrContext.TeamFoundationCollectionUriVariable, fallbackError.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("fallback.invalid", fallbackError.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://dev.azure.example/org/")]
    [InlineData("https://org.example.invalid/")]
    [InlineData("https://server.invalid:8443/tfs/DefaultCollection/")]
    [InlineData("HTTPS://example.invalid/example-org/")]
    public void Ordinary_https_collection_addresses_ending_in_a_slash_are_accepted(string address)
    {
        var variables = Valid();
        variables[PrContext.CollectionUriVariable] = address;

        Assert.Equal(address, Read(variables).CollectionUri);
    }

    [Fact]
    public void The_largest_nine_digit_pull_request_id_is_accepted()
    {
        var variables = Valid();
        variables[PrContext.PullRequestIdVariable] = "999999999";

        Assert.Equal(999_999_999, Read(variables).PullRequestId);
    }

    [Fact]
    public void The_record_holds_no_secret_and_never_reads_the_access_token()
    {
        var requested = new List<string>();
        var variables = Valid();

        _ = PrContext.FromEnvironment(name =>
        {
            requested.Add(name);
            return variables.TryGetValue(name, out var value) ? value : null;
        });

        Assert.DoesNotContain(requested, name => name.Contains("TOKEN", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(9, requested.Distinct().Count());
    }
}
