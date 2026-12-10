---
phase: 04-extractors
plan: 12
subsystem: extraction
tags: [csharp, roslyn, unresolved-threshold, time-budget, association-edges, R-06, R-07, R-09, D-02, D-08, D-13]

requires:
  - phase: 04-extractors
    provides: "04-15 semantic path: DecideModes, per-project compilation, ExtractedFile.UnresolvedSymbols"
  - phase: 04-extractors
    provides: "04-10 project handling: ParsedFile.Emit and Suppressed, touched projects, the evaluator"
  - phase: 04-extractors
    provides: "04-06 AssociationResolver: C# supplies the resolved id; 04-04 ExtractionBudget and the weakest-mode labels"
provides:
  - "Per-project threshold: unresolved > csharp.max_unresolved_share x total in decimal, decided from both sides; reasons unresolved-over-threshold and core-library-missing; counts kept"
  - "ExtractionBudget.Start(soft, hard) and BudgetSettings.FromEnvironment (VDIFF_EXTRACT_SOFT_SECONDS 180, VDIFF_EXTRACT_HARD_SECONDS 600); reason time-budget; one run note per run"
  - "C# field associations: ExtractedMember.FieldType from the walker, FieldTypeResolvedId from the semantic pass, semantic mode only"
  - "README rules for the threshold, the budget, the reasons and the C# association edge"
affects: [04-13, Phase 5]

actuals:
  tokens: 15800
  tasks: 3
  commits: 4
plan_head_before: 6494f84d9ae8bf59d7a59a5fc73445ad05865746
plan_head_after: a30c42e964cf7061c3df650d1278214b9bdfdc55

tech-stack:
  added: []
  patterns:
    - "A project is extracted on both sides before either side's output is written, so a mode, a fallback or an interruption can never split between base and head"
    - "A budget-degraded project parses its changed files with a token that is not the (already cancelled) hard one"
    - "Operator limits reach the code as a settings object (BudgetSettings) and, from the command line, through the existing environment hook, so no test changes the process environment"

key-files:
  created:
    - tests/Vdiff.Tests/Extraction/CSharp/UnresolvedShareTests.cs
    - tests/Vdiff.Tests/Extraction/CSharp/TimeBudgetTests.cs
  modified:
    - src/Vdiff.Core/Extraction/CSharp/CSharpExtractor.cs
    - src/Vdiff.Core/Extraction/CSharp/CSharpSemantics.cs
    - src/Vdiff.Core/Extraction/CSharp/CSharpSyntaxModel.cs
    - src/Vdiff.Core/Extraction/ExtractorResult.cs
    - src/Vdiff.Core/Pipeline/TracerPipeline.cs
    - src/Vdiff.Core/Cli/CliApp.cs
    - docs/schema/README.md
    - tests/Vdiff.Tests/Extraction/AssociationEdgeTests.cs
    - tests/Vdiff.Tests/Extraction/CSharp/CSharpFixtureModelTests.cs

key-decisions:
  - "The share is counted over the files the model lists for the project (emitted, walked files), the same set that reports unresolved_symbols, so the count and the share agree"
  - "core-library-missing is detected as GetSpecialType(System_Object) being an error type, and still reports the counts; a time-budget degradation reports none because no semantic count was made"
  - "Both the soft and hard checks happen per project; a project the budget cuts is output from its changed files only, whatever mode it would have had"
  - "A field's resolved id is not narrowed to the project's own ids (a base's is): ModelBuilder already keeps only a modelled csharp id, so an edge across two extracted projects works"
  - "An invalid VDIFF_EXTRACT_* value fails the run with a fixed message naming the variable, as the plan states, although SidecarLimits.FromEnvironment ignores invalid values"

patterns-established:
  - "BudgetSettings.FromEnvironment(Func<string,string?>) next to the parameterless overload: validation is testable with no process-wide state"

requirements-completed: [R-07, R-09, R-06]

duration: about 1.5 h wall clock, most of it full-suite runs
completed: 2026-12-10
status: complete
---

