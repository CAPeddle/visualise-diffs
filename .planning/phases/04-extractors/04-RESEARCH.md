# Phase 4: Extractors - Research

**Researched:** 2026-12-08
**Domain:** Multi-language model extraction (tree-sitter sidecar for C++ and C++/CLI, in-process Roslyn for C#), YAML config, `.csproj` subset evaluation, NuGet reference packs
**Confidence:** MEDIUM (code seams, schema, tree-sitter and Roslyn behaviour were read or measured this session; package legitimacy, default thresholds and several new reason codes are proposals tagged `[ASSUMED]`)

<user_constraints>
## User Constraints (from CONTEXT.md)

### Locked Decisions

Numbering: D-01 and onward are Phase 4 decisions. Project decisions keep their own names (D9, D11, D14, D18) from `docs/requirements/requirements.md`.

**Extraction scope**
- **D-01:** Each commit extracts the changed files, plus every file of each C# project that the change touches. Roslyn semantics and partial types need the whole project. C++ stays changed-files-only. The Phase 6 neighbours may widen this later. — **Reversibility:** reversible
- **D-02:** Over the time budget (P90 5 min, hard limit 20 min, R26), vdiff degrades rather than fails. It narrows scope (C# project to changed files, or semantic to syntax-only), records the fallback with a reason in the model (R-09 labels) and the run notes, and still publishes. This follows R27 (never block a PR) and R-09 (never present partial as complete).

**Config file (.visualise-diffs.yml)**
- **D-03:** The config is read from the **base (target-branch) commit's tree**, so a PR cannot change how its own diff is drawn, for example by excluding its own files. A config change takes effect after merge. For offline runs, use the tree of `--base`. — **Reversibility:** costly — the fixtures, the Phase 9 template reference and private runs all rely on where the file comes from.
- **D-04:** A missing file means the built-in defaults run: the default exclusions apply and no macros are blanked, and the run notes say so. A malformed file or an unknown key exits 1 with the parse error. A typo must not silently change the output. Exit 1 is the R27 "tool failure" code and does not block the PR.
- **D-05:** The existing `--blank` and `--include` CLI flags **add to** the file's lists (union, file values first). Current tests and offline tracing keep working.

**C# depth and fallback**
- **D-06:** `.csproj` evaluation without MSBuild covers a common subset:
  - SDK default compile globs, `Compile Include` and `Compile Remove`.
  - Explicit `Compile` items in legacy projects.
  - `Directory.Build.props` imports.
  - Conditions evaluated for the default configuration only.

  Anything beyond that subset (other imports, custom targets, unevaluable conditions) is reported as a fallback reason, never guessed.
- **D-07:** Reference assemblies come from **NuGet reference-pack packages at pinned versions**, restored into a cache: for example `Microsoft.NETCore.App.Ref`, and the .NET Framework reference assemblies for legacy targets. The result is the same on any machine. The first run needs package access, and the R7 risk (package cache and credentials) applies. Before adding Roslyn and the reference-pack packages, run the package legitimacy checkpoint and pin their versions, as Phase 1 did for npm and Phase 2 for NJsonSchema.
- **D-08:** Fallback is decided **per project, by threshold**. A project stays `semantic` and reports its unresolved-symbol count. It drops to `syntax-only` only when the unresolved share passes a configurable threshold; research pins the default and a fixture pins its behaviour. Labels apply per project and per file, through the frozen schema fields `mode`, `fallback_reason`, `unresolved_symbols` and per-file `mode`.
- **D-09:** The **SPK-03 record** now measures local semantic quality on this laptop against the local clone:
  - the share of types and members extracted semantically versus syntax-only;
  - unresolved-symbol counts;
  - run time.

  The original test (Ubuntu type count within 2% of a Windows baseline) is obsolete. The record lives under `docs/spikes/` and holds generic text only (D15). Target-measured figures stay in the private record.

**C++/CLI lane**
- **D-10:** Lane rule: a file is a C++/CLI candidate when its `.vcxproj` sets CLR support. Within such a file, only types that use managed constructs (`ref class`/`ref struct`, `value class`/`value struct`, `interface class`, `enum class` in a managed context, `gcroot<>` members, `^` handles) go to the `cpp-cli` lane (D-17 of the Phase 2 contract). Native types in the same file stay `cpp`. Config globs in `.visualise-diffs.yml` can override the lane per path.
- **D-11:** `gcroot<T>` and `T^` members stay members, with their type text, **and** emit an `association` edge to the referenced managed type. This is the first emitter of `EdgeKinds.Association`. Edge resolution follows the existing base-edge rules; an unresolvable target follows the same convention as unresolved bases. — **Reversibility:** costly — Phase 5 diffs and Phase 6/7 rendering will consume association edges.
- **D-12:** The scanner **reuses the Rust tree-sitter sidecar** and adds a token check for managed constructs. tree-sitter-cpp does not know C++/CLI syntax, so error nodes are expected there and must not flag the file as failed. There is one parser and one bounded process. The mode label for this lane is `scanner`.

### Claude's Discretion

The owner did not pick these topics, so Claude decides them. The planner may refine them.
- **Extractor code shape:** widen rather than add parallel code (standing rule). Introduce one extractor seam that `TracerPipeline` iterates. Generalise `ScopeFilter` and `ModelBuilder` to all languages, and keep `ExtractorRun` in `RunMeta` as the per-extractor record. Roslyn runs in-process (D14) with its own time and size bounds; the C++ and C++/CLI paths keep `BoundedProcess`.
- **Config reader:** YamlDotNet moves from tests-only into `Vdiff.Core`, at the version the tests already pin. The `fixture.yml` loader's `config` section maps onto the same reader, so fixtures and real runs parse one schema. The new keys are added to `docs/schema/README.md` Grammar if they touch the model contract.
- **Default exclusions (R-03):** applied at the scope step, after export and before extraction. They are overridable from the config. Excluded files are not listed as `unmodelled`, because that list is for files vdiff tried and could not model. They are counted in the run notes instead.
- **Testing while diff goldens stay pending:** add model-level checks per fixture (`csharp`, `cross-stack`, `small-cpp`) that assert the extracted types, modes and labels. Keep the ratchet's `diff` goldens pending until Phase 5. The criterion 1 ≥95% member-accuracy check runs through the private-fixture recipe and is recorded privately.
- **Backlog 999.2 is folded in:** sidecar `parse-timeout` and `parse-error` entries are one-sided today (`ModelBuilder.cs:34-39`), so a type in such a file can read as added or removed. This phase widens `ModelBuilder` and owns R-09 ("never present partial as complete"), so it extends the D-11 (Phase 3) one-side exclusion to sidecar failures.

### Folded Todos

- **999.2 (Phase 03 UAT test 4):** one-sided sidecar failures. Folded, as described above. Close the backlog entry when the plan that fixes it lands.

### Deferred Ideas (OUT OF SCOPE)

- The Ubuntu-versus-Windows runner for C# extraction (D18): Phase 9 trial.
- Backlog 999.3 (`TreeExporter` IOException becomes a skip): a later hardening pass, not Phase 4.
- The package-pin rule config key (in `cross-stack/fixture.yml`): Phase 5 (R-15).
- Whole-repo extraction, and C++ beyond changed files: revisit with the Phase 6 neighbours, if they need it.
</user_constraints>

<phase_requirements>
## Phase Requirements

| ID | Description | Research Support |
|----|-------------|------------------|
| R-02 | Read every target-specific setting from `.visualise-diffs.yml` | Config schema and loader (Standard Stack, Pattern 1, Pitfalls 10, 11); YamlDotNet 18.1.0 strict unknown-key behaviour already relied on by `FixtureLoader`; config read from the exported base tree with an absent-versus-unexported check |
| R-03 | Overridable default exclusions (tests opt-in, `*.Designer.cs`, generated, build output, vendored/`dist/`) | Scope-step design with per-rule counters in run notes; pattern list with sources and `[ASSUMED]` tags (Pattern 2); C# exclusions suppress output but stay compilation inputs (Pitfall 9) |
| R-05 | C++ syntax-only with tree-sitter, length-preserving blanking of configured macros | Existing `blank.rs` and sidecar protocol read; config `blank` list unions with `--blank` (D-05); validation-regex bug WR-06 must not leak into the config path (Pitfall 11); sidecar hardening list (Pattern 5) |
| R-06 | C# file list from `.csproj` (SDK-style and legacy); Roslyn semantic extraction, no MSBuild/VS | Roslyn 5.0.0 prototype measured on both C# fixtures and a 2,000-file synthetic project; csproj subset evaluator facts read from the installed SDK targets; reference-pack layout verified by downloading two packs |
| R-07 | Syntax-only fallback with unresolved count and reason | Unresolved-share definition measured (12.5% base, 7.1% head on the `csharp` fixture; 86% with no references); proposed reason codes; symmetric per-project mode (Pitfall 12) |
| R-08 | C++/CLI header scanner into a managed-wrapper lane | Measured: raw tree-sitter-cpp loses `ref class` types entirely (23 error nodes, only the native class survives); a length-preserving normaliser fixes it (4 error nodes, all types found); sidecar change list (Pattern 4) |
| R-09 | Mode label per language and file, reasons, unmodelled list, never partial-as-complete | Label rules including mixed-mode language entries; 999.2 two-pass exclusion design; error-node accounting for constructs the scanner cannot model |
| SPK-03 | Spike S3 record, reframed to local semantic quality (D-09) | Record outline, metrics source, doc-lift task list (Pattern 8) |
</phase_requirements>

## Project Constraints (from CLAUDE.md)

Extracted from `./.claude/CLAUDE.md` (project) and the global and workspace CLAUDE.md files that were loaded for this session. The planner must treat these as locked.

- **Public repository (D15):** no target-product names, identifiers, paths or target-measured figures in any committed file, including plans and the SPK-03 record. Private results stay in the private record.
- **Stack:** C#/.NET 10 CLI `vdiff`, Roslyn in-process; every extractor emits `vdiff-model/v1` (D14). C++ is tree-sitter syntax-only (D11), no home-grown C++ parser.
- **Safety:** never block a PR; exit 0 on publish or skip, 1 on tool failure (R27). Time: 20-minute hard timeout, P90 under 5 minutes (R26).
- **Privacy:** no posting to ADO or external renderers with target content without explicit PO approval.
- **GSD workflow:** file edits go through a GSD command; this research agent edits nothing outside `.planning/phases/04-extractors/` and does not commit.
- **From CONTEXT (Claude's Discretion, "Extractor code shape"):** widen existing code rather than add parallel code; one extractor seam that `TracerPipeline` iterates; generalise `ScopeFilter` and `ModelBuilder`; keep `ExtractorRun` in `RunMeta`.
- **From the codebase (Phase 1 and 3 conventions the plan should keep):** fixed-text error messages that never echo file content, and a recoverable input problem is reported and the prior state kept rather than terminating the process.
- **Line endings:** committed content is LF; fixtures are pinned to `eol=lf`; shell scripts must be LF.
- **Owner decision 2026-12-08:** exact test totals are not tracked; the full suite must run and pass.

## Summary

Phase 4 widens a C++-only pipeline into three extractors behind one seam. The existing code is well factored for this: `TracerPipeline.Run` already exports both trees, applies one scope filter and builds a model per side, `ModelTypes.cs` already carries every R-09 field (`Modes`, `Languages.CppCli`, `EdgeKinds.Association`, `UnresolvedSymbols`, per-file `Mode`), and the frozen schema needs no change for any recommendation below. What is hard-coded to C++ and must be widened is `ScopeFilter` (extension list), `ModelBuilder` (fixed `Languages.Cpp`, `Modes.SyntaxOnly`, id counting that is not keyed by language), and the pipeline's single sidecar call.

Three findings from this session change how the plan should be written. (1) **D-12 as worded does not work on its own.** tree-sitter-cpp 0.23.4 loses `ref class` types completely: a header with a `public ref class` and a native class parses with 23 error nodes and the sidecar returns only the native class. A length-preserving normalisation pass (blank `ref`/`value`/`interface` and the `public`/`private` visibility prefix, `^` to `*`, `%` to `&`, blank `sealed`/`abstract`/`property`/`event`) brings it to 4 error nodes with every type found. So the "token check" must be a normaliser plus a managed-kind marker inside the sidecar, and signatures must be cut from the pre-normalisation buffer or the golden `gcroot<System::Object^> payload` would come out with `*`. (2) **C# identity must be syntax-derived in both modes.** The committed goldens spell C# signatures without access modifiers (`int RetryCount`, `bool Submit(Order order)`) and keys as written (`Reset(int to)`), which `ToDisplayString` does not give. One syntax walker should produce ids, keys, signatures, modifiers and spans; Roslyn semantics then add only resolved base and association targets and the unresolved count. That keeps ids stable when a project flips between `semantic` and `syntax-only`. (3) **There is a D-11 versus golden conflict** (an association edge for an unresolvable target) that this research does not resolve; see Open Question 1.

Roslyn 5.0.0 was built and run on net10.0 against the real `Microsoft.NETCore.App.Ref` 10.0.15 reference assemblies: 167 references load in about 20 ms, a 2,000-file / 16,000-type synthetic project took 2.4 s for declaration diagnostics, and the net48 reference pack works once its two non-managed DLLs are filtered out. Reference packs download from the nuget.org flat-container v3 endpoint as plain HTTPS with a pinned SHA-512; no NuGet client library is needed, and not using one keeps `nuget.config` credentials out of the process (risk R7).

**Primary recommendation:** Land one foundation plan first (config loader, extractor seam, language-routing `ScopeFilter`, language-keyed `ModelBuilder`/assembler, 999.2 two-pass exclusion, doc lifts), because U3, U4 and U5 all edit `TracerPipeline.cs`, `ModelBuilder.cs`, `ScopeFilter.cs` and `CliApp.cs`; then run U3, U4 and U5 as the parallel wave on top of that seam.

## Architectural Responsibility Map

This is a CLI plus subprocess tool, so the tiers are tool components rather than web tiers.

| Capability | Primary Tier | Secondary Tier | Rationale |
|------------|-------------|----------------|-----------|
| Read config from the base tree | `Vdiff.Core` config loader | exported base tree | D-03: the file is read from the exported base tree after export, before scope |
| Language routing and default exclusions | `Vdiff.Core` scope step | config | R-03 is decided once, after export and before any extractor |
| C++ and C++/CLI parsing, blanking, normalisation | Rust sidecar (`extractors/cpp-ts`) | `CppSidecar` client | One parser and one bounded process (ADR-001, D-12) |
| C++/CLI lane choice (which files are candidates) | `Vdiff.Core` (`.vcxproj` reader) | sidecar (`clr` file flag, per-type `managed` marker) | The project file knows CLR support; the sidecar knows which types use managed constructs |
| C# project discovery and evaluation subset | `Vdiff.Core` (XML reader) | exported tree listing | No MSBuild (R-06); pure XML and glob work over exported paths |
| C# parsing and semantic resolution | In-process Roslyn (`Vdiff.Core`) | reference-pack cache | D14: Roslyn in-process; bounded by cancellation tokens, not a subprocess |
| Reference-pack restore and cache | `Vdiff.Core` (HTTPS client, zip extraction) | local cache directory | D-07: pinned packages, SHA-512 verified, no NuGet client, no credentials |
| Mode labels, reasons, unmodelled list | Model assembler | each extractor reports its own | R-09 labels are produced where the facts are known and merged once |
| Run notes (config source, exclusion counts, fallbacks) | CLI stdout lines | — | `run.meta.json` and the model schemas are frozen; existing notes are fixed-text stdout lines (`OutsideScopeLine`) |

## Standard Stack

### Core
| Library | Version | Purpose | Why Standard |
|---------|---------|---------|--------------|
| Microsoft.CodeAnalysis.CSharp | 5.0.0 | In-process Roslyn parsing, compilation, semantic model | D14. Built and run on net10.0 this session. 5.0.0 matches the .NET 10 SDK compiler line (`global.json` pins SDK 10.0.1xx), is already in the local NuGet cache, and has been in the field for over a year (published 2025-11-18). `5.12.0` (published 2026-11-13, has a native `net10.0` group) also built and gave identical fixture results; it is an optional bump, see Open Question 6 |
| YamlDotNet | 18.1.0 | `.visualise-diffs.yml` reader in `Vdiff.Core` | Locked by CONTEXT (same version the tests pin); its default deserialiser rejects unknown keys, which `FixtureLoader` already relies on. Registry shows 18.1.1 exists; do not bump (CONTEXT Claude's Discretion fixes the pin) |
| Microsoft.Extensions.FileSystemGlobbing | 10.0.15 (already referenced) | `.csproj` default globs, config globs, exclusion globs | Already in `Vdiff.Core`; used by `ScopeFilter` |
| tree-sitter / tree-sitter-cpp (Rust) | `=0.27.0` / `=0.23.4` (unchanged) | C++ and C++/CLI parsing in the sidecar | ADR-001; pinned in `Cargo.toml` and `Cargo.lock` |
| System.Xml.Linq, System.IO.Compression, System.Reflection.Metadata | inbox (the last also comes with Roslyn) | csproj/vcxproj XML, nupkg extraction, PE metadata check | No extra packages |

### Reference packs (restored at run time, not referenced by the build)

| Target | Package | Pinned version | Layout read from the nupkg | SHA-512 (computed from the downloaded bytes) |
|--------|---------|----------------|----------------------------|----------------------------------------------|
| `net10.0` | Microsoft.NETCore.App.Ref | 10.0.15 | `ref/net10.0/*.dll` (274 files under `ref/`) | `fS+R/OlE7AEqsnQ5FzHYUAR5dw4l3jF4eXpmk8dCCas0BFRd4LNlpzZ4BYcLoOOY3IM7JuEoF/1gwdgr8rfF8Q==` |
| `net48` | Microsoft.NETFramework.ReferenceAssemblies.net48 | 1.0.3 | `build/.NETFramework/v4.8/*.dll` (133 files) plus `Facades/` (104 files); also `RedistList/FrameworkList.xml` | `XWKgyeNadNcTQaIVvQB8BrdCNrEar6fo/de1OdQRZ9HFy0jcBSaM8IV5q64ZampsSnC8AlTsACaGZUuoFw41RA==` |
| `net9.0`, `net8.0` | Microsoft.NETCore.App.Ref | latest 9.0.x / 8.0.x the executor pins (9.0.23 and 8.0.34 exist as SDK packs on this machine) | same `ref/netX.0/` shape `[ASSUMED]` | executor computes |
| `net472`, `net471`, `net47`, `net462`, `net461`, `net481` | Microsoft.NETFramework.ReferenceAssemblies.net4xx | 1.0.3 (registry query this session shows 1.0.3 as the latest stable for each of these ids) | same shape as net48 `[ASSUMED]` | executor computes |
| `netstandard2.1` | NETStandard.Library.Ref | 2.1.0 | not opened `[ASSUMED]` | executor computes |
| `netstandard2.0` | NETStandard.Library | 2.0.3 | `build/netstandard2.0/ref/*.dll` (read from the nupkg listing) | executor computes |

Any other target framework (including `-windows` and ASP.NET Core shared frameworks, whose `Microsoft.WindowsDesktop.App.Ref` and `Microsoft.AspNetCore.App.Ref` packages exist on nuget.org but were not opened) falls back to `syntax-only` with reason `unsupported-target-framework` `[ASSUMED]`. The pin table lives in code, one row per supported target framework, with package id, version and SHA-512.

Verified registry facts (nuget.org search and flat-container APIs, queried this session): Microsoft.CodeAnalysis.CSharp, Microsoft.NETCore.App.Ref and the net4xx reference-assembly packages are owned by `Microsoft` (the first two also `RoslynTeam` / `dotnetframework`), carry the verified-owner flag, and have download totals of about 2.07 billion, 598 million and 43 to 58 million respectively. YamlDotNet is owned by its maintainers, verified, about 650 million downloads.

### Alternatives Considered
| Instead of | Could Use | Tradeoff |
|------------|-----------|----------|
| Plain HTTPS to the flat container | `NuGet.Protocol` / `NuGet.Packaging` | A NuGet client reads `nuget.config` and credential providers, which is exactly the R7 exposure, and adds a large dependency tree. Plain HTTPS to one fixed host with a pinned hash has no credential surface. Cost: about 100 lines of download, verify and extract code (Don't Hand-Roll lists what must not be hand-rolled inside that) |
| SDK `packs/` folder as the reference source | n/a | The installed SDK carries `Microsoft.NETCore.App.Ref` for the SDK's own TFMs, so it needs no network. D-07 locks NuGet packs at pinned versions so results are machine-independent, so do not use it as the primary; it is only useful as a test-time source |
| Roslyn symbol walk for the model | One syntax walker plus semantic enrichment | See Pattern 3. A symbol walk gives different keys and signatures than the goldens spell and ids that change when mode changes |
| `Basic.Reference.Assemblies` for tests | Test references from the running runtime's managed assemblies | Third-party package avoided; the runtime's own managed assemblies compile the fixtures (verified: same single unresolved `Order` result) once native DLLs are filtered |

**Installation:**
```bash
dotnet add src/Vdiff.Core/Vdiff.Core.csproj package Microsoft.CodeAnalysis.CSharp --version 5.0.0
dotnet add src/Vdiff.Core/Vdiff.Core.csproj package YamlDotNet --version 18.1.0
```
`Vdiff.Tests` keeps its own YamlDotNet reference or drops it and uses the Core one through the project reference (planner's call; both must stay 18.1.0).

**Version verification:** `curl -s https://api.nuget.org/v3-flatcontainer/<id-lowercase>/index.json` lists versions; the three versions above exist. The two SHA-512 values above were computed with `openssl dgst -sha512 -binary | openssl base64` over nupkgs downloaded this session. They were not cross-checked against the nuget.org catalog `packageHash`; the executor must do that at pin time.

### In-repo values the plan codes against (each file was opened this session; quotes verbatim)

| Value | Source | Verbatim |
|-------|--------|----------|
| Language values | `docs/schema/vdiff-model-v1.schema.json:61` | `"enum": ["cpp", "csharp", "cpp-cli"]` |
| Type kinds | `docs/schema/vdiff-model-v1.schema.json:75` | `"enum": ["class", "struct", "enum", "interface", "union", "record", "delegate"]` |
| Member kinds | `docs/schema/vdiff-model-v1.schema.json:153` | `"enum": ["method", "field", "alias", "enumerator", "property", "event", "constructor"]` |
| Access values | `docs/schema/vdiff-model-v1.schema.json:87` | `"enum": ["public", "protected", "private", "internal", "protected-internal", "private-protected", "none"]` |
| Modes | `docs/schema/vdiff-model-v1.schema.json:260` | `"enum": ["semantic", "syntax-only", "scanner"]` |
| Reason and fallback_reason pattern | `docs/schema/vdiff-model-v1.schema.json:320` | `"pattern": "^[a-z][a-z0-9-]*$"` |
| Edge kinds | `docs/schema/vdiff-model-v1.schema.json:185` | `"enum": ["base", "association"]` |
| Sidecar file statuses | `src/Vdiff.Core/Extraction/CppSidecar.cs:255` | `file.Status is not ("ok" or "timeout" or "error")` |
| Sidecar schema strings | `src/Vdiff.Core/Extraction/CppSidecar.cs:98-99` | `RequestSchema = "vdiff-cpp-ts-request/v0"`, `ResponseSchema = "vdiff-cpp-ts/v0"` |
| Tier-one export extensions | `src/Vdiff.Core/Git/TreeExporter.cs:273-274` | `".h", ".hpp", ".hh", ".hxx", ".inl", ".ipp", ".c", ".cc", ".cpp", ".cxx", ".cs",` / `".csproj", ".vcxproj", ".filters", ".props", ".targets", ".sln", ".slnx", ".yml", ".yaml",` |
| Today's C++ scope extensions | `src/Vdiff.Core/Scope/ScopeFilter.cs:15` | `".h", ".hpp", ".hh", ".hxx", ".cpp", ".cc", ".cxx",` |
| Side-coding comment to change | `src/Vdiff.Core/Model/ExclusionReasons.cs:7-8` | `reasons Phase 1 already wrote without a side (` `non-utf8-path` `, ` `parse-timeout` `, ` `parse-error` `) stay as they are and are never side-coded.` |
| One-sided sidecar entries (999.2) | `src/Vdiff.Core/Model/ModelBuilder.cs:34-39` | `case "timeout": skipped.Add(new UnmodelledEntry(file.Path, ReasonParseTimeout));` and the `default:` arm with `ReasonParseError` |
| Warning fires on any side-coded reason | `src/Vdiff.Core/Diff/ModelDiffer.cs:88` | `if (baseModel.Unmodelled.Concat(headModel.Unmodelled).Any(u => ExclusionReasons.IsSideCoded(u.Reason)))` |
| Unresolved-base convention (edge without `to`) | `src/Vdiff.Core/Model/ModelBuilder.cs:86-92` and `BaseResolver.Resolve` | `new EdgeModel(EdgeKinds.Base, new TypeRef(type.Language, type.Id), BaseResolver.Resolve(written, type, types), written, null)`; `Resolve` returns `null` for no, ambiguous or self match |

## Package Legitimacy Audit

The `package-legitimacy check` seam accepts only npm, pypi and crates (`Usage: gsd-tools package-legitimacy check --ecosystem <npm|pypi|crates> ...`), so it cannot rate NuGet packages. No package below earns `[VERIFIED: ...]` under the package-name provenance rule. The evidence is nuget.org metadata; every row is `[ASSUMED]` until a human confirms it at the D-07 checkpoint, and the planner must add a `checkpoint:human-verify` task before the first install.

| Package | Registry | Age | Downloads | Source Repo | Verdict | Disposition |
|---------|----------|-----|-----------|-------------|---------|-------------|
| Microsoft.CodeAnalysis.CSharp 5.0.0 | NuGet | first published years ago; 5.0.0 on 2025-11-18 | ~2.07 B total | github.com/dotnet/roslyn (nuspec `repository`) | not rated by seam `[ASSUMED]` | Approved subject to the human-verify checkpoint |
| Microsoft.CodeAnalysis.Common 5.0.0 (transitive) | NuGet | as above | n/a | github.com/dotnet/roslyn | not rated `[ASSUMED]` | Approved with the above |
| Microsoft.NETCore.App.Ref 10.0.15 (runtime download, not a build reference) | NuGet | years | ~598 M total | dot.net | not rated `[ASSUMED]` | Approved subject to checkpoint; hash-pinned in code |
| Microsoft.NETFramework.ReferenceAssemblies.net4xx 1.0.3 (runtime download) | NuGet | years | 43 to 58 M total | github.com/Microsoft/dotnet (reference-assemblies) | not rated `[ASSUMED]` | Approved subject to checkpoint; hash-pinned |
| NETStandard.Library.Ref 2.1.0, NETStandard.Library 2.0.3 (runtime download) | NuGet | years | not queried | not queried | not rated `[ASSUMED]` | Only if netstandard targets are supported; checkpoint first |
| YamlDotNet 18.1.0 | NuGet | years | ~650 M total | github.com/aaubry/YamlDotNet | not rated `[ASSUMED]`; already a test dependency since Phase 2 | Approved; move from tests-only to Core |

**Packages removed due to SLOP verdict:** none (the seam did not run for NuGet).
**Packages flagged SUS:** none by evidence; all rows need the human-verify checkpoint because the seam cannot rate them.
**Postinstall scripts:** not applicable to NuGet runtime downloads; the nupkgs carry only assemblies, `.targets` and metadata. The reference packs are never executed or imported as MSBuild logic, only unzipped for their DLLs.

## Architecture Patterns

### System Architecture Diagram

```
 CLI args (--repo --base --head --blank --include)       [offline] or --pr variables
        │
        ▼
 resolve commits ──► list + export BOTH trees (tier 0 changed, tier 1 source/project/.yml/.props, tier 2 rest)
        │                      │
        │                      ▼
        │        ConfigLoader(base tree) ──► absent in tree? ──► built-in defaults + run note
        │                      │                 listed but not exported? ──► exit 1 (fail closed)
        │                      │                 malformed / unknown key / alias / >64 KiB ──► exit 1
        │                      ▼
        │            EffectiveConfig = file values ∪ CLI flags (file first, D-05)
        │                      │
        ▼                      ▼
 ScopeStep (per changed path, per side):
   language routing (.cs → csharp; .h/.cpp… → cpp or cpp-cli) → R-03 default exclusions → config include/exclude
   counters per rule ──► run notes (stdout), NOT unmodelled
        │
        ├────────────────────────────┬─────────────────────────────────────────┐
        ▼                            ▼                                         ▼
  C++ / C++/CLI extractor       C# extractor                         (future extractors)
  .vcxproj reader → CLR files   csproj discovery (both trees)
  one sidecar call per side     touched projects (D-01) → subset evaluator
   files + clr flag + blank     → compile set ─► Roslyn compilation per project
   sidecar: blank macros →      reference set from pack cache (pinned, SHA-512)
   CLR normalise → parse →      declaration diagnostics + unresolved share
   extract; text from           ─► semantic | syntax-only (per project, symmetric across sides)
   pre-normalise buffer         syntax walker ► ids, keys, signatures, spans
        │                            │
        └──────────────┬─────────────┘
                       ▼
        ModelBuilder (widened, per side): language-keyed id counting (D-21), edges (base, association),
        per-file + per-language labels, unmodelled
                       │
        999.2 pass: a path that failed on EITHER side is removed from BOTH models and listed in both
        with a side-coded reason (base-/head-/both-parse-timeout …)
                       ▼
        Canonical → ModelDiffer → writers (unchanged)       RunMeta.Extractors: one ExtractorRun each
```

### Recommended Project Structure
```
src/Vdiff.Core/
├── Config/            # VdiffConfig (POCO), ConfigLoader (strict YamlDotNet), DefaultExclusions
├── Scope/             # ScopeFilter widened: language routing + exclusion rules + counters
├── Extraction/
│   ├── IExtractor.cs         # the seam TracerPipeline iterates
│   ├── CppSidecar.cs         # existing; gains clr flag + managed marker
│   ├── CppExtractor.cs       # cpp and cpp-cli lanes, one sidecar call per side
│   ├── VcxprojReader.cs      # CLRSupport detection, ClInclude/ClCompile items
│   └── CSharp/
│       ├── CsprojEvaluator.cs     # D-06 subset, Directory.Build.props, TFMs, defines
│       ├── ReferencePacks.cs      # pin table, cache, download, verify, extract
│       ├── CSharpExtractor.cs     # compilation, share, mode, edges
│       └── CSharpSyntaxModel.cs   # the one syntax walker
├── Model/             # ModelBuilder (widened to all languages, keeps its name), ExclusionReasons (+ parse reasons)
└── Pipeline/          # TracerPipeline iterates extractors; run budget
tests/Vdiff.Tests/
├── Config/, Extraction/, Extraction/CSharp/   # new classes (see Validation Architecture)
extractors/cpp-ts/src/   # blank.rs gains clr normalisation (new clr.rs), extract.rs gains managed marker
docs/spikes/S3-csharp-semantic-local.md   # SPK-03 record (generic text only)
```

### Pattern 1: Config loader reads from the exported base tree
**What:** After `exporter.Export(baseListing, ...)`, look up `.visualise-diffs.yml` at the tree root. Three cases: (a) not in `baseListing.Entries` → defaults plus a run note; (b) in the listing but not in `baseExport.Written` (skipped as too large, symlink, collision, total-limit) → exit 1 with a fixed message, never defaults; (c) written → read at most 64 KiB, deserialise strictly into `VdiffConfig`, exit 1 on any YAML error or unknown key.
**Why this shape:** `.yml` is a tier-1 extension in `TreeExporter.TierOneExtensions`, so the file is exported ahead of tier-2 files, but the total limit can still skip it; case (b) is the silent-defaults hole D-04 forbids. `TracerPipeline.Run` currently receives a ready-made `ScopeFilter`; the scope must instead be built inside `Run` after the base export (the scope is first used after both exports, so this only moves construction). `CliApp` also reads `scope` after the run for `OutsideScopeLine`, so `PipelineResult` must return the effective scope or the counts.
**Fixtures:** for **synthetic** fixtures, `FixtureHarness.BuildSyntheticRepo` writes the fixture's `config:` section as `.visualise-diffs.yml` into the base commit (and the same bytes into head, unchanged, so it is not a change), and `FixtureSettings` becomes the Core config type; D-03 is then exercised for real. Keep one test where head modifies the file and the diff must still use the base file. **Private** fixtures cannot have a file written into a real clone's base commit: `PrivateFixtures.RunShape` calls `FixtureHarness.CliArguments(f, repo, base, head, outDir)` (read this session), so keep the flag translation for `config.include` and `config.blank` in private mode (D-05 union makes that equivalent), and let the clone's own committed config, if it has one, apply through D-03. State this asymmetry in the plan; criterion 1 and SPK-03 both run through the private path, so the private path must keep working with the new keys (new config keys beyond `include` and `blank` have no CLI flag, so a private fixture that needs them depends on the clone's committed file).
**Proposed schema** (all keys optional; unknown keys exit 1; `[ASSUMED]` names, the planner may rename):
```yaml
include: ["src/**"]            # restrict analysis; union with --include (file first)
exclude: ["**/Generated/**"]   # extra exclusions, all languages
blank: [EXPORT_API]            # macro names; union with --blank; same identifier rule and caps as the CLI
default_exclusions:            # R-03; each true by default, set false to opt out (tests: set false to include them)
  tests: true
  designer: true
  generated: true
  build_output: true
  vendored: true
csharp:
  projects: ["src/**/*.csproj"]   # absent = every .csproj in the tree is a candidate
  max_unresolved_share: 0.25      # D-08, see Open Question 5
cpp_cli:
  include: ["interop/**"]         # force candidate (lane) per path, D-10
  exclude: ["interop/native/**"]
```
Later phases add keys (package-pin rules in Phase 5); strictness means each phase adds its keys in the same commit as the code that reads them.

### Pattern 2: Scope step with per-rule counters
**What:** `ScopeFilter.IsInScope(path)` becomes a decision that returns a language and, when out of scope, a reason (`unsupported-extension`, `default-exclusion:<rule>`, `config-exclude`, `not-included`). Counters feed fixed-text stdout run notes such as `vdiff: config: none found in the base tree, defaults applied` and `vdiff: N file(s) excluded by default exclusions (tests A, designer B, ...)`. Excluded files are never listed as `unmodelled` (CONTEXT). Keep one enforcement point: C++ and C# both ask the same scope object.
**Default pattern proposals** (all `[ASSUMED]` except the C# generated-code rule; every one overridable):
- **designer:** `**/*.Designer.cs` (named in R-03).
- **generated (C#):** file name starts `TemporaryGeneratedFile_`, or the name without its extension ends in `.designer`, `.generated`, `.g` or `.g.i` `[CITED: https://source.dot.net/Microsoft.CodeAnalysis/SourceGeneration/GeneratedCodeUtilities.cs.html, fetched this session: file name must have an extension; prefix "TemporaryGeneratedFile_"; suffixes ".designer", ".generated", ".g", ".g.i" on the name without extension, all case-insensitive]`, or the leading comment trivia contains `<autogenerated` or `<auto-generated` (same source, `Contains` check). The Roslyn helper does not match `*.Designer.cs` and `*.g.cs` as separate globs; it matches by stem suffix, which also covers them.
- **generated (C++):** `*.pb.h`, `*.pb.cc`, `moc_*.cpp`, `*_generated.h`, `*.generated.h` and a header marker comment (`DO NOT EDIT` / `Generated by`) `[ASSUMED]`.
- **build_output:** `**/bin/**`, `**/obj/**`, `**/Debug/**`, `**/Release/**`, `**/x64/**`, `**/Win32/**` `[ASSUMED]`; the .NET SDK itself excludes `bin/**`, `obj/**` from default Compile globs (verified, Pattern 6).
- **vendored:** `**/vendor/**`, `**/third_party/**`, `**/thirdparty/**`, `**/node_modules/**`, `**/dist/**`, `**/external/**` `[ASSUMED]`.
- **tests (opt-in, excluded by default):** directory segments `test`, `tests`, `Test`, `Tests`, `UnitTests`, `*.Tests`, `*.Test`, `*Tests`, and C# projects whose name matches the same `[ASSUMED]`.
These globs are generic and contain no target data. Whole test **projects** should be dropped at project level; for C# see Pitfall 9.

### Pattern 3: One syntax walker, semantics only enrich
**What:** A single `CSharpSyntaxWalker` (or explicit recursion over `MemberDeclarationSyntax`) emits every `TypeModel` and `MemberModel` field from syntax: kind, name with arity marker (`Foo<>`, `Pair<,>`), scope (namespace or enclosing type fqn, file-scoped namespaces included), access (declared, else the language default: `internal` at namespace scope, `private` when nested; interface members `public`), modifiers, bases as written (a sorted set), key, signature and span. `semantic` mode then uses `SemanticModel` for exactly three things: base-edge `to` (resolved symbol's id), the unresolved share, and (if the planner takes Open Question 2) association targets. `syntax-only` leaves `to` absent.
**Why:** the goldens pin syntax-derived text. Verified in the golden `diff.json` files: `Reset(int to)`, `bool Submit(Order order)`, `int RetryCount` (public to protected, accessor list dropped), `T Value`, `decimal Total`. Roslyn's `ToDisplayString` produced `Submit(Order)` and `Foo<T>`, and `GetMembers()` returned `get`/`set` accessor methods (`Count.get` and so on) that must be skipped. Using one walker also means a project that flips mode between base and head cannot change any id, key or signature.
**C# signature rule (needs a README Grammar entry, `[ASSUMED]` beyond the golden-pinned cases):** type (or return type), then name with its type parameters, then the parameter list as written with whitespace collapsed; no access modifier, no other modifier (those go to `modifiers`), no attributes, no accessor list, no body. Property: `<type> <name>`; indexer: key `this[<param types as written>]`; constructor key uses the plain type name; operators and conversions named like C++ (`operator +`); destructors `~Name()`.
**Kinds and modifiers needing Grammar entries before emission** (README says a shape not listed is added to it in the same commit): `record` for both `record` and `record struct` (with modifier `struct` for the latter), delegates as type kind `delegate`, enum members as kind `enumerator` with access `none` (mirrors C++), indexers as `property`, events as `event`, finalizers as `method`.
**Partial types:** merge parts by id into one `TypeModel` with `partial: true`, `files` sorted ordinally (file is `files[0]`, span is the earliest part in that file), per the README rules. Members of every included part go into the one type. Repeated non-partial ids (same fqn in two projects) keep the existing D-21 `#path` suffix logic.

### Pattern 4: C++/CLI inside the sidecar (D-12 made concrete)
**Measured behaviour (release sidecar binary, this session):**
1. Raw header with `public ref class EngineWrapper`, a native class holding `gcroot<System::Object^>`, `ref class ... sealed : public Base, IFoo`, `ref struct`, `value class`, `interface class`, `enum class`, `generic<typename T> ref class`, `delegate`: **23 error nodes; only the native class `EngineEvents` extracted.**
2. After a length-preserving normaliser (blank `ref`/`value`/`interface` before `class`/`struct`, blank a preceding `public`/`private`/`internal`, blank `sealed`/`abstract` after a name, `^` to `*`, `%` to `&`): **4 error nodes, every type extracted** (`generic<...>` and `delegate` still vanish).
3. Additionally blanking `property` and `event`: **error nodes 5 to 1 on the sample, and `property`/`event` members get the right keys** (without it `event X Changed;` produced a bogus member named `System`).
**Required sidecar work (Rust, additive protocol; keep schema strings `v0`, the C# client ignores unknown fields and `Vdiff.FakeSidecar` hard-codes the `v0` prefix):**
- Request: per-file `clr: true` for CLR-candidate files (from the `.vcxproj` reader or the `cpp_cli` config). Older sidecars ignore unknown request keys silently, so the client must also see a response `features` entry (for example `"clr"`) whenever it sent a `clr` file, and fail closed otherwise.
- Normalise on a copy **after** user macro blanking, parse the copy, and cut every name and signature from the pre-normalisation (post-blanking) buffer. Offsets are identical because the pass is length-preserving. This is what keeps the golden signature `gcroot<System::Object^> payload`.
- Per type: a `managed` marker read from the tokens the normaliser blanked immediately before the specifier: `ref`, `value`, `interface`, `enum` (in a CLR file), or `native-with-managed-members` when any member signature (original text) contains `gcroot<` or a `^` handle. A type with a marker is `cpp-cli`; all others in the file stay `cpp` (D-10). `EngineEvents` in the cross-stack fixture is such a native-with-managed-member type and is expected in the lane (golden: `cpp-cli class Synthetic::Interop::EngineEvents`).
- Kind mapping per README Identity: `ref class` and native `class` give `class`; `value class` gives `struct`; `interface class` gives `interface` (the sidecar currently says `class`); `enum class` gives `enum`. `ref struct` and `value struct` need a Grammar entry (`struct` is the natural choice; `interface struct` gives `interface`).
- Defaults: members of an interface are `public` (measured: the sidecar gave `private method Do()` for `interface class IFoo`); a `value class` and `ref class` default `private`, `ref struct` and `value struct` default `public`.
- Member kinds: with `property`/`event` blanked, emit them as kind `property` / `event` (the schema has both) using the recorded marker, otherwise they read as `field`.
- Anything the scanner knowingly cannot model (`generic<`, `delegate`, finalizer `!Name`) adds 1 to the file's `error_nodes` per occurrence, the same accounting trick as the depth-cap skips (T-01-16), so the file is visibly partial (R-09). Error nodes in a CLR file never make the file `unmodelled` (D-12); only status `timeout`/`error` does.
- The lane's mode label is `scanner` for cpp-cli types and for the files whose types went to the lane; remaining native types and files stay `syntax-only`.
**Candidate files (D-10):** parse each `.vcxproj` with `System.Xml.Linq` (local-name matching, MSBuild 2003 namespace). A project is a CLR project when any `PropertyGroup` (conditional or not) sets `CLRSupport` to `true` or `NetCore` `[CITED: https://devblogs.microsoft.com/cppblog/porting-a-c-cli-project-to-net-core/ (fetched): "Replace <CLRSupport>true</CLRSupport> with <CLRSupport>NetCore</CLRSupport>" and "<CLRSupport> is specified separately in each configuration/platform-specific property group"]`. `/clr:pure` and `/clr:safe` are "removed in Visual Studio 2017 and later" `[CITED: https://learn.microsoft.com/en-us/cpp/build/reference/clr-common-language-runtime-compilation (fetched)]`, so `Pure` and `Safe` are not candidates. `OldSyntax` (the pre-2005 `__gc` syntax, which this scanner does not parse) is also not a candidate; both the existence of that value and this treatment are `[ASSUMED]`. Candidate files are the project's `ClInclude` and `ClCompile` items resolved relative to the project directory (backslashes to `/`, `..` normalised, escaping the tree refused), plus per-item `CompileAsManaged`. `$(...)` in an item path is unevaluable, so skip the item and count it. Config `cpp_cli.include`/`exclude` override per path (D-10).

### Pattern 5: C++ hardening list (U3)
The sidecar already blanks, extracts and bounds work (ADR-001; protocol in `protocol.rs`). The plan should do only what R-05 needs plus the Phase 1 known gaps that touch the success criterion: config-driven blanking through the shared `blank` list (cap 256 names, identifier rule below), keep `Languages.Cpp` ids unchanged, and decide gaps explicitly rather than silently. Known gaps recorded in Phase 1 and still open: typedef of an anonymous struct yields no type; a macro call with arguments in a class body may yield a bogus member; unions are not extracted although `union` is a schema kind. The ≥95% member accuracy check is private (criterion 1); no public figure.

### Pattern 6: `.csproj` evaluator subset (D-06)
Facts read from the installed .NET SDK's `Microsoft.NET.Sdk.DefaultItems.props/.targets` (this session):
- `Compile Include="**/*$(DefaultLanguageSourceExtension)"`, with `Exclude="$(DefaultItemExcludes);$(DefaultExcludesInProjectFolder)"`, only when `EnableDefaultCompileItems` is `true`. Documented defaults: `EnableDefaultItems` and `EnableDefaultCompileItems` default `true` `[CITED: https://learn.microsoft.com/en-us/dotnet/core/project-sdk/msbuild-props]`.
- `DefaultItemExcludes` accumulates `$(BaseOutputPath)/**` (bin), `$(BaseIntermediateOutputPath)/**` (obj), `**/*.user`, `**/*.*proj`, `**/*.sln`, `**/*.slnx`, `**/*.vssscc`, `**/.DS_Store` `[VERIFIED: Microsoft.NET.Sdk.DefaultItems.targets lines 35-50 of the installed SDK]`. `DefaultExcludesInProjectFolder` adds `**/.*/**` (dot folders), and the SDK warns it is for items inside the project folder only (a `..\Shared\x.cs` link must not be matched against it) `[VERIFIED: same file, line 56 and its comment]`.
- Nested project folders are not excluded by the default glob, so a parent project includes a child project's files; this is faithful MSBuild behaviour and a known source of duplicate types. Do not "fix" it.
- Directory.Build.props: MSBuild walks upward from the project directory and imports the first one it finds, then stops, unless that file imports the outer one with `GetPathOfFileAbove` `[CITED: https://learn.microsoft.com/en-us/visualstudio/msbuild/customize-by-directory]`. It is imported early, so projects override it.
- Implicit usings: for `Microsoft.NET.Sdk` the generated global usings are `System`, `System.Collections.Generic`, `System.IO`, `System.Linq`, `System.Net.Http`, `System.Threading`, `System.Threading.Tasks` when `ImplicitUsings` is `enable`; since .NET 8 `System.Net.Http` is not added for .NET Framework targets; `Using` items add more `[CITED: https://learn.microsoft.com/en-us/dotnet/core/project-sdk/overview]`. The generated file lives in `obj/` and is therefore absent from the export, so the evaluator must **synthesise** it, or every use of those types counts as unresolved. Other SDKs (`.Web`, `.Worker`, desktop) have larger lists; treat them as unsupported SDK (`unsupported-sdk`) in this phase `[ASSUMED]`.
**Implementation subset:** `XDocument` with DTD processing prohibited and no external resolver; `PropertyGroup` and `ItemGroup` with an `Include`/`Remove`/`Update` on `Compile`; `$(Prop)` expansion from the project and the nearest Directory.Build.props plus `MSBuildThisFileDirectory`, `MSBuildProjectDirectory`, `MSBuildProjectName`, `TargetFramework`, `Configuration=Debug`, `Platform=AnyCPU`; `Condition` limited to `==`, `!=`, `And`, `Or`, `!` and `Exists()` over those properties; anything else (other `Import`, `Target`, `UsingTask`, `%(metadata)` globs, unknown properties inside a condition or item path) yields a fallback reason `unsupported-<what>` and the project becomes `syntax-only`. `TargetFramework` singular wins over `TargetFrameworks`; with only the plural form, evaluate the first listed framework and say so `[ASSUMED]`. Defines: `DEBUG;TRACE`, the target-framework symbols (`NET10_0`, `NET10_0_OR_GREATER`, `NETCOREAPP`, `NETFRAMEWORK`, `NET48` and so on), plus `DefineConstants` from the project `[ASSUMED]`. `Nullable` and `LangVersion` map to compilation options; default language `Latest`.
**Bounds (the evaluator reads outside input):** walk Directory.Build.props upward only to the exported tree root; confine every `Include` path (after `..` normalisation) to the tree and refuse the rest with a reason; cap project count, files per project, glob count, and XML size; never read a path outside the export.
**D-01 "touched project":** evaluate every `.csproj` in each side's tree (cheap: XML plus glob over the path listing), then a project is touched when a changed path is in its compile set, or the `.csproj` or the nearest Directory.Build.props/`.targets` it depends on changed. A changed Directory.Build.props touches every project under its directory; this is the widest case and is what the time budget guards.

### Pattern 7: Reference packs without a NuGet client
Flow: pin table lookup by effective target framework (unsupported gives fallback reason) -> cache check `<cache>/<id>/<version>/` complete marker -> otherwise `GET https://api.nuget.org/v3-flatcontainer/<id-lower>/<version-lower>/<id-lower>.<version-lower>.nupkg` -> stream to a temp file with a size cap -> verify SHA-512 against the pinned value (mismatch aborts, cache untouched) -> extract **only** the whitelisted DLL folders (`ref/<tfm>/`, `build/.NETFramework/<ver>/` including `Facades/`, `build/netstandard2.0/ref/`) to a sibling temp directory with zip-slip and total-size checks -> atomic rename into place -> list DLLs. Reference set: every DLL in the folder that `PEReader.HasMetadata` accepts (the net48 pack holds two non-managed DLLs that otherwise produce CS0009/CS1509 errors; the runtime directory also holds many). Failure to obtain a pack (offline, hash mismatch, timeout) is a per-project fallback to `syntax-only` with reason `reference-pack-unavailable`, never a run failure. No `Authorization` header, no `nuget.config`, no environment credentials, one fixed host; tests inject an `HttpMessageHandler` exactly like `AdoPullRequestClient`. Cache directory: `VDIFF_REFPACK_CACHE` if set, else the per-user local application data folder `[ASSUMED]`; concurrent runs must tolerate each other (temp dir plus atomic rename, treat an existing target as success).

### Pattern 8: SPK-03 record and the documentation lifts
First plan task (U4 opens with it): `docs/spikes/S3-csharp-semantic-local.md`, generic text only. It states the reframed question (can Roslyn, from `.csproj` plus pinned reference packs, give useful semantic C# extraction on the Windows laptop against the local clone), the method (run the private-trial script on the local clone; read the base and head model files), and the metrics (share of types and members in `semantic` versus `syntax-only` projects, unresolved counts and share per project, wall time per stage). Target-measured numbers go only into the private record (`docs/how-to/private-fixtures.md` recipe, `.planning` private notes). Public text records the method and the threshold decision rule, not figures. Documentation lifts in the same first task: ROADMAP Phase 4 criterion 2 and the two "on hold pending O4" lines in the overview and Phase 4 header, REQUIREMENTS SPK-03 row and its traceability note, STATE blockers entry, PROJECT.md O4 and the Runner constraint line, and the S3 row of the plan document (mark the Ubuntu test superseded by D-09).

### Anti-Patterns to Avoid
- **A symbol-walk model for C#:** different keys and signatures than the goldens, mode-dependent ids. Use the syntax walker (Pattern 3).
- **Parsing the normalised buffer and cutting text from it:** signatures would show `*` for `^` and break the golden.
- **Defaulting silently when the config is present but unexported:** violates D-04 (Pattern 1, case b).
- **Dropping default-excluded C# files from the compilation:** creates unresolved members when the other half of a partial type is a Designer file (Pitfall 9).
- **Per-side mode decisions:** one side semantic and the other syntax-only makes `to` appear or vanish and shows false `modified` edges (Pitfall 12).
- **Counting raw diagnostics as the unresolved number:** six types with no references gave 24 diagnostics (Pitfall 11).

## Don't Hand-Roll

| Problem | Don't Build | Use Instead | Why |
|---------|-------------|-------------|-----|
| C# parsing, binding, accessibility, partial merging, base resolution | A C# parser or name resolver | Roslyn (`CSharpSyntaxTree`, `CSharpCompilation`, `SemanticModel`) | Overload and namespace rules, `global using`, file-scoped namespaces, partial merging |
| C++ parsing | Regex or ad-hoc scanners for class bodies | The tree-sitter sidecar plus the length-preserving normaliser | ADR-001, D11; the normaliser only rewrites tokens, it never parses |
| YAML parsing | A YAML subset parser | YamlDotNet 18.1.0 | Anchors, quoting, multiline strings, error positions; strict unknown keys come free |
| Glob matching | Own glob matcher | `Microsoft.Extensions.FileSystemGlobbing.Matcher` (ordinal, case-sensitive for config globs as `ScopeFilter` does) | Already used and tested; normalise `..` into repo-relative patterns before matching (project-relative `../Shared/**` becomes `src/Shared/**`) |
| Zip extraction safety | Naive `ExtractToDirectory` of an untrusted archive | `ZipArchive` entry loop with a whitelist, path containment check and size caps | Zip-slip and zip-bomb |
| Package integrity | Trusting TLS alone | SHA-512 pin per package in code | The pin is the only integrity control that survives a mirror or proxy |
| PE metadata detection | Name-based skip lists | `System.Reflection.PortableExecutable.PEReader.HasMetadata` | The set of native DLLs differs per pack and runtime |
| UTF-16 to UTF-8 offsets | Assuming ASCII | A prefix-sum helper over the source text (Code Examples) | Roslyn positions are UTF-16; the model uses UTF-8 byte offsets and counts a BOM |
| XML reading of project files | `XmlDocument` with defaults | `XmlReader` with `DtdProcessing.Prohibit` and a null resolver | XXE and entity expansion |

**Key insight:** the work that looks like "MSBuild evaluation" is a small, closed subset (D-06) over XML and globs; everything outside it must become a stated fallback reason rather than a guess, because a guessed compile set is the one failure that produces a confident wrong model.

## Common Pitfalls

### Pitfall 1: tree-sitter-cpp silently drops managed types
**What goes wrong:** `ref class`, `value class`, `interface class` types disappear (measured: 23 error nodes, one of three types found), so the lane would be empty while the file reads as parsed.
**Why:** the grammar has no C++/CLI productions; error recovery keeps only the native class.
**How to avoid:** normaliser plus marker (Pattern 4). **Warning signs:** a CLR file with `error_nodes` high and zero `cpp-cli` types.

### Pitfall 2: text cut from the wrong buffer
**What goes wrong:** `gcroot<System::Object^> payload` becomes `gcroot<System::Object*> payload`; the golden (`gcroot<System::Object^> payload`) and every later diff of that member differ.
**How to avoid:** parse the normalised copy, slice text from the pre-normalisation buffer; add a Rust unit test on exactly this signature.

### Pitfall 3: protocol drift with an old sidecar
**What goes wrong:** `serde` ignores unknown request keys, so a stale `vdiff-cpp-ts` ignores `clr` and returns the lossy parse as if fine. `SidecarFixture` rebuilds the binary for tests, but `VDIFF_CPP_TS` or a binary beside the app can be stale in a real run.
**How to avoid:** response `features` check whenever a `clr` file was sent; fail with the existing fixed-message style. `Vdiff.FakeSidecar` and `CppSidecarProtocolTests` keep working because the schema strings stay `v0`.

### Pitfall 4: wrong C# spans (UTF-16 versus UTF-8, BOM, line base)
**What goes wrong:** Roslyn `TextSpan` is UTF-16 and `LinePosition` is 0-based; the model wants UTF-8 byte offsets and 1-based lines (`start_line` minimum 0 in the schema but 1-based by contract, the sidecar uses `row + 1`). The sidecar counts a BOM in byte offsets (test `spans_stay_exact_after_a_byte_order_mark`: start byte 3). `SourceText.From(bytes, ...)` drops the BOM.
**How to avoid:** map positions against the raw bytes with a table built during decoding (Code Examples); never re-encode decoded text (an invalid byte decodes to U+FFFD and drifts every later offset by 2); unit-test BOM, a multi-byte comment, CRLF and a lone invalid byte. Fixtures forbid CR and BOM in the committed trees, so these must be unit tests with inline sources, not fixtures.

### Pitfall 5: accessor methods and implicit members
`GetMembers()` returns `get_`/`set_` accessors, backing fields, implicit constructors and record synthesized members. The syntax walker avoids all of them by construction; do not mix in symbol enumeration.

### Pitfall 6: native and non-reference DLLs in packs
The net48 pack contains `System.EnterpriseServices.Wrapper.dll` and `.Thunk.dll` without managed metadata; passing them to Roslyn produces CS1509 and CS0009 errors that look like unresolved symbols. Filter with `PEReader.HasMetadata` (Pattern 7).

### Pitfall 7: implicit usings, defines and nullable
Without the synthesised global usings, `List<>`, `File` and `Task` count as unresolved in every net6+ SDK project; without framework defines `#if NETFRAMEWORK` branches pick the wrong code. Synthesise per Pattern 6 and count them in a unit test.

### Pitfall 8: references that are not framework references
Package references, project references and legacy `Reference`/`HintPath` assemblies are outside D-06 and D-07, so types from them are unresolved. They are not an error: they raise the unresolved count and the share, and the SPK-03 record measures how often that tips projects over the threshold. Do not try to restore packages. Do not add project-reference compilation in this phase (open to a later improvement; D-01 only extracts touched projects, so a referenced project that is not touched is not even parsed). State this in the language `fallback_reason` text only when the project actually falls back.

### Pitfall 9: default exclusions versus the compilation
`*.Designer.cs` and generated files are R-03 exclusions, but they often hold the other half of a partial type. Removing them from the compilation leaves unresolved members and wrong binding. Recommended: keep excluded-by-default C# files that belong to a project's compile set as compilation inputs, suppress their types and members from the model output, and list only included files in a partial type's `files`. For C++ (changed-files-only, syntax-only) drop them at the scope step as CONTEXT says.

### Pitfall 10: config read at the wrong time or silently skipped
Scope is currently built in `CliApp` before export; the config exists only after the base export. Also a config present in the listing but skipped by the export must fail closed (Pattern 1). Both are easy to miss because the existing tests never have a config.

### Pitfall 11: the `--blank` validation hole (WR-06) and the unresolved-share numerator
**WR-06 (open review finding):** the `--blank` identifier check accepts a trailing line feed (.NET `$` matches before a final `\n`), so the model records a macro the sidecar never matches. The config loader must not copy that regex: use `\z` or an explicit character loop, and apply the same cap (256 names, 128 characters) to the union of file and CLI names. Fix the CLI check in the same change (one enforcement point).
**Unresolved numerator:** raw `GetDeclarationDiagnostics()` counts are not usable: with no references six types gave 24 CS0518 diagnostics. Measured on the committed fixtures with the definition "declaration-level type references (base list entries, field, property, event, indexer and method types, method, constructor, indexer and delegate parameter types) whose `GetTypeInfo` is an error type, over all such references":

| Case | Unresolved / total | Share |
|------|-------------------|-------|
| `csharp` fixture, base | 1 / 8 (`Order`) | 12.5% |
| `csharp` fixture, head | 1 / 14 (`Order`) | 7.1% |
| `cross-stack` fixture, both sides | 0 / 1 | 0% |
| `csharp` head, no references at all | 12 / 14 | 85.7% |

`unresolved_symbols` in the model is the numerator. A missing core library (CS0518 present) short-circuits to `syntax-only` with reason `core-library-missing` `[ASSUMED]`. The committed `csharp` fixture contains a genuinely unresolved `Order` and must stay `semantic`, so the default threshold has to exceed 12.5%; see Open Question 5.

### Pitfall 12: asymmetric modes between base and head
If the base project is semantic and the head project is over the threshold (or the reverse), base edges have a resolved `to` and head edges do not, and a later diff reports a `modified` edge that nobody changed. Decide the mode **per project from both sides** (run semantic on both; if either exceeds the threshold or hits a budget, re-extract both as `syntax-only`, which is cheap). The same applies to D-02 time-budget degradation.

### Pitfall 13: 999.2 needs two passes and a documented reason change
A sidecar `timeout`/`error` is only known after each side's sidecar call, so the exclusion cannot be applied while the first side is being built. Build both responses, compute the set of paths that failed on either side, then drop those paths from both models and list them in both `unmodelled` lists. `ExclusionReasons`' doc comment currently says `parse-timeout` and `parse-error` "are never side-coded" and Phase 3's plan 03-07 pinned that in a six-row `ModelDifferTests` reason theory (`.planning/phases/03-git-layer/03-07-PLAN.md:173`: "parse-timeout, parse-error, head-too-large, both-total-too-large, base-symlink, non-utf8-path"; the test file itself was not opened); extending the exclusion means side-coding them (`head-parse-timeout`, `base-parse-error`, `both-parse-error`), updating that comment and theory, and noting that `ModelDiffer` already adds its fixed `ExcludedFilesWarning` once when any reason is side-coded (`ModelDiffer.cs:88`). The warning text ("one side could not be read") reads acceptably for parse failures but the planner may want to confirm the wording. Alternative that changes less: keep the unprefixed codes and still exclude symmetrically. Recommended: side-code, for consistency with D-11 `[ASSUMED]`.

### Pitfall 14: id counting is not keyed by language
`ModelBuilder` counts repeated ids with the plain id string (`type.Kind + " " + Fqn`). With two languages in one model, a global `class Foo` in C++ and in C# would count as a repeat and get a `#path` suffix. The model identity is (language, id). Key the count by `(Language, Id)`, and keep duplicates text per language.

### Pitfall 15: time budget and run-notes plumbing
Nothing in the pipeline has a deadline today beyond sidecar limits. Roslyn work needs a `CancellationToken` (declaration diagnostics and semantic queries accept one). Proposed defaults (all `[ASSUMED]`, overridable by `VDIFF_*` environment variables like `SidecarLimits.FromEnvironment` so tests can force them): soft extraction budget 3 minutes (after it, remaining projects extract as `syntax-only` with reason `time-budget`), hard budget 10 minutes (the current project is abandoned to `syntax-only` on changed files only). Measured scale: 2,000 files / 16,000 types took 2.4 s for declaration diagnostics plus parse, so budgets matter for the evaluator and for huge Directory.Build.props fan-out, not typical projects.

### Pitfall 16: parallel plans editing the same files
U3, U4 and U5 all touch `TracerPipeline.cs`, `ModelBuilder.cs`, `ScopeFilter.cs`, `CliApp.cs` and `CliOptions.cs`. Run the shared seam first (Primary recommendation), or the three plans conflict.

## Code Examples

### Compilation and declaration-level share (prototype-verified shape; the offset helper below is not)
```csharp
// Source: prototype built and run this session against Microsoft.CodeAnalysis.CSharp 5.0.0 on net10.0
var refs = references   // managed DLLs only (PEReader.HasMetadata), ordinal-sorted for determinism
    .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
var options = new CSharpParseOptions(LanguageVersion.Latest, DocumentationMode.None, preprocessorSymbols: defines);
var trees = files.Select(f => CSharpSyntaxTree.ParseText(
    SourceText.From(f.Bytes, f.Bytes.Length, new UTF8Encoding(false), throwIfBinaryDetected: false),
    options, path: f.RepoRelativePath));                       // path is what the model's `file` reports
var compilation = CSharpCompilation.Create("project", trees, refs,
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: nullable));

// Declaration-level references only; method bodies are never bound.
foreach (var tree in compilation.SyntaxTrees)
{
    var model = compilation.GetSemanticModel(tree);
    foreach (var typeSyntax in DeclarationTypeSyntaxes(tree.GetRoot()))   // bases, field/property/event/indexer/method types, parameters
    {
        total++;
        if (model.GetTypeInfo(typeSyntax, ct).Type is null or { TypeKind: TypeKind.Error }) unresolved++;
    }
}
var share = total == 0 ? 0.0 : (double)unresolved / total;
```
```csharp
// [ASSUMED] shape, NOT run this session. Map UTF-16 positions to byte offsets against the RAW bytes, never by re-encoding decoded text:
// re-encoding turns each invalid byte (decoded to U+FFFD, 3 bytes when re-encoded, 1 in the file) into a drift of 2 for every later offset,
// and legacy single-byte files (for example Windows-1252) are realistic. Build the string yourself in one pass and record the table:
//   var sb = new StringBuilder(); var byteAt = new List<int>();            // byteAt[utf16Index] = byte offset in the raw file
//   for (int i = bomLength; i < bytes.Length; ) {
//       Rune.DecodeFromUtf8(bytes.AsSpan(i), out Rune r, out int used);   // invalid input yields U+FFFD with used >= 1
//       foreach (char c in r.ToString()) { byteAt.Add(i); sb.Append(c); } i += used; }
//   // pass sb.ToString() to SourceText.From(string); offsets are then consistent with the text Roslyn sees by construction.
// byteOffset(position) = byteAt[position] (add bomLength handling consistently with the sidecar, which counts the BOM: start byte 3).
// Lines: Roslyn LinePosition.Line is 0-based, the model is 1-based. Unit-test BOM, CRLF, a multi-byte comment and a lone invalid byte.
```

### Strict config deserialisation (same behaviour `FixtureLoader` already relies on)
```csharp
// Source: tests/Vdiff.Tests/Fixtures/FixtureLoader.cs lines 28-30 (read this session) - default deserialiser rejects unknown keys
static readonly IDeserializer Yaml = new DeserializerBuilder()
    .WithNamingConvention(UnderscoredNamingConvention.Instance)
    .Build();   // do NOT call IgnoreUnmatchedProperties()
// catch YamlException / DecoderFallbackException -> VdiffException("the config file .visualise-diffs.yml is not valid: <line/column text only>")
// read at most 64 KiB, decode with new UTF8Encoding(false, true), never echo file content in the message
```

### CLR normaliser (Rust, length-preserving, shape only)
```rust
// New file clr.rs. Runs after user macro blanking, on a copy. Returns the copy and the managed markers.
// Blank (replace with spaces): ref|value|interface before class|struct; a public|private|internal before those or before `enum class`;
// sealed|abstract after a type name; property|event before a type; then `^`->`*`, `%`->`&`.
// Record each blanked introducer as (start_byte, end_byte, Marker) so the extractor can tag the type whose specifier follows.
// Count generic<  delegate  !Name finalizer occurrences into the file's error_nodes (partial, never silent).
```

## State of the Art

| Old Approach | Current Approach | When Changed | Impact |
|--------------|------------------|--------------|--------|
| MSBuild/Workspaces to load a project | Hand-built `CSharpCompilation` from a file list and references | long-standing | This is how R-06 avoids MSBuild and VS |
| `Microsoft.Build.Locator` to find an SDK | Pinned reference packs from nuget.org | D-07 | Machine-independent output; first run needs network |
| `Pure`/`Safe` C++/CLI (`/clr:pure`, `/clr:safe`) | `/clr` and `/clr:netcore` only | removed in Visual Studio 2017 and later `[CITED: https://learn.microsoft.com/en-us/cpp/build/reference/clr-common-language-runtime-compilation]`; `/clr:netcore` from VS 2019 16.4 | Only `true` and `NetCore` matter in practice |
| Roslyn 4.x | Roslyn 5.x (5.0.0 for .NET 10, C# 14) | 2025-11 | Pin 5.0.0; later 5.x are available |

**Deprecated/outdated:** the S3 spike's original test (Ubuntu type count within 2% of a Windows baseline) is obsolete (D-09). The Phase 2 `fixture.yml` config comment "only the keys the CLI has today" becomes outdated once the loader maps to the Core config.

## Assumptions Log

| # | Claim | Section | Risk if Wrong |
|---|-------|---------|---------------|
| A1 | NuGet packages (Roslyn, ref packs, YamlDotNet) are legitimate; the seam does not cover NuGet | Package Legitimacy Audit | Supply-chain exposure; mitigated by the mandatory human-verify checkpoint and SHA-512 pins |
| A2 | Default `max_unresolved_share` of 0.25 | Pitfall 11, Open Question 5 | Too high labels weak extractions `semantic`; too low flips the committed `csharp` fixture to syntax-only |
| A3 | Syntax-derived C# signature rule (no access, no other modifiers, no attributes, no accessors) beyond the golden-pinned cases | Pattern 3 | Phase 5 diffs of modifier changes behave differently than intended |
| A4 | New reason codes: `unsupported-target-framework`, `reference-pack-unavailable`, `core-library-missing`, `time-budget`, `unsupported-sdk`, `unsupported-<what>`, `no-project` | Patterns 6, 7, Pitfall 15 | Names are free kebab-case under the schema pattern; renaming is cheap before release |
| A5 | R-03 default patterns (except the Roslyn-derived C# generated rule) | Pattern 2 | Over- or under-exclusion; mitigated by config override and run-note counts |
| A6 | `enum class` inside a CLR file is always managed | Pattern 4 | A native C++11 scoped enum could be put in the lane; a fixture should pin the behaviour |
| A7 | Reference-pack layouts for net9/net8, net47x, netstandard2.1 match the two packs actually opened | Standard Stack | Wrong whitelist folder gives `reference-pack-unavailable` for those targets |
| A8 | Evaluating the first of `TargetFrameworks` when only the plural form is present | Pattern 6 | Multi-target projects analysed against one framework |
| A9 | Time budgets 3 min soft and 10 min hard | Pitfall 15 | Too tight degrades needlessly; too loose threatens R26 |
| A10 | Side-coding sidecar parse reasons (rather than keeping them unprefixed and excluding symmetrically) | Pitfall 13 | Touches the 03-07 tests; either choice satisfies 999.2 |
| A11 | `ref struct`/`value struct` kind `struct`, `record struct` as `record` with modifier `struct`, enum members `enumerator`/`none` | Patterns 3, 4 | Needs README Grammar entries before emission; wrong choice shows in Phase 5 goldens |
| A12 | Lane marker also covers native types that hold `gcroot`/`^` members (matches the cross-stack golden) | Pattern 4 | Types missing from the lane |
| A14 | The raw-bytes offset-table approach (`Rune.DecodeFromUtf8` loop) handles invalid bytes consistently with the Rust sidecar's lossy handling | Code Examples, Pitfall 4 | Spans drift on non-UTF-8 files; the prescribed unit tests would catch it |
| A15 | `OldSyntax` is a real `CLRSupport` value and is not a candidate | Pattern 4 | A legacy-syntax project would be missed or mis-scanned |
| A13 | Reference cache location and the one-host policy are acceptable on pipeline agents | Pattern 7 | Phase 9 may need a mirror setting (Open Question 8) |

## Open Questions

1. **D-11 versus the cross-stack golden (needs an owner decision, not resolved here).**
   - What we know: D-11 says an unresolvable association target "follows the same convention as unresolved bases", and the unresolved-base convention is an edge **without `to`** (`BaseResolver.Resolve` returns null and `ModelBuilder` still emits the edge). The cross-stack golden `diff.json` has `edges: []` and zero edge counts even though `EngineEvents.payload` is `gcroot<System::Object^>` whose target `System::Object` is not modelled. The fixtures README says "a field whose type resolves to no modelled type of the same language creates no edge".
   - What's unclear: which wins. Emitting the edge makes the Phase 5 golden fail (head would add 1 association edge); not emitting contradicts the literal D-11 text.
   - Recommendation: follow the golden and README (no edge when the target is not a modelled type; `System::Object` can never be), and record that D-11's "same convention" is read as "same resolver, same of-the-same-language scope", or have the owner amend the golden. Ask before planning; D-11 is marked costly to reverse.
2. **Association edges for plain C++ and C# fields.**
   - What we know: the `extract-class` golden needs `Report -> Formatter via formatter`; README says Phases 4 and 5 implement the proposed rule; D-11 only covers `gcroot`/`^`.
   - What's unclear: whether Phase 4 emits association edges for ordinary C++ and C# fields.
   - Recommendation: build one `AssociationResolver` next to `BaseResolver`, use it for the cpp-cli members now (D-11), and decide with the planner whether C++ and C# plain fields are in this phase or Phase 5.
3. **Language-level mode when files differ.** Recommend weakest wins for the `LanguageExtraction` entry (`semantic` only if every C# file is), with `fallback_reason` the ordinally first file reason and `unresolved_symbols` the sum over semantic projects; per-file entries carry the exact mode. Emit `csharp` and `cpp-cli` entries only when at least one file of that language was considered; keep `cpp` always (current behaviour). Needs a README note.
4. **C# files with no owning project.** Recommend extracting them `syntax-only` per file with `fallback_reason` `no-project` rather than listing them as unmodelled (their types are still useful).
5. **Threshold default.** `0.25` keeps both committed fixtures `semantic` (12.5% worst case measured) and still flips a project whose references are missing (85.7% with no references); a fixture with a project that has many unresolved references pins the fallback. Confirm or choose a different value; calibrate against the SPK-03 measurement.
6. **Roslyn 5.0.0 or 5.12.0.** Both built and gave identical fixture results. 5.0.0 is recommended for stability and offline cache; 5.12.0 is acceptable if the owner prefers the newest line.
7. **Where managed enums live.** A6: confirm the rule for `enum class` in a CLR file with the owner or pin it by a fixture.
8. **Pipeline agents and nuget.org.** D18 and Phase 9 decide runners; whether agents can reach `api.nuget.org` (or need a mirror URL setting) is a Phase 9 question, but the pin table and cache design should not assume it.
9. **"R7" naming.** CONTEXT cites "the R7 risk (package cache and credentials)"; in `docs/requirements/requirements.md` the matching entry is risk number 4 (Conan credentials or cache). The substance is the same; the planner should cite the risk the way the requirements file numbers it.

## Environment Availability

| Dependency | Required By | Available | Version | Fallback |
|------------|------------|-----------|---------|----------|
| .NET SDK | build and tests | ✓ | 10.0.404 (also an 11.0.100 SDK; `global.json` pins 10.0.100, `latestFeature`) | — |
| Rust toolchain (cargo) | sidecar build and `cargo test` | ✓ | 1.97.1 | — |
| Built sidecar binary | tests, runs | ✓ | release and debug builds exist under `extractors/cpp-ts/target`; `SidecarFixture` rebuilds it | `cargo build --release --locked --manifest-path extractors/cpp-ts/Cargo.toml` |
| Network to api.nuget.org | first reference-pack restore, tests tagged Network | ✓ (queried this session) | — | Offline: `reference-pack-unavailable` fallback; hermetic tests use a fake handler |
| Local NuGet cache | restoring Roslyn 5.0.0 offline | ✓ (5.0.0 and YamlDotNet 18.1.0 present) | — | nuget.org |
| Python (broken on PATH) | scratch scripts only | ✓ via the explicit install path | 3.14 | not needed by the product |
| git | tests, export | ✓ (used by the suite) | ≥ 2.45 required by `GitObjectReader` | — |

**Missing dependencies with no fallback:** none.
**Missing dependencies with fallback:** network in CI sandboxes (hermetic tests avoid it).

## Validation Architecture

### Test Framework
| Property | Value |
|----------|-------|
| Framework | xUnit 2.9.3 (`xunit.runner.visualstudio` 3.1.4, `Microsoft.NET.Test.Sdk` 17.14.1) for .NET; Rust `cargo test` for the sidecar |
| Config file | `tests/Vdiff.Tests/Vdiff.Tests.csproj`; no separate xunit config |
| Quick run command | `dotnet test tests/Vdiff.Tests/Vdiff.Tests.csproj -c Release --filter "FullyQualifiedName~<Class>"` |
| Full suite command | `dotnet test vdiff.sln -c Release --filter "Category!=MermaidCli"` then `cargo test --locked --manifest-path extractors/cpp-ts/Cargo.toml` |

Existing traits: `Contract`, `Fixtures`, `Git`, `MermaidCli`, `PrivateFixtures`. Classes that reach the real sidecar or set process environment carry `[Collection("sidecar")]`. The Phase 2 quick run took about 56 s against a 30 s target, so per-task commands below filter by class. Owner decision: exact totals are not tracked; the full suite must run and pass.

### Phase Requirements → Test Map
| Req ID | Behavior | Test Type | Automated Command | File Exists? |
|--------|----------|-----------|-------------------|-------------|
| R-02 | Valid config parsed; unknown key and malformed YAML exit 1 with the parse error; oversize file refused | unit | `--filter "FullyQualifiedName~ConfigLoaderTests"` | ❌ Wave 0 |
| R-02 | Absent file gives defaults plus a run note; present-but-unexported (over the total limit or a symlink) exits 1; head change to the file does not change the result (D-03) | integration | `--filter "FullyQualifiedName~ConfigFromBaseTreeTests"` | ❌ Wave 0 |
| R-02 | `--blank` and `--include` union with file values, file first; WR-06 (trailing LF) rejected in both paths | unit | `--filter "FullyQualifiedName~ConfigUnionTests"` | ❌ Wave 0 |
| R-03 | Each default exclusion and its override; counters in the run note; excluded files not in `unmodelled` | unit + CLI | `--filter "FullyQualifiedName~DefaultExclusionTests"` | ❌ Wave 0 |
| R-05 | Config macros blanked, spans valid, `macros_blanked` sorted union | integration | `--filter "FullyQualifiedName~BlankingEndToEndTests"` (extend); `cargo test blank` | ✅ extend |
| R-06 | csproj subset: SDK globs, Include/Remove, legacy explicit items, Directory.Build.props stop-at-first, conditions, implicit usings, tree-root confinement | unit | `--filter "FullyQualifiedName~CsprojEvaluatorTests"` | ❌ Wave 0 |
| R-06 | Reference-pack restore: hit, miss, hash mismatch, zip-slip entry, offline, DLL metadata filter (fake handler, synthetic nupkg) | unit | `--filter "FullyQualifiedName~ReferencePackTests"` | ❌ Wave 0 |
| R-06 | `csharp` and `cross-stack` fixtures at model level: ids, keys, signatures, access, partial `files`, resolved base `to`, modes, `unresolved_symbols`; deterministic twice | integration | `--filter "FullyQualifiedName~CSharpFixtureModelTests"` | ❌ Wave 0 |
| R-06 | UTF-16 to UTF-8 offsets with BOM, CRLF, multi-byte, invalid byte | unit | `--filter "FullyQualifiedName~CSharpSpanTests"` | ❌ Wave 0 |
| R-07 | Share definition, threshold default, fallback on missing references, symmetric per-project mode, reason codes | unit + integration | `--filter "FullyQualifiedName~UnresolvedShareTests"` | ❌ Wave 0 |
| R-08 | Normaliser and marker (Rust): kinds, access defaults, signatures keep `^`, error-node accounting | unit (Rust) | `cargo test --locked --manifest-path extractors/cpp-ts/Cargo.toml clr` | ❌ Wave 0 |
| R-08 | `.vcxproj` reader and lane routing; `cross-stack` model has `cpp-cli` `EngineWrapper` and `EngineEvents`, `cpp` `Engine`; association edge per decision on Open Question 1 | unit + integration | `--filter "FullyQualifiedName~VcxprojReaderTests"`, `--filter "FullyQualifiedName~CppCliLaneTests"` | ❌ Wave 0 |
| R-09 | Per-language and per-file labels, mixed-mode rule, unmodelled lists, partial files visible via `error_nodes`; schema and presence checks still pass | integration | `--filter "FullyQualifiedName~ModelLabelTests"`, `--filter "Category=Contract"` | ❌ Wave 0 |
| R-09 / 999.2 | A parse timeout or error on one side removes the path from both models; side-coded reasons; `ModelDiffer` warning once | unit + integration | `--filter "FullyQualifiedName~OneSidedSidecarFailureTests"`, `--filter "FullyQualifiedName~ModelDifferTests"` | ❌ Wave 0 / ✅ update |
| R-09 | Language-keyed duplicate ids | unit | `--filter "FullyQualifiedName~ModelBuilderTests"` | ✅ extend |
| SPK-03 | Record exists, generic text only (D15 guard) | repo guard | `--filter "FullyQualifiedName~RepoHygieneTests"` | ✅ extend if it lists docs |
| ACC (carry) | Ratchet unchanged: all `diff`/`summary` goldens stay pending and the harness passes | integration | `--filter "Category=Fixtures"` | ✅ |

### Sampling Rate
- **Per task commit:** the filtered class commands above plus `cargo test --locked --manifest-path extractors/cpp-ts/Cargo.toml` when Rust changed.
- **Per wave merge:** `dotnet test vdiff.sln -c Release --filter "Category!=MermaidCli"` and the full `cargo test`.
- **Phase gate:** full suite green; a private-fixture run for criterion 1 and the SPK-03 measurement recorded privately, not in this repository.

### Wave 0 Gaps
- [ ] New test classes listed above (Config/, Extraction/CSharp/, Extraction/ for scanner and lane) and a `Trait("Category","Extractors")` (and `Network` for the one test that really downloads, opt-in by environment variable) so quick filters stay small.
- [ ] Harness change: `FixtureHarness.BuildSyntheticRepo` writes the fixture's config as `.visualise-diffs.yml` into both trees (synthetic only); `FixtureSettings` maps to the Core config type; `fixture.yml` loader keeps strict keys and gains the new ones; `PrivateFixtures.RunShape` keeps passing `include`/`blank` as flags.
- [ ] Rust tests for the normaliser, the marker and the signature-from-original rule; `Vdiff.FakeSidecar` unchanged (schema strings stay `v0`).
- [ ] Hermetic reference sources for tests: the running runtime's managed assemblies for semantic tests, and a tiny generated nupkg served by a fake `HttpMessageHandler` for the restore tests.
- [ ] Model-level assertions per fixture (`csharp`, `cross-stack`, `small-cpp`) while diff goldens stay pending.
- [ ] A README Grammar update (C# signature rule, new kinds, label rules) in the same commit as the first extractor that emits them.

## Security Domain

`security_enforcement` is enabled in `.planning/config.json` (`security_asvs_level` 1, `security_block_on` high).

### Applicable ASVS Categories

| ASVS Category | Applies | Standard Control |
|---------------|---------|-----------------|
| V2 Authentication | no (no credentials are used; the reference-pack client sends none) | none; explicitly do not read `nuget.config` or credential providers |
| V3 Session Management | no | — |
| V4 Access Control | yes (file system confinement) | every path from a config glob, csproj item or vcxproj item is normalised and confined to the exported tree; Directory.Build.props walk stops at the tree root |
| V5 Input Validation | yes | strict YAML into typed POCO with a size cap; `XmlReader` with DTD prohibited for csproj, vcxproj, props; caps on glob, macro, project and file counts; identifier rule with `\z`; the same bounds as the CLI (`MaxBlankNames`, `MaxGlobLength`) |
| V6 Cryptography | yes (integrity only) | SHA-512 pin per reference pack using the framework hash APIs; never hand-roll |
| V10 Malicious Code | yes | pinned hashes; whitelist extraction of DLL folders only; no execution of anything from a pack (no MSBuild imports, no scripts) |
| V12 Files and Resources | yes | zip-slip containment, entry-count and total-size caps, atomic cache publish |
| V13 API / outbound | yes | one fixed HTTPS host, timeouts, response size cap, redirects limited, no URL built from repository content |

### Known Threat Patterns for this stack

| Pattern | STRIDE | Standard Mitigation |
|---------|--------|---------------------|
| Hostile PR rewrites `.visualise-diffs.yml` to exclude its own files | Tampering | Config read from the base commit's tree (D-03); test where head edits the file |
| YAML alias or tag abuse, oversize file | Denial of service | 64 KiB cap, typed deserialisation (no arbitrary type instantiation), reject on error |
| XXE or entity expansion in project files | Information disclosure / DoS | `XmlReaderSettings { DtdProcessing = Prohibit, XmlResolver = null }`, size cap |
| `Compile Include="..\..\..\outside"` or a Directory.Build.props above the tree | Information disclosure | normalise and confine to the exported tree; stop the walk at the tree root |
| Tampered or substituted reference pack | Tampering | SHA-512 pin; mismatch aborts without touching the cache |
| Zip-slip or zip bomb in a nupkg | Tampering / DoS | entry whitelist, containment check, caps |
| Credential leakage through a package client | Information disclosure | no NuGet client; no auth headers; fixed host |
| Roslyn or sidecar runaway on hostile source | DoS | cancellation tokens and budgets (Roslyn); existing `BoundedProcess` limits and per-file parse budget (sidecar) |
| Error text echoing file content | Information disclosure | fixed messages; YAML error positions only; never quote config or source text |

## Sources

### Primary (HIGH confidence, read or measured this session)
- Repository code read in full or in the relevant parts: `TracerPipeline.cs`, `ModelBuilder.cs`, `ModelTypes.cs`, `ScopeFilter.cs`, `CppSidecar.cs`, `Exclusions.cs`, `ExclusionReasons.cs`, `CliApp.cs`, `CliOptions.cs`, `BaseResolver.cs`, `RunMeta.cs`, `ModelDiffer.cs` (lines 36-95), `TreeExporter.cs` (tiers), sidecar `extract.rs`, `blank.rs`, `main.rs`, `protocol.rs`, `Cargo.toml`, `FixtureHarness.cs`, `FixtureLoader.cs`, `FixtureConfig.cs`, `SidecarFixture.cs`, `Vdiff.FakeSidecar/Program.cs`, `Vdiff.Core.csproj`, `Vdiff.Tests.csproj`, `docs/schema/vdiff-model-v1.schema.json`, `vdiff-run-meta-v1.schema.json`, `docs/schema/README.md` (Identity, edge resolution, partial types), `tests/fixtures/README.md`, the five fixtures' sources and the `csharp` and `cross-stack` golden `diff.json` files, ROADMAP Phase 4, REQUIREMENTS, STATE, `docs/requirements/requirements.md` (R2-R9, D11, D14, D18, risks), the MVP plan units U3-U5 and spike S3.
- Installed .NET SDK targets files: `Microsoft.NET.Sdk.DefaultItems.props` and `.targets` (default Compile glob and `DefaultItemExcludes`).
- Prototypes built and run this session (scratch, outside the repository): Roslyn 5.0.0 and 5.12.0 on net10.0 against real reference assemblies; the release sidecar on raw and normalised C++/CLI headers; two reference-pack nupkgs downloaded and inspected.
- nuget.org flat-container, registration and search APIs (versions, owners, downloads, publish dates, nuspec dependencies and target-framework groups).

### Secondary (MEDIUM confidence, official documentation fetched)
- https://learn.microsoft.com/en-us/dotnet/core/project-sdk/overview - default Compile glob, implicit usings per SDK, ImplicitUsings behaviour.
- https://learn.microsoft.com/en-us/dotnet/core/project-sdk/msbuild-props - `DefaultItemExcludes`, `EnableDefaultItems`, `EnableDefaultCompileItems`, `TargetFramework` versus `TargetFrameworks`.
- https://learn.microsoft.com/en-us/visualstudio/msbuild/customize-by-directory - Directory.Build.props search and import order.
- https://devblogs.microsoft.com/cppblog/porting-a-c-cli-project-to-net-core/ and https://learn.microsoft.com/en-us/cpp/build/reference/clr-common-language-runtime-compilation (both fetched) - `CLRSupport` `true`/`NetCore` per configuration group; `/clr:pure` and `/clr:safe` removed in VS 2017+.
- https://source.dot.net/Microsoft.CodeAnalysis/SourceGeneration/GeneratedCodeUtilities.cs.html (fetched) - Roslyn generated-code file-name and header heuristics. The `gsd-tools classify-confidence` seam rates `webfetch` and `websearch` providers LOW regardless of `--verified`; these are official pages and are tagged `[CITED]` accordingly.

### Tertiary (LOW confidence)
- Search excerpts about `OldSyntax` and community generated-file lists; marked `[ASSUMED]` in the text.

## Metadata

**Confidence breakdown:**
- Standard stack: MEDIUM-HIGH - Roslyn and the packs were run for real; legitimacy is unrated by the seam.
- Architecture: HIGH for the seams and the sidecar findings (read and measured); MEDIUM for the C# evaluator subset (facts read, implementation untested).
- Pitfalls: HIGH where measured or read (1, 2, 4, 5, 6, 11, 13, 14); MEDIUM for 8, 9, 12, 15.
- Not researched: Windows desktop and ASP.NET shared frameworks; real-world `.csproj` variety on the private clone (that is SPK-03's job); Mermaid and rendering (later phases).

**Research date:** 2026-12-08
**Valid until:** 2027-01-07 (30 days; Roslyn and pack versions move monthly, the code seams move with each phase)
