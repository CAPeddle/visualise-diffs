---
phase: 04-extractors
verified: 2026-12-12T00:50:00Z
status: human_needed
score: 6/9 must-haves verified
covered_files:
  - ".planning/phases/04-extractors/04-01-PLAN.md"
  - ".planning/phases/04-extractors/04-01-SUMMARY.md"
  - ".planning/phases/04-extractors/04-02-PLAN.md"
  - ".planning/phases/04-extractors/04-02-SUMMARY.md"
  - ".planning/phases/04-extractors/04-03-PLAN.md"
  - ".planning/phases/04-extractors/04-03-SUMMARY.md"
  - ".planning/phases/04-extractors/04-04-PLAN.md"
  - ".planning/phases/04-extractors/04-04-SUMMARY.md"
  - ".planning/phases/04-extractors/04-05-PLAN.md"
  - ".planning/phases/04-extractors/04-05-SUMMARY.md"
  - ".planning/phases/04-extractors/04-06-PLAN.md"
  - ".planning/phases/04-extractors/04-06-SUMMARY.md"
  - ".planning/phases/04-extractors/04-07-PLAN.md"
  - ".planning/phases/04-extractors/04-07-SUMMARY.md"
  - ".planning/phases/04-extractors/04-08-PLAN.md"
  - ".planning/phases/04-extractors/04-08-SUMMARY.md"
  - ".planning/phases/04-extractors/04-09-PLAN.md"
  - ".planning/phases/04-extractors/04-09-SUMMARY.md"
  - ".planning/phases/04-extractors/04-10-PLAN.md"
  - ".planning/phases/04-extractors/04-10-SUMMARY.md"
  - ".planning/phases/04-extractors/04-11-PLAN.md"
  - ".planning/phases/04-extractors/04-11-SUMMARY.md"
  - ".planning/phases/04-extractors/04-12-PLAN.md"
  - ".planning/phases/04-extractors/04-12-SUMMARY.md"
  - ".planning/phases/04-extractors/04-13-PLAN.md"
  - ".planning/phases/04-extractors/04-13-SUMMARY.md"
  - ".planning/phases/04-extractors/04-14-PLAN.md"
  - ".planning/phases/04-extractors/04-14-SUMMARY.md"
  - ".planning/phases/04-extractors/04-15-PLAN.md"
  - ".planning/phases/04-extractors/04-15-SUMMARY.md"
  - "docs/how-to/private-fixtures.md"
  - "docs/schema/README.md"
  - "docs/spikes/S3-csharp-semantic-local.md"
  - "docs/trials/private-fixtures.md"
  - "extractors/cpp-ts/src/blank.rs"
  - "extractors/cpp-ts/src/clr.rs"
  - "extractors/cpp-ts/src/extract.rs"
  - "extractors/cpp-ts/src/main.rs"
  - "extractors/cpp-ts/src/protocol.rs"
  - "src/Vdiff.Core/Cli/CliApp.cs"
  - "src/Vdiff.Core/Cli/CliOptions.cs"
  - "src/Vdiff.Core/Config/ConfigLoader.cs"
  - "src/Vdiff.Core/Config/DefaultExclusions.cs"
  - "src/Vdiff.Core/Config/VdiffConfig.cs"
  - "src/Vdiff.Core/Extraction/CSharp/CSharpExtractor.cs"
  - "src/Vdiff.Core/Extraction/CSharp/CSharpSemantics.cs"
  - "src/Vdiff.Core/Extraction/CSharp/CSharpSyntaxModel.cs"
  - "src/Vdiff.Core/Extraction/CSharp/CsprojEvaluator.cs"
  - "src/Vdiff.Core/Extraction/CSharp/ReferencePacks.cs"
  - "src/Vdiff.Core/Extraction/CSharp/Utf8Offsets.cs"
  - "src/Vdiff.Core/Extraction/CppExtractor.cs"
  - "src/Vdiff.Core/Extraction/CppSidecar.cs"
  - "src/Vdiff.Core/Extraction/ExtractorResult.cs"
  - "src/Vdiff.Core/Extraction/VcxprojReader.cs"
  - "src/Vdiff.Core/Model/AssociationResolver.cs"
  - "src/Vdiff.Core/Model/ExclusionReasons.cs"
  - "src/Vdiff.Core/Model/ModelBuilder.cs"
  - "src/Vdiff.Core/Pipeline/Exclusions.cs"
  - "src/Vdiff.Core/Pipeline/TracerPipeline.cs"
  - "src/Vdiff.Core/Scope/ScopeFilter.cs"
  - "src/Vdiff.Core/Vdiff.Core.csproj"
  - "tests/Vdiff.Tests/CliOptionsTests.cs"
  - "tests/Vdiff.Tests/Config/ConfigFromBaseTreeTests.cs"
  - "tests/Vdiff.Tests/Config/ConfigLoaderTests.cs"
  - "tests/Vdiff.Tests/Config/ConfigUnionTests.cs"
  - "tests/Vdiff.Tests/Config/DefaultExclusionTests.cs"
  - "tests/Vdiff.Tests/Diff/ModelBuilderTests.cs"
  - "tests/Vdiff.Tests/Diff/ModelDifferTests.cs"
  - "tests/Vdiff.Tests/Extraction/AssociationEdgeTests.cs"
  - "tests/Vdiff.Tests/Extraction/BlankingEndToEndTests.cs"
  - "tests/Vdiff.Tests/Extraction/CSharp/CSharpFixtureModelTests.cs"
  - "tests/Vdiff.Tests/Extraction/CSharp/CSharpProjectScopeTests.cs"
  - "tests/Vdiff.Tests/Extraction/CSharp/CSharpSpanTests.cs"
  - "tests/Vdiff.Tests/Extraction/CSharp/CSharpWalkerTests.cs"
  - "tests/Vdiff.Tests/Extraction/CSharp/CsprojEvaluatorTests.cs"
  - "tests/Vdiff.Tests/Extraction/CSharp/ReferencePackTests.cs"
  - "tests/Vdiff.Tests/Extraction/CSharp/TimeBudgetTests.cs"
  - "tests/Vdiff.Tests/Extraction/CSharp/UnresolvedShareTests.cs"
  - "tests/Vdiff.Tests/Extraction/CppCliLaneTests.cs"
  - "tests/Vdiff.Tests/Extraction/CppFixtureModelTests.cs"
  - "tests/Vdiff.Tests/Extraction/ExtractorSeamTests.cs"
  - "tests/Vdiff.Tests/Extraction/ModelLabelTests.cs"
  - "tests/Vdiff.Tests/Extraction/OneSidedSidecarFailureTests.cs"
  - "tests/Vdiff.Tests/Extraction/VcxprojReaderTests.cs"
  - "tests/Vdiff.Tests/Fixtures/FixtureConfig.cs"
  - "tests/Vdiff.Tests/Fixtures/FixtureHarness.cs"
  - "tests/Vdiff.Tests/Fixtures/FixtureHarnessTests.cs"
  - "tests/Vdiff.Tests/Fixtures/PrivateFixtureTests.cs"
  - "tests/Vdiff.Tests/Fixtures/PrivateFixtures.cs"
  - "tests/Vdiff.Tests/Git/ChangeSetTests.cs"
  - "tests/Vdiff.Tests/Git/TreeExportTests.cs"
  - "tests/Vdiff.Tests/Git/UnreadableSideTests.cs"
  - "tests/Vdiff.Tests/Safety/RepoHygieneTests.cs"
  - "tests/Vdiff.Tests/Safety/SidecarBoundsTests.cs"
  - "tests/Vdiff.Tests/Support/TestReferencePacks.cs"
  - "tests/Vdiff.Tests/TracerEndToEndTests.cs"
  - "tests/fixtures/README.md"
  - "tests/fixtures/cross-stack/fixture.yml"
