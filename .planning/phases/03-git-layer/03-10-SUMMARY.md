---
phase: 03-git-layer
plan: 10
subsystem: git
tags: [git, pr-mode, merge-base, gap-closure]
requires:
  - phase: 03-git-layer
    provides: ComparisonResolver, GitObjectReader (plans 03-01 to 03-09)
provides:
  - GitObjectReader.TryResolveCommit (null when git finds no commit)
  - optional merge-commit lookup in ComparisonResolver.ResolvePullRequest
  - PrAnalysisTests.AbsentCommit shared constant (used by 03-12)
affects: [03-12]
tech-stack:
  added: []
  patterns: [optional lookup via Try-method, ResolveCommit built on TryResolveCommit]
key-files:
  created: []
  modified:
    - src/Vdiff.Core/Git/GitObjectReader.cs
    - src/Vdiff.Core/Git/ComparisonResolver.cs
    - tests/Vdiff.Tests/Ado/PrAnalysisTests.cs
    - tests/Vdiff.Tests/Git/MergeBaseTests.cs
    - .planning/phases/03-git-layer/03-CONTEXT.md
key-decisions:
  - "An absent Build.SourceVersion merge commit falls back to refs/remotes/origin/<target>; the base is then not pinned across re-runs of one build (D-17 amended 2026-11-30, UAT G-03-11)"
  - "Only 'no such commit' is optional; shadowed abbreviations and malformed output still throw (T-03-30)"
requirements-completed: [R-01]
duration: about 25 min active (plus a 15 min full-suite run)
completed: 2026-12-01
status: complete
commits: 3
plan_head_before: c419db4ef4cffaff57ab5eb9d6e7f4295961815d
plan_head_after: b1765c7
actuals:
  tokens: 9000
  tasks: 2
  commits: 3
coverage:
  - deliverable: "Absent merge commit in a complete clone falls back to origin/target and exits 0"
    verification:
      - kind: test
        ref: "tests/Vdiff.Tests/Ado/PrAnalysisTests.cs#A_merge_commit_that_is_absent_from_a_complete_clone_falls_back_to_the_origin_ref_of_the_target"
        status: pass
    human_judgment: false
  - deliverable: "Absent merge commit without origin ref exits 1 with NoTargetTipMessage; shallow clone gets the fetchDepth message"
    verification:
      - kind: test
        ref: "tests/Vdiff.Tests/Git/MergeBaseTests.cs#A_shallow_clone_without_the_merge_commit_and_without_an_origin_ref_for_the_target_gets_the_fetch_depth_message"
        status: pass
      - kind: test
        ref: "tests/Vdiff.Tests/Ado/PrAnalysisTests.cs#A_merge_commit_that_is_absent_and_no_origin_ref_fail_with_the_no_target_tip_message"
        status: pass
    human_judgment: false
  - deliverable: "Shadowed abbreviation still fails; D-17 and class comment record the unpinned base"
    verification:
      - kind: test
        ref: "tests/Vdiff.Tests/Git/MergeBaseTests.cs#A_build_source_version_shadowed_by_a_branch_name_fails_and_does_not_fall_back"
        status: pass
    human_judgment: false
---

# Phase 3 Plan 10: Absent merge commit falls back to origin/target Summary

A `Build.SourceVersion` merge commit missing from a complete clone no longer aborts a PR run: the lookup is optional through the new `GitObjectReader.TryResolveCommit`, and the tip comes from `refs/remotes/origin/<target>`.

## Accomplishments

- `TryResolveCommit` returns null for "git found no commit"; `ResolveCommit` is now built on it with its messages unchanged. Malformed input, non-full-id output and shadowed abbreviations still throw.
- `ComparisonResolver.ResolvePullRequest` skips the second-parent check when the merge commit is absent and goes to `ResolveRemoteBranch`. A present merge commit keeps the D-17 check as before; an absent head keeps its old failures.
- `NoTargetTipMessage` reworded to mention "not in the clone"; class comment and D-17 in 03-CONTEXT.md state that the base is not pinned across re-runs of one build in this case.
- Six new tests: two end-to-end (`PrAnalysisTests`, with `internal const AbsentCommit`) and four resolver rows (`MergeBaseTests`: origin fallback equal to the present-merge comparison, no origin, shallow, shadowed abbreviation).

## Task Commits

| Task | Commit | Content |
|------|--------|---------|
| 1 RED | 63bfc66 | `test(03-10)`: two end-to-end facts, failing at HEAD with the "does not name a commit" message |
| 1 GREEN | 213c22d | `feat(03-10)`: TryResolveCommit and the optional lookup |
| 2 | b1765c7 | `test(03-10)`: four resolver rows, reworded message, class comment, D-17 amendment |

## Verification

- Full suite `--filter "Category!=MermaidCli"`: Failed 0, Passed 1352, Total 1352 (1346 from 03-09 plus 6 new).
- Per-class totals (`--list-tests`): MergeBaseTests 26. PrAnalysisTests 10 and IncompleteCloneTests 5 were confirmed through the filtered run (37 = 10 + 22 + 5 before the four resolver rows; 1352 total reconciles with the expected 1346 + 6).
- Acceptance greps: TryResolveCommit 2 lines in GitObjectReader, 1 in ComparisonResolver; `reader.ResolveCommit(sourceVersion)` gone; "not pinned across re-runs" on one line in both files; `G-03-11` once in 03-CONTEXT.md.
- No bin/ or obj/ files tracked.

## Deviations from Plan

None - plan executed exactly as written. The RED commit was made separately from the GREEN commit (per the TDD reference); the plan's task 1 allowed this. The four MergeBaseTests rows passed on their first run, as the plan anticipated. One small local edit: `IReadOnlyList<string> parents = merge is null ? [] : ...` uses an explicit type because `var` cannot infer the collection expression.

## Known Stubs

None.

## Threat Flags

None. T-03-30 is mitigated as planned (only not-found is optional; the shadowed row proves it). T-03-31 is accepted and recorded in D-17.

## Notes for the orchestrator

- The count in `commits:` is the three production commits; the SUMMARY commit follows it.
- STATE.md and ROADMAP.md were not touched (worktree mode).
- `03-CONTEXT.md` is CRLF in this working copy and LF in the index; the Edit kept it uniform and the commit shows only the added lines.

## Self-Check: PASSED

Files exist (GitObjectReader.cs, ComparisonResolver.cs, PrAnalysisTests.cs, MergeBaseTests.cs, 03-CONTEXT.md); commits 63bfc66, 213c22d, b1765c7 are on this branch.
