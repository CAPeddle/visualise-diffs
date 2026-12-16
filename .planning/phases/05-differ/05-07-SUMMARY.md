---
phase: 05-differ
plan: "07"
subsystem: diff
tags: [declared-package-pins, nuget, conan, base-tree-policy]
requires:
  - phase: 05-differ
    provides: Frozen diff contract, canonical assembly and independent presence verifier
provides:
  - Base-only typed package rules for three NuGet and two Conan manifest forms
  - Bounded, inert inventory comparison with exact version sides and a fixed incomplete-inventory failure
affects: [05-08, 05-09]
actuals:
  tokens: 16700
  tasks: 3
  commits: 5
plan_head_before: 9e717c9a14c4bc1c85d056a166fa36648abaee8e
plan_head_after: b3edb1fd08a84e56f43b44de4f8abb36882112dc
tech-stack:
  added: []
  patterns: [ordinal gauntlet over paired exports, inert literal readers, fixed advisory failure]
key-files:
  created:
    - src/Vdiff.Core/Diff/PackagePinReader.cs
    - tests/Vdiff.Tests/Diff/PackagePinReaderTests.cs
  modified:
    - src/Vdiff.Core/Config/ConfigLoader.cs
    - src/Vdiff.Core/Config/VdiffConfig.cs
    - src/Vdiff.Core/Diff/ModelDiffer.cs
    - src/Vdiff.Core/Pipeline/TracerPipeline.cs
    - tests/Vdiff.Tests/Config/ConfigFromBaseTreeTests.cs
    - tests/Vdiff.Tests/Config/ConfigLoaderTests.cs
key-decisions: []
requirements-completed: [R-15]
coverage:
  - id: D-01
    description: Each supported form is compared from literal data through the real CLI and no rule means no manifest parsing.
    requirement: R-15
    verification:
      - kind: e2e
        ref: tests/Vdiff.Tests/Config/ConfigFromBaseTreeTests.cs#Phase5_package_inventory_cli
        status: pass
      - kind: e2e
        ref: tests/Vdiff.Tests/Config/ConfigFromBaseTreeTests.cs#Phase5_package_only_cli
        status: pass
    human_judgment: false
  - id: T-05-10
    description: A selected inert DOCTYPE or nonregular Git entry refuses incomplete inventories without disclosing input or writing diff output.
    requirement: R-15
    verification:
      - kind: unit
        ref: tests/Vdiff.Tests/Diff/PackagePinReaderTests.cs#Phase5_package_reader_rejects_doctype
        status: pass
      - kind: e2e
        ref: tests/Vdiff.Tests/Config/ConfigFromBaseTreeTests.cs#Phase5_unsafe_package_manifest_is_refused
        status: pass
    human_judgment: false
duration: about 15 min
completed: 2026-12-16
status: complete
---

# Phase 5 Plan 07: Literal Package Pins Summary

**The CLI reports declared package additions, removals and updates from base-tree rules without executing manifests or resolving dependencies.**

## Performance

- **Started:** 2026-12-16T12:01:35Z (entry anchor)
- **Completed:** 2026-12-16T12:16:38Z (combined plan gate)
- **Duration:** about 15 min
- **Tasks:** 3
- **Files modified:** 8

## Accomplishments

- Select both full Git listings with bounded ordinal globs. Use only safely written regular entries and check both declared and actual byte lengths. Open each selected path once per side, parse each selected kind once, and never open `conan.lock`.
- Read namespace-aware NuGet XML with no DTD or resolution, and literal Conan declarations while excluding computed forms, comments and interpolated or unrelated strings. Compare declared Conan suffixes exactly except for recipe revisions.
- Base-only rules support all five formats. Typed validation rejects invalid globs and kinds without exposing their text. No rules bypass the reader.
- Canonical diff records include exactly the old/new version sides required by state. Incomplete, unsafe and conflicting selected inventories return the fixed diagnostic and no output, rather than inventing a removal.

## Task Commits

1. **Task 1: Compare inert bounded inventories** - `a2cf3b6` (RED), `162f8ad` (GREEN)
2. **Task 2: Wire a real package-only tracer** - `80b9952` (RED), `aab3bd0` (GREEN)
3. **Task 3: Verify configured formats and advisory errors** - `b3edb1f`

## Deviations from Plan

Used equivalent PowerShell selectors and one combined plan gate for overlapping suites. The exact two-case unsafe-manifest selector ran separately.

## Verification

- Reader RED: 12 intended failures, one passing no-change control. Reader GREEN: 15 passed.
- Package-only CLI RED failed on the missing `packages` config key; after wiring, the direct tracer and reader gate passed all 16 cases.
- Combined plan gate: 221 passed, no skips. All five format instances, precise version sides and all configured failure controls executed.
- Exact CLI unsafe-manifest gate: two passed, no skips. Neither case wrote a diff.

## Self-Check: PASSED

All task changes are committed locally. No tracked fixture data, goldens, summary or diff ratchets changed. R-15 remains open pending the reviewed cross-stack fixture and final gates.