covered_digest: "v4:sha256:2cc47d0af5d2e0cafafddbfaf987dfaac597d62178466ba53908d9f935de7d99"
behavior_unverified: 0
overrides_applied: 0
human_verification:
  - test: "Confirm the basis of the criterion 1 verdict (at least 95% of members correct on the private C++ sample)"
    expected: "The owner confirms the check counted name, kind, access and signature as recorded in 04-13-SUMMARY, and that counting C++ constructors as kind method (the schema enum has constructor; the C# extractor emits it) did not hide a mismatch. The only public evidence is one SUMMARY sentence; every private-fixture row in docs/trials/private-fixtures.md is PENDING"
    why_human: "The sample lives on the private clone and its figures must not enter this public repository, so no automated check or reviewer here can see it"
  - test: "Decide whether S3 (SPK-03) may stay closed with the current Outcome"
    expected: "Either accept the Outcome as written (semantic C# did not run on the measured project because its project files use an unsupported import; threshold default kept on absent evidence), or open a follow-up to support the common Import forms and re-measure. The S3 Question asks whether local semantic extraction is useful; the Outcome does not answer it"
    why_human: "Whether closing a spike on absent evidence is acceptable is a product-owner call, and the evidence needed (a semantic run on the real target) is private"
  - test: "Accept or reject the R-03 concurrency truth (04-05, marked verification: backstop)"
    expected: "The owner accepts that the scope decision is a pure function of the path and the base-tree config (read in DefaultExclusions.cs and ScopeFilter.cs: static readonly arrays, no mutable static state, a Matcher built per ScopeFilter instance) with no test that runs two scope decisions concurrently, or asks for one"
    why_human: "A backstop truth abstains without a wired held-out or property-based test or directly observed behavior; presence of pure code does not qualify (status insufficient_spec)"
  - test: "Review the judgment-tier prohibitions (unverified-prohibition, human review recommended)"
    expected: "Each prohibition listed under Prohibitions below reads as honoured. The verdicts here are a non-authoritative LLM judgment backed by the cited code and tests, not a deterministic enforcement"
    why_human: "Judgment-tier prohibitions need explicit human resolution in interactive verification"
