# Phase 05: Differ - Pattern Map

**Mapped:** 2026-12-16

**Files analyzed:** 38 candidate paths (36 new/modified, 2 existing goldens to verify without a presumed edit)

**Analogs found:** 38 / 38 for the file role; partial matches and behaviors without an implementation precedent are called out below.

Scope checked against `.planning/STATE.md`: Phase 5, planning. The five assignments below map the approved change → base config/export → extraction/model assembly → diff → validation path. They do not choose YAML spellings, private record shapes, or new public output fields.

## File Classification

`Existing` means tracked in this worktree. `New` paths are suggested homes, not existing symbols or locked names. Grouped fixture paths count separately.

| New/Modified File | Status | Role | Data Flow | Closest Tracked Analog | Match Quality |
|---|---|---|---|---|---|
| `src/Vdiff.Core/Config/ConfigLoader.cs` | Existing | config | file-I/O | self: `Load`, `Parse`, `Merge` | exact |
| `src/Vdiff.Core/Config/VdiffConfig.cs` | Existing | config | transform | self: `CsharpSection`, `EffectiveConfig.Defaults` | exact |
| `src/Vdiff.Core/Pipeline/TracerPipeline.cs` | Existing | service | batch | self: `Run` | exact |
| `src/Vdiff.Core/Extraction/ExtractorResult.cs` | Existing | model | transform | self: `ExtractedBase`, `ExtractedMember`, `ExtractorOutput` | exact |
| `src/Vdiff.Core/Extraction/CSharp/CSharpSyntaxModel.cs` | Existing | service | transform | self: `WalkDeclarations`, `Finish`, `Merge` | exact |
| `src/Vdiff.Core/Extraction/CSharp/CSharpSemantics.cs` | Existing | service | transform | self: `Resolve` | exact |
| `src/Vdiff.Core/Extraction/CSharp/CSharpExtractor.cs` | Existing | service | batch | self: `AddSyntaxOnlyProject`, `AddAnalysed`, `FinishSide` | exact |
| `src/Vdiff.Core/Model/ModelBuilder.cs` | Existing | service | transform | self: `Build`, `BuildMembers`, `Suffixed` | exact |
| `extractors/cpp-ts/src/extract.rs` | Existing | service | transform | self: `members_of`, `declaration_members`, `function_key` | exact |
| `src/Vdiff.Core/Diff/ModelDiffer.cs` | Existing | service | transform | self: `Diff`, `DiffType`, `Index<T>` | exact for exact-key comparison |
| `src/Vdiff.Core/Diff/PackagePinReader.cs` | New, suggested | service | file-I/O | `src/Vdiff.Core/Extraction/VcxprojReader.cs` | role-match; bounded literal XML, not package logic |
| `tests/Vdiff.Tests/Config/ConfigLoaderTests.cs` | Existing | test | transform | self: malformed YAML/value theories | exact |
| `tests/Vdiff.Tests/Config/ConfigFromBaseTreeTests.cs` | Existing | test | file-I/O | self: `RunCli` and base/head config cases | exact |
| `tests/Vdiff.Tests/Diff/ModelBuilderTests.cs` | Existing | test | transform | self: `Neutral`, `Output`, repeat-ID assertions | exact |
| `tests/Vdiff.Tests/Diff/ModelDifferTests.cs` | Existing | test | transform | self: `M`, `T`, `Model`, literal state assertions | exact |
| `tests/Vdiff.Tests/Extraction/CSharp/CSharpWalkerTests.cs` | Existing | test | batch | self: `Run`, partial/suffix/semantic cases | exact |
| `tests/Vdiff.Tests/Extraction/CppFixtureModelTests.cs` | Existing | test | batch | self: `WithModels`, rename and association cases | exact |
| `tests/Vdiff.Tests/Contract/DiffPresence.cs` | Existing | test | transform | self: `CheckSide`, `CheckPackages`, `ExpectedScore` | exact |
| `tests/Vdiff.Tests/Contract/DiffPresenceTests.cs` | Existing | test | transform | self: `Rows`, `Breaking_one_rule_reports_that_rule_and_nothing_else` | exact |
| `tests/Vdiff.Tests/Contract/SchemaFreezeTests.cs` | Existing | test | file-I/O | self: `Pins`, `LfHash` | exact |
| `tests/Vdiff.Tests/Fixtures/CommittedFixtureTests.cs` | Existing | test | batch | self: `Committed_fixtures_pass_the_expected_failure_ratchet`, `All_five_shapes_have_a_fixture` | exact for fixture run and shape checking |
| `tests/Vdiff.Tests/Diff/PackagePinReaderTests.cs` | New, suggested | test | file-I/O | `tests/Vdiff.Tests/Extraction/VcxprojReaderTests.cs` | role-match; synthetic literal reader inputs |
| `docs/schema/vdiff-diff-v1.schema.json` | Existing, prose only | config | file-I/O | self: `definitions.RenameScore.description` | exact |
| `docs/schema/README.md` | Existing | config (contract prose) | file-I/O | self: Presence rules and Edge identity | exact |
| `tests/fixtures/README.md` | Existing | config (fixture prose) | file-I/O | self: The ratchet and Golden conventions | exact |
| `tests/fixtures/rename/head/include/synthetic/shape.h` | Existing witness input | test | file-I/O | `tests/fixtures/rename/base/include/synthetic/shape.h` | exact |
| `tests/fixtures/cross-stack/base/conanfile.txt`, `tests/fixtures/cross-stack/head/conanfile.txt` | New synthetic pair; approved manifest form, file choice illustrative | test | file-I/O | tracked cross-stack `base/Directory.Packages.props` and `head/Directory.Packages.props` | partial; paired literal pin only |
| `tests/fixtures/cross-stack/fixture.yml` | Existing | config | file-I/O | `tests/fixtures/small-cpp/fixture.yml` | exact for `config:` and per-output state |
| `tests/fixtures/csharp/fixture.yml`, `tests/fixtures/extract-class/fixture.yml`, `tests/fixtures/rename/fixture.yml`, `tests/fixtures/small-cpp/fixture.yml` | Existing | config | file-I/O | each file's own `expected.diff` / `expected.summary` mapping | exact |
| `tests/fixtures/cross-stack/expected/diff.json`, `tests/fixtures/csharp/expected/diff.json`, `tests/fixtures/small-cpp/expected/diff.json` | Existing, review affected rows | test | file-I/O | each file's own canonical v1 document | exact |
| `tests/fixtures/rename/expected/diff.json`, `tests/fixtures/extract-class/expected/diff.json` | Existing, verify; retain reviewed intent | test | file-I/O | each file's own canonical v1 document | exact |

