# Phase 4: Extractors - Pattern Map

**Mapped:** 2026-12-08
**Files analyzed:** 27 new or modified
**Analogs found:** 25 / 27 (all analog paths verified git-tracked; line numbers are from the current branch)

Scope reminder: public repo (D15), synthetic fixtures only. Per RESEARCH Pitfall 16, a foundation plan (config loader, extractor seam, language-routing scope, language-keyed builder, 999.2) lands first; U3, U4 and U5 then run in parallel on top of it. Each file below names its owner.

## File Classification

| New/Modified File | Role | Data Flow | Closest Analog | Match |
|---|---|---|---|---|
| `src/Vdiff.Core/Config/VdiffConfig.cs` + `ConfigLoader.cs` (new) | config / utility | file-I/O, transform | `tests/Vdiff.Tests/Fixtures/FixtureLoader.cs` + `FixtureConfig.cs` | exact |
| `src/Vdiff.Core/Config/DefaultExclusions.cs` (new) | utility | transform | `src/Vdiff.Core/Scope/ScopeFilter.cs` | role-match |
| `src/Vdiff.Core/Scope/ScopeFilter.cs` (modify) | utility | request-response | itself | exact |
| `src/Vdiff.Core/Extraction/IExtractor.cs` (new seam) | service interface | batch | `src/Vdiff.Core/Pipeline/TracerPipeline.cs` `BuildSide` | partial |
| `src/Vdiff.Core/Extraction/CppExtractor.cs` (new) | service | batch (subprocess) | `src/Vdiff.Core/Extraction/CppSidecar.cs` + `TracerPipeline.BuildSide` | exact |
| `src/Vdiff.Core/Extraction/CppSidecar.cs` (modify: `clr`, `managed`, `features`) | service | request-response | itself | exact |
| `src/Vdiff.Core/Extraction/VcxprojReader.cs` (new) | utility | file-I/O | `FixtureLoader` size cap / strict read; XML rules from RESEARCH | partial |
| `src/Vdiff.Core/Extraction/CSharp/CsprojEvaluator.cs` (new) | utility | transform | `ScopeFilter` (Matcher use) | partial |
| `src/Vdiff.Core/Extraction/CSharp/ReferencePacks.cs` (new) | service | request-response (HTTP) | `src/Vdiff.Core/Ado/AdoPullRequestClient.cs` | role-match |
| `src/Vdiff.Core/Extraction/CSharp/CSharpExtractor.cs`, `CSharpSyntaxModel.cs` (new) | service | transform | `ModelBuilder.cs` (output shape) | role-match |
| `src/Vdiff.Core/Model/ModelBuilder.cs` (modify) | service | transform | itself | exact |
| `src/Vdiff.Core/Model/AssociationResolver.cs` (new, D-11/D-13) | utility | transform | `src/Vdiff.Core/Model/BaseResolver.cs` | exact |
| `src/Vdiff.Core/Model/ExclusionReasons.cs` (modify, 999.2) | utility | n/a | itself | exact |
| `src/Vdiff.Core/Pipeline/TracerPipeline.cs` (modify) | orchestration | batch | itself | exact |
| `src/Vdiff.Core/Pipeline/Exclusions.cs` (modify: scope decision) | utility | transform | itself | exact |
| `src/Vdiff.Core/Cli/CliApp.cs`, `CliOptions.cs` (modify, WR-06) | controller | request-response | themselves | exact |
| `extractors/cpp-ts/src/clr.rs` (new) | utility | transform | `extractors/cpp-ts/src/blank.rs` | exact |
| `extractors/cpp-ts/src/extract.rs`, `protocol.rs`, `main.rs` (modify) | service | transform | themselves | exact |
| `tests/Vdiff.Tests/Config/ConfigLoaderTests.cs` etc. (new) | test | request-response | `tests/Vdiff.Tests/Extraction/BlankingEndToEndTests.cs` | role-match |
| `tests/Vdiff.Tests/Extraction/CSharp/*Tests.cs`, `CppCliLaneTests.cs` (new) | test | transform | `tests/Vdiff.Tests/Diff/ModelBuilderTests.cs` | exact |
| `tests/Vdiff.Tests/Fixtures/FixtureConfig.cs`, `FixtureHarness.cs` (modify) | test support | file-I/O | themselves | exact |
| `docs/spikes/S3-csharp-semantic-local.md` + doc lifts | docs | n/a | existing `docs/spikes/*` (planner to open) | role-match |
| `docs/schema/README.md` Grammar additions | docs | n/a | existing Identity / Grammar section | exact |