---

# Phase 4: Extractors Verification Report

**Phase Goal:** Every in-scope language is extracted into `vdiff-model/v1` for both commits, and each file and language states honestly how it was extracted.
**Verified:** 2026-12-12T00:50:00Z
**Status:** human_needed
**Re-verification:** No, initial verification

The implementation delivers the goal on every synthetic and public check. Three items rest on evidence this repository cannot hold (a private-sample member check, the S3 outcome on absent evidence, and one backstop truth), so the status is `human_needed`, not `passed`. No roadmap success criterion is FAILED.

## Goal Achievement

### Observable Truths

Roadmap success criteria are the contract. Plan truths that add detail are folded in under the criterion they serve.

| # | Truth | Status | Evidence |
| - | ----- | ------ | -------- |
| 1a | SC1, synthetic part: C++ classes, structs, enums, nested types, bases and members with access sections extract syntax-only after configured macros are blanked length-preservingly, spans stay valid | VERIFIED | `extractors/cpp-ts/src/blank.rs` replaces whole-word occurrences with spaces on raw bytes, skips preprocessor lines, never changes length (module doc and body read). Read from the base config's `blank` list in `ConfigLoader` and passed by `CppExtractor.ExtractSide` (`side.Config.Blank`). `cargo test --release --offline` in `extractors/cpp-ts`: 158 passed, 0 failed (includes blanking, CLR and robustness tests). `BlankingEndToEndTests` and `CppFixtureModelTests` passed in the .NET run below |
| 1b | SC1, private part: a private sample checked in the target organisation shows at least 95% of members correct | ? UNCERTAIN | Owner verdict "met" recorded in `04-13-SUMMARY.md` (basis: name, kind, access, signature; small sample; modifiers not counted). No public artifact can show it, and `docs/trials/private-fixtures.md` shows all five shapes PENDING. Routed to human verification |
| 2a | SC2, synthetic part: C# files listed from `.csproj` compile items (SDK-style and legacy); types, members, accessibility, partials, generics extracted with Roslyn from the project file and the framework's reference assemblies, no MSBuild or Visual Studio; deterministic | VERIFIED | `CsprojEvaluator` reads project XML only (DTD off, no resolver, 1 MiB cap). `CSharpExtractor` compiles in process against pack assemblies as metadata references (no analyzers, generators or emit). `ReferencePacks.Pins` holds real SHA-512 pins for net10.0 down to net461 and netstandard. `CSharpFixtureModelTests` passed, including `Two_runs_over_the_same_commits_give_byte_identical_base_and_head_model_files`, `The_csharp_fixture_models_hold_the_golden_ids_keys_and_signatures_and_label_every_file_semantic`, and the unresolved-count tests. Legacy projects: I ran `CsprojEvaluator.Evaluate` from a scratch program over a legacy-style project carrying both usual `Import` elements (Microsoft.Common.props and Microsoft.CSharp.targets) and explicit `Compile` items: result `reason=unsupported-import tfm=net48 items=p/a.cs,p/sub/b.cs`. So a realistic legacy project still has its files listed, but never reaches semantic mode (see Warnings) |
| 2b | SC2, fallback: when references are insufficient the extractor falls back to syntax-only and reports the unresolved-symbol count and the reason | VERIFIED | `CSharpExtractor.DecideModes` and `ProjectMode.SyntaxOnly(reason)` give `reference-pack-unavailable`, `unsupported-target-framework`, `unsupported-*`, `unresolved-over-threshold`, `core-library-missing`, `time-budget`, `no-project`. `UnresolvedShareTests` passed (boundary cases at 0.1, 0.3, 0.7, threshold 0 and 1). Named tests passed: `An_interrupted_extraction_never_yields_a_model_labelled_stronger_than_what_completed`, `A_project_only_the_head_side_cannot_finish_is_degraded_on_the_base_side_too`, `Past_the_hard_budget_the_same_result_follows_and_the_cpp_files_are_extracted_as_usual` (4 of 4 passed with `Two_runs_restoring_the_same_pack_at_once_both_succeed_and_leave_one_complete_entry`) |
| 2c | SC2, S3 record: the S3 record (SPK-03) states the method and decision for local semantic quality measured on the development laptop | ? UNCERTAIN | `docs/spikes/S3-csharp-semantic-local.md` is `status: closed`, 2026-12-10, with Method, Metrics, Decision rule, Outcome and Superseded test, generic text only. The Outcome says semantic extraction did not run on the measured project (unsupported import), every file fell back, and the 0.25 default stays because the share could not be measured. The plan-13 truth also asked the Outcome to state "whether local semantic extraction is useful"; it does not. A decision on absent evidence, flagged by the executor itself (04-13 open item 3). Routed to human verification |
| 3 | SC3: in the cross-stack fixture the scanner places the C++/CLI wrapper type in its own "managed wrapper" lane (managed-type declarations and `gcroot<>` members) | VERIFIED | `CppCliLaneTests.Cross_stack_puts_the_wrapper_types_in_the_cpp_cli_lane_labelled_scanner_and_the_native_type_stays_cpp` (read and passed): `EngineWrapper` and `EngineEvents` (native class holding `gcroot<System::Object^>`) are language `cpp-cli`, file entry mode `scanner`, `synthetic::Engine` stays `cpp`, `payload` keeps its `^` signature. Candidate set comes from `VcxprojReader` (CLRSupport) plus `cpp_cli.include/exclude` globs; the sidecar's `clr` feature is checked fail-closed (`CppSidecar`, tests in `CppCliLaneTests`). `cross-stack/expected/diff.json` stays red by design (golden due Phase 5) |
| 4 | SC4: every target-specific setting is read from `.visualise-diffs.yml`; the default exclusions apply unless overridden | VERIFIED | `VdiffConfig` keys: `include`, `exclude`, `blank`, `default_exclusions.*`, `csharp.projects`, `csharp.max_unresolved_share`, `cpp_cli.*`. `TracerPipeline.Run` loads it from the exported base tree only (`ConfigLoader.Load(baseListing, baseExport, ...)`), so head cannot change its own diff. Consumers wired: `CsharpProjects` and `MaxUnresolvedShare` in `CSharpExtractor`, `DefaultExclusions` and `Exclude` in `ScopeFilter`, `Blank` and `CppCli*` in `CppExtractor`. `DefaultExclusions.Classify` implements tests, `*.Designer.cs`, generated names, build output and vendored/`dist` segments, each switchable off. `ConfigLoaderTests` and `DefaultExclusionTests` passed |
| 5 | SC5: every language and file is labelled `semantic`, `syntax-only` or `scanner`; each fallback has a stated reason; files that could not be modelled are listed; C++ is always syntax-only; no partial extraction is presented as complete | VERIFIED | `ModelBuilder.LanguageEntries` takes the weakest file mode per language (semantic over syntax-only over scanner), first reason, summed unresolved count; `cpp` entry always present. `CppExtractor.Map` gives every C++ file `Modes.SyntaxOnly`. `TracerPipeline.ExcludeParseFailures` removes a path either side gave up on from both models and lists it side-coded (`base-`, `head-`, `both-` plus `parse-timeout`/`parse-error`). `ModelLabelTests` (10 tests) and `OneSidedSidecarFailureTests` passed |
| 6 | 04-05 backstop truth, R-03 concurrency: the scope decision is a pure function of path and base-tree config; two concurrent runs cannot affect each other | ? UNCERTAIN (insufficient_spec) | Plan marks it `verification: backstop`. Code reading finds only `static readonly` arrays and a per-instance `Matcher`, but no test runs scope decisions concurrently. Abstains per the backstop rule; routed to human verification |

