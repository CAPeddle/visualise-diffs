---
phase: "05"
slug: differ
status: draft
nyquist_compliant: false
wave_0_complete: false
created: "2026-12-16"
---

# Phase 5 - Validation Strategy

> Per-phase validation contract. Baseline runs establish runner availability, not implementation success.

## Test Infrastructure

| Property | Value |
|---|---|
| **Framework** | xUnit/VSTest with .NET 10; Rust Cargo tests for the sidecar |
| **Config file** | `tests/Vdiff.Tests/Vdiff.Tests.csproj`, `extractors/cpp-ts/Cargo.toml` |
| **Quick run command** | Q1 (.NET), C1 (constructor/sidecar work); extend task-specific filters as tests are added |
| **Full suite command** | Full after 09.1 (.NET and Rust), plus the exact five-diff report gate |
| **Estimated runtime** | Warm Q1 baseline ~4 s without build; release-sidecar fixture run took minutes; full runtime not yet measured |

```shell
# Q1: focused .NET check after code changes (use --no-build only after a fresh build)
dotnet test tests/Vdiff.Tests/Vdiff.Tests.csproj --nologo --no-restore --filter "FullyQualifiedName~ModelDifferTests|FullyQualifiedName~ModelBuilderTests|FullyQualifiedName~ConfigLoaderTests|FullyQualifiedName~DiffPresenceTests|FullyQualifiedName~SchemaFreezeTests"
# G1: Git and contract integration
dotnet test tests/Vdiff.Tests/Vdiff.Tests.csproj --nologo --no-restore --filter "FullyQualifiedName~ModelDifferTests|FullyQualifiedName~ModelBuilderTests|FullyQualifiedName~HunkTests|FullyQualifiedName~ChangeSetTests|FullyQualifiedName~ConfigLoaderTests|FullyQualifiedName~DiffPresenceTests|FullyQualifiedName~SchemaFreezeTests|FullyQualifiedName~FixtureGoldenTests"
# C1: Rust constructor regressions
cargo test --locked --offline --manifest-path extractors/cpp-ts/Cargo.toml harden_constructors
# E1: real pipeline and producer regressions; no committed ratchet
dotnet test tests/Vdiff.Tests/Vdiff.Tests.csproj --nologo --no-restore --filter "FullyQualifiedName~CppFixtureModelTests|FullyQualifiedName~RichFixtureEndToEndTests|FullyQualifiedName~CSharpFixtureModelTests|FullyQualifiedName~CSharpSpanTests|FullyQualifiedName~CSharpWalkerTests|FullyQualifiedName~ConfigFromBaseTreeTests|FullyQualifiedName~CSharpAssociationEdgeTests"
# B1: after separate owner review and before advancing ratchets — one Fact, five comparisons
dotnet test tests/Vdiff.Tests/Vdiff.Tests.csproj --nologo --no-restore --filter "FullyQualifiedName=Vdiff.Tests.Fixtures.CommittedFixtureTests.Phase5_reviewed_diff_bytes"
# Full: only after 09.1, using the fresh report setup and parser in 05-09-PLAN.md
cargo test --locked --offline --manifest-path extractors/cpp-ts/Cargo.toml
dotnet test tests/Vdiff.Tests/Vdiff.Tests.csproj --nologo --no-restore --filter "Category!=MermaidCli&Category!=PrivateFixtures&Category!=FixtureMaintenance"
```

Require exit 0 and a nonzero executed-test count for each runnable check. Use hermetic
reference-pack defaults and cached crates (`CARGO_NET_OFFLINE=true` for E1/B1/Full).
Do not use a broad `Category=Fixtures`, committed ratchet, or Full selector as an interim
gate. A correct diff may match while pending (notably extract-class), which deliberately
fails the committed ratchet. Leave states untouched until the approved patch and B1:
require the exact five actual directory names and one unskipped Fact that successfully
compares all five schema- and presence-valid actual diff files against reviewed bytes.

