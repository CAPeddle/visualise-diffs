---
phase: 04-extractors
plan: 09
subsystem: extraction
tags: [roslyn, csharp, syntax-walker, partial-types, records, delegates, README-identity, R-06]

requires:
  - phase: 04-extractors
    provides: "04-07 syntax walker, Finish call in CSharpExtractor, Utf8Offsets spans"
  - phase: 04-extractors
    provides: "04-15 WalkDeclarations/WalkedType, semantic base resolution, the C# signature rule"
provides:
  - "CSharpSyntaxModel.Finish merges the parts of a partial type (by kind, scope, name) into one type"
  - "C# kinds record and delegate; member kinds enumerator, event, property for indexers; key forms this[...], operator +, ~Name(), IFoo.Bar(...)"
  - "README Identity csharp entries for every shape, the partial-merge rules and the nesting cap"
  - "CSharpSyntaxModel.MaxNesting (64), machine independent"
affects: [04-10, 04-12, 04-13, phase-05-differ]

actuals:
  tokens: 11300
  tasks: 2
  commits: 2
plan_head_before: c9744fee33e0dd967ec0a367a3b088449a3eb503
plan_head_after: 78df690b4e0748a66182d98e45c36ce421cc574e

tech-stack:
  added: []
  patterns:
    - "One walker emits every shape; every shape is spelled in the README in the same commit"
    - "Finish merges only partial parts and leaves everything else to ModelBuilder's repeat suffixes"

key-files:
  created:
    - tests/Vdiff.Tests/Extraction/CSharp/CSharpWalkerTests.cs
  modified:
    - src/Vdiff.Core/Extraction/CSharp/CSharpSyntaxModel.cs
    - src/Vdiff.Core/Extraction/CSharp/CSharpSemantics.cs
    - docs/schema/README.md
    - tests/Vdiff.Tests/Extraction/CSharp/CSharpFixtureModelTests.cs
    - tests/Vdiff.Tests/Extraction/CSharp/CSharpSpanTests.cs

key-decisions:
  - "A delegate is a type of kind delegate with one method member named for it (key D(string s), signature int D(string s), the delegate's access), because a type has no signature field and a change to a delegate's parameters would otherwise leave no trace"
  - "An explicit interface implementation is named with the interface as written (IFoo.Bar, IFoo<int>.Size, IFoo.this), keyed on that name, access private"
  - "A conversion's signature starts with implicit or explicit, an event's and an enumerator's follow the C++ spellings (event keyword first; enumerator name plus value)"
  - "A member of one kind and key in two parts of a partial type is one member (partial method or property declared and implemented), the first in file order"
  - "A partial type's declared access is found by comparing each part with the language default, which Finish derives from the other types of the project (nested or not, interface or not)"

patterns-established:
  - "WalkedType.Declaration is null for a delegate"

requirements-completed: [R-06]

duration: about 1 h wall clock, most of it full-suite runs
completed: 2026-12-10
status: complete
---

# Phase 4 Plan 09: Complete C# syntax walker Summary

**A partial class split over two files is one `class N.P` with `partial: true`, sorted `files`, the earliest part's span and the members of every part; records, record structs, delegates, enumerators, events, indexers, operators, conversions, finalizers, generic methods and explicit interface implementations all have a README-documented spelling and are emitted from syntax only.**

## Accomplishments

- `CSharpSyntaxModel.Finish` merges parts grouped by (kind, scope, name): `files` ordinally sorted and distinct, `file` = `files[0]`, the span of the earliest part in that file, members in file order then source order, modifiers and written bases unioned (a resolved id found on any part is kept), access from the part that declares one. Non-partial types pass through, so `Foo` and `Foo<>` stay two types and a non-partial repeat keeps the README `#path` suffixes and the duplicate warning. The result does not depend on the order the parts are read.
- Shapes added, each listed in the README Identity `csharp` section in the same commit: `record` (and `record struct` as `record` plus modifier `struct`), `delegate`, enumerators (access `none`, signature keeps the value), events (field-like with several names, and with accessors), indexers (property `this`, key `this[<types as written>]`), operators and conversions (`operator +`, `operator int`), finalizers (`~C()`), and explicit interface implementations. Generic methods already carried their arity (`Map<>(int x)`) and are now pinned by a test. Positional record parameters and primary-constructor parameters are not members; accessors, backing fields and implicit members never appear.
- The base `to` of a partial type now names the one merged id, so 04-15's "partial base `to` lacks the `#path` suffix" limitation is closed for partials merged within one project (tested end to end in semantic mode).
- Namespaces and types nest at most 64 deep (T-04-22), counted by the walker, not by the machine's stack.

