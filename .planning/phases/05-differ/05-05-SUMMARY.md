---
phase: 05-differ
plan: "05"
subsystem: diff
tags: [member-renames, edge-diff, R-13, R-14]
requires:
  - phase: 05-differ
    provides: Valid resolved base targets, C++ constructor kinds and accepted reciprocal type pairs
provides:
  - Per-owner member renames from unique name-independent declaration shapes
  - All edge states and counts over the canonical identity with accepted base endpoints remapped
affects: [05-06, 05-08, 05-09]
actuals:
  tokens: 10586
  tasks: 2
  commits: 4
plan_head_before: c046c1f57837d947d6dfadc60bf5fecfac3ad7e7
plan_head_after: 02fb49ebfc885150d76527f40b6e4238e80983cf
tech-stack:
  added: []
  patterns: [unique signature groups, canonical edge join with resolved side evidence]
key-files:
  created:
    - src/Vdiff.Core/Diff/MemberRenameMatcher.cs
    - src/Vdiff.Core/Diff/EdgeDiffer.cs
  modified:
    - src/Vdiff.Core/Diff/ModelDiffer.cs
    - tests/Vdiff.Tests/Diff/ModelDifferTests.cs
    - tests/Vdiff.Tests/TracerEndToEndTests.cs
key-decisions: []
patterns-established:
  - Exact member keys take precedence over unique name-independent shapes; only pair members within a matched type.
  - Normalize resolved base endpoints with accepted type pairs before edge identity comparison, while preserving the written name and member key.
requirements-completed: [R-13, R-14]
coverage:
  - id: D1
    description: Unique compatible members rename with head and old identity; ambiguous, unrelated, incompatible and exact-key controls keep their other states.
    requirement: R-14
    verification:
      - kind: e2e
        ref: tests/Vdiff.Tests/TracerEndToEndTests.cs#Phase5_member_rename_real_pipeline
        status: pass
    human_judgment: false
  - id: D2
    description: Normalized edge joins give the correct states, omitted side fields and counts through real extraction.
    requirement: R-13
    verification:
      - kind: unit
        ref: tests/Vdiff.Tests/Diff/ModelDifferTests.cs#Phase5_edge_state_matrix_uses_full_identity_and_canonical_representatives
        status: pass
      - kind: e2e
        ref: tests/Vdiff.Tests/TracerEndToEndTests.cs#Phase5_edge_real_resolution_change
        status: pass
    human_judgment: false
duration: about 24 min
completed: 2026-12-16
status: complete
---

# Phase 5 Plan 05: Member and Edge States Summary

**Matched owners now report unique member renames, and diff edges distinguish endpoint renames from actual changes in resolution.**

## Performance

- **Started:** 2026-12-16T11:21:40Z (05-05 entry)
- **Completed:** 2026-12-16T11:45:50Z (broad plan gate)
- **Duration:** about 24 min
- **Tasks:** 2
- **Files modified:** 5

## Accomplishments

- Member matching anchors the written declarator to the emitted key and parameter list. It keeps C# arity and interface qualification, respects C++ trailing qualifiers and return text, and does not mistake constructor names for types.
- Exact keys win; a unique compatible pair uses the head key, the old key and both attribute sides. Ambiguous groups, incompatible signatures and movements between distinct owners remain unpaired.
- Edges join after mapping base `from` and resolved `to` through accepted type renames. Resolution changes win over endpoint renames; duplicate representatives and serialized order remain deterministic.
- In the real CLI, an inline rename outranks hunk overlap, an ambiguous C++ base reference loses only its resolved target, and Fixture A reports exactly the new resolved Widget-to-Gadget edge.

## Task Commits

1. **Task 1: Emit unique compatible member renames** - `834b68c` (RED), `7f9c3ed` (GREEN)
2. **Task 2: Compare normalized edges** - `c768866` (RED), `02fb49e` (GREEN)

## Decisions Made

None beyond the reviewed plan. Unsupported or ambiguous declarator evidence does not produce a guessed rename.

## Deviations from Plan

Used equivalent PowerShell selectors. The earlier-wave body test's true add/remove witness now uses incompatible return types to preserve its intended non-rename case.

## Issues Encountered

The member baseline emitted one add and one removal in place of each expected rename; the edge baseline emitted zero rows for all three new failing witnesses. Both missing behaviors were reproduced before implementation.

## Verification

- Member gate: 77 passed, then the strengthened nested-literal witness passed on its own.
- Edge gate: 79 passed; Fixture A separately passed as the one exact selected test.
- Broad 05-05 gate: 265 passed with no skips, including both rich fixture tests and both new pipeline witnesses. The committed ratchet was excluded.

## Self-Check: PASSED

All task changes are committed locally. Tracked fixture data, goldens and ratchets are unchanged. Next: 05-06 independent contract and prose-only schema pin.