## Pattern Assignments

### `Config/ConfigLoader.cs` (config, file-I/O) - Foundation plan

**Analog:** `tests/Vdiff.Tests/Fixtures/FixtureLoader.cs`

Strict deserialiser, size cap, fixed messages (lines 19-30, 47-61):
```csharp
public const int MaxFixtureFileBytes = 65536;
static readonly IDeserializer Yaml = new DeserializerBuilder()
    .WithNamingConvention(UnderscoredNamingConvention.Instance)
    .Build();            // no IgnoreUnmatchedProperties(): unknown key must fail (D-04)

if (yamlInfo.Length > MaxFixtureFileBytes) throw new FixtureException("fixture.yml is larger than 64 KiB", null);
var bytes = File.ReadAllBytes(yamlPath);
try { file = Yaml.Deserialize<FixtureFile?>(new UTF8Encoding(false, true).GetString(bytes)); }
catch (Exception e) when (e is YamlException or DecoderFallbackException or InvalidOperationException)
{ throw new FixtureException("fixture.yml is not valid for the fixture format", Detail(e.Message)); }
```
Adapt: throw `VdiffException` (`src/Vdiff.Core/VdiffException.cs`) with a fixed message and line/column only, never file text. Link/reparse check: copy `IsLink` (line 150). POCO shape: copy `FixtureConfig.cs` lines 21-26 (`List<string>? Include`, `Blank`) and extend with the proposed keys.
Move YamlDotNet 18.1.0 into `Vdiff.Core.csproj`; make `FixtureSettings` map to the Core type (research Wave 0).

**Caps and identifier rule (one enforcement point):** `src/Vdiff.Core/Cli/CliOptions.cs` lines 144-168, reuse `MaxBlankNames` (256), `MaxBlankNameLength`, `MaxGlobLength` (512). Known bug WR-06: line 189 `"^[A-Za-z_][A-Za-z0-9_]*$"` lets a trailing LF through. Fix by moving the check to a shared helper using `\z` or a char loop, and call it from both the CLI and the loader:
```csharp
[GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant)]   // CliOptions.cs:189 -> change to \z
```
Union rule (D-05): file values first, then CLI values, `Distinct(StringComparer.Ordinal)`.

**Base-tree read (D-03, three cases):** place after the base export in `TracerPipeline.Run` (after line 64): not in `baseListing.Entries` -> defaults plus a stdout run note; in listing but absent from `baseExport.Written` -> exit 1; written -> read at most 64 KiB from `Path.Combine(baseExport.Root, ".visualise-diffs.yml")`.

### `Scope/ScopeFilter.cs` and `Pipeline/Exclusions.cs` (modify) - Foundation plan

