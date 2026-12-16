---
gsd_state_version: "1.0"
current_phase: 05
current_phase_name: Differ
status: executing
stopped_at: Completed 05-07-PLAN.md
last_updated: "2026-12-16T12:18:12.730Z"
last_activity: 2026-12-16
last_activity_desc: Phase 05 execution started
state_head: 71b5bbe84fb8434880ffadbc212fe788a4018ad2
progress:
  total_phases: 9
  completed_phases: 4
  total_plans: 69
  completed_plans: 67
  percent: 44
---

# Project State

## Project Reference

See: .planning/PROJECT.md (updated 2026-12-13)

**Core value:** A reviewer understands a PR's structural change (which types, members and edges changed shape) from the diagram, without reading every file.
**Current focus:** Phase 05 — Differ

## Current Position

Phase: 05 (Differ) — EXECUTING
Plan: 8 of 9
Status: Ready to execute
Last activity: 2026-12-16 — Phase 05 execution started

Progress: [████░░░░░░] 44%

## Performance Metrics

**Velocity:**
- Total plans completed: 60
- Average duration: - min
- Total execution time: 0.0 hours

**By Phase:**

| Phase | Plans | Total | Avg/Plan |
|-------|-------|-------|----------|
| 01 | 18 | - | - |
| 02 | 13 | - | - |
| 4 | 15 | - | - |
| 3 | 14 | - | - |

**Recent Trend:**
- Last 5 plans: -
- Trend: -

*Updated after each plan completion*
**Per-Plan Metrics:**

| Plan | Duration | Tasks | Files |
|------|----------|-------|-------|
| Phase 01 P03 | 13 min | 3 tasks | 16 files |
| Phase 01 P04 | 28 min | 3 tasks | 4 files |
| Phase 01 P05 | 11 min | 2 tasks | 6 files |
| Phase 01 P06 | 15 min | 3 tasks | 6 files |
| Phase 01 P07 | 9 min | 2 tasks | 9 files |
| Phase 01 P08 | interrupted, ~40 min continuation | 2 tasks | 6 files |
| Phase 01 P09 | not timed | 2 tasks | 4 files |
| Phase 01 P10 | 45min | 3 tasks | 4 files |
| Phase 01 P11 | 25 min | 2 tasks | 5 files |
| Phase 01 P12 | 50min | 3 tasks | 7 files |
| Phase 01 P13 | resumed run | 3 tasks | 8 files |
| Phase 01 P14 | 40min | 3 tasks | 3 files |
| Phase 01 P15 | 45 min | 3 tasks | 9 files |
| Phase 01 P16 | 30 min | 3 tasks | 7 files |
| Phase 01 P17 | 46 min | 3 tasks | 8 files |
| Phase 01 P18 | 70 min | 3 tasks | 6 files |
| Phase 02 P01 | 23 min | 1 tasks | 10 files |
| Phase 02 P02 | 40 min | 2 tasks | 5 files |
| Phase 02 P04 | 75 min | 2 tasks | 8 files |
| Phase 02 P11 | 28 min | 2 tasks | 14 files |
| Phase 02 P03 | 21 min | 2 tasks | 12 files |
| Phase 02 P12 | 31 min | 2 tasks | 12 files |
| Phase 02 P05 | 28 min | 3 tasks | 12 files |
| Phase 02 P06 | 2 sessions (checkpoint split) | 3 tasks | 3 files |
| Phase 02 P07 | 29 min | 3 tasks | 6 files |
| Phase 02 P08 | 31 min | 3 tasks | 27 files |
| Phase 02 P09 | 37 min | 3 tasks | 4 files |
| Phase 02 P10 | 50 min | 3 tasks | 28 files |
| Phase 02 P13 | 14 min | 3 tasks | 7 files |
| Phase 04 P03 | 10 min | 2 tasks | 6 files |
| Phase 05 P01 | 18 min | 3 tasks | 9 files |
| Phase 05 P02 | 6 min | 2 tasks | 9 files |
| Phase 05 P03 | about 5 min | 2 tasks | 4 files |
| Phase 05 P04 | about 11 min | 2 tasks | 8 files |
| Phase 05 P05 | about 24 min | 2 tasks | 5 files |
| Phase 05 P06 | about 12 min | 2 tasks | 6 files |
| Phase 05 P07 | about 15 min | 3 tasks | 8 files |