For 09.1/Full use the plan's fresh absolute `VDIFF_FIXTURE_REPORT` and clear inherited
`VDIFF_FIXTURE_ACCEPT`, `VDIFF_FIXTURES_DIR` and `VDIFF_PRIVATE_OUT`; Full also clears
`VDIFF_RUN_FIXTURE_MAINTENANCE` and excludes both manual categories. Require one `diff`
row each for `small-cpp`, `csharp`, `cross-stack`, `extract-class`, and `rename`, all
`GREEN`/`matches`. A passing test command with `RED` rows does not meet the phase gate.
The targeted 09.2 environment regression uses inert opt-ins to prove isolation; it
must not touch tracked expected files or a private repository.

## Sampling Rate

- **After each task:** Run its focused verification command; use Q1 for applicable
  contract/differ changes and C1 for constructor work. Include newly added tests in filters.
- **After each wave:** Run the applicable G1/E1 integration checks with real Git trees
  and, where required, the real sidecar. After wave 5 record B1 independently; do not
  run the committed ratchet until wave 6 has advanced the approved states.
- **Before `/gsd-verify-work`:** Run Full and the independent five-diff equality gate.
- **Feedback budget:** Target under 30 s for warm task feedback; keep cold sidecar
  builds and broad fixture runs at wave/phase boundaries.

## Per-Task Verification Map

The runnable commands and failing directions are in each task's `<verify>` block. All rows
remain pending. A positive aggregate count is necessary, but it does not prove that a new
selector ran; confirm the named new cases were discovered and not skipped.

