---
phase: 04-extractors
plan: 02
subsystem: extractors
tags: [rust, tree-sitter, cpp-cli, normaliser, sidecar-protocol]

requires:
  - phase: 01-foundation
    provides: "vdiff-cpp-ts sidecar, length-preserving macro blanking, protocol v0"
provides:
  - "clr::normalise: length-preserving C++/CLI normaliser with type and member markers"
  - "per-file `clr` request flag, `managed` type marker, `features: [\"clr\"]` on every response"
  - "extract_clr: README kinds and access for ref/value/interface/enum types, property and event members"
  - "README Identity entries for every C++/CLI shape the sidecar now emits"
affects: [04-08, phase-05]

actuals:
  tokens: 11400
  tasks: 2
  commits: 2
plan_head_before: 3b508c5268772aa7825ebd96de6a61d8a158b2f3
plan_head_after: bd80c79e65d9a440cb3148a3bad1dc772cf95187

tech-stack:
  added: []
  patterns:
    - "parse a length-preserving rewritten copy, cut every name and signature from the original buffer"
    - "unmodelled constructs add to error_nodes instead of failing the file (same trick as the depth-cap skips)"

key-files:
  created:
    - extractors/cpp-ts/src/clr.rs
  modified:
    - extractors/cpp-ts/src/blank.rs
    - extractors/cpp-ts/src/extract.rs
    - extractors/cpp-ts/src/main.rs
    - extractors/cpp-ts/src/protocol.rs
    - docs/schema/README.md

key-decisions:
  - "The normaliser skips comments and string or character literals as well as preprocessor lines, so a keyword in either neither changes the copy nor records a marker"
  - "A public, private or internal word before a managed `enum class` or `enum struct` is blanked too, not only before ref/value/interface"
  - "The `^` of `operator^` is an operator, so it does not make a native type native-with-managed-members"
  - "A property or event after a modifier (static, virtual, abstract, override, sealed, new) is recognised; its signature already holds the keyword when the declaration starts at the modifier"
  - "Cargo.lock unchanged: no new crate"

requirements-completed: [R-08]

coverage:
  - id: D1
    description: "A file marked clr is parsed as a length-preserving normalised copy and every name, key and signature is cut from the original, so gcroot<System::Object^> payload keeps its ^"
    requirement: R-08
    verification:
      - kind: unit
        ref: "extractors/cpp-ts/src/main.rs#tests::clr_a_marked_header_yields_its_ref_class_and_the_native_gcroot_holder_with_markers"
        status: pass
      - kind: unit
        ref: "extractors/cpp-ts/src/clr.rs#tests::for_any_input_the_length_is_kept_and_only_ascii_bytes_change"
        status: pass
    human_judgment: false
  - id: D2
    description: "ref, value and interface types, enum class and native types holding gcroot or a ^ handle carry the managed marker; kinds and access follow the README Identity rules"
    requirement: R-08
    verification:
      - kind: unit
        ref: "extractors/cpp-ts/src/extract.rs#clr_extract (value/ref/interface/enum/native-with-managed-members tests)"
        status: pass
    human_judgment: false
  - id: D3
    description: "property and event declarations are members of kind property and event whose span and signature start at the keyword"
    requirement: R-08
    verification:
      - kind: unit
        ref: "extractors/cpp-ts/src/extract.rs#clr_extract::clr_property_and_event_declarations_are_members_whose_signature_starts_at_the_keyword"
        status: pass
    human_judgment: false
  - id: D4
    description: "generic<, delegate and !Name finalizers each add 1 to error_nodes and never make a CLR file timeout or error; non-CLR files parse as before"
    requirement: R-08
    verification:
      - kind: unit
        ref: "extractors/cpp-ts/src/main.rs#tests::clr_each_unmodelled_construct_adds_one_error_node_and_the_file_stays_ok"
        status: pass
      - kind: unit
        ref: "cargo test --locked --manifest-path extractors/cpp-ts/Cargo.toml (141 passed, all 105 earlier tests included)"
        status: pass
    human_judgment: false
  - id: D5
    description: "Every response carries features [\"clr\"] so a client can detect a stale sidecar (fail-closed check itself is 04-08)"
    requirement: R-08
    verification:
      - kind: unit
        ref: "extractors/cpp-ts/src/main.rs#tests::clr_every_response_carries_the_features_entry"
        status: pass
    human_judgment: false
  - id: D6
    description: "The README Identity section lists the new kinds, lane rule, interface access, property/event members and error-node accounting"
    requirement: R-08
    verification: []
    human_judgment: true
    rationale: "Documentation wording is reviewed by a reader; schema tests only check the grep markers (value struct, interface struct)"

duration: 25min
completed: 2026-12-09
status: complete
---

# Phase 4 Plan 02: C++/CLI sidecar scanner Summary

**The tree-sitter sidecar now sees C++/CLI types: a length-preserving normaliser for files marked `clr`, a per-type `managed` marker, README kinds and access, `property`/`event` members, error-node accounting for `generic`/`delegate`/finalizers, and a `features: ["clr"]` entry on every response.**

## Performance

- **Duration:** about 25 min (start time was not captured, estimate)
- **Completed:** 2026-12-09T09:24:57Z
- **Tasks:** 2
- **Files modified:** 6 (1 created)

## Accomplishments