**Analog:** current `ScopeFilter.cs`, lines 13-48 (C++ extension set, case-sensitive ordinal `Matcher`, "null matcher means no include" guard):
```csharp
_matcher = new Matcher(StringComparison.Ordinal);      // explicit: default Matcher is case-insensitive (C37)
...
public bool IsInScope(string path) {
    if (string.IsNullOrEmpty(path) || !Extensions.Contains(Path.GetExtension(path))) return false;
    return _matcher is null || _matcher.Match(path).HasMatches;
}
```
Widen in place (do not add a parallel class): the extension set becomes a language router (`.cs` -> csharp; C++ set -> cpp or cpp-cli), the decision carries a reason and per-rule counters, and `Normalise` (lines 51-65) is reused for config `include`/`exclude`/default-exclusion globs. `IsInScope(string)` has callers in `TracerPipeline.cs` (lines 79, 84, 96, 189), `Exclusions.cs` (lines 38-55) and `CliApp.cs` 232-233; keep a bool overload so those stay one enforcement point. Scope must now be built inside `Run` after the base export (config read), so `CliApp.cs:200` (`new ScopeFilter(options.Include)`) moves and `PipelineResult` must return the effective scope or counts for `CliApp.cs:232-237`.

**Run-note pattern** (fixed text, numbers only, LF): `CliApp.cs:85-88`
```csharp
internal static string OutsideScopeLine(int baseCount, int headCount) =>
    string.Create(CultureInfo.InvariantCulture,
        $"vdiff: {baseCount + headCount} file(s) outside the analysed scope were not exported (base {baseCount}, head {headCount})\n");
```
Copy for `config: none found in the base tree, defaults applied` and per-rule default-exclusion counts. Excluded files are counted here, never listed as `unmodelled`.

### `Extraction/IExtractor.cs` + `CppExtractor.cs` (seam, batch) - Foundation (seam) + U3

**Analog:** `TracerPipeline.BuildSide` (lines 237-256) and `SelectWithinBudget` (141-168):
```csharp
var inputs = new List<SidecarInput>();
foreach (var path in acceptedPaths) {
    var full = Path.Combine(export.Root, path.Replace('/', Path.DirectorySeparatorChar));
    inputs.Add(new SidecarInput(path, File.ReadAllBytes(full)));
}
var response = CppSidecar.Extract(inputs, blank, command, limits);   // called even with no files: versions always present (ADR-001)
return (ModelBuilder.Build(response, unmodelled, blank), response);
```
`CppExtractor` is this block lifted behind the seam. `TracerPipeline` then iterates extractors and builds `RunMeta.Extractors` from each (today hard-coded at lines 113-124: `new ExtractorRun("cpp-ts", [new ToolVersion("tree-sitter", ...)])`). Keep the unmodelled-merge helpers (`MergeByPath` 219-231, `BudgetExclusions` 175-216) as the one place for pre-extraction exclusions.

### `Extraction/CppSidecar.cs` (modify: clr flag, managed marker, features) - U5

**Analog:** itself. Records at lines 46-87 are the response mirror; unknown JSON properties are ignored (lines 109-114, `SnakeCaseLower`). Add (all additive, schema strings stay `v0`, `Vdiff.FakeSidecar` unchanged):
```csharp
public sealed record SidecarType { ... public string? Managed { get; init; } }     // marker from clr.rs
public sealed record SidecarResponse { ... public IReadOnlyList<string>? Features { get; init; } }
```
Request gains per-file `clr: true`. Fail closed (fixed message, no content) when a `clr` file was sent and `features` lacks `"clr"`. Status check precedent: `CppSidecar.cs:255` (`file.Status is not ("ok" or "timeout" or "error")`). Limits and env overrides: lines 11-41 (`SidecarLimits.FromEnvironment`) are the pattern for any new `VDIFF_*` budget variable (soft/hard extraction budget, Pitfall 15).

### `extractors/cpp-ts/src/clr.rs` (new, transform) - U5

