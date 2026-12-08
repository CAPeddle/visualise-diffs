---
phase: "4"
slug: "extractors"
# status lifecycle: draft (seeded by plan-phase) → validated (set by validate-phase §6)
status: draft
nyquist_compliant: false
wave_0_complete: false
created: "2026-12-08"
---

# Phase 4 — Validation Strategy

> Per-phase validation contract for feedback sampling during execution. Source: `04-RESEARCH.md` § Validation Architecture.

---

## Test Infrastructure

| Property | Value |
|----------|-------|
| **Framework** | xUnit 2.9.3 (.NET 10); Rust `cargo test` for the sidecar in `extractors/cpp-ts/` |
| **Config file** | `tests/Vdiff.Tests/Vdiff.Tests.csproj` (no separate xunit config) |
| **Quick run command** | `dotnet test tests/Vdiff.Tests/Vdiff.Tests.csproj -c Release --filter "FullyQualifiedName~<Class>"`; plus `cargo test --locked --manifest-path extractors/cpp-ts/Cargo.toml` when Rust changed |
| **Full suite command** | `dotnet test vdiff.sln -c Release --filter "Category!=MermaidCli"`, then `cargo test --locked --manifest-path extractors/cpp-ts/Cargo.toml` |
| **Estimated runtime** | quick: about 60 s per class filter; full .NET suite: about 21 min (SDK 10, 2026-12-08) |

Owner decision (2026-12-08): exact test totals are not tracked. The full suite must run and pass.

---

## Sampling Rate

- **After every task commit:** the filtered class command(s) for the task, plus `cargo test` if Rust changed
- **After every plan wave:** the full suite command
- **Before `/gsd-verify-work`:** the full suite must be green; the private-fixture run (criterion 1, ≥95% members) and the SPK-03 measurement are recorded privately, never in this repository
- **Max feedback latency:** about 120 seconds per task (class-filtered)

---

## Per-Requirement Verification Map

Task IDs are filled in by the planner. Each row is the automated check a task touching that requirement must run.

| Requirement | Behavior | Test Type | Automated Command (filter) | File Exists | Status |
|-------------|----------|-----------|----------------------------|-------------|--------|
| R-02 | Valid config parsed; an unknown key or malformed YAML exits 1 with the parse error; an oversize file is refused | unit | `FullyQualifiedName~ConfigLoaderTests` | ❌ W0 | ⬜ pending |
| R-02 | Absent file gives the defaults plus a run note; a file that is present but not exported exits 1; a change on the head side does not change the result (D-03) | integration | `FullyQualifiedName~ConfigFromBaseTreeTests` | ❌ W0 | ⬜ pending |
| R-02 | `--blank`/`--include` are a union with the file values, file first; a trailing LF (WR-06) is rejected in both paths | unit | `FullyQualifiedName~ConfigUnionTests` | ❌ W0 | ⬜ pending |
| R-03 | Each default exclusion and its override; counts in the run note; excluded files are not in `unmodelled` | unit + CLI | `FullyQualifiedName~DefaultExclusionTests` | ❌ W0 | ⬜ pending |
| R-05 | Config macros are blanked, spans stay valid, `macros_blanked` is a sorted union | integration | `FullyQualifiedName~BlankingEndToEndTests`; `cargo test blank` | ✅ extend | ⬜ pending |
| R-06 | csproj subset: SDK globs, Include/Remove, legacy items, Directory.Build.props, conditions, tree-root confinement | unit | `FullyQualifiedName~CsprojEvaluatorTests` | ❌ W0 | ⬜ pending |
| R-06 | Reference-pack restore: cache hit and miss, hash mismatch, zip-slip, offline, DLL metadata filter (fake handler) | unit | `FullyQualifiedName~ReferencePackTests` | ❌ W0 | ⬜ pending |
| R-06 | `csharp` and `cross-stack` fixtures at model level: ids, keys, signatures, access, partial `files`, base `to`, modes; deterministic | integration | `FullyQualifiedName~CSharpFixtureModelTests` | ❌ W0 | ⬜ pending |
| R-06 | UTF-16 to UTF-8 offsets (BOM, CRLF, multi-byte, invalid byte) | unit | `FullyQualifiedName~CSharpSpanTests` | ❌ W0 | ⬜ pending |
| R-07 | Unresolved-share definition, threshold default, fallback, symmetric per-project mode, reason codes | unit + integration | `FullyQualifiedName~UnresolvedShareTests` | ❌ W0 | ⬜ pending |
| R-08 | Normaliser and marker (Rust): kinds, access defaults, signatures keep `^`, error-node accounting | unit (Rust) | `cargo test --locked --manifest-path extractors/cpp-ts/Cargo.toml clr` | ❌ W0 | ⬜ pending |
| R-08 | `.vcxproj` reader and lane routing; `cross-stack` lanes; association edge only to a resolved target (D-11 as amended) | unit + integration | `FullyQualifiedName~VcxprojReaderTests`, `FullyQualifiedName~CppCliLaneTests` | ❌ W0 | ⬜ pending |
| D-13 | Plain-field association edges in all languages, only to resolved modelled types | unit + integration | `FullyQualifiedName~AssociationEdgeTests` | ❌ W0 | ⬜ pending |
| R-09 | Labels per language and per file, the mixed-mode rule, unmodelled lists, partial extraction visible; schema and presence checks still pass | integration | `FullyQualifiedName~ModelLabelTests`, `Category=Contract` | ❌ W0 | ⬜ pending |
| R-09 / 999.2 | A sidecar failure on one side removes the path from both models, with side-coded reasons | unit + integration | `FullyQualifiedName~OneSidedSidecarFailureTests`, `FullyQualifiedName~ModelDifferTests` | ❌ W0 / ✅ update | ⬜ pending |
| R-09 | Duplicate ids keyed by language | unit | `FullyQualifiedName~ModelBuilderTests` | ✅ extend | ⬜ pending |
| SPK-03 | The record exists, with generic text only (D15) | repo guard | `FullyQualifiedName~RepoHygieneTests` | ✅ extend | ⬜ pending |
| carry | Ratchet unchanged: `diff`/`summary` goldens stay pending and the harness passes | integration | `Category=Fixtures` | ✅ | ⬜ pending |

