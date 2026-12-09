---
phase: 04-extractors
plan: 14
subsystem: extraction
tags: [parse-failure, side-coded-reasons, exclusions, backlog-999.2, R-09]

requires:
  - phase: 04-extractors
    provides: "04-04 IExtractor seam and CppExtractor parse reasons; 04-05 TracerPipeline default exclusions; 04-06 sidecar error_nodes"
provides:
  - "TracerPipeline.ExcludeParseFailures: a path an extractor gave up on at either commit leaves both models, with its files and types, and is listed in both unmodelled lists with a side-coded reason"
  - "Reason codes base-/head-/both- plus parse-timeout or parse-error, coded by the one Exclusions.CodeFor rule (now internal; head's reason wins)"
  - "docs/schema/README.md Presence rules sentence for side-coded parse failures; ExclusionReasons doc comment and ModelDiffer reason theory updated"
  - "Backlog 999.2 Test 4 ticked in ROADMAP.md"
affects: [04-12, Phase 5, Phase 6, Phase 7]

actuals:
  tokens: 6700
  tasks: 2
  commits: 2
plan_head_before: 04ace21a49016a2ff7ecda80834bf289cb6472d3
plan_head_after: 88ca1d2c62b0b0dab20f691f12783d4b2518b9cb

tech-stack:
  added: []
  patterns:
    - "Parse failures are applied once in the pipeline after every extractor returned both outputs and before ModelBuilder; ModelBuilder keeps emitting the uncoded reasons"
    - "Export skips and parse failures share one side-coding rule (Exclusions.CodeFor)"

key-files:
  created:
    - tests/Vdiff.Tests/Extraction/OneSidedSidecarFailureTests.cs
  modified:
    - src/Vdiff.Core/Pipeline/TracerPipeline.cs
    - src/Vdiff.Core/Pipeline/Exclusions.cs
    - src/Vdiff.Core/Model/ExclusionReasons.cs
    - docs/schema/README.md
    - .planning/ROADMAP.md
    - tests/Vdiff.Tests/Safety/SidecarBoundsTests.cs
    - tests/Vdiff.Tests/Diff/ModelDifferTests.cs

key-decisions:
  - "Parse failures reuse Exclusions.CodeFor rather than a second helper; ModelDiffer is unchanged and its excluded-files warning fires once through IsSideCoded"
  - "The other path of a rename pair is excluded with a failed path, as budget skips already do (see Deviations)"

patterns-established:
  - "A scripted IExtractor driven through TracerPipeline.Run with a SyntheticRepo is the way to test pipeline-level extractor outcomes without the real sidecar"

requirements-completed: [R-09]

duration: about 1 h wall clock, most of it the 22 min full suite
completed: 2026-12-09
status: complete
---

# Phase 4 Plan 14: One-sided parse failures Summary

**A file the extractor gave up on at either commit is removed from both models and listed in both with a side-coded `base-`/`head-`/`both-` parse reason, so none of its types reads as added or removed (backlog 999.2).**

## Accomplishments

- `TracerPipeline` now runs a single exclusion pass after every extractor returned both outputs and before `ModelBuilder.Build`. It collects the paths whose unmodelled entry is `parse-timeout` or `parse-error` on either side, codes each once with `Exclusions.CodeFor(baseReason, headReason)`, and removes the path's `ExtractedFile`s and every `ExtractedType` whose `File` or any `Files` entry is that path from both sides. The coded entry is merged into the shared unmodelled list; the extractors' uncoded entries are dropped.
- `Exclusions.CodeFor` is `internal` and documented as the one rule for export skips and parse failures. It already accepted any reason, so no widening code was needed.
- `SidecarBoundsTests` expects `head-parse-timeout` in the two reason assertions of the real-sidecar timeout test; nothing else in that file changed.
- `OneSidedSidecarFailureTests` (10 cases, written first and seen failing 10/10): head `parse-error`; base `parse-timeout`; base timeout plus head error gives `both-parse-error`; same reason on both gives `both-parse-timeout`; a head-only new file; a partial type whose `Files` names the failed path; an unrelated path untouched; two paths failing on different sides; a rename pair; and a kebab-case plus schema-validation check on both written models and the diff.
- `ExclusionReasons` doc comment, the `ModelDifferTests` reason theory (still six rows: `head-parse-timeout` and `both-parse-error` replace the two uncoded rows) and the README Presence rules now say parse failures are side-coded. ROADMAP backlog 999.2 Test 4 is ticked with "Closed in Phase 4 by plan 04-14."