**Analog:** `extractors/cpp-ts/src/blank.rs`. Same contract: in-place or copy, length-preserving, byte-based, ASCII-only matching, preprocessor lines untouched:
```rust
fn is_id(c: u8) -> bool { c.is_ascii_alphanumeric() || c == b'_' }
pub fn blank(src: &mut [u8], macros: &[String]) {
    ...
    let first = src[line_start..line_end].iter().find(|&&b| b != b' ' && b != b'\t').copied();
    if first != Some(b'#') { for m in macros { blank_in_line(src, line_start, line_end, m.as_bytes()); } }
```
Wire in `main.rs::process_file` (lines 26-54): today `blank::blank(&mut bytes, macros)` then `parse_bounded(parser, &bytes, ...)` then `extract_with_skips(root, &bytes)`. For a `clr` file: keep `bytes` (post-blanking) as the text source, make `let mut parse_copy = bytes.clone(); clr::normalise(&mut parse_copy)`, parse `parse_copy`, but cut names and signatures from `bytes` (Pitfall 2: golden keeps `gcroot<System::Object^> payload`). Error-node accounting for unmodelled constructs mirrors `error_nodes: count_error_nodes(root) + skipped` (line 43). Unit tests: follow `blank.rs` `#[cfg(test)]` style (e.g. line 209 `blanking_twice_gives_the_same_bytes_as_blanking_once`). Request parsing for the new `clr` file key: `protocol.rs` `HeaderFile` (lines 49-53) and `Response`/`TypeInfo` (135-166, add `managed: Option<&'static str>` with `skip_serializing_if`, and `features`). Rejection messages are `&'static str` only (T-01-27); keep that.

### `Model/ModelBuilder.cs` (modify: all languages, language-keyed ids, labels, 999.2) - Foundation

**Analog:** itself. Hard-coded points to widen:
- `ModelBuilder.cs:34-39` one-sided `timeout`/`error` entries (999.2): replace with the two-pass exclusion done in the pipeline (path failed on either side removed from both models, listed in both with side-coded reason). `ModelBuilder.Build(response, unmodelled, macros)` should receive the failure paths via `unmodelled`, as `Exclusions` already does.
- `:47-55` id counting uses `type.Kind + " " + Fqn(type)`: key by `(Language, Id)` (Pitfall 14). `Suffixed` (159-168) and `Describe` (151-153) stay.
- `:72` `Languages.Cpp` fixed, `:102,107` `Modes.SyntaxOnly` fixed: take language and mode from the extractor result; `LanguageExtraction` / `ModelFileEntry` ctor shapes are in `ModelTypes.cs:78-89`.
- `:85-93` base-edge emission:
```csharp
var edges = types.SelectMany(type => type.Bases.Select(written => new EdgeModel(
    EdgeKinds.Base, new TypeRef(type.Language, type.Id),
    BaseResolver.Resolve(written, type, types), written, null))).ToList();
```
Add association edges in the same pass via the new resolver. Existing test seam to extend: `ModelBuilderTests.cs` helpers lines 15-27 (hand-built `SidecarResponse`).

### `Model/AssociationResolver.cs` (new; D-11 amended, D-13) - Foundation

**Analog:** `Model/BaseResolver.cs` (lines 12-72). Reuse `BaseResolver.Strip` and the same-language exact-then-`::`-suffix rule:
```csharp
var sameLanguage = candidates.Where(c => string.Equals(c.Language, from.Language, StringComparison.Ordinal));
var exact = sameLanguage.Where(c => string.Equals(c.Fqn, name, StringComparison.Ordinal)).Take(2).ToList();
...
if (match is null || string.Equals(match.Id, from.Id, StringComparison.Ordinal)) return null;
return new TypeRef(match.Language, match.Id);
```
Differences from the base path (decided, not research text): per the amended D-11 and D-13, a null result emits NO edge (base edges keep an edge with no `to`). `EdgeModel` for association is `new EdgeModel(EdgeKinds.Association, from, to, toName, Via: memberKey)` (`ModelTypes.cs:75`, `Via` present only on association). Strip `gcroot<...>` wrapper and `^`/`*`/`&`/`const` from member type text before resolving; unresolved (e.g. `System::Object`) yields nothing. Goldens: `tests/fixtures/cross-stack/expected/diff.json` (zero edges) and `extract-class/expected/diff.json` (`Report -> Formatter via formatter`). Note: `BaseResolver`'s doc comment already anticipates the Roslyn extractor setting `to` from symbols; for C# semantic mode do that for association too, but keep ids syntax-derived (Pattern 3).

