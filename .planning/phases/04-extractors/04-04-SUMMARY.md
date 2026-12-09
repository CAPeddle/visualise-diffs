---
phase: 04-extractors
plan: 04
subsystem: extraction
tags: [extractor-seam, model-builder, language-labels, identity, R-09]

requires:
  - phase: 04-extractors
    provides: "04-01 effective config and the scope, which the seam passes to every extractor"
provides:
  - "Vdiff.Core.Extraction.IExtractor, ExtractionSide, ExtractionBudget, ExtractorOutput and the neutral ExtractedFile/Type/Member/Base records"
  - "CppExtractor: the tree-sitter sidecar behind the seam; owns the cpp-ts ExtractorRun and the parse-timeout/parse-error reasons"
  - "TracerPipeline.Run with one entry point taking IReadOnlyList<IExtractor>; paths routed to the first registered extractor claiming their extension"
  - "ModelBuilder.Build over extractor outputs: ids, repeat suffixes and base edges computed once, keyed by (language, id)"
  - "Weakest-mode language labels (R-09) documented in docs/schema/README.md under Presence rules, Labels"
affects: [04-05, 04-06, 04-07, 04-08, 04-10, 04-12, 04-14]

actuals:
  tokens: 14700
  tasks: 3
  commits: 3
plan_head_before: 184de2af25adbdd1b050cbc6db9199b0ac2349ba
plan_head_after: 458e87f8dc37d2c0deb2e9fe5becd01c22e62506

tech-stack:
  added: []
  patterns:
    - "Extractors return raw identity parts (kind, name, scope); only ModelBuilder builds ids, suffixes and edges"
    - "Language identity is (language, id) everywhere ids are counted; the fqn separator follows the language (:: for cpp and cpp-cli, . for csharp)"
    - "A language label is never stronger than its weakest file: semantic over syntax-only over scanner"

key-files:
  created:
    - src/Vdiff.Core/Extraction/ExtractorResult.cs
    - src/Vdiff.Core/Extraction/CppExtractor.cs
    - tests/Vdiff.Tests/Extraction/ExtractorSeamTests.cs
    - tests/Vdiff.Tests/Extraction/ModelLabelTests.cs
  modified:
    - src/Vdiff.Core/Pipeline/TracerPipeline.cs
    - src/Vdiff.Core/Model/ModelBuilder.cs
    - src/Vdiff.Core/Scope/ScopeFilter.cs
    - src/Vdiff.Core/Cli/CliApp.cs
    - docs/schema/README.md
    - tests/Vdiff.Tests/Diff/ModelBuilderTests.cs
    - tests/Vdiff.Tests/Git/ChangeSetTests.cs
    - tests/Vdiff.Tests/Git/TreeExportTests.cs
    - tests/Vdiff.Tests/Git/UnreadableSideTests.cs
    - tests/Vdiff.Tests/TracerEndToEndTests.cs

key-decisions:
  - "ExtractedType and ExtractedMember carry SourceSpan (the model's existing span record), where the plan wrote Span"
  - "The fqn separator is chosen from the type's language inside ModelBuilder (the plan's records carry no fqn); csharp uses '.', matching the README Identity section"
  - "CppExtractor.Run reads its tool versions from the head side's sidecar answer after Extract, so RunMeta lists extractors in registration order with versions as before"
  - "Mode strength is semantic over syntax-only over scanner (research Open Question 3 only fixes semantic above syntax-only; it is silent on scanner). The order is untested in practice today, because a language's files do not mix scanner and syntax-only: the cpp-cli lane is all scanner and native files stay cpp"
  - "ModelBuilder keeps ReasonParseTimeout and ReasonParseError as constants forwarding to CppExtractor, so existing readers compile"

patterns-established:
  - "ExtractionSide.Paths is the claimed share of a side's accepted paths; the pipeline, not the extractor, does the routing"
  - "ScopeFilter.Claims(extractor, path) is the single extension lookup for routing"

requirements-completed: [R-09]

duration: 45min
completed: 2026-12-09
status: complete
---

# Phase 4 Plan 04: Extractor seam and language-keyed model Summary

**One `IExtractor` seam the pipeline iterates, the C++ sidecar behind it as `CppExtractor`, and a language-keyed `ModelBuilder` whose language labels never claim more than the weakest file.**

## Performance

- **Duration:** about 45 min
- **Tasks:** 3
- **Files modified:** 14

## Accomplishments

