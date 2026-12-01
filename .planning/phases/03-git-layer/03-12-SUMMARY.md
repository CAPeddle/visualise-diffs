---
phase: 03-git-layer
plan: 12
subsystem: git-layer
tags: [git, branch-name, check-ref-format, pull-request, validation, gap-closure]

requires:
  - phase: 03-git-layer
    provides: "03-10 origin fallback for an absent merge commit, PrAnalysisTests.AbsentCommit and TryResolveCommit"
provides:
  - "GitObjectReader.IsValidBranchName: git check-ref-format --branch rules as a pure function"
  - "PrContext and ResolveRemoteBranch share that one validator, so any name git accepts is accepted"
  - "End-to-end PR runs into release/1.0+hotfix through the merge commit and the origin fallback"
affects: [03-13, phase-03-verification]

actuals:
  tokens: 14000
  tasks: 2
  commits: 3
plan_head_before: b5972b566b9ca4da8c7126b899b1df86b0ddcfc2
plan_head_after: 0b9c704fae2587cb5727dc341cd61037373b06c5

tech-stack:
  added: []
  patterns:
    - "One pure validator owns a pipeline-variable rule and every consumer calls it (no second allow-list)"

key-files:
  created: []
  modified:
    - src/Vdiff.Core/Git/GitObjectReader.cs
    - src/Vdiff.Core/Ado/PrContext.cs
    - tests/Vdiff.Tests/Ado/PrAnalysisTests.cs
    - tests/Vdiff.Tests/Ado/PrContextTests.cs
    - tests/Vdiff.Tests/Git/MergeBaseTests.cs

key-decisions:
  - "Target branch is validated by git's own branch-name rules (T-03-34 supersedes T-03-21's shape regex for this variable); no strict set is kept, so D-17 needs no accepted-limit note"
  - "Refused names stay fail-closed with the fixed variable-named message that never echoes the value (D-15, T-03-22, T-03-35)"

requirements-completed: [R-01]

coverage:
  - id: D1
    description: "A PR targeting release/1.0+hotfix runs to exit 0 through the merge commit and through the origin fallback"
    requirement: R-01
    verification:
      - kind: integration
        ref: "tests/Vdiff.Tests/Ado/PrAnalysisTests.cs#A_pull_request_into_a_target_branch_with_a_plus_in_its_name_runs_through_the_merge_commit"
        status: pass
      - kind: integration
        ref: "tests/Vdiff.Tests/Ado/PrAnalysisTests.cs#A_pull_request_into_a_target_branch_with_a_plus_in_its_name_runs_through_the_origin_fallback"
        status: pass
    human_judgment: false
  - id: D2
    description: "Every name git refuses is refused before any git call without echoing it; every name git accepts is accepted by PrContext and resolvable by ResolveRemoteBranch"
    requirement: R-01
    verification:
      - kind: unit
        ref: "tests/Vdiff.Tests/Ado/PrContextTests.cs#Broken / Branch_names_git_accepts_are_accepted"
        status: pass
      - kind: unit
        ref: "tests/Vdiff.Tests/Git/MergeBaseTests.cs#A_remote_branch_with_a_name_git_accepts_resolves"
        status: pass
    human_judgment: false

duration: 75min
completed: 2026-12-01
status: complete
---

# Phase 3 Plan 12: Branch-name validation by git's rules Summary

**One pure `GitObjectReader.IsValidBranchName` (git check-ref-format --branch) replaces the ASCII allow-list in both PrContext and ResolveRemoteBranch, so a PR into `release/1.0+hotfix` now exits 0 while names git refuses still fail closed.**

## Performance

- **Duration:** about 75 min (start time not recorded; includes a 17 min full-suite run)
- **Completed:** 2026-12-01
- **Tasks:** 2
- **Files modified:** 5

## Accomplishments

- `IsValidBranchName` refuses: empty, `@`, `HEAD`, leading `-`, leading or trailing `/`, `//`, trailing `.`, `..`, `@{`, control characters and DEL, space, `~ ^ : ? * [` and backslash, unpaired UTF-16 surrogates, and any component starting with `.` or ending `.lock`. Everything else, non-ASCII letters included, is accepted.
- `PrContext.IsValidTargetBranch` is now the `refs/heads/` prefix check plus that function; the `TargetBranchPattern` generated regex is deleted. `ResolveRemoteBranch` calls the same function and throws the fixed text "the target branch name is not a valid git branch name".
- Two end-to-end PR runs into `release/1.0+hotfix` (merge-commit path and origin-fallback path) exit 0 with the expected head and base commits.
- Unit tables pin the rules: 13 new refused rows, 5 control/surrogate values in the NUL fact, 8 accepted rows, 4 resolvable remote names, 3 new refused names in MergeBaseTests.