### `Model/ExclusionReasons.cs` (modify, 999.2) - Foundation

**Analog:** itself (lines 12-23). Add `head-parse-timeout` / `base-parse-error` / `both-...` via the existing `Code(side, reason)`; update the doc comment (lines 7-8) that says parse reasons are "never side-coded". Update the six-row reason theory in `tests/Vdiff.Tests/Diff/ModelDifferTests.cs` (RESEARCH cites plan 03-07). `ModelDiffer.cs:88` already raises the warning for any side-coded reason.

### `Extraction/CSharp/ReferencePacks.cs` (service, HTTP) - U4

**Analog:** `src/Vdiff.Core/Ado/AdoPullRequestClient.cs`. Copy: injected `HttpMessageHandler` (borrowed, not owned), no redirect, no cookies, fixed timeout and body cap, fixed-text failures that never echo URL/body:
```csharp
public static HttpMessageHandler CreateDefaultHandler() =>
    new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false };
readonly HttpMessageHandler _handler;
public AdoPullRequestClient(HttpMessageHandler handler) { ArgumentNullException.ThrowIfNull(handler); _handler = handler; }
public const int TimeoutSeconds = 30;
public const int MaxBodyBytes = 2 * 1024 * 1024;       // raise for nupkgs; keep a cap
public static string LookupFailedMessage(int? status) => "..." + (status is {} code ? $" (HTTP {code})" : "") + "; ...";
```
Differences: no `Authorization` header at all, one fixed host, SHA-512 verify before cache publish, ZipArchive whitelist extraction with containment and size caps, atomic rename. A pack failure is a per-project fallback reason `reference-pack-unavailable`, not a thrown run failure. Tests: `tests/Vdiff.Tests/Support/FakeAdoHandler.cs` is the fake-handler pattern; add a sibling fake for nupkg bytes.

### `Extraction/CSharp/CSharpExtractor.cs`, `CSharpSyntaxModel.cs` (service, transform) - U4

**Analog (output shape):** `ModelBuilder.BuildMembers` (lines 116-148) and `SidecarMember` / `SidecarType` field set (`CppSidecar.cs:46-70`). The simplest low-risk shape is to emit the same intermediate `SidecarType`/`SidecarMember`-like records (kind, name, scope, access, key, signature, byte/line spans) from the syntax walker so one `ModelBuilder` path (id counting, `#path` suffix, canonical order) serves all languages. Total-order sorting there (lines 62-67, 129-135) is the determinism rule to keep. Roslyn code itself has no in-repo analog: use RESEARCH "Code Examples" (compilation, declaration-level share, UTF-16 to byte offset table) and Pattern 3 (syntax walker owns ids/keys/signatures; semantics only set base/association `to` and the unresolved count). Goldens pinning C# text: `tests/fixtures/csharp/expected/diff.json`, `tests/fixtures/cross-stack/expected/diff.json`.

### `Extraction/CSharp/CsprojEvaluator.cs`, `Extraction/VcxprojReader.cs` (utility) - U4 / U5

No close analog (first XML readers in `Vdiff.Core`). Reuse: `Microsoft.Extensions.FileSystemGlobbing` `Matcher(StringComparison.Ordinal)` exactly as `ScopeFilter.cs:33-37`; path normalisation/containment idea from `src/Vdiff.Core/Git/PathRules.cs` (planner to read before writing the confinement check); fixed-message, size-cap style from `FixtureLoader`. Security rules from RESEARCH (DTD prohibited, null resolver, confine to the exported tree, caps) are normative.

## Shared Patterns

