# Phase 4: Extractors - Context

**Gathered:** 2026-12-08
**Status:** Ready for planning

<domain>
## Phase Boundary

Phase 4 turns the C++-only tracer into a multi-language extractor stage. Every in-scope language is extracted into `vdiff-model/v1` for both commits, and each language and file states how it was extracted. There are three plan units, which can run as one parallel wave:

- **U3 C++:** reads `.visualise-diffs.yml` (R-02), applies the default exclusions (R-03), and does config-driven, length-preserving macro blanking (R-05). It builds on the Phase 1 Rust tree-sitter sidecar (ADR-001).
- **U4 C#:** builds the file list from `.csproj`, extracts semantically with Roslyn against reference assemblies with no MSBuild or Visual Studio (R-06), and falls back to syntax-only with a reason (R-07). It opens with the SPK-03 record.
- **U5 C++/CLI:** a scanner places managed-wrapper types in the `cpp-cli` lane (R-08).
- **All three (R-09):** a mode label (`semantic`, `syntax-only` or `scanner`) per language and per file, a reason for every fallback, a list of unmodelled files, and partial extraction never presented as complete.

These are not Phase 4: diff states, renames, `body-changed` and package-pin nodes (Phase 5), and 1-hop neighbours (Phase 6). The fixture `diff` goldens stay pending until Phase 5.

**O4 is decided (owner, 2026-12-08):** "Can run on this machine". The C# first pass runs locally on this Windows laptop against the local clone. The Ubuntu-versus-Windows pipeline runner question (D18) stays deferred to Phase 9. ROADMAP Phase 4 criterion 2, the SPK-03 lines in REQUIREMENTS.md and STATE.md, and O4 in PROJECT.md still say "on hold pending O4". The plan lifts those holds as its first doc task.

</domain>

<decisions>
## Implementation Decisions

Numbering: D-01 and onward are Phase 4 decisions. Project decisions keep their own names (D9, D11, D14, D18) from `docs/requirements/requirements.md`.