**Score:** 6/9 truths verified (3 uncertain, routed to human; 0 present-but-behavior-unverified, 0 failed).

Behavior-dependent truths (cancellation, ordering, rollback) each have a passing named test, so none is left present-but-unverified: hard-budget cancellation, never-stronger-than-completed label, head-side-only failure degrading base too (all `CSharp/TimeBudgetTests`), and concurrent pack restore (`ReferencePackTests`), run singly and passed.

### Deferred Items

None. Step 9b compared every open item against Phases 5 to 9 in the roadmap. Phase 9 owns the runner decision (D18) and the target-pipeline trial, which informs but does not close import support or NuGet reachability; Phase 5 names edges but not the dangling base `to`. Nothing matched specifically enough to defer, so the items stay as Warnings below.

### Required Artifacts

`verify.artifacts` per plan: 14 of 15 plans fully pass (all 04-01, 02, 03, 05 to 15 artifacts exist and contain their patterns). The one flag, `04-04` `ModelLabelTests.cs` "Missing pattern: syntax-only", is a literal-text false positive: the file uses `Modes.SyntaxOnly` (8 occurrences) and passed.

| Artifact | Expected | Status | Details |
| -------- | -------- | ------ | ------- |
| `src/Vdiff.Core/Extraction/ExtractorResult.cs` | the extractor seam, budget, per-file label records | VERIFIED | 189 lines, `IExtractor`, `ExtractedFile(Mode, FallbackReason, ErrorNodes, UnresolvedSymbols)`; used by pipeline and both extractors |
| `src/Vdiff.Core/Extraction/CppExtractor.cs`, `VcxprojReader.cs` | sidecar behind the seam, C++/CLI candidates | VERIFIED | wired from `CliApp` (`new CppExtractor(...)`), substantive |
| `src/Vdiff.Core/Extraction/CSharp/*` (5 files) | project evaluator, walker, semantics, packs, UTF-8 spans | VERIFIED | wired from `CliApp` (`new CSharpExtractor(ReferencePacks.FromEnvironment())`) |
| `extractors/cpp-ts/src/{blank,clr,extract,main,protocol}.rs` | blanking, CLR normaliser, extraction | VERIFIED | `cargo test`: 158 passed |
| `src/Vdiff.Core/Config/*`, `Scope/ScopeFilter.cs` | config loader, default exclusions, scope decision | VERIFIED | consumed by pipeline and both extractors |
| `src/Vdiff.Core/Model/ModelBuilder.cs`, `AssociationResolver.cs` | one id/edge/label builder for every language | VERIFIED | single enforcement point for suffixes, edges and labels |
| `docs/spikes/S3-csharp-semantic-local.md` | SPK-03 record | VERIFIED (exists, closed, generic) | substance question is truth 2c |
| `docs/schema/README.md` | identity, label and parse-failure rules | VERIFIED | states per-language entries, side-coded parse reasons, C# shapes |