### Fixed-text errors that never echo input
**Source:** `VdiffException` thrown with constants: `CppSidecar.cs` header comment (lines 89-95), `CliApp.cs:241-244` (`catch (VdiffException e) { return Fail(stderr, e.Message); }`), `FixtureLoader` messages. **Apply to:** config loader, csproj/vcxproj readers, reference packs, sidecar client changes. Exit 1 = R27 tool failure.

### Tests that reach the real sidecar
**Source:** `tests/Vdiff.Tests/Extraction/BlankingEndToEndTests.cs` lines 15-16 `[Collection("sidecar")]` (any use of `CliApp.Run` or real sidecar, or process-wide environment variables), plus `Support/SyntheticRepo.cs` (`repo.Write(path, bytes)`, `repo.Commit("base")`) for building base/head commits. **Apply to:** all new end-to-end tests; add `[Trait("Category","Extractors")]` per RESEARCH. Pure builder tests copy `ModelBuilderTests.cs` (hand-made `SidecarResponse`, no process).

### Determinism and canonical order
**Source:** `ModelBuilder.cs:95` `Canonical.Canonicalise(...)`, `TracerPipeline.cs:107-109`. **Apply to:** every extractor output; Roslyn reference lists are ordinal-sorted before use.

### Fixture config flows through the real reader
**Source:** `FixtureHarness.cs:75-91` (`CliArguments` turns `Config.Include`/`Blank` into `--include`/`--blank`). **Apply to:** synthetic fixtures write `.visualise-diffs.yml` into the base (and unchanged head) commit; private fixtures keep flag translation for `include`/`blank` (D-05 union). `FixtureLoader` stays strict; new keys are added in the same commit as the code that reads them.

### Run notes on stdout
**Source:** `CliApp.cs:224-237`. **Apply to:** config source note, default-exclusion counts, degradation (D-02) and fallback notes. Numbers and fixed text only.

### Schema contract is frozen
**Source:** `docs/schema/vdiff-model-v1.schema.json` and `docs/schema/README.md` Identity / Grammar. **Apply to:** any new kind, signature rule or label rule gets a Grammar entry in the same commit as the first emitter (C# signature rule, `record`/`delegate`, enumerator access `none`, mixed-mode language label rule).

## No Analog Found

| File | Role | Data Flow | Reason |
|---|---|---|---|
| Roslyn compilation and semantic enrichment in `CSharpExtractor.cs` | service | transform | No in-process parser in repo; use RESEARCH Code Examples (prototype-verified) |
| UTF-16 to UTF-8 offset table (`CSharpSyntaxModel.cs`) | utility | transform | Sidecar gets byte offsets natively; RESEARCH shape is `[ASSUMED]`, needs the prescribed BOM/CRLF/invalid-byte unit tests |
| `.csproj`/`.vcxproj` XML evaluation | utility | transform | First XML project-file code; build from RESEARCH Pattern 6 and Pattern 4 |
| `docs/spikes/S3-csharp-semantic-local.md` | docs | n/a | Planner opens the existing spike docs under `docs/spikes/` for format; generic text only (D15) |

## Metadata

**Analog search scope:** `src/Vdiff.Core` (all subfolders), `tests/Vdiff.Tests` (Fixtures, Extraction, Diff, Support), `extractors/cpp-ts/src`, `tests/fixtures`.
**Files read in full or by targeted range:** TracerPipeline.cs, ScopeFilter.cs, ModelBuilder.cs, CppSidecar.cs (1-140), BaseResolver.cs, ExclusionReasons.cs, ModelTypes.cs (1-130), Exclusions.cs (1-60), CliOptions.cs (135-192), CliApp.cs (80-100, 190-245), AdoPullRequestClient.cs (1-70), FixtureLoader.cs, FixtureConfig.cs (1-40), FixtureHarness.cs (70-95), ModelBuilderTests.cs (1-60), BlankingEndToEndTests.cs (1-60), blank.rs (1-45), main.rs (1-120), protocol.rs, SidecarFixture.cs (1-40).
**Pattern extraction date:** 2026-12-08
