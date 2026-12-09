---
phase: 04-extractors
plan: 06
subsystem: extraction
tags: [association-edges, cpp-sidecar, field-type, unions, typedef, macro-calls, blanking, R-05, R-09]

requires:
  - phase: 04-extractors
    provides: "04-02 C++ sidecar and scanner; 04-04 IExtractor seam and the language-keyed ModelBuilder"
provides:
  - "Sidecar response field `field_type` on members of kind `field`, carried to ExtractedMember.FieldType"
  - "Vdiff.Core.Model.AssociationResolver: ToName, Resolve and a CandidateIndex; one rule for every language"
  - "Association edges in the model (kind association, via = the member's final key, to_name as written minus cv, *, &, ^, % and an outer gcroot<>)"
  - "Sidecar: unions as kind union, anonymous typedefs named by the typedef, macro calls in class bodies skipped and counted"
  - "CppFixtureModelTests (extract-class, small-cpp, rename) and the R-05 empty and encoding cases pinned end to end"
affects: [04-07, 04-08, 04-12, 04-13, 05]

actuals:
  tokens: 40000
  tasks: 3
  commits: 4
plan_head_before: e20304afb955f13a2f52846418e1e649ca26da83
plan_head_after: a5382b771cd62ccd6cfb64b73d304ccff115ae69

tech-stack:
  added: []
  patterns:
    - "An association edge exists only for a field that resolves to a modelled type of the same language; C# takes the semantic extractor's resolved id and never the syntactic rule"
    - "Candidates are indexed once per model by (language, last name segment), so a field costs a lookup, not a scan (T-04-15)"

key-files:
  created:
    - src/Vdiff.Core/Model/AssociationResolver.cs
    - tests/Vdiff.Tests/Extraction/AssociationEdgeTests.cs
    - tests/Vdiff.Tests/Extraction/CppFixtureModelTests.cs
  modified:
    - extractors/cpp-ts/src/extract.rs
    - extractors/cpp-ts/src/protocol.rs
    - src/Vdiff.Core/Extraction/CppSidecar.cs
    - src/Vdiff.Core/Extraction/CppExtractor.cs
    - src/Vdiff.Core/Model/ModelBuilder.cs
    - docs/schema/README.md
    - tests/Vdiff.Tests/Extraction/BlankingEndToEndTests.cs

key-decisions:
  - "Only members of kind field produce associations, in every language; a self-typed field gets no edge in any language, C# included"
  - "to_name is the declared type minus cv-qualifiers, pointer, reference and handle declarators and one outer gcroot<> (also msclr::gcroot<>); template arguments stay"
  - "Resolve takes an optional `via` so the edge names the member's final key (with any repeat suffix) rather than the raw key"
  - "A member whose kind the CLR pass changes to property or event drops its field_type"

patterns-established:
  - "Field type text is cut from the original (blanked) bytes at the declaration's type node; a class, struct, union or enum specifier gives its name, never its body"

requirements-completed: [R-05, R-09]

duration: about 2 h wall clock, including a machine restart
completed: 2026-12-09
status: complete
---

# Phase 4 Plan 06: Association edges and C++ extractor hardening Summary

**Fields that resolve to a modelled type of the same language become `association` edges under one rule for C++, C++/CLI and C#, and the C++ sidecar now reads unions, anonymous typedefs and macro calls in class bodies correctly.**

## Accomplishments

