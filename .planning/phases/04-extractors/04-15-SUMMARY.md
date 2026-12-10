---
phase: 04-extractors
plan: 15
subsystem: extraction
tags: [roslyn, csharp, semantic, reference-packs, metadata-references, unresolved-symbols, R-06, R-07, R-09]

requires:
  - phase: 04-extractors
    provides: "04-07 C# syntax path: CSharpExtractor, DecideModes as the one per-project mode decision, the one syntax walker"
  - phase: 04-extractors
    provides: "04-06 AssociationResolver and ModelBuilder taking the C# resolved id as given"
  - phase: 04-extractors
    provides: "04-14 side-coded parse-failure exclusions in TracerPipeline"
provides:
  - "ReferencePacks(cacheRoot, offline), FromEnvironment(), TryGetReferences(tfm, out dlls, out reason), the PackPin table with the net10.0 row, EntryDirectory"
  - "CSharpExtractor(ReferencePacks): DecideModes is now an instance method with the semantic branch; reason code unsupported-target-framework"
  - "CSharpSemantics: base ResolvedId from the semantic model and the per-file unresolved-reference count (ExtractedFile.UnresolvedSymbols)"
  - "TestReferencePacks module initializer: hermetic net10.0 pack for every test, offline mode"
  - "README Identity csharp: the C# signature rule; Edge resolution: a C# base the model does not hold has no to"
affects: [04-09, 04-10, 04-11, 04-12, 04-13]

actuals:
  tokens: 14800
  tasks: 3
  commits: 4
plan_head_before: afcb38ee7bba749da7b202fda0dd05cf5a3b8780
plan_head_after: 455ce06c3f2473f10a8e76031c9f08b86ca2e020

tech-stack:
  added: []
  patterns:
    - "Semantic mode only enriches: ids, keys and signatures come from the walker, so a mode change moves none of them"
    - "One CSharpCompilation per touched project and side, metadata references only (no analyzers, generators, emit, MSBuild)"
    - "Metadata references are created once per assembly path per run and shared across projects"

key-files:
  created:
    - src/Vdiff.Core/Extraction/CSharp/ReferencePacks.cs
    - src/Vdiff.Core/Extraction/CSharp/CSharpSemantics.cs
    - tests/Vdiff.Tests/Support/TestReferencePacks.cs
  modified:
    - src/Vdiff.Core/Extraction/CSharp/CSharpExtractor.cs
    - src/Vdiff.Core/Extraction/CSharp/CSharpSyntaxModel.cs
    - src/Vdiff.Core/Cli/CliApp.cs
    - docs/schema/README.md
    - tests/Vdiff.Tests/Extraction/CSharp/CSharpFixtureModelTests.cs

key-decisions:
  - "A base's ResolvedId is set only when the resolved id is one the walker emitted for that project, so every C# to names a type of the model (see Deviations 1)"
  - "A project's references come from the pin table and a complete cache entry only; no network in this plan (04-11 adds the download)"
  - "When the sides differ in outcome the project is syntax-only on both with head's reason, as for export skips"
  - "A file whose walk hit hostile nesting stays out of the compilation and is still labelled semantic with error_nodes plus one, so the project's mode never changes for it"

patterns-established:
  - "CapturingExtractor (test): wrap an IExtractor to read what the model has no field for, such as the per-file unresolved count"

requirements-completed: [R-06, R-07, R-09]

duration: about 1.5 h wall clock, most of it full-suite runs
completed: 2026-12-10
status: complete
---

# Phase 4 Plan 15: Semantic C# extraction from cached reference packs Summary

**A touched C# project whose target framework's reference pack is in the local cache is compiled in process against the pack's assemblies as metadata references only and read as `semantic`: the Invoice base edge resolves to `class Synthetic.Orders.Document`, the `csharp` language entry reports 1 unresolved symbol, and a missing or unsupported pack degrades both sides to `syntax-only` with a reason and unchanged ids.**

## Accomplishments

