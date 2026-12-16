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
| **Full suite command** | Full (.NET and Rust), plus the exact five-diff report gate |
| **Estimated runtime** | Warm Q1 baseline ~4 s without build; release-sidecar fixture run took minutes; full runtime not yet measured |

```shell
# Q1: focused .NET check after code changes (use --no-build only after a fresh build)
dotnet test tests/Vdiff.Tests/Vdiff.Tests.csproj --nologo --no-restore --filter "FullyQualifiedName~ModelDifferTests|FullyQualifiedName~ModelBuilderTests|FullyQualifiedName~ConfigLoaderTests|FullyQualifiedName~DiffPresenceTests|FullyQualifiedName~SchemaFreezeTests"
# G1: Git and contract integration
dotnet test tests/Vdiff.Tests/Vdiff.Tests.csproj --nologo --no-restore --filter "FullyQualifiedName~ModelDifferTests|FullyQualifiedName~ModelBuilderTests|FullyQualifiedName~HunkTests|FullyQualifiedName~ChangeSetTests|FullyQualifiedName~ConfigLoaderTests|FullyQualifiedName~DiffPresenceTests|FullyQualifiedName~SchemaFreezeTests|FullyQualifiedName~FixtureGoldenTests"
# C1: Rust constructor regressions
cargo test --locked --offline --manifest-path extractors/cpp-ts/Cargo.toml harden_constructors
# E1: real pipeline, C# extractors and synthetic fixtures
dotnet test tests/Vdiff.Tests/Vdiff.Tests.csproj --nologo --no-restore --filter "FullyQualifiedName~CommittedFixtureTests|FullyQualifiedName~CppFixtureModelTests|FullyQualifiedName~CSharpFixtureModelTests|FullyQualifiedName~CSharpSpanTests|FullyQualifiedName~CSharpWalkerTests|FullyQualifiedName~ConfigFromBaseTreeTests|FullyQualifiedName~CSharpAssociationEdgeTests"
# Full: broad phase gate, matching the CI split
cargo test --locked --offline --manifest-path extractors/cpp-ts/Cargo.toml
dotnet test tests/Vdiff.Tests/Vdiff.Tests.csproj --nologo --no-restore --filter "Category!=MermaidCli"
```

Require exit 0 and a nonzero executed-test count for each runnable check. For end-to-end
fixture runs use a fresh absolute `VDIFF_FIXTURE_REPORT` temp path, unset
`VDIFF_FIXTURE_ACCEPT`, and use the hermetic reference-pack defaults. Use cached crates
for offline verification (`CARGO_NET_OFFLINE=true` also for E1/Full). Verify one `diff`
row each for `small-cpp`, `csharp`, `cross-stack`, `extract-class`, and `rename`, all
`GREEN`/`matches`, which requires the harness's byte comparison against the committed
goldens. Also verify the actual emitted JSON's contract invariants. A green test command
with expected `RED` fixture rows does not meet the phase gate.

## Sampling Rate

- **After each task:** Run its focused verification command; use Q1 for applicable
  contract/differ changes and C1 for constructor work. Include newly added tests in filters.
- **After each wave:** Run the applicable G1/E1 integration checks with real Git trees
  and, where required, the real sidecar.
- **Before `/gsd-verify-work`:** Run Full and the independent five-diff equality gate.
- **Feedback budget:** Target under 30 s for warm task feedback; keep cold sidecar
  builds and broad fixture runs at wave/phase boundaries.

## Per-Task Verification Map

| Slice | Requirement | Threat behavior | Focused evidence | End-to-end evidence | Status |
|---|---|---|---|---|---|
| Body-only tracer and file presence | R-13; D-08–D-10, D-13 | Respect actual file and side boundaries, reject absent-side fields | Q1/G1: structural precedence, zero-count side, comment/whitespace and required/forbidden file cases | Real two-commit change in a non-primary C# partial member file, with wrong-file negative and pure insert/delete | Pending |
| Type/member renames and edges | R-14/R-13; D-05–D-07, D-11, D-12 | Base profile only; no dangling resolved target; no schema shape change | Q1/G1 and C1: default/override scorer, ties, unique member pairs, edge states, wrong target and constructor kind | Git rename and base-config override, default 750, resolved/ambiguous C# endpoints, real C++ constructor | Pending |
| Package-only tracer | R-15; D-01–D-04 | No execution or external resolution; invalid rules or incomplete inventory fail safely | Config and parser/inventory tests: literal formats, invalid inputs, conflicts, unreadable matches | Real package-only two-commit changes; no rules means no output; reviewed cross-stack NuGet plus Conan | Pending |
| Exact synthetic diffs | R-13/R-14/R-15; roadmap criterion 4 | No accept-mode masking; deterministic canonical bytes | G1 and schema/presence checks, including independent effective-profile validation | E1/Full and all five byte-exact diff rows; summary ratchets remain unchanged | Pending |

## Wave 0 Requirements

- [ ] Add failing behavior assertions in existing fast suites before changing
  implementation; add targeted tests to existing runner filters.
- [ ] Add real synthetic witnesses for the partial location, semantic target resolution,
  C++ constructor/source coverage, and package-only changes.
- [ ] Add the independent diff-only report assertion before flipping the fixture ratchets.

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