# Phase 4 Plan 12: C# degrades honestly, and fields associate Summary

**A C# project whose unresolved references pass `csharp.max_unresolved_share`, that has no core library, or that the extraction budget reaches is read `syntax-only` on both sides with a reason (exact in decimal at the threshold, counts kept for the first two), the run still publishes, and a field of a modelled C# type now gives a semantic association edge.**

## Accomplishments

- **Threshold (D-08, R-07).** `ExtractProject` parses and compiles a semantic project on each side it is on, then decides once: either side with no `System.Object` gives `core-library-missing`, else `unresolved > MaxUnresolvedShare x total` (`decimal`, no division, no rounding) on either side gives `unresolved-over-threshold`. On a fallback both sides are output from the walker's own types (so no `to` or association edge survives on one side only) and every file keeps its unresolved count. The tests pin 1 of 4 and 1 of 5 (stay), 2 of 7 (falls), head-only and base-only excess, a total of 0, threshold 0 (1 of 100 falls, 0 of 100 stays), threshold 1 (100 of 100 stays), and 0.1, 0.3, 0.7 and 0.25 exactly at equality and one reference over. The committed `csharp` fixture stays `semantic` with its one unresolved reference.
- **Budget (D-02).** `ExtractionBudget.Start(soft, hard)` (a stopwatch and a `CancellationTokenSource`) and `BudgetSettings` with `FromEnvironment` (whole seconds 0 to 86400, an invalid value is a fixed-message `VdiffException`). `TracerPipeline` starts one budget before the first extractor, shared by both sides; the command line reads the limits through its environment hook before any git work. The C# extractor asks the soft budget before each project and catches cancellation of the hard token around the project's work; a degraded project is output from its changed files only, `syntax-only` with `time-budget`, on both sides, and one run note `vdiff: extraction reached its time budget; N C# project(s) were extracted syntax-only from their changed files` is printed. The run exits 0. The C++ extractor is not touched by a C# budget.
- **No half-output (R-09, Pitfall 12).** A project's output is buffered until both sides are done. A test runs `Extract` with an open base budget and a head token already cancelled and sees `time-budget` on both sides; another cancels the hard token from inside the soft check and sees no `semantic` label anywhere; a control run with no budget is semantic.
- **Associations (D-13).** The walker sets `FieldType` for each field declarator (declared type, trailing `?` and array ranks removed, whitespace collapsed; the signature is unchanged). In semantic mode `CSharpSemantics.Resolve` sets `FieldTypeResolvedId` from the field's type symbol after unwrapping arrays of any rank and `Nullable<T>`, and only for a named, non-constructed type. A test gives edges for `B`, `B?`, `B[]`, `B[][]`, `B[,]`, `B p, q` and `S?` (a struct), and none for `List<B>`, `Box<B>`, `int`, an unresolved type and an auto-property; the same project forced `syntax-only` has no association edge and the same member keys.
- **README.** Under Labels: the whole-project rule, the threshold arithmetic, the three reasons, and which fallbacks keep reporting `unresolved_symbols`. Under Edge resolution: the C# association rule.

## Task Commits

1. **Task 1 (tracer): per-project unresolved threshold with symmetric fallback** - `5440edb` (feat)
2. **Task 2: C# extraction degrades at its time budget (D-02)** - `a572f73` (feat)
3. **Task 3: C# field associations; threshold and budget rules documented** - `801489c` (feat)
4. **A half-finished project is degraded on both sides (pins the buffering)** - `a30c42e` (test)

The tracer feedback gate: Task 1's `<verify>` filter (`UnresolvedShareTests`, `CSharpFixtureModelTests`) passed end to end (31 passed, 0 failed) before the commit and before Task 2 began, after a broader run (Extraction, Fixtures and Config classes) had found the one flipped test (Deviation 1). A comment-only edit to the class summary followed before the commit.

## Deviations from Plan

### Auto-fixed Issues