*Status: ⬜ pending · ✅ green · ❌ red · ⚠️ flaky*

---

## Wave 0 Requirements

- [ ] New test classes listed above (Config/, Extraction/CSharp/, Extraction/ for the scanner and lane), with `Trait("Category","Extractors")`. A `Network` trait goes on the one real-download test, which is opt-in by environment variable.
- [ ] Harness: `FixtureHarness.BuildSyntheticRepo` writes the fixture config as `.visualise-diffs.yml` into both trees (synthetic fixtures only). The `fixture.yml` loader keeps strict keys and gains the new ones. `PrivateFixtures.RunShape` keeps passing `include`/`blank` as flags.
- [ ] Rust tests for the normaliser, the marker and the rule that signatures come from the original bytes.
- [ ] Hermetic reference sources for tests: the runtime's managed assemblies for semantic tests, and a generated nupkg behind a fake `HttpMessageHandler` for the restore tests.
- [ ] Model-level assertions per fixture (`csharp`, `cross-stack`, `small-cpp`, `extract-class` for D-13), while the diff goldens stay pending.

---

## Manual-Only Verifications

| Behavior | Requirement | Why Manual | Test Instructions |
|----------|-------------|------------|-------------------|
| ≥95% of members correct on a private sample | Criterion 1 (R-05) | Target code cannot enter the public repo (D15) | Follow `docs/how-to/private-fixtures.md` on this laptop; record the figure privately |
| SPK-03 local semantic quality (semantic share, unresolved counts, run time) | SPK-03 | Measured on the private local clone (O4) | Run vdiff against the local clone; public record gets generic text, figures stay private |
| Package legitimacy before the first install of Roslyn, YamlDotNet in Core, and the reference packs | D-07 | The registry seam does not cover NuGet | `checkpoint:human-verify` with the nuget.org owner, download and date evidence from 04-RESEARCH.md |

---

## Validation Sign-Off

- [ ] All tasks have `<automated>` verify or Wave 0 dependencies
- [ ] Sampling continuity: no 3 consecutive tasks without automated verify
- [ ] Wave 0 covers all MISSING references
- [ ] No watch-mode flags
- [ ] Feedback latency < 120s
- [ ] `nyquist_compliant: true` set in frontmatter

**Approval:** pending
