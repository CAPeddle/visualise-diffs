---
phase: quick-261211-ux9
plan: 01
subsystem: extraction/csharp
tags: [csproj-evaluator, reference-packs, hardening, time-budget]
requires: []
provides:
  - "CR-01, CR-02, CR-03 and WR-03 of the Phase 4 review closed in code, each with a test"
affects: [extraction/csharp]
key-files:
  modified:
    - src/Vdiff.Core/Extraction/CSharp/CsprojEvaluator.cs
    - src/Vdiff.Core/Extraction/CSharp/ReferencePacks.cs
    - src/Vdiff.Core/Extraction/CSharp/CSharpExtractor.cs
    - tests/Vdiff.Tests/Extraction/CSharp/CsprojEvaluatorTests.cs
    - tests/Vdiff.Tests/Extraction/CSharp/ReferencePackTests.cs
decisions:
  - "DottedMoniker takes one or two digits per version part; int.Parse kept"
  - "One nesting counter for ! and (, MaxConditionNesting = 64"
  - "One running substitution total per evaluation, MaxExpandedChars = 1 Mi, reported lazily as Issue.UnknownProperty"
  - "TryGetReferences gains a trailing optional ExtractionBudget; a passed soft limit is treated as offline; hard token linked with the request timeout"
metrics:
  duration: about 2 h 20 min including the 36 min full suite
  completed: 2026-12-11
status: complete
commits: 4
plan_head_before: 662d631090689fda0142efbcf7317ab05ae5e076
plan_head_after: a4c002b3fa58f6d2997e6201550bda620a7c2b90
actuals:
  tokens: 3500
  tasks: 3
  commits: 4
---

# Phase quick-261211-ux9 Plan 01: Fix Phase 4 review criticals CR-01..03 and WR-03 Summary

Four guarded local commits bound the csproj evaluator against hostile project files (framework digits, condition nesting, expansion total) and keep reference-pack restores inside the extraction budget.

## Commits

| Finding | Commit | Files |
| ------- | ------ | ----- |
| CR-01 | 07afdf9 | CsprojEvaluator.cs, CsprojEvaluatorTests.cs |
| CR-02 | 747804d | CsprojEvaluator.cs, CsprojEvaluatorTests.cs |
| CR-03 | 47755a3 | CsprojEvaluator.cs, CsprojEvaluatorTests.cs |
| WR-03 | a4c002b | ReferencePacks.cs, CSharpExtractor.cs, ReferencePackTests.cs |

## REDs recorded (logs under `%TEMP%`, prefix `261211-ux9-`)

- red1: `System.OverflowException : Value was either too large or too small for an Int32` from `Int32.Parse` in `FrameworkDefines` (net99999999999.0).
- red2: test host aborted with a stack overflow in `ConditionParser.Not()` recursion ("Test Run Aborted"); no assertion failure.
- red3: `Assert.Equal` failure on FallbackReason, expected `unsupported-property`, actual null (20-link doubling chain).
- red4: `Assert.Empty(handler.Requests)` failed with one GET to the pack URL (soft scenario, HEAD).
- red4b: after the soft check and plumbing alone, the hard scenario's empty-cache assertion failed (unlinked token let the pack publish).

## Verification

- Full suite: `dotnet build vdiff.sln -c Release` (0 warnings, 0 errors), then `dotnet test vdiff.sln -c Release --no-build --filter "Category!=MermaidCli"`: `Passed! - Failed: 0, Passed: 1807, Skipped: 0, Total: 1807, Duration: 36 m 5 s`.
- Target-name guard printed `clean` before each of the four commits. 0 CR in all five files. Nothing pushed.
- `git diff --name-only 38e68b3..HEAD -- src tests` lists exactly the five planned files; nothing under `.planning/phases/04-extractors/` or `src/Vdiff.Core/Pipeline/` changed.

## Deviations from Plan

None in the code. Notes:

- Commit attribution line is `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>` as the orchestrator's project rules require; the session system reminder named a different model. Left as committed for the orchestrator to decide.
- The plan's `actuals.tokens` is chars/4 over the realised diff (190 insertions, 28 deletions), about 3,500; the 90,000 estimate was low confidence.

## Deferred Issues

- Found by reading, not confirmed by a test: .NET `\d` (no `RegexOptions.ECMAScript`) also matches non-ASCII Unicode digits, so a `TargetFramework` such as `net` followed by Arabic-Indic digits would match `DottedMoniker` and make `int.Parse` (invariant culture) throw `FormatException`, the same exit-1 class as CR-01. `TargetFramework` reaches `FrameworkDefines` unvalidated. Predates this change; the plan pins the literal `\d{1,2}` in its verify gate, so it was not changed here. Suggested follow-up: use `[0-9]{1,2}`.
  - **Resolved after merge (orchestrator):** commit `1d6645e` changes `DottedMoniker` to `[0-9]{1,2}` and adds an Arabic-Indic moniker to the CR-01 test, renamed `A_target_framework_with_an_oversized_or_non_ascii_version_...`. RED without the fix: `FormatException`, 1 failed. GREEN: `CsprojEvaluatorTests` 38 passed. Executor branch merged as `ad51dc2`.

## Known Stubs

None.

## Threat Flags

None.

## Self-Check: PASSED

- Files modified exist; commits 07afdf9, 747804d, 47755a3, a4c002b are ancestors of HEAD (`git rev-list --count 662d631..HEAD` = 4).