**1. [Rule 1 - Bug] A 04-15 test counted 6 unresolved of 8 references in `semantic` mode**
- **Found during:** Task 1 (broad run of the C# classes after the change)
- **Issue:** `A_declaration_level_reference_that_does_not_resolve_is_counted_once_wherever_it_appears` has 75% unresolved on purpose; under the 0.25 default it is now `syntax-only` (its counts still hold, but its edge assertions need `semantic`).
- **Fix:** the test's repository carries `csharp: max_unresolved_share: 1`; the rule was not loosened.
- **Files modified:** tests/Vdiff.Tests/Extraction/CSharp/CSharpFixtureModelTests.cs
- **Commit:** 5440edb

### Process and plan-wording deviations

**2. [Process] Files outside `files_modified`:** `CSharpSemantics.cs` (the total beside the unresolved count; field resolution; `ResolveBases` renamed `Resolve`), `CliApp.cs` (reads the limits through its environment hook, three lines), `CSharpFixtureModelTests.cs` (Deviation 1). The plan's acceptance grep for `FieldTypeResolvedId` in `CSharpExtractor.cs` is met by the `Analyse` doc comment; the logic is in `CSharpSemantics.cs`, beside the base resolution it extends.

**3. [Process] The budget tests do not use `EnvironmentScope`.** The plan has them set process variables. Test classes outside the sidecar collection run C# through the pipeline in parallel, so a process-wide `VDIFF_EXTRACT_SOFT_SECONDS=0` would degrade their runs. `TracerPipeline.Run` takes an optional `BudgetSettings` (null reads the process environment) and the command-line tests pass `CliHooks.GetEnvironmentVariable`. `BudgetSettings.FromEnvironment(Func)` is tested directly. The one new pipeline-driven class of `AssociationEdgeTests.cs` (`CSharpAssociationEdgeTests`) and `UnresolvedShareTests` carry `[Collection("sidecar")]`, because `CSharpFixtureModelTests` swaps the reference-pack variables for a moment and `ReferencePacks.FromEnvironment()` would otherwise read them.

**4. [Rule 1 - Plan wording] An invalid limit fails; `SidecarLimits` ignores it.** The plan says "as SidecarLimits does", but `SidecarLimits.FromEnvironment` ignores a bad value. The plan's behaviour (exit 1, a fixed message naming the variable) is implemented; `SidecarLimits` is unchanged. 0 is a valid value and means the limit has passed.

**5. [Rule 2 - T-04-30 residual] Two hard-token checks were removed.** `ChangedProjectInputs` and `Evaluate` no longer observe the hard token, and the parse of a degraded project and of a no-project file is not token-bound. With `VDIFF_EXTRACT_HARD_SECONDS=0` the token is cancelled before extraction starts, yet project membership is still needed to degrade each project and to count it in the note. That work is bounded by the caps (512 projects, 20,000 compile items, 1 MiB per project file; the changed-file count), not by the budget.

**6. [Process] Plan wording: degraded projects "keep reporting".** The plan's README line says degraded projects keep reporting `unresolved_symbols`. That holds for `unresolved-over-threshold` and `core-library-missing`, whose semantic run finished. A `time-budget` degradation reports none (no count was made), and so do the 04-15 and 04-10 fallbacks. The README says so.

**7. [Process] Choices the plan left open.** The share is counted over emitted files only (the set that reports `unresolved_symbols`); a field's resolved id is not narrowed to the project's ids, unlike a base's (the builder's check is the model-wide one); `Resolve` replaced `ResolveBases` and `CountReferences` replaced `CountUnresolved` (both internal, one caller).

**8. [Process] TDD record.** Tasks 1 to 3 are one commit each, as the plan says (a `test` commit followed for the interruption pin). Failing runs were observed first: Task 1, 11 of 17 failed before the logic; Task 2, 5 of 13 failed (the other 8 are the settings and invalid-value cases, which `BudgetSettings` made pass); Task 3, 2 of 4 failed (the walker field type and the edges; the two no-edge tests pass trivially before the change, as they should). Task 1's first run also showed two of my own test bugs (a head identical to base has no changed file), fixed in the test.

