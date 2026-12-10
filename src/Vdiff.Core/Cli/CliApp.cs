using Vdiff.Core.Ado;
using Vdiff.Core.Extraction;
using Vdiff.Core.Extraction.CSharp;
using Vdiff.Core.Git;
using Vdiff.Core.Model;
using Vdiff.Core.Output;
using Vdiff.Core.Pipeline;

namespace Vdiff.Core.Cli;

/// <summary>
/// Test seam for the interval between the checks and the write (H-5). Every member is null in
/// production. A hook records what happened and never asserts: <see cref="CliApp"/> catches every
/// exception and reports exit 1, so an assertion inside a hook would be swallowed.
/// </summary>
/// <param name="AfterPipeline">Runs after the pipeline, before the second containment check.</param>
/// <param name="AfterSecondCheck">Runs immediately after the second containment check.</param>
/// <param name="AfterHeld">Runs immediately before the first output file is written, with the directory path the files go to.</param>
/// <param name="GetEnvironmentVariable">
/// Reads a variable instead of the process environment, so a test supplies <see cref="CliApp.ProtectedDirectoriesVariable"/>
/// without changing the process-wide environment.
/// </param>
/// <param name="TreesParent">The directory the exported trees are created under instead of the system temporary directory.</param>
/// <param name="RenameLimit">The rename limit passed to git instead of <see cref="GitObjectReader.DefaultRenameLimit"/>, so a small repository can reach the limit.</param>
/// <param name="CreateAdoHandler">Replaces the network handler of the pull-request lookup in tests (a fake that records requests, never asserts); null in production, which uses <see cref="AdoPullRequestClient.CreateDefaultHandler"/>.</param>
internal sealed record CliHooks(
    Action? AfterPipeline = null,
    Action? AfterSecondCheck = null,
    Action<string>? AfterHeld = null,
    Func<string, string?>? GetEnvironmentVariable = null,
    string? TreesParent = null,
    int? RenameLimit = null,
    Func<HttpMessageHandler>? CreateAdoHandler = null);

/// <summary>
/// The whole tool behind <c>Main</c>: returns 0 on success and 1 on any failure (R27 contract)
/// and prints <c>vdiff: message</c> to stderr on failure, never file content. Order of work:
/// check the arguments, the repository and the git version, resolve both commits, refuse an
/// <c>--out</c> inside the repository, create and hold the temporary directory for the exported
/// trees (judged like <c>--out</c>, and deleted when the run ends unless <c>--keep-trees</c> says
/// otherwise), run the pipeline over the exported trees, refuse an <c>--out</c> inside
/// the repository a second time (a link may have been swapped in while the pipeline ran), and only
/// then create and hold <c>--out</c> and write the run files (a full run also removes a stale skip.json), so a failure before the write leaves
/// it absent or untouched (T-01-28). In pull-request mode (<c>--pr</c>) the order is: the pull-request
/// variables (validated before any git call, D-13), the access token (read once and removed from the process
/// environment before the first child process, T-03-29), the repository, the <c>--out</c> check, the skips (a fork
/// pull request by variable with no network call, a draft by one read-only lookup that fails closed, D-14 to D-16:
/// <c>skip.json</c> only, exit 0), the history (head is the source commit, base the merge base with the target tip,
/// D-02, D-17), the trees (under <c>Agent.TempDirectory</c>), the pipeline, the write.
/// </summary>
public static class CliApp
{
    /// <summary>
    /// The environment variable that adds protected directories: a list of at most
    /// <see cref="MaxProtectedDirectories"/> absolute directories separated by the platform's path separator.
    /// The trial script passes the vdiff repository root in it, which the CLI cannot know from its arguments.
    /// </summary>
    public const string ProtectedDirectoriesVariable = "VDIFF_PROTECTED_DIRS";

    /// <summary>The refusal for an <c>--out</c> inside a directory named by <see cref="ProtectedDirectoriesVariable"/>.</summary>
    public const string ProtectedOutRefusal = "--out must not lie inside a protected directory";

    /// <summary>The refusal for a malformed <see cref="ProtectedDirectoriesVariable"/>: names the variable, never its value.</summary>
    public const string ProtectedDirectoriesMalformed =
        "VDIFF_PROTECTED_DIRS must list at most 8 absolute directories separated by the path separator";

    const string RepositoryRefusal = "--out must not lie inside the analysed repository";

    /// <summary>The refusal for a tree directory inside the repository or a protected directory: fixed text, no path.</summary>
    public const string TreeRootRefusal =
        "the temporary directory for the exported trees must not lie inside the analysed repository or a protected directory";