`Canonical.cs`, `ModelTypes.cs`, `ChangeSet.cs`, `TreeExporter.cs`, `CppExtractor.cs`, `OutputWriter.cs`, `FixtureConfig.cs`, `FixtureLoader.cs`, `FixtureHarness.cs` and `FixtureGoldenTests.cs` are reuse points, not required rewrites. A synthetic-only actual-output check can reuse the existing harness lifetime or the model-test pattern below. No new fixture shape, checked-in root `.visualise-diffs.yml`, renderer, schema revision, or new sidecar wire fields are implied.

## Pattern Assignments

### 1. Base config and paired pipeline ingress

**`VdiffConfig.cs` / `ConfigLoader.cs`** — copy the serialization boundary, not the existing field business rules. `VdiffConfig.cs:58–69,89–103` uses `using YamlDotNet.Serialization;`, explicit `[YamlMember(Alias = "...")]`, nullable mutable input DTOs and a separate `EffectiveConfig` record with `Defaults`. `ConfigLoader.cs:37–42,53–72,79–109` uses typed deserialization, a 64 KiB/strict UTF-8 parse guard and `YamlException` classification without printing the parser message:

```csharp
static readonly IDeserializer Yaml = new DeserializerBuilder()
    .WithNamingConvention(UnderscoredNamingConvention.Instance)
    .Build();
```

