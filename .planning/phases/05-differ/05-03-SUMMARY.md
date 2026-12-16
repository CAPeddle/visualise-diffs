---
phase: 05-differ
plan: "03"
subsystem: extraction
tags: [cpp, tree-sitter, constructors, R-13, R-14]
requires:
  - phase: 05-differ
    provides: C++ hunk attribution and rich fixture controls from 05-01
provides:
  - C++ constructor classification without changing callable keys, signatures or spans
  - Real release-sidecar model evidence for constructors, destructor controls and unchanged out-of-line coverage
affects: [05-05, 05-08]
actuals:
  tokens: 3531
  tasks: 2
  commits: 3
plan_head_before: 5445b27e4d83f0e4401f6bf85ec72c5a420f7c09
plan_head_after: c7c278cd8ee522ba629682900b166c5fd5675ee7
tech-stack:
  added: []
  patterns: [owner-aware constructor classification at the declaration producer]
key-files:
  created: []
  modified:
    - extractors/cpp-ts/src/extract.rs
    - tests/Vdiff.Tests/Extraction/CppFixtureModelTests.cs
    - tests/Vdiff.Tests/Extraction/RichFixtureEndToEndTests.cs
    - docs/schema/README.md
key-decisions: []
patterns-established:
  - Determine the plain owner from syntax before modifying only the constructor kind; keep the existing key and signature path.
requirements-completed: [R-13, R-14]
coverage:
  - id: D1
    description: C++ declarations and inline/member-template definitions retain identity and are constructors when the declaration is an untyped owner-named callable.
    requirement: R-14
    verification:
      - kind: unit
        ref: extractors/cpp-ts/src/extract.rs#harden_constructors
        status: pass
    human_judgment: false
  - id: D2
    description: Both CLI models produced by the real release sidecar emit corrected constructor kinds, keep the same keys, and do not infer out-of-line ownership.
    requirement: R-13
    verification:
      - kind: e2e
        ref: tests/Vdiff.Tests/Extraction/CppFixtureModelTests.cs#Phase5_W4_real_constructor_kind_and_key
        status: pass
      - kind: e2e
        ref: tests/Vdiff.Tests/Extraction/RichFixtureEndToEndTests.cs#Head_model_carries_the_richer_kinds_scopes_and_access_sections
        status: pass
    human_judgment: false
duration: about 5 min
completed: 2026-12-16
status: complete
---

# Phase 5 Plan 03: C++ Constructor Classification Summary

**The tree-sitter producer emits `constructor` for C++ constructors while preserving their existing key, access, signature and span.**

## Performance

- **Started:** 2026-12-16T11:04:13Z (05-03 entry)
- **Completed:** 2026-12-16T11:08:49Z (plan gate)
- **Duration:** about 5 min
- **Tasks:** 2
- **Files modified:** 4

## Accomplishments

- Scoped and specialized owners are normalized from syntax, and the same owner reaches member-template declarations. Only a matching function declarator without a return type changes kind.
- Initializer-list spans, overload keys and signatures stay unchanged. Destructors, operators, typed same-name declarations and macro-like controls retain their old behavior.
- The real CLI emits the corrected ordinary and nested templated constructor kinds on both sides. A separate out-of-line constructor edit does not pull in the unchanged header or invent a type.

## Task Commits

1. **Task 1: Recognize constructors without altering identity** - `6aef053` (RED), `afa3f7c` (GREEN)
2. **Task 2: Prove corrected kind through the release producer** - `c7c278c`

## Decisions Made

None beyond D-12. Neither the sidecar protocol nor the model schema changed.

## Deviations from Plan

Updated the schema README's C++ identity prose to describe the corrected kind. Grouped the two exact CLI witnesses with the plan's C++ regression selector; both ran unskipped.

## Issues Encountered

The pinned grammar reads the qualified negative as a field. Its actual baseline classification was retained explicitly; all three RED cases then differed only on constructor kind.

## Verification

- Targeted Cargo gate: 3 passed; full locked offline Rust suite: 159 passed.
- Release-sidecar CLI plan gate: 8 passed, no skips, including the rich enum overlap and inline body regressions.

## Self-Check: PASSED

All task commits are local and scoped. No tracked fixture data or ratchet was changed. Next: 05-04 type rename scoring and base-tree configuration.
