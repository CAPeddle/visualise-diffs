---
phase: 03-git-layer
plan: 03
subsystem: process-environment-and-test-support
tags: [security, child-process, environment, git-locale, synthetic-repo, test-support]

requires:
  - phase: 01
    provides: BoundedProcess, GitCommand, CppSidecar, SyntheticRepo, FakeSidecar
provides:
  - ChildEnvironment.SecretVariables and ChildEnvironment.Inherited() (no child receives SYSTEM_ACCESSTOKEN or AZURE_DEVOPS_EXT_PAT)
  - GitCommand.BuildEnvironment with LC_ALL=C and LANGUAGE removed
  - CppSidecar.Extract passes the scrubbed environment to the sidecar
  - Fake sidecar dump-env mode
  - SyntheticRepo helpers WriteTree, WriteTreeRaw, CommitTree, Merge, Branch, UpdateRef, GitIn, HasObject, CloneBare, CloneShallow
affects: [03-04, 03-05, 03-06, 03-07, 03-08, 03-09]

actuals:
  tokens: 6040
  tasks: 2
  commits: 3
plan_head_before: 6a9fa92a5f48ab7ef1744fd4a602572482ca79dd
plan_head_after: 8128b9c0e1ede6d8cba50af932e807bfa16df380

tech-stack:
  added: []
  patterns:
    - "One ChildEnvironment definition for every child process the tool starts"
    - "Scripted history shapes through git plumbing and file:// clones, never a network"

key-files:
  created:
    - tests/Vdiff.Tests/Process/ChildEnvironmentTests.cs
  modified:
    - src/Vdiff.Core/Process/BoundedProcess.cs
    - src/Vdiff.Core/Extraction/CppSidecar.cs
    - tests/Vdiff.FakeSidecar/Program.cs
    - tests/Vdiff.Tests/Support/SyntheticRepo.cs
    - tests/Vdiff.Tests/Support/SupportTests.cs

key-decisions:
  - "ChildEnvironmentTests lives in namespace Vdiff.Tests.ChildProcesses, not Vdiff.Tests.Process: the plan's name shadows System.Diagnostics.Process for every other test class under Vdiff.Tests (CS0234 in SidecarBoundsTests)"
  - "uploadpack.allowFilter goes into the sandbox's global config, not the environment: git strips GIT_CONFIG_* variables from the upload-pack child of a local clone, so an env-only setting produced a full clone"

requirements-completed: [R-01, R-04]

duration: not measured (start time was not captured; the suite runs of about 4 minutes each dominate)
completed: 2026-11-27
status: complete
---

# Phase 3 Plan 03: Child environment hardening and scripted repositories Summary

**No git or sidecar child inherits the access token, git runs with LC_ALL=C, and SyntheticRepo can script every Phase 3 history shape (hostile trees, any-parent commits, timestamped merges, criss-cross, blob:none and shallow clones) locally.**

## Accomplishments

- `ChildEnvironment.Inherited()` copies the process environment case-insensitively and removes `SYSTEM_ACCESSTOKEN` and `AZURE_DEVOPS_EXT_PAT`. `GitCommand.BuildEnvironment` now starts from it, removes `LANGUAGE`, and sets `LC_ALL=C` beside the existing GIT_* hardening, so the rename-limit warning (D-20) reads in English. `CppSidecar.Extract` passes `ChildEnvironment.Inherited()` to the sidecar instead of the implicit full environment (T-03-08, T-03-09, T-03-10).
- The fake sidecar gets a `dump-env` mode (writes sorted `name=value` lines to `FAKE_SIDECAR_ENV_FILE`, then answers like `ok-empty`). A real-process test puts a random token in the process environment and proves the dump has neither the name nor the value.
- `SyntheticRepo` gains ten helpers and a private `AdvanceClock` shared by `Commit`, `CommitTree` and `Merge` (distinct timestamps, so a criss-cross yields two merge bases), plus `GIT_MERGE_AUTOEDIT=no`.
- Tests: 5 in `ChildEnvironmentTests`, 9 new in `SupportTests`.

## Task Commits

