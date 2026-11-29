---
phase: 03-git-layer
reviewed: 2026-11-29T00:00:00Z
depth: standard
files_reviewed: 22
files_reviewed_list:
  - src/Vdiff.Core/Ado/AdoPullRequestClient.cs
  - src/Vdiff.Core/Ado/PrContext.cs
  - src/Vdiff.Core/Cli/CliApp.cs
  - src/Vdiff.Core/Cli/CliOptions.cs
  - src/Vdiff.Core/Diff/ModelDiffer.cs
  - src/Vdiff.Core/Extraction/CppSidecar.cs
  - src/Vdiff.Core/Git/ChangeSet.cs
  - src/Vdiff.Core/Git/ComparisonResolver.cs
  - src/Vdiff.Core/Git/GitObjectReader.cs
  - src/Vdiff.Core/Git/PathRules.cs
  - src/Vdiff.Core/Git/TreeExporter.cs
  - src/Vdiff.Core/Model/Canonical.cs
  - src/Vdiff.Core/Model/ExclusionReasons.cs
  - src/Vdiff.Core/Model/RunMeta.cs
  - src/Vdiff.Core/Model/SkipFile.cs
  - src/Vdiff.Core/Output/OutputWriter.cs
  - src/Vdiff.Core/Output/TreeWorkspace.cs
  - src/Vdiff.Core/Pipeline/Exclusions.cs
  - src/Vdiff.Core/Pipeline/TracerPipeline.cs
  - src/Vdiff.Core/Process/BoundedProcess.cs
  - docs/schema/vdiff-run-meta-v1.schema.json
  - docs/schema/vdiff-skip-v1.schema.json
findings:
  critical: 0
  warning: 5
  info: 7
  total: 12
  necessity: 1
status: issues_found
---

# Phase 3: Code Review Report

**Reviewed:** 2026-11-29
**Depth:** standard
**Files Reviewed:** 22
**Status:** issues_found

## Summary

I read all 22 files in full and the Phase 3 diff for the small model, schema and writer files. I did not run the test suite, as instructed. I read `HeldDirectory.cs` for context.

The security-critical areas hold up under a line-by-line trace:

- **Token handling.** `SYSTEM_ACCESSTOKEN` is read once and removed from the process environment before the first child. `ChildEnvironment` strips it again from the git and sidecar environments. `PrContext` never reads it. The HTTP client's exceptions are mapped to fixed messages that carry at most a status code.
- **The ADO GET.** It does not follow redirects, requires an exact 200, requires a JSON content type, caps the body size, checks `pullRequestId`, and treats a non-boolean `isDraft` as a failure.
- **Path safety.** `PathRules` and `Plan` handle `.git` aliases, HFS-ignorable characters, NTFS short names and streams, reserved device names, and case and directory collisions. `WriteFile` uses `CreateNew` plus a containment check, and no link is ever created.

I found no critical issue. The findings below are five warnings and seven info items.

Two interactions around the skip path and around error classification in the exporter are the ones I would fix before the phase ships. The rest are robustness and hygiene.

I could not confirm two things from the code alone: that ADO's merge-commit parent order matches D-17, and that `isDraft` is absent from the real response (D-22). Both stay on the first connected run, as CONTEXT already says.

## Warnings

### WR-01: A reused `--out` leaves stale `skip.json` or stale run outputs beside the new result

**File:** `src/Vdiff.Core/Output/OutputWriter.cs:73-99` (also `src/Vdiff.Core/Cli/CliApp.cs:279-286`)
**Issue:** `WriteAll` writes the six run files and never removes `skip.json`. `WriteSkip` writes only `skip.json` and never removes the six run files. The directory is written with temp-name-plus-move, so existing files are only replaced. Phases 8 and 9 are told to "read `skip.json` to detect a skip" (D-16).

Two sequences go wrong when `--out` is not freshly emptied:

1. The first run of a PR is a draft, so `skip.json` is written. The PR is marked ready, the pipeline re-runs on the same agent and directory, and a normal run succeeds. `skip.json` is still there, so the consumer sees a skip next to a full report and may suppress the thread.
2. A normal run writes all six files. The PR is then converted to draft and re-run. The skip run leaves a complete, stale `run.meta.json`, `diff.json` and `report.html` beside `skip.json`.

