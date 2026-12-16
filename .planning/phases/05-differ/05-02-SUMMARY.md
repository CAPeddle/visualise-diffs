---
phase: 05-differ
plan: "02"
subsystem: extraction
tags: [roslyn, csharp, base-edges, R-13]
requires:
  - phase: 05-differ
    provides: Private declaration evidence and final identity assignment from 05-01
provides:
  - Resolved C# base edges only when the actual bound declaration identifies a unique surviving model type
  - Exact declaration evidence from Roslyn through partial merge and final-ID lookup
affects: [05-05, 05-08]
actuals:
  tokens: 6774
  tasks: 2
  commits: 4
plan_head_before: 514ab3871e842bd0433ccf07a64c0598ec98d89e
plan_head_after: a65c72d9aa66ba4fba51e194d13c553ef0ef6337
tech-stack:
  added: []
  patterns: [syntax-tree and span identity, surviving-model endpoint validation]
key-files:
  created: []
  modified:
    - src/Vdiff.Core/Extraction/ExtractorResult.cs
    - src/Vdiff.Core/Extraction/CSharp/CSharpSemantics.cs
    - src/Vdiff.Core/Extraction/CSharp/CSharpExtractor.cs
    - src/Vdiff.Core/Extraction/CSharp/CSharpSyntaxModel.cs
    - src/Vdiff.Core/Model/ModelBuilder.cs
    - tests/Vdiff.Tests/Diff/ModelBuilderTests.cs
    - tests/Vdiff.Tests/Extraction/CSharp/CSharpWalkerTests.cs
    - tests/Vdiff.Tests/Extraction/CSharp/CSharpFixtureModelTests.cs
    - docs/schema/README.md
key-decisions: []
patterns-established:
  - Match Roslyn declaring syntax references to walked tree/span keys before joining repository paths and byte spans to final identities.
requirements-completed: [R-13]
coverage:
  - id: D1
    description: C# base endpoints are members of their own model, with missing and ambiguous evidence left unresolved.
    requirement: R-13
    verification:
      - kind: unit
        ref: tests/Vdiff.Tests/Diff/ModelBuilderTests.cs#Phase5_W3_final_targets
        status: pass
    human_judgment: false
  - id: D2
    description: Semantic C# models resolve a repeated type to the correct suffixed declaration and preserve unresolved edges for excluded or conflicting bindings.
    requirement: R-13
    verification:
      - kind: integration
        ref: tests/Vdiff.Tests/Extraction/CSharp/CSharpWalkerTests.cs#Phase5_W3_roslyn_declaring_evidence
        status: pass
      - kind: e2e
        ref: tests/Vdiff.Tests/Extraction/CSharp/CSharpFixtureModelTests.cs#Phase5_W3_cli_models
        status: pass
    human_judgment: false
duration: 6 min
completed: 2026-12-16
status: complete
---

# Phase 5 Plan 02: C# Base-Edge Integrity Summary

**C# base edges now name only a unique surviving model endpoint, including the correct repeated-type suffix when Roslyn can identify the declaration.**

## Performance

- **Started:** 2026-12-16T10:57:17Z (05-02 entry)
- **Completed:** 2026-12-16T11:03:15Z (plan gate)
- **Duration:** 6 min
- **Tasks:** 2
- **Files modified:** 9

## Accomplishments

- `ModelBuilder` validates C# targets against the final same-side model. Missing, disjoint or ambiguous locators preserve `to_name` and omit `to`; legacy id-only input needs an exact surviving id.
- Roslyn declaration references use the walked tree/span, so partial declarations retain exact file and byte/line evidence through merge. Conflicting successful bindings cannot pick an endpoint by file order.
- Two real projects with the same C# FQN prove that the correct final suffix appears in both models. Generated/excluded and conflicting binding controls stay unresolved.

## Task Commits

1. **Task 1: Validate final C# base targets** - `a757b05` (RED), `facc2a0` (GREEN)
2. **Task 2: Preserve Roslyn declaring evidence** - `0665dc9` (RED), `a65c72d` (GREEN)

## Decisions Made

None beyond D-11. No model JSON shape, C++ base matching or association resolution changed.

## Deviations from Plan

Updated the schema README's existing edge-resolution paragraph to describe final suffixes and ambiguity; no schema JSON changed. Used equivalent PowerShell test filters and hermetic reference packs.

## Issues Encountered

The first model test failed on a dangling excluded ID and a repeated unsuffixed ID. After the builder guard, two real semantic witnesses failed because the expected suffixed targets were still null; both now pass. A Wave 1 nullable assertion warning surfaced during the fresh build and was fixed separately in `2914cf9`, then rechecked in the rename-limit test.

## Verification

- Builder gate plus the nullable assertion regression: 27 passed, no skips.
- Full 05-02 gate (builder, walker, C# fixture/association, and partial-body regressions): 87 passed, no skips.

## Self-Check: PASSED

The two intended RED stages were observed and all planned target tests executed successfully. Next: 05-03 C++ constructors.