1. Task 1 (tracer): token scrub, C locale, dump-env, ChildEnvironmentTests - `b6ee7d0`
2. Task 2: scripted repository helpers and self-tests - `3a3a875`
3. Follow-up: null-check before `Assert.Empty` (CS8604 warning in Task 1's test) - `8128b9c`

## Deviations from Plan

**1. [Rule 3 - Blocking] Test namespace**
- **Found during:** Task 1 (RED build)
- **Issue:** `namespace Vdiff.Tests.Process` made `Process.GetProcessById` in `SidecarBoundsTests` resolve to the new namespace (CS0234).
- **Fix:** namespace `Vdiff.Tests.ChildProcesses`; the file stays at `tests/Vdiff.Tests/Process/ChildEnvironmentTests.cs`. Editing SidecarBoundsTests was avoided because other wave plans may touch test files.

**2. [Rule 1 - Bug] CloneBare filter configuration**
- **Found during:** Task 2
- **Issue:** the first version passed `uploadpack.allowFilter` through `GIT_CONFIG_COUNT/KEY/VALUE`; git removes those from the upload-pack child of a local clone, so the "blob:none" clone held the blob (HasObject true).
- **Fix:** `git config --global` in the sandbox (the isolated `GIT_CONFIG_GLOBAL` file under Root). The source repository is unchanged, which the self-test checks with `RepoSnapshot.Take(repo.RepoDir)`.

**3. [Rule 1 - Bug] Self-test details**
- The `UpdateRef` self-test used `config --get-regexp`, which exits 1 on no match and throws in `Git`; it now checks `config --list` for no `origin`. A literal `"remote."` after `(` is flagged by the synthetic-only guard, so it was avoided.

**4. [Process] Builds and tests ran inline.** The user's standing instruction is to dispatch builds and test runs to a subagent; this executor has no subagent dispatch tool, so it ran them itself and reported only summary lines.

**5. [Process] Commit trailer.** Commits end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>` as the orchestrator's project rules require; the harness attribution reminder names a different model. History was not rewritten; the orchestrator may want to reconcile the two.

## Other launch sites

`grep` over `src/` for `BoundedProcess.Run(`, `Process.Start` and `ProcessStartInfo` finds five call sites: `CppSidecar.Extract` (scrubbed), `GitCommand.Run` and both calls in `GitObjectReader` (`GitCommand.BuildEnvironment()`, scrubbed), and `BoundedProcess` itself. No child is started with a null environment.

## Issues Encountered

- The worktree harness refuses compound git commands (`$(git ...)`, `&&` chains); the per-plan commit ledger file was not created, so `plan_head_before` was recorded from the dispatch base (`6a9fa92`) and `commits` measured with `git rev-list --count 6a9fa92..HEAD` = 3.

## Verification

- Task 1 filter (ChildEnvironmentTests, SidecarBoundsTests, GitObjectReaderTests, HostileInputTests): Failed 0, Passed 148, Total 148.
- Task 2 filter (SupportTests, RepoHygieneTests, ChildEnvironmentTests): Failed 0, Passed 86, Total 86.
- Full suite `dotnet test vdiff.sln -c Release --filter "Category!=MermaidCli"`: Failed 0, Passed 948, Skipped 0, Total 948 (baseline 934 + 5 ChildEnvironmentTests + 9 SupportTests = 948, so nothing was dropped or undiscovered). Duration 18 m 47 s.
- `cargo test --locked --manifest-path extractors/cpp-ts/Cargo.toml`: 105 passed, 0 failed.
- check-public-diff.sh printed `clean` before every commit.

## Known Stubs

None.

## Threat Flags

None. T-03-08, T-03-09 and T-03-10 are mitigated as the plan's register states.

## Self-Check: PASSED

- Files: `ChildEnvironmentTests.cs`, `BoundedProcess.cs`, `CppSidecar.cs`, `Program.cs` (FakeSidecar), `SyntheticRepo.cs`, `SupportTests.cs` all present and committed.
- Commits `b6ee7d0`, `3a3a875`, `8128b9c` are in HEAD's history.
- Plan acceptance greps: SYSTEM_ACCESSTOKEN 1, LC_ALL 2, ChildEnvironment (CppSidecar) 1, dump-env 1, public helper signatures 7, GIT_MERGE_AUTOEDIT 1.
- No tracked bin/obj files; `git status` showed only this SUMMARY before it was committed.