### Key Link Verification

`verify.key-links` returned 0 verified for most plans because it greps for the target file's path text, while the code references targets by class name; I confirmed each link by grepping the class or symbol instead.

| From | To | Via | Status | Details |
| ---- | -- | --- | ------ | ------- |
| `TracerPipeline` | `ConfigLoader` | `ConfigLoader.Load(baseListing, baseExport, ...)` | WIRED | base tree only |
| `CliApp` | `TracerPipeline` / both extractors | `TracerPipeline.Run`, `new CppExtractor`, `new CSharpExtractor` | WIRED | extractor list built once per run |
| `TracerPipeline` | `IExtractor` | loop over `extractors`, both sides at once, shared budget | WIRED | |
| `ScopeFilter` | `DefaultExclusions` | `DefaultExclusions.Classify` | WIRED | plus extension union from extractors |
| `ModelBuilder` | `AssociationResolver` | `AssociationResolver.Resolve` per member | WIRED | |
| `CppExtractor` | `VcxprojReader`, sidecar `clr` feature | `ReadCandidates`, `CppSidecar` features check | WIRED | fail closed |
| `CSharpExtractor` | `CsprojEvaluator`, `ReferencePacks`, `CSharpSemantics` | `Evaluate`, `TryGetReferences`, resolution | WIRED | |
| `TracerPipeline` | `Exclusions.CodeFor` | parse-failure exclusion | WIRED | |
| `ModelDiffer` | `ExclusionReasons` | excluded-files warning | WIRED | |
| `PrivateFixtures` | metrics file | `RenderMetrics`, `metrics.txt` | WIRED | writes under `VDIFF_PRIVATE_OUT` only |

