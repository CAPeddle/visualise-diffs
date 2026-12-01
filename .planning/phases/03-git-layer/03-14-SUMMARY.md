---
phase: 03-git-layer
plan: 14
subsystem: git-layer
tags: [git, rev-parse, exit-codes, pr-mode, gap-closure, wr-06, t-03-30]

requires:
  - phase: 03-git-layer
    provides: "03-10 optional merge-commit lookup (TryResolveCommit), IsShallow/ParentsOf/MergeBases failure pattern"
provides:
  - "TryResolveCommit returns null only on rev-parse exit 1 or empty output; any other non-zero exit throws git's message"
  - "SyntheticRepo.CorruptLooseObject test fixture"
  - "WR-06 recorded fixed, T-03-30 closed, T-03-38 accepted (AR-03-06), 03-SECURITY.md verified with threats_open 0"
affects: [phase-03-verification, phase-08, phase-09]

actuals:
  tokens: 13000
  tasks: 3
  commits: 4

plan_head_before: ee774e3770338f49b65342dd686d22f31495cc73
plan_head_after: 7489cd97f6dae0fc401604f1300f02f8efb6dd3e

tech-stack:
  added: []
  patterns:
    - "rev-parse --verify --quiet: exit 1 is the only 'absent' answer; every other non-zero exit is a git failure reported with git's stderr tail"

key-files:
  created: []
  modified:
    - src/Vdiff.Core/Git/GitObjectReader.cs
    - src/Vdiff.Core/Git/ComparisonResolver.cs
    - tests/Vdiff.Tests/Support/SyntheticRepo.cs
    - tests/Vdiff.Tests/Ado/PrAnalysisTests.cs
    - tests/Vdiff.Tests/GitObjectReaderTests.cs
    - tests/Vdiff.Tests/Git/MergeBaseTests.cs
    - .planning/phases/03-git-layer/03-REVIEW-DISPOSITION.md
    - .planning/phases/03-git-layer/03-SECURITY.md
    - .planning/phases/03-git-layer/03-VALIDATION.md

key-decisions:
  - "Only rev-parse exit 1 (or exit 0 with empty output) is an absent commit; any other non-zero exit throws Failure(\"rev-parse\", result), so a corrupt or unreadable repository can never trigger the origin/<target> fallback"
  - "ResolveCommit body unchanged: it inherits the mapping through TryResolveCommit, and its absent-id and shallow messages stay byte for byte"

requirements-completed: [R-01]

coverage:
  - id: D1
    description: "A PR run whose Build.SourceVersion lookup fails inside git (exit 128) exits 1 with git's message, writes nothing, leaves the repository unchanged and does not take the origin/<target> fallback"
    requirement: "R-01"
    verification:
      - kind: integration
        ref: "tests/Vdiff.Tests/Ado/PrAnalysisTests.cs#A_merge_commit_that_git_cannot_read_fails_the_run_with_gits_message_and_does_not_fall_back_to_the_origin_ref"
        status: pass
      - kind: unit
        ref: "tests/Vdiff.Tests/Git/MergeBaseTests.cs#A_merge_commit_git_cannot_read_fails_with_gits_message_even_with_an_origin_ref"
        status: pass
    human_judgment: false
  - id: D2
    description: "TryResolveCommit's exit-code boundary is pinned: exit 1 gives null (absent id, abbreviation, blob id), exit 128 throws git's message (corrupt object, not a repository); existing messages unchanged"
    requirement: "R-01"
    verification:
      - kind: unit
        ref: "tests/Vdiff.Tests/GitObjectReaderTests.cs#TryResolveCommit_*"
        status: pass
    human_judgment: false
  - id: D3
    description: "WR-06 recorded fixed in 03-REVIEW-DISPOSITION.md, T-03-30 closed and T-03-38 accepted in 03-SECURITY.md, one 03-14 validation row"
    verification: []
    human_judgment: true
    rationale: "Planning-document edits are checked by grep acceptance criteria, not by a test; the owner confirms the closure wording"

