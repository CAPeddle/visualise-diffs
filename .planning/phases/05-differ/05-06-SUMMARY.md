---
phase: 05-differ
plan: "06"
subsystem: contract
tags: [presence, effective-rename-profile, schema-freeze]
requires:
  - phase: 05-differ
    provides: Effective type rename profiles and before/after diff records
provides:
  - Independent diff presence and rename-score verification
  - Prose-only diff schema change with unchanged constraints
affects: [05-08, 05-09]
actuals:
  tokens: 7300
  tasks: 2
  commits: 3
plan_head_before: 8fbb018b98da30934a4e26c92c96d2b23e735f8a
plan_head_after: 1a9ccecf53e436d28f411b0150b803ea72287701
tech-stack:
  added: []
  patterns: [literal default oracle, explicit effective-profile oracle, parsed schema equality]
key-files:
  created: []
  modified:
    - tests/Vdiff.Tests/Contract/DiffPresence.cs
    - tests/Vdiff.Tests/Contract/DiffPresenceTests.cs
    - tests/Vdiff.Tests/Config/ConfigFromBaseTreeTests.cs
    - tests/Vdiff.Tests/Contract/SchemaFreezeTests.cs
    - docs/schema/README.md
    - docs/schema/vdiff-diff-v1.schema.json
key-decisions: []
requirements-completed: [R-13, R-14]
coverage:
  - id: D-13
    description: Actual added, removed, modified and renamed types carry exactly their permitted file keys.
    requirement: R-13
    verification:
      - kind: e2e
        ref: tests/Vdiff.Tests/Config/ConfigFromBaseTreeTests.cs#Phase5_type_rename_real_config
        status: pass
    human_judgment: false
  - id: D-07
    description: Strict actual CLI output satisfies the independently expected profile and fails under the wrong profile or threshold.
    requirement: R-14
    verification:
      - kind: unit
        ref: tests/Vdiff.Tests/Contract/DiffPresenceTests.cs#Phase5_effective_presence_rules_detect_inconsistent_rename_evidence
        status: pass
      - kind: e2e
        ref: tests/Vdiff.Tests/Config/ConfigFromBaseTreeTests.cs#Phase5_type_rename_real_config
        status: pass
    human_judgment: false
duration: about 12 min
completed: 2026-12-16
status: complete
---

# Phase 5 Plan 06: Independent Contract Verification Summary

**The diff verifier checks exact file sides and recomputes rename evidence without the production matcher; the v1 schema constraints are unchanged.**

## Performance

- **Started:** 2026-12-16T11:47:13Z
- **Completed:** 2026-12-16T11:59:10Z
- **Duration:** about 12 min
- **Tasks:** 2
- **Files modified:** 6

## Accomplishments

- Require and forbid type file sides by state. Single-defect cases still isolate their intended rule.
- The test verifier uses independently pinned default weights for goldens or explicit effective weights for a run. It validates `0 <= shared <= total`, recomputes the wide floored score, and rejects a score below the effective threshold.
- All five real rename configurations validate strict UTF-8 CLI output against the schema, including the default 750 and override 650. Accepted and refused matches exercise actual JSON file-key presence across all four type states.
- The only parsed change against `faa2c5e` is `definitions.RenameScore.description`. The LF-normalized diff pin alone moved; model, run-meta and skip pins remained untouched.

## Task Commits

1. **Task 1: Verify file sides and effective scores independently** - `2acb2b3` (RED), `771c260` (GREEN)
2. **Task 2: Re-pin the approved rename-score prose only** - `1a9ccec`

## Deviations from Plan

Used equivalent PowerShell selectors and put the modified-type control in the existing rename theory, using a distinct type with a reserved exact identity.

## Verification

- Mutation baseline: six expected failures and 59 passing controls; the wrong-score control already passed.
- Independent presence, actual config and golden gate: 94 passed.
- Parsed comparison printed `RenameScore description only`; schema freeze and golden gate: 22 passed.
- Broad 05-06 gate: 310 passed, no skips. No committed fixture ratchet ran.

## Self-Check: PASSED

All task changes are committed locally. No tracked fixtures, expected outputs or ratchet states changed. R-13 and R-14 remain open until all sibling plans complete.