### Data-Flow Trace (Level 4)

| Artifact | Data Variable | Source | Produces Real Data | Status |
| -------- | ------------- | ------ | ------------------ | ------ |
| `ModelBuilder.LanguageEntries` | per-language mode, reason, unresolved sum | `ExtractedFile` records from each extractor | Yes (set from the real decision per project) | FLOWING |
| `CSharpExtractor` mode | `ProjectMode` | `DecideModes` over both sides' evaluated projects and pack lookup | Yes | FLOWING |
| `CppExtractor.Map` | types, members, error nodes | sidecar response from real tree-sitter parse | Yes | FLOWING |
| Member `modifiers` | `MemberModel.modifiers` | `ModelBuilder.BuildMembers` passes the literal `[]` | No, always empty for every language | HOLLOW (see Warnings) |

### Behavioral Spot-Checks

| Behavior | Command | Result | Status |
| -------- | ------- | ------ | ------ |
| Sidecar behavior | `cargo test --release --offline` in `extractors/cpp-ts` | 158 passed, 0 failed | PASS |
| Extraction, labels, config, exclusions, C# fixture, unresolved share, one-sided failure | `dotnet test tests/Vdiff.Tests -c Release --filter "FullyQualifiedName~CppCliLaneTests\|ModelLabelTests\|CSharpFixtureModelTests\|DefaultExclusionTests\|ConfigLoaderTests\|ExtractorSeamTests\|BlankingEndToEndTests\|UnresolvedShareTests\|OneSidedSidecarFailureTests"` | Passed 158, Failed 0, Skipped 0 (10 m 11 s) | PASS |
| Cancellation, ordering, concurrency | `dotnet test ... --no-build --filter "FullyQualifiedName~An_interrupted_extraction_never_yields_a_model_labelled_stronger\|...A_project_only_the_head_side_cannot_finish\|...Two_runs_restoring_the_same_pack_at_once\|...Past_the_hard_budget_the_same_result"` | Passed 4, Failed 0 | PASS |
| Legacy project with `Import` lists its files | scratch program calling `CsprojEvaluator.Evaluate` on a legacy-style project | `reason=unsupported-import tfm=net48 items=p/a.cs,p/sub/b.cs` | PASS (files listed; semantic unreachable) |
| Whole suite | not re-run, per the orchestrator: the full suite ran at `1d6645e` (code identical to HEAD; later commits are docs only): Failed 0, Passed 1807, Skipped 0 | cited, not re-measured here | SKIP (cited) |

### Probe Execution

Step 7c: SKIPPED. The phase declares no probe scripts, and `scripts/*/tests/probe-*.sh` does not exist (`scripts/` holds only `trace-run.ps1`).

### Prohibitions (judgment tier)

All are `unverified-prohibition: human review recommended`. Each verdict below is a non-authoritative LLM judgment from the cited evidence, never a silent pass. No test-tier prohibitions exist.

