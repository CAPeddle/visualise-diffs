---
phase: quick-261214-gi4
plan: 01
subsystem: extraction
tags: [csharp, modifiers, W2, differ]
status: complete
requirements: [R-06, R-10]
commits: 2
plan_head_before: 83c207f8140b376680d10114b707293c8b744a1a
plan_head_after: 89394a54e1a1a0fc8ce566670ec2ad7aa87cb4a5
key-files:
  modified:
    - src/Vdiff.Core/Extraction/ExtractorResult.cs
    - src/Vdiff.Core/Extraction/CSharp/CSharpSyntaxModel.cs
    - src/Vdiff.Core/Extraction/CppExtractor.cs
    - src/Vdiff.Core/Model/ModelBuilder.cs
    - docs/schema/README.md
    - tests/Vdiff.Tests/Extraction/CSharp/CSharpWalkerTests.cs
    - tests/Vdiff.Tests/Extraction/AssociationEdgeTests.cs
    - tests/Vdiff.Tests/Diff/ModelBuilderTests.cs
    - tests/Vdiff.Tests/Diff/ModelDifferTests.cs
decisions:
  - "Design A-F as in the plan: partial kept in member modifiers; delegate member carries the delegate's modifiers; partial member merge unions modifiers; Modifiers is a required positional parameter; C++ stays empty; nothing implied is synthesized"
actuals:
  tasks: 2
  commits: 2
---

# Phase quick-261214-gi4 Plan 01: Populate C# member modifiers (W2) Summary

C# members now carry the modifiers written on their declaration (minus access keywords, each once, ordinal order) through one helper, `WrittenModifiers`, so a `static` removal shows as a modified member with `modifiers_before`/`modifiers_after`.

## Commits

- `5c879df` fix(quick-261214-gi4): populate C# member modifiers (W2) - ExtractedMember widened, WrittenModifiers at all 11 C# sites, ModelBuilder pass-through, C++ sites `[]`, README rule, pipeline-level test.
- `89394a5` fix(quick-261214-gi4): merged partial member unions its modifiers; pin the member rule (W2) - Merge union, README partial clause, per-site, builder and differ pins.

## RED evidence

- Task 1: `A_method_that_drops_static_...` failed on assertion (1): expected `["static"]`, actual `[]`.
- Task 2: `A_partial_member_takes_the_union_...(definingFirst: true)` failed: expected `["async","partial"]`, actual `["partial"]`; the other file order passed.

## Targeted test results (Release)

- Task 1 filter (CSharpWalkerTests, ModelBuilderTests, ModelDifferTests, AssociationEdgeTests): Passed 139, Failed 0.
- Task 2 filter (15 classes): Passed 315, Failed 0.
- Schemas and `tests/fixtures` byte-identical to the planning HEAD (`git diff --exit-code` clean). No golden accept mode run. Full suite not run (orchestrator's job).

## Deviations from Plan

- The partial-union test is an xUnit `[Theory]` with two `InlineData` rows (defining part first, implementing part first) rather than one `[Fact]` with two cases. Same coverage, same test name.
- In the README partial-type bullet, "Its modifiers are the sorted union of the parts' modifiers" became "The type's modifiers are ..." because "Its" would now read as the member's after the new clause. The bullet was re-wrapped accordingly.
- Case (8) precondition held: Roslyn keeps both `static` tokens, so the case stays.
- The golden/schema diff was checked against 83c207f (the dispatch HEAD, which only added planning docs on top of ae73041) rather than ae73041 directly.
- The commit trailer is `Co-Authored-By: Claude Opus 5.5` as the project commit rules require.

## Known Stubs

None.

## Self-Check: PASSED

Both commits exist (`5c879df`, `89394a5`), the guard printed `clean` before each, `.cs` files have 0 CR, `docs/schema/README.md` is uniform CRLF (353/353), nothing pushed.

## Full suite (orchestrator)

`dotnet test vdiff.sln -c Release` at 41623d2 (merged): Passed 1825, Failed 0, Skipped 0 (26 min). Up from 1807 at ede3c4f; the 18 added tests are this task's.
