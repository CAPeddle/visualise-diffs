---
phase: 04-extractors
plan: 07
subsystem: extraction
tags: [roslyn, csharp, csproj, syntax-walker, utf8-spans, R-06, R-07, R-09]

requires:
  - phase: 04-extractors
    provides: "04-01 package approval for Microsoft.CodeAnalysis.CSharp 5.0.0 and the effective config"
  - phase: 04-extractors
    provides: "04-04 IExtractor seam, language-keyed ModelBuilder and weakest-mode labels"
  - phase: 04-extractors
    provides: "04-05 default exclusions, which the scope applies to .cs files too"
provides:
  - "Vdiff.Core.Extraction.CSharp.CSharpExtractor (Name roslyn, Extensions .cs), registered after CppExtractor in CliApp"
  - "CsprojEvaluator.Evaluate: minimal SDK-style project reader (XML data only, DTD prohibited, 1 MiB cap) giving compile items, defines and a fallback reason"
  - "CSharpSyntaxModel.Walk/Finish: the one syntax walker for ids' parts, keys, signatures, access and spans; Finish is a pass-through for 04-09"
  - "Utf8Offsets: UTF-16 position to UTF-8 byte offset and 1-based line, built from the raw bytes"
  - "The per-project mode decision (CSharpExtractor.DecideModes): both sides, one method, before any file is parsed"
  - "Reason codes reference-pack-unavailable, unsupported-sdk, unsupported-project, no-project"
affects: [04-09, 04-10, 04-11, 04-12, 04-15]

actuals:
  tokens: 12400
  tasks: 2
  commits: 3
plan_head_before: 04ace21a49016a2ff7ecda80834bf289cb6472d3
plan_head_after: 20ec5120d4554b1c3045de7bd4b4585e117dc2dc

tech-stack:
  added: ["Microsoft.CodeAnalysis.CSharp 5.0.0"]
  patterns:
    - "Syntax-only extraction: parse with CSharpParseOptions from the project's defines, create no compilation"
    - "Text and offset table come from one pass over the raw bytes; Roslyn parses Utf8Offsets.Text"
    - "A project that cannot be evaluated is labelled and still listed, never dropped or guessed"

key-files:
  created:
    - src/Vdiff.Core/Extraction/CSharp/CSharpExtractor.cs
    - src/Vdiff.Core/Extraction/CSharp/CSharpSyntaxModel.cs
    - src/Vdiff.Core/Extraction/CSharp/CsprojEvaluator.cs
    - src/Vdiff.Core/Extraction/CSharp/Utf8Offsets.cs
    - tests/Vdiff.Tests/Extraction/CSharp/CSharpFixtureModelTests.cs
    - tests/Vdiff.Tests/Extraction/CSharp/CSharpSpanTests.cs
  modified:
    - src/Vdiff.Core/Vdiff.Core.csproj
    - src/Vdiff.Core/Cli/CliApp.cs
    - tests/Vdiff.Tests/TracerEndToEndTests.cs

key-decisions:
  - "Roslyn 5.0.0 (research Open Question 6), tool record roslyn / Microsoft.CodeAnalysis.CSharp with the assembly's informational version"
  - "Roslyn parses Utf8Offsets.Text (a string built in the same pass as the offset table) instead of SourceText.From(bytes, ...), so a tree position is a table position by construction, including after an invalid byte"
  - "A changed .cs file no project holds is extracted alone as syntax-only with reason no-project, so it is never dropped silently"
  - "04-04's open item (a language prefix on duplicates lines) is left as is: ModelBuilder is not in this plan's files, and no fixture yields the same id in two languages"

patterns-established:
  - "DecideModes is the single decision point 04-15 extends with the cache read and the semantic branch"
  - "Whole-project extraction: a project is touched when a changed file is in its compile items on either side, and both sides then extract all of it"

requirements-completed: [R-06, R-07, R-09]

duration: 75min
completed: 2026-12-09
status: complete
---

# Phase 4 Plan 07: Roslyn C# extractor, syntax-only, end to end Summary

**C# is extracted in process with Roslyn from the `.csproj`'s compile items through one syntax walker with exact UTF-8 byte spans; every touched project is labelled `syntax-only` with its reason on both sides, and a refused project still lists its types.**

## Performance

- **Duration:** about 75 min (the full suite itself takes about 20)
- **Tasks:** 2 (a tracer and a test task)
- **Files:** 6 created, 3 modified

## Accomplishments

