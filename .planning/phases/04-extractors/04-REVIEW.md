---
phase: 04-extractors
reviewed: 2026-12-11T00:00:00Z
depth: standard
files_reviewed: 64
files_reviewed_list:
  - extractors/cpp-ts/src/blank.rs
  - extractors/cpp-ts/src/clr.rs
  - extractors/cpp-ts/src/extract.rs
  - extractors/cpp-ts/src/main.rs
  - extractors/cpp-ts/src/protocol.rs
  - src/Vdiff.Core/Cli/CliApp.cs
  - src/Vdiff.Core/Cli/CliOptions.cs
  - src/Vdiff.Core/Config/ConfigLoader.cs
  - src/Vdiff.Core/Config/DefaultExclusions.cs
  - src/Vdiff.Core/Config/VdiffConfig.cs
  - src/Vdiff.Core/Extraction/CSharp/CSharpExtractor.cs
  - src/Vdiff.Core/Extraction/CSharp/CSharpSemantics.cs
  - src/Vdiff.Core/Extraction/CSharp/CSharpSyntaxModel.cs
  - src/Vdiff.Core/Extraction/CSharp/CsprojEvaluator.cs
  - src/Vdiff.Core/Extraction/CSharp/ReferencePacks.cs
  - src/Vdiff.Core/Extraction/CSharp/Utf8Offsets.cs
  - src/Vdiff.Core/Extraction/CppExtractor.cs
  - src/Vdiff.Core/Extraction/CppSidecar.cs
  - src/Vdiff.Core/Extraction/ExtractorResult.cs
  - src/Vdiff.Core/Extraction/VcxprojReader.cs
  - src/Vdiff.Core/Model/AssociationResolver.cs
  - src/Vdiff.Core/Model/ExclusionReasons.cs
  - src/Vdiff.Core/Model/ModelBuilder.cs
  - src/Vdiff.Core/Pipeline/Exclusions.cs
  - src/Vdiff.Core/Pipeline/TracerPipeline.cs
  - src/Vdiff.Core/Scope/ScopeFilter.cs
  - src/Vdiff.Core/Vdiff.Core.csproj
  - tests/Vdiff.Tests/CliOptionsTests.cs
  - tests/Vdiff.Tests/Config/ConfigFromBaseTreeTests.cs
  - tests/Vdiff.Tests/Config/ConfigLoaderTests.cs
  - tests/Vdiff.Tests/Config/ConfigUnionTests.cs
  - tests/Vdiff.Tests/Config/DefaultExclusionTests.cs
  - tests/Vdiff.Tests/Diff/ModelBuilderTests.cs
  - tests/Vdiff.Tests/Diff/ModelDifferTests.cs
  - tests/Vdiff.Tests/Extraction/AssociationEdgeTests.cs
  - tests/Vdiff.Tests/Extraction/BlankingEndToEndTests.cs
  - tests/Vdiff.Tests/Extraction/CSharp/CSharpFixtureModelTests.cs
  - tests/Vdiff.Tests/Extraction/CSharp/CSharpProjectScopeTests.cs
  - tests/Vdiff.Tests/Extraction/CSharp/CSharpSpanTests.cs
  - tests/Vdiff.Tests/Extraction/CSharp/CSharpWalkerTests.cs
  - tests/Vdiff.Tests/Extraction/CSharp/CsprojEvaluatorTests.cs
  - tests/Vdiff.Tests/Extraction/CSharp/ReferencePackTests.cs
  - tests/Vdiff.Tests/Extraction/CSharp/TimeBudgetTests.cs
  - tests/Vdiff.Tests/Extraction/CSharp/UnresolvedShareTests.cs
  - tests/Vdiff.Tests/Extraction/CppCliLaneTests.cs
  - tests/Vdiff.Tests/Extraction/CppFixtureModelTests.cs
  - tests/Vdiff.Tests/Extraction/ExtractorSeamTests.cs
  - tests/Vdiff.Tests/Extraction/ModelLabelTests.cs
  - tests/Vdiff.Tests/Extraction/OneSidedSidecarFailureTests.cs
  - tests/Vdiff.Tests/Extraction/VcxprojReaderTests.cs
  - tests/Vdiff.Tests/Fixtures/FixtureConfig.cs
  - tests/Vdiff.Tests/Fixtures/FixtureHarness.cs
  - tests/Vdiff.Tests/Fixtures/FixtureHarnessTests.cs
  - tests/Vdiff.Tests/Fixtures/PrivateFixtureTests.cs
  - tests/Vdiff.Tests/Fixtures/PrivateFixtures.cs
  - tests/Vdiff.Tests/Git/ChangeSetTests.cs
  - tests/Vdiff.Tests/Git/TreeExportTests.cs
  - tests/Vdiff.Tests/Git/UnreadableSideTests.cs
  - tests/Vdiff.Tests/Safety/RepoHygieneTests.cs
  - tests/Vdiff.Tests/Safety/SidecarBoundsTests.cs
  - tests/Vdiff.Tests/Support/TestReferencePacks.cs
  - tests/Vdiff.Tests/TracerEndToEndTests.cs
  - tests/fixtures/README.md
  - tests/fixtures/cross-stack/fixture.yml