In `Load`, the base listing distinguishes missing config (defaults) from listed-but-not-written (failure) before it reads bytes. In `Merge` (`ConfigLoader.cs:141–185,190–225`), validate first, then build the effective record. Copy the range and bounded-list validation placement for the independent threshold, all-or-none weights, and known package `kind`/relative glob entries. Do not copy the CLI union behavior for the new base-only values.

**`TracerPipeline.cs`** — `Run` (`74–103,119–153,177–201`) lists both trees and gets `ListChanges`; it prioritizes both rename paths for export, loads only base config, selects regular source paths per side, and invokes each `IExtractor` on both sides. Preserve its ordering: `ExcludeParseFailures` reconciles both sides **before** `ModelBuilder.Build`, then the current `ModelDiffer.Diff(baseModel, headModel)` consumes the pair at return. Feed in the existing `changes`, validated config and side artifacts there; keep manifest I/O in the export/pipeline path, not in the model-only transform.

**Config tests** — copy `tests/Vdiff.Tests/Config/ConfigLoaderTests.cs:70–109` (`[Theory]` rows with a fixed category, position and a no-echo assertion; absent/empty defaults). For actual failures and precedence, copy `ConfigFromBaseTreeTests.RunCli` (`tests/Vdiff.Tests/Config/ConfigFromBaseTreeTests.cs:48–59,90–118`): commit base, change only head config, call `CliApp.Run`, inspect exit/stderr and the emitted JSON, not just the DTO. The applicable file is `ConfigFromBaseTreeTests.cs`, not a new CLI entry point.

### 2. Producer declarations, final keys and source coverage

**`ExtractorResult.cs` / `CSharpSyntaxModel.cs` / `CSharpExtractor.cs`** — `ExtractedBase`, `ExtractedMember`, `ExtractedType` and `ExtractorOutput` already carry neutral side data (`src/Vdiff.Core/Extraction/ExtractorResult.cs:128–176`). `CSharpSyntaxModel.WalkDeclarations` retains syntax evidence with `internal sealed record WalkedType(ExtractedType Type, BaseTypeDeclarationSyntax? Declaration);` (`36–51`); `Span(SyntaxNode)` uses `_offsets.ByteOffset` and `_offsets.Line` (`626–633`). Roslyn enriches the walked result, not a second set of member IDs. `CSharpExtractor.AddSyntaxOnlyProject`, `AddAnalysed`, `AddDegradedProject` and `FinishSide` all call `CSharpSyntaxModel.Finish` (`502–545,555–598`); capture declaration locations where both modes can carry them.

`CSharpSyntaxModel.Merge` (`101–150`) sorts by file and byte position, retains the first part's public span, and on a same-kind/key member in another part uses `members[index] = members[index] with { ... }` to union modifiers. Use the same merge point to retain **both** actual locations for a paired partial member, including a non-primary file. `TypeModel.File` is the primary file (`src/Vdiff.Core/Model/ModelTypes.cs:43–65`), not a member locator.

**`ModelBuilder.cs` / `CSharpSemantics.cs`** — copy the final-identity join already used for association `via`. `ModelBuilder.Build` associates each emitted type with its `ExtractedType` (`50–69`); `BuildMembers` (`161–190`) has the precise key handoff:

```csharp
var key = Suffixed(member.Key, member.Key, keyCounts, seenInFile, file);
finalKeys[member] = key;
members.Add(new MemberModel(key, member.Name, member.Kind, member.Access, member.Modifiers, member.Signature, member.Span));
```

Attach private locations to the emitted `(language, type ID, member key)` per side, including `#path`/`@n` results (`205–214`); do not change a public key to serve as a location or index a pre-canonical object after serialization. `ModelBuilder.Build` lines 79–96 show why this is also the W3 seam: association uses `memberKeys[member]` and a candidate index of final `types`, but the C# base branch constructs a `TypeRef` directly from `b.ResolvedId`. `CSharpSemantics.Resolve` (`src/Vdiff.Core/Extraction/CSharp/CSharpSemantics.cs:60–79`) uses `model.GetTypeInfo(syntax.Type, token).Type`, collapses written syntax, and filters against plain walked IDs collected by `CSharpExtractor` (`749–753,761–772`). Keep symbol/declaration evidence through partial merge and resolve it against surviving **final** types. Copy `BaseResolver.Resolve` (`src/Vdiff.Core/Model/BaseResolver.cs:44–71`) only for the shape of the invariant (unique final candidate → `new TypeRef(match.Language, match.Id)`, otherwise null), not its C++ name heuristic. Preserve `to_name` for ambiguity/exclusion; assert endpoint membership on each produced model before diffing.