- `ReferencePacks` holds the pin table (`net10.0`: Microsoft.NETCore.App.Ref 10.0.15, folder `ref/net10.0/`) and reads `<cache>/<id-lower>/<version>/` when its `.complete` marker exists. `TryGetReferences` returns the managed DLLs (filtered with `PEReader.HasMetadata`, ordinal-sorted) or `reference-pack-unavailable`; a framework with no row gives `unsupported-target-framework`. The cache root is `VDIFF_REFPACK_CACHE`, else local application data plus `vdiff/refpacks`; `VDIFF_REFPACK_OFFLINE=1` is read and kept for 04-11. Results are cached per framework in the instance.
- `CSharpExtractor.DecideModes` now: an evaluator refusal on either side wins as before; otherwise the project is `semantic` only if `TryGetReferences` succeeds for the side(s) it is on, else `syntax-only` on both sides with head's reason (base's when only base fails). A project on one side only needs that side's pack.
- Semantic branch: parse every compile item (unchanged), then one `CSharpCompilation` (`DynamicallyLinkedLibrary`, `concurrentBuild: false`) over the parsed trees and the pack DLLs, no analyzers, generators or emit. Every Roslyn call that takes a token gets `side.Budget.Hard`. `CSharpSemantics.ResolveBases` sets `ResolvedId` and `CountUnresolved` counts declaration-level type references whose type is null or an error type (bases, field, property, event, indexer, method, operator, conversion and delegate types, and parameter types, including primary-constructor parameters). Bodies are never bound.
- Ids, keys and signatures still come only from the walker. The csharp fixture's semantic and `syntax-only` runs give identical ids, keys, signatures and base lists (tested), and a project whose framework changes between the sides is decided once for both.
- Hermetic tests: `TestReferencePacks` (a `[ModuleInitializer]`) builds a temporary `net10.0` cache entry from the running runtime's managed assemblies when `VDIFF_REFPACK_CACHE` is unset, sets offline mode, and deletes the directory at process exit. A private run that sets the variable is left alone.
- README: the C# signature rule is written in Identity `csharp` (return or member type, name with type parameters, parameter list as written with whitespace collapsed; no modifier, attribute, accessor list, constraint clause or body). Every emitted signature already followed it, so `CSharpSyntaxModel` gained only the `WalkDeclarations` entry point the semantic pass needs.
- The two fixtures: the `csharp` golden's `to` for the Invoice edge is `class Synthetic.Orders.Document`; the cross-stack `Dashboard` is `semantic` on both sides. Two runs over the same commits write byte-identical base and head model files.

## Task Commits

1. **Task 1 (tracer): semantic C# extraction from cached reference packs** - `fbb1745` (feat)
2. **Task 2: fallback labels and unresolved-symbol counts** - `44ec75a` (feat; test-only, see Deviations 3)
3. **Task 3: the C# signature rule; deterministic C# output** - `51cecc3` (docs)
4. **Review fix: a base the model does not hold has no `to`; literal reason codes in tests** - `455ce06` (fix)

The tracer feedback gate: the task's `<verify>` filter (`CSharpFixtureModelTests`, `ExtractorSeamTests`, `Category=Fixtures`) was re-run end to end before task 2: 197 passed, 0 failed.

## Deviations from Plan

### Auto-fixed Issues

**1. [Rule 2 - Correctness] A base resolves only to a type of the model**
- **Found during:** pre-completion review
- **Issue:** the plan says a base's `ResolvedId` is null when the symbol is an error type or not a modelled kind. Taken literally, `: System.IDisposable` would give `to: interface System.IDisposable`, an edge to a type no model holds; `ModelBuilder` takes the C# id as given and nothing downstream checks it, while C++ edges and C# association edges (04-06) only ever name modelled types.
- **Fix:** `ResolveBases` sets `ResolvedId` only when the id is one the walker emitted for the project. The README Edge resolution paragraph says so, and a test pins a framework base (written name kept, no `to`, not an unresolved symbol).
- **Files modified:** src/Vdiff.Core/Extraction/CSharp/CSharpSemantics.cs, docs/schema/README.md, tests/Vdiff.Tests/Extraction/CSharp/CSharpFixtureModelTests.cs
- **Commits:** fbb1745, 455ce06

**2. [Process] A new file outside `files_modified`**
- The semantic enrichment lives in `src/Vdiff.Core/Extraction/CSharp/CSharpSemantics.cs` rather than inside `CSharpExtractor.cs`, which would have grown past what one file should hold. `CSharpSyntaxModel.cs` also gained `WalkDeclarations` and the internal `WalkedType` in task 1, so the semantic pass enriches exactly the types the walker emitted; `Walk` keeps its signature.

**3. [Process] Unresolved counts landed in the task 1 commit; no RED run observed**
- The semantic file entries are built in the same method that resolves bases, so the unresolved count was written with task 1. Task 2 is therefore tests only under a `feat` message. Tasks 2 and 3 are `tdd="true"` but their behaviour was already in place, so their tests passed on first run. Instead of a RED run, a mutation check was made on task 2: with the counter turned into a no-op, the two count tests failed (2 failures), and the code was restored. Task 1's test edits were written before the implementation (they could not compile without the new constructor) but no failing run was observed before it existed.