findings:
  critical: 3
  warning: 4
  info: 5
  total: 12
  necessity: 0
status: issues_found
---

# Phase 4: Code Review Report

**Reviewed:** 2026-12-11
**Depth:** standard
**Files Reviewed:** 64
**Status:** issues_found

## Summary

Production code was read in full for the Rust sidecar (`clr.rs`, `main.rs`, and the phase 04 diff of `extract.rs`,
`protocol.rs`, `blank.rs`) and for the C# core (pipeline, config loader, default exclusions, both extractors, the
project evaluator, reference packs, model builder, association resolver). The test files were skimmed and sampled
(time-budget, seam, private-fixture, reference-pack support, fixture harness); no test-reliability defects were found
beyond the notes in IN-05.

The Rust side is sound: the normaliser is length-preserving with a fuzz test, the sidecar fails closed on a missing
`clr` feature, and the macro-call heuristic is covered by exact-member tests. The C# side is well structured and
well tested, but the project evaluator (`CsprojEvaluator.cs`) has three ways for a hostile `.csproj` or
`Directory.Build.props` under the 1 MiB cap to hang, exhaust memory or overflow the stack. These contradict the
stated mitigations of T-04-18 and T-04-23 (bounded work on hostile project files) and are the same class of defect as
audit note 1 (deep nesting), which was fixed only for XML nesting. A project file in the PR's head tree is
attacker-controlled input.

Known open items from the brief (empty modifiers, C++ constructors labelled `method`, `Import` forcing syntax-only,
`gcnew`/`for each`, `duplicates` without language, nuget reachability) are not re-reported.

Necessity: `necessity-review.md` was read; no necessity findings (no guard was provably unreachable).

## Critical Issues

### CR-01: Unbounded loop and unchecked `int.Parse` on the `TargetFramework` of a hostile project

**File:** `src/Vdiff.Core/Extraction/CSharp/CsprojEvaluator.cs:145-161`
**Issue:** `FrameworkDefines` matches the moniker with `(?<major>\d+)\.(?<minor>\d+)` (line 206) and calls
`int.Parse` on both groups with no length or range limit, then loops `for m = 5..major` and `for n = 0..minor`,
adding one string per iteration. `ResolveFramework` returns the raw property text (lines 540-564), and
`Run()` calls `FrameworkDefines(framework)` for every SDK project (line 351), before any reference-pack lookup could
reject the value.

- `<TargetFramework>net99999999999.0</TargetFramework>` throws an unhandled `OverflowException`; `CliApp` turns that
  into exit 1 ("unexpected failure"), so a PR author can make the whole run fail.
- `<TargetFramework>net900000000.0</TargetFramework>` (fits in `int`) loops 9e8 times allocating strings: an
  out-of-memory or a multi-minute hang with the evaluator running outside the extraction budget (the budget is only
  consulted per project, after evaluation).