**9. [Process] Commit attribution trailer.** The commits carry `Claude Sonnet 5.5`, the model that did the work, as the harness reminder directs. `commits: 4` in the frontmatter is the measured count of the code and test commits; the SUMMARY commit follows.

## Authentication Gates

None.

## Verification

- Task 1 verify filter: 31 passed, 0 failed. Task 2 filter (`TimeBudgetTests`, `ExtractorSeamTests`): 17 passed, 0 failed (14 `TimeBudgetTests` after the last test). Task 3 filter (`AssociationEdgeTests`, `CSharpFixtureModelTests`, `Category=Contract`, `Category=Fixtures`): 390 passed, 0 failed. The Fixtures ratchet printed no "unexpectedly matches the golden" message, so no `fixture.yml` state changed.
- Full suite on the final code (`a30c42e`, `dotnet build vdiff.sln -c Release` then `dotnet test vdiff.sln -c Release --no-build --filter "Category!=MermaidCli"`): `Passed! - Failed: 0, Passed: 1798, Skipped: 0, Total: 1798` (26 m 22 s). A first full run was stopped after a few minutes, when a test-only change (the interruption pin) made a rebuild necessary, so it does not count; the Fixtures ratchet printed no "unexpectedly matches the golden" message in this one.
- `cargo test --locked --manifest-path extractors/cpp-ts/Cargo.toml`: 158 passed, 0 failed (no Rust file changed).
- `check-public-diff.sh --cached` printed `clean` before every commit.
- Acceptance greps: `unresolved-over-threshold` in CSharpExtractor.cs and in README.md, `core-library-missing` in CSharpExtractor.cs, `VDIFF_EXTRACT_SOFT_SECONDS` in ExtractorResult.cs, `time-budget` in CSharpExtractor.cs, `FieldTypeResolvedId` in CSharpExtractor.cs (doc comment, Deviation 2), `max_unresolved_share` in UnresolvedShareTests.cs: each at least 1.

## Known Stubs

None.

## Known Limitations

- The threshold's default (0.25) rests on the committed fixtures' shares (12.5% and 7.1%); 04-13 confirms or changes it from the private measurement.
- A project that relies on `ImplicitUsings` is handled by 04-10; a project that uses package or project references still counts those types as unresolved by design (research Pitfall 8), so a real project may fall back on the share where a build would resolve them. The share is the honest signal of that.
- A project touched only by its `.csproj` or props file has no changed `.cs` file, so a budget degradation outputs nothing for it (it is still counted in the note).
- Project-file evaluation and the changed-file parse of a degraded or project-less file are bounded by caps and by the changed-file count, not by the hard budget (Deviation 5). A run over its hard budget therefore still pays for them.
- A field's `FieldTypeResolvedId` can name a type that a repeated id carries a `#path` suffix for, so no edge appears for it; the same limitation 04-15 records for bases.
- Auto-properties produce no association edge (D-13 for C# covers field declarations only; the owner may widen it in Phase 5).
- `Box<B>` and `List<B>` are not followed even when the type argument is modelled (the plan's rule); only `B` gives an edge.

## Threat Flags

None beyond the plan's register. T-04-30 is mitigated (soft and hard budgets, cancellation, degradation to changed files; the residual is Deviation 5) and T-04-31 is mitigated (a fallback or interruption labels both sides with a reason, keeps the count when one was made, and a test asserts no `semantic` label after cancellation).

## Self-Check: PASSED

- Files found: CSharpExtractor.cs, CSharpSemantics.cs, CSharpSyntaxModel.cs, ExtractorResult.cs, TracerPipeline.cs, CliApp.cs, docs/schema/README.md, UnresolvedShareTests.cs, TimeBudgetTests.cs, AssociationEdgeTests.cs.
- Commits found as ancestors of HEAD: `5440edb`, `a572f73`, `801489c`, `a30c42e`.