**4. [Rule 1 - Plan wording] Per-file unresolved counts are not in the model file**
- The plan says each C# file entry carries its count. `ModelFileEntry` and the model schema have no per-file field (only the language entry's sum, schema line `unresolved_symbols`), and the schema is not widened here. The per-file count lives on `ExtractedFile.UnresolvedSymbols`, which `ModelBuilder` sums and 04-12 reads. The test reads it through a wrapping `IExtractor` (`CapturingExtractor`); the language sum is asserted from the model.

**5. [Process] README rule goes beyond the plan's wording**
- The plan's rule lists no modifier, attribute, accessor list and body. The written rule also says no constraint clause (the walker never emitted one) and that an attribute on a parameter stays, because it is part of the parameter list as written. Whitespace rule: each run of whitespace, comments or line ends between two tokens is one space, which is what `Collapse` does (a parameter list that starts on a new line therefore reads `( Order order)`; the rule's text does not trim next to parentheses).

**6. [Process] Commit attribution trailer**
- The commits carry `Claude Sonnet 5.5`, the model that did the work, as the harness reminder directs.

## Authentication Gates

None.

## Verification

- Task 1 filter: 197 passed, 0 failed. Task 2 and 3 filter (`CSharpFixtureModelTests`, `Category=Contract`): 166 passed, 0 failed at `51cecc3`; the fix commit's filter run (adds `RepoHygiene`): 218 passed, 0 failed.
- The Fixtures ratchet reported no "unexpectedly matches the golden" message, so no `fixture.yml` state changed: the csharp diff golden stays `pending` because the diff itself is Phase 5's.
- Full suite on the final code (`455ce06`, `dotnet build` then `dotnet test --no-build --filter "Category!=MermaidCli"`): `Passed! - Failed: 0, Passed: 1641, Skipped: 0, Total: 1641` (20 m 28 s). An earlier full run was stopped when a review fix needed a rebuild, so it does not count.
- `cargo test --locked --manifest-path extractors/cpp-ts/Cargo.toml`: 158 passed, 0 failed (no Rust file changed).
- `check-public-diff.sh --cached` printed `clean` before every commit.
- Acceptance greps: `ReferencePacks.FromEnvironment()` in CliApp.cs 1; `ModuleInitializer` in TestReferencePacks.cs 1; `unsupported-target-framework` in CSharpFixtureModelTests.cs 2; `accessor list` in README 1.
- No test downloads: the initializer sets offline mode, and `ReferencePacks` has no network code in this plan.

## Known Stubs

None.

## Known Limitations

- A base that is a partial or repeated type gets a `to` without the `#path` suffix `ModelBuilder` adds to a repeated id, and the walker still emits one type per part until 04-09 merges partials; such a `to` may name no id of the model.
- Implicit usings are not synthesised (04-10, research Pattern 6 and Pitfall 7), so a project that relies on `ImplicitUsings` over-counts unresolved symbols for `List<>`, `Task` and the like. `LangVersion`, `Nullable` and package or project references are also ignored, so those types are unresolved by design (research Pitfall 8).
- A file in the compile items of two touched projects is compiled only with the project that owns its output, so the other project may count more unresolved symbols.
- The `net10.0` SHA-512 is copied from the research table and was not cross-checked against the nuget.org catalog; nothing here verifies a download, so that is left for 04-11, which must do it at pin time.
- `core-library-missing` (research A4) is not implemented: a cache entry with no core library compiles with errors that raise the unresolved count instead.
- The compilation's hard-budget token is honoured between files and in every call that takes one; a compilation that has started does not stop mid-file (04-12 wires the budget).

## Threat Flags

None beyond the plan's register. T-04-34 is implemented as planned: the compilation has metadata references only, no analyzers, source generators or emit; pack files are only opened for headers (`PEReader`) and by Roslyn for metadata, and no assembly is ever loaded for execution.

## Self-Check: PASSED

- Files found: ReferencePacks.cs, CSharpSemantics.cs, CSharpExtractor.cs, CSharpSyntaxModel.cs, TestReferencePacks.cs, CSharpFixtureModelTests.cs, docs/schema/README.md.
- Commits found as ancestors of HEAD: `fbb1745`, `44ec75a`, `51cecc3`, `455ce06`.
