# Phase 05: Differ - Research

**Researched:** 2026-12-16

**Domain:** Offline structural diff, extractor provenance, and dependency-pin comparison

**Confidence:** HIGH for the baseline, contract, and fixture discrepancies; proposed implementation choices still need the acceptance tests below.

<user_constraints>

## User Constraints (from CONTEXT.md)

### Locked Decisions

[VERIFIED: .planning/phases/05-differ/05-CONTEXT.md:17-82,169-171] Approved discussion, reproduced verbatim:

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

### Deferred Ideas (OUT OF SCOPE)

None - discussion stayed within phase scope.

</user_constraints>

## Summary

Phase 4 supplies two models and two-sided Git facts. The current pipeline calls `ModelDiffer.Diff(baseModel, headModel)`; the differ implements exact type/key member comparison and warnings, but creates `new EdgeCounts(0, 0, 0, 0, 0)` and `new DiffFile(DiffFile.SchemaName, summary, warnings, [], changed, [])`. The phase is an extension of this path, not a new output format. Activate one traced capability at a time through the real pipeline. [VERIFIED: src/Vdiff.Core/Pipeline/TracerPipeline.cs:177-201; src/Vdiff.Core/Diff/ModelDiffer.cs:44-91]

Two goldens predate required member rename matching, and the rename golden relies on a C++ base that today's extraction never reads. Baseline probes in a temporary archive of the dispatched revision ran the real CLI and proved all five diff byte comparisons unequal; the harness still passed with five `diff | RED` rows. The C++ coverage contradiction can be fixed in the synthetic history without widening extractor scope: a comment outside member spans in the base-class header made both models resolve the target while preserving the original Git rename pair. [VERIFIED: offline baseline CLI/model and fixture-report probes, detailed under Golden Review and Validation Architecture; tests/Vdiff.Tests/Fixtures/Ratchet.cs:18-56]

**Primary recommendation:** Trace the body-only diff first; then trace rename detection and W3-correct edge comparison, and trace package-only changes independently. Finish with one reviewed, byte-exact five-diff gate. Implement the package **record** in this phase; consume it as the label-bearing package node in the later renderer work, without changing summary goldens to make this phase pass. [VERIFIED: .planning/phases/05-differ/05-CONTEXT.md:7-12,21-33; .planning/ROADMAP.md:248-275; tests/fixtures/README.md:228-232]

## Architectural Responsibility Map

| Capability | Primary Tier | Secondary Tier | Rationale |
|---|---|---|---|
| Resolve inputs and effective config | CLI backend pipeline | Local Git storage / export | Use the existing listing, changes, and base-tree loader path; no head config or new CLI precedence. [VERIFIED: src/Vdiff.Core/Pipeline/TracerPipeline.cs:74-105; src/Vdiff.Core/Config/ConfigLoader.cs:27-32,53-72] |
| Produce declaration locations and valid endpoints | Extractor/model-builder backend | In-memory side artifacts | The producer has declaration and symbol evidence; the public models do not have a member file. [VERIFIED: src/Vdiff.Core/Extraction/CSharp/CSharpSyntaxModel.cs:36-49,101-150; src/Vdiff.Core/Model/ModelTypes.cs:32-65; src/Vdiff.Core/Model/ModelBuilder.cs:50-105] |
| Match types, members, and edges | Pure differ backend | Git facts and producer metadata | Match first, classify second, canonicalize once at the output boundary; don't read files in the differ. [VERIFIED: src/Vdiff.Core/Diff/ModelDiffer.cs:44-91,97-157; src/Vdiff.Core/Model/Canonical.cs:15-49] |
| Read and compare package pins | Backend manifest reader | Local exported regular files | Use configured manifest globs independently of source extension filtering; feed neutral pin comparisons into the existing diff. [VERIFIED: .planning/phases/05-differ/05-CONTEXT.md:21-33; src/Vdiff.Core/Git/TreeExporter.cs:30-50,342-368; src/Vdiff.Core/Scope/ScopeFilter.cs:73-87] |
| Validate and write canonical bytes | Backend contract/writer and test harness | Local output storage | Existing canonical serializer owns bytes and fixed filenames. The harness compares bytes, not just status flags. [VERIFIED: src/Vdiff.Core/Output/OutputWriter.cs:13-64,82-96; tests/Vdiff.Tests/Fixtures/FixtureHarness.cs:139-172] |

<phase_requirements>

## Phase Requirements

IDs and descriptions below are quoted from the requirements traceability source. [VERIFIED: .planning/REQUIREMENTS.md:47-51]

| ID | Description | Research Support |
|---|---|---|
| R-13 | Tag types, members and edges `added`/`removed`/`modified`/`renamed`/`unchanged`, plus member `body-changed` | State precedence and side presence; exact old/new span overlap; W3 producer and edge state matrix; D-12 constructor kind check. |
| R-14 | Rename matching by the weighted score (≥0.6, mutual unique best, same language and kind); member renames on identical signature; thresholds configurable, pinned by the rename fixture | Default and configured evidence; unmatched pools and mutual tie rejection; rename-aware endpoint matching; reviewed rename, small C++, and C# golden contracts. |
| R-15 | Changed package pin detected by a configured rule and emitted as a `package updated: name old → new` node | D-01–D-04 parser and base-rule evidence; existing `PackageDiff` supplies the renderer's label inputs. |

</phase_requirements>

## Project Constraints

- Use the GSD workflow, the C#/.NET CLI, in-process Roslyn, and syntax-only tree-sitter C++. Do not build a new C++ parser. Keep tool failure advisory; no target data in external renderers or ADO without approval. No applicable project skill or root/project Copilot instruction file was found in the worktree inspection; `.claude/CLAUDE.md` supplies these constraints. [VERIFIED: .claude/CLAUDE.md:5-27,49-68; worktree instruction-file and skills check]
- The active scope is Phase 5, `current_phase: 5`, `status: planning`. Keep the prior extraction modes, no public model/diff fields, and no Phase 6/7 selection or rendering work. Preserve `"verifier": true`, `"nyquist_validation": true`, and `"security_enforcement": true` in `workflow`. [VERIFIED: .planning/STATE.md:1-9,24-29; .planning/config.json:21-25,49-51; .planning/phases/05-differ/05-CONTEXT.md:7-12,46-50,62-76]

## Standard Stack

| Layer | Keep these exact project pins | Use |
|---|---|---|
| Core | `"version": "10.0.100"`, `"rollForward": "latestFeature"`, `<TargetFramework>net10.0</TargetFramework>` | Existing .NET SDK, C# records, `System.Xml`/LINQ to XML, ordinal collections, and `System.Text.Json`. [VERIFIED: global.json:1-6; src/Vdiff.Core/Vdiff.Core.csproj:1-9; src/Vdiff.Core/Extraction/VcxprojReader.cs:52-71; src/Vdiff.Core/Output/OutputWriter.cs:34-54] |
| Config and C# producer | `Microsoft.CodeAnalysis.CSharp` `5.0.0`, `Microsoft.Extensions.FileSystemGlobbing` `10.0.15`, `YamlDotNet` `18.1.0` | Reuse the pinned typed YAML loader, ordinal glob matcher and Roslyn syntax/symbol evidence; no new dependencies. [VERIFIED: src/Vdiff.Core/Vdiff.Core.csproj:11-15; src/Vdiff.Core/Config/ConfigLoader.cs:37-42; src/Vdiff.Core/Extraction/CppExtractor.cs:106-121] |
| C++ producer | `tree-sitter = "=0.27.0"` and `tree-sitter-cpp = "=0.23.4"` | Change classification in the existing Rust sidecar; keep wire shape and key grammar. [VERIFIED: extractors/cpp-ts/Cargo.toml:1-12; extractors/cpp-ts/src/extract.rs:515-531,585-603; .planning/phases/05-differ/05-CONTEXT.md:71-72] |
| Contract and fixtures | `Microsoft.NET.Test.Sdk` `17.14.1`, `NJsonSchema` `11.6.2`, `xunit` `2.9.3`, `xunit.runner.visualstudio` `3.1.4` | Existing tests, schema keyword/parity/shape gates, and semantic/pipeline fixtures. [VERIFIED: tests/Vdiff.Tests/Vdiff.Tests.csproj:3-25; tests/Vdiff.Tests/Contract/SchemaSupport.cs:8-35] |