    /// <summary>
    /// Printed on stdout after the success line when git stopped rename detection at its limit (D-20). Fixed
    /// text: stderr stays empty on a successful run.
    /// </summary>
    public const string RenameLimitLine =
        "vdiff: rename detection stopped at its limit of 1000 files; some renamed files are listed as deleted and added\n";

    /// <summary>
    /// The stdout line that counts the files outside the analysed scope an export left out (symlinks,
    /// gitlinks, over-large or unsafe names, size-limit skips), in total and per side. Fixed text and
    /// numbers only, never a path; LF-terminated.
    /// </summary>
    internal static string OutsideScopeLine(int baseCount, int headCount) =>
        string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"vdiff: {baseCount + headCount} file(s) outside the analysed scope were not exported (base {baseCount}, head {headCount})\n");

    /// <summary>The most directories <see cref="ProtectedDirectoriesVariable"/> may list.</summary>
    public const int MaxProtectedDirectories = 8;

    public static int Run(IReadOnlyList<string> args, TextWriter stdout, TextWriter stderr) =>
        Run(args, stdout, stderr, (CliHooks?)null);

    internal static int Run(IReadOnlyList<string> args, TextWriter stdout, TextWriter stderr, Action? afterPipeline) =>
        Run(args, stdout, stderr, new CliHooks(AfterPipeline: afterPipeline));

    internal static int Run(IReadOnlyList<string> args, TextWriter stdout, TextWriter stderr, CliHooks? hooks)
    {
        // Declared before the try so the finally block can finish the exported trees on every exit path (T-03-01).
        TreeWorkspace? workspace = null;
        var keepTrees = false;
        try
        {
            var options = CliOptions.Parse(args);
            keepTrees = options.KeepTrees;
            if (options.Help)
            {
                stdout.Write(CliOptions.Usage);
                return 0;
            }

            // Read before any git work, so a malformed value fails fast and creates nothing (T-01-58).
            var getEnvironmentVariable = hooks?.GetEnvironmentVariable ?? Environment.GetEnvironmentVariable;
            var protectedDirectories = ParseProtectedDirectories(getEnvironmentVariable);

            // The extraction limits (D-02) are read here too: an invalid one exits 1 before any git work, creating nothing.
            var budgetSettings = BudgetSettings.FromEnvironment(getEnvironmentVariable);

            // D-13: PR mode is entered by --pr alone; its variables are validated before any git call, so a
            // later step can put its own skips between this validation and the history work.
            var pr = options.Pr ? PrContext.FromEnvironment(getEnvironmentVariable) : null;

            // T-03-29: the job token is read once, here, and removed from the process environment before the first
            // child process (the git version probe below). ChildEnvironment strips it from every child as a second
            // barrier. It lives only in this local: never in a record, a message, a file or a request URI.
            string? token = null;
            if (pr is not null)
            {
                token = getEnvironmentVariable(PrContext.AccessTokenVariable);
                Environment.SetEnvironmentVariable(PrContext.AccessTokenVariable, null);
            }

            var repoPath = Path.GetFullPath(options.Repo);
            if (!Directory.Exists(repoPath))
            {
                throw new VdiffException("--repo is not an existing directory");
            }

            // The constructor reads `git --version` once and refuses git older than 2.45 (D-11).
            var reader = new GitObjectReader(repoPath);
            var location = reader.Locate();

            var outPath = Path.GetFullPath(options.Out);
            _ = RefuseUnsafeOut(outPath, location, protectedDirectories);

            // D-14, D-16: a fork pull request is skipped before any network call and any history operation, so
            // a depth-1 checkout skips too. The tree workspace below is created only after this point.
            if (pr is { IsFork: true })
            {
                return Skip(SkipReasons.Fork, outPath, location, protectedDirectories, stdout);
            }

            // D-14, D-15: one read-only GET says whether a non-fork pull request is a draft. A lookup that cannot
            // be read exits 1 and never counts as not-draft. A forkSource in the response is a second fork signal.
            if (pr is not null)
            {
                if (string.IsNullOrEmpty(token))
                {
                    throw new VdiffException(AdoPullRequestClient.MissingTokenMessage);
                }

                using var handler = (hooks?.CreateAdoHandler ?? AdoPullRequestClient.CreateDefaultHandler)();
                var state = new AdoPullRequestClient(handler).GetPullRequest(pr, token);
                if (state.HasForkSource)
                {
                    return Skip(SkipReasons.Fork, outPath, location, protectedDirectories, stdout);
                }

                if (state.IsDraft)
                {
                    return Skip(SkipReasons.Draft, outPath, location, protectedDirectories, stdout);
                }
            }

            string baseId;
            string headId;
            Comparison? comparison = null;
            if (pr is null)
            {
                baseId = reader.ResolveCommit(options.Base);
                headId = reader.ResolveCommit(options.Head);
            }
            else
            {
                // D-02, D-17: head is the PR source commit whatever is checked out; base the merge base.
                comparison = ComparisonResolver.ResolvePullRequest(reader, pr.SourceCommitId, pr.SourceVersion, pr.TargetBranch);
                baseId = comparison.BaseId;
                headId = comparison.HeadId;
            }

            // The exported trees live in a fresh directory judged like --out: nothing is created in the
            // repository or a protected directory (D-05).
            var treeRoot = Path.GetFullPath(
                Path.Combine(hooks?.TreesParent ?? pr?.AgentTempDirectory ?? Path.GetTempPath(), TreeWorkspace.DirectoryPrefix + Guid.NewGuid().ToString("N")));
            var resolvedTreeRoot = RefuseUnsafeTreeRoot(treeRoot, location, protectedDirectories);
            workspace = TreeWorkspace.Create(
                resolvedTreeRoot,
                p => FindRefusal(p, location, protectedDirectories) is null ? null : TreeRootRefusal);

            IReadOnlyList<IExtractor> extractors = [new CppExtractor(CppSidecar.Locate(), SidecarLimits.Default), new CSharpExtractor(ReferencePacks.FromEnvironment())];
            var result = TracerPipeline.Run(
                reader, new TreeExporter(repoPath), baseId, headId, workspace.Roots,
                options.Include, options.Blank, extractors,
                renameLimit: hooks?.RenameLimit ?? GitObjectReader.DefaultRenameLimit,
                budgetSettings: budgetSettings);

            // D-12: the merge bases besides the one used are recorded in PR mode (null leaves the file as it was;
            // offline mode never sets it). Replaced before the report is rendered, so both carry the same meta.
            var meta = comparison is null ? result.Meta : result.Meta with { OtherMergeBases = comparison.OtherMergeBases };

            var mermaid = MermaidWriter.Render(result.Diff);
            var html = HtmlWriter.Render(result.Diff, mermaid, meta);

            // Test seam for the swap between the check and the write (WR-02); null in production.
            hooks?.AfterPipeline?.Invoke();

            // Second containment check, then the output directory is held (T-01-43).
            var resolvedOut = RefuseUnsafeOut(outPath, location, protectedDirectories);
            hooks?.AfterSecondCheck?.Invoke();

            using var held = HeldDirectory.Create(resolvedOut, p => FindRefusal(p, location, protectedDirectories));
            hooks?.AfterHeld?.Invoke(held.Path);
            OutputWriter.WriteAll(held, result.Base, result.Head, result.Diff, mermaid, html, meta);

            stdout.Write($"vdiff: wrote {OutputWriter.FileNames.Count} files to {outPath}\n");

            // Fixed-text run notes, such as the one for a base commit without a config file (D-04), come right
            // after the success line, in order.
            foreach (var note in result.Notes)
            {
                stdout.Write(note);
            }

            if (result.Changes.RenameLimitHit)
            {
                stdout.Write(RenameLimitLine);
            }

            // Files outside the analysed scope that were not exported are only counted here; the in-scope
            // ones are listed in the models' unmodelled lists.
            var outsideBase = result.BaseExport.Skipped.Count(s => !result.Scope.IsInScope(s.Path));
            var outsideHead = result.HeadExport.Skipped.Count(s => !result.Scope.IsInScope(s.Path));
            if (outsideBase + outsideHead > 0)
            {
                stdout.Write(OutsideScopeLine(outsideBase, outsideHead));
            }

            return 0;
        }
        catch (VdiffException e)
        {
            return Fail(stderr, e.Message);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Fail(stderr, "could not write the output: " + e.Message);
        }
        catch (Exception e)
        {
            return Fail(stderr, $"unexpected failure ({e.GetType().Name})");
        }
        finally
        {
            // The trees are deleted on success and on failure; only the operator's flag keeps them (and then
            // prints their path, on a failed run too: useful for diagnosis). The line goes to stdout:
            // a success run must keep stderr empty.
            var line = workspace?.Finish(keepTrees);
            if (line is not null)
            {
                stdout.Write(line);
            }
        }
    }

    /// <summary>
    /// The stdout line of a skipped pull request: fixed text, no identifier, LF-terminated. Only
    /// <see cref="SkipReasons.Fork"/> and <see cref="SkipReasons.Draft"/> are skip reasons.
    /// </summary>
    internal static string SkipLine(string reason) => reason switch
    {
        SkipReasons.Fork => "vdiff: skipped: the pull request is from a fork; wrote skip.json and posted nothing\n",
        SkipReasons.Draft => "vdiff: skipped: the pull request is a draft; wrote skip.json and posted nothing\n",
        _ => throw new ArgumentOutOfRangeException(nameof(reason)),
    };

    // A skip writes skip.json, removes the six run outputs an earlier full run left in --out (UAT G-03-12), and
    // writes nothing else (D-16): the second containment check, the held directory, one file. Exit 0, stderr stays empty.
    static int Skip(string reason, string outPath, RepoLocation location, IReadOnlyList<string> protectedDirectories, TextWriter stdout)
    {
        var resolvedOut = RefuseUnsafeOut(outPath, location, protectedDirectories);
        using var held = HeldDirectory.Create(resolvedOut, p => FindRefusal(p, location, protectedDirectories));
        OutputWriter.WriteSkip(held, new SkipFile(SkipFile.SchemaName, RunMeta.CurrentVdiffVersion, reason));
        stdout.Write(SkipLine(reason));
        return 0;
    }

    static int Fail(TextWriter stderr, string message)
    {
        stderr.Write($"vdiff: {message}\n");
        return 1;
    }

    /// <summary>
    /// Refuses an <c>--out</c> that lies inside the work tree or a git directory, or that is a file
    /// (T-01-28). The containment test runs twice: on the lexical full paths, and again on the paths
    /// after <see cref="FinalPath.Resolve"/>, so an <c>--out</c> reached through a symbolic link or
    /// a directory junction (T-01-36), or a repository reached through one, is refused too.
    /// Bound (T-01-39): the guard compares drive-letter paths after resolving symbolic links and
    /// directory junctions. On Windows a link is followed only when the target the runtime reports
    /// for it is a drive-letter path, and every other reported target is refused with
    /// <see cref="FinalPath.UnsupportedRootMessage"/>, not resolved (T-01-41). That covers a target
    /// in an NT namespace (GLOBALROOT, bare device paths, UNC and volume GUID paths), a relative
    /// target, a target written without a drive letter and a drive-relative target. The runtime
    /// strips the NT prefix before it reports a target, so the test is on the reported text and not
    /// on a prefix, and raw reparse data is not read. Paths in other Windows namespaces
    /// (extended-length, device, UNC including loopback) are refused too, which includes a work
    /// tree or git directory that git reports in such a namespace. Still unresolved: subst and
    /// mapped drive letters, DOS 8.3 short names, and review finding IN-04 (case-insensitive file
    /// systems other than Windows compared case-sensitively). The check-to-write interval is a
    /// separate bound (T-01-43, T-01-46), described where the output is written.
    /// The check runs before the pipeline for a fast failure and again after it; the second call
    /// returns the resolved path that feeds <c>HeldDirectory.Create</c>.
    /// The optional <paramref name="protectedDirectories"/> (from <see cref="ProtectedDirectoriesVariable"/>) only adds
    /// directories an <c>--out</c> must stay out of, at both checks: the trial script passes the vdiff repository
    /// root there, which the CLI cannot know from its arguments, and an unset or hostile environment cannot weaken the guard.
    /// Check-to-write interval (T-01-43, T-01-46). On Windows the output directory is opened without delete
    /// sharing before the first file is created and held until the last file is in place, so the operating
    /// system refuses to rename or delete it or any of its ancestors; its final path is read from the open
    /// handle and judged against the protected roots, and every file is created and moved by that final path,
    /// never by the path the operator typed, because a link entry in that path can still be retargeted while
    /// the directory is held. On Linux and macOS no handle is held: the resolved path is judged before and
    /// after the directories are created and the files are written by the resolved path, so the interval
    /// between that judgement and each write stays open for a process that is able to rename a directory.
    /// </summary>
    internal static string RefuseUnsafeOut(string outPath, RepoLocation location, IReadOnlyList<string>? protectedDirectories = null)
    {
        if (IsSameOrUnder(outPath, location.Root) || IsSameOrUnder(outPath, location.GitDir) || IsSameOrUnder(outPath, location.CommonDir))
        {
            throw new VdiffException(RepositoryRefusal);
        }

        if (protectedDirectories?.Any(dir => IsSameOrUnder(outPath, dir)) == true)
        {
            throw new VdiffException(ProtectedOutRefusal);
        }

        var resolvedOut = FinalPath.Resolve(outPath);
        var refusal = FindRefusal(resolvedOut, location, protectedDirectories);
        if (refusal is not null)
        {
            throw new VdiffException(refusal);
        }

        if (File.Exists(outPath))
        {
            throw new VdiffException("--out exists and is a file");
        }

        return resolvedOut;
    }

    /// <summary>
    /// Refuses a directory for the exported trees that lies in the work tree, a git directory or a
    /// protected directory, or is reached through a link into one, with <see cref="TreeRootRefusal"/>
    /// (D-05). It runs the same judges as <see cref="RefuseUnsafeOut"/> (<see cref="IsSameOrUnder"/> on the
    /// lexical path, <see cref="FinalPath.Resolve"/>, then <see cref="FindRefusal"/>) and returns the resolved path.
    /// </summary>
    internal static string RefuseUnsafeTreeRoot(string treeRoot, RepoLocation location, IReadOnlyList<string>? protectedDirectories = null)
    {
        if (IsSameOrUnder(treeRoot, location.Root) || IsSameOrUnder(treeRoot, location.GitDir) || IsSameOrUnder(treeRoot, location.CommonDir)
            || protectedDirectories?.Any(dir => IsSameOrUnder(treeRoot, dir)) == true)
        {
            throw new VdiffException(TreeRootRefusal);
        }

        var resolved = FinalPath.Resolve(treeRoot);
        if (FindRefusal(resolved, location, protectedDirectories) is not null)
        {
            throw new VdiffException(TreeRootRefusal);
        }

        return resolved;
    }

    /// <summary>
    /// The refusal text when <paramref name="physicalPath"/> (already resolved) lies in the work tree,
    /// the git directory or the common git directory, each taken through <see cref="FinalPath.Resolve"/>,
    /// otherwise null; or, when it lies in one of the extra <paramref name="protectedDirectories"/> (each taken through
    /// <see cref="FinalPath.Resolve"/> too), the protected-directory text. The pre-write check and the judgement of
    /// the held directory both use it, so the two cannot drift.
    /// </summary>
    internal static string? FindRefusal(string physicalPath, RepoLocation location, IReadOnlyList<string>? protectedDirectories = null)
    {
        if (IsSameOrUnder(physicalPath, FinalPath.Resolve(location.Root))
            || IsSameOrUnder(physicalPath, FinalPath.Resolve(location.GitDir))
            || IsSameOrUnder(physicalPath, FinalPath.Resolve(location.CommonDir)))
        {
            return RepositoryRefusal;
        }

        if (protectedDirectories is not null
            && protectedDirectories.Any(dir => IsSameOrUnder(physicalPath, FinalPath.Resolve(dir))))
        {
            return ProtectedOutRefusal;
        }

        return null;
    }

    /// <summary>
    /// The directories named by <see cref="ProtectedDirectoriesVariable"/>: unset or empty gives none; otherwise the value
    /// is split on <see cref="Path.PathSeparator"/> and an empty entry, a relative entry or more than
    /// <see cref="MaxProtectedDirectories"/> entries is refused with <see cref="ProtectedDirectoriesMalformed"/>,
    /// which names the variable and never the value. The variable only adds protected directories (T-01-58).
    /// </summary>
    internal static IReadOnlyList<string> ParseProtectedDirectories(Func<string, string?> getEnvironmentVariable)
    {
        var value = getEnvironmentVariable(ProtectedDirectoriesVariable);
        if (string.IsNullOrEmpty(value))
        {
            return [];
        }

        var entries = value.Split(Path.PathSeparator);
        if (entries.Length > MaxProtectedDirectories
            || entries.Any(entry => entry.Length == 0 || !Path.IsPathFullyQualified(entry)))
        {
            throw new VdiffException(ProtectedDirectoriesMalformed);
        }

        return entries;
    }

    /// <summary>
    /// True when <paramref name="path"/> is <paramref name="directory"/> or below it, compared on
    /// directory boundaries (so <c>repo-out</c> is not inside <c>repo</c>): OrdinalIgnoreCase on
    /// Windows, Ordinal elsewhere.
    /// </summary>
    public static bool IsSameOrUnder(string path, string directory)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var trimmed = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var full = Path.GetFullPath(path);
        return string.Equals(full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), trimmed, comparison)
            || full.StartsWith(trimmed + Path.DirectorySeparatorChar, comparison);
    }
}