The ADO agent cleans `Build.ArtifactStagingDirectory` per build, but not every `--out` location a team would choose. Nothing in the tool or in the tests guarantees that the consumer's skip detection survives a reused directory.

**Fix:** Make each mode own its directory contents.

```csharp
// WriteAll: first, inside the held directory
DeleteIfPresent(held.Path, SkipFile.FileName);

// WriteSkip: first, inside the held directory
foreach (var name in FileNames) DeleteIfPresent(held.Path, name);
```

`DeleteIfPresent` should be a plain `File.Delete` by the held path, tolerating "not found". Alternatively, document that `--out` must be empty and refuse a non-empty one. Add a test for each of the two sequences.

### WR-02: `WriteFile` turns any I/O error (disk full, sharing violation) into a quiet `path-invalid-on-os` skip

**File:** `src/Vdiff.Core/Git/TreeExporter.cs:518-547`, reported at `:482-485`
**Issue:** `WriteFile` catches `IOException` around `CreateDirectory` plus `new FileStream(...)`, and again around `stream.Write`, and returns `false`. The caller records `path-invalid-on-os`.

`IOException` covers disk full, a sharing violation from a scanner holding the new directory, an I/O error, and a device that disappeared. Those are run-level environment failures, not properties of that one path. The run then continues with `exit 0` and the file excluded from both models. Its label says "this path is not valid on this OS", which is false and sends the reader looking at the wrong thing.

D-26 deliberately accepted this classification for the one case of a case or normalisation collision on `CreateNew`. It did not accept it for disk-full.

**Fix:** Narrow the skip to the cases that are about the path and let the rest fail the run.

```csharp
catch (IOException e) when (IsDiskFull(e))   // HResult 0x70 / 0x27 on Windows, ENOSPC on Unix
{
    throw new VdiffException("could not write the exported trees: the disk is full");
}
catch (IOException e) when (File.Exists(destination) || e is PathTooLongException) { return false; }
catch (UnauthorizedAccessException or ArgumentException or NotSupportedException) { return false; }
```

Anything else should propagate, since `CliApp` already reports `IOException` as a failure with exit 1.

### WR-03: A merge commit that is missing from the clone aborts the run instead of using the documented `origin/<target>` fallback

**File:** `src/Vdiff.Core/Git/ComparisonResolver.cs:46-52`
**Issue:** D-17 says the target tip comes from the merge commit's first parent after verifying its second parent, "otherwise fall back to `origin/<target>`". The class doc repeats it. The code resolves `sourceVersion` unconditionally with `reader.ResolveCommit(sourceVersion)`, which throws "the commit id does not name a commit in this repository" when the merge commit is not in the object store.

That is exactly the situation where the fallback is needed. An example is a job that fetched the PR source and the target branch but not `refs/pull/N/merge`. D-02 already says the checkout is never analysed. In a shallow clone the throw is mapped to the right message, so only the complete-clone case is wrong. Such a run exits 1 even though the head and an `origin/<target>` tip are available.

**Fix:** Resolve the merge commit as an optional step.

```csharp
string? tip = null;
if (TryResolveCommit(reader, sourceVersion, out var merge))
{
    var parents = reader.ParentsOf(merge);
    if (parents.Count == 2 && string.Equals(parents[1], head, StringComparison.Ordinal))
        tip = parents[0];
}
tip ??= reader.ResolveRemoteBranch(targetBranch[BranchPrefix.Length..]);
```

If the intent is that a missing merge commit is a hard error, then the doc comment and D-17 should say so.

### WR-04: Target-branch validation rejects legal branch names, and a rejection is fatal even when the name is never used

**File:** `src/Vdiff.Core/Ado/PrContext.cs:105-108, 207-230`
**Issue:** `TargetBranchPattern` allows only `[A-Za-z0-9._/-]`. Git accepts many more characters in a branch name, for example `+ # @ % , = ! $ & ( ) '` and non-ASCII letters. Examples are `release/1.0+hotfix`, `users/alice/fix#123` and `feature/ünï`.

Any PR targeting such a branch fails `PrContext.FromEnvironment` with "System.PullRequest.TargetBranch is missing or malformed". That is exit 1 for a legitimate PR.

The value is used only in the fallback path (`ResolveRemoteBranch`), and only when the merge commit's parents do not give the tip. In the common case the branch name is never looked up, so rejecting it up front turns a recoverable condition into a hard failure. `GitObjectReader.ResolveRemoteBranch` then repeats a second, different, narrower validation.

