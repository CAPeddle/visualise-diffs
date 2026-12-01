---
phase: 03-git-layer
plan: 13
subsystem: git-layer
tags: [git, process-start, path-resolution, wr-05, gap-closure, dotnet]

requires:
  - phase: 03-git-layer
    provides: "03-11 and 03-12 gap closures (03-12 edited GitObjectReader.cs before this plan); 03-10 summary"
provides:
  - "GitCommand.Executable: git resolved once to an absolute path from PATH's fully qualified entries"
  - "GitCommand.Start: the single way git children are started, messages name 'git'"
  - "BoundedProcess.Run displayName parameter"
  - "Review disposition triage of WR-01 to WR-05 and validation rows for 03-10 to 03-13"
affects: [phase-04, pipeline-trial, scripts/trace-run.ps1]

actuals:
  tokens: 9500
  tasks: 2
  commits: 3
plan_head_before: f90ceafdaac91e490a08d6712dbea977815c01ab
plan_head_after: 530b0acfe7d491f6fe1cd785c42d45c9cd436569

tech-stack:
  added: []
  patterns:
    - "Resolver with injected PATH, current directory and file probe, so tests never touch process-wide state"
    - "Source-guard test that proves its regex can match before asserting it matches nothing"

key-files:
  created:
    - tests/Vdiff.Tests/Process/GitExecutableTests.cs
    - .planning/phases/03-git-layer/03-13-SUMMARY.md
  modified:
    - src/Vdiff.Core/Process/BoundedProcess.cs
    - src/Vdiff.Core/Git/GitObjectReader.cs
    - src/Vdiff.Core/Git/TreeExporter.cs
    - .planning/phases/03-git-layer/03-REVIEW-DISPOSITION.md
    - .planning/phases/03-git-layer/03-VALIDATION.md

key-decisions:
  - "Test namespace is Vdiff.Tests.ChildProcesses, not Vdiff.Tests.Process: ChildEnvironmentTests documents that the latter shadows System.Diagnostics.Process for the rest of the test project"
  - "The resolved path is cached in a Lazy with ExecutionAndPublication, so a missing git is also cached as the same fixed-message VdiffException for the life of the process"

requirements-completed: [R-01]

coverage:
  - id: D1
    description: "Every git child is started by an absolute path taken from PATH's fully qualified entries; empty, relative, dot and current-directory entries are skipped"
    requirement: R-01
    verification:
      - kind: unit
        ref: "tests/Vdiff.Tests/Process/GitExecutableTests.cs (9 facts)"
        status: pass
    human_judgment: false
  - id: D2
    description: "The git readers reach the bounded runner only through GitCommand.Start, guarded by a source test; messages name 'git' not the install path"
    requirement: R-01
    verification:
      - kind: unit
        ref: "tests/Vdiff.Tests/Process/GitExecutableTests.cs#No_source_file_starts_the_bounded_runner_on_a_literal_git_and_the_git_readers_do_not_call_it"
        status: pass
      - kind: unit
        ref: "tests/Vdiff.Tests/Process/GitExecutableTests.cs#A_time_limit_names_the_program_git_and_not_its_install_path"
        status: pass
    human_judgment: false
  - id: D3
    description: "Review disposition records WR-01/03/04/05 fixed by their plans and WR-02 deferred; validation map has a row per gap-closure plan"
    verification: []
    human_judgment: true
    rationale: "Planning documents; checked by grep and by reading, no test asserts their content"

duration: 150min
completed: 2026-12-01
status: complete
---

# Phase 3 Plan 13: Absolute-path git resolution Summary

**git is resolved once from PATH's fully qualified entries and every git child is started from that absolute path, with a source guard on the call sites and the review triage recorded.**

## Performance

