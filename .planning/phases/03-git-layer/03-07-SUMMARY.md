---
phase: 03-git-layer
plan: 07
subsystem: git-layer
tags: [git, exclusions, unmodelled, differ, warnings, csharp, docs]

requires:
  - phase: 03-git-layer
    provides: ChangeSet with side kinds (03-04), TreeExporter skips and PipelineResult.BaseExport and HeadExport (03-05)
provides:
  - "Exclusions.Build(ChangeSet, ExportResult, ExportResult, ScopeFilter): both-model unmodelled entries for unreadable changes, their rename partners and every in-scope export skip"
  - "ExclusionReasons.Base/Head/Both, Code(side, reason), IsSideCoded(reason): the side-coded reason encoding (head-symlink, both-case-collision, ...)"
  - "TracerPipeline applies the exclusions, feeds the sidecar budget into the same set (rename partners included) and passes one identical unmodelled list to both models"
  - "ModelDiffer.ExcludedFilesWarning: one fixed warning in diff.json and report.html when either model lists a side-coded reason"
  - "private-fixtures.md: temporary-directory copy, --keep-trees warning, full-clone requirement"
affects: [03-08, 04-whole-repo-extraction, 05-diff, 07-goldens]

tech-stack:
  added: []
  patterns:
    - "an unreadable side excludes the path from both models; the side lives in the reason code, not the schema"
    - "budget skips decided for both sides before either side is read, then removed once"

key-files:
  created:
    - src/Vdiff.Core/Pipeline/Exclusions.cs
    - src/Vdiff.Core/Model/ExclusionReasons.cs
    - tests/Vdiff.Tests/Git/UnreadableSideTests.cs
  modified:
    - src/Vdiff.Core/Pipeline/TracerPipeline.cs
    - src/Vdiff.Core/Diff/ModelDiffer.cs
    - tests/Vdiff.Tests/Safety/HostileInputTests.cs
    - tests/Vdiff.Tests/Git/TreeExportTests.cs
    - tests/Vdiff.Tests/Diff/ModelDifferTests.cs
    - tests/Vdiff.Tests/Diff/ModelBuilderTests.cs
    - docs/how-to/private-fixtures.md

key-decisions:
  - "The side is encoded in the unmodelled reason as <side>-<reason> (Claude's discretion in D-11); the schema pattern ^[a-z][a-z0-9-]*$ already admits it"
  - "A side counts toward exclusion only when its own path is in scope: an out-of-scope side is never read, so its unreadability cannot hide the other side's real types"
  - "A budget-skipped file excludes the other path of its rename pair, with the skipping side's code, so the unskipped side cannot read as a removal or addition"
  - "The other side's sidecar budget is not recomputed after exclusions free some of it; one side may keep a little less than it could"

patterns-established:
  - "Reason codes in tests are built with ExclusionReasons.Code(...) and ExportReasons, never as literals"

requirements-completed: [R-01]

coverage:
  - id: D1
    description: "A changed in-scope file unreadable on one side is excluded from both models and listed in both with a side-coded reason; its types are never reported added or removed"
    requirement: R-01
    verification:
      - kind: integration
        ref: "tests/Vdiff.Tests/Git/UnreadableSideTests.cs (11 tests: symlink, over 4 MiB, case collision, rename, gitlink, budget, rename plus budget, unchanged skips, base-only skip, clean case)"
        status: pass
      - kind: integration
        ref: "tests/Vdiff.Tests/Safety/HostileInputTests.cs#A_header_over_4_MiB_on_head_is_excluded_from_both_models"
        status: pass
    human_judgment: false
  - id: D2
    description: "Both paths of a rename pair and every in-scope export skip (changed or not) are excluded together, so Phase 4's whole-repository extraction cannot bring false added types back"
    requirement: R-01
    verification:
      - kind: integration
        ref: "tests/Vdiff.Tests/Git/UnreadableSideTests.cs#A_rename_with_an_edit_whose_head_side_is_over_4_MiB_excludes_both_paths_from_both_models and #An_unchanged_in_scope_header_over_4_MiB_in_both_commits_is_listed_in_both_models_and_an_out_of_scope_one_is_only_counted"
        status: pass
    human_judgment: false
  - id: D3
    description: "diff.json and report.html carry one fixed warning whenever a run excluded files this way"
    requirement: R-01
    verification:
      - kind: unit
        ref: "tests/Vdiff.Tests/Diff/ModelDifferTests.cs#A_side_coded_reason_on_either_side_adds_the_excluded_files_warning_exactly_once"
        status: pass
      - kind: integration
        ref: "tests/Vdiff.Tests/Git/UnreadableSideTests.cs#A_header_that_becomes_a_symlink_is_listed_in_both_models_and_none_of_its_types_is_removed (warning in diff.json and report.html)"
        status: pass
    human_judgment: false
  - id: D4
    description: "private-fixtures.md states the temporary-directory copy, the --keep-trees caution and the full-clone requirement, in generic wording"
    requirement: R-01
    verification:
      - kind: other
        ref: "grep acceptance: 'Nothing is checked out and nothing is copied' 0, 'full clone' 1, 'temporary directory' 2; target-name guard printed clean"
        status: pass
    human_judgment: true
    rationale: "Whether the prose is clear to an operator is a reading judgment; the greps only prove the required phrases."

