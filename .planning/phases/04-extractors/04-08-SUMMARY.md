---
phase: 04-extractors
plan: 08
subsystem: extraction
tags: [cpp-cli, vcxproj, cpp-sidecar, lanes, fail-closed, R-08, R-09]

requires:
  - phase: 04-extractors
    provides: "04-02 sidecar clr flag, managed marker and features; 04-04 IExtractor seam and CppExtractor; 04-06 gcroot and handle association rule"
provides:
  - "VcxprojReader.ReadCandidates(treeRoot, exportedPaths) -> CandidateSet(Paths, SkippedItems); MaxProjectBytes 1 MiB"
  - "CppSidecar.BuildRequest/Extract overloads taking the CLR path set; SidecarType.Managed; SidecarResponse.Features; MissingClrFeatureMessage"
  - "CppExtractor lane routing: managed types are cpp-cli (scanner), native types stay cpp (syntax-only), one file entry per language, error nodes on both"
  - "cpp_cli.include and cpp_cli.exclude overrides (exclude wins)"
  - "Run note `vdiff: N C++/CLI project item(s) could not be resolved` (CppExtractor.UnresolvedItemsNote)"
affects: [04-07, 04-14, phase-05]

actuals:
  tokens: 10800
  tasks: 3
  commits: 4
plan_head_before: 04ace21a49016a2ff7ecda80834bf289cb6472d3
plan_head_after: 51be325153b19a6c8675d0b8988a30af13b50444

tech-stack:
  added: []
  patterns:
    - "additive overloads: the 3-argument BuildRequest and 4-argument Extract stay and delegate with an empty CLR set, so no other plan's caller changes"
    - "a request header field that is written only when true (`clr`), so a request without candidates is byte-identical to v0"
    - "hostile XML is read with DTD prohibited, no resolver, a size cap, and the element's own text only (never XElement.Value)"

key-files:
  created:
    - src/Vdiff.Core/Extraction/VcxprojReader.cs
    - tests/Vdiff.Tests/Extraction/VcxprojReaderTests.cs
    - tests/Vdiff.Tests/Extraction/CppCliLaneTests.cs
  modified:
    - src/Vdiff.Core/Extraction/CppSidecar.cs
    - src/Vdiff.Core/Extraction/CppExtractor.cs
    - tests/fixtures/cross-stack/fixture.yml

key-decisions:
  - "The unresolved-item run note carries the larger side's count, not the sum, so a project both sides hold unchanged counts once and the pipeline's duplicate drop leaves one line"
  - "A CLR file whose types are all managed gets only the cpp-cli entry; the cpp entry appears only when the file also holds a native type or no managed type"
  - "Project item paths match exported paths ordinally; a case mismatch between a vcxproj item and the git path is not resolved (logged below)"

requirements-completed: [R-08, R-09]

coverage:
  - id: D1
    description: "Cross-stack wrapper types EngineWrapper and EngineEvents are cpp-cli, Engine stays cpp, the cpp-cli file entry and language entry are scanner, no edges"
    requirement: R-08
    verification:
      - kind: integration
        ref: "tests/Vdiff.Tests/Extraction/CppCliLaneTests.cs#Cross_stack_puts_the_wrapper_types_in_the_cpp_cli_lane_labelled_scanner_and_the_native_type_stays_cpp"
        status: pass
    human_judgment: false
  - id: D2
    description: "CLR support rules and tree confinement of the project reader (true/NetCore only, CompileAsManaged per item, escaping/property/wildcard items skipped and counted, DOCTYPE refused, size cap, deep nesting)"
    requirement: R-08
    verification:
      - kind: unit
        ref: "tests/Vdiff.Tests/Extraction/VcxprojReaderTests.cs"
        status: pass
    human_judgment: false
  - id: D3
    description: "A sidecar response without the clr feature stops a run that sent a CLR file (exit 1, fixed message, no output files) and is accepted when none was sent"
    requirement: R-08
    verification:
      - kind: integration
        ref: "tests/Vdiff.Tests/Extraction/CppCliLaneTests.cs#A_response_without_the_clr_feature_for_a_request_that_sent_a_clr_file_exits_1_with_the_fixed_message_and_writes_nothing"
        status: pass
    human_judgment: false
  - id: D4
    description: "cpp_cli include/exclude overrides, enum class in the lane, mixed-file entries with equal error nodes, gcroot association to a modelled managed type only"
    requirement: R-09
    verification:
      - kind: integration
        ref: "tests/Vdiff.Tests/Extraction/CppCliLaneTests.cs (override, enum/mixed, error-node and gcroot tests)"
        status: pass
    human_judgment: false