**`extractors/cpp-ts/src/extract.rs`** — `use crate::protocol::{MemberInfo, TypeInfo};` and `use tree_sitter::{Node, ParseOptions, Parser, Tree};` are the imports to follow (`3–7`). `members_of` strips template args and qualifiers from the owner (`384–398`); `is_macro_call` checks type, owner, destructor and operator cases (`405–422`). `member_items` and `template_member` route declaration/definition nodes to `declaration_members` (`450–481`); the template path currently does **not** pass owner. Classify at a declaration-aware point, not by changing every `resolve` callable or treating every owner-spelled token as a constructor. Keep the existing key/signature paths:

```rust
let key = function_key(&name, node, src);
return Some(Resolved { name, key, kind: "method" });
```

That is the **current** callable result (`695–696`), not the kind to copy for a constructor. `function_key` (`657–670`) preserves written parameters and trailing cv-qualifiers; `declaration_members` (`561–571,579–602`) derives the signature without the implementation body/initializer list and passes the existing key to `member`. The colocated `harden_constructors_destructors_and_operators_stay_members` and `harden_constructors_of_a_nested_scoped_or_templated_class_stay_members` (`1418–1447`) currently assert `method` even for constructors. Copy their literal `<access> <kind> <key>` assertions (`855–858`) and assert unchanged signature/key, with destructor/operator controls.

**Producer witnesses** — `tests/Vdiff.Tests/Diff/ModelBuilderTests.cs:29–58` builds neutral two-language/duplicate inputs without spawning Git. `CSharpWalkerTests.Run` / `WalkProject` and the cases at `tests/Vdiff.Tests/Extraction/CSharp/CSharpWalkerTests.cs:25–85,298–325` show split declarations, repeated IDs and a resolved **plain** base; combine those test shapes for a real suffixed success and unresolved control, not just a synthetic `ResolvedId`. `CSharpAssociationEdgeTests` is a class in `tests/Vdiff.Tests/Extraction/AssociationEdgeTests.cs:199–204,238–262`, not a file; its `Head` helper is another real semantic seam. `tests/Vdiff.Tests/Extraction/CSharp/CSharpSpanTests.cs:22–27,48–67` supplies an independent byte/line check.

**C++ coverage witness** — `CppExtractor` reads only `side.Paths` and maps member spans and kind from the sidecar (`src/Vdiff.Core/Extraction/CppExtractor.cs:63–74,175–189`); `member_items` visits the class body. Reuse `CppFixtureModelTests.WithModels` (`tests/Vdiff.Tests/Extraction/CppFixtureModelTests.cs:23–39,92–125`) to inspect real models for the constructor, a class defined in a changed `.cpp`, and the unchanged-header/out-of-line negative. In the existing rename fixture, `base/include/synthetic/shape.h` and `head/include/synthetic/shape.h` are currently identical (both class at lines 5–8). Use the researched head comment witness outside the declarations to supply `Shape` on both sides; do not broaden production coverage or invent the target in `ModelDiffer`.

### 3. Pure differ and edge identity

**`ModelDiffer.cs`** — copy its local import boundary (`using Vdiff.Core.Model;`), `TypeKey` and `Index<T>` (`src/Vdiff.Core/Diff/ModelDiffer.cs:1–4,96,188–201`). `Index<T>` iterates canonical order and `TryAdd`s into an ordinal dictionary. Consume exact `(language, id)` and member `Key` matches first; keep `DiffType`'s before/after record construction and type modification driven by bases or listed members (`98–160`). Use accepted same-language/kind reciprocal unique rename pairs only for unmatched types; use unique name-independent compatible signatures for unmatched members within a matched type. Take key/signature grammar from `CSharpSyntaxModel.Method` / `Constructor` (`431–461`) and Rust `function_key` above, not string-replacing the member name. Keep the existing warnings, summary ownership and `Canonical.Canonicalise` return (`66–93`); zero counts and empty edge/package lists there are tracer placeholders, not semantics.