| Task | Wave | Requirement | Threat Ref | Evidence (selected cases / acceptance) | Status |
|---|---:|---|---|---|---|
| 05-01 / 01.1 | 1 | R-13 | T-05-01, T-05-02 | `Phase5_body_cpp_inline_comment` through the real CLI and release sidecar; exact `Phase5_body_hunk_index_is_single_pass` proves one pass, first-match/null and side-path semantics, and stable bytes | Pending |
| 05-01 / 01.2 | 1 | R-13 | T-05-01 | `Phase5_body_csharp_partial_declarations` and existing C# spans/walker; actual separate declaring files, frozen shape | Pending |
| 05-01 / 01.3 | 1 | R-13 | T-05-01, T-05-02 | `Phase5_body_ranges_and_precedence`, `Phase5_body_git_controls`, HunkTests; sole exact `Diff_on_fixture_B_reports_the_exact_member_states` pass proves Fast/Slow overlap and Medium addition; sole exact `Rename_limit_preserves_extraction_but_uses_the_hunks_Git_supplies` pass proves model-byte parity, notice and exact per-mode rows (3 modified in both, 0 paired vs. 18 limited body-changed) | Pending |
| 05-02 / 02.1 | 2 | R-13 | T-05-03 | `Phase5_W3_final_targets`; final IDs and unresolved controls in ModelBuilderTests | Pending |
| 05-02 / 02.2 | 2 | R-13 | T-05-03 | `Phase5_W3_roslyn_declaring_evidence`, `Phase5_W3_cli_models`; real suffixed binding and unresolved controls | Pending |
| 05-03 / 03.1 | 2 | R-13, R-14 | T-05-04 | C1; exact constructor kind and unchanged public keys/signatures | Pending |
| 05-03 / 03.2 | 2 | R-13, R-14 | T-05-04 | `Phase5_W4_real_constructor_kind_and_key` from rebuilt release sidecar and sole exact rich-fixture head-model pass for constructor with unchanged `Box()` key | Pending |
| 05-04 / 04.1 | 2 | R-14 | T-05-05 | `Phase5_rename_profile_settings`, `Phase5_rename_invalid_base_config`; independent bounds and invalid base failure | Pending |
| 05-04 / 04.2 | 2 | R-14 | T-05-05, T-05-06 | `Phase5_type_rename_matching`, `Phase5_type_rename_real_config`; score boundaries, ties, floor, Git pairs, override in actual JSON | Pending |
| 05-05 / 05.1 | 3 | R-13, R-14 | T-05-07 | `Phase5_member_rename_matching`, `Phase5_member_rename_real_pipeline`; separate compatible field rename and both existing ModelDifferTests true add/remove regressions (counts and absent/present side fields, no rename evidence) | Pending |
| 05-05 / 05.2 | 3 | R-13 | T-05-08 | `Phase5_edge_state_matrix`, `Phase5_edge_real_resolution_change`; edge states, remaps, resolution sides and permutation bytes; sole exact `Cli_run_on_fixture_A_writes_every_output_file_and_leaves_the_repository_untouched` pass proves one added `base` edge from `cpp class shop::Widget` to `cpp class shop::Gadget` (`to_name: Gadget`), absent `via`/`to_before`/`to_after`, and `summary.edges.added = 1` with all other edge counts zero; no committed ratchet | Pending |
| 05-06 / 06.1 | 3 | R-13, R-14 | T-05-09 | `Phase5_effective_presence_rules`, actual profile witness and type-file single-defect cases | Pending |
| 05-06 / 06.2 | 3 | R-14 | T-05-09 | Parsed schema matches `faa2c5e` outside one description; SchemaFreezeTests and FixtureGoldenTests | Pending |
| 05-07 / 07.1 | 4 | R-15 | T-05-10, T-05-11, T-05-12 | `PackagePinReaderTests` (new); five forms, literal comparison and explicit inert DOCTYPE/selected nonregular refusal with fixed diagnostics | Pending |
| 05-07 / 07.2 | 4 | R-15 | T-05-11 | `Phase5_package_only_cli`; actual package-only bump and base rule precedence | Pending |
| 05-07 / 07.3 | 4 | R-15 | T-05-10, T-05-11, T-05-12 | `Phase5_package_rules_config`, `Phase5_package_inventory_cli`; exact two `Phase5_unsafe_package_manifest_is_refused` cases prove exit 1, no diff and no disclosure | Pending |
| 05-08 / 08.1 | 5 | R-13, R-14, R-15 | T-05-13, T-05-14 | Separate explicit owner review of intentional synthetic input/golden patch; baseline fixture sanity check is not approval | Pending |
| 05-08 / 08.2 | 5 | R-13, R-14 | T-05-13 | Reviewed small-cpp and C# member rows; `Phase5_reviewed_rename_shape_targets` and preserved 750 | Pending |
| 05-08 / 08.3 | 5 | R-13, R-14, R-15 | T-05-13, T-05-14 | Reviewed Conan plus NuGet; B1 exact selector proves the actual directory set and executes all five schema/presence/raw-byte comparisons before any ratchet changes | Pending |
| 05-09 / 09.1 | 6 | R-13, R-14, R-15 | T-05-15 | Fresh absolute report; exactly the five diff rows all `GREEN`/`matches`, after reviewed byte proof | Pending |
| 05-09 / 09.2 | 6 | R-13, R-14, R-15 | T-05-15 | `Phase5_exact_diff_report_predicate`, exact four-Fact inherited-opt-in smoke check with no expected-file changes, isolated Full and independent report/summary preservation checks | Pending |

## Wave 0 Requirements

- [ ] Add failing behavior assertions in existing fast suites before changing
  implementation; add targeted tests to existing runner filters.
- [ ] Add real synthetic witnesses for the partial location, semantic target resolution,
  C++ constructor/source coverage, and package-only changes.
- [ ] Pass the independent five-diff byte witness before flipping states; enforce the exact report against the reviewed green states in 09.1–09.2.

The existing .NET/Cargo/Git test infrastructure covers these tasks; no runner install
or new dependency is planned.

## Manual-Only Verifications

| Behavior | Requirement | Why manual | Test instructions |
|---|---|---|---|
| Review intentional golden changes against synthetic source | R-13/R-14/R-15; D-04 | An output generator cannot approve its own expected output | Compare the affected rows with the input differences and requirements before accepting edited golden bytes; do not use blanket accept mode. |

## Validation Sign-Off

- [ ] Every task has runnable verification or explicit Wave 0 dependencies.
- [ ] Each runnable check states its failing direction and rejects a zero-test pass.
- [ ] Relevant targeted/wave checks and all five exact diff outcomes pass.
- [ ] Performance is measured; no watch-mode flags or private target data involved.
- [ ] `nyquist_compliant: true` set only after validation confirms it.

**Approval:** pending execution and validation.
