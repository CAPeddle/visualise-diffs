---
phase: 05-differ
plan: "01"
subsystem: diff
tags: [git-hunks, csharp, cpp, member-provenance, R-13]
requires:
  - phase: 03-git-layer
    provides: Exact blob-pair and whitespace-blind zero-context hunks
  - phase: 04-extractors
    provides: Reconciled C++ and C# extraction and stable public member spans
provides:
  - Body-only member diff rows based on each side's actual declaration and Git hunk ranges
  - Private final-key member locations and C# declared namespaces for later matching
  - Real CLI and targeted regression witnesses for both extraction modes and Git range boundaries
affects: [05-02, 05-03, 05-04, 05-05, 05-08]
actuals:
  tokens: 13122
  tasks: 3
  commits: 5
plan_head_before: d153d09e30e95483a8d7a9a72d56dbd68abff556
plan_head_after: 3b4cf1c15a14a2650331a8759011ef290c1e2374
tech-stack:
  added: []
  patterns: [side-local nonserialized evidence, indexed exact blob-pair hunk join]
key-files:
  created: []
  modified:
    - src/Vdiff.Core/Model/ModelBuilder.cs
    - src/Vdiff.Core/Pipeline/TracerPipeline.cs
    - src/Vdiff.Core/Diff/ModelDiffer.cs
    - src/Vdiff.Core/Extraction/ExtractorResult.cs
    - src/Vdiff.Core/Extraction/CSharp/CSharpSyntaxModel.cs
    - tests/Vdiff.Tests/TracerEndToEndTests.cs
    - tests/Vdiff.Tests/Diff/ModelDifferTests.cs
    - tests/Vdiff.Tests/Extraction/RichFixtureEndToEndTests.cs
    - tests/Vdiff.Tests/Git/ChangeSetTests.cs
key-decisions: []
patterns-established:
  - Assign evidence at final model identity after extraction reconciliation; retain all partial declaration locations without changing the public span.
  - Join the first exact blob-pair hunk record once, then look up inclusive positive ranges by each path and side.
requirements-completed: [R-13]
coverage:
  - id: D1
    description: Real CLI classifies an inline C++ member comment edit as body-only and ignores the out-of-declaration control.
    requirement: R-13
    verification:
      - kind: e2e
        ref: tests/Vdiff.Tests/TracerEndToEndTests.cs#Phase5_body_cpp_inline_comment
        status: pass
      - kind: unit
        ref: tests/Vdiff.Tests/Diff/ModelDifferTests.cs#Phase5_body_hunk_index_is_single_pass
        status: pass
    human_judgment: false
  - id: D2
    description: A C# partial member uses both real declaration locations while retaining its public identity and span.
    requirement: R-13
    verification:
      - kind: e2e
        ref: tests/Vdiff.Tests/TracerEndToEndTests.cs#Phase5_body_csharp_partial_declarations
        status: pass
    human_judgment: false
  - id: D3
    description: Body evidence respects side, range, structural precedence and the limits of modeled C++ coverage.
    requirement: R-13
    verification:
      - kind: unit
        ref: tests/Vdiff.Tests/Diff/ModelDifferTests.cs#Phase5_body_ranges_and_precedence
        status: pass
      - kind: e2e
        ref: tests/Vdiff.Tests/TracerEndToEndTests.cs#Phase5_body_git_controls
        status: pass
      - kind: e2e
        ref: tests/Vdiff.Tests/Git/ChangeSetTests.cs#Rename_limit_preserves_extraction_but_uses_the_hunks_Git_supplies
        status: pass
      - kind: e2e
        ref: tests/Vdiff.Tests/Extraction/RichFixtureEndToEndTests.cs#Diff_on_fixture_B_reports_the_exact_member_states
        status: pass
    human_judgment: false
duration: 18 min
completed: 2026-12-16
status: complete
---

# Phase 5 Plan 01: Body-Change Tracer Summary

**The CLI reports body-only changes from real Git hunks for inline C++ and split C# declarations, without exposing declaration provenance in the model.**

## Performance

- **Started:** 2026-12-16T10:37:18Z (phase entry)
- **Completed:** 2026-12-16T10:55:25Z (plan gate)
- **Duration:** 18 min
- **Tasks:** 3
- **Files modified:** 9

## Accomplishments

- A real C++ comment edit inside an unchanged member yields a symmetric `body-changed` row and a modified parent; the outside edit yields none. One pass over hunk records preserves exact, first-match blob-pair semantics.
- C# partial members retain actual declaration paths and spans in both semantic and forced syntax modes. Paired declarations still have one public span and modifier union; repeated final keys do not share locations.
- Pure insert/delete, zero counts, moved files, inclusive endpoints, whitespace and out-of-line limits are covered. Structural member changes still take precedence. The shared enum line yields two overlap rows and a true addition; the rename-limit run preserves extraction and metadata bytes but reports 0 versus 18 body rows from Git's differing hunks.

## Task Commits

1. **Task 1: CLI tracer and hunk index** - `d62c606` (RED), `6ad16f1` (implementation and GREEN)
2. **Task 2: C# declaration evidence** - `1b3db92` (RED), `a02867a` (implementation and GREEN)
3. **Task 3: Range and source coverage controls** - `3b4cf1c`

## Decisions Made

None beyond D-08–D-10. No frozen formats, tracked goldens, ratchets or extraction coverage were changed.

## Deviations from Plan

The Windows PowerShell runner preserved the planned test filters, offline sidecar and hermetic C# packs. The three 01.3 verification selections ran together; both named exact fixture tests ran and passed unskipped.

## Issues Encountered

The first fresh-worktree `--no-restore` invocation executed no tests; it was discarded. After restore and the offline release-sidecar build, the actual C++ RED showed one expected body row versus zero. The initial C# witness was moved into an in-scope SDK project; both established model-shape assertions then passed before the intended RED (two expected body rows versus zero).

## Verification

- Tracer expansion gate: 3 passed.
- C# partial declaration, span and walker gate: 51 passed.
- Range, Git controls, hunk parser, rich enum and rename-limit gate: 92 passed, including both exact fixture tests.
- 05-01 interim integration gate: 258 passed, no skips. The committed fixture ratchet was not selected.
- The R-13 probe-category applicability remains undetermined for phase verification. The reviewer judgment about coverage gaps is not discharged by this plan's automated assertions.

## Self-Check: PASSED

All five task commits resolve on this branch, the nine declared files match the implementation range, and the complete plan selector executed successfully. Next: 05-02 C# base-edge target integrity.