**Hunk evidence** — `src/Vdiff.Core/Git/ChangeSet.cs:23–44,56–81` already supplies:

```csharp
public string BasePath => OldPath ?? Path;
public sealed record Hunk(int OldStart, int OldCount, int NewStart, int NewCount);
```

`HunksFor(ChangeEntry)` joins on both blob IDs; pair old ranges with `BasePath`/base declaration span, new ranges with `Path`/head span. Positive-count overlap on either side is the fallback after structural checks; same-number lines in another partial file and zero-count sides do not qualify. `GitObjectReader.HunkArguments` keeps `-U0`, `-w`, `--ignore-blank-lines` (`src/Vdiff.Core/Git/GitObjectReader.cs:519–529`), and `RenameThreshold = "-M50%"` (`124`) is unrelated to the type score. Use `tests/Vdiff.Tests/Git/HunkTests.cs:227–275` for independent raw Git assertions (e.g. `new Hunk(3, 0, 4, 1)` for insertion), and `ModelDifferTests` helpers/structural assertions (`tests/Vdiff.Tests/Diff/ModelDifferTests.cs:11–38,58–69`) for focused precedence, wrong-location, tie and state/count tests.

**Edge join** — `src/Vdiff.Core/Model/Canonical.cs:15–24,129–147` is the exact identity, not `EdgeModel` record equality:

```csharp
var c = string.CompareOrdinal(x.Kind, y.Kind);
c = c != 0 ? c : string.CompareOrdinal(x.From.Language, y.From.Language);
c = c != 0 ? c : string.CompareOrdinal(x.From.Id, y.From.Id);
c = c != 0 ? c : string.CompareOrdinal(x.ToName, y.ToName);
return c != 0 ? c : CompareAbsentFirst(x.Via, y.Via);
```

Apply the accepted rename map to base `From` and resolved `To` before joining; retain whether an endpoint mapped. Leave `ToName` and `Via` intact. The state table is in `docs/schema/README.md:332–353`: joined key with changed resolution → `modified`, side targets only; otherwise joined → `renamed` if an endpoint mapped, `unchanged` count-only if not; one-sided keys → added/removed. Copy canonical-first dedup from `ModelDiffer.Index`, using the full edge order for deterministic tie breaks and edge identity for grouping, including after remap. `CppFixtureModelTests`' exact association assertion (`110–125`) is a producer pattern, not a diff-state oracle.

### 4. Literal package inventory from exported files

**New reader and focused tests** — `src/Vdiff.Core/Extraction/VcxprojReader.cs:1–4,24–25,49–74` is the closest local file reader. Use its `System.Xml` / `System.Xml.Linq` imports, bounded stream and safe parsing settings:

```csharp
DtdProcessing = DtdProcessing.Prohibit,
XmlResolver = null,
MaxCharactersInDocument = MaxProjectBytes,
IgnoreComments = true,
IgnoreProcessingInstructions = true,
```

`ReadProject` checks file size then opens `File.OpenRead` → `XmlReader.Create` → `XDocument.Load`. Copy the reader pattern for literal `PackageVersion`, versioned `PackageReference` and `packages.config` entries, **not** `.vcxproj` selection or its skip-and-count result. There is also bounded `CsprojEvaluator.Load` (`src/Vdiff.Core/Extraction/CSharp/CsprojEvaluator.cs:444–472`); do not call the project evaluator to interpret target manifests. For Conan only the approved literal forms of `requires`, `self.requires(...)` and `[requires]` are in scope. No tracked Conan lexer/parser to copy: follow the researched literal-only, bounded text boundary. No manifest execution, imports/expansion, restore, resolver or `conan.lock` read in the pin reader. The value is the text after `name/`, retaining channel/range and excluding `#revision`; don't split a quoted `#` as though it were a Python comment.