## Task Commits

1. **Task 1 RED: failing PR tests** - `3f53e1d` (test) — both new PrAnalysisTests failed at the base with `vdiff: System.PullRequest.TargetBranch (S...` on stderr, the planned assertion (`Assert.Equal("", stderr)` on the malformed-variable message), 2 failed / 10 passed, not a build or discovery error.
2. **Task 1 GREEN: validator and both callers** - `ebc29f6` (feat); also removes the `refs/heads/x;y` row from Broken()
3. **Task 2: unit tables** - `0b9c704` (test)

**Plan metadata:** the commit that adds this SUMMARY (docs).

## Files Created/Modified

- `src/Vdiff.Core/Git/GitObjectReader.cs` - `IsValidBranchName`; `ResolveRemoteBranch` uses it
- `src/Vdiff.Core/Ado/PrContext.cs` - `IsValidTargetBranch` delegates; regex removed; TargetBranch parameter doc updated
- `tests/Vdiff.Tests/Ado/PrAnalysisTests.cs` - two end-to-end facts
- `tests/Vdiff.Tests/Ado/PrContextTests.cs` - Broken() rows, NUL-fact values, accepted theory
- `tests/Vdiff.Tests/Git/MergeBaseTests.cs` - accepted-name theory, three refused rows

## Decisions Made

- Followed the plan: git's rules decide, in one function. Control characters and lone surrogates are kept out of theory data and tested in the existing fact, as planned.

## TDD Gate Compliance

RED (`3f53e1d`) precedes GREEN (`ebc29f6`) for Task 1; the RED evidence was inspected by hand (the run output shows the two target tests failing on the stderr assertion with the TargetBranch-malformed message). `gsd_run check tdd-red-evidence` was not run: no record file was built, the test runner here is xunit/dotnet which has no supported adapter among those listed. Task 2 is a table-pinning task over a validator that Task 1 already implemented, so its new rows passed on first run (no separate RED); the plan expected this (a failing row would point at a validator bug). No REFACTOR commit.

## Deviations from Plan

None - plan executed exactly as written. One execution-environment note: the plan's executor notes ask for build and test runs to be dispatched to a subagent, but this agent has no subagent-dispatch tool, so the runs were done inline with output filtered to the summary lines.

## Issues Encountered

None. The full-suite run takes about 17 minutes in this worktree.

## Verification

- Task 1 filter (PrAnalysisTests, PrContextTests, MergeBaseTests): 133 passed (12 + 95 + 26, as planned).
- Task 2 filter (adds PrSkipTests, DraftLookupTests): 208 passed = 116 + 33 + 12 + 11 + 36, as planned.
- Full suite `dotnet test tests/Vdiff.Tests/Vdiff.Tests.csproj --nologo --filter "Category!=MermaidCli"`: **Passed 1384, Failed 0, Total 1384** — baseline 1355 + 29 (PrContextTests +20, MergeBaseTests +7, PrAnalysisTests +2), matching the plan's reconciliation figure.
- Acceptance greps: IsValidBranchName in GitObjectReader.cs 3 (>=2), `GitObjectReader.IsValidBranchName` in PrContext.cs 2 (>=1), `TargetBranchPattern` 0, "not a plain branch name" 0, `release/1.0+hotfix` in PrAnalysisTests.cs 3 (>=2).
- No bin/obj files tracked (`git ls-files` over the four globs printed nothing).
- Not run separately: the fixture-harness report of the five fixtures (offline mode untouched; covered by the full suite).

## Known Stubs

None.

## Threat Flags

None. T-03-34 and T-03-35 mitigations are implemented as planned; no new surface.

## Next Phase Readiness

03-13 (WR-05 half and the review disposition) can run; it edits `GitObjectReader.cs` after this plan.

## Self-Check: PASSED

- Modified files present on disk; commits `3f53e1d`, `ebc29f6`, `0b9c704` are ancestors of HEAD.

---
*Phase: 03-git-layer*
*Completed: 2026-12-01*