- The extract-class fixture's head model holds exactly the golden's edge: `class synthetic::Report` to `class synthetic::Formatter`, via `formatter`, `to_name` `Formatter`. The base model has none. `std::vector<Formatter>`, `int`, `System::Object` (also under `gcroot<...^>`) and a self-typed field give no edge.
- `AssociationResolver` reuses `BaseResolver.Strip` and `BaseResolver.Resolve`, so the C++ association rule and the base rule have one implementation. A `CandidateIndex` narrows the candidates before that call, so the result equals a full scan while a 3000-type model resolves by lookup.
- Sidecar: `union_specifier` is kind `union` (public default access); `typedef struct { } Point;` is `struct Point` (first plain declarator, else the first one's name); a macro call in a class body is no member and adds to `error_nodes`.
- R-05 pinned end to end: an empty `blank: []` in the base config blanks nothing and records no macros; a zero-byte header is one `cpp`/`syntax-only` file with 0 error nodes and no types; a `// ü€` comment before a blanked `EXPORT_API` leaves the type start at the exact UTF-8 byte offset.
- small-cpp and rename are checked at model level: every file `cpp`/`syntax-only`, `macros_blanked` is `["SYNTH_API"]` for small-cpp, and every type id in each golden is present on the side where it should exist (the renamed type under its new id in head, under its old id in base).
- `docs/schema/README.md`: an "Association edges" rule under Edge resolution; `union`, anonymous-typedef and macro-call entries under Identity.

## Task Commits

1. **Task 1 (tracer): association edges for fields that resolve to modelled types** - `c0d8afb` (feat)
2. **Task 2: unions, anonymous typedefs, macro calls in class bodies** - `a86785c` (feat)
3. **Task 3: C++ blanking, empty input and spans pinned end to end** - `d1d0e98` (test)
4. **Fix found in review before this summary: a parenthesised field with its semicolon is not a macro call** - `a5382b7` (fix)

## Deviations from Plan

### Auto-fixed Issues

**1. [Rule 1 - Bug] The first macro-call rule dropped a legal field**
- **Found during:** review after Task 3
- **Issue:** the second macro-call shape (below) matched any sole parenthesised declarator, so `int (*p);` and `int (q);` lost their fields.
- **Fix:** the shape also requires the grammar's missing `;` node, which a real declaration has. A `harden_` test covers it.
- **Files modified:** extractors/cpp-ts/src/extract.rs, docs/schema/README.md
- **Commit:** a5382b7

**2. [Rule 3 - Blocking] A second macro-call shape beyond the plan's rule**
- The plan's rule (a class-body item with no type specifier, not the class name, not a destructor, not an operator) catches `DECLARE_THING(W);`. The grammar reads `DECLARE_THING(W) int n;` differently: a field whose type is the macro name, with a parenthesised declarator and a missing `;`. Without a second rule the plan's behaviour "members `n` only" is not met, so `is_macro_call` has both. `Formatter (f);` is syntactically the first shape and is dropped as a macro call; that is inherent to the rule, not a regression (it parsed as a method `Formatter(f)` before).

**3. [Design] `CandidateIndex` and an optional `via` on `Resolve`**
- The plan's signature `Resolve(member, from, candidates)` stays (a list overload exists). T-04-15 asks for an index instead of a scan per field, so `ModelBuilder` builds one `CandidateIndex`; `via` lets the edge name the member's final key. Recorded as design choices, not a one-way door.

**4. [Process] Existing Rust tests replaced**
- `unions_are_not_extracted` and `known_gap_a_typedef_of_an_anonymous_struct_yields_no_type` asserted the behaviour this plan removes. They are replaced by `harden_` tests. The `known_gap_a_macro_call...` test stays; its comment now says the bogus member is dropped.

**5. [Process] Task 3 span expectation corrected**
- My first multi-byte test expected the type span to include the trailing `;`. A type span ends at the closing `}` (as the existing span test already shows), so the expectation was fixed, not the extractor.

**6. [Process] Tests written with the implementation, no RED run**
- Tasks 1 and 2 wrote tests and implementation together and ran them once; no failing run was observed first for them. Task 3 is test-only. The plan is `type: execute`, so no plan-level TDD gate applies.

**7. [Process] Interrupted by a machine restart**
- The run stopped between Task 2's edits and its commit. It resumed from the committed Task 1 and the uncommitted `extract.rs` work, which was reviewed rather than discarded. Resume added no scope.

**8. [Process] Commit attribution trailer**
- The dispatch asked for the model I am running as; the commits carry `Claude Sonnet 5.5`.

## Authentication Gates

None.

## Verification

- `cargo test --locked --manifest-path extractors/cpp-ts/Cargo.toml` at `a5382b7`: 158 passed, 0 failed (15 `harden_` and 4 `field_type` tests among them).
- `dotnet test vdiff.sln -c Release --filter "Category!=MermaidCli"` at `d1d0e98`: `Passed! - Failed: 0, Passed: 1507, Total: 1507` (20 m 6 s); rerun at the final code state `a5382b7`: `Passed! - Failed: 0, Passed: 1507, Total: 1507` (15 m 51 s).
- The fixture ratchet reported no "unexpectedly matches the golden" message (Task 1's Fixtures run and the full runs), so no `fixture.yml` state was changed. The extract-class diff golden stays pending until the differ exists.
- `check-public-diff.sh --cached` reported nothing before each of the four commits.

## Known Stubs

None. `ExtractedMember.FieldTypeResolvedId` is still always null from `CppExtractor`; that is the plan's stated shape (04-12 fills it for C#).

## Known Limitations

- Two consecutive macro calls with no semicolon (`DECLARE_A(W)` newline `DECLARE_B(W)` newline `int n;`) are not caught by the macro rule: the grammar produces an ERROR node, `n` gets `field_type` `DECLARE_A` and a polluted signature. The file is still labelled partial through the ERROR node. A `DECLARE_A` type is unmodelled, so no edge follows.
- `Formatter (f);` in a class body (a constructor-like declaration with a name that is not the class's) is read as a macro call, as the rule says.
- `typedef enum { ... } E;` (an anonymous enum) is still not extracted; the plan names only class, struct and union.

## Notes for Later Plans

- **04-08:** the cross-stack "no edge for `gcroot<System::Object^>`" truth is covered here by `AssociationEdgeTests` only; `CppFixtureModelTests` does not run the cross-stack fixture.
- **04-12:** `AssociationResolver.Resolve` returns null for a `csharp` member when `FieldType` is null, even if `FieldTypeResolvedId` is set; fill both. A self-typed C# field gets no edge, as for C++.
- **04-05 (parallel):** `CppFixtureModelTests` calls `FixtureLoader.Load(dir, FixtureKind.Synthetic)`, `FixtureHarness.BuildSyntheticRepo`, `CliArguments` and `RunCli`. If 04-05 changes those signatures the merge will need a one-line fix there.

## Threat Flags

None. The field type is repository content that already reaches the sidecar and is bounded by the signature cap; no new endpoint, auth path or file-access pattern.

## Self-Check: PASSED

- Files found: AssociationResolver.cs, AssociationEdgeTests.cs, CppFixtureModelTests.cs.
- Commits `c0d8afb`, `a86785c`, `d1d0e98`, `a5382b7` are ancestors of HEAD.
- `grep -c "field_type" protocol.rs` >= 1; `grep -c "EdgeKinds.Association" AssociationResolver.cs` >= 1; `grep -c "union_specifier" extract.rs` >= 1; `grep -c "typedef" docs/schema/README.md` >= 1; `grep -c "MacrosBlanked" CppFixtureModelTests.cs` >= 1.