**Selection and failure** — copy `CppExtractor.GlobMatcher` (`src/Vdiff.Core/Extraction/CppExtractor.cs:106–121`) for `new Matcher(StringComparison.Ordinal)` / `AddInclude(ScopeFilter.Normalise(glob))`, not `side.Paths` or extension filtering. The top-level `ExportResult` record (`src/Vdiff.Core/Git/TreeExporter.cs:32–50`) exposes `Root`, `Written`, `Skipped`; `TreeExporter.Judge` (`371–399`) refuses links/gitlinks and bad paths. Follow `ConfigLoader.Load`'s listing-vs-written distinction for both inventories; a manifest-only commit and a relevant unchanged declaration must be seen, while no rules means no manifest reader activity. `TreeExporter.Tier` (`270–293`) is export priority, not an allow-list or evidence that an unexported match was absent.

The owner-confirmed policy is **fail closed** for unreadable selected inputs or different literal versions sharing one public name. Use the fixed `VdiffException` → exit 1 boundary, without printing paths, versions or parser exception text. Do not copy the XML reader's skip return, pick a first conflicting pin, or turn a skipped input into a removal. The output record is already `PackageDiff(string Name, string State, string? OldVersion, string? NewVersion)` (`src/Vdiff.Core/Model/ModelTypes.cs:119–123`), with canonical name/state order (`src/Vdiff.Core/Model/Canonical.cs:45–51,149–154`).

**Package witnesses** — `tests/Vdiff.Tests/Extraction/VcxprojReaderTests.cs:11–43` supplies the temporary exported-tree/read pattern (including XML namespace input); use literal expected pins and fail-closed negatives. Reuse `ConfigFromBaseTreeTests.RunCli` for a **package-only** two-commit check with direct `diff.json` assertions (including no rules, head ignored, and safe failure). The cross-stack fixture has tracked `tests/fixtures/cross-stack/base/Directory.Packages.props:4` and `tests/fixtures/cross-stack/head/Directory.Packages.props:4` as one-file-per-side pinned declarations, not parser implementations; mirror that layout for the new Conan pair. Rules belong in `tests/fixtures/cross-stack/fixture.yml` under `config:`, following `tests/fixtures/small-cpp/fixture.yml:3–5`. `FixtureFile.Config` is already `VdiffConfig?` (`tests/Vdiff.Tests/Fixtures/FixtureConfig.cs:12–21`), strictly deserialized by `FixtureLoader.Load` (`tests/Vdiff.Tests/Fixtures/FixtureLoader.cs:28–30,54–61`); `FixtureHarness.ConfigFileBytes` and `BuildSyntheticRepo` (`tests/Vdiff.Tests/Fixtures/FixtureHarness.cs:38–93`) write that config as a real base-tree file. No duplicate package configuration loader.

### 5. Independent contract oracle, schema prose pin and exact fixture gate

**`DiffPresence.cs` / `DiffPresenceTests.cs`** — `CheckTypes` (`tests/Vdiff.Tests/Contract/DiffPresence.cs:24–54`) currently tests only required `base_file`/`head_file`. Copy the **bidirectional** `CheckSide` pattern (`99–107`) for forbidden absent sides too:

```csharp
if (present != exists)
{
    problems.Add($"member-presence: {who} in state {state}: {field}_{side} must be {Needed(exists)}");
}
```

Use the `type-files` rule tag and add single-defect absence/presence mutations in `DiffPresenceTests.Rows` (`tests/Vdiff.Tests/Contract/DiffPresenceTests.cs:45–54,109–119,206–216`), where `Assert.Single` rules out unrelated failures. `ExpectedScore` (`DiffPresence.cs:56–78`) already independently recomputes from emitted `RenameScore` facts. Retain a pinned default oracle and pass explicitly expected profile values for override runs; no call to the production scorer. Test inconsistent Jaccard evidence, wrong score and below-threshold evidence. `CheckPackages`, `CheckEdges` and `CheckCounts` (`110–207`) provide existing independent side/unique-identity/listed-count checks; unchanged counts need model/fixture evidence, since unchanged rows are not listed.