duration: 75min
completed: 2026-12-01
status: complete
---

# Phase 03 Plan 14: Close review WR-06 / threat T-03-30 Summary

**A merge commit that git cannot read now fails the PR run with git's own message instead of silently switching the base to origin/<target>: TryResolveCommit treats only rev-parse exit 1 as an absent commit.**

## Performance

- **Duration:** about 75 min (the full suite alone ran 18 m 35 s)
- **Tasks:** 3
- **Files modified:** 9

## Accomplishments

- `GitObjectReader.TryResolveCommit` returns null only for `rev-parse --verify --quiet` exit 1 or exit 0 with empty output. Any other non-zero exit throws `git rev-parse failed (exit N): <stderr tail>`, the same Failure text `IsShallow`, `ParentsOf` and `MergeBases` use.
- `ResolveCommit` and `ComparisonResolver.ResolvePullRequest` are untouched in logic; the head, the offline base and head, and the merge-commit lookup all inherit the mapping. Absent-id, shallow, no-tip and shadowed messages are unchanged (no existing assertion edited: 0 deleted lines in every touched test file).
- Five new tests pin the contract end to end (PrAnalysisTests, MergeBaseTests) and at the unit level (three GitObjectReaderTests facts, including exit 128 in a directory that is not a repository).
- WR-06 recorded fixed (open count 9), T-03-30 closed with file:line and test evidence, T-03-38 accepted as AR-03-06, 03-SECURITY.md `status: verified`, `threats_open: 0`, one 03-14 validation row.

## Task Commits

1. **Task 1: unreadable merge commit fails the run (tracer, TDD)**
   - RED `74b6924` (test): new PrAnalysisTests fact plus `SyntheticRepo.CorruptLooseObject`
   - GREEN `3404ee3` (fix): `TryResolveCommit` exit-code mapping and the two comment updates
2. **Task 2: pin the exit-code contract and the resolver row** - `6d66191` (test)
3. **Task 3: WR-06 fixed, T-03-30 closed, validation row** - `7489cd9` (docs)

**Plan metadata:** the SUMMARY commit follows this file (it is not counted in `actuals.commits`, which was measured before it was written).

## TDD Gate Compliance

- **RED:** `PrAnalysisTests.A_merge_commit_that_git_cannot_read_fails_the_run_with_gits_message_and_does_not_fall_back_to_the_origin_ref` failed at HEAD `ee774e3` on the exit-code assertion, `Assert.Equal() Failure: Values differ, Expected: 1, Actual: 0`: `TryResolveCommit` turned git's exit 128 into null, the origin ref supplied the tip and the run exited 0. That is the planned defect, on the target test, for the intended reason. Semantic assessment: valid RED (target executed and failed on the planned assertion; no compile, fixture or unrelated failure). `gsd_run check tdd-red-evidence` was not run: its supported report formats (TAP, JUnit XML, swift-testing, unittest, go test) do not include the xunit console output this project uses, so the RED verdict rests on the unmodified console failure and the semantic check above.
- **GREEN:** after `3404ee3` the same fact passes and the filtered run (PrAnalysisTests, MergeBaseTests, IncompleteCloneTests, PrSkipTests) printed `Passed! - Failed: 0, Passed: 62, Total: 62` (13 + 33 + 5 + 11).
- **REFACTOR:** none needed.

## Verification

- Task 1 filter: 62 passed, 0 failed.
- Task 2 filter (adds GitObjectReaderTests and TracerEndToEndTests): 132 passed, 0 failed.
- Full suite (`--filter "Category!=MermaidCli"`): **Passed 1398, Failed 0, Total 1398** (1393 + 5, as expected). Duration 18 m 35 s.
- Per-class totals measured with `--list-tests` (before to after): PrAnalysisTests 12 to 13, MergeBaseTests 33 to 34, GitObjectReaderTests 62 to 65, IncompleteCloneTests 5 to 5, PrSkipTests 11 to 11. TracerEndToEndTests 4 (unchanged).
- Task 1 and 2 acceptance greps all pass. Task 3 acceptance greps all pass except one count, see Deviations.
- No build output tracked by git; line endings of every touched file uniform (the three planning files are CRLF in this working copy with CR count equal to LF count; the source and test files are LF with CR count 0).
- cargo test and the fixture harness were not run; this plan changes no extractor, fixture or output path and the C# suite exercises the five fixtures through TracerEndToEndTests (passed).

