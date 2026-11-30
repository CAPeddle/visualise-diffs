---
phase: 03-git-layer
plan: 11
subsystem: output
tags: [output-writer, skip-json, out-directory, gap-closure, csharp, xunit]

requires:
  - phase: 03-git-layer
    provides: "OutputWriter.WriteAll / WriteSkip, SkipFile (D-16), CliApp.Skip, PrSkipTests harness"
provides:
  - "OutputWriter.RemoveIfPresent: deletes one fixed name by the held path"
  - "WriteAll removes a stale skip.json before its first write"
  - "WriteSkip removes the six run files before writing skip.json"
  - "Three new PrSkipTests cases and a tightened draft-then-shallow case"
affects: [08-pipeline-task, 09-publishing]

actuals:
  tokens: 3500
  tasks: 2
  commits: 4
plan_head_before: c419db4ef4cffaff57ab5eb9d6e7f4295961815d
plan_head_after: 28c60ceddda2bd3421b75f97ddbbdcdcb00f67a1

tech-stack:
  added: []
  patterns:
    - "Each output mode owns the fixed names of --out: remove the other mode's files before writing"

key-files:
  created: []
  modified:
    - src/Vdiff.Core/Output/OutputWriter.cs
    - src/Vdiff.Core/Cli/CliApp.cs
    - tests/Vdiff.Tests/Ado/PrSkipTests.cs

key-decisions:
  - "Owner option (a) (2026-11-30, UAT test 12): each mode owns the directory; no skip.json beside a full result, no run files beside skip.json"
  - "RemoveIfPresent uses File.Delete: removes a link's directory entry only; a directory at a fixed name throws and the run ends in exit 1 (fails closed, no recursive delete)"

patterns-established:
  - "Removal touches only OutputWriter.FileNames and SkipFile.FileName, by the held path (T-01-43)"

requirements-completed: [R-04]

coverage:
  - id: D1
    description: "A full run into an --out holding skip.json ends with the six run files and no skip.json"
    requirement: R-04
    verification:
      - kind: unit
        ref: "tests/Vdiff.Tests/Ado/PrSkipTests.cs#A_full_run_after_a_skip_into_the_same_out_directory_leaves_the_run_files_and_no_skip_json"
        status: pass
    human_judgment: false
  - id: D2
    description: "A skip into an --out holding the six run files ends with skip.json only"
    requirement: R-04
    verification:
      - kind: unit
        ref: "tests/Vdiff.Tests/Ado/PrSkipTests.cs#A_fork_skip_after_a_full_run_into_the_same_out_directory_leaves_skip_json_only"
        status: pass
    human_judgment: false
  - id: D3
    description: "Hard links planted at the run file names lose only their entry; their targets are unchanged"
    requirement: R-04
    verification:
      - kind: unit
        ref: "tests/Vdiff.Tests/Ado/PrSkipTests.cs#A_fork_skip_removes_hard_links_planted_at_the_run_file_names_and_leaves_their_targets_unchanged"
        status: pass
    human_judgment: false
  - id: D4
    description: "A run that exits 1 before the write leaves --out exactly as it was, including a stale skip.json (T-01-28)"
    requirement: R-04
    verification:
      - kind: unit
        ref: "tests/Vdiff.Tests/Ado/PrSkipTests.cs#A_draft_on_a_depth_one_checkout_is_skipped_and_a_non_draft_on_it_fails_with_the_fetch_depth_message"
        status: pass
    human_judgment: false

duration: 75min
completed: 2026-12-01
status: complete
---

# Phase 3 Plan 11: Reused --out cleanup (G-03-12) Summary

**OutputWriter now removes the other mode's fixed-name files before writing, so after an exit-0 run `--out` holds either the six run files or `skip.json`, never both.**

## Performance

- **Duration:** about 75 min (most of it the 15 min full suite plus UAT-sized test runs)
- **Tasks:** 2
- **Files modified:** 3

## Accomplishments

- `OutputWriter.RemoveIfPresent(outDir, fileName)` deletes one fixed name by the held path; `WriteAll` calls it for `skip.json` before its first write, `WriteSkip` calls it for every name in `FileNames` before writing `skip.json`.
- Three new `PrSkipTests` facts (full after skip, skip after full, hard links planted at the six run names) and the draft-then-shallow fact reworked: the hand deletion of the earlier `skip.json` is gone, replaced by an assertion that a failed run leaves `--out` byte-identical.
- `CliApp` comments updated (class summary no longer counts five files; `Skip` comment cites G-03-12). No logic change.

