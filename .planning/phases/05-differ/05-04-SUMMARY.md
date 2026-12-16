---
phase: 05-differ
plan: "04"
subsystem: diff
tags: [rename, config, git, R-14]
requires:
  - phase: 05-differ
    provides: C# declared namespaces and private per-side declaration evidence from 05-01
provides:
  - Strict base-tree rename profile with independently overridable bounds and weights
  - Reciprocal unique type matches with head identities and effective score evidence
affects: [05-05, 05-06, 05-08]
actuals:
  tokens: 9331
  tasks: 2
  commits: 4
plan_head_before: 0b3bd81fec1978bc7d9d1cac43a8bf05ecba978b
plan_head_after: ab6c415b96fc928a0b7aad586339726a8f632653
tech-stack:
  added: []
  patterns: [base-only typed policy, reciprocal best matching without a score matrix]
key-files:
  created:
    - src/Vdiff.Core/Diff/TypeRenameMatcher.cs
  modified:
    - src/Vdiff.Core/Config/VdiffConfig.cs
    - src/Vdiff.Core/Config/ConfigLoader.cs
    - src/Vdiff.Core/Diff/ModelDiffer.cs
    - src/Vdiff.Core/Pipeline/TracerPipeline.cs
    - tests/Vdiff.Tests/Config/ConfigLoaderTests.cs
    - tests/Vdiff.Tests/Config/ConfigFromBaseTreeTests.cs
    - tests/Vdiff.Tests/Diff/ModelDifferTests.cs
key-decisions: []
patterns-established:
  - Reserve exact identities, then compare precomputed per-side features within language/kind partitions and reject both directions of ties.
requirements-completed: [R-14]
coverage:
  - id: D1
    description: Only the base config can override threshold or weights; malformed, incomplete or out-of-bound profiles fail without outputs or value echoes.
    requirement: R-14
    verification:
      - kind: e2e
        ref: tests/Vdiff.Tests/Config/ConfigFromBaseTreeTests.cs#Phase5_rename_invalid_base_config
        status: pass
    human_judgment: false
  - id: D2
    description: Evidence scoring floors exact integer ratios, respects the effective threshold and emits only reciprocal unique pairs.
    requirement: R-14
    verification:
      - kind: unit
        ref: tests/Vdiff.Tests/Diff/ModelDifferTests.cs#Phase5_type_rename_matching_threshold_boundaries
        status: pass
      - kind: e2e
        ref: tests/Vdiff.Tests/Config/ConfigFromBaseTreeTests.cs#Phase5_type_rename_real_config
        status: pass
    human_judgment: false
duration: about 11 min
completed: 2026-12-16
status: complete
---

# Phase 5 Plan 04: Scored Type Renames Summary

**The differ emits type renames only for reciprocal unique matches under the effective base-tree profile, with the original identity and exact score evidence.**

## Performance

- **Started:** 2026-12-16T11:09:50Z (05-04 entry)
- **Completed:** 2026-12-16T11:20:35Z (final task commit)
- **Duration:** about 11 min
- **Tasks:** 2
- **Files modified:** 8

## Accomplishments

- The typed config distinguishes omitted fields from explicit null or malformed values. Unknown keys and invalid values retain fixed, sanitized categories.
- Both sides share the candidate pool and comparison outcomes; exact keys are consumed first. Same-file and directional Git pairing, including non-primary paths, remain distinct from true namespace and written-base evidence.
- The real CLI emits scores 750 and 650 for default and override profiles, accepts equality, rejects higher thresholds, and ignores invalid head and working-tree config. No extra profile fields are emitted.
- The matcher retains only bests, ties and accepted evidence. Over-budget comparisons fail explicitly rather than producing partial matches.

## Task Commits

1. **Task 1: Validate base-only profile ingress** - `2048dee` (RED), `d3276b4` (GREEN)
2. **Task 2: Score and emit reciprocal type renames** - `b6b1957` (RED), `ab6c415` (GREEN)

## Decisions Made

No scope changes beyond D-05 through D-07. The public diff shape and Git rename controls remain unchanged; existing default-compatible callers use the default profile.

## Deviations from Plan

Used equivalent PowerShell test selectors. The final unit rerun added direct wide-arithmetic and fail-closed resource witnesses to the plan checks.

## Issues Encountered

The config baseline rejected the new key; the matching baseline emitted added and removed rows for accepted pairs. Both failures were confirmed in executed tests before the corresponding implementation commits.

## Verification

- Base config and CLI option gate: 102 passed.
- Matching, Git and real base-config gate: 92 passed, including every rename vector.
- Final `ModelDifferTests` gate after budget refinement: 63 passed. No skips in any gate.

## Self-Check: PASSED

The changes are committed locally. No tracked fixture data, schema files or ratchet edits. Next: 05-05 member and edge classification.