- `clr::normalise` rewrites `ref`/`value`/`interface`, a preceding `public`/`private`/`internal`, class-head `sealed`/`abstract`, `property`/`event`, `^` and `%` in a copy, in place, with a debug length assertion and a fuzz test that checks length and that only ASCII bytes change. The copy is parsed; names and signatures are cut from the blanked original, pinned by the `gcroot<System::Object^> payload` test on the real cross-stack fixture header.
- `extract_clr` maps the recorded markers to the README Identity kinds (`value` gives `struct`, `interface` gives `interface` with every member `public`, `ref struct` is `struct`), marks native types with `gcroot<` or a `^` handle as `native-with-managed-members`, and turns `property`/`event` fields into members of those kinds with the span and signature widened to the keyword.
- `generic<`, `delegate` and `!Name(` add 1 each to `error_nodes` (`unmodelled`); the file status stays `ok`. A test pins that the response equals the parse's own error nodes plus one.
- Protocol is additive: schema strings stay `v0`; per-file `clr` flag; `TypeInfo.managed` omitted for native types; `features: ["clr"]` always set.
- README Identity documents every new shape in the same commit as the extractor change, per the README's own rule.

## Task Commits

1. **Task 1: tracer, a CLR-marked ref class reaches the response with its marker and original-text signatures** - `fe5b512` (feat)
2. **Task 2: every C++/CLI type form, interface access, property and event members, error-node accounting, README** - `bd80c79` (feat)

Tracer gate (end-of-phase mode, automated-only verify): `<verify>` re-run after Task 1, passed. Tracer verified end-to-end, expanding.

## Files Created/Modified

- `extractors/cpp-ts/src/clr.rs` - new normaliser and its unit tests
- `extractors/cpp-ts/src/blank.rs` - `is_id` is `pub(crate)`; the preprocessor-line test is the shared `is_preprocessor_line`
- `extractors/cpp-ts/src/extract.rs` - `extract_clr`, `apply_member_markers`, `has_managed_handle`, and the `clr_extract` test module
- `extractors/cpp-ts/src/main.rs` - `process_file` normalises a copy for a `clr` file, error nodes include `unmodelled`, `features` set, clr tests
- `extractors/cpp-ts/src/protocol.rs` - `clr`, `managed`, `features`, `FEATURES`
- `docs/schema/README.md` - cpp/cpp-cli Identity bullets

## Decisions Made

See `key-decisions`. Design notes beyond the plan's discretion list: the accessor-block form `property int Count { int get() {...} void set(...) {...} }` was measured to parse as one declaration with a body, so it needs no special handling (signature stays `property int Count`, the member after it is kept); a test pins this.

## Deviations from Plan

### Auto-fixed Issues

**1. [Rule 1 - Bug] Exact-JSON test for the empty response had to change**
- **Found during:** Task 1
- **Issue:** The plan says every existing cargo test passes unchanged, but `an_empty_files_list_gives_a_valid_empty_response_with_the_version_metadata` compares the whole response string, and "every response carries `features`" (also in the plan) necessarily changes that string.
- **Fix:** Expected string now ends `"files":[],"features":["clr"]`. No other existing test changed.
- **Files modified:** `extractors/cpp-ts/src/main.rs`
- **Verification:** full `cargo test --locked` passes (141 tests).
- **Committed in:** `fe5b512`

**Minor scope notes (not rule deviations):** Task 2's `<files>` lists `clr.rs`, but the normaliser was complete in Task 1 (the plan's Task 1 action already describes every recorded marker), so Task 2 did not touch it. The `public` before a managed `enum class` is blanked as well, which the plan states only for ref/value/interface.

---

**Total deviations:** 1 auto-fixed (1 Rule 1)
**Impact on plan:** None on behaviour; the changed assertion is the direct consequence of the `features` requirement.

## Issues Encountered

None. The unmodelled-construct tests were already green at Task 2's RED step, because Task 1's normaliser records them; the Task 2 RED failures were the kind, access and member-kind assertions.

## Known limits (labelled, not stubs)

- The scanner treats `'` as a character-literal quote and does not understand raw string literals or digit separators; a malformed span only affects what the copy rewrites, never the original text.
- A `^` inside a default-value string literal of a native member would count as a handle for the `native-with-managed-members` marker.
- `generic` types, `delegate` declarations and `!Name` finalizers are not modelled by design (D-12); they are visible through `error_nodes`.

## Verification Run

- `cargo test --locked --manifest-path extractors/cpp-ts/Cargo.toml clr`: all clr tests pass; full suite 141 passed (105 before this plan).
- `dotnet test tests/Vdiff.Tests/Vdiff.Tests.csproj --filter "CppSidecarProtocolTests|BlankingEndToEndTests|SchemaFreezeTests|SchemaValidationTests"`: 62 passed, 0 failed.
- `git diff --exit-code HEAD -- extractors/cpp-ts/Cargo.lock` before the SUMMARY commit: no change.
- Public-diff guard printed `clean` before both task commits.
- The wave-level `dotnet test vdiff.sln` and fixture-harness check belong to the orchestrator after the merge; no C# caller sends `clr` until 04-08.

## Threat Flags

None. T-04-06 (offsets) is mitigated by the length assertion, the fuzz test and the span-slicing tests; T-04-07 by a single linear pass over a copy; T-04-08 by `features` (the client-side refusal is 04-08); T-04-SC by `--locked` with no new crate.

## Next Phase Readiness

04-08 can send `clr: true` per file, require `features` to contain `clr` when it did, and route types by `managed`. Phase 5 goldens can rely on the README Identity entries.

## Self-Check: PASSED

- `extractors/cpp-ts/src/clr.rs` exists; commits `fe5b512` and `bd80c79` are ancestors of HEAD.

---
*Phase: 04-extractors*
*Completed: 2026-12-09*