**Schema/doc pin** — in `docs/schema/vdiff-diff-v1.schema.json:260–284`, only `definitions.RenameScore.description` (line 262) is approved to change. In `docs/schema/README.md:77–79`, distinguish default profile from effective settings. Verify parsed schema trees are equal after removing that one description; no change to the required list, `score_milli` bounds, or type-file schema keywords. `SchemaFreezeTests.Pins`/`Schema_file_matches_its_frozen_hash` (`tests/Vdiff.Tests/Contract/SchemaFreezeTests.cs:16–37`) uses this exact routine (`61–62`); re-pin only `DiffSchemaSha256`:

```csharp
static string LfHash(string text) =>
    Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.Replace("\r\n", "\n", StringComparison.Ordinal))));
```

**`CommittedFixtureTests.cs` and fixture data** — the current `[Collection("sidecar")]` test calls `FixtureHarness.RunAll` and checks only nonempty outcomes and `!o.Passed` (`tests/Vdiff.Tests/Fixtures/CommittedFixtureTests.cs:11–28`). Copy its separate set comparison against `Shapes.All` (`45–63`) for the independent diff-only check: five distinct shapes, exactly one `diff` row per shape, all `GREEN`/`matches`. In `FixtureHarness.Evaluate` (`tests/Vdiff.Tests/Fixtures/FixtureHarness.cs:141–170`), soundness and schema validation precede the actual byte verdict:

```csharp
var matched = golden is not null && actual is not null && golden.AsSpan().SequenceEqual(actual);
var check = new OutputCheck(toolSucceeded, goldenPresent, outputPresent, schemaValid, matched);
var verdict = Ratchet.Evaluate(output.State, output.Due, check);
```

`Ratchet.Evaluate` (`tests/Vdiff.Tests/Fixtures/Ratchet.cs:52–59`) returns `Passed = true` for a mismatching pending output; only `Green when check.Matched` yields `GREEN`/`matches`. `FixtureReport.Render` / `WriteIfRequested` (`tests/Vdiff.Tests/Fixtures/FixtureReport.cs:15–32,38–52`) is the tracked report source. Use a fresh absolute report path, unset `VDIFF_FIXTURE_ACCEPT`, and require exit 0 **and** nonzero executed tests per `05-VALIDATION.md`. Do not tie success to the pending summary rows.

**Check the actual artifact separately.** `FixtureHarness.SchemaGate` calls `SchemaSupport.ValidateOutputs` (`tests/Vdiff.Tests/Contract/SchemaSupport.cs:75–96`); it does not call `DiffPresence`. `FixtureGoldenTests.Golden_diff_validates_round_trips_and_keeps_the_presence_rules` (`tests/Vdiff.Tests/Fixtures/FixtureGoldenTests.cs:55–80`) validates **expected** bytes. Copy its strict UTF-8 / snake_case deserialize / `DiffPresence.Problems` pattern for actual CLI bytes while the output directory exists. `FixtureHarness.RunSynthetic` returns a `Run` record after a `using (repo)` scope (`180–207`); don't read its temp output afterward. `CppFixtureModelTests.WithModels` and `CSharpFixtureModelTests.WithModels` (`tests/Vdiff.Tests/Extraction/CSharp/CSharpFixtureModelTests.cs:22–40`) demonstrate reading while alive. `FixtureGoldenTests.The_rename_fixture_moves_its_header_as_a_git_rename_pair` (`101–120`) independently checks Git's pairing, not the model or type score.

**Per-shape review anchors** — use these tracked expected documents as intent; review against source/Git evidence rather than accepting generated files:

| Existing `expected/diff.json` | Anchor and intended verification |
|---|---|
| `tests/fixtures/small-cpp/expected/diff.json` | Lines 102–120: review `paint()` → `show()` as a unique member rename and keep `width() const` body-only. |
| `tests/fixtures/csharp/expected/diff.json` | Lines 117–146,188–190: review `Cancel(int id)` → `Refund(int id)` and retain `Submit(Order order)` body-only and resolved `Document`. Not a split-partial/W3 witness. |
| `tests/fixtures/cross-stack/expected/diff.json` | Lines 33–36,120–130: retain `Synthetic.Telemetry` `1.2.0` → `1.3.0` and `Refresh()`; review the new Conan row alongside them. |
| `tests/fixtures/rename/expected/diff.json` | Lines 35–70,83–95: `Circle` → `Disc`, independent default `500 × 3 / 6 + 200 + 200 + 100 = 750`, constructor keys unchanged, resolved `Shape` edge with mapped source. Verify rather than weaken these rows. |
| `tests/fixtures/extract-class/expected/diff.json` | Lines 93–111,131–134: keep `print()` body-only and the added `Formatter` association `via: formatter`; moved members across owners are not renames. |

For each shape's `fixture.yml`, copy its existing `expected.diff` stanza and advance only `diff.state` after independently reviewed byte equality. `tests/fixtures/README.md:71–101,103–112,145–148` describes the ratchet/accept mode and contains obsolete blanket coverage/pending statements; update phase-specific prose, not summary files or generic ratchet rules. Accept mode can write both outputs (`FixtureHarness.RunSynthetic:189–203`) and then fails the run (`RunAll:352–359`); it is not acceptance evidence.

## Shared Patterns

- **Local trust and errors, not authentication:** no auth surface is touched. Use exported, bounded inputs; `CliApp` catches `VdiffException` at `src/Vdiff.Core/Cli/CliApp.cs:252–255` and `Fail` writes one prefixed LF-terminated message and returns 1 (`299–303`). Wrap expected manifest read/parse failures in a fixed diagnostic before they reach the generic I/O catch. Existing protected `WriteAll` placement (`219–225`) remains after successful assembly.
- **Deterministic output:** use ordinal comparisons, one existing canonical order (`src/Vdiff.Core/Model/Canonical.cs:40–51`) and `OutputWriter.Serialize` (`src/Vdiff.Core/Output/OutputWriter.cs:33–59,89–95`): snake_case, omitted nulls, UTF-8 without BOM and a final LF. Follow `ModelDifferTests.Permutations` (`40–55`) for input-order independence; compare raw bytes, not reserialized or newline-normalized actual output. The schema **hash** alone normalizes CRLF.
- **Positive and negative real witnesses:** use the existing two-commit test seams rather than mocked decisions. `SidecarFixture` (`tests/Vdiff.Tests/Support/SidecarFixture.cs:6–19,26–49`) rebuilds the locked release executable for the sidecar collection; Cargo unit tests alone do not. `TestReferencePacks.Initialize` (`tests/Vdiff.Tests/Support/TestReferencePacks.cs:8–41`) provides the hermetic C# default when no cache is configured. Keep the independent package-only, body-only, rename and fixture checks from the validation plan.

## No Analog Found

| Behavior within candidate file | Role | Data Flow | Gap / planner reference |
|---|---|---|---|
| Conan literal parser and Conan fixture syntax | service / test | file-I/O | No tracked parser or fixture for those forms. Copy only XML reader confinement and two-sided fixture layout; use the approved research for the literal grammar and safe failure policy. |
| Reciprocal type/member rename selection, side-specific body classification, renamed edge matching | service | transform | `ModelDiffer` provides exact matching and ordering only, not these algorithms. Use the approved rules with the tracked Git, declaration and edge-identity primitives above. |
| Exact five-diff acceptance as an independent predicate | test | batch | Existing outcome/byte primitives are reusable; the current general ratchet assertion does not require the exact five green diff results or presence validation of actual bytes. |

## Metadata

- **Analog search scope:** `src/Vdiff.Core`, `extractors/cpp-ts/src`, `tests/Vdiff.Tests`, `tests/fixtures`, `docs/schema`.
- **Files scanned:** 62 tracked candidate/evidence paths checked with `git ls-files`; excerpts taken from the closest integration seams above.
- **Pattern extraction date:** 2026-12-16. Mapping only; no source, fixture, or schema edits or test execution.