| Plan | Prohibition (short) | Non-authoritative verdict and evidence |
| ---- | ------------------- | -------------------------------------- |
| 04-02 | no name, key or signature cut from the normalised copy | Honoured. A Rust test pins the `^` signature (`clr_a_marked_header_yields_its_ref_class_and_the_native_gcroot_holder_with_markers`, passed) |
| 04-03 | no target identifier, path or figure in S3 record or planning files | Honoured in the files I read (S3 record, trial record are generic). `RepoHygieneTests` covers the record; ran in the orchestrator's full suite |
| 04-04 | partial extraction not presented as complete | Honoured. `LanguageEntries` weakest-mode rule; `ModelLabelTests` passed |
| 04-05 | excluded files not in `unmodelled`; no excluded path in run notes | Honoured by reading `ExclusionLine` (counts only) and the pipeline's `unmodelled` composition (only in-scope paths) |
| 04-06 | no association edge to an unmodelled target | Honoured. `AssociationResolver` requires `candidates.Has`; cross-stack test asserts zero edges for `gcroot<System::Object^>` |
| 04-07, 04-15 | no execution of repository code; fallback never exit 1 | Honoured by reading: XML-only project read, Roslyn parse and metadata-only compilation. `Through_the_command_line_a_spent_budget_still_publishes_exits_0_and_prints_one_note` exists (not run by me; in the full suite). 04-SECURITY: 49 of 49 threats closed |
| 04-08 | no vcxproj item outside the tree or with `$(...)` | Honoured by reading `VcxprojReader` line 131 (`$(`, wildcard, drive and rooted items refused) |
| 04-10 | no read outside the exported tree while evaluating projects | Honoured by reading (paths resolved against the exported path index); covered by `CsprojEvaluatorTests` |
| 04-11 | no credentials, `nuget.config` or redirects in restore | Honoured. `AllowAutoRedirect = false`; no NuGet client (class comment; `ReferencePackTests`) |
| 04-12 | threshold or budget never fails the run | Honoured by `TimeBudgetTests` (passed in part, rest in full suite) |
| 04-13 | no private figure in committed files | Honoured in what I read; this report quotes none |
| 04-14 | a path an extractor gave up on never shows types on one side only | Honoured. `ExcludeParseFailures` strips both sides; `OneSidedSidecarFailureTests` passed |

### Requirements Coverage

Every ID in the phase request appears in at least one plan's `requirements:` and in REQUIREMENTS.md. No orphaned Phase 4 requirement exists (the traceability table maps exactly R-02, R-03, R-05, R-06, R-07, R-08, R-09, SPK-03 to Phase 4).

| Requirement | Source Plans | Description | Status | Evidence |
| ----------- | ------------ | ----------- | ------ | -------- |
| R-02 | 04-01, 04-05 | Every target-specific setting read from `.visualise-diffs.yml` | SATISFIED | Truth 4 |
| R-03 | 04-05, 04-10 | Overridable default exclusions | SATISFIED | Truth 4 (backstop concurrency truth is a separate human item) |
| R-05 | 04-01, 04-06, 04-13 | C++ syntax-only, length-preserving blanking | SATISFIED for the synthetic criterion; the private 95% check is human item 1 | Truths 1a, 1b |
| R-06 | 04-07, 04-09, 04-10, 04-11, 04-12, 04-13, 04-15 | C# file list from `.csproj` (SDK-style and legacy); semantic Roslyn extraction, no MSBuild | SATISFIED on synthetic projects; NEEDS HUMAN on the real target, where `Import` forces syntax-only | Truth 2a, Warning W1 |
| R-07 | 04-07, 04-10, 04-11, 04-12, 04-15 | Syntax-only fallback with unresolved count and reason | SATISFIED | Truth 2b |
| R-08 | 04-02, 04-08 | C++/CLI scanner into a managed-wrapper lane | SATISFIED | Truth 3 |
| R-09 | 04-04, 04-06, 04-07, 04-08, 04-12, 04-14, 04-15 | Mode labels, reasons, unmodelled listing, never partial-as-complete | SATISFIED | Truth 5 |
| SPK-03 | 04-03, 04-13 | S3 recorded; C# runner decided (reframed by O4) | NEEDS HUMAN | Truth 2c; REQUIREMENTS.md already ticks it |

REQUIREMENTS.md still shows R-02, R-03, R-05 to R-09 unticked and `Pending` in the traceability table; bookkeeping for the orchestrator after this verification (04-13 left R-05 and R-06 for phase verification to decide).

### Anti-Patterns Found

| File | Line | Pattern | Severity | Impact |
| ---- | ---- | ------- | -------- | ------ |
| `tests/Vdiff.Tests/Fixtures/PrivateFixtureTests.cs` | 650 | `TBD` | Info, not a debt marker | A string literal in a negative test (`"| rename | TBD | 2026-11-20 |"`) proving the trial-record grammar rejects an unknown status. The file was modified this phase, so it is listed; it is test data, no follow-up work is owed, and the debt-marker gate does not apply |
| Source (`src`, `extractors/cpp-ts/src`) | - | `TBD`, `FIXME`, `XXX`, `TODO`, `HACK`, `NotImplemented` | none | Zero hits |

### Warnings (do not block the phase goal; no later phase names them)

