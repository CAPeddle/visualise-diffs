---
phase: 03-git-layer
reviewed: 2026-12-01T00:00:00Z
depth: standard
files_reviewed: 12
files_reviewed_list:
  - src/Vdiff.Core/Git/GitObjectReader.cs
  - src/Vdiff.Core/Git/ComparisonResolver.cs
  - src/Vdiff.Core/Git/TreeExporter.cs
  - src/Vdiff.Core/Output/OutputWriter.cs
  - src/Vdiff.Core/Cli/CliApp.cs
  - src/Vdiff.Core/Ado/PrContext.cs
  - src/Vdiff.Core/Process/BoundedProcess.cs
  - tests/Vdiff.Tests/Ado/PrAnalysisTests.cs
  - tests/Vdiff.Tests/Git/MergeBaseTests.cs
  - tests/Vdiff.Tests/Ado/PrSkipTests.cs
  - tests/Vdiff.Tests/Ado/PrContextTests.cs
  - tests/Vdiff.Tests/Process/GitExecutableTests.cs
findings:
  critical: 0
  warning: 2
  info: 7
  total: 9
  necessity: 1
status: issues_found
---

# Phase 3: Code Review Report (incremental, gap-closure plans 03-10 to 03-13)

**Reviewed:** 2026-12-01
**Depth:** standard
**Files Reviewed:** 12
**Status:** issues_found

## Summary

This is an incremental re-review of the 03-10..03-13 gap-closure work against the earlier review at 0640ec9. I read all 12 files in full and the diff since 0640ec9. I did not run the test suite. I did run `git rev-parse --verify --quiet` by hand to confirm the exit codes behind WR-06.

**Status of the earlier warnings**