## Task Commits

1. **Task 1 (tracer): merge C# partial types** - `e3dfa00` (feat)
2. **Task 2: every C# declaration shape, documented** - `78df690` (feat)

## Deviations from Plan

### Auto-fixed Issues

**1. [Rule 1 - Bug] The 04-07 test that pinned "explicit interface members are not emitted"**
- 04-07 skipped explicit interface members and asked this plan to spell and emit them (its deviation 3). `A_declaration_without_a_name_and_an_explicit_interface_member_are_not_emitted` therefore had to change. The nameless-declaration half stays in `CSharpFixtureModelTests.cs` (renamed `A_declaration_without_a_name_is_not_emitted`, one hunk, the source string trimmed); the explicit half is now `CSharpWalkerTests.An_explicit_interface_implementation_is_named_...`. **Merge note for 04-10:** that is the only hunk this plan makes in `CSharpFixtureModelTests.cs`; keep both sides.
- **Files modified:** tests/Vdiff.Tests/Extraction/CSharp/CSharpFixtureModelTests.cs. **Commit:** 78df690

**2. [Rule 1 - Bug] The span test counted seven members**
- `CSharpSpanTests.Every_type_and_member_span_slices_the_raw_bytes_to_the_declaration` has an enum, whose two enumerators are now members. Expected members 7 to 9, and the two enumerator starts added to the table.
- **Files modified:** tests/Vdiff.Tests/Extraction/CSharp/CSharpSpanTests.cs. **Commit:** 78df690

**3. [Rule 3 - Blocking] `WalkedType.Declaration` is nullable**
- A delegate's declaration is not a `BaseTypeDeclarationSyntax`, and `CSharpExtractor` only reaches the walker through `WalkDeclarations`, so a delegate has to travel as a `WalkedType` with no declaration. `WalkedType(ExtractedType, BaseTypeDeclarationSyntax?)`; `Walk`, `WalkDeclarations` and `Finish` keep their signatures. `CSharpSemantics.ResolveBases` reads it null-safely (one line, `declaration?.BaseList is null`).
- **For 04-10, which edits `CSharpExtractor` in parallel:** `CSharpExtractor` only uses `w.Type` and the type name `WalkedType`, so nothing there changes; anything new that reads `w.Declaration` must expect null for a delegate.
- **Files modified (outside `files_modified`):** src/Vdiff.Core/Extraction/CSharp/CSharpSemantics.cs. **Commit:** 78df690

**4. [Process] Threat T-04-22 is met differently from the plan's wording**
- The plan says types nested deeper than 64 are skipped and counted in the file's `error_nodes`. The walker has no channel to `error_nodes` (the extractor computes it, and `CSharpExtractor.cs` is 04-10's file this wave). It instead throws `InsufficientExecutionStackException` at depth 65, which `CSharpExtractor.Parse` already turns into "file not walked, `error_nodes` plus one". The effect: the whole file reads as partial and contributes no type, rather than only its too-deep types. The cap counts namespaces as well as types. This replaces the machine-dependent `EnsureSufficientExecutionStack` result with a fixed one; the stack guard stays as a second line. README says so.