duration: about 75min (start time was not captured, estimate)
completed: 2026-12-09
status: complete
---

# Phase 4 Plan 08: C++/CLI lane Summary

**C++/CLI types now reach their own `cpp-cli` lane labelled `scanner`: candidate files come from `.vcxproj` CLR support or `cpp_cli` config globs, are sent to the sidecar with `clr`, and a sidecar that cannot scan them stops the run with a fixed message.**

## Accomplishments

- `VcxprojReader` reads every exported `.vcxproj`: `CLRSupport` `true` or `NetCore` (any property group) makes the project's `ClInclude` and `ClCompile` items candidates; `Pure`, `Safe`, `OldSyntax`, `false` and absent do not; `CompileAsManaged` `true` makes a single item a candidate. Items outside the tree, holding `$(`, wildcards, rooted or drive paths are skipped and counted. Project files are read with DTD processing prohibited, no resolver, a 1 MiB cap, and failures skip and count.
- `CppSidecar` writes `clr: true` per candidate (only when true, so other requests are unchanged), reads `features` and the type `managed` marker, and throws `MissingClrFeatureMessage` when a CLR file was sent and the response lacks `clr`.
- `CppExtractor` routes managed types to `cpp-cli`, writes one file entry per language present (`cpp-cli`/`scanner`, `cpp`/`syntax-only`) with the file's error nodes on both, and applies `cpp_cli.include`/`exclude` (exclude wins).
- Cross-stack: `EngineWrapper` and `EngineEvents` are `cpp-cli`, `Engine` is `cpp`, no edges (criterion 3). `enum class` in a CLR file is `cpp-cli` (research A6, pinned). `gcroot<Target^>` gives an association edge to the modelled `cpp-cli` type only.

## Task Commits

1. **Task 1 (tracer): the cross-stack wrapper reaches the cpp-cli lane end to end** - `d9de558` (feat). Tracer gate (end-of-phase mode, automated-only verify): `<verify>` re-run after the commit, passed (222 tests). Tracer verified end-to-end, expanding.
2. **Task 2: the project reader's rules, limits and confinement** - `a98ce34` (test)
3. **Task 3: config overrides, enum class, mixed files and the gcroot association** - `7f57d92` (feat; the tests only, see deviations)
4. **Review follow-up: deep-nesting stack overflow, run-note count, schema gate** - `51be325` (fix)

## Files Created/Modified

- `src/Vdiff.Core/Extraction/VcxprojReader.cs` - candidate search over `.vcxproj` files
- `src/Vdiff.Core/Extraction/CppSidecar.cs` - `clr` request field, `Managed`, `Features`, `MissingClrFeatureMessage`, additive overloads
- `src/Vdiff.Core/Extraction/CppExtractor.cs` - candidates, overrides, lane routing, per-language file entries, run note
- `tests/Vdiff.Tests/Extraction/VcxprojReaderTests.cs`, `CppCliLaneTests.cs` - 37 and 13 tests
- `tests/fixtures/cross-stack/fixture.yml` - comment corrected: the lane comes from CLRSupport, no config key

## Decisions Made