## Files Created/Modified

- `src/Vdiff.Core/Git/GitObjectReader.cs` - `TryResolveCommit` exit-1-only null, throw on other non-zero exit; summaries name WR-06
- `src/Vdiff.Core/Git/ComparisonResolver.cs` - comments only: a git failure on the merge-commit lookup fails the run (WR-06)
- `tests/Vdiff.Tests/Support/SyntheticRepo.cs` - `CorruptLooseObject(oid)`
- `tests/Vdiff.Tests/Ado/PrAnalysisTests.cs`, `tests/Vdiff.Tests/GitObjectReaderTests.cs`, `tests/Vdiff.Tests/Git/MergeBaseTests.cs` - five new facts
- `.planning/phases/03-git-layer/03-REVIEW-DISPOSITION.md`, `03-SECURITY.md`, `03-VALIDATION.md` - WR-06 / T-03-30 / T-03-38 records and the validation row

## Decisions Made

None beyond the plan. The exit-0-with-empty-stdout branch still returns null and is confirmed by reading the method (no real git produces it), as the plan's backstop truth states.

## Deviations from Plan

### Plan-internal inconsistencies

**1. [Plan defect - acceptance count] `grep -c -F '| T-03-38 |' 03-SECURITY.md` returns 2, not 1**
- **Found during:** Task 3
- **Issue:** The plan prescribes both the register row `| T-03-38 | Information disclosure | ...` and the Accepted Risks Log row `| AR-03-06 | T-03-38 | ...`; the second also contains the substring `| T-03-38 |`, so the criterion's expected 1 cannot hold when both prescribed rows are present. The existing AR-03-01 / T-03-31 pair has the same shape.
- **Fix:** none; both prescribed rows were added verbatim as specified. The register has exactly one T-03-38 row (the line beginning `| T-03-38 |`).
- **Files modified:** none

**2. [Plan defect - line endings] Planning files are CRLF, not LF**
- **Found during:** Task 3
- **Issue:** The plan says 03-REVIEW-DISPOSITION.md and 03-SECURITY.md are LF; in this working copy all three files are CRLF (committed content is LF under `core.autocrlf=true`).
- **Fix:** Edit kept each file uniform; verified CR count equals LF count in all three. No mixed endings.

### Auto-fixed Issues

None.

**Total deviations:** 0 auto-fixed, 2 plan-internal inconsistencies noted. **Impact:** none on behaviour or on the closure of WR-06.

## Authentication Gates

None.

## Known Stubs

None. No stub, TODO or placeholder was added.

## Threat Flags

None. The only new surface is git's stderr tail in the existing Failure text, which is the plan's own T-03-38 (accepted as AR-03-06).

## Issues Encountered

- The worktree sandbox refused several compound Bash commands (loops, `&&` chains) naming git paths; they were split into plain single commands. No effect on results.
- Ambiguous abbreviations and the Linux leg of git's exit contract remain unprobed, as the plan flagged; the unit rows pin both codes so a git that answers differently turns them red.

## Next Phase Readiness

Phase 3 has no open gap or open threat: WR-06 is fixed, T-03-30 is closed, `threats_open: 0`. STATE.md and ROADMAP.md were not touched, per the parallel-execution contract; the orchestrator owns those writes.

## Self-Check: PASSED

- Files present: GitObjectReader.cs, ComparisonResolver.cs, SyntheticRepo.cs, PrAnalysisTests.cs, GitObjectReaderTests.cs, MergeBaseTests.cs, the three planning files.
- Commits present on this branch: `74b6924`, `3404ee3`, `6d66191`, `7489cd9`.
