# Phase 5: Differ - Context

**Gathered:** 2026-12-15
**Status:** Ready for planning

<domain>
## Phase Boundary

Phase 5 (R-13 to R-15, U6) turns the base and head models and Git change facts into the
canonical structural `diff.json`: type, member, and edge states, rename evidence,
body-only changes, and dependency-pin changes. All five synthetic diff goldens are due
in this phase. Neighbour selection, renderer and PR-thread behavior stay in later phases.

</domain>

<decisions>
## Implementation Decisions

### Package-pin rules

- **D-01:** Support NuGet `Directory.Packages.props`, `PackageReference` with `Version`
  in `.csproj`, and `packages.config`, plus Conan requirements in `conanfile.py` and
  `conanfile.txt`. Match requirement string literals in `requires` assignments and
  `self.requires(...)` calls in Python, and `[requires]` entries in the text manifest.
  Pattern-match only; never execute manifests and do not read `conan.lock`.
- **D-02:** A package rule is a named `kind` plus a `path` glob in `.visualise-diffs.yml`,
  read from the base tree. An unknown kind exits 1. No configured rules means no package
  nodes. Use `fixture.yml` to supply the cross-stack fixture's rules.
- **D-03:** Emit updated, added, and removed package records. For Conan, compare and
  display the text after `name/`, excluding `#revision`; a changed channel or range is an
  update. A revision-only change is not an update.
- **D-04:** Prove Conan support with a synthetic conanfile in `cross-stack` and a second
  package entry in its reviewed diff golden, alongside the existing NuGet case.

### Rename scoring

- **D-05:** Type-rename overrides live only in the base commit's `.visualise-diffs.yml`,
  not CLI flags. The default milli-weights remain `500/200/200/100` for member-name
  Jaccard, same file or Git rename pair, same namespace, and same base set; the default
  threshold stays `600`. Keep R-14's same-language, same-kind, mutual unique best match
  and tie rejection, distinct from Git's fixed file-rename threshold. The rename fixture
  pins the default profile.
- **D-06:** The threshold can be set independently as an integer in `0..1000`. A weight
  override must specify all four weights as non-negative integers totaling `1000`.
  Invalid settings exit 1; do not normalize them or fall back to defaults.
- **D-07:** Update the `RenameScore` prose in the v1 diff schema and schema README to
  distinguish the default profile from configured values. Re-pin the LF-normalized
  SHA-256 in `SchemaFreezeTests` for this wording change only. JSON fields, types, and
  validation constraints do not change; `score_milli` reports the score under the
  effective profile.

### Body-only changes

- **D-08:** A member with hunk overlap but no higher-priority signature, type, visibility,
  modifier, or identity change is `body-changed`. Its parent type is `modified` if it is
  otherwise unchanged. This follows Phase 2 D-20 and the frozen diff's rule that a
  listed member in any state counts; it does not add type-level attribute comparisons.
- **D-09:** Comment-only overlap counts; whitespace-only edits stay ignored. Compare
  changed old lines with the member's base-side file and span and changed new lines
  with its head-side file and span. Either side can trigger the state; a zero-count
  side has no changed lines. This covers pure insertions and deletions.
- **D-10:** Carry the actual declaring file and span for each C# partial member internally.
  Do not guess its location from the parent type's primary file or change model JSON.

### Carried defects

- **D-11:** Fix W3 / WR-02 in the C# model producer before diffing edges. Every resolved
  `to` must identify a type in that model, including where IDs have file suffixes. If no
  unique modelled target can be resolved, keep the written `to_name` and omit `to` as for
  any unresolved base. Do not repair only the emitted diff.
- **D-12:** Fix W4 in Phase 5: emit C++ constructors as `constructor`, not `method`.
  Preserve the existing member-key contract.
- **D-13:** Close the `DiffPresence` gap called out in `STATE.md`. Require `base_file` and
  `head_file` on their existing sides and forbid them on absent sides. An added type has
  only `head_file`, a removed type only `base_file`, and a modified or renamed type both.
  Enforce this in contract checks without changing the JSON Schema constraints.

### The agent's Discretion

- Choose how to carry member locations and effective rename settings internally, how
  to resolve disambiguated C# targets with available evidence, and where to add focused
  regression cases. Keep public formats and identity rules intact except as explicitly
  decided above.

</decisions>

