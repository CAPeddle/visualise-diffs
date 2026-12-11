---
phase: "4"
slug: "extractors"
# status lifecycle: draft (seeded by plan-phase) → validated (set by validate-phase §6)
status: validated
nyquist_compliant: true
wave_0_complete: true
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
| **Estimated runtime** | quick: about 60 s per class filter; full .NET suite: about 22-26 min (SDK 10, 2026-12-11); Rust suite: 158 tests |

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
| R-02 | Valid config parsed; an unknown key or malformed YAML exits 1 with the parse error; an oversize file is refused | unit | `FullyQualifiedName~ConfigLoaderTests` | ✅ | ✅ green |
| R-02 | Absent file gives the defaults plus a run note; a file that is present but not exported exits 1; a change on the head side does not change the result (D-03) | integration | `FullyQualifiedName~ConfigFromBaseTreeTests` | ✅ | ✅ green |
| R-02 | `--blank`/`--include` are a union with the file values, file first; a trailing LF (WR-06) is rejected in both paths | unit | `FullyQualifiedName~ConfigUnionTests` | ✅ | ✅ green |
| R-03 | Each default exclusion and its override; counts in the run note; excluded files are not in `unmodelled` | unit + CLI | `FullyQualifiedName~DefaultExclusionTests` | ✅ | ✅ green |
| R-05 | Config macros are blanked, spans stay valid, `macros_blanked` is a sorted union | integration | `FullyQualifiedName~BlankingEndToEndTests`; `cargo test blank` | ✅ | ✅ green |
| R-06 | csproj subset: SDK globs, Include/Remove, legacy items, Directory.Build.props, conditions, tree-root confinement | unit | `FullyQualifiedName~CsprojEvaluatorTests` | ✅ | ✅ green |
| R-06 | Reference-pack restore: cache hit and miss, hash mismatch, zip-slip, offline, DLL metadata filter (fake handler) | unit | `FullyQualifiedName~ReferencePackTests` | ✅ | ✅ green |
| R-06 | `csharp` and `cross-stack` fixtures at model level: ids, keys, signatures, access, partial `files`, base `to`, modes; deterministic | integration | `FullyQualifiedName~CSharpFixtureModelTests` | ✅ | ✅ green |
| R-06 | UTF-16 to UTF-8 offsets (BOM, CRLF, multi-byte, invalid byte) | unit | `FullyQualifiedName~CSharpSpanTests` | ✅ | ✅ green |
| R-07 | Unresolved-share definition, threshold default, fallback, symmetric per-project mode, reason codes | unit + integration | `FullyQualifiedName~UnresolvedShareTests` | ✅ | ✅ green |
| R-08 | Normaliser and marker (Rust): kinds, access defaults, signatures keep `^`, error-node accounting | unit (Rust) | `cargo test --locked --manifest-path extractors/cpp-ts/Cargo.toml clr` | ✅ | ✅ green |
| R-08 | `.vcxproj` reader and lane routing; `cross-stack` lanes; association edge only to a resolved target (D-11 as amended) | unit + integration | `FullyQualifiedName~VcxprojReaderTests`, `FullyQualifiedName~CppCliLaneTests` | ✅ | ✅ green |
| D-13 | Plain-field association edges in all languages, only to resolved modelled types | unit + integration | `FullyQualifiedName~AssociationEdgeTests` | ✅ | ✅ green |
| R-09 | Labels per language and per file, the mixed-mode rule, unmodelled lists, partial extraction visible; schema and presence checks still pass | integration | `FullyQualifiedName~ModelLabelTests`, `Category=Contract` | ✅ | ✅ green |
| R-09 / 999.2 | A sidecar failure on one side removes the path from both models, with side-coded reasons | unit + integration | `FullyQualifiedName~OneSidedSidecarFailureTests`, `FullyQualifiedName~ModelDifferTests` | ✅ | ✅ green |
| R-09 | Duplicate ids keyed by language | unit | `FullyQualifiedName~ModelBuilderTests` | ✅ | ✅ green |
| SPK-03 | The record exists, with generic text only (D15) | repo guard | `FullyQualifiedName~RepoHygieneTests` | ✅ | ✅ green |
| carry | Ratchet unchanged: `diff`/`summary` goldens stay pending and the harness passes | integration | `Category=Fixtures` | ✅ | ✅ green |
| R-09 | Extractor seam: registered extractors claim extensions and receive in-scope paths, tree and config; output unchanged with only the C++ extractor registered | unit + integration | `FullyQualifiedName~ExtractorSeamTests` | ✅ | ✅ green |
| R-09 | D-02 time budget: the run stays inside its budget and degrades visibly when it is exceeded | unit | `FullyQualifiedName~TimeBudgetTests` | ✅ | ✅ green |
| R-06 | C# walker and project scope: declarations, members and edges from the syntax walk; files limited to the evaluated project scope | unit + integration | `FullyQualifiedName~CSharpWalkerTests`, `FullyQualifiedName~CSharpProjectScopeTests` | ✅ | ✅ green |
| SPK-03 | Private-run metrics: private runs write per-shape extraction metrics, recorded as shape, status and date only | integration | `FullyQualifiedName~PrivateFixtureTests` | ✅ | ✅ green |
| R-09 | Sidecar bounds: output and run limits are enforced and reported; a failure on one side removes the path from both models | unit + integration | `FullyQualifiedName~SidecarBoundsTests`, `FullyQualifiedName~OneSidedSidecarFailureTests` | ✅ | ✅ green |