**Installation and version verification:** No new installation step, package/version upgrade, or registry selection. The table quotes tracked pins, not registry freshness or release dates. The selected .NET project restored from the existing local cache and the Rust test ran locked/offline against the existing dependency set. [VERIFIED: offline restore and test probes; manifests above]

### Alternatives Considered

| Use | Do not use | Why |
|---|---|---|
| Local bounded literal readers | Dependency resolution, Python/Conan CLI, MSBuild/NuGet restore of target projects | D-01 forbids executing manifests; R-15 is pin comparison, not dependency evaluation. [VERIFIED: .planning/phases/05-differ/05-CONTEXT.md:21-33; docs/requirements/requirements.md:56,110-111] |
| A private per-side provenance index | Adding `file` to serialized members or comparing repository files from the differ | The public record is `MemberModel(..., SourceSpan Span)` and D-10 forbids a format change. [VERIFIED: src/Vdiff.Core/Model/ModelTypes.cs:32-41; .planning/phases/05-differ/05-CONTEXT.md:62-63] |

## Package Legitimacy Audit

Not triggered: no external package addition is recommended. Registry checks and install checkpoints are not implied by the manifest formats being analyzed. Leave the existing NuGet and Cargo pins and package declarations alone. [VERIFIED: src/Vdiff.Core/Vdiff.Core.csproj:11-15; tests/Vdiff.Tests/Vdiff.Tests.csproj:11-17; extractors/cpp-ts/Cargo.toml:6-11; successful local locked/offline Rust probe]

## Architecture Patterns

### System Architecture Diagram

Recommended flow; this extends the existing branch-specific exports and two-model call, not the public input/output boundary. [VERIFIED: src/Vdiff.Core/Pipeline/TracerPipeline.cs:74-105,119-201; src/Vdiff.Core/Output/OutputWriter.cs:82-96; .planning/phases/05-differ/05-CONTEXT.md:21-76]

```text
base/head commits -> local Git objects -> bounded exports + ChangeSet (entries, pairs, hunks)
                           |                       |
                           |                       +-> base-only config -> invalid? fixed error, exit 1
                           |                                         |
                           |                                         +-> effective profile and package rules
                           +-> paired extraction -> reconcile unreadable/parse-failed sides
                                                       |
                          per-side provenance <- final model IDs and valid producer edges
                                                       |
                  Git hunks/pairs + profile -> typed matching -> member/base states -> mapped edge states
                                                       |                                      |
                  rules + both exports -> none? empty pins : literal inventory comparison ---+
                                                       |
                          canonical diff and summaries of changed/unchanged items
                                                       |
                         protected writer -> local diff -> independent schema/presence/byte gate
```

### Recommended Project Structure and Component Responsibilities

| Component | Placement and task boundary |
|---|---|
| Ingress | Extend the existing `VdiffConfig` DTOs and `ConfigLoader.Merge`; pass validated immutable values at `TracerPipeline.Run`. Keep existing callers on defaults when they have only models; an internal pipeline seam accepts Git facts and both side artifacts. [VERIFIED: src/Vdiff.Core/Config/VdiffConfig.cs:11-40,94-112; src/Vdiff.Core/Config/ConfigLoader.cs:141-185; src/Vdiff.Core/Pipeline/TracerPipeline.cs:99-103,188-201] |
| Model assembly | Collect private declaration locations during extraction; translate them to *final* type IDs/member keys in `ModelBuilder`, after parse exclusions. Keep locations paired with the right side through canonicalization. Repair C# targets there and classify constructors in Rust. [VERIFIED: src/Vdiff.Core/Pipeline/TracerPipeline.cs:177-190; src/Vdiff.Core/Model/ModelBuilder.cs:50-105,161-213; extractors/cpp-ts/src/extract.rs:389-458,585-603] |
| Diff | Keep pure helpers with `ModelDiffer` for structural/member matching, scores, overlap and edges; put tree-bound manifest reading behind the pipeline and pass `PackageDiff` records, not roots, to the diff. Reuse `Canonical` and the writer. [VERIFIED: src/Vdiff.Core/Diff/ModelDiffer.cs:44-91; src/Vdiff.Core/Model/ModelTypes.cs:119-131; src/Vdiff.Core/Model/Canonical.cs:36-49; src/Vdiff.Core/Output/OutputWriter.cs:48-62] |
| Acceptance | Extend the existing differ, producer, config and contract test classes; keep feature evidence independent of fixture-byte acceptance. Stage changes to existing fixtures only where their intent requires it. [VERIFIED: tests/Vdiff.Tests/Fixtures/CommittedFixtureTests.cs:13-26,40-58; tests/Vdiff.Tests/Fixtures/FixtureGoldenTests.cs:47-72] |

### Pattern 1: Compare Using Real Locations, Not Type Primary Files (D-08–D-10)

- Match exact type identity and exact member key first. `TypeKey` is `type.Language + '\u0000' + type.Id`; member indexing uses `m => m.Key`. Check kind/type as applicable, signature, access, and modifiers before hunk overlap. Preserve add/remove semantics for changed keys unless a unique rename qualifies. A listed changed member makes its exact-matched parent modified; an accepted type rename keeps rename state even when its members change. Don't compare type-level access/modifiers/partial/file attributes as structural changes. [VERIFIED: src/Vdiff.Core/Diff/ModelDiffer.cs:94-159; docs/schema/vdiff-diff-v1.schema.json:190-229,322-338; .planning/phases/05-differ/05-CONTEXT.md:54-63]
- Store every relevant declaration location for a logical partial member: the non-primary part and, for a paired partial method/property, both defining and implementing declarations. `Finish` groups by `(t.Kind, t.Scope, t.Name)` per project; `Merge` keeps the first member and unions modifiers of the other part. Preserve the current public member span and modifier union and keep these additional locations privately, across both semantic and syntax-only paths. `ModelBuilder` assigns repeat keys via `Suffixed(member.Key, member.Key, keyCounts, seenInFile, file)`; attach provenance to that emitted key, not a guessed key or object identity after canonicalization. Test repeated keys, independently shifted spans, and a non-primary file edit at the same line number as an unrelated primary-file member. [VERIFIED: src/Vdiff.Core/Extraction/CSharp/CSharpSyntaxModel.cs:54-150,626-633; src/Vdiff.Core/Extraction/CSharp/CSharpExtractor.cs:497-599; src/Vdiff.Core/Model/ModelBuilder.cs:161-190]
- Use side-specific Git indices: `public string BasePath => OldPath ?? Path;` vs `Path`; obtain ranges by `HunksFor(ChangeEntry)` (blob-pair join). The exact shape is `Hunk(int OldStart, int OldCount, int NewStart, int NewCount)`. Build a per-side path-to-interval index once, including deletions and insertions; don't scan every hunk for every member. A zero-count range never overlaps. Keep the Git invocation with `"diff-tree", "-r", "-p", "-U0", "-w", "--ignore-blank-lines", "--text", "--no-textconv"`; test a comment *inside* the span, whitespace-only body changes, pure insert/delete and shifted/path-renamed declarations. [VERIFIED: src/Vdiff.Core/Git/ChangeSet.cs:19-44,62-81; src/Vdiff.Core/Git/GitObjectReader.cs:513-540; .planning/phases/05-differ/05-CONTEXT.md:58-61]
- C++ supplies per-file spans (`new SourceSpan(member.StartByte, member.EndByte, member.StartLine, member.EndLine)`) and sees only selected changed files. Count in-class declarations/inline bodies whose own file has hunks, including a tested class defined in a source file. Do not claim an out-of-line method in a different translation unit is associated with an unchanged header's member: `member_items` visits the class body and the current pipeline supplies neither that header nor a cross-file implementation map. Verify this boundary with a synthetic out-of-line negative and keep Phase 4 D-01's changed-files scope. [VERIFIED: src/Vdiff.Core/Extraction/CppExtractor.cs:63-77,174-189; extractors/cpp-ts/src/extract.rs:383-399,426-463,515-531; src/Vdiff.Core/Pipeline/TracerPipeline.cs:119-138; .planning/phases/04-extractors/04-CONTEXT.md:27-29]