See `key-decisions`. Design notes beyond the plan's list: public signatures other plans call are untouched (`CppExtractor.Map(response, macros)`, `CppSidecar.BuildRequest` 3 arguments, `Extract` 4 arguments); the new behaviour is in overloads. `ExtractorOutput.Notes` carries the run note on both sides' outputs.

## Deviations from Plan

### Auto-fixed Issues

**1. [Rule 1 - Bug] `XElement.Value` overflows the stack on a deeply nested project**
- **Found during:** review after Task 3 (a reviewer pointed at the risk; the new test reproduced it as a process crash)
- **Issue:** the reader took the text of `CLRSupport` and `CompileAsManaged` through `XElement.Value`, which recurses once per nesting level. A project of about 420 KB (under the 1 MiB cap) with 60,000 nested elements killed the test host, against T-04-21's "skip and count".
- **Fix:** read only the element's own text nodes; a nested element is not a plain value.
- **Files modified:** `src/Vdiff.Core/Extraction/VcxprojReader.cs`, `tests/Vdiff.Tests/Extraction/VcxprojReaderTests.cs`
- **Commit:** `51be325`

**2. [Plan wording] Task 3's `CppExtractor` change landed in Task 1's commit.** The `cpp_cli` override code was small and shared the candidate path, so it was written with the lane in Task 1; Task 3's commit holds its tests. The tdd tasks' tests were green on first run (the code existed), so no RED was observed for Tasks 2 and 3. The one RED I did observe is the stack overflow above.

**Run-note count (discretion):** the first version summed both sides' skipped items, so an unchanged project with two bad items read as 4. It now reports the larger side's count (2).

## Known Limits (labelled, not stubs)

- A vcxproj item whose case differs from the git path (`Foo.h` against `foo.h`) is not resolved, because git paths are case-sensitive and matching is ordinal. Not counted either (it is inside the tree). A case-insensitive fallback would be a follow-up.
- `CompileAsManaged` in an `ItemDefinitionGroup` (a default for all items) is not read; only per-item metadata is.
- No cap on the number of project files (research V5 names a project-count cap); each is capped at 1 MiB and read once.
- `docs/schema/README.md` does not yet describe the two-entries-per-path shape of a mixed CLR file; that file belongs to 04-14, so it is deferred to that plan or the phase review.

## Ratchet and orchestrator notes

- The cross-stack outputs stay `state: pending`: the CLI here registers only the C++ extractor, so the diff cannot match its golden (it holds a `csharp` type and a package update) until 04-07 merges. Nothing was flipped, no extractor and no golden was edited. After the merge, `FixtureGoldenTests` may report that cross-stack unexpectedly matches; flip its `state` then, as the message says.
- `CliApp.cs` is unchanged (04-07 owns it); it still builds `new CppExtractor(CppSidecar.Locate(), SidecarLimits.Default)`, which works with the new code.

## Verification Run

- Release build `dotnet build vdiff.sln -c Release` and `dotnet test vdiff.sln -c Release --no-build --filter "Category!=MermaidCli"` on the final code (`51be325`): Build succeeded, 0 warnings; `Passed! - Failed: 0, Passed: 1607, Skipped: 0, Total: 1607`. An earlier full run on the code before the review follow-up (`7f57d92`) passed 1606.
- `cargo test` not run: no Rust file was touched. The sidecar was built (`cargo build --release --locked`) for the tests.
- Public-diff guard printed `clean: no target names in diff (--cached)` before all four commits.

## Threat Flags

None. T-04-20 (stale sidecar) is mitigated by the fail-closed check; T-04-21 (project files) by the DTD-prohibited reader, the 1 MiB cap, tree confinement, no property expansion and skip-and-count on failure; T-04-SC installs no package.

## Self-Check: PASSED

- `VcxprojReader.cs`, `VcxprojReaderTests.cs` and `CppCliLaneTests.cs` exist; commits `d9de558`, `a98ce34`, `7f57d92` and `51be325` are ancestors of HEAD.