The evaluator runs on the head tree, which the PR author controls. T-04-18/T-04-23 list the evaluator as bounded.
**Fix:** Bound the moniker before parsing, and use `TryParse`:

```csharp
static readonly Regex DottedMoniker = new(
    @"^(?<family>netcoreapp|netstandard|net)(?<major>\d{1,2})\.(?<minor>\d{1,2})$",
    RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture);
```

Two digits per part is enough for every real moniker (`net10.0`, `netcoreapp3.1`, `netstandard2.1`). Add a test
with `net99999999999.0` and `net900000000.0` that asserts the project is evaluated without a fallback exception.

### CR-02: Recursive-descent condition parser overflows the stack on a long `!` or `(` run

**File:** `src/Vdiff.Core/Extraction/CSharp/CsprojEvaluator.cs:1083-1135` (`Or`, `And`, `Not`, `Primary`)
**Issue:** `Not()` calls itself once per `!` token and `Primary()` re-enters `Or()` once per `(`. Tokenising is
linear and unbounded, and a `Condition` attribute can be as long as the 1 MiB file cap. `Condition="!!!!...!true"`
with a few hundred thousand `!` (or the same count of `(`) recurses to a depth the stack cannot hold. A .NET stack
overflow cannot be caught, so the process dies with a fatal error instead of skipping the project. This is the same
failure mode as audit note 1, in the evaluator's other recursive structure; the XML-nesting fix did not cover it, and
the walker's `MaxNesting` guard does not apply here. `Holds()` is called for every `PropertyGroup`, `ItemGroup` and
item, so any hostile `.csproj` or `Directory.Build.props` in the head tree triggers it.
**Fix:** Bound the depth and treat excess as unsupported, which already maps to the `unsupported-condition` fallback:

```csharp
const int MaxDepth = 64;
int _depth;

bool Not()
{
    if (Peek(Kind.Not))
    {
        _position++;
        return Enter(() => !Not());
    }
    return Primary();
}

T Enter<T>(Func<T> body)
{
    if (++_depth > MaxDepth) throw new UnsupportedException();
    try { return body(); } finally { _depth--; }
}
```

Apply the same `Enter` to the parenthesised branch of `Primary()`. Alternatively cap the token count in the
constructor (for example 1,000 tokens) and clear the tokens above it. Add a test with a 200,000-character `!` run.

### CR-03: Property expansion has no size cap, so a few dozen lines of doubling properties exhaust memory

**File:** `src/Vdiff.Core/Extraction/CSharp/CsprojEvaluator.cs:517-518` and `586-619` (`ReadPropertyGroup`, `Expand`)
**Issue:** `Expand` substitutes `$(Name)` with the full stored value and `ReadPropertyGroup` stores the result with
no limit on its length. A project of the form

```xml
<PropertyGroup>
  <A>xxxxxxxxxx</A>
  <B>$(A)$(A)</B>
  <C>$(B)$(B)</C>
  ...
</PropertyGroup>
```

doubles the value per line: about 30 short lines (well under 1 KiB of file) reach a 1 GB string, and 40 lines is
beyond anything the process can hold. The values are then re-expanded again in `Include`, `Exclude`, conditions and
`DefaultItemExcludes`. This is a billion-laughs expansion inside the evaluator that T-04-23 lists as bounded
("1 MiB per XML file" bounds the input, not the expansion). Outcome: `OutOfMemoryException` (exit 1 at best), a hung
run, or the runner killed for memory.
**Fix:** Cap the expanded value and the running builder length, and report the existing property fallback:

```csharp
const int MaxExpandedChars = 64 * 1024;
// in Expand, before builder.Append(value):
if (builder.Length + value.Length > MaxExpandedChars)
{
    return (text, Issue.UnknownProperty);   // surfaces as unsupported-property
}
```

Also cap the character count of `text` itself on entry. A test with 40 chained doubling properties should end in
`unsupported-property`, not an exception.

## Warnings

### WR-01: A static constructor and a parameterless instance constructor read as a repeated member