### Pattern 2: Score Unmatched Types, Then Match Unmatched Members (D-05–D-07, D-12)

- Consume exact type matches before selecting candidate pairs of the same language and kind. Precompute distinct ordinal member names, declared file evidence, namespace, and ordinal written-base sets. Compute `weight * shared / total` by integer division (zero term at empty union; use a wide intermediate), plus the three weighted boolean terms. Keep both sides' best score and whether it is unique from the *same* candidate pool; accept only reciprocal unique pairs at or above the effective threshold. Never resolve a tie by sort order or retry a second choice after a rejected mutual match. Use the actual namespace for nested declarations if `Scope` includes an enclosing type; preserve the public identity. For declaration-backed partials, use actual file evidence for the same-file/Git-pair feature rather than relying on arbitrary part ordering. [VERIFIED: docs/schema/README.md:77-79,190-202,219-221,245-255; docs/schema/vdiff-diff-v1.schema.json:260-303; .planning/phases/05-differ/05-CONTEXT.md:37-50; docs/requirements/requirements.md:104-109]
- Check typed config in the merge step: threshold alone is valid, a supplied weights block is all-or-nothing, invalid integers/ranges/sums fail closed. Keep Git's independent `const string RenameThreshold = "-M50%";` and `DefaultRenameLimit = 1000`; `RenamePair.ScorePercent` is evidence that Git paired files, not a numeric contribution to the type score. Record the effective milli-score and the existing evidence fields, not weights or threshold in JSON. [VERIFIED: src/Vdiff.Core/Config/ConfigLoader.cs:141-185; src/Vdiff.Core/Git/GitObjectReader.cs:68-70,115-130; src/Vdiff.Core/Git/ChangeSet.cs:36-37; docs/schema/vdiff-diff-v1.schema.json:260-286; .planning/phases/05-differ/05-CONTEXT.md:37-50]
- For members in already matched types, group only remaining candidates by compatible kind and a name-independent signature shape (parameter list and return/member type; respect C++ trailing qualifiers, C# arity and constructor semantics). Require a unique candidate on each side and a different name, not merely a different key. Use declaration information or narrowly tested grammar-aware extraction of the shape, not global text replacement of `Name` or splitting at a parenthesis inside a generic/default argument. Preserve the before/after fields and old key; use head identity. For a constructor, there is no return type, and the owner-name change is not a parameter/signature mismatch. [VERIFIED: docs/requirements/requirements.md:104-109; docs/schema/README.md:222-234,255-265; src/Vdiff.Core/Extraction/CSharp/CSharpSyntaxModel.cs:430-461; docs/schema/vdiff-diff-v1.schema.json:322-379]
- W4 belongs in the Rust producer: it already derives an owner name for the macro guard, and `declaration_members` currently uses `resolved.kind` and `resolved.key`. Use callable declaration shape, owner equality and absence of a return type to recognize constructors (including nested/templates, declarations and inline definitions); don't re-key or re-signature them. Leave a typed callable, destructor, operator, alias and macro-like declaration untouched. `vdiff-model` already accepts `["method", "field", "alias", "enumerator", "property", "event", "constructor"]`; `MemberDiff` carries no member kind. [VERIFIED: extractors/cpp-ts/src/extract.rs:389-418,449-458,538-603,1418-1451; docs/schema/vdiff-model-v1.schema.json:143-154; src/Vdiff.Core/Model/ModelTypes.cs:140-150]

### Pattern 3: Resolve Edges in the Producer, Then Compare Identity and Target Separately (D-11)

- C# currently records `byWritten[written] = id is not null && modelledIds.Contains(id) ? id : null;`, using a set of plain walked IDs; `ModelBuilder` then makes suffixed final IDs (`name + "#" + file + (n == 1 ? "" : "@" + n.ToString(CultureInfo.InvariantCulture))`) but emits `new TypeRef(type.Language, b.ResolvedId)` unchecked. Map actual symbol declaration evidence (project/declaration path/span, grouped for partials) to final output types when unique. If evidence cannot select a surviving modelled type, omit the resolved endpoint, keep the written name, and never take the first suffix or resolve C# by C++ name heuristics. For each model prove all non-null targets exist under `(Language, Id)`, including one real suffixed success and one ambiguous/excluded case. Don't “fix” just the diff. [VERIFIED: src/Vdiff.Core/Extraction/CSharp/CSharpSemantics.cs:60-76; src/Vdiff.Core/Extraction/CSharp/CSharpExtractor.cs:739-750; src/Vdiff.Core/Model/ModelBuilder.cs:35-69,79-96,205-214; .planning/phases/04-extractors/04-REVIEW.md:228-248]
- Build the accepted type-rename map first. Compare edges using `kind, from.language, from.id, to_name and via` (`Canonical.EdgeIdentity`), with mapped base `From` and `To` and no rewriting of written names or member keys. Keep an endpoint-mapped flag even when values become equal. Equal key/different resolved `To` is modified, carries only `to_before`/`to_after` as applicable and no `to`. Equal key/equal `To` is renamed iff an endpoint was renamed, else unchanged/count only. One-sided keys remain added/removed; use mapped IDs on listed base-derived rows too. Reduce duplicate identities deterministically before comparing (including any collision after mapping); test with shuffled input. No type modification just because an edge changes resolution. [VERIFIED: src/Vdiff.Core/Model/Canonical.cs:15-24,124-155; docs/schema/README.md:332-355; docs/schema/vdiff-diff-v1.schema.json:382-424; .planning/phases/02-model-contract-and-fixture-harness/02-CONTEXT.md:133-151]

### Pattern 4: Compare Declared Pins Without Evaluating a Build (D-01–D-04)

- Validate a bounded list of known parser kinds and nonempty git-relative path globs. Use the existing ordinal, case-sensitive glob matcher over listed/exported paths (including a root-file regression for the discussion's `packages: [{kind: nuget-central, path: '**/Directory.Packages.props'}]` example). Apply the same base rules to both sides and short-circuit without opening manifests when there are no rules. Match separately from language scope: manifest-only commits and manifest deletes/renames must work. Compare per-side pin inventories, not treat a file path as package identity; include relevant unchanged inputs to avoid reporting a removal of a pin still declared elsewhere. Use export `Written`/`Skipped` evidence to distinguish a truly absent input from a present but unreadable match. Don't infer removals from skipped manifests. [VERIFIED: .planning/phases/05-differ/05-CONTEXT.md:21-33,162-165; src/Vdiff.Core/Git/TreeExporter.cs:30-50,342-368; src/Vdiff.Core/Extraction/CppExtractor.cs:105-121; src/Vdiff.Core/Scope/ScopeFilter.cs:73-87; tests/Vdiff.Tests/Fixtures/FixtureHarness.cs:39-86]
- For NuGet, read literal package IDs/versions from central package items, project package references with a version, and legacy package entries; handle XML namespaces and attribute/element version spellings with explicit tests. Follow local `DtdProcessing = DtdProcessing.Prohibit`, `XmlResolver = null`, and a size cap; don't process imports, property expansions or restore anything. For Conan, scan bounded literal forms in Python `requires` assignments and `self.requires(...)` calls, and in the `conanfile.txt` `[requires]` block only. Use quote/comment-aware lexical matching (including multiline supported forms); ignore lookalikes in comments, unrelated strings and unsupported computed expressions. Compare the literal after `name/` up to `#revision`; retain channel and range spelling. Don't truncate at a quoted `#` as if it were a Python comment, and never open `conan.lock`. [VERIFIED: src/Vdiff.Core/Extraction/VcxprojReader.cs:24-29,52-70; src/Vdiff.Core/Extraction/CSharp/CsprojEvaluator.cs:442-472; .planning/phases/05-differ/05-CONTEXT.md:21-33]
- Emit the existing `PackageDiff(string Name, string State, string? OldVersion, string? NewVersion)` shape. The enum is `["updated", "added", "removed"]`: updated has both versions, added only new, removed only old; unchanged pins are omitted. Use deterministic de-duplication, don't pick a first differing version, and never add path, ecosystem or provenance fields to the public entry. On conflicting literal versions of the same public name, or a configured matching input that cannot be read safely, fail closed with exit 1 and a fixed diagnostic that does not expose manifest contents or paths. Prove this policy in the package slice; the tool failure must not block the PR. [VERIFIED: src/Vdiff.Core/Model/ModelTypes.cs:119-123; docs/schema/vdiff-diff-v1.schema.json:165-188; tests/Vdiff.Tests/Contract/DiffPresence.cs:110-127] [OWNER CONFIRMED during planning, 2026-12-15]

### Pattern 5: Verify Contract Invariants Outside JSON Schema

- D-13 needs the **absent** half of the type file predicate: current `type-files` checks only `type.BaseFile is null` and `type.HeadFile is null` when expected. Add negative rows for added-with-base and removed-with-head, retain missing required side rows, and run against actual CLI JSON as well as schema specimens. Explicitly verify the rename fields, member before/after fields, edge target pairs and unique identities, package versions, and all listed counts. The fixture harness `SchemaGate` calls `SchemaSupport.ValidateOutputs`, not `DiffPresence.Problems`; `FixtureGoldenTests` applies presence to the expected document, not independently to a different actual result. [VERIFIED: tests/Vdiff.Tests/Contract/DiffPresence.cs:14-76,81-211; tests/Vdiff.Tests/Contract/DiffPresenceTests.cs:47-121; tests/Vdiff.Tests/Fixtures/FixtureGoldenTests.cs:47-72; tests/Vdiff.Tests/Fixtures/FixtureHarness.cs:139-162; tests/Vdiff.Tests/Contract/SchemaSupport.cs:74-94]
- Keep an independent expected-score check in tests with an explicit effective profile for override output and a pinned default when reading the default golden. Don't call the production scorer from the test oracle. Add negatives for wrong score or below-threshold evidence in a renamed row and invalid intersection/union evidence. Only `RenameScore.description` changes in the JSON schema; independently compare parsed schema trees after excluding that single description, and update only `DiffSchemaSha256` using the existing LF-normalized hash routine. Do not use stale prose inviting optional type fields to expand D-07. [VERIFIED: tests/Vdiff.Tests/Contract/DiffPresence.cs:56-78; tests/Vdiff.Tests/Contract/SchemaFreezeTests.cs:13-32,53-57; docs/schema/vdiff-diff-v1.schema.json:190-192,260-286; .planning/phases/05-differ/05-CONTEXT.md:46-50,54-57]

## Don't Hand-Roll

| Problem | Don't build | Use instead |
|---|---|---|
| Rename pairs/changed lines | Another git invocation or patch-path parser | `ChangeSet.Renames`, `BasePath`, `Path`, `HunksFor(ChangeEntry)`; existing hardened Git calls. [VERIFIED: src/Vdiff.Core/Git/ChangeSet.cs:23-44,53-81; src/Vdiff.Core/Git/GitObjectReader.cs:519-540] |
| Config, XML, and globbing | Custom YAML parser, regex XML, or filesystem wildcard walk | Typed `ConfigLoader`, bounded `XmlReader`/`XDocument`, and `Matcher(StringComparison.Ordinal)` over exported paths. [VERIFIED: src/Vdiff.Core/Config/ConfigLoader.cs:37-42,79-109; src/Vdiff.Core/Extraction/VcxprojReader.cs:56-71; src/Vdiff.Core/Extraction/CppExtractor.cs:107-121] |
| Serialization/test fixtures | Parallel serializer, view-model output, or fake byte-comparison harness | `Canonical.Canonicalise`, `OutputWriter.Serialize`, `FixtureHarness` and `SyntheticRepo`. [VERIFIED: src/Vdiff.Core/Model/Canonical.cs:36-49; src/Vdiff.Core/Output/OutputWriter.cs:34-62; tests/Vdiff.Tests/Fixtures/FixtureHarness.cs:53-87,139-172] |

## Runtime State Inventory

This is an internal producer/differ extension, not a persisted-state migration. Plan explicit validation of the artifacts it can invalidate. [VERIFIED: src/Vdiff.Core/Pipeline/TracerPipeline.cs:27-39,188-201; src/Vdiff.Core/Output/OutputWriter.cs:13-30,82-96]

| Category | Items found in scope | Action |
|---|---|---|
| Stored data | Side artifacts are per-run; the tracked baseline is the v1 schema hash and synthetic expected bytes. Existing generated reports are not migrated. [VERIFIED: src/Vdiff.Core/Output/OutputWriter.cs:23-31,82-96; tests/Vdiff.Tests/Contract/SchemaFreezeTests.cs:13-32; tests/Vdiff.Tests/Fixtures/FixtureHarness.cs:155-166] | Code/check edits and deliberate re-pin/golden review; no data backfill. |
| Live service config | Base Git tree controls settings; no live service config is part of the local pipeline path. No external service queried. [VERIFIED: src/Vdiff.Core/Pipeline/TracerPipeline.cs:74-105; src/Vdiff.Core/Config/ConfigLoader.cs:53-72] | Add only the locked opt-in config, with defaults for existing base commits. |
| OS-registered state | None required by Phase 5; tested entry points are a local .NET test process and the existing sidecar executable. No OS registrations changed or needed for the plan. [VERIFIED: tests/Vdiff.Tests/Support/SidecarFixture.cs:17-49; offline execution probes] | No registration task. |
| Secrets/env vars | No new secret; test harness uses `VDIFF_CPP_TS`, `VDIFF_REFPACK_CACHE`, `VDIFF_REFPACK_OFFLINE`, and optional `VDIFF_FIXTURE_REPORT`. [VERIFIED: tests/Vdiff.Tests/Support/SidecarFixture.cs:38-49; src/Vdiff.Core/Extraction/CSharp/ReferencePacks.cs:37-46; tests/Vdiff.Tests/Fixtures/FixtureReport.cs:13-17] | Keep local/offline defaults in verification; isolate fixture switches; no credential changes. |
| Build artifacts | A previously compiled Rust release sidecar can still emit the old constructor kind. `cargo test` does not rebuild the executable used by .NET. [VERIFIED: tests/Vdiff.Tests/Support/SidecarFixture.cs:5-19,26-49; extractors/cpp-ts/src/extract.rs:1418-1451] | Run a locked release build through `SidecarFixture` before model/fixture acceptance; no deployment registry changes. |

## Common Pitfalls

### Golden Review

### The five baseline goldens are intent, not evidence of matching output

| Shape / quoted intent | Observed producer facts and required review |
|---|---|
| `small-cpp`: `width() const` is `body-changed`; `paint()` is `removed`, `show()` is `added`; edge list is `[]` with one unchanged. [VERIFIED: tests/fixtures/small-cpp/expected/diff.json:3-24,67-115] | Same-file `Component` is present and the `Widget` base resolves on both sides. Git unexpectedly pairs the unrelated class headers (`R064`); file evidence + namespace + equal empty bases contributes only 500 (disjoint member names), not enough for type rename. `void paint()` → `void show()` **is** a unique member rename under R-14. Review that row and member counts; preserve the access change, body change and add/remove types. [VERIFIED: offline C++ baseline probe; tests/fixtures/small-cpp/head/include/synthetic/widget.h:5-19; docs/requirements/requirements.md:104-109] |
| `csharp`: `Cancel(int id)` is `removed`, `Refund(int id)` is `added`, `Submit(Order order)` is `body-changed`; `Document` is the resolved base of the added invoice. [VERIFIED: tests/fixtures/csharp/expected/diff.json:85-149] | Real semantic models include the unchanged `class Synthetic.Orders.Document` on both sides and the resolved new edge, because C# reads both touched projects. `void Cancel(int id)` → `void Refund(int id)` is another unique member rename. Review that row and counts, preserve generic/non-generic identities, nested receipt, access/body cases and resolved edge. This fixture does **not** substitute for a split partial or a W3 test. [VERIFIED: offline C# baseline probe; tests/fixtures/csharp/base/src/Synthetic.Orders/OrderService.cs:3-8; tests/fixtures/csharp/head/src/Synthetic.Orders/OrderService.cs:3-13; src/Vdiff.Core/Extraction/CSharp/CSharpExtractor.cs:125-168] |
| `extract-class`: `print()` is `body-changed`; added `association` with `to_name` `Formatter`, `via` `formatter`. [VERIFIED: tests/fixtures/extract-class/expected/diff.json:66-107] | Real producer output already contains the head association and not the base association. The moved fields remain removed/added under different types; never use cross-owner member relocation as a rename. Keep the existing diff intent. [VERIFIED: offline baseline model probe; tests/Vdiff.Tests/Extraction/CppFixtureModelTests.cs:101-122] |
| `rename`: `class synthetic::Circle` → `class synthetic::Disc`, `score_milli: 750`, `shared: 3`, `total: 6`, constructor `Circle(double r)` → `Disc(double r)`, and resolved edge to `class synthetic::Shape`. [VERIFIED: tests/fixtures/rename/expected/diff.json:31-93; tests/Vdiff.Tests/Fixtures/FixtureGoldenTests.cs:89-105] | Git did pair the headers (`R068`); it did **not** touch the byte-identical Shape header. Baseline output had only Circle/Disc with `to_name` `Shape` and no `to` on either side, so the intended target and unchanged count were theoretical. Prefer the verified fixture-only remedy: a head change outside all declarations in the Shape header. With this witness, the scratch probe returned `R068` plus `M` for Shape; both models contained `class synthetic::Shape` and both edges resolved it. Keep the default golden evidence and score, don't widen production C++ scope or invent the target in the differ. The witnessed run still did not match the golden with the baseline differ. [VERIFIED: offline original and witness C++ model/Git probe; src/Vdiff.Core/Pipeline/TracerPipeline.cs:119-138; src/Vdiff.Core/Model/BaseResolver.cs:40-67; tests/fixtures/rename/base/include/synthetic/shape.h:1-10] |
| `cross-stack`: `Synthetic.Telemetry` `updated` from `1.2.0` to `1.3.0`, and `Refresh()` is `body-changed`. [VERIFIED: tests/fixtures/cross-stack/expected/diff.json:29-37,90-112] | The actual models produce native, wrapper and semantic C# lanes without edges or warnings in the fixture. The YAML has no package rule (comment says `The package-pin rule is added to config when Phase 4 defines that key`), so the NuGet expectation is theoretical until D-02; supply it through fixture config. Add a reviewed Conan version change in tracked synthetic manifests and a second package record. Keep the existing lane/member evidence. [VERIFIED: offline cross-stack baseline model probe; tests/fixtures/cross-stack/fixture.yml:1-11; tests/fixtures/cross-stack/base/Directory.Packages.props:1-7; tests/fixtures/cross-stack/head/Directory.Packages.props:1-7; .planning/phases/05-differ/05-CONTEXT.md:21-33] |

### Other failure modes worth testing

- **False body changes:** Overlap with a zero-length side, wrong-side line number, primary partial path, or a file with equal blob IDs but the wrong location. Prove negative controls and the correct structural/rename precedence. Spans are line-granular: separate members sharing one edited line can both overlap; prefer multiline or separate-line fixtures when testing isolation. [VERIFIED: src/Vdiff.Core/Git/ChangeSet.cs:39-44,62-81; src/Vdiff.Core/Extraction/CSharp/CSharpSyntaxModel.cs:626-633; extractors/cpp-ts/src/extract.rs:515-531; .planning/phases/05-differ/05-CONTEXT.md:54-63]
- **False renames:** Overloaded names counted repeatedly; tied candidates “fixed” by sorting; a commented-out manifest literal or a head YAML override drives output; unresolved target text silently rewritten. Assert empty union, floor division, threshold equality/exclusion, both directions of ties, and non-trivial modifier/key cases. Stress a large unmatched population; pre-index and reuse features to avoid repeated scans or a huge matrix, and never silently emit a partially matched result after a resource limit. [VERIFIED: docs/schema/vdiff-diff-v1.schema.json:260-290; .planning/phases/05-differ/05-CONTEXT.md:26-31,37-50,67-70; docs/requirements/requirements.md:104-109]
- **False acceptance:** `pending` with mismatch deliberately passes, but fails on an exact match; `green` fails on a mismatch. A matching extract-class before owner review is valid progress, not a reason to run or advance the committed ratchet early. Accept mode can write both outputs and then fails on purpose. Use ratchet-independent regressions and the standalone 08.3 byte witness until 09.1; isolate inherited accept/private inputs from CI and phase acceptance. Don't regenerate summaries as an incidental effect. [VERIFIED: tests/Vdiff.Tests/Fixtures/Ratchet.cs:18-56; tests/Vdiff.Tests/Fixtures/FixtureHarness.cs:174-204,304-359; tests/fixtures/README.md:70-101]

## Code Examples

**Verified local join primitive, not a new API.** `BasePath` already maps the renamed base path, and `HunksFor` already finds ranges by `(BaseOid, HeadOid)`. [VERIFIED: src/Vdiff.Core/Git/ChangeSet.cs:23-44,62-81]

```csharp
// DATA_M8Q2F7KS_START — verbatim ChangeSet.cs excerpts
public string BasePath => OldPath ?? Path;
public sealed record Hunk(int OldStart, int OldCount, int NewStart, int NewCount);
// DATA_M8Q2F7KS_END
```

For either side, compare its real declaration path, then use an inclusive line intersection only for positive count. An equivalent predicate is `count > 0 && start <= span.EndLine && (long)start + count - 1 >= span.StartLine`; old and new results are ORed. [VERIFIED: src/Vdiff.Core/Git/ChangeSet.cs:39-44; src/Vdiff.Core/Model/ModelTypes.cs:32-41; .planning/phases/05-differ/05-CONTEXT.md:58-61]

**Independent score vector for the planner.** The golden quotes `"score_milli": 750`, `"shared": 3`, `"total": 6` with all three booleans `true`. Compute `500 * 3 / 6 + 200 + 200 + 100 = 750`; a proposed test profile of `700/100/100/100` computes 650 from the same raw facts. Assert acceptance at 650 and rejection at 651 with that profile, and rejection with the default weights but threshold-only 751. These latter numbers are test vectors, not default/config field declarations. [VERIFIED: tests/fixtures/rename/expected/diff.json:43-54; docs/schema/vdiff-diff-v1.schema.json:260-286; .planning/phases/05-differ/05-CONTEXT.md:37-50]

## State of the Art

| Baseline | Phase 5 target | Why now |
|---|---|---|
| Exact-only tracer comparison; fixed zero rename/body/edge counts and empty packages | One deterministic structural diff with measured evidence and unchanged items counted per contract | U6 closes the v1 differ; not a new renderer or a schema revision. [VERIFIED: src/Vdiff.Core/Diff/ModelDiffer.cs:44-91; docs/plans/2026-11-16-001-feat-mvp-diff-class-diagram-plan.md:89-98] |
| Golden prose assumes “Whole-repository extraction” and that “Both outputs are pending in every fixture” | Review fixture prose with the changed-files C++ / touched-project C# distinction and green diff versus pending summary | Phase 4 scope and Phase 5 diff gate supersede those blanket statements, not the frozen identity grammar. [VERIFIED: tests/fixtures/README.md:103-112,144-150; .planning/phases/04-extractors/04-CONTEXT.md:27-29; .planning/ROADMAP.md:248-261] |

## Planning Clarification

The owner selected **fail closed** for conflicting literal versions or unreadable configured manifests: exit 1 with a safe diagnostic and leave the PR non-blocking. Do not infer a removal from an unreadable side or silently choose one pin.

## Resolved Planning Questions

Both questions are closed by the existing plan choices under D-01–D-07; no new owner decision is needed. The selected tests remain execution work.

1. **Config spelling — resolved.** `rename_type.threshold_milli` and `rename_type.weights.{member_jaccard,same_file_or_rename_pair,same_namespace,same_bases}` are the base-tree aliases (04.1). `packages` is a list of `{kind, path}` mappings with exact kinds `nuget-central`, `nuget-project`, `nuget-packages-config`, `conan-python`, `conan-text` (07.1–07.2). The cross-stack `fixture.yml` supplies `nuget-central` / `**/Directory.Packages.props` and `conan-text` / `**/conanfile.txt` through the fixture loader (08.3). No CLI control, manifest evaluation or new public JSON field; use the fail-closed policy above.
2. **Concrete YAML test coverage — resolved.** `Phase5_rename_profile_settings` exercises absence/defaults, independent threshold/weights, inclusive 0 and 1000, and malformed, null/fractional, partial, negative, out-of-range, wrong-sum and overflowing values at ConfigLoader; `Phase5_rename_invalid_base_config` and `Phase5_type_rename_real_config` cover exit 1/no output for invalid base settings, accepted override scoring, and ignored head/checkout config (04.1–04.2). `Phase5_package_rules_config` covers absent, empty and null lists, malformed rules, known and unknown kinds, invalid paths, root/nested globs and limits. Real `Phase5_package_only_cli` and `Phase5_package_inventory_cli` cover a root manifest, nested selection, no rules or head-only rules, package-only diffs and advisory failures (07.2–07.3). The 08.3 real fixture run checks both fixture-provided package rules and their exact emitted rows.

## Environment Availability

| Dependency | Required By | Available / observed | Fallback |
|---|---|---|---|
| .NET SDK + existing local NuGet cache | Core, VSTest and contract/fixture tests | Yes: `10.0.405`; `dotnet restore` against local cache succeeded for all referenced projects. [VERIFIED: local offline restore and SDK probe] | Restore from the approved local cache before executor runs; use `--no-restore` for rebuilds, `--no-build` only after a fresh build. |
| Cargo, Rust native toolchain + cached crates | W4 and real fixture sidecar | Yes: `cargo 1.97.1`; `2 passed; 0 failed` under locked/offline constructor test, and fixture suite built the release sidecar. [VERIFIED: local Rust and fixture probes] | Keep `CARGO_NET_OFFLINE=true` for runs with the existing crate cache; no substitute fake sidecar for acceptance. |
| Git | Commit trees, `ChangeSet`, synthetic harness | Yes: `git version 2.56.1.windows.1` and real fixture Git commands executed. [VERIFIED: local Git/version and end-to-end fixture probes] | No mock at acceptance. |
| Public docs transport | Optional, not a phase dependency | Local research-plan returned `context7`; MCP was not exposed and `ctx7` was not on PATH. No provider fetch or external cache write; use local source, CLI help and measured probes. Graph query reported `"disabled": true`. [VERIFIED: local GSD init/research-plan/graph and command discovery probes] | No network needed. |

**Missing dependencies with no fallback:** None for the verified local focused commands. Hosted CI and private target runtime were not probed. [VERIFIED: local offline verification commands below]

## Validation Architecture

### Runner and Sampling

**Project/runner:** `tests/Vdiff.Tests/Vdiff.Tests.csproj` (xUnit/VSTest, exact pins above); Rust binary crate manifest passed to `cargo` as `extractors/cpp-ts/Cargo.toml`. `SidecarFixture` runs `cargo build --release --locked --manifest-path extractors/cpp-ts/Cargo.toml`. Test setup `TestReferencePacks` populates a hermetic cache when `VDIFF_REFPACK_CACHE` is unset, and sets offline mode; raw probes never contacted a target repo. [VERIFIED: tests/Vdiff.Tests/Vdiff.Tests.csproj:1-26; tests/Vdiff.Tests/Support/SidecarFixture.cs:5-49; tests/Vdiff.Tests/Support/TestReferencePacks.cs:7-45]

| ID | Baseline evidence |
|---|---|
| **Q1** | `Failed: 0, Passed: 173, Skipped: 0, Total: 173`; 3.7 s wall, warm with `--no-build`. Build first; use `--no-restore` instead of `--no-build` after code edits. [VERIFIED: local warm filtered VSTest probe] |
| **G1** | `Failed: 0, Passed: 238, Skipped: 0, Total: 238`; broader Git-backed, not a fast on-save command. [VERIFIED: local filtered VSTest probe] |
| **C1** | `running 2 tests` / `2 passed`; exact test names `harden_constructors_destructors_and_operators_stay_members` and `harden_constructors_of_a_nested_scoped_or_templated_class_stay_members`. They currently pin the **old** kind, not completion of D-12. [VERIFIED: local cargo probe; extractors/cpp-ts/src/extract.rs:1418-1451] |
| **Historical fixture probe (not an interim command)** | `Failed: 0, Passed: 78, Skipped: 0, Total: 78`; all five diff rows and all five summary rows were `RED` before implementation. This ran in minutes with the real release build. E1 below keeps real producer coverage without selecting that ratchet run. [VERIFIED: local VSTest + fixture-report probe] |
| **Full** | Planned post-transition phase gate, not executed in this research. It follows the existing CI Mermaid split and excludes the private and maintenance entry points locally. [VERIFIED: azure-pipelines.yml:35-51,64-75; planned isolation in 09.2] |

Commands from the repository root; run each as its own check. Local probes verified Q1, G1, C1 and the historical fixture baseline. E1 and Full below are the revised execution filters; see 05-VALIDATION.md and the plans for the exact task gates.

```powershell
# Q1 — fast after a fresh build; change --no-build to --no-restore for changed source
dotnet test tests/Vdiff.Tests/Vdiff.Tests.csproj --nologo --no-build --filter 'FullyQualifiedName~ModelDifferTests|FullyQualifiedName~ModelBuilderTests|FullyQualifiedName~ConfigLoaderTests|FullyQualifiedName~DiffPresenceTests|FullyQualifiedName~SchemaFreezeTests'
# G1 — Git and contract integration
dotnet test tests/Vdiff.Tests/Vdiff.Tests.csproj --nologo --no-restore --filter 'FullyQualifiedName~ModelDifferTests|FullyQualifiedName~ModelBuilderTests|FullyQualifiedName~HunkTests|FullyQualifiedName~ChangeSetTests|FullyQualifiedName~ConfigLoaderTests|FullyQualifiedName~DiffPresenceTests|FullyQualifiedName~SchemaFreezeTests|FullyQualifiedName~FixtureGoldenTests'
# C1 — W4
cargo test --locked --offline --manifest-path extractors/cpp-ts/Cargo.toml harden_constructors
# E1 — real sidecar and producer regressions, without the committed ratchet
dotnet test tests/Vdiff.Tests/Vdiff.Tests.csproj --nologo --no-restore --filter 'FullyQualifiedName~CppFixtureModelTests|FullyQualifiedName~RichFixtureEndToEndTests|FullyQualifiedName~CSharpFixtureModelTests|FullyQualifiedName~CSharpSpanTests|FullyQualifiedName~CSharpWalkerTests|FullyQualifiedName~ConfigFromBaseTreeTests|FullyQualifiedName~CSharpAssociationEdgeTests'
# Full — after 09.1, with the isolated environment and fresh temporary report in 05-09-PLAN.md
cargo test --locked --offline --manifest-path extractors/cpp-ts/Cargo.toml
dotnet test tests/Vdiff.Tests/Vdiff.Tests.csproj --nologo --no-restore --filter 'Category!=MermaidCli&Category!=PrivateFixtures&Category!=FixtureMaintenance'
```

For every selected run check process exit **and** a positive executed-test count (`Passed + Failed > 0`, zero failures, no skipped capability tests). Run Q1 at task boundaries, C1 for Rust changes, and G1/E1 after the corresponding integration wave. After owner review, the dedicated 08.3 Fact proves all five on-disk fixture diffs, independently of ratchets. Run the exact report gate in 09.1 only after advancing the reviewed states, and Full in 09.2. Set `CARGO_NET_OFFLINE=true` for runs with the release sidecar. For report gates use a fresh absolute `VDIFF_FIXTURE_REPORT`, unset `VDIFF_FIXTURE_ACCEPT`, `VDIFF_FIXTURES_DIR`, `VDIFF_PRIVATE_OUT` and the deliberate maintenance opt-in, and leave `VDIFF_REFPACK_CACHE` unset so tests build their own offline cache. Local restore used `dotnet restore tests/Vdiff.Tests/Vdiff.Tests.csproj --source <local-cache> -p:NuGetAudit=false`; do not pass `--source` to `dotnet test` (the probe returned `MSBUILD : error MSB1001: Unknown switch.` / `Switch: --source`). [VERIFIED: local positive runner and failed invocation probes; tests/Vdiff.Tests/Support/SidecarFixture.cs:19-49; tests/Vdiff.Tests/Support/TestReferencePacks.cs:18-41; tests/Vdiff.Tests/Fixtures/FixtureReport.cs:13-17]

### Phase Requirements → Test Map and Traced Slices

| Ordered slice | Req/decision coverage | Fast feedback (existing class to extend) | Independent acceptance evidence (add before declaring slice done) |
|---|---|---|---|
| 1. Original pipeline to body-only JSON | R-13; D-08–D-10, D-13 | Q1: exact structural precedence, zero-count sides, before/after presence, forbidden type-file sides. G1: raw Git hunk behavior. | Synthetic two commits, body-only method in a non-primary C# partial implementation file; inspect actual model key, own-side location and Git old/new hunk respectively; assert emitted JSON member and parent state/summary. Add real comment-only, whitespace-only, pure insertion/delete, renamed-file and C++ source-file scope witnesses, with wrong-file negative. Do not require package or type-rename service for this tracer. |
| 2. Type/member rename plus edge identity | R-14 and R-13 edge states; D-05–D-07, D-11, D-12 | Q1: default and override score vectors, same-language/kind gate, ties on both sides, no greedy rematch, overloads, changed key vs rename, presence mutations, all edge states including target gain/loss and mapped source/target. C1: kinds and identical existing keys/signatures. | Verify real W3 C# base binding against final model IDs (resolved suffix and unresolved ambiguity), before using its output for edge checks. Exercise Git rename → original/default evidence → real override from base config, ignore head-only override, and assert bad base config exits 1 with no output. Use the rename fixture witness and preserve the default 750. Add an edge-target-change case not available in committed shapes. |
| 3. Package-only pipeline tracer | R-15; D-01–D-04 | Extend `ConfigLoaderTests` and add small parser/inventory tests (include them explicitly in Q1 after creation). | Package-only synthetic changes, no source changes; one fixture-independent test per NuGet form and each Conan manifest form. Assert added/removed/update sides, channel/range update, revision-only no row, head config ignored, no rules empty, invalid kind exits 1. Verify omitted/non-literal cases, duplicate rules, bounded reads/no DTD/import execution, no shell or network, then prove two real cross-stack package rows. |
| 4. Review and exact golden gate | R-13–R-15; U6 criterion 4 | G1 for canonical/schema/presence; E1 for real producers without the committed ratchet. | Before changing states, the independently selected 08.3 Fact requires the exact on-disk fixture set and actual schema/presence/byte comparisons of all five. Only after the reviewed transition require exactly one `diff` row each for `cross-stack`, `csharp`, `extract-class`, `rename`, `small-cpp`, all `GREEN`/`matches`. Use fresh outputs with inherited private and accept inputs isolated. No summary gate advance. Seeded input shuffle and repeat-run byte equality must hold. |

Test placement and golden-gate predicates above extend these verified seams: `class ModelDifferTests`, `class ModelBuilderTests`, `class ConfigLoaderTests`, `class DiffPresenceTests`, `class FixtureGoldenTests`, and `class CommittedFixtureTests`; raw mismatch is `golden.AsSpan().SequenceEqual(actual)` and the success verdict is `Green when check.Matched => new RatchetOutcome(true, GreenStatus, "matches")`. [VERIFIED: tests/Vdiff.Tests/Diff/ModelDifferTests.cs:7-25; tests/Vdiff.Tests/Diff/ModelBuilderTests.cs:10-31; tests/Vdiff.Tests/Config/ConfigLoaderTests.cs:10-15; tests/Vdiff.Tests/Contract/DiffPresenceTests.cs:8-13; tests/Vdiff.Tests/Fixtures/FixtureGoldenTests.cs:17-27; tests/Vdiff.Tests/Fixtures/CommittedFixtureTests.cs:11-26; tests/Vdiff.Tests/Fixtures/FixtureHarness.cs:149-167; tests/Vdiff.Tests/Fixtures/Ratchet.cs:49-55]

### Wave 0 Gaps

- [ ] Add failing negative and positive tests to existing fast suites for body/rename/edge classification, forbidden side fields, invalid effective config and independent configured-score verification. [VERIFIED: src/Vdiff.Core/Diff/ModelDiffer.cs:66-90; tests/Vdiff.Tests/Contract/DiffPresence.cs:34-78]
- [ ] Add scripted producer/pipeline witnesses for partial declaration paths, W3 ambiguous/suffixed endpoints, C++ constructor kind and source coverage, and package-only changes. Don't claim current shape-based tests cover these; the Phase 4 warning for W3 explicitly says “Not exercised by any test”. [VERIFIED: .planning/phases/04-extractors/04-VERIFICATION.md:260-261; tests/Vdiff.Tests/Extraction/CppFixtureModelTests.cs:69-121]
- [ ] Add the independent diff-only assertion/report check so a partial ratchet pass or zero-matching filter cannot certify U6. For reviewed expected-data changes, derive the expected rows from the fixture's source, then compare actual bytes; no blanket accept/regenerate. Flip only the reviewed `diff` states in the implementation that makes them equal. [VERIFIED: tests/Vdiff.Tests/Fixtures/CommittedFixtureTests.cs:15-26; tests/Vdiff.Tests/Fixtures/Ratchet.cs:49-56; tests/fixtures/README.md:70-101]

## Security Domain

Security enforcement is enabled (`"security_enforcement": true`, `"security_asvs_level": 1`). Map the existing trust boundaries to the local phase; this is not certification of a new authentication, encryption or network surface. [VERIFIED: .planning/config.json:49-51; .planning/phases/04-extractors/04-SECURITY.md:16-28; src/Vdiff.Core/Pipeline/TracerPipeline.cs:74-105,188-201]

| Applicable ASVS area (GSD template labels) | Applies | Standard control |
|---|---|---|
| V2 Authentication; V3 Session Management | No new surface | Offline data transforms only; don't change the PR client. [VERIFIED: .planning/phases/05-differ/05-CONTEXT.md:7-12; src/Vdiff.Core/Pipeline/TracerPipeline.cs:188-201] |
| V4 Access Control | Yes, local filesystem/trust boundary | Consume only bounded exports; base content alone sets rules; keep protected output handling. [VERIFIED: src/Vdiff.Core/Git/TreeExporter.cs:332-368; src/Vdiff.Core/Config/ConfigLoader.cs:53-72; src/Vdiff.Core/Cli/CliApp.cs:219-231] |
| V5 Input Validation | Yes | Typed YAML, strict bounds, literal XML/text parsers, ordinal globs, sanitized diagnostics. [VERIFIED: src/Vdiff.Core/Config/ConfigLoader.cs:27-42,79-109,141-225; src/Vdiff.Core/Extraction/VcxprojReader.cs:50-74] |
| V6 Cryptography | No new primitive | D-07 reuses the schema `SHA256.HashData` pin routine; leave reference-pack hash verification unchanged. [VERIFIED: tests/Vdiff.Tests/Contract/SchemaFreezeTests.cs:53-57; .planning/phases/04-extractors/04-SECURITY.md:65-69] |

| Threat pattern | STRIDE | Verification to plan |
|---|---|---|
| Head changes hide their own diff, unsafe glob escapes or symlink manifests read external content | Tampering / Information disclosure | Head-only and working-tree config negative, tracked regular export only, input boundary and known kind tests. [VERIFIED: src/Vdiff.Core/Config/ConfigLoader.cs:53-72; src/Vdiff.Core/Git/TreeExporter.cs:30-50,371-394] |
| Manifest execution, XML external references, loading package contents | Elevation of privilege / Information disclosure | No interpreters or loaders; inert literal parser tests with synthetic non-executed code, declarations, XML DTD and expression cases. [VERIFIED: .planning/phases/05-differ/05-CONTEXT.md:21-25; src/Vdiff.Core/Extraction/VcxprojReader.cs:60-74] |
| Hostile input monopolizes comparison or leaks names in the log | Denial of service / Information disclosure | Bound bytes, rule counts and parser work; avoid unbounded regex or quadratic re-scans; reject unsupported/broken selected input without echoing raw paths, declarations or package names. Keep verification and reports public-synthetic only. [VERIFIED: src/Vdiff.Core/Config/ConfigLoader.cs:29-32,79-109,190-224; .planning/phases/04-extractors/04-SECURITY.md:35-49; tests/fixtures/README.md:3-7] |

## Sources

- **Primary (HIGH, local):** Approved Phase 05 context; requirements R2/R13–R15 and D12; roadmap Phase 05/U6; Phase 2 identity/presence decisions; Phase 3 ChangeSet decisions; Phase 4 source coverage/config, W3/W4 and WR-02. Exact code and contract sources are attached inline. [VERIFIED: docs/requirements/requirements.md:56,72-74,101-111; .planning/ROADMAP.md:248-261; docs/plans/2026-11-16-001-feat-mvp-diff-class-diagram-plan.md:89-98; .planning/phases/02-model-contract-and-fixture-harness/02-CONTEXT.md:117-154; .planning/phases/03-git-layer/03-CONTEXT.md:90-101; .planning/phases/04-extractors/04-CONTEXT.md:25-36; .planning/phases/04-extractors/04-VERIFICATION.md:258-264]
- **Primary (HIGH, observed):** Worktree `8db7e59` scratch archive, offline VSTest/Cargo/Git, five fixture report rows, direct CLI model/byte probes, and scratch Shape witness. These establish baseline behavior only, not implementation acceptance. [VERIFIED: worktree identity, offline local test output and synthetic CLI/model observations]
- **External sources:** No repository excerpts or questions sent to external services. Provider discovery did not yield local Context7 access; documentation evidence is from the tracked project or local tool help only. [VERIFIED: local GSD seam, tool discovery, and command history]

## Metadata

**Confidence breakdown:** Standard stack HIGH (existing pins and local runs); baseline architecture HIGH (read and traced); implementation patterns MEDIUM until independently exercised; fixture/coverage pitfalls HIGH (source plus executed synthetic cases).

**Research date:** 2026-12-16

**Valid until:** Recheck on changes to extractor coverage, the frozen schema, YAML contract, or the fixture inputs; otherwise use this against the dispatched revision.