| Id | Result | Evidence |
|----|--------|----------|
| WR-01 | Fixed for the skip and full-run paths. One residual case is recorded as IN-08. | `OutputWriter.WriteAll` calls `RemoveIfPresent(skip.json)` first (`OutputWriter.cs:89`). `WriteSkip` removes all six `FileNames` first (`:115-118`). The new `PrSkipTests` cover both orders and the hard-link case. |
| WR-03 | Fixed. A new regression came with it, recorded as WR-06. | `ComparisonResolver.cs:52` now uses `TryResolveCommit(sourceVersion)`, and an absent merge commit gives `parents = []`, which falls to `ResolveRemoteBranch` (`:54-57`). `MergeBaseTests` and `PrAnalysisTests` cover the absent-with-origin, absent-without-origin, shallow and shadowed-name cases. |
| WR-04 | Fixed. | `PrContext.IsValidTargetBranch` (`PrContext.cs:207-209`) and `ResolveRemoteBranch` (`GitObjectReader.cs:331`) both use `GitObjectReader.IsValidBranchName`. I checked the validator against the `git check-ref-format --branch` rule list. It covers control characters and DEL, space, `~ ^ : ? * [ \`, `..`, `@{`, `@` alone, a leading `-` or `/`, a trailing `/` or `.`, `//`, and components that start with `.` or end with `.lock`. I found no gap, and the unpaired-surrogate case is handled. |
| WR-05 | Fixed for every git child. | `GitCommand.Start` resolves `git` once to an absolute path from fully qualified PATH entries and skips the current directory (`BoundedProcess.cs:357-433`). `GitObjectReader` and `TreeExporter` no longer call `BoundedProcess.Run` directly (grep confirms the only other caller is `CppSidecar`, which is out of scope). |

**Carried forward:** WR-02 and IN-03 to IN-07 are all still present in the in-scope files and keep their ids. IN-01 (`PathRules.cs`) and IN-02 (`PathRules.cs`) are not in this scope. `git diff --stat` shows `PathRules.cs` and `TreeWorkspace.cs` are unchanged since 0640ec9, so I did not re-review them and I make no claim about them either way.

**New:** one warning (WR-06) and two info items (IN-08, IN-09).

I found no critical issue.

## Warnings

### WR-02: `WriteFile` turns any I/O error (disk full, sharing violation) into a quiet `path-invalid-on-os` skip

**File:** `src/Vdiff.Core/Git/TreeExporter.cs:496-547`, reported at `:477-485`
**Status:** carried forward unchanged; the owner deferred it (03-REVIEW-DISPOSITION.md).
**Issue:** `WriteFile` catches `IOException` around `CreateDirectory` plus `new FileStream(...)` (`:520-523`) and around the write (`:534-546`) and returns `false`. The caller records `path-invalid-on-os`. `IOException` also covers disk full, a sharing violation from a scanner, and a device that has gone away. Those are run-level failures, not properties of one path. The run continues with exit 0 and the file left out of both models, under a label that says the path is invalid on this OS.
**Fix:** Narrow the skip to path-specific failures and let the rest fail the run.
```csharp
catch (IOException e) when (File.Exists(destination) || e is PathTooLongException) { return false; }
catch (UnauthorizedAccessException or ArgumentException or NotSupportedException) { return false; }
// anything else (disk full, I/O error) propagates; CliApp already reports IOException as exit 1
```

### WR-06: `TryResolveCommit` maps every non-zero git exit to "no such commit", so a git failure silently switches the merge-commit path to the `origin/<target>` fallback

**File:** `src/Vdiff.Core/Git/GitObjectReader.cs:156-164`, used at `src/Vdiff.Core/Git/ComparisonResolver.cs:52`
**Issue:** `TryResolveCommit` returns null when `result.ExitCode != 0 || full.Length == 0`. It discards stderr. With `rev-parse --verify --quiet`, only exit 1 means "not a valid object name". I checked this by hand: an absent id gives exit 1, and a bad repository path or a non-repository gives exit 128 with a `fatal:` message.

Before 03-10 this mapping only changed which message an already-fatal error showed. Now null from `TryResolveCommit(sourceVersion)` is a normal, silent case. Any fatal git error on that one call (corruption, a permission or ownership refusal, an ambiguous short id, a lock) makes `ComparisonResolver` skip the merge-commit parent check and take the tip from `refs/remotes/origin/<target>`. The run then continues with exit 0 and a base that is not pinned to the build. The only trace is that `other_merge_bases` and the pinned tip behave differently. It should fail with git's own message, as `IsShallow`, `ParentsOf` and `MergeBases` already do.

`ResolveCommit` (used for head, and for base and head offline) has the same weak mapping. It is less dangerous there because it still ends in a throw.
**Fix:** Treat only exit 1 as absent, and fail on anything else.
```csharp
var result = Run(ResolveCommitArguments(_repoPath, hex), SmallLimits);
if (result.ExitCode == 1) { return null; }          // --verify --quiet: not a valid object name
if (result.ExitCode != 0) { throw Failure("rev-parse", result); }
var full = result.StdoutText.Trim();
if (full.Length == 0) { return null; }
```
Add a test with `--repo` pointing at a directory that is not a repository, or at a repository with an unreadable object store, and assert that the run fails instead of falling back.

## Info

### IN-03: `BoundedProcess.Run` inherits the full environment, including the token, when `env` is omitted

**File:** `src/Vdiff.Core/Process/BoundedProcess.cs:34, 57-67`
**Status:** carried forward unchanged.
**Issue:** `env` defaults to null, and a null `env` leaves `psi.Environment` untouched, so the child gets the parent's whole environment, token included. Every current caller passes `GitCommand.BuildEnvironment()` or `ChildEnvironment.Inherited()`, and `CliApp` also removes the token from the process in PR mode, so nothing leaks today. The second barrier holds only if each future caller remembers to pass an environment. 03-13 routed all git calls through `GitCommand.Start`, which makes this easier to fix now.
**Fix:** Make `env` required, or default a null `env` to `ChildEnvironment.Inherited()`.

### IN-04: `Normalize(FormC)` and `CanNormalise` are dead generality (necessity)

**File:** `src/Vdiff.Core/Git/TreeExporter.cs:232, 301`
**Category:** necessity
**Status:** carried forward unchanged.
**Issue:** `Plan` builds the collision key with `entry.Path.Normalize(NormalizationForm.FormC)`. The doc comments at `:203-206` and `:295-300` record that under `InvariantGlobalization` (Phase 1 C22, set in every project) the call returns the text unchanged. `CanNormalise` is read only by one test branch. The guarded-against state (NFC and NFD spellings folding together) cannot occur on this stack, and `FileMode.CreateNew` is the stated safety net. It is Info because it rests on a runtime property I did not measure here.
**Fix:** Drop the `Normalize` call and `CanNormalise`, and key on `entry.Path` with `OrdinalIgnoreCase`. Add normalisation back deliberately if C22 is ever reversed.

### IN-05: The hunk pass reads whole binary files with `--text`, so a large binary change fails the run

**File:** `src/Vdiff.Core/Git/GitObjectReader.cs:368, 505-516`
**Status:** carried forward unchanged. D-24 accepts it, so it is not a defect against the decision.
**Issue:** `HunkArguments` passes `--text` and runs over every changed file. A PR that changes large binary assets makes git emit the whole content as diff text, which can reach the 256 MiB or 5-minute cap. `BoundedProcess` then throws and the run exits 1. `--text` exists to stop a `-diff` attribute hiding hunks of source files, and only source files carry hunks that anyone reads.
**Fix:** Narrow it in Phase 5 with a pathspec limited to in-scope extensions, or skip blobs over the per-file limit. At minimum, time it on the first connected run, as D-24 says.

### IN-06: Exported target source is created with default permissions

**File:** `src/Vdiff.Core/Git/TreeExporter.cs:518` (also `src/Vdiff.Core/Output/TreeWorkspace.cs`, unchanged since 0640ec9 and not re-reviewed here)
**Status:** carried forward unchanged.
**Issue:** `new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None)` sets no `UnixCreateMode`, so exported files get the default umask. In offline mode the tree root is under the system temp directory, so on a shared Linux or macOS host other users can read the exported source at umask 022. The project's privacy constraint is about the private product.
**Fix:** On non-Windows, create the workspace root with `UnixFileMode.UserRead | UserWrite | UserExecute`, and each file with `FileStreamOptions.UnixCreateMode = UserRead | UserWrite`. Or document `TMPDIR` for shared hosts.

### IN-07: A magic number is repeated in a user-visible line, and `CliApp.Run` is very long

**File:** `src/Vdiff.Core/Cli/CliApp.cs:77-78, 99-264`
**Status:** carried forward unchanged.
**Issue:** `RenameLimitLine` hard-codes "1000" while the limit is `GitObjectReader.DefaultRenameLimit`, or the `CliHooks.RenameLimit` override. `Run` is about 165 lines and mixes option parsing, the PR skip path, history, the workspace, the pipeline and the writes.
**Fix:** Format the line from the constant (and pass the effective limit), and split `Run` into resolve, analyse and write helpers.

### IN-08: A reused `--out` still holds stale results after a failed run, and a skip now deletes any operator file with a run-output name

**File:** `src/Vdiff.Core/Output/OutputWriter.cs:89, 115-118`; `tests/Vdiff.Tests/Ado/PrSkipTests.cs:123-127`
**Issue:** This is the part of the old WR-01 that 03-11 left as designed.

1. Each mode owns the fixed names only when it succeeds. A run that fails before the write (exit 1, T-01-28) leaves whatever the earlier run wrote. `PrSkipTests` now pins this: after a shallow-clone failure, `skip.json` from the earlier draft run is still there. A consumer that publishes `--out` whatever the exit code, for example a `condition: always()` publish step, would still see a stale `skip.json` or a stale full report next to a failed run. The doc and the test comment say the consumer must read the exit code first, but nothing outside this repository enforces it. Phases 8 and 9 need to state that contract.
2. `WriteSkip` calls `File.Delete` on `base.model.json`, `head.model.json`, `diff.json`, `summary.mmd`, `report.html` and `run.meta.json` in whatever directory the operator passed. A full run already overwrites those names, but a skip run deleting an unrelated `report.html` or `diff.json` that someone keeps in a shared `--out` is new data loss, on a path (fork or draft PR) where the operator expects only `skip.json` to be written.

**Fix:** Record the "read the exit code before any file" rule in the Phase 8 and 9 contract. If `--out` is meant to be a directory vdiff owns, either refuse a non-empty `--out` that holds files other than the fixed names, or document that the six names are owned by vdiff.

### IN-09: The "no bare git" guard is a source-text regex and is easy to bypass

**File:** `tests/Vdiff.Tests/Process/GitExecutableTests.cs:159-183`
**Issue:** `BareGitCall` matches only the literal text `BoundedProcess.Run("git`. A future `BoundedProcess.Run(GitName, ...)` with a constant, a `Process.Start("git")`, a `ProcessStartInfo { FileName = "git" }`, or a variable holding `"git"` passes the test while restoring the WR-05 hole. The second check forbids `BoundedProcess.Run(` only in two named files, so a new git-calling file is not covered. The test also reads every source file on each run and relies on `vdiff.sln` being found above `AppContext.BaseDirectory`. The behavioural facts above it are sound. This one only looks like a guard.
**Fix:** Widen the pattern to any `FileName = "git"`, `Process.Start("git"` or `Run("git"` form and assert that `BoundedProcess.Run(` appears only in `BoundedProcess.cs`, `CppSidecar.cs` and the tests, so a new caller must be reviewed. Or accept the limit and say in the test comment that it catches only the original regression.

---

_Reviewed: 2026-12-01_
_Reviewer: Claude (gsd-code-reviewer)_
_Depth: standard_