**Fix:** Validate by git's own refname rules, not by an allow-list of characters, and only reject what is dangerous as an argument: control characters, space, `~ ^ : ? * [ \`, `..`, `@{`, a leading `-`. A safer shape is to keep the name unvalidated at `PrContext` time. `ResolveRemoteBranch` already runs `rev-parse --verify --end-of-options`, which refuses anything else, and it already returns null for an unknown name. If the strict set is kept on purpose, say so in D-17 or the docs and expect these PRs to fail.

### WR-05: On Windows, `git` is started by bare name, so `CreateProcess` probes the current directory before `PATH`

**File:** `src/Vdiff.Core/Process/BoundedProcess.cs:37-76`, called from `src/Vdiff.Core/Git/GitObjectReader.cs:90, 612` and `src/Vdiff.Core/Git/TreeExporter.cs:187, 438`
**Issue:** The file name is `"git"` with `UseShellExecute = false` and no `WorkingDirectory`. On Windows, `CreateProcess` with a bare name searches the application directory and then the current directory before `PATH`, unless `NoDefaultCurrentDirectoryInExePath` is set.

In an ADO PR build the step's current directory is normally the checked-out sources. Those are the PR's merge commit, so the PR author controls the content. A `git.exe` committed at the repository root would run in place of git, in the one process that has just read the job token. The token is removed from the environment before that, so the impact is limited to what the PR's own build scripts can already do.

This is a defence-in-depth gap. The whole phase's design (D-01, D-02, "never analyse or run the checkout") is that PR content is data, and this is the one place where it can become code. Phase 1 introduced the call. Phase 3 adds more git calls and the token that makes the location matter.

I did not run this, so confirm on a Windows agent.

**Fix:** Resolve `git` once to an absolute path, searching `PATH` only, and use it for every child. Alternatively, set `NoDefaultCurrentDirectoryInExePath=1` in the child environment built by `GitCommand.BuildEnvironment`. That variable controls the search of the launching process, so setting it for the vdiff process itself is the effective form. Starting the children with a neutral `WorkingDirectory` is a third option, because `-C` already points git at the repository.

## Info

### IN-01: Invisible characters are typed literally into the source of the `.git` alias check

**File:** `src/Vdiff.Core/Git/PathRules.cs:74-75`
**Issue:** `IsHfsIgnorable` contains the characters U+200C-U+200F, U+202A-U+202E, U+206A-U+206F and U+FEFF as raw code points inside character literals (confirmed with `od`; the editor shows empty quotes). The ranges match git's `is_hfs_ignorable`, so the logic is right. The form is fragile. An editor, formatter or copy-paste that strips zero-width characters silently weakens a security check, and a reviewer cannot see what the literal is. Bidirectional controls in source are also what Trojan-Source tooling flags.
**Fix:**
```csharp
static bool IsHfsIgnorable(char c) =>
    c is (>= '' and <= '') or (>= '' and <= '') or (>= '' and <= '') or '';
```

### IN-02: The Windows reserved-name list is incomplete

**File:** `src/Vdiff.Core/Git/PathRules.cs:12-17, 92-94`
**Issue:** The list has `CON PRN AUX NUL COM1-9 LPT1-9`. Windows also reserves `CONIN$` and `CONOUT$`. Current Windows also treats the superscript forms `COM¹ COM² COM³ LPT¹ LPT² LPT³` as reserved. `FileMode.CreateNew` on such a name should fail with `NotSupportedException` or `IOException`, which `WriteFile` already catches, so I do not see a way past the containment. The result would be a `path-invalid-on-os` skip via the catch, not a clean `path-unsafe` verdict from `PathRules`, and the Windows and Linux legs would disagree on the reason.
**Fix:** Add `CONIN$`, `CONOUT$` and the six superscript names to `ReservedDeviceNames`. A stem is the text before the first dot, so `CONIN$.txt` is covered.

### IN-03: `BoundedProcess.Run` inherits the full environment, including the token, when `env` is omitted