- The csharp fixture's models hold the golden ids (`class Synthetic.Orders.Foo`, `Foo<>`, `OrderService.Receipt`, `Invoice`), keys such as `Submit(Order order)` and `Reset(int to)`, the signature `bool Submit(Order order)`, `RetryCount` as `protected` and the base edge from `Invoice` with `to_name` `Document` and no `to`. Every C# file entry and the `csharp` language entry read `syntax-only` / `reference-pack-unavailable` on both sides, and the run exits 0.
- The cross-stack fixture's `class Synthetic.App.Dashboard` with `Refresh()` is in both models.
- A `Microsoft.NET.Sdk.Web` project is `syntax-only` with `unsupported-sdk` on both sides and still lists its types (R-07).
- Spans: a BOM counts 3 bytes (as the sidecar does), CRLF counts both bytes, a multi-byte or supplementary character counts its UTF-8 length, an invalid byte counts one and shifts later offsets by exactly one. A mixed BOM/CRLF/multi-byte/invalid-byte sample slices back to each declaration's first token. A mutation check (BOM bytes dropped from the table) made two span tests fail, so the tests do pin the behaviour.
- Nothing from the analysed repository runs: the project is read as XML with DTD processing prohibited and no resolver, and no compilation, analyzer, source generator or MSBuild call exists in this plan (T-04-17).

## Task Commits

1. **Task 1 (tracer): Roslyn C# extractor from the project file, syntax-only** - `0a366a4` (feat)
2. **Task 2: C# spans are exact UTF-8 byte offsets** - `212b0e9` (test)
3. **Review fix: nameless declarations and explicit interface members; no project read without a changed `.cs`** - `20ec512` (fix)

## Deviations from Plan

### Auto-fixed Issues