## Accumulated Context

### Decisions

Decisions are logged in PROJECT.md Key Decisions table.
Recent decisions affecting current work:

- [Roadmap revision]: PO feedback (2026-11-16) "first test offline against a repository" made Phase 1 the Offline Tracer: the thinnest end-to-end `vdiff` run against a local git repository, with no Azure DevOps contact. Phases 2 to 9 harden what it starts; Phase 2 depends on Phase 1
- [Roadmap]: After Phase 1, phases follow the plan's unit order (U1 to U10); U3, U4 and U5 are one phase (Phase 4) with three parallel plans
- [Roadmap]: Spikes sit in the phase they gate: S2 in Phase 1 (ADR-001, basis of the tracer), S3 in Phase 4 (C# plan), S1 in Phase 8 (Publisher)
- [Roadmap]: S1 has no code dependency and can run at any time, but it must be recorded before Phase 7 closes; local Mermaid rendering is not gated by it
- [Roadmap]: TRC-01 to TRC-03 are new v1 requirements owned by Phase 1; R-05, R-10, R-13, R-20 and R-22 keep their original owner phases and are hardened there
- [Roadmap]: R-09 is owned by Phase 4 (extractors), not split across U3 and U4
- [Roadmap]: ACC-01 is owned by Phase 2 but reaches green only in Phases 5 to 7
- [Phase 01]: Plan 01-03: model and diff JSON stay provisional (vdiff-model/v0-tracer, vdiff-diff/v0-tracer); non-UTF-8 changed paths are unmodelled on both sides; Mermaid draws no base edges yet
- [Phase 01]: 01-04: --blank macro names are capped at 128 characters (CliOptions.MaxBlankNameLength)
- [Phase 01]: 01-04: synthetic-only guard flags a remote verb only as the first argument of a git call; ignore-rule guard requires a committed .gitignore as the source
- [Phase 01]: Plan 01-05: sidecar timeout and parse-budget overrides live in SidecarLimits.FromEnvironment; Default reads the process environment so CliApp is unchanged; caps are not overridable
- [Phase 01]: 01-06: sidecar depth cap of 128 on every recursive walk; each skipped subtree adds 1 to the file's error_nodes (main.rs adds extract_with_skips' count), so no protocol or C# change; a declaration is entered without counting a level
- [Phase 01]: 01-06: enumerators are members of kind enumerator with access none, enum underlying type is in bases, aliases are kind alias, conversion operators are methods named operator <type>; sidecar JSON shape unchanged, 01-08 output code should expect these values
- [Phase 01]: 01-07: duplicate member entries read 'member <key> of <type id> (N definitions)'; modified members keep both access and signature pairs; differ picks the first repeated key in total ordinal order
- [Phase 01]: 01-08: Mermaid trailing [state] tag and classDef-per-state format stays provisional until spike S1; an empty diff renders classDiagram plus three classDef lines
- [Phase 01]: 01-09: mermaid-cli 12.2.0 / puppeteer 25.17.0 pinned; check.mjs raises maxTextSize/maxEdges so >50,000-char diagrams are really parsed; MermaidWriter needed no change
- [Phase 01]: 01-10: Public trial record holds only the six-line block, run date and generic text; TRC-03 and SPK-02 recorded as met (single run passed, ADR-001 accepted 2026-11-16)
- [Phase 01]: 01-11: every Mermaid class id is prefixed C_ (total prefix instead of a keyword deny-list) so repository type names cannot equal a Mermaid keyword
- [Phase 01]: 01-12: resolve links by a segment walk (40-link budget, fail closed with a fixed message) in CliApp.RefuseUnsafeOut and trace-run.ps1; subst drives and 8.3 short names are an accepted limit (T-01-39)
- [Phase 01]: 01-13: --out accept-list on full path text with fixed UnsupportedRootMessage; outputs written via temp name + File.Move; containment re-checked before write (T-01-40 mitigated, tracked as T-01-43)
- [Phase 01]: 01-14: Write-LogFile reads GetAttributes (not Get-Item LinkType) so a dangling link is seen on Windows PowerShell 5.1; Test-NonDriveRoot uses -cnotmatch with the backslash as x5C
- [Phase 01]: 01-15 R-1/R-2: on Windows a link is followed only when its reported target is a drive-letter path (accept-list, C# and script); relative symlink targets refused too (T-01-47 accepted); volume GUID denylist removed
- [Phase 01]: 01-15 R-4/R-5: junction fixture is a raw FSCTL_SET_REPARSE_POINT write (no privilege) with a drive-letter decoy print name; Windows symbolic link form is manual-only in 01-VALIDATION.md
- [Phase 01]: 01-16: hold --out without delete sharing on Windows and write only by the handle's final path; Linux/macOS bounded by statement (H-1..H-8)
- [Phase 01]: 01-17: log directory held without delete sharing and written by final path in trace-run.ps1 (Add-Type, Windows only); VDIFF_PROTECTED_DIRS carries the vdiff root to the CLI; Linux and macOS bounded by statement (L-1..L-7)
- [Phase 01]: 01-18: a drive-root --out is written as typed (or exit 1 with the existing could-not-write line); never trim below the root (Path.GetPathRoot), not a bare length test; scripts/trace-run.ps1 unchanged and pinned by a two-host parity test
- [Phase 02]: 02-01: OutputWriter.FileNames names the output files once; sorted-listing tests use FileNames.Order(Ordinal); RepoHygieneTests.GeneratedFileNames left for 02-11 to decide
- [Phase 02]: 02-02: PipelineProblems negative cases are single-defect mutations of a clean baseline, each asserting its own rule tag
- [Phase 02]: 02-04: Ratchet.Evaluate branches on state alone (ordinal), broken runs are FAIL for every state, details are fixed text; FixtureReport takes the env getter as a parameter
- [Phase 02]: 02-11: RepoHygieneTests.GeneratedFileNames now aliases OutputWriter.FileNames (run.meta.json flagged as a generated name); RunMeta versions come from the sidecar response, not the model
- [Phase 02]: 02-03: BaseResolver.Resolve gives an edge without a target for a self match; Canonical tie-break serialises the element after canonicalising nested collections; OutputWriter.Serialize canonicalises ModelFile, DiffFile and RunMeta
- [Phase 02]: 02-12: TypeDiff has no type-level attribute pair (D-20); Canonical.Edges is built from Canonical.EdgeIdentity (D-23) and EdgeDiff rows sort by the same identity; ModelDiffer member order includes modifiers
- [Phase 02]: 02-05: DiffPresence treats renamed_from, rename and renamed_from_key as present exactly for state renamed; schemas add minLength 1 and unique modifiers on diff-side fields beyond the 02-03 tables (listed for the 02-06 freeze review)
- [Phase 02]: 02-06: v1 schemas frozen as written by 02-05 on owner approval 2026-11-21; SchemaFreezeTests pins SHA-256 over LF-normalised text
- [Phase 02]: 02-06: README presence wording fixed to 'exactly for state renamed' to match DiffPresence (wording only, not a schema revision)
- [Phase 02]: 02-07: accept mode fails closed (no expected/ dir is refused, a named absent or unloadable fixture still fails the run); SyntheticResult gained optional Run; Evaluate attaches MismatchDiff, which 02-09 must not log for private fixtures
- [Phase 02]: 02-08: three synthetic C++ fixtures committed with hand-written goldens, all pending/RED; tracked-file guard admits only tests/fixtures/<shape>/expected/{diff.json,summary.mmd}; member rename inside an id-matched type (small-cpp paint() vs show()) flagged for Phase 5
- [Phase 02]: 02-09: private-mode Run turns any exception outside a shape's own handling into one fixed console line, because IO exception text names a path
- [Phase 02]: 02-09: private-mode containment uses CliApp.IsSameOrUnder over FinalPath.Resolve of both paths and fails closed on an unresolvable path
- [Phase 02]: 02-10: csharp and cross-stack fixtures committed with hand-written goldens; all ten outputs pending/RED; Foo<> label, managed-wrapper stereotype and package class line pass the pinned mermaid-cli with no format change
- [Phase 02]: ACC-01 tracked Partial (not Complete) until Phase 7 per D-10; Phase 2 SUMMARYs record it as requirements-advanced
- [Phase 04]: 04-03: S3 record at docs/spikes/S3-csharp-semantic-local.md; hygiene guard is mechanical (no percent sign, no 40-hex run), names left to the private public-diff guard; SPK-03 stays unticked until 04-13
- [Phase 03]: Closed 2026-12-13 on owner UAT after re-verification: 03-07 truth 2 overridden (superseded by 999.2 / 04-14); live draft/fork run, checkout depth and timing moved to Phase 9 criteria 7, 6 and 4; reference-pack cache containment to backlog 999.4
- [Phase 04]: Closed 2026-12-12 on owner UAT (4/4): private 95% member check basis accepted, S3 closed on absent evidence, R-03 concurrency accepted without a concurrent test, judgment-tier prohibitions read as honoured

### Pending Todos

None yet.

### Blockers/Concerns

- [Phase 4] SPK-03 (S3) closed, owner-accepted 2026-12-12 on absent evidence: semantic C# did not run on the measured project, so the unresolved-share default stays. Re-measure once W1 is fixed. The runner question moves to the Phase 9 trial.
- [Phase 4] W1 (04-VERIFICATION.md): any project `Import` makes `CsprojEvaluator` return `unsupported-import`, so semantic C# is unreachable on legacy projects and on the real target. Accept the standard SDK and legacy import forms before the Phase 9 trial.
- [Phase 4] W2: closed 2026-12-14 by quick task 261214-gi4. C# member `modifiers` are filled (as written, minus access keywords; a partial member takes the union of both parts); C++ member modifiers stay `[]` and remain in the signature, as `docs/schema/README.md` now states.
- [Phase 4] W3 (review WR-02): a C# base edge `to` can name no type when one plain id repeats across files (`id#path`). Latent until Phase 5 reads `EdgeModel.To`.
- [Phase 4] W4: C++ constructors are emitted as kind `method`; the schema enum and the C# extractor use `constructor`.
- [Phase 4] W6/W7: private fixture shapes extract-class and cross-stack (C++ side) picked commits with no C++ types; re-pick before Phase 9. NuGet reachability from the target organisation is unverified (Phase 9).
- [Phase 4] Deferred review findings WR-01, WR-04, IN-01..IN-05 are in 04-REVIEW-DISPOSITION.md; 8 security items deferred with reasons in 04-SECURITY.md.
- [Phase 3] Closed 2026-12-13. Carried: backlog 999.3 (WR-02, disk-full read as a skip) and 999.4 (reference-pack cache root not checked by FindRefusal; a relative VDIFF_REFPACK_CACHE resolves inside the checkout). Info: `BudgetSettings.FromEnvironment` runs before the draft/fork skip (CliApp.cs:119), so an invalid `VDIFF_EXTRACT_*` value exits 1 on a PR that would be skipped.
- [Phase 8] SPK-01 (S1) is prepared but not run: `docs/spikes/S1-mermaid-in-ado-pr.md` is "ready to run (manual)" and needs the PO or an agent in the target organisation. It has no code dependency and can run any time; it must be recorded before Phase 7 closes, and it gates the PR-thread renderer default in Phase 8. It does not gate local Mermaid rendering.
- [Phase 1] Off-Windows test portability (backlog 999.1): the two fsmonitor tests cannot run their hook on Linux or macOS, so C47 is unverified on the default Ubuntu runner; fix before a Linux CI leg is added. GitObjectReaderTests.SamePath fails on macOS (/var link). Code fixes landed in 02-04; not yet run on Linux or macOS.
- [Phase 1] Open code-review advisories carried forward (01-REVIEW-DISPOSITION.md): WR-01..WR-06 (WR-03 asks for a repository test of the protected verdict, checked by hand in UAT test 11; WR-02 the I/O error branch prints the held path) and IN-01..IN-08.
- [Phase 2] azure-pipelines.yml has never run on Azure DevOps (owner-accepted 2026-11-24); hosted Windows and Linux legs are unproven.
- [Phase 2] Private fixtures are provisional (agent-picked, unreviewed, extract-class likely wrong); replace with owner-chosen PRs as soon as feasible, or when other work is blocked.
- [Phase 2] 15 code-review findings open (02-REVIEW-DISPOSITION.md). WR-04 and WR-05 are best fixed before the pipeline connects or the next private run; WR-06 affects `--blank`.
- [Phase 2] DiffPresence does not flag base_file/head_file on a side that does not exist; decide before Phase 5. The quick test run takes 56 s against a 30 s target (02-VALIDATION.md).
- [All] Repository is public (D15): no target names, identifiers or target-measured figures may be committed. Private results are recorded here without identifiers.

### Quick Tasks Completed

| # | Description | Date | Commit | Directory |
|---|-------------|------|--------|-----------|
| 261202-l5h | ADO probe pipeline for Phase 03 UAT tests 6, 8, 9 (posts nothing) | 2026-12-02 | 323ecd2 | [261202-l5h-ado-probe-pipeline-for-phase-03-uat-test](./quick/261202-l5h-ado-probe-pipeline-for-phase-03-uat-test/) |
| 261207-ljp | Phase 03 UAT follow-ups: remove the ADO probe pipeline and its guard tests (Phase 9 roadmap criterion in 0108f4c) | 2026-12-07 | 7c12135 | [261207-ljp-phase-03-uat-follow-ups-phase-9-checkout](./quick/261207-ljp-phase-03-uat-follow-ups-phase-9-checkout/) |
| 261211-irk | Fix csproj evaluator deep-nesting stack overflow and count auto-generated marker exclusions (phase 04 security audit) | 2026-12-11 | 644aa89 | [261211-irk-fix-csproj-evaluator-deep-nesting-stack-](./quick/261211-irk-fix-csproj-evaluator-deep-nesting-stack-/) |
| 261211-ux9 | Fix phase 04 review criticals CR-01..03 and WR-03 (csproj evaluator bounds, pack restores inside the budget) | 2026-12-11 | 1d6645e | [261211-ux9-fix-phase-04-review-criticals-cr-01-03-a](./quick/261211-ux9-fix-phase-04-review-criticals-cr-01-03-a/) |
| 261214-gi4 | Populate C# member modifiers (W2): as written minus access keywords; partial members union both parts; C++ stays empty | 2026-12-14 | 41623d2 | [261214-gi4-populate-c-member-modifiers-w2](./quick/261214-gi4-populate-c-member-modifiers-w2/) |
| 261214-k8f | Port the durable job runner into scripts/ (job-runner.py, _job_supervisor.py, 51 unittest tests) | 2026-12-14 | 007fb49 | [261214-k8f-port-the-durable-job-runner-into-scripts](./quick/261214-k8f-port-the-durable-job-runner-into-scripts/) |

## Deferred Items

Items acknowledged and deferred at milestone close, most recent first:

| Category | Item | Status | Deferred At | Milestone |
|----------|------|--------|-------------|-----------|
| *(none)* | | | | |

## Session Continuity

Last session: 2026-12-16T12:18:03.426Z
Stopped at: Completed 05-07-PLAN.md
Resume file: None