**File:** `src/Vdiff.Core/Process/BoundedProcess.cs:34, 56-66`
**Issue:** `env` defaults to `null`, and a null `env` leaves `psi.Environment` untouched, so the child receives the parent's whole environment. Every current caller passes `GitCommand.BuildEnvironment()` or `ChildEnvironment.Inherited()`, and the CLI also removes the token from the process in PR mode. So there is no leak today. The "second barrier" the doc describes exists only if each future caller remembers to pass an environment, which is the wrong default for a function whose doc says no credential reaches a child.
**Fix:** Make `env` required, or default to `ChildEnvironment.Inherited()` when null. Add a test that fails if a `Process.Run` overload exists without an environment.

### IN-04: `Normalize(FormC)` and `CanNormalise` are dead generality (necessity)

**File:** `src/Vdiff.Core/Git/TreeExporter.cs:232, 295-301`
**Category:** necessity
**Issue:** `Plan` builds the collision key with `entry.Path.Normalize(NormalizationForm.FormC)`. D-26 and the 03-05 SUMMARY record that under `InvariantGlobalization` (Phase 1 C22, set in every project) this call returns the text unchanged. The code and the XML doc say so too. `CanNormalise` exists only to let one test branch on that fact (`tests/Vdiff.Tests/Git/TreeExportTests.cs:325`). Nothing in production reads it. The guarded-against state (NFC versus NFD spellings of one name folding together) cannot occur on this stack, and `FileMode.CreateNew` is the stated safety net.

This is the "generality without instantiation" pattern. It is Info, not Warning, because it rests on a runtime property I did not measure here. It is recorded as decided in D-26.
**Fix:** Drop the `Normalize` call and `CanNormalise`, and key on `entry.Path` with `OrdinalIgnoreCase`. Remove the test branch, or keep a single test that pins the "no normalisation" behaviour. If C22 is ever reversed, add normalisation back deliberately.

### IN-05: The hunk pass reads whole binary files with `--text`, so a large binary change fails the run

**File:** `src/Vdiff.Core/Git/GitObjectReader.cs:301-310, 441-452`
**Issue:** `HunkArguments` passes `--text` and runs over every changed file (D-20, D-24). A PR that changes a few large binary assets, such as images or a vendored archive, makes git emit the whole content as diff text. That can reach the 256 MiB output cap or the 5-minute cap. `BoundedProcess` then throws and the run exits 1. D-24 accepted that a breach exits 1 even though nothing reads hunks until Phase 5, so this is not a defect against the decision.

It is, however, avoidable now. `--text` exists to stop a `-diff` attribute from hiding hunks of source files, and only source files can carry hunks anyone reads.
**Fix:** Phase 5 can narrow it. Pass a pathspec limited to the in-scope extensions, or skip a blob over the per-file limit, so binary churn cannot fail a run. At minimum, time it at the first connected run as D-24 already says.

### IN-06: Exported target source is created with default permissions

**File:** `src/Vdiff.Core/Output/TreeWorkspace.cs:39-54`, `src/Vdiff.Core/Git/TreeExporter.cs:518-519`
**Issue:** The workspace and exported files are created with the default umask. There is no `UnixFileMode` anywhere in `src`. In offline mode the tree root is under the system temp directory. On a shared Linux or macOS host, other local users can read the exported source if the umask is 022. Phase 3 introduced writing target source to temp (CONTEXT "Superseded", Phase 2 D-13), and the project's privacy constraint is about the private product.
**Fix:** On non-Windows, create the workspace root with `UnixFileMode.UserRead | UserWrite | UserExecute` and, for each exported file, `FileStreamOptions.UnixCreateMode = UserRead | UserWrite`. Alternatively, note in `docs/how-to/private-fixtures.md` that offline runs on shared hosts should set `TMPDIR` to a private directory.

### IN-07: A magic number is repeated in a user-visible line, and `CliApp.Run` is very long

**File:** `src/Vdiff.Core/Cli/CliApp.cs:77-78, 99-264`
**Issue:** `RenameLimitLine` hard-codes "1000" while the limit is `GitObjectReader.DefaultRenameLimit`, or the `CliHooks.RenameLimit` override. If the constant changes, the message is wrong. `Run` is about 165 lines and mixes option parsing, the PR skip path, history, the workspace, the pipeline and the writes. That makes the ordering rules the class doc describes hard to verify.
**Fix:** Format the line from the constant, and split `Run` into `ResolveRun` (PR or offline), `AnalyseTrees` and `WriteOutputs` helpers.

---

_Reviewed: 2026-11-29_
_Reviewer: Claude (gsd-code-reviewer)_
_Depth: standard_
