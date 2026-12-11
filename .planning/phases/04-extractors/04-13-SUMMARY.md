---
phase: 04-extractors
plan: 13
subsystem: extraction
tags: [private-fixtures, spike-S3, SPK-03, criterion-1, D-09, D15]

requires:
  - phase: 04-extractors
    provides: "04-03 S3 record and trial record; 04-05 private-fixture runner; 04-12 threshold, budget and C# associations"
provides:
  - "Per-shape private metrics file (metrics.txt) written beside the other per-shape private files; nothing new on the console line or in private-run.txt"
  - "S3 record closed with a generic outcome: threshold kept"
  - "Trial record rows for the five shapes that ran: PENDING, 2026-12-10"
  - "SPK-03 ticked in REQUIREMENTS"
affects: [phase-04-verification, Phase 9]

actuals:
  tokens: 9000
  tasks: 3
  commits: 2
plan_head_before: c8aa461313d66209cfb12085d6f1b22608a37ca4
plan_head_after: b4dae0e2790b6b0352f256ac61ce7f91e441383d

tech-stack:
  added: []
  patterns:
    - "Private measurements are rendered by a pure function (RenderMetrics) over two model files and a wall time, so the layout is tested with synthetic models and the figures only ever land under VDIFF_PRIVATE_OUT"

key-files:
  created: []
  modified:
    - tests/Vdiff.Tests/Fixtures/PrivateFixtures.cs
    - tests/Vdiff.Tests/Fixtures/PrivateFixtureTests.cs
    - docs/how-to/private-fixtures.md
    - docs/spikes/S3-csharp-semantic-local.md
    - docs/trials/private-fixtures.md
    - .planning/REQUIREMENTS.md

key-decisions:
  - "Threshold: keep. csharp.max_unresolved_share stays at its default 0.25; no threshold code, test or README change"
  - "Criterion 1 verdict: met (judged on name, kind, access and signature; member modifiers not counted; small sample)"

requirements-completed: [SPK-03]

duration: continuation (Tasks 1 and 2 done by earlier agents and the owner; this run did Task 3 and the full suite)
completed: 2026-12-11
status: complete
---

# Phase 4 Plan 13: Private run closes the S3 spike and records criterion 1 Summary

**The private run happened on the development laptop, the owner judged criterion 1 met and kept the default unresolved-share threshold, and the S3 record is closed with a generic outcome; the semantic C# measurement itself could not be taken because the real target's project files use an unsupported import.**

## Accomplishments

- **Task 1 (tracer), commit `07fae32`.** `PrivateFixtures.RunShape` times the CLI run and writes `<shape>/metrics.txt` from `RenderMetrics` under VDIFF_PRIVATE_OUT only; the how-to lists the file in "Where the details go". Synthetic tests pin the layout and that the console line is unchanged. The private run on 2026-12-10 completed: every shape that ran (cross-stack, csharp, extract-class, rename, small-cpp) reported PENDING, with no FAIL and no refusal.
- **Task 2 (blocking-human checkpoint), resolved by the owner.** Resume signal: criterion 1 met; threshold keep; outcome sentences as recorded in the S3 record.
- **Task 3, commit `b4dae0e`.** S3 record: `status: closed`, `date: 2026-12-10`, Outcome holds the owner's sentences plus a decision sentence (default threshold kept; figures, where there are any, are private). Trial record: the five shapes replaced by `PENDING | 2026-12-10`. REQUIREMENTS: SPK-03 ticked. No threshold file was touched.

## Criterion 1 and the SPK-03 decision