**File:** `src/Vdiff.Core/Extraction/CSharp/CSharpSyntaxModel.cs:438-450`
**Issue:** `Constructor()` keys every constructor as `Name + parameters`. `static Foo() { }` and `public Foo() { }` both
produce key `Foo()` and kind `constructor`. `ModelBuilder.BuildMembers` then treats them as two definitions of one
member: both keys become `Foo()#path` and `Foo()#path@2`, and a `duplicates` entry is written. Static constructors
are common in C#, so the shape is routine, not exotic, and the spurious `#path` suffix changes member identity and
produces false "modified" members in the diff when only one of the two changes. It is mentioned in
`04-09-SUMMARY.md` as pre-existing, but it is not in the list of recorded open items and has no test or tracker entry.
**Fix:** Distinguish the two in the key while keeping the README identity stable, for example
`static Foo()` for a constructor with a `static` modifier:

```csharp
var isStatic = node.Modifiers.Any(m => m.IsKind(SyntaxKind.StaticKeyword));
var key = (isStatic ? "static " : "") + node.Identifier.ValueText + parameters;
```

Update the README Identity section and add a walker test with both constructors.

### WR-02: A semantically resolved base id can name a type the model does not contain

**File:** `src/Vdiff.Core/Model/ModelBuilder.cs:80-89`; `src/Vdiff.Core/Extraction/CSharp/CSharpSemantics.cs:62-76`;
`src/Vdiff.Core/Extraction/CSharp/CSharpExtractor.cs:745-749`
**Issue:** For C#, the base edge `to` is taken from `ResolvedId` without checking it against the model
(`ModelBuilder.cs:84-85`), while the association path does check (`AssociationResolver.cs:98`, `candidates.Has`).
`CSharpSemantics.Resolve` accepts any id in `modelledIds`, which is built from the walker's plain ids. When the same
plain id occurs in more than one file or project (two projects defining the same namespace and class name, a linked
file, a partial and a non-partial declaration), `ModelBuilder` renames every definition to `id#path[@n]`, so the
plain id `to` names no type in the model. The `CSharpSemantics` comment says "every `to` names a type of the model";
that does not hold in this case. No writer reads `EdgeModel.To` yet (`Canonical.cs` only sorts on it), so this is
latent, but Phase 5 consumers will get dangling targets.
**Fix:** In `ModelBuilder.Build`, accept `ResolvedId` only when the id is a modelled C# type, as the association
resolver does:

```csharp
type.Language == Languages.CSharp
    ? b.ResolvedId is not null && candidates.Has(Languages.CSharp, b.ResolvedId) ? new TypeRef(type.Language, b.ResolvedId) : null
    : BaseResolver.Resolve(...)
```

Build `candidates` before the `edges` list (it is built after it now). Add a test with the same class name in two
projects, one deriving from the other's base.

### WR-03: Reference-pack downloads run outside the extraction budget

**File:** `src/Vdiff.Core/Extraction/CSharp/CSharpExtractor.cs:257-297` (`DecideModes`, `References`);
`src/Vdiff.Core/Extraction/CSharp/ReferencePacks.cs:57,344-372`
**Issue:** `DecideModes` calls `ReferencePacks.TryGetReferences` for every touched project before any budget check, and
a cache miss runs a synchronous download with its own 100 s per-request timeout and no link to `ExtractionSide.Budget`.
There are up to 12 distinct pins, and the results are cached per target framework, so a slow or black-holed
`api.nuget.org` costs up to 12 x 100 s = 20 minutes in this step alone, which is the whole pipeline hard timeout
(R26) and twice the 600 s default hard budget. The soft/hard budget (D-02) is only consulted later, in
`ExtractProject`. A PR cannot choose frameworks outside the pin table, but a repository with many target frameworks
reaches this on a cold cache.
**Fix:** Pass the run budget's hard token into `TryGetReferences`/`Restore` (link it with the request timeout), and
skip further restores once `SoftExpired()` is true, giving `reference-pack-unavailable` for the rest. Alternatively
cap the total restore time per run.

### WR-04: C++/CLI candidate paths are matched case-sensitively against project items