### Extraction scope
- **D-01:** Each commit extracts the changed files, plus every file of each C# project that the change touches. Roslyn semantics and partial types need the whole project. C++ stays changed-files-only. The Phase 6 neighbours may widen this later. — **Reversibility:** reversible
- **D-02:** Over the time budget (P90 5 min, hard limit 20 min, R26), vdiff degrades rather than fails. It narrows scope (C# project to changed files, or semantic to syntax-only), records the fallback with a reason in the model (R-09 labels) and the run notes, and still publishes. This follows R27 (never block a PR) and R-09 (never present partial as complete).

### Config file (.visualise-diffs.yml)
- **D-03:** The config is read from the **base (target-branch) commit's tree**, so a PR cannot change how its own diff is drawn, for example by excluding its own files. A config change takes effect after merge. For offline runs, use the tree of `--base`. — **Reversibility:** costly — the fixtures, the Phase 9 template reference and private runs all rely on where the file comes from.
- **D-04:** A missing file means the built-in defaults run: the default exclusions apply and no macros are blanked, and the run notes say so. A malformed file or an unknown key exits 1 with the parse error. A typo must not silently change the output. Exit 1 is the R27 "tool failure" code and does not block the PR.
- **D-05:** The existing `--blank` and `--include` CLI flags **add to** the file's lists (union, file values first). Current tests and offline tracing keep working.

### C# depth and fallback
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

### C++/CLI lane
- **D-10:** Lane rule: a file is a C++/CLI candidate when its `.vcxproj` sets CLR support. Within such a file, only types that use managed constructs (`ref class`/`ref struct`, `value class`/`value struct`, `interface class`, `enum class` in a managed context, `gcroot<>` members, `^` handles) go to the `cpp-cli` lane (D-17 of the Phase 2 contract). Native types in the same file stay `cpp`. Config globs in `.visualise-diffs.yml` can override the lane per path.
- **D-11:** `gcroot<T>` and `T^` members stay members, with their type text, **and** emit an `association` edge to the referenced managed type. This is the first emitter of `EdgeKinds.Association`. **Amended 2026-12-08 after research (owner: "Follow the golden"):** an association edge is emitted only when the target resolves to a modelled type, using the base-edge resolution rules. An unresolved target, for example `System::Object`, produces **no edge**. This matches the committed `cross-stack` golden (zero edges) and `tests/fixtures/README.md`. — **Reversibility:** costly — Phase 5 diffs and Phase 6/7 rendering will consume association edges.
- **D-13:** (owner, 2026-12-08) Association edges for **plain fields in all languages** (C++, C#, C++/CLI) are emitted in Phase 4 under one rule: a field whose type resolves to a modelled type gets an `association` edge, and an unresolved type gets none. The `extract-class` golden's plain C++ field edge is in scope here, not Phase 5.
- **D-12:** The scanner **reuses the Rust tree-sitter sidecar** and adds a token check for managed constructs. tree-sitter-cpp does not know C++/CLI syntax, so error nodes are expected there and must not flag the file as failed. Research measured that raw tree-sitter loses every `ref class`. A length-preserving normaliser before parsing is therefore part of this decision, with signatures cut from the original bytes (see 04-RESEARCH.md). There is one parser and one bounded process. The mode label for this lane is `scanner`.

### Claude's Discretion
The owner did not pick these topics, so Claude decides them. The planner may refine them.
- **Extractor code shape:** widen rather than add parallel code (standing rule). Introduce one extractor seam that `TracerPipeline` iterates. Generalise `ScopeFilter` and `ModelBuilder` to all languages, and keep `ExtractorRun` in `RunMeta` as the per-extractor record. Roslyn runs in-process (D14) with its own time and size bounds; the C++ and C++/CLI paths keep `BoundedProcess`.
- **Config reader:** YamlDotNet moves from tests-only into `Vdiff.Core`, at the version the tests already pin. The `fixture.yml` loader's `config` section maps onto the same reader, so fixtures and real runs parse one schema. The new keys are added to `docs/schema/README.md` Grammar if they touch the model contract.
- **Default exclusions (R-03):** applied at the scope step, after export and before extraction. They are overridable from the config. Excluded files are not listed as `unmodelled`, because that list is for files vdiff tried and could not model. They are counted in the run notes instead.
- **Testing while diff goldens stay pending:** add model-level checks per fixture (`csharp`, `cross-stack`, `small-cpp`) that assert the extracted types, modes and labels. Keep the ratchet's `diff` goldens pending until Phase 5. The criterion 1 ≥95% member-accuracy check runs through the private-fixture recipe and is recorded privately.
- **Backlog 999.2 is folded in:** sidecar `parse-timeout` and `parse-error` entries are one-sided today (`ModelBuilder.cs:34-39`), so a type in such a file can read as added or removed. This phase widens `ModelBuilder` and owns R-09 ("never present partial as complete"), so it extends the D-11 (Phase 3) one-side exclusion to sidecar failures.

### Folded Todos
- **999.2 (Phase 03 UAT test 4):** one-sided sidecar failures. Folded, as described above. Close the backlog entry when the plan that fixes it lands.

</decisions>

<canonical_refs>
## Canonical References

**Downstream agents MUST read these before planning or implementing.**

### Scope and requirements
- `.planning/ROADMAP.md` § "Phase 4: Extractors": goal, the plan units U3, U4 and U5, success criteria 1 to 5. Criterion 2 still says "ON HOLD pending O4"; O4 is decided, see `<domain>`.
- `.planning/REQUIREMENTS.md`: R-02, R-03, R-05, R-06, R-07, R-08, R-09, SPK-03.
- `docs/requirements/requirements.md`: full requirement wording (R2 to R9), project decisions D9, D11, D13, D14, D15 and D18, and risk R7 (package cache and credentials).
- `docs/plans/2026-11-16-001-feat-mvp-diff-class-diagram-plan.md`: units U3, U4 and U5, and the original S3 spike text, now superseded by D-09.
- `.planning/PROJECT.md`: constraints, and open question O4 (decided 2026-12-08, text not yet updated).

### C++ extraction
- `docs/decisions/ADR-001-cpp-tree-sitter-packaging.md`: the Rust sidecar with pinned tree-sitter versions, byte-offset spans, a bounded subprocess per commit, and error-node counts in the model.
- `.planning/phases/01-offline-tracer/01-CONTEXT.md`: what the tracer delivers (blanking via `--blank`, depth cap, per-file status) and its known gaps.

### Model contract (frozen)
- `docs/schema/vdiff-model-v1.schema.json`: the frozen schema with SHA-256 pins. It already has per-language `mode`, `fallback_reason` and `unresolved_symbols`, per-file `mode`, `unmodelled`, the `cpp-cli` language and the `association` edge kind.
- `docs/schema/README.md` § Identity / Grammar: id and key grammars per language (D-22), and base-edge resolution (D-16). Any change outside the frozen contract needs a Grammar entry in the same commit.

### Git layer
- `.planning/phases/03-git-layer/03-CONTEXT.md`: raw-byte tree export (D-01, D-04), the one-side exclusion with side-coded reasons (D-11), never fetching (D-09), and the export tiers. Project files are tier 1.

### Fixtures and private checks
- `docs/how-to/private-fixtures.md`: the recipe for the criterion 1 private-sample check (≥95% members correct), recorded privately.
- `tests/fixtures/README.md`, `tests/fixtures/cross-stack/fixture.yml`: the Phase 4 config keys the fixtures expect, the C++/CLI lane selection and the package-pin rule. The package-pin rule is Phase 5.

</canonical_refs>

<code_context>
## Existing Code Insights

### Reusable Assets
- `src/Vdiff.Core/Pipeline/TracerPipeline.cs` (`Run`): the integration point. Today it does export, list changes, scope filter, exclusions, `CppSidecar.Extract`, `ModelBuilder.Build`, `Canonical`, then `ModelDiffer`.
- `src/Vdiff.Core/Extraction/CppSidecar.cs` (`SidecarCommand`, `SidecarLimits` with environment overrides, `Locate` via `VDIFF_CPP_TS`) and `src/Vdiff.Core/Process/BoundedProcess.cs`: the bounded-subprocess pattern, to be reused for the C++/CLI scan.
- `src/Vdiff.Core/Model/ModelTypes.cs`: `Languages`, `Modes`, `LanguageExtraction`, `ModelFileEntry`, `UnmodelledEntry`, `TypeModel`, `EdgeModel` and `EdgeKinds.Association`. These already cover R-09 and D-11.
- `src/Vdiff.Core/Model/BaseResolver.cs`: the base-edge resolution rule, the reference for association-edge targets.
- `src/Vdiff.Core/Model/ExclusionReasons.cs`: the side-coded exclusion reasons, to extend for 999.2.
- `tests/Vdiff.Tests/Fixtures/` (`FixtureConfig`, `FixtureLoader`, `FixtureHarness`, `Ratchet`, `PrivateFixtures`): the fixture harness. Its strict loader accepts only `config.include` and `config.blank` today.

### Established Patterns
- Hardcoded to C++, to be widened: `Scope/ScopeFilter.cs` (C++ extensions plus `--include` only), and `Model/ModelBuilder.cs` (fixed `Languages.Cpp` and `syntax-only`, base edges only).
- `RunMeta` already holds an `ExtractorRun` list (name plus `ToolVersion`s), so it supports several extractors.
- Fixture goldens move through the ratchet from pending to due. `diff` and `summary` goldens are due in Phase 5 and 7.
- Every commit runs the public-diff guard: synthetic fixtures only, with no target names or figures (D15).
- New third-party packages get a legitimacy check and version pin before use.

### Integration Points
- CLI: `src/Vdiff.Core/Cli/CliOptions.cs` (`--repo --base --head --pr --out --blank --include --keep-trees`) and `src/Vdiff.Core/Cli/CliApp.cs`. The config reader is wired here and in the pipeline. D-03 needs the config read from the exported base tree.
- Packages: `Vdiff.Core` references only `Microsoft.Extensions.FileSystemGlobbing`. Roslyn (`Microsoft.CodeAnalysis.CSharp`), YamlDotNet and the reference-pack restore are new to it.
- Fixtures: `tests/fixtures/csharp` (csproj, a `Foo` / `Foo<T>` pair, a nested type) and `tests/fixtures/cross-stack` (a native header, a C++/CLI `ref class` header, a `gcroot<>` member, a `.vcxproj` with CLR support, a C# project, `Directory.Packages.props`).

</code_context>

<specifics>
## Specific Ideas

- The owner wants the C# first pass to run on this laptop against the local clone. That is the SPK-03 measurement context (D-09).
- Exact test totals are not tracked. The owner requires only that the full suite runs and passes (2026-12-08).

</specifics>

<deferred>
## Deferred Ideas

- The Ubuntu-versus-Windows runner for C# extraction (D18): Phase 9 trial.
- Backlog 999.3 (`TreeExporter` IOException becomes a skip): a later hardening pass, not Phase 4.
- The package-pin rule config key (in `cross-stack/fixture.yml`): Phase 5 (R-15).
- Whole-repo extraction, and C++ beyond changed files: revisit with the Phase 6 neighbours, if they need it.

</deferred>

---

*Phase: 04-extractors*
*Context gathered: 2026-12-08*