**1. [Rule 1 - Bug] TracerEndToEndTests expected one extractor in the run meta**
- **Found during:** Task 1 verification
- **Issue:** `TracerPipeline` records every registered extractor in `run.meta.json`, so registering `CSharpExtractor` made `AssertRunMeta`'s `Assert.Single(meta.Extractors)` fail, including on C++-only runs.
- **Fix:** the assertion now expects `["cpp-ts", "roslyn"]` in registration order, the cpp-ts tool versions unchanged and one Roslyn tool record with a non-empty version.
- **Files modified:** tests/Vdiff.Tests/TracerEndToEndTests.cs (not in this plan's `files_modified`; 04-08 and 04-14 do not list it either)
- **Commit:** 0a366a4

**2. [Rule 1 - Bug] Walker could emit an empty id or key**
- **Found during:** pre-completion review
- **Issue:** a type, method, constructor, property or field with a missing identifier (a syntax error) would give an empty `name` or `key`, which the schema forbids (`minLength` 1).
- **Fix:** such declarations are skipped; the syntax error is already in the file's `error_nodes`. Covered by a test.
- **Files modified:** src/Vdiff.Core/Extraction/CSharp/CSharpSyntaxModel.cs, tests/Vdiff.Tests/Extraction/CSharp/CSharpFixtureModelTests.cs
- **Commit:** 20ec512

**3. [Rule 2 - Correctness] Explicit interface implementations are not emitted**
- **Found during:** pre-completion review
- **Issue:** `void IFoo.Bar()` would need a key and signature spelling the README's csharp Identity section does not list, and that rule says a shape is listed before an extractor emits it. `docs/schema/README.md` belongs to 04-14 this wave.
- **Fix:** the walker skips explicit interface methods and properties. 04-09 (walker completeness) should list the spelling and emit them.
- **Commit:** 20ec512

**4. [Rule 2 - Correctness] Changed `.cs` files no project holds**
- **Issue:** the plan maps a changed file to the project whose compile items hold it, and says nothing about a file no project holds; dropping it would present partial extraction as complete. 04-10 specifies the full rule and its `no-project` reason.
- **Fix:** such a file is parsed alone (Debug defines) and labelled `syntax-only` / `no-project`; one test covers it. 04-10 refines the rule (config `csharp.projects`, test-project skipping) and its `HEAD=0` annotation for `no-project` is now stale.
- **Commit:** 0a366a4

**5. [Rule 2 - Correctness] A file in the compile items of two touched projects**
- **Fix:** it is output once, under the ordinally first project path, so its types are not listed twice. This is the rule 04-10 also states.
- **Commit:** 0a366a4

**6. [Process] Parse from the decoded string, not `SourceText.From(bytes, ...)`**
- The plan's step 5 names the bytes overload; research Code Examples say to pass the string built alongside the table. I followed the research: the text and the table are produced by one pass, so offsets are consistent whatever Roslyn's decoder would have done with an invalid byte. Consequence: a UTF-16 or other non-UTF-8 file is read as UTF-8 and reads as garbage with error nodes, where the bytes overload would have sniffed a UTF-16 BOM.
- `Utf8Offsets.Text` is a public member the plan's artifact table does not list.

**7. [Process] Task 2 had no RED run**
- Task 2 is `tdd="true"` but `Utf8Offsets` exists from task 1 (the plan itself says to fix it only where a case fails), so the span tests passed on first run and there is no `test(...)` commit ahead of a `feat(...)` one. I checked they are not vacuous with a mutation (BOM bytes dropped from the table: two tests failed), then restored the code. Task 1's tests were likewise written in the same commit as the implementation.

**8. [Process] Commit attribution trailer**
- The commits carry `Claude Sonnet 5.5`, the model that did the work, as the harness reminder directs.

## Authentication Gates

None.

## Verification

- Targeted run (`CSharpFixtureModelTests`, `ExtractorSeamTests`, `TracerEndToEndTests`, `Category=Fixtures`): 200 tests, 1 failure (the run-meta assertion in deviation 1), fixed; `TracerEndToEndTests` then passed (4). `CSharpFixtureModelTests` plus `CSharpSpanTests`: 15 passed.
- `dotnet test vdiff.sln -c Release --no-build --filter "Category!=MermaidCli"` on the final code (`20ec512`): `Passed! - Failed: 0, Passed: 1572, Skipped: 0, Total: 1572` (21 m 19 s). A first full run was stopped when a review fix needed a rebuild, so it does not count.
- The Fixtures ratchet reported no "unexpectedly matches the golden" message, so no `fixture.yml` state changed; the csharp golden stays `pending` because the diff golden has a resolved `to` on the base edge that syntax-only extraction cannot give.
- `cargo test` was not run: no Rust file changed in this plan.
- `check-public-diff.sh --cached` reported clean before each commit.
- Acceptance greps: `Microsoft.CodeAnalysis.CSharp` in Vdiff.Core.csproj 1, `new CSharpExtractor` in CliApp.cs 1, `DtdProcessing.Prohibit` 1, `0xFF` in CSharpSpanTests 2.

## Known Stubs

None. Not yet walked, by plan: record, delegate, event, indexer, operator and finalizer declarations and the members of a record (04-09), enum members (README has no entry yet, 04-09), partial-type merging (`Finish` is a pass-through; a partial type's parts are separate `ExtractedType`s with `Partial` true and `Files` set to their own path until 04-09), semantic base-edge `to` and unresolved counts (04-15).

## Known Limitations

- `duplicates` lines still carry no language (04-04's open item). It only shows when one id repeats across cpp and csharp; no fixture does, so I left it.
- Whole-project extraction reads each compile item from the exported tree directly, so the pipeline's both-sides exclusion (a file unreadable on one side is dropped from both models, D-11) does not filter a compile item that was not itself changed. Fixing it needs `TracerPipeline`, which another plan owns this wave.
- Not-yet-handled project shapes are declined (`unsupported-project`) instead of guessed: `TargetFrameworks`, `DefineConstants`, `EnableDefaultItems`, `EnableDefaultCompileItems`, explicit `Compile` items, any `Condition`, `Import`, `Target`, `$(...)` in a property, a framework other than plain `netN.M` (N at least 5), a legacy (non-SDK) project and a file over 1 MiB. 04-10 widens this.
- `LangVersion` is ignored and every file is parsed with the latest language version.
- Every project's `.csproj` files are read on both sides whenever any `.cs` file changed (04-12 bounds the count).
- `CliApp.cs` line 198 (the extractor list) is the one line a parallel plan could also touch; merge it by keeping both extractors, `CppExtractor` first.

## Threat Flags

None beyond the plan's register. T-04-17 (no execution, XML as data) and T-04-18 (1 MiB project cap, token passed to every Roslyn call, stack guard in the walker) are implemented as planned; the stack guard turns hostile nesting into a partial file (`error_nodes` plus one) instead of a crash.

## Self-Check: PASSED

- Files found: CSharpExtractor.cs, CSharpSyntaxModel.cs, CsprojEvaluator.cs, Utf8Offsets.cs, CSharpFixtureModelTests.cs, CSharpSpanTests.cs.
- Commits found as ancestors of HEAD: `0a366a4`, `212b0e9`, `20ec512`.
