---
phase: 04-extractors
plan: 05
subsystem: scope
tags: [default-exclusions, scope-filter, fixtures, config, R-03, R-02]

requires:
  - phase: 04-extractors
    provides: "04-01 effective config (VdiffConfig, EffectiveConfig, base-tree loader); 04-04 IExtractor seam and ScopeFilter extension claims"
provides:
  - "Vdiff.Core.Config.DefaultExclusions.Classify(path, DefaultExclusionSet, exclude globs) returning tests, designer, generated, build-output, vendored or config-exclude, or null; ExclusionLine(counts)"
  - "ScopeFilter(EffectiveConfig, extensions) and ScopeFilter.Decide(path) returning ScopeDecision(InScope, Rule); IsInScope delegates to it"
  - "One fixed stdout line counting excluded changed files per rule, none when nothing was excluded"
  - "FixtureFile.Config typed as the Core VdiffConfig; FixtureHarness.ConfigFileBytes; CliArguments(configAsFlags)"
  - "PrivateFixtures.ConfigRefusal for private fixtures that set keys other than include and blank"
affects: [04-06, 04-10, 04-13]

actuals:
  tokens: 21000
  tasks: 2
  commits: 2
plan_head_before: e20304afb955f13a2f52846418e1e649ca26da83
plan_head_after: 51e973979cc75d176ac2fa3f26a446ed5ca14244

tech-stack:
  added: []
  patterns:
    - "ScopeFilter is the single enforcement point for scope: extension claim, include globs, then DefaultExclusions.Classify; stateless and pure"
    - "Run notes carry rule names and counts only, never a path"
    - "Synthetic fixtures carry their config as .visualise-diffs.yml in both commits, so fixture runs use the base-tree loader"

key-files:
  created:
    - src/Vdiff.Core/Config/DefaultExclusions.cs
    - tests/Vdiff.Tests/Config/DefaultExclusionTests.cs
  modified:
    - src/Vdiff.Core/Scope/ScopeFilter.cs
    - src/Vdiff.Core/Pipeline/TracerPipeline.cs
    - tests/Vdiff.Tests/Fixtures/FixtureConfig.cs
    - tests/Vdiff.Tests/Fixtures/FixtureHarness.cs
    - tests/Vdiff.Tests/Fixtures/PrivateFixtures.cs
    - tests/Vdiff.Tests/Fixtures/FixtureHarnessTests.cs
    - tests/fixtures/README.md
    - docs/how-to/private-fixtures.md

key-decisions:
  - "Test-directory rule: segments equal to test or tests in any case, PascalCase suffix Tests case-sensitive (UnitTests), dotted suffixes .Test and .Tests in any case; contest and latest stay in scope"
  - "A changed file counts once under the rule that excluded its head side, else its base side; mode-only changes are not counted"
  - "ExclusionLine returns an empty string when nothing was excluded, so the pipeline adds no note"
  - "A fixture with a config section and a base tree that also carries .visualise-diffs.yml is refused as ambiguous; a head tree copy is allowed and is ignored by the run (D-03)"
  - "The private-config refusal is thrown from PrivateFixtures.RunShape as a FixtureException, so the existing per-shape handler writes error.txt and the FAIL line"

patterns-established:
  - "Exclusion counts are computed in TracerPipeline from ScopeFilter.Decide, not from the export"

requirements-completed: [R-03, R-02]

duration: interrupted by a machine restart; about 2 h wall clock, most of it test runs
completed: 2026-12-09
status: complete
---

# Phase 4 Plan 05: Default Exclusions and Shared Fixture Config Summary

**Overridable default exclusions (tests, designer, generated, build output, vendored, plus `exclude` globs) applied once in ScopeFilter and counted in one path-free stdout line; synthetic fixtures now write their config as `.visualise-diffs.yml` into both trees, so they exercise the same base-tree loader as real runs.**

## Accomplishments

- `DefaultExclusions.Classify` applies the six rules in the planned order on the repository-relative path; each default rule is turned off by `default_exclusions.<rule>: false` in the base config.
- `ScopeFilter.Decide` returns the rule; an excluded file is not extracted and is not in `unmodelled` (the model of a run with `tests/b.h` changed lists only `src/a.h`, and `unmodelled` is empty). An include glob does not override a rule.
- The run prints `vdiff: N changed file(s) excluded by scope rules (tests A, ...)` once, zero rules omitted, no line when nothing was excluded. Two runs over the same commits give byte-identical models and the same line.
- The fixture config section is the Core `VdiffConfig` with the same strict key check; the harness serialises it (LF, UTF-8 no BOM) into both commits. A head-side edit of the file is ignored. Private fixtures keep include and blank as flags and refuse every other key with the fixed message.

## Task Commits

1. Task 1 (tracer): overridable default exclusions at the scope step - a668e79
2. Task 2: fixtures carry their config as .visualise-diffs.yml - 51e9739

Tracer gate: Task 1's end-to-end tests (CLI runs over synthetic repositories, rules on and off, idempotency) passed before Task 2 began.

## Verification

- `dotnet test vdiff.sln -c Release --filter "Category!=MermaidCli"`: 1520 passed, 0 failed.
- Rust was not touched, so `cargo test` was not re-run.
- Ratchet: no fixture changed state; every committed fixture, including `small-cpp` whose `blank: [SYNTH_API]` now travels as a file, still matches its golden or its pending state. No `fixture.yml` state was edited.
- `check-public-diff.sh --cached` reported nothing before each commit.

## Deviations from Plan

### Auto-fixed Issues

**1. [Rule 1 - Bug] Existing harness test asserted the old flag-based error text**
- **Found during:** Task 2
- **Issue:** `RunAll_logs_the_exit_code_and_stderr_of_a_failed_run` expected stderr to mention `--blank`; with the config now read from the base-tree file, the loader's message names `blank in .visualise-diffs.yml`.
- **Fix:** The assertion now expects `blank in .visualise-diffs.yml`.
- **Files modified:** tests/Vdiff.Tests/Fixtures/FixtureHarnessTests.cs
- **Commit:** 51e9739

The Task 2 private-fixture tests live in FixtureHarnessTests.cs (a plan file) rather than PrivateFixtureTests.cs, which the plan does not list.

## Issues Encountered

A machine restart interrupted the first full-suite run; it was re-run from the start and passed.

## Known Stubs

None.

## Threat Flags

None. The exclusion line carries counts and rule names only (T-04-14); exclusions come only from the base-tree config and built-in rules (T-04-12); private config keys other than include and blank are refused (T-04-13).

## Self-Check: PASSED

- Files exist: DefaultExclusions.cs, DefaultExclusionTests.cs.
- Commits a668e79 and 51e9739 are ancestors of HEAD.
