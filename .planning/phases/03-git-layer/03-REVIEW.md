---
phase: 03-git-layer
reviewed: 2026-12-01T00:00:00Z
depth: standard
files_reviewed: 6
files_reviewed_list:
  - src/Vdiff.Core/Git/ComparisonResolver.cs
  - src/Vdiff.Core/Git/GitObjectReader.cs
  - tests/Vdiff.Tests/Ado/PrAnalysisTests.cs
  - tests/Vdiff.Tests/Git/MergeBaseTests.cs
  - tests/Vdiff.Tests/GitObjectReaderTests.cs
  - tests/Vdiff.Tests/Support/SyntheticRepo.cs
findings:
  critical: 0
  warning: 1
  info: 8
  total: 9
  necessity: 1
status: issues_found
---

# Phase 3: Code Review Report (incremental, gap-closure plan 03-14)

**Reviewed:** 2026-12-01
**Depth:** standard
**Files Reviewed:** 6
**Status:** issues_found

## Summary

This is an incremental re-review of gap-closure plan 03-14 against the previous review at a976318. I read the six changed files in the diff range `a976318..HEAD` (`git diff --stat` shows these six and no other file under `src/` or `tests/`), and the whole of `GitObjectReader.cs` around the change. I did not run the test suite (1398 passed, 0 failed at e3854d3). I did run `git rev-parse --verify --quiet --end-of-options <absent id>^{commit}` by hand: it exits 1, which is the contract the fix relies on.

**WR-06 is resolved.**

| Id | Result | Evidence |
|----|--------|----------|
| WR-06 | Fixed. | `GitObjectReader.TryResolveCommit` (`GitObjectReader.cs:159-192`) returns null only for exit 1 (and for exit 0 with empty stdout), and throws `Failure("rev-parse", result)` for every other non-zero exit, so a git failure carries git's own `fatal:` text. `ComparisonResolver.ResolvePullRequest` (`ComparisonResolver.cs:54`) therefore cannot reach the `origin/<target>` fallback on a broken repository. `ResolveCommit` (`:199-202`) inherits the same mapping, so its weak spot is closed too. `IsShallow`, `ParentsOf` and `MergeBases` already used the same `Failure` helper, so all three behave alike now. |

Checks I made on the fix:

- Ordering is right. Exit 1 returns before the generic non-zero check, and the generic check runs before `StdoutText` is read, so a failing git cannot leave half-parsed output behind.
- The `^{commit}` peel keeps a blob or tree id on the exit 1 path (null), which the new unit test pins with `BlobId`.
- The three new tests cover the three failure shapes the earlier review named: a corrupt object (`TryResolveCommit_and_ResolveCommit_throw_gits_message_for_a_corrupt_commit_object`, both the full id and a 7-character abbreviation), an invalid repository (`TryResolveCommit_throws_gits_message_in_a_directory_that_is_not_a_repository`) and the end-to-end no-fallback case at both the resolver (`MergeBaseTests`) and the CLI (`PrAnalysisTests`) level. Both of the latter plant a live `refs/remotes/origin/main` first, so a regression to the old fallback would turn the exit-128 assertion red instead of passing by luck. The CLI test also asserts empty stdout, an empty `--out`, an empty sandbox and an unchanged repository snapshot.
- The fixture is sound: `CorruptLooseObject` throws on a missing loose file rather than silently testing nothing, clears the read-only attribute before deleting, and the corrupted commit is a second, unreferenced commit, so HEAD and every ref stay readable.

I found no critical issue, no new warning, and one new info item (IN-10).

**Carried forward, not re-reviewed.** WR-02 and IN-03 to IN-09 sit in `TreeExporter.cs`, `BoundedProcess.cs`, `CliApp.cs`, `OutputWriter.cs`, `TreeWorkspace.cs` and `GitExecutableTests.cs`. None of those files is in this scope, and `git diff --stat a976318..HEAD` shows none of them changed, so the findings stand as written in the previous review and keep their ids. I make no new claim about them. They are repeated below so that this file stays the complete open list for the phase.

One thing I could not verify and did not report: whether `rev-parse --verify --quiet` also exits 1 (rather than 128) for an ambiguous abbreviated id. The 03-14 contract would then map an ambiguous `Build.SourceVersion` of fewer than 40 characters to an absent merge commit. Azure Pipelines supplies the full 40-character id, so I rate the reach as very low and have not raised it.

## Warnings

### WR-02: `WriteFile` turns any I/O error (disk full, sharing violation) into a quiet `path-invalid-on-os` skip