**5. [Process] Design choices the plan did not settle**
- Delegate member named for the delegate (`D(string s)`) rather than Roslyn's `Invoke`, so the signature reads as declared (the plan's behaviour line says `int D(string s)`).
- Explicit interface spelling and `private` access (Roslyn also reports private).
- A conversion's signature keeps `implicit`/`explicit`; an event's starts with `event`; an enumerator's is the name plus its value as written (the C++ extractor's enumerator signature is the full text).
- Cross-part member dedupe (partial method or property declared in one part, implemented in another) so a very common source-generator shape does not read as a duplicate; only members from different parts collapse, never two in one part.
- Partial access: `ExtractedType` carries the resolved access only, so `Finish` recomputes each part's language default from the project's other types (nested in an interface gives `public`, nested elsewhere `private`, else `internal`) and takes the first part whose access differs from it.

**6. [Process] TDD evidence**
- Task 1 is the tracer; its tests were written first against the pass-through `Finish`, but I only ran them with the implementation in place. A mutation check (Finish made a pass-through again) failed 9 of the 12 then-existing tests, so they do pin the merge.
- Task 2 (`tdd="true"`) has no RED run: tests and walker were written together. Mutation check covered only two things: enumerator access `none` turned into `public`, and the partial flag forced false (13 failures, including the enumerator test). It did not cover the other shapes.
- The tracer gate was not run as a separate step after the Task 1 commit: the task's `<verify>` filter had passed (26 tests) on the same code just before the commit, and the full targeted run (400 tests) was repeated before the Task 2 commit.

**7. [Process] Commit attribution trailer**
- The commits carry `Claude Sonnet 5.5`, the model that did the work.

## Authentication Gates

None.

## Verification

- Task 1 `<verify>` filter (`CSharpWalkerTests`, `CSharpFixtureModelTests`): 26 passed, 0 failed.
- Task 2 targeted run (`CSharpWalkerTests`, `CSharpFixtureModelTests`, `CSharpSpanTests`, `Category=Contract`, `Category=Fixtures`, `Category=RepoHygiene`): 400 run; one failure (the span test, deviation 2) fixed, then `CSharpSpanTests` and `CSharpWalkerTests` 45 passed.
- Fixtures ratchet: no "unexpectedly matches the golden" message, so no `fixture.yml` state changed.
- `check-public-diff.sh --cached` printed `clean` before both commits.
- Acceptance greps (`grep -c`, lines): `partial` in CSharpWalkerTests.cs 35; `record struct` in README 1; `enumerator` in README 1.
- Full suite on the final code (`78df690`, `dotnet build vdiff.sln -c Release` then `dotnet test --no-build --filter "Category!=MermaidCli"`): `Passed! - Failed: 0, Passed: 1664, Skipped: 0, Total: 1664` (31 m 42 s). A first attempt was cut off by the tool's 10-minute limit and printed nothing, so it does not count; the counted run was detached from the tool.
- `cargo test --locked --manifest-path extractors/cpp-ts/Cargo.toml`: 158 passed, 0 failed (no Rust file changed).

## Known Stubs

None.

## Known Limitations

- A base `to` that names a type repeated across files without `partial`, or the same id in two projects, still lacks the `#path` suffix `ModelBuilder` adds, and so may name no id of the model. Only partials merged within one project are fixed here; the rest needs `ModelBuilder` or the extractor and is not in this plan's files.
- A static constructor and a parameterless instance constructor both key as `C()`, so they read as a repeated key (suffix and duplicate warning). Pre-existing since 04-07; not in this plan's list of shapes.
- The key of a repeated member in a merged partial type carries the type's `file` path, not the path of the part that declares it, because `ExtractedMember` has no file (the README's open item about a member `file`).
- An enum's underlying type (`enum E : byte`) is still not a base (04-07 behaviour), unlike the C++ extractor, where it is.
- The 64-deep cap drops the whole file, not just the too-deep types (deviation 4).

## Threat Flags

None beyond the plan's register. T-04-22 is mitigated as described in deviation 4; no new surface.

## Self-Check: PASSED

- Files found: CSharpSyntaxModel.cs, CSharpSemantics.cs, docs/schema/README.md, CSharpWalkerTests.cs, CSharpFixtureModelTests.cs, CSharpSpanTests.cs.
- Commits found as ancestors of HEAD: `e3dfa00`, `78df690`.