<canonical_refs>
## Canonical References

**Downstream agents MUST read these before planning or implementing.**

### Scope and prior decisions

- `.planning/ROADMAP.md` - Phase 5 goal and success criteria.
- `.planning/REQUIREMENTS.md` - R-13 to R-15 traceability and fixture requirements.
- `docs/requirements/requirements.md` - R2, R13 to R15, and D12.
- `docs/plans/2026-11-16-001-feat-mvp-diff-class-diagram-plan.md` - U6.
- `.planning/phases/02-model-contract-and-fixture-harness/02-CONTEXT.md` - D-02,
  D-16, D-20, D-21, and D-23: frozen contract and type, member, and edge identity.
- `.planning/phases/03-git-layer/03-CONTEXT.md` - D-18, D-19, and D-21: internal Git
  facts, file-rename threshold, and two-sided hunks.
- `.planning/phases/04-extractors/04-CONTEXT.md` - D-03 and D-04: base-tree config
  and invalid-config behavior.

### Contracts and acceptance

- `docs/schema/vdiff-diff-v1.schema.json` - `RenameScore`, `MemberDiff`, `EdgeDiff`, and
  `PackageDiff`.
- `docs/schema/README.md` - rename score, type file-presence rules, and edge identity.
- `tests/Vdiff.Tests/Contract/SchemaFreezeTests.cs` - schema hash pins.
- `tests/Vdiff.Tests/Contract/DiffPresence.cs` - type file-presence and score checks.
- `tests/fixtures/README.md` - fixture config, golden review, and package label rules.
- `tests/fixtures/rename/expected/diff.json` - default type-rename evidence.
- `tests/fixtures/small-cpp/expected/diff.json` - existing `body-changed` case.

### Integration and carried defects

- `.planning/STATE.md` - Phase 5 scope and file-presence gap.
- `.planning/phases/04-extractors/04-VERIFICATION.md` - W3 and W4.
- `.planning/phases/04-extractors/04-REVIEW.md` - WR-02 and producer failure mode.
- `src/Vdiff.Core/Model/ModelBuilder.cs` - C# base-edge construction.
- `src/Vdiff.Core/Model/ModelTypes.cs` - member spans and partial type files.
- `src/Vdiff.Core/Git/ChangeSet.cs` - rename pairs and per-side hunk ranges.

</canonical_refs>

<code_context>
## Existing Code Insights

### Reusable Assets

- `src/Vdiff.Core/Diff/ModelDiffer.cs` already compares modelled types and members,
  preserves unmodelled warnings, and canonicalizes its return value. Rename and
  body-changed counts are currently zero; edge and package output is empty.
- `src/Vdiff.Core/Git/ChangeSet.cs` already exposes Git rename pairs and whitespace-blind
  hunks via `HunksFor(ChangeEntry)`. Use side-specific paths and spans, not patch headers.
- `src/Vdiff.Core/Config/ConfigLoader.cs` already rejects unknown config keys. Extend
  `.visualise-diffs.yml` and fixture config through the existing parsing and error path.

### Established Patterns

- Compare exact synthetic goldens against canonical output. Do not regenerate them from
  incidental implementation output. The rename fixture expects Circle to Disc at `750`;
  the small-C++ fixture expects `width() const` as `body-changed`.
- An edge uses `(kind, from, to_name, via)` for identity, with `to` tracked separately.
  Map renamed endpoints to head IDs before comparison, per Phase 2 D-23.

### Integration Points

- `src/Vdiff.Core/Pipeline/TracerPipeline.cs` currently calls `ModelDiffer.Diff` with
  just the base and head models. Pass in the relevant Git facts, configuration, and
  member locations without exposing them as new model fields.
- `tests/Vdiff.Tests/Contract/DiffPresence.cs` currently recomputes `score_milli` with
  default weights. Plan validation of override runs with the matching effective profile
  and retain independent default-profile coverage.

</code_context>

<specifics>
## Specific Ideas

- Example rule: `packages: [{kind: nuget-central, path: '**/Directory.Packages.props'}]`.
- The cross-stack fixture's existing NuGet pin stays, with the synthetic Conan pin
  added as the second package change.

</specifics>

<deferred>
## Deferred Ideas

None - discussion stayed within phase scope.

</deferred>

---

*Phase: 05-Differ*
*Context gathered: 2026-12-15*