- **W1. Semantic C# is unreachable for any project with an `Import`.** `CsprojEvaluator` fails every `Import` element with `unsupported-import` (decision D-06). SDK-style projects usually avoid one, but a legacy project as Visual Studio writes it carries `Microsoft.Common.props` and `Microsoft.CSharp.targets`, and the measured real target's project files also did. The label is honest (reason `unsupported-import`, file list kept, `unresolved_symbols` absent), so R-07 and R-09 hold; but R-06's semantic half is exercised only on synthetic projects. Recommend a plan to accept the standard SDK and legacy import forms before the Phase 9 trial.
- **W2. Member `modifiers` are always `[]`.** `ModelBuilder.BuildMembers` hard-codes it. The README says a signature carries no modifier and "those go to `modifiers`", and `ModelDiffer` and the diff schema compare `modifiers_before/after`, so a member changing `static`, `virtual`, `override` or `const` is invisible. No Phase 4 criterion or plan truth requires member modifiers (type modifiers are populated for C#), but the README promise and the data flow disagree. Fix before Phase 5 goldens rely on it, or reword the README.
- **W3. WR-02 dangling base `to`.** The 04-15 truth and README say every C# `to` names a type of the model. `ModelBuilder` takes `ResolvedId` unchecked, so when one plain id repeats across files or projects (ids become `id#path`), `to` can name no type. Not exercised by any test; latent until a Phase 5 writer reads `EdgeModel.To`. Disposition: deferred with reason. Suggested fix in 04-REVIEW.md.
- **W4. C++ constructors are emitted as kind `method`** while the schema enum and the C# extractor use `constructor`. Cross-language inconsistency; pinned by cargo tests.
- **W5. Other deferred review findings** (WR-01 static versus parameterless constructor key clash, WR-04 case-sensitive vcxproj item matching, IN-01 to IN-05) are recorded in `04-REVIEW-DISPOSITION.md`; none contradicts a Phase 4 success criterion. The C++/CLI normaliser leaving `gcnew` and `for each` error nodes loses no types (`error_nodes` reports it).
- **W6. Private fixture shapes** extract-class and the C++ side of cross-stack picked commits with no declared C++ types, so they contributed no members, and all five trial rows read PENDING. Re-pick commits before Phase 9.
- **W7. NuGet reachability** from the target organisation is unverified; it only affects whether semantic mode can restore packs (fallback `reference-pack-unavailable` is honest). The 04-13 summary defers it to Phase 9.

Side effect of this verification: running `cargo test` rewrote `extractors/cpp-ts/Cargo.lock`; I restored it with `git checkout`, so the tree is clean apart from this report.

### Human Verification Required

#### 1. Criterion 1 private member check

**Test:** Confirm the basis of the owner's "criterion 1 met" verdict.
**Expected:** Name, kind, access and signature were counted on the private C++ sample; C++ constructors emitted as kind `method` did not hide a mismatch; the sample size is acceptable for a 95% claim.
**Why human:** The sample and its figures are private; this repository records only one sentence.

#### 2. S3 closure on absent evidence

**Test:** Decide whether S3 stays closed.
**Expected:** Accept the Outcome (semantic did not run; default 0.25 kept), or schedule import support (W1) and a re-measure before the Phase 9 trial.
**Why human:** Product-owner decision; the missing evidence is private.

#### 3. R-03 concurrency (backstop)

**Test:** Accept the pure-function reading or request a concurrent-decision test.
**Expected:** The owner accepts `DefaultExclusions`/`ScopeFilter` as stateless, or asks for a test.
**Why human:** Backstop truths abstain without behavioral evidence.

#### 4. Judgment-tier prohibitions

**Test:** Skim the Prohibitions table.
**Expected:** Each reads as honoured.
**Why human:** Non-authoritative judgments need explicit sign-off in interactive verification.

### Gaps Summary

No gaps: no roadmap criterion or plan truth is FAILED, and no artifact is missing, stubbed or unwired. The phase machinery (extractor seam, config, exclusions, blanking, C# semantic and syntax-only modes, C++/CLI lane, honest labels, side-coded parse failures) is present, wired and exercised by passing tests. What is left is three human decisions and four warnings, chiefly that semantic C# never ran on the real target and that member `modifiers` carry no data.

---

_Verified: 2026-12-12T00:50:00Z_
_Verifier: Claude (gsd-verifier)_