duration: not measured (the full suite alone took 31 min 41 s on a loaded machine)
completed: 2026-11-29
status: complete
actuals:
  tokens: 11200
  tasks: 2
  commits: 4
plan_head_before: 3b5b8258077ee5e61a78b57d2d7278b2b7aceee8
plan_head_after: 221e07a71fd6a28a6b641a7047547d95ef60b0f7
commits: 4
---

# Phase 3 Plan 07: Unreadable side excluded from both models Summary

**A changed file that cannot be read on one side (symlink, submodule, over 4 MiB, path-unsafe, case collision, left out by a limit) is now excluded from both models and listed in both as `<side>-<reason>`, so its types are never reported added or removed; the report carries one fixed warning, and the private-fixture recipe now states the temporary copy and the full-clone requirement.**

## Performance

- **Duration:** not measured (start time not captured)
- **Tasks:** 2 of 2
- **Files:** 10 (3 new, 7 edited); 7 are the plan's `files_modified`, 3 are noted under deviations

## Accomplishments

- `Exclusions.Build` excludes every changed entry with an unreadable in-scope side, with both paths of a rename pair, using the head side's reason when it has one. It then lists every other in-scope path either export skipped, changed or not. The code is `base-`, `head-` or `both-` plus the reason. A skip with reason `non-utf8-path` keeps the unprefixed code.
- `TracerPipeline.Run` removes excluded paths from both sides' candidates, applies the sidecar-input budget per side on what is left, adds each budget skip (and its rename partner) to the exclusions with `<side>-total-too-large`, and gives both models the same de-duplicated, path-sorted unmodelled list. `BuildSide` no longer decides anything; it reads accepted files and builds the model.
- `ModelDiffer.ExcludedFilesWarning` is added once when either model has a side-coded reason. It rides the existing warnings, so `report.html` shows it with no HtmlWriter change.
- `docs/how-to/private-fixtures.md` replaces "nothing is checked out and nothing is copied" with the temporary-directory description, warns against `--keep-trees` outside a private directory, and says the clone must be full (a partial or shallow clone now exits 1).

## Task Commits

1. **Task 1 (tracer): exclusion from both models** - `219f697` (feat)
2. **Task 2 RED: differ tests for the warning and side-coded reasons** - `6e0c895` (test; 3 of 65 fail, the rest compile and pass; the constant is declared so the tests compile)
3. **Task 2 GREEN: warning and recipe** - `d02a101` (feat)
4. **Doc comment retargeted** - `221e07a` (docs; comment only, after the full suite built)

**Plan metadata:** the commit holding this SUMMARY.

## Verification

- Tracer gate (Task 1 filter: UnreadableSideTests, HostileInputTests, TracerEndToEndTests, TreeExportTests, ChangeSetTests): `Passed! - Failed: 0, Passed: 108, Total: 108`. Per class: UnreadableSideTests 11, HostileInputTests 44 (unchanged), TracerEndToEndTests 4, TreeExportTests 32, ChangeSetTests 17. RED was observed first: 10 of the 11 new tests failed before the implementation, the clean-case test passed.
- Task 2 filter (ModelDifferTests, ModelBuilderTests, HtmlWriterTests, UnreadableSideTests): `Passed: 89, Failed: 0`. `grep -rn 'object-missing' src tests --include=*.cs | wc -l` is 0.
- Full suite `dotnet test vdiff.sln -c Release --filter "Category!=MermaidCli"`: **Passed 1169, Failed 0, Total 1169** (31 min 41 s). Baseline 1147 + 11 UnreadableSideTests + 11 in ModelDifferTests (3 warning cases, 1 no-warning case, 7 IsSideCoded rows; the reason theory keeps six rows) = 1169. The fixture harness reports the five fixtures as before.
- `cargo test --locked --manifest-path extractors/cpp-ts/Cargo.toml`: 105 passed, 0 failed.
- Acceptance greps: `class Exclusions` 1; `Exclusions.Build` in TracerPipeline 1 (after the comment-only commit `221e07a`); `IsSideCoded` in ExclusionReasons and in ModelDiffer at least 1 each; `full clone` 1; `temporary directory` 2; the old sentence 0. No tracked bin or obj files. The target-name guard printed `clean` before all three commits.