**File:** `src/Vdiff.Core/Git/TreeExporter.cs:496-547`, reported at `:477-485`
**Status:** carried forward unchanged (file not in this scope); the owner deferred it (03-REVIEW-DISPOSITION.md).
**Issue:** `WriteFile` catches `IOException` around `CreateDirectory` plus `new FileStream(...)` (`:520-523`) and around the write (`:534-546`) and returns `false`. The caller records `path-invalid-on-os`. `IOException` also covers disk full, a sharing violation from a scanner, and a device that has gone away. Those are run-level failures, not properties of one path. The run continues with exit 0 and the file left out of both models, under a label that says the path is invalid on this OS.
**Fix:** Narrow the skip to path-specific failures and let the rest fail the run.
```csharp
catch (IOException e) when (File.Exists(destination) || e is PathTooLongException) { return false; }
catch (UnauthorizedAccessException or ArgumentException or NotSupportedException) { return false; }
// anything else (disk full, I/O error) propagates; CliApp already reports IOException as exit 1
```

## Info

### IN-03: `BoundedProcess.Run` inherits the full environment, including the token, when `env` is omitted

**File:** `src/Vdiff.Core/Process/BoundedProcess.cs:34, 57-67`
**Status:** carried forward unchanged (file not in this scope).
**Issue:** `env` defaults to null, and a null `env` leaves `psi.Environment` untouched, so the child gets the parent's whole environment, token included. Every current caller passes `GitCommand.BuildEnvironment()` or `ChildEnvironment.Inherited()`, and `CliApp` also removes the token from the process in PR mode, so nothing leaks today. The second barrier holds only if each future caller remembers to pass an environment.
**Fix:** Make `env` required, or default a null `env` to `ChildEnvironment.Inherited()`.

### IN-04: `Normalize(FormC)` and `CanNormalise` are dead generality (necessity)

**File:** `src/Vdiff.Core/Git/TreeExporter.cs:232, 301`
**Category:** necessity
**Status:** carried forward unchanged (file not in this scope).
**Issue:** `Plan` builds the collision key with `entry.Path.Normalize(NormalizationForm.FormC)`. The doc comments at `:203-206` and `:295-300` record that under `InvariantGlobalization` (Phase 1 C22, set in every project) the call returns the text unchanged. `CanNormalise` is read only by one test branch. The guarded-against state (NFC and NFD spellings folding together) cannot occur on this stack, and `FileMode.CreateNew` is the stated safety net. It is Info because it rests on a runtime property I did not measure here.
**Fix:** Drop the `Normalize` call and `CanNormalise`, and key on `entry.Path` with `OrdinalIgnoreCase`. Add normalisation back deliberately if C22 is ever reversed.

### IN-05: The hunk pass reads whole binary files with `--text`, so a large binary change fails the run

**File:** `src/Vdiff.Core/Git/GitObjectReader.cs:368, 505-516` (this file is in scope; the hunk code was not touched by 03-14, and I re-read it unchanged)
**Status:** carried forward unchanged. D-24 accepts it, so it is not a defect against the decision.
**Issue:** `HunkArguments` passes `--text` and runs over every changed file. A PR that changes large binary assets makes git emit the whole content as diff text, which can reach the 256 MiB or 5-minute cap. `BoundedProcess` then throws and the run exits 1. `--text` exists to stop a `-diff` attribute hiding hunks of source files, and only source files carry hunks that anyone reads.
**Fix:** Narrow it in Phase 5 with a pathspec limited to in-scope extensions, or skip blobs over the per-file limit. At minimum, time it on the first connected run, as D-24 says.

### IN-06: Exported target source is created with default permissions

**File:** `src/Vdiff.Core/Git/TreeExporter.cs:518` (also `src/Vdiff.Core/Output/TreeWorkspace.cs`)
**Status:** carried forward unchanged (files not in this scope).
**Issue:** `new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None)` sets no `UnixCreateMode`, so exported files get the default umask. In offline mode the tree root is under the system temp directory, so on a shared Linux or macOS host other users can read the exported source at umask 022. The project's privacy constraint is about the private product.
**Fix:** On non-Windows, create the workspace root with `UnixFileMode.UserRead | UserWrite | UserExecute`, and each file with `FileStreamOptions.UnixCreateMode = UserRead | UserWrite`. Or document `TMPDIR` for shared hosts.

### IN-07: A magic number is repeated in a user-visible line, and `CliApp.Run` is very long

