---
phase: quick-261211-irk
plan: 01
subsystem: extraction
tags: [csproj-evaluator, stack-overflow, generated-code-marker, run-notes]
requirements: [R-06, R-03]
key-files:
  modified:
    - src/Vdiff.Core/Extraction/VcxprojReader.cs
    - src/Vdiff.Core/Extraction/CSharp/CsprojEvaluator.cs
    - src/Vdiff.Core/Extraction/CSharp/CSharpExtractor.cs
    - tests/Vdiff.Tests/Extraction/CSharp/CsprojEvaluatorTests.cs
    - tests/Vdiff.Tests/Extraction/CSharp/CSharpProjectScopeTests.cs
decisions:
  - "Property text reads as its own text (04-08 semantics) through the widened VcxprojReader.OwnText; no copy"
  - "Marker exclusions are counted in a separate extractor note beside the tests-rule note (the pipeline exclusion line is built before extraction), changed paths only, union over both sides"
status: complete
actuals:
  tokens: 9000
  tasks: 3
  commits: 2
plan_head_before: 88b39a03a33dbf03f82c2ce1fbdbe0036f5f7b41
plan_head_after: eda54b5d0c518193b06ffb21d014e198c2a94a15
---

# Phase quick-261211-irk Plan 01: csproj deep-nesting fix and marker count Summary

The csproj evaluator reads property text without recursion, so a hostile project or props file can no longer stack-overflow the run, and changed C# files excluded by the generated-code marker are now counted in a run note.

## Commits

| Task | Commit | Subject |
| ---- | ------ | ------- |
| 1 | d1662f7 | fix(quick-261211-irk): read csproj property text without recursion |
| 2 | eda54b5 | fix(quick-261211-irk): count changed C# files the generated-code marker excludes |
| 3 | none | full-suite verification only |

## What changed

- Task 1: `VcxprojReader.OwnText` is now `internal static`; `CsprojEvaluator.ReadPropertyGroup` expands `VcxprojReader.OwnText(property).Trim()` instead of `property.Value.Trim()`. New test `Elements_nested_sixty_thousand_deep_neither_crash_the_evaluator_nor_count_as_its_value` covers a project property and a `Directory.Build.props` property, each nested 60,000 deep and under the 1 MiB cap.
- Task 2: `IsSuppressed` returns a private `Suppression { None, ScopeRule, Marker }`. `Parse` takes the `SideState` and records marker paths in `SideState.MarkerExcluded` (before the walk). `Extract` counts the ordinal union of base marker paths that are base-changed and head marker paths that are head-changed, and emits `vdiff: N changed C# file(s) excluded by a generated-code marker (generated rule)` + LF (InvariantCulture, no path) only when N > 0. `ParsedFile.Suppressed` keeps its meaning. New test `A_changed_file_the_generated_code_marker_excludes_is_counted_in_a_run_note_without_its_path` covers a new head file, marker on both sides, an unchanged marker file (no note) and the `generated` rule off (no note, file modelled).

## TDD evidence

- Task 1 RED: filtered run of the new test aborted the host ("Test host process crashed : Stack overflow", "Test Run Aborted", no `Passed!` line). Log: `261211-irk-red.log` in the scratchpad.
- Task 1 GREEN: CsprojEvaluatorTests + VcxprojReaderTests, 72 passed, 0 failed.
- Task 2 RED: the new test failed with `Assert.Contains() Failure: Item not found in collection` (the missing note); the zero-count scenarios are in the same test and ran after the first failing scenario. Log: `261211-irk-red2.log`.
- Task 2 GREEN: CSharpProjectScopeTests + TimeBudgetTests + DefaultExclusionTests, 89 passed, 0 failed.

## Full suite (Task 3)

`dotnet build vdiff.sln -c Release` (0 errors) then `dotnet test vdiff.sln -c Release --no-build --filter "Category!=MermaidCli"` on the final tree: `Passed! - Failed: 0, Passed: 1803, Skipped: 0, Total: 1803, Duration: 39 m 30 s`. No abort or host crash. Wall time about 40 minutes including the build. Logs: `261211-irk-build.log`, `261211-irk-full-suite.log`.

## Deviations from Plan

None. The plan executed as written. `git status --porcelain --untracked-files=no` is empty; `04-SECURITY.md`, `TracerPipeline.cs` and `DefaultExclusions.cs` are untouched; nothing was pushed. The target-name guard printed `clean` before both commits. All five touched files have 0 CR.

## Known Stubs

None.

## Threat Flags

None.

## Self-Check: PASSED

- Commits d1662f7 and eda54b5 exist on the worktree branch; `git rev-list --count` from the plan base gives 2.
- All five modified files exist and appear in `git diff --name-only 88b39a0 HEAD`.