- **Duration:** about 150 min, most of it the 18.5 min full-suite run waiting on a shared machine
- **Tasks:** 2
- **Files modified:** 7 (6 in the plan's list plus this SUMMARY)

## Accomplishments

- `GitCommand.FindExecutable` skips empty, relative, `.` and current-directory entries, strips one pair of quotes on Windows, and only ever asks the probe about a fully qualified path. `IsExecutableFile` adds an execute-bit check off Windows.
- `GitCommand.Executable` resolves once (Lazy, ExecutionAndPublication); a missing git is `GitNotFoundMessage`, an exit-1 `VdiffException`.
- `GitCommand.Start` is used by `GitCommand.Run`, `GitObjectReader` (version probe and `Run` helper) and `TreeExporter` (`ls-tree` and `cat-file --batch`). `BoundedProcess.Run` got a trailing `displayName`; the start-failure, time-limit and stdout-cap messages say `git`.
- 03-REVIEW-DISPOSITION.md and 03-VALIDATION.md updated as specified; the seven IN rows stay open.

## Task Commits

1. **Task 1 RED:** `610bf01` (test) - nine GitExecutableTests plus compile stubs
2. **Task 1 GREEN:** `c09e89a` (feat) - resolver, `Start`, call sites moved
3. **Task 2:** `530b0ac` (docs) - disposition and validation map

**Plan metadata:** the commit that adds this file (docs: complete plan).

## TDD Gate Compliance

- **RED** (`610bf01`): the plan expected the resolver facts to fail to compile. That is INVALID_RED under the TDD reference, so the RED commit carries stubs (`FindExecutable` returns null, `IsExecutableFile` false, `Executable` is `"git"`, the `displayName` parameter is ignored) so the target facts fail on their assertions. Run: `dotnet test ... --filter FullyQualifiedName~GitExecutableTests`, exit non-zero, `Failed: 8, Passed: 1, Total: 9`. The one pass is the null/empty/nothing-found fact, which the null-returning stub satisfies by design. Semantic assessment: each of the 8 failures was an `Assert.Equal`/`Assert.True`/`Assert.DoesNotContain`/`Assert.Empty` failure on the planned behaviour (candidate path, fully qualified executable, probe results, message text, source guard finding the bare-`"git"` call sites); none was a compile, discovery or fixture error.
- **GREEN** (`c09e89a`): filtered run `Failed: 0, Passed: 143, Total: 143`.
- **REFACTOR:** none.

## Verification

- Task 1 filtered run: `Passed! - Failed: 0, Passed: 143, Total: 143`.
- Full suite `dotnet test tests/Vdiff.Tests/Vdiff.Tests.csproj --nologo --filter "Category!=MermaidCli"`: `Passed! - Failed: 0, Passed: 1393, Skipped: 0, Total: 1393` (18 m 31 s). Baseline at the base commit was 1384, so +9, which is exactly this plan's GitExecutableTests; it matches the plan's expected 1393 with no per-class reconciliation needed.
- `--list-tests`: GitExecutableTests 9, ChildEnvironmentTests 5. No test was added to the other four classes in the Task 1 filter, so their totals are unchanged.
- Acceptance greps: `BoundedProcess.Run(` in the two readers 0; `GitCommand.Start(` 4; `FindExecutable`/`GitNotFoundMessage` in BoundedProcess.cs 5 lines combined; `fixed by 03-1` 4; WR rows `open` 0; IN rows `open` 7; the four new `| 03-1x T1... |` validation rows present; WR-02 row reads deferred with the Deferred Follow-Ups reference.
- `git ls-files` of `src/*/bin`, `obj` and the tests equivalents is empty.
- The fixture harness is covered by the full-suite run; no separate harness invocation was made.

## Decisions Made

- Test namespace `Vdiff.Tests.ChildProcesses` (see key-decisions).
- `FindExecutable` returns `Path.GetFullPath(Path.Join(entry, name))`; for the normalised temp directories the tests use, that equals `Path.Join(entry, name)`.

## Deviations from Plan

### Auto-fixed Issues

**1. [Rule 3 - Blocking] Test namespace**
- **Found during:** Task 1 (writing GitExecutableTests)
- **Issue:** the plan names the namespace `Vdiff.Tests.Process`; `ChildEnvironmentTests.cs` records that this name shadows `System.Diagnostics.Process` for every other test class.
- **Fix:** used `Vdiff.Tests.ChildProcesses`, the namespace the existing sibling already uses.
- **Files modified:** tests/Vdiff.Tests/Process/GitExecutableTests.cs
- **Committed in:** `610bf01`

**2. [TDD protocol] RED commit carries compile stubs in src**
- **Found during:** Task 1 RED
- **Issue:** a RED that only fails to compile is INVALID_RED; the plan accepted a compile failure.
- **Fix:** stubs and the `displayName` parameter went into the RED commit (see TDD Gate Compliance), replaced by the real implementation in `c09e89a`.
- **Files modified:** src/Vdiff.Core/Process/BoundedProcess.cs
- **Committed in:** `610bf01`

**3. [Process] Builds and test runs were not dispatched to a subagent**
- The standing instruction asks for a subagent per build/test run; this executor has no subagent tool, so the runs were done inline with output filtered to the summary lines.

**Total deviations:** 3 (1 blocking-rule, 2 process). **Impact:** none on behaviour or scope.

## Issues Encountered

None. The full suite took 18.5 minutes, longer than the 11 minutes the validation file lists for an earlier baseline.

## Known Stubs

None. The RED-phase stubs were replaced in the GREEN commit.

## Threat Flags

None. No new network endpoint, auth path or trust boundary beyond the plan's T-03-36 (mitigated here) and T-03-37 (accepted: whoever controls PATH controls the job).

## Out of scope, reported to the orchestrator

- `scripts/trace-run.ps1:144` still starts git by bare name through its own `Invoke-Native`. It is the offline trial script, not the pull-request job, and the plan excluded it. Not touched.
- `tests/Vdiff.Tests/Support/SupportTests.cs` still calls `BoundedProcess.Run("git", ...)` directly. That is test code; the source guard covers `src/` only, as the plan specified.

## Next Phase Readiness

WR-05, the WR-04 half of G-03-13 (03-12) and the disposition are closed; WR-02 stays deferred under 03-UAT.md Deferred Follow-Ups. Ready for the orchestrator's post-merge gate (full suite 1393 of 1393 at this plan's HEAD).

## Self-Check: PASSED

Files present: GitExecutableTests.cs, BoundedProcess.cs, GitObjectReader.cs, TreeExporter.cs, 03-REVIEW-DISPOSITION.md, 03-VALIDATION.md. Commits `610bf01`, `c09e89a`, `530b0ac` are ancestors of HEAD.