## Task Commits

1. Task 1 (tracer): `71cfb29` fix(04-14): a parse failure on one side excludes the path from both models (999.2)
2. Task 2: `88ca1d2` docs(04-14): parse failures are side-coded; close backlog 999.2

The tracer feedback gate: its `<verify>` was re-run end to end (256 passed, 0 failed, including the real-sidecar and fixture tests) before task 2 started.

## Verification

- `dotnet test vdiff.sln -c Release --no-build --filter "Category!=MermaidCli"` on the final code (after commit `88ca1d2`): `Passed! - Failed: 0, Passed: 1567`. No "unexpectedly matches the golden" message, so no fixture state changed.
- `cargo test --locked --manifest-path extractors/cpp-ts/Cargo.toml`: 158 passed, 0 failed (no Rust file changed; run because the plan's verification names it).
- Task 2's filtered run (`ModelDifferTests`, `OneSidedSidecarFailureTests`, `Category=Contract`): 208 passed.
- The public-diff guard printed "clean" before both commits.

## Deviations from Plan

### Auto-fixed Issues

**1. [Rule 2 - Missing critical functionality] The other path of a rename pair is excluded with a failed path**
- **Found during:** Task 1
- **Issue:** The plan removes only the failed path. With a rename old.h to new.h where new.h fails to parse in head, old.h's base types would still read as removed (and the mirror case as added), which is the 999.2 symptom R-09 forbids. `BudgetExclusions` already excludes a rename partner for the same reason.
- **Fix:** `ExcludeParseFailures` marks the partner (when in scope) with the same side reasons; the partner-map code was lifted out of `BudgetExclusions` into a shared `RenamePartners` helper with no behaviour change there.
- **Files modified:** `src/Vdiff.Core/Pipeline/TracerPipeline.cs`
- **Test:** `The_failed_path_of_a_rename_pair_takes_the_other_path_with_it`
- **Commit:** `71cfb29`

**2. [Task 2 test literal] Reason theory uses string literals**
- The plan's acceptance criterion greps for the literal `head-parse-timeout` in `ModelDifferTests.cs`, so the two theory rows are literals (`"head-parse-timeout"`, `"both-parse-error"`) rather than `ExclusionReasons.Code(...)` calls.

### Notes, not deviations

- Task 2 is marked `tdd="true"` but changes no production behaviour (a comment, a theory row, a README sentence, a checkbox), so there was no RED state to produce; the behavioural RED was task 1's test file.
- The must-have names six side-coded parse reasons. The tests produce `base-parse-timeout`, `head-parse-timeout`, `both-parse-timeout`, `head-parse-error` and `both-parse-error`; `base-parse-error` is never built by a test, but it goes through the same `CodeFor` branch as the rest. The kebab-case and schema checks run over three of them (`base-parse-timeout`, `head-parse-error`, `both-parse-error`).
- A type's `Files` entry naming a failed path removes the whole type, while the other file of that type stays in `files` (it parsed). This follows the plan's wording.
- The mixed-side case where a path appears in an unmodelled list already (for example a budget-excluded rename partner) keeps the ordinally first code through `MergeByPath`, as elsewhere.
- Historical handoff documents under `docs/handoffs/` still use the words "one-sided" about 999.2; they are records of the time and were not edited.

## Auth gates

None.

## Known Stubs

None.

## Threat Flags

None. The change adds no endpoint, auth path or file access; it removes data from models.

## Self-Check: PASSED

- FOUND: tests/Vdiff.Tests/Extraction/OneSidedSidecarFailureTests.cs
- FOUND: commits `71cfb29` and `88ca1d2` on this branch
- `grep -c "internal static string CodeFor"` in Exclusions.cs is 1; `head-parse-timeout` appears in SidecarBoundsTests.cs and ModelDifferTests.cs; "never side-coded" is gone; ROADMAP has no open `- [ ] Test 4`.