**File:** `src/Vdiff.Core/Extraction/VcxprojReader.cs:101` (and `Resolve`, lines 129-159)
**Issue:** `.vcxproj` items are written by Visual Studio on Windows, where paths are case-insensitive, and often
differ in case from the file's name in git (`Include="Engine.h"` for `engine.h`). The reader checks
`exported.Contains(resolved)` with an ordinal set, so such an item is neither a candidate nor counted in
`SkippedItems`. The C++/CLI file is then sent to the sidecar without `clr`, parsed as plain C++, and labelled with
parse errors, with no run note explaining why. `CsprojEvaluator` already handles this with a case-insensitive
`PathIndex`; the two readers are inconsistent.
**Fix:** Look the path up with a case-insensitive map from lower-case to exported spelling (as `PathIndex.TryFind`
does), add the exported spelling to `candidates`, and count an item that matches nothing at all in `skipped`.

## Info

### IN-01: The "C++/CLI project item(s) could not be resolved" note counts every Visual C++ project

**File:** `src/Vdiff.Core/Extraction/VcxprojReader.cs:84-105`; `src/Vdiff.Core/Extraction/CppExtractor.cs:44-45,56-57`
**Issue:** Unresolvable items (`$(...)`, wildcards, paths leaving the tree) are counted for every `.vcxproj`, not only
for projects that set `CLRSupport`. A native-only repository with `$(SolutionDir)` includes prints a note about
C++/CLI that does not apply, and a non-CLR project can never produce a candidate anyway.
**Fix:** Add an item to `skipped` only when `managed` is true (that is, the project or item selects CLR support).

### IN-02: Default build-output and vendored segments match any directory with those names

**File:** `src/Vdiff.Core/Config/DefaultExclusions.cs:29,31,70,75`
**Issue:** `Debug`, `Release`, `x64`, `Win32`, `dist`, `external` exclude every file below any directory with that
name, at any depth, case-insensitively. A source folder named `Debug` (diagnostics code) or `external` (adapters to
external systems) is silently dropped from the diagram. It is counted in the exclusion note and switchable through
`default_exclusions`, so this is a heuristic trade-off rather than a defect; consider limiting `Debug`, `Release`,
`x64` and `Win32` to directories that sit beside a `.vcxproj` or `.csproj`, or documenting the false-positive risk.

### IN-03: The unknown-key category depends on YamlDotNet's exception message text

**File:** `src/Vdiff.Core/Config/ConfigLoader.cs:116-131`
**Issue:** `Category` recognises an unknown key by `Message.StartsWith("Property '")` and
`Contains("' not found on type '")`. A YamlDotNet upgrade that rewords the message turns "unknown key" into "wrong
value type" without any compile error. `ConfigLoaderTests` would catch this only if it asserts the category text for
an unknown key; confirm it does, and note the dependency next to the version pin in `Vdiff.Core.csproj`.

### IN-04: A digit separator makes the normaliser read the rest of the line as a character literal

**File:** `extractors/cpp-ts/src/clr.rs:130-138`
**Issue:** `1'000'000` starts a "character literal" at the first `'`, so the scan skips to the next `'` or the end of
the line. A `^`, `%` or `ref class` later on that line is then not rewritten or recorded. The effect is bounded to
that line (the copy is only parsed, length is kept) and surfaces as parse error nodes, not a wrong label.
**Fix:** Treat a `'` that directly follows an ASCII digit or hex digit as a separator, not a literal start.

### IN-05: The test reference-pack cache copies the whole runtime directory on every test process start

**File:** `tests/Vdiff.Tests/Support/TestReferencePacks.cs:25-53`
**Issue:** The module initializer copies every managed assembly of the runtime directory into a new temp folder per
test process and removes it on `ProcessExit`. A killed or crashed run leaks tens of megabytes to `%TEMP%` each time,
and the "net10.0 pack" is made of implementation assemblies, not reference assemblies, so semantic results in tests
can differ subtly from a real pack. Consider a content-keyed cache directory that is reused across runs, or links
instead of copies.

---

_Reviewed: 2026-12-11_
_Reviewer: Claude (gsd-code-reviewer)_
_Depth: standard_