- **Criterion 1: met.** Basis: name, kind, access and signature (the plan's recipe), checked after the private C++ fixture was given its export macro in `blank`. Member `modifiers` were not counted. The sample was small. No figures are recorded here.
- **SPK-03 / threshold: keep.** Semantic C# extraction did not run on the measured project because its project files use an unsupported import, so every C# file fell back to syntax-only (reason `unsupported-import`). No reference packs were restored, so the unresolved share was not measurable; the default 0.25 stays until import support exists. This is a decision on absent evidence, not a confirmation of the default (see open item 3).
- Two private fixtures (extract-class, and the C++ side of cross-stack) picked commits whose C++ files declare no types, so they contributed no members.

## Task Commits

1. **Task 1 (tracer): private runs write per-shape extraction metrics** - `07fae32` (test)
2. **Task 2: owner verdicts** - checkpoint, no commit
3. **Task 3: S3 closed; private results recorded as shape, status and date** - `b4dae0e` (docs)

`commits: 2` is measured from `plan_head_before` (the SUMMARY commit follows). No ledger file existed in this worktree, since Task 1 was committed in another worktree; the base is the orchestrator-given `c8aa461`.

## Deviations from Plan

**1. [Process] Continuation.** Task 1 was executed by an earlier agent in a separate worktree and fast-forwarded in here; Task 2's checkpoint was resolved by the owner before this run. Task 1 and the private run were not repeated.

**2. [Process] Traceability row also updated.** The plan says to tick the SPK-03 checkbox; the traceability table row for SPK-03 was also changed from `Pending` to `Complete`, matching the other completed rows. File: `.planning/REQUIREMENTS.md`, commit `b4dae0e`.

**3. [Process] Requirements R-05 and R-06 not marked complete here.** The plan frontmatter lists them, but Task 3 ticks only SPK-03 and the semantic lane did not run on the real target; phase verification decides them.

**4. [Process] `cargo test` not run.** No Rust file changed in this plan; the orchestrator said it is not required.

**5. [Process] STATE.md and ROADMAP.md not modified**, per the worktree-mode instruction; the orchestrator updates them after merge.

## Authentication Gates

None. Task 2 was a blocking-human checkpoint, not an authentication gate.

## Open items for phase verification

1. Member `modifiers` are always empty for every language: `src/Vdiff.Core/Model/ModelBuilder.cs` (about line 185) hard-codes them, and the schema README does not document this.
2. C++ constructors are emitted with kind `method` though the schema enum has `constructor` (`extractors/cpp-ts/src/extract.rs`, about line 696; pinned by cargo tests).
3. The C# semantic lane does not run on a target whose project files use an `Import` element (`unsupported-import`, CsprojEvaluator). This blocks the semantic measurement on the real target, so SPK-03's threshold decision rests on no measured share.
4. The C++/CLI normaliser leaves `gcnew` and `for each`, producing error nodes inside function bodies (`extractors/cpp-ts/src/clr.rs`, about lines 139 to 144); no types are lost.
5. Two private fixture shapes need re-picked commits that change class headers; the private C++ fixture needs its export macro in `blank`.

## Verification

- `dotnet build vdiff.sln -c Release`: 0 warnings, 0 errors.
- Task 3 verify filter (`RepoHygieneTests`, `PrivateFixtureTests`, `UnresolvedShareTests`): Passed 104, Failed 0 (2 m). The S3 record is `status: closed`; SPK-03 is ticked; the placeholder `Pending: recorded by plan 04-13` is gone.
- Full suite on the final tree (`dotnet test vdiff.sln -c Release --no-build --filter "Category!=MermaidCli"`, no private variables set): `Passed! - Failed: 0, Passed: 1801, Skipped: 0, Total: 1801` (25 m 54 s, single test assembly).
- `check-public-diff.sh --cached` reported `clean: no target names in diff` before the Task 3 commit.

## Known Stubs

None.

## Threat Flags

None. T-04-32 and T-04-33 are mitigated: only generic text and shape, status and date reached the repository; the metrics file is written under VDIFF_PRIVATE_OUT only.

## Self-Check: PASSED

- Files found: docs/spikes/S3-csharp-semantic-local.md, docs/trials/private-fixtures.md, .planning/REQUIREMENTS.md, tests/Vdiff.Tests/Fixtures/PrivateFixtures.cs.
- Commits found as ancestors of HEAD: `07fae32`, `b4dae0e`.
