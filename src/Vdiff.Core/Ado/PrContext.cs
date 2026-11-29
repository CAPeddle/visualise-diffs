using System.Text.RegularExpressions;
using Vdiff.Core.Git;

namespace Vdiff.Core.Ado;

/// <summary>
/// The Azure Pipelines pull-request facts <c>--pr</c> runs on, read from the build's environment variables
/// and validated before any git call (R-01, D-13). Every variable is checked for its shape and a failure
/// is a fixed message that names the variable and never echoes its value (T-03-21, T-03-22). Nothing in
/// here is a secret: <c>SYSTEM_ACCESSTOKEN</c> is never read, and the generated <c>ToString</c> of this
/// type prints every property.
/// </summary>
/// <param name="PullRequestId"><c>System.PullRequest.PullRequestId</c>: a positive number of at most nine digits.</param>
/// <param name="IsFork"><c>System.PullRequest.IsFork</c>: <c>True</c> or <c>False</c> in any letter case; a fork pull request is skipped before any network call (D-14).</param>
/// <param name="SourceCommitId"><c>System.PullRequest.SourceCommitId</c>: the tip of the PR branch, the head of the comparison (D-02).</param>
/// <param name="TargetBranch"><c>System.PullRequest.TargetBranch</c>: <c>refs/heads/&lt;name&gt;</c>.</param>
/// <param name="SourceVersion"><c>Build.SourceVersion</c>: the merge commit the agent checked out; never analysed itself (D-02).</param>
/// <param name="AgentTempDirectory"><c>Agent.TempDirectory</c>: an existing absolute directory, the parent of the exported trees (D-05).</param>
/// <param name="CollectionUri"><c>System.CollectionUri</c> (else <c>System.TeamFoundationCollectionUri</c>): an absolute https address ending in a slash, with no user info, query or fragment; the only host the job token is ever sent to (T-03-25).</param>
/// <param name="ProjectId"><c>System.TeamProjectId</c>: a GUID in <c>D</c> format.</param>
/// <param name="RepositoryId"><c>Build.Repository.Id</c>: a GUID in <c>D</c> format.</param>
public sealed partial record PrContext(
    int PullRequestId,
    bool IsFork,
    string SourceCommitId,
    string TargetBranch,
    string SourceVersion,
    string AgentTempDirectory,
    string CollectionUri,
    string ProjectId,
    string RepositoryId)
{
    /// <summary>The environment name of <c>System.PullRequest.PullRequestId</c>.</summary>
    public const string PullRequestIdVariable = "SYSTEM_PULLREQUEST_PULLREQUESTID";

    /// <summary>The environment name of <c>System.PullRequest.IsFork</c>.</summary>
    public const string IsForkVariable = "SYSTEM_PULLREQUEST_ISFORK";

    /// <summary>The environment name of <c>System.PullRequest.SourceCommitId</c>.</summary>
    public const string SourceCommitIdVariable = "SYSTEM_PULLREQUEST_SOURCECOMMITID";

    /// <summary>The environment name of <c>System.PullRequest.TargetBranch</c>.</summary>
    public const string TargetBranchVariable = "SYSTEM_PULLREQUEST_TARGETBRANCH";

    /// <summary>The environment name of <c>Build.SourceVersion</c>.</summary>
    public const string SourceVersionVariable = "BUILD_SOURCEVERSION";

    /// <summary>The environment name of <c>Agent.TempDirectory</c>.</summary>
    public const string AgentTempDirectoryVariable = "AGENT_TEMPDIRECTORY";

    /// <summary>The environment name of <c>System.CollectionUri</c>.</summary>
    public const string CollectionUriVariable = "SYSTEM_COLLECTIONURI";

    /// <summary>The environment name of <c>System.TeamFoundationCollectionUri</c>, used when <see cref="CollectionUriVariable"/> is not set.</summary>
    public const string TeamFoundationCollectionUriVariable = "SYSTEM_TEAMFOUNDATIONCOLLECTIONURI";

    /// <summary>The environment name of <c>System.TeamProjectId</c>.</summary>
    public const string ProjectIdVariable = "SYSTEM_TEAMPROJECTID";

    /// <summary>The environment name of <c>Build.Repository.Id</c>.</summary>
    public const string RepositoryIdVariable = "BUILD_REPOSITORY_ID";

    /// <summary>
    /// The environment name of <c>System.AccessToken</c>. The token is never a member of this record (the generated
    /// <c>ToString</c> prints every property) and <see cref="FromEnvironment"/> never reads it: the CLI reads it once,
    /// outside this type, and removes it from the process environment.
    /// </summary>
    public const string AccessTokenVariable = "SYSTEM_ACCESSTOKEN";

    /// <summary>The refusal when none of the pull-request variables is set: a manually queued or CI build.</summary>
    public const string NotAPullRequestBuildMessage =
        "--pr needs the System.PullRequest variables of an Azure Pipelines pull-request build; this build has none";

    const string BranchPrefix = "refs/heads/";

    /// <summary>
    /// Reads and validates the variables through <paramref name="getEnvironmentVariable"/> (the process
    /// environment in production, a dictionary in tests). With none of the pull-request id, source commit and
    /// target branch set, the message is <see cref="NotAPullRequestBuildMessage"/>; otherwise the first
    /// missing or malformed variable is named, in a fixed order, without its value.
    /// </summary>
    public static PrContext FromEnvironment(Func<string, string?> getEnvironmentVariable)
    {
        ArgumentNullException.ThrowIfNull(getEnvironmentVariable);

        var id = getEnvironmentVariable(PullRequestIdVariable);
        var source = getEnvironmentVariable(SourceCommitIdVariable);
        var target = getEnvironmentVariable(TargetBranchVariable);
        if (string.IsNullOrEmpty(id) && string.IsNullOrEmpty(source) && string.IsNullOrEmpty(target))
        {
            throw new VdiffException(NotAPullRequestBuildMessage);
        }

        if (id is null || !PullRequestIdPattern().IsMatch(id)
            || !int.TryParse(id, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var pullRequestId)
            || pullRequestId <= 0)
        {
            throw Malformed("System.PullRequest.PullRequestId", PullRequestIdVariable);
        }

        var isFork = ParseIsFork(getEnvironmentVariable(IsForkVariable));

        var sourceCommit = RequireCommit(source, "System.PullRequest.SourceCommitId", SourceCommitIdVariable);

        if (target is null || !IsValidTargetBranch(target))
        {
            throw Malformed("System.PullRequest.TargetBranch", TargetBranchVariable);
        }

        var version = RequireCommit(getEnvironmentVariable(SourceVersionVariable), "Build.SourceVersion", SourceVersionVariable);

        var temp = getEnvironmentVariable(AgentTempDirectoryVariable);
        if (string.IsNullOrEmpty(temp) || temp.Contains('\0') || !Path.IsPathFullyQualified(temp) || !Directory.Exists(temp))
        {
            throw Malformed("Agent.TempDirectory", AgentTempDirectoryVariable);
        }

        var collectionUri = ReadCollectionUri(getEnvironmentVariable);
        var projectId = RequireGuid(getEnvironmentVariable(ProjectIdVariable), "System.TeamProjectId", ProjectIdVariable);
        var repositoryId = RequireGuid(getEnvironmentVariable(RepositoryIdVariable), "Build.Repository.Id", RepositoryIdVariable);

        return new PrContext(pullRequestId, isFork, sourceCommit, target, version, temp, collectionUri, projectId, repositoryId);
    }

    /// <summary>The branch name after <c>refs/heads/</c>; the target branch was validated, so the prefix is there.</summary>
    public string TargetBranchName => TargetBranch[BranchPrefix.Length..];

    // The address the job token is sent to: absolute https, plain printable ASCII, no user info, query or fragment,
    // ending in a slash. SYSTEM_COLLECTIONURI wins; SYSTEM_TEAMFOUNDATIONCOLLECTIONURI is the fallback (T-03-25).
    static string ReadCollectionUri(Func<string, string?> getEnvironmentVariable)
    {
        var primary = getEnvironmentVariable(CollectionUriVariable);
        var (value, name, environmentName) = string.IsNullOrEmpty(primary)
            ? (getEnvironmentVariable(TeamFoundationCollectionUriVariable), "System.TeamFoundationCollectionUri", TeamFoundationCollectionUriVariable)
            : (primary, "System.CollectionUri", CollectionUriVariable);
        if (string.IsNullOrEmpty(value))
        {
            throw Malformed("System.CollectionUri", CollectionUriVariable);
        }

        if (!value.All(c => c is > ' ' and < '\u007f' and not '\\')
            || !value.EndsWith('/')
            || !Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || uri.UserInfo.Length > 0
            || uri.Query.Length > 0
            || uri.Fragment.Length > 0
            || value.Contains('?', StringComparison.Ordinal)
            || value.Contains('#', StringComparison.Ordinal))
        {
            throw Malformed(name, environmentName);
        }

        return value;
    }

    static string RequireGuid(string? value, string name, string environmentName)
    {
        // TryParseExact tolerates surrounding white space, so the length is checked too: 36 characters, nothing more.
        if (value is null || value.Length != 36 || !Guid.TryParseExact(value, "D", out _))
        {
            throw Malformed(name, environmentName);
        }

        return value;
    }

    // Exactly True or False, any letter case: nothing else (empty, "yes", "1", a trailing space) is guessed at.
    static bool ParseIsFork(string? value)
    {
        if (string.Equals(value, "True", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(value, "False", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        throw Malformed("System.PullRequest.IsFork", IsForkVariable);
    }

    static string RequireCommit(string? value, string name, string environmentName)
    {
        if (value is null)
        {
            throw Malformed(name, environmentName);
        }

        try
        {
            GitObjectReader.ValidateCommitInput(value);
        }
        catch (VdiffException)
        {
            // The commit-id message does not echo the value, but the variable-named one is the contract here.
            throw Malformed(name, environmentName);
        }

        return value;
    }

    // refs/heads/<name>: shape by regex, then the rules git itself applies to a branch name that the regex
    // alone cannot state (no "..", no "//", no leading "-" or "/", no ending "/", "." or ".lock"). The name
    // becomes part of a ref the reader looks up, so nothing wider than this is accepted (T-03-21).
    static bool IsValidTargetBranch(string target)
    {
        if (!TargetBranchPattern().IsMatch(target))
        {
            return false;
        }

        var name = target[BranchPrefix.Length..];
        return !name.Contains("..", StringComparison.Ordinal)
            && !name.Contains("//", StringComparison.Ordinal)
            && name[0] is not ('-' or '/')
            && !name.EndsWith('/')
            && !name.EndsWith('.')
            && !name.EndsWith(".lock", StringComparison.Ordinal);
    }

    static VdiffException Malformed(string name, string environmentName) =>
        new($"{name} ({environmentName}) is missing or malformed");

    [GeneratedRegex("^[0-9]{1,9}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex PullRequestIdPattern();

    [GeneratedRegex("^refs/heads/[A-Za-z0-9._/-]+\\z", RegexOptions.CultureInvariant)]
    private static partial Regex TargetBranchPattern();
}