## Task Commits

1. **Task 1 (tracer, TDD): full run after a skip**
   - RED `f3da221` (test)
   - GREEN `7605833` (feat)
2. **Task 2 (TDD): skip after a full run, planted links, failed run untouched**
   - RED `abcdec1` (test)
   - GREEN `28c60ce` (feat)

**Plan metadata:** the docs commit that carries this SUMMARY.

## TDD Gate Compliance

- **Task 1 RED:** `A_full_run_after_a_skip_into_the_same_out_directory_...` failed on the planned assertion (Expected the six run files; Actual listed `skip.json`). Target ran and failed at PrSkipTests.cs line 165. Semantic assessment: fails for the intended reason (stale skip.json survives), not a compile or fixture fault.
- **Task 2 RED:** the two new target tests failed on the planned assertion (Expected `["skip.json"]`; Actual listed the six stale run files). The reworked draft-then-shallow fact already passed at HEAD (a failed run never wrote), so it is a pin, not a RED driver. Semantic assessment: intended reason.
- `gsd_run check tdd-red-evidence` was not run: the plan is `type: execute`, no `workflow.tdd_mode` gate record was requested, and no `.gsd/tdd-evidence` record was written. RED evidence is the console output above.
- GREEN commits follow their RED commits; no REFACTOR commit.

## Verification

- Task 1 filter (PrSkipTests, AliasedOutTests, TracerEndToEndTests): Failed 0, Passed 48 of 48.
- Task 2 filter (PrSkipTests, AliasedOutTests, DraftLookupTests): Failed 0, Passed 82 of 82.
- Plan-level `Category!=MermaidCli`: Failed 0, Passed 1349, Total 1349. Reconciles with 1346 (03-09 SUMMARY) plus 3 new tests. This worktree did not contain 03-10's changes.
- `--list-tests` PrSkipTests: 11 (8 + 3), as planned. DraftLookupTests and AliasedOutTests totals were not changed by this plan (their tests ran green in the filters above).
- Acceptance greps: `RemoveIfPresent` count 3, `RemoveIfPresent(held.Path, SkipFile.FileName)` 1, `RemoveIfPresent(held.Path, name)` 1, hand-deletion line 0, `G-03-12` in CliApp 1, "write the five files" 0.
- `git ls-files` for tracked bin/obj under src and tests: empty.

## Decisions Made

None beyond the plan. `RemoveIfPresent` is a plain `File.Delete` as specified; a directory at a fixed name throws `UnauthorizedAccessException` and CliApp turns it into exit 1.

## Deviations from Plan

**1. [Process] Build and test runs were not dispatched to a subagent**
- **Found during:** Tasks 1 and 2 and plan verification
- **Issue:** The plan's executor notes (user standing instruction) say to dispatch builds and test runs to a subagent. This executor had no Agent tool available.
- **Fix:** Ran `dotnet test` inline and read only the summary line and failing test names.
- **Impact:** None on results.

**2. [Process] Plan commit ledger written by hand**
- **Found during:** Task 1 RED commit
- **Issue:** The ledger command was refused by the sandbox as too complex a git form, so the first commit ran without it.
- **Fix:** Wrote `gsd-plan-head-before-03-11` into the worktree git dir with the known base `c419db4`; `commits: 4` was then measured with `git rev-list --count c419db4..HEAD`.

**Total deviations:** 2 (both process, no code impact).

## Issues Encountered

None in the code. A first-attempt compound git command was refused by the sandbox; re-run as separate commands.

## Note for Phase 8 and Phase 9 consumers (residual, accepted: T-03-33)

A run that exits 1 before the write leaves `--out` exactly as it was (T-01-28). A `skip.json` from an earlier run therefore survives a failed full run, and run files from an earlier full run survive a failed skip. **Read the exit code first, and read `skip.json` only on exit 0.** After an exit-0 run, the presence of `skip.json` is a reliable skip signal (D-16).

## Known Stubs

None.

## Threat Flags

None. The only new filesystem operation is deletion of the fixed names inside the held directory (covered by T-03-32).

## Next Phase Readiness

G-03-12 is closed. No blockers. 03-10 (merge-commit lookup) is independent and touches no file here.

## Self-Check: PASSED

- Files modified exist: OutputWriter.cs, CliApp.cs, PrSkipTests.cs.
- Commits `f3da221`, `7605833`, `abcdec1`, `28c60ce` are ancestors of HEAD.

---
*Phase: 03-git-layer*
*Completed: 2026-12-01*