- The pipeline calls `Extract(baseSide, headSide)` once per registered extractor and builds each side's model from every extractor's output. With only `CppExtractor` registered every existing end-to-end test and fixture output is unchanged, and the fixture ratchet needed no state change.
- `TracerPipeline.Run` has one entry point taking the extractor list; the pipeline no longer names the sidecar, which is reached only through `CppExtractor`.
- Type identity is `(language, id)`: a `class Foo` in C++ and one in C# stay plain ids, while two `cpp class Foo` in different files still take `#path` suffixes (T-04-11).
- Language entries follow the weakest-file rule, the `cpp` entry is always present and `csharp`/`cpp-cli` entries appear only when a file of that language was considered. The rule is written into `docs/schema/README.md`.

## Task Commits

1. **Task 1: extractor seam, tracer** - `0dcb612` (refactor). The task's verify run (seam, end-to-end, builder, change set, unreadable side, tree export and Fixtures tests, 270 tests, 0 failed) passed before the commit; task 2's run (250 tests, 0 failed) covered the same suites again after the call sites moved.
2. **Task 2: test call sites pass the extractor list; forwarding overload deleted** - `b447505` (refactor)
3. **Task 3: language-keyed ids and weakest-mode labels** - `458e87f` (feat, tests written first and seen red: 4 failing label tests before the rule)

## Deviations from Plan

### Auto-fixed Issues

**1. [Rule 3 - Blocking] Record field type `Span` does not exist**
- **Found during:** Task 1
- **Issue:** the plan's artifact table types the `Span` field as `Span`; the model's record is `SourceSpan`.
- **Fix:** used `SourceSpan` in `ExtractedType` and `ExtractedMember`.
- **Files modified:** src/Vdiff.Core/Extraction/ExtractorResult.cs
- **Commit:** 0dcb612

**2. [Rule 2 - Correctness] Fqn separator by language**
- **Found during:** Task 1
- **Issue:** the builder's `Fqn` joined scope and name with `::`, which is wrong for csharp ids (README: separator `.`); the neutral records carry no fqn.
- **Fix:** the separator is selected from the type's language (`.` for csharp, `::` otherwise); output for cpp is unchanged.
- **Files modified:** src/Vdiff.Core/Model/ModelBuilder.cs
- **Commit:** 0dcb612

**3. [Process] Task 3 tests and implementation share one commit**
- tdd.md wants a `test(...)` RED commit before the `feat(...)` GREEN one. The plan's step 4 for task 3 specifies a single commit, so tests and builder change landed together in `458e87f`. The RED step was run: four label tests failed before the rule was implemented (weakest mode, first reason, unresolved sum, reason count). The plan is `type: execute`, so no plan-level gate applies.

**4. [Process] Commit attribution trailer**
- The dispatch note asked for `Claude Opus 5.5`; the harness attribution reminder for this session names `Claude Sonnet 5.5`, which is the model that did the work, so the commits carry that trailer.

No other deviations; the plan otherwise ran as written.

## Authentication Gates

None.

## Verification

- `dotnet test vdiff.sln -c Release --filter "Category!=MermaidCli"` at `458e87f`: `Passed! - Failed: 0, Passed: 1470, Skipped: 0, Total: 1470` (20 m 17 s). The Fixtures ratchet reported no "unexpectedly matches the golden" message, so no `fixture.yml` state was changed.
- `cargo test --locked --manifest-path extractors/cpp-ts/Cargo.toml`: 141 passed, 0 failed.
- `check-public-diff.sh --cached` reported nothing before each of the three commits.

## Known Stubs

None. `ExtractedMember.FieldType` and `FieldTypeResolvedId` are always null from `CppExtractor`; this is the plan's stated shape (04-06 and 04-12 fill them) and `ModelBuilder` does not yet emit association edges from them.

## Threat Flags

None. No new endpoint, auth path or file-access pattern; `CppExtractor` reads the same exported-tree files `BuildSide` read before.

## Known Limitations

- `duplicates` strings carry no language. If the same id repeats in both cpp and csharp, the model lists two identical lines (for example two `class Foo (2 definitions)`). The schema allows this (no `uniqueItems`), the text for cpp is unchanged from before, and it was left as is to keep every existing output byte-identical; 04-07 can decide whether a language prefix is wanted once csharp types exist.

## Self-Check: PASSED

- Files found: ExtractorResult.cs, CppExtractor.cs, ExtractorSeamTests.cs, ModelLabelTests.cs.
- Commits found as ancestors of HEAD: `0dcb612`, `b447505`, `458e87f`.
- `grep -c "SidecarCommand" TracerPipeline.cs` = 0; four test files contain `new CppExtractor`; README contains "weakest".