*Status: ⬜ pending · ✅ green · ❌ red · ⚠️ flaky*

---

## Wave 0 Requirements

- [x] New test classes listed above (Config/, Extraction/CSharp/, Extraction/ for the scanner and lane), with `Trait("Category","Extractors")`. A `Network` trait goes on the one real-download test, which is opt-in by environment variable.
- [x] Harness: `FixtureHarness.BuildSyntheticRepo` writes the fixture config as `.visualise-diffs.yml` into both trees (synthetic fixtures only). The `fixture.yml` loader keeps strict keys and gains the new ones. `PrivateFixtures.RunShape` keeps passing `include`/`blank` as flags.
- [x] Rust tests for the normaliser, the marker and the rule that signatures come from the original bytes.
- [x] Hermetic reference sources for tests: the runtime's managed assemblies for semantic tests, and a generated nupkg behind a fake `HttpMessageHandler` for the restore tests.
- [x] Model-level assertions per fixture (`csharp`, `cross-stack`, `small-cpp`, `extract-class` for D-13), while the diff goldens stay pending.

---

## Manual-Only Verifications

| Behavior | Requirement | Why Manual | Test Instructions |
|----------|-------------|------------|-------------------|
| ≥95% of members correct on a private sample | Criterion 1 (R-05) | Target code cannot enter the public repo (D15) | Resolved: met, recorded in 04-13-SUMMARY; figures kept private |
| SPK-03 local semantic quality (semantic share, unresolved counts, run time) | SPK-03 | Measured on the private local clone (O4) | Resolved: decided, threshold kept at 0.25; see `docs/spikes/S3-csharp-semantic-local.md` |
| Semantic C# measurement on the real target | SPK-03 | Did not run: its project files use an Import (unsupported-import), so no unresolved share was measured | Carried as 04-13 open item 3 |
| Package legitimacy before the first install of Roslyn, YamlDotNet in Core, and the reference packs | D-07 | The registry seam does not cover NuGet | `checkpoint:human-verify` with the nuget.org owner, download and date evidence from 04-RESEARCH.md (04-01-T1) |
| Lift of the O4 hold | D18 / O4 | A repository-wide shell grep is the check, not a test class | Shell-grep verified (04-03-T2) |

---

## Validation Sign-Off

- [x] All tasks have `<automated>` verify or Wave 0 dependencies
- [x] Sampling continuity: no 3 consecutive tasks without automated verify
- [x] Wave 0 covers all MISSING references
- [x] No watch-mode flags
- [x] Feedback latency < 120s
- [x] `nyquist_compliant: true` set in frontmatter

**Approval:** approved 2026-12-11

## Validation Audit 2026-12-11

| Metric | Count |
|---|---|
| Gaps found | 0 |
| Resolved | 0 |
| Escalated | 0 |