**File:** `src/Vdiff.Core/Cli/CliApp.cs:77-78, 99-264`
**Status:** carried forward unchanged (file not in this scope).
**Issue:** `RenameLimitLine` hard-codes "1000" while the limit is `GitObjectReader.DefaultRenameLimit`, or the `CliHooks.RenameLimit` override. `Run` is about 165 lines and mixes option parsing, the PR skip path, history, the workspace, the pipeline and the writes.
**Fix:** Format the line from the constant (and pass the effective limit), and split `Run` into resolve, analyse and write helpers.

### IN-08: A reused `--out` still holds stale results after a failed run, and a skip now deletes any operator file with a run-output name

**File:** `src/Vdiff.Core/Output/OutputWriter.cs:89, 115-118`; `tests/Vdiff.Tests/Ado/PrSkipTests.cs:123-127`
**Status:** carried forward unchanged (files not in this scope).
**Issue:** This is the part of the old WR-01 that 03-11 left as designed.

1. Each mode owns the fixed names only when it succeeds. A run that fails before the write (exit 1, T-01-28) leaves whatever the earlier run wrote. `PrSkipTests` pins this: after a shallow-clone failure, `skip.json` from the earlier draft run is still there. A consumer that publishes `--out` whatever the exit code, for example a `condition: always()` publish step, would still see a stale `skip.json` or a stale full report next to a failed run. The doc and the test comment say the consumer must read the exit code first, but nothing outside this repository enforces it. Phases 8 and 9 need to state that contract.
2. `WriteSkip` calls `File.Delete` on `base.model.json`, `head.model.json`, `diff.json`, `summary.mmd`, `report.html` and `run.meta.json` in whatever directory the operator passed. A full run already overwrites those names, but a skip run deleting an unrelated `report.html` or `diff.json` that someone keeps in a shared `--out` is new data loss, on a path (fork or draft PR) where the operator expects only `skip.json` to be written.

**Fix:** Record the "read the exit code before any file" rule in the Phase 8 and 9 contract. If `--out` is meant to be a directory vdiff owns, either refuse a non-empty `--out` that holds files other than the fixed names, or document that the six names are owned by vdiff.

### IN-09: The "no bare git" guard is a source-text regex and is easy to bypass

**File:** `tests/Vdiff.Tests/Process/GitExecutableTests.cs:159-183`
**Status:** carried forward unchanged (file not in this scope).
**Issue:** `BareGitCall` matches only the literal text `BoundedProcess.Run("git`. A future `BoundedProcess.Run(GitName, ...)` with a constant, a `Process.Start("git")`, a `ProcessStartInfo { FileName = "git" }`, or a variable holding `"git"` passes the test while restoring the WR-05 hole. The second check forbids `BoundedProcess.Run(` only in two named files, so a new git-calling file is not covered. The test also reads every source file on each run and relies on `vdiff.sln` being found above `AppContext.BaseDirectory`. The behavioural facts above it are sound. This one only looks like a guard.
**Fix:** Widen the pattern to any `FileName = "git"`, `Process.Start("git"` or `Run("git"` form and assert that `BoundedProcess.Run(` appears only in `BoundedProcess.cs`, `CppSidecar.cs` and the tests, so a new caller must be reviewed. Or accept the limit and say in the test comment that it catches only the original regression.

### IN-10: The new WR-06 tests pin git's exit code (128) and the `fatal:` wording of the installed git

**File:** `tests/Vdiff.Tests/GitObjectReaderTests.cs:146-150, 171`; `tests/Vdiff.Tests/Git/MergeBaseTests.cs:348`; `tests/Vdiff.Tests/Ado/PrAnalysisTests.cs:369-371`
**Issue:** The four assertions `StartsWith("git rev-parse failed (exit 128)")` and `Contains("fatal:")` encode how the test machine's git reports a corrupt loose object and a missing git directory. 128 is what `die()` has used for a long time, so I expect them to hold on every git 2.45 or newer, but the product contract being tested is "any exit other than 0 and 1 throws git's message", not "exit 128". If a future git reports a corrupt loose object through a different path (an `error:` line and exit 1 is the way a failed object read is already reported in some commands), the tests would fail, and in the worst case the exit-1 branch would be what turns it into a silent null. In that case the product code would be right and the test would give a misleading signal, or the reverse. This is test brittleness, not a defect today.
**Fix:** Keep one test that pins 128 on the reference git, but have the other three assert the contract: a `VdiffException` whose message starts with `git rev-parse failed (exit ` and is not `NoTargetTipMessage`, the shallow message or the "does not name a commit" message. If a git version is ever found that reports corruption as exit 1, `TryResolveCommit` needs a check on stderr, not only on the exit code.

---

_Reviewed: 2026-12-01_
_Reviewer: Claude (gsd-code-reviewer)_
_Depth: standard_