## Deviations from Plan

### Auto-fixed Issues

**1. [Rule 1 - Bug] The pipeline budget test asserted the retired one-sided result**
- **Found during:** Task 1
- **Issue:** `TreeExportTests.The_pipeline_reports_the_later_files_as_total_too_large_once_the_sidecar_budget_is_spent` expected unprefixed `total-too-large` in the head model only. The plan's own behaviour (both models, side-coded) makes that assertion wrong. The class is in Task 1's verify filter but not in `files_modified`.
- **Fix:** the test now expects `head-total-too-large` for both files in both models.
- **Files modified:** `tests/Vdiff.Tests/Git/TreeExportTests.cs`
- **Commit:** `219f697`

**2. [Rule 2 - missing correctness] A budget-skipped file must take its rename partner with it**
- **Found during:** Task 1 design
- **Issue:** plan step 3 says "every path the budget skips also joins the exclusions". With a rename whose head side is over the budget and whose base side is not, only the head path would be excluded, the base path would still be modelled, and its types would read as removed: the prohibition itself.
- **Fix:** `BudgetExclusions` adds the other path of the rename pair (when in scope) with the same code. A test covers it.
- **Files modified:** `src/Vdiff.Core/Pipeline/TracerPipeline.cs`, `tests/Vdiff.Tests/Git/UnreadableSideTests.cs`
- **Commit:** `219f697`

### Plan-compliance notes

**3. A side counts toward exclusion only when its own path is in scope.** The plan says an entry with a reason on either side is excluded. I apply the reason of a side only if that side's path is in scope: a rename from an out-of-scope file (say a text file over 4 MiB) to an in-scope header would otherwise lose the header's real types because of a side the tool never reads. In-scope cases behave exactly as the plan states. Flag for the verifier if the literal reading is wanted.
**4. Extra test file edits.** `UnreadableSideTests` also asserts the warning in `diff.json` and `report.html` (plan lists that only under ModelDifferTests and HtmlWriterTests).
**5. `ModelDiffer.ExcludedFilesWarning` is declared in the RED commit** so the differ tests compile; the behaviour arrives in the GREEN commit.
**6. Builds and tests ran inline.** This agent has no dispatch tool, so builds and tests ran in its own shell with output reduced to summary lines (as 03-05 noted). A first full-suite run finished while a second duplicate had been started by mistake; I stopped the duplicate's processes (found by this worktree's path) and used the first run's result.
**7. Plan head ledger.** The `gsd-plan-head-before` ledger file was not created before the first commit; `plan_head_before` is the known worktree base from the dispatch, and `commits` was measured with `git rev-list --count`.
**8. Comment-only commit after the full suite built.** `221e07a` changed one doc comment; `dotnet build` of Vdiff.Core succeeded with 0 warnings afterwards, and the full suite built from the tree before it.
**9. Co-author line.** Commits end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`, as the dispatch and earlier executors in this phase used.

**Total deviations:** 2 auto-fixed, 7 compliance notes.

## Known Stubs

None.

## Threat Flags

None. T-03-19 is mitigated as planned: every unreadable change, rename partner and export skip is excluded from both models with a side-coded reason, the budget feeds the same set, and the fixed warning states the limit of the guarantee. T-03-20 is mitigated: the how-to now describes the temporary copy and warns against `--keep-trees`.

## Known limits (disclosed, not hidden)

- The sidecar's own `parse-timeout` and `parse-error` entries stay one-sided and unprefixed (unchanged from Phase 1), so a type in a file the sidecar gives up on can still read as added or removed. Out of this plan's scope.
- The D-11 warning fires only on side-coded reasons (the plan's flagged assumption, kept): a run whose only exclusions are `non-utf8-path` paths gets the per-side "file(s) not modelled" warning but not the D-11 sentence. Widening it is one condition in `ModelDiffer`.
- After exclusions, the other side's sidecar budget is not recomputed, so one side can leave a small file out that would have fitted. The result is deterministic and the file is listed in both models.

## Next

03-08 runs the pipeline end to end and is independent of this plan's output. Phase 4's whole-repository extraction can rely on every in-scope path left out of either tree being listed in both models.

## Self-Check: PASSED

Files exist: `src/Vdiff.Core/Pipeline/Exclusions.cs`, `src/Vdiff.Core/Model/ExclusionReasons.cs`, `tests/Vdiff.Tests/Git/UnreadableSideTests.cs` (each committed). Commits `219f697`, `6e0c895`, `d02a101` and `221e07a` are ancestors of HEAD.
