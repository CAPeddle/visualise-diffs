---
phase: 03-git-layer
verified: 2026-11-29T00:00:00Z
status: human_needed
score: 12/12 must-haves verified
covered_files: [".planning/phases/03-git-layer/03-01-PLAN.md",".planning/phases/03-git-layer/03-01-SUMMARY.md",".planning/phases/03-git-layer/03-02-PLAN.md",".planning/phases/03-git-layer/03-02-SUMMARY.md",".planning/phases/03-git-layer/03-03-PLAN.md",".planning/phases/03-git-layer/03-03-SUMMARY.md",".planning/phases/03-git-layer/03-04-PLAN.md",".planning/phases/03-git-layer/03-04-SUMMARY.md",".planning/phases/03-git-layer/03-05-PLAN.md",".planning/phases/03-git-layer/03-05-SUMMARY.md",".planning/phases/03-git-layer/03-06-PLAN.md",".planning/phases/03-git-layer/03-06-SUMMARY.md",".planning/phases/03-git-layer/03-07-PLAN.md",".planning/phases/03-git-layer/03-07-SUMMARY.md",".planning/phases/03-git-layer/03-08-PLAN.md",".planning/phases/03-git-layer/03-08-SUMMARY.md",".planning/phases/03-git-layer/03-09-PLAN.md",".planning/phases/03-git-layer/03-09-SUMMARY.md","docs/how-to/private-fixtures.md","docs/schema/README.md","docs/schema/vdiff-run-meta-v1.schema.json","docs/schema/vdiff-skip-v1.schema.json","src/Vdiff.Core/Ado/AdoPullRequestClient.cs","src/Vdiff.Core/Ado/PrContext.cs","src/Vdiff.Core/Cli/CliApp.cs","src/Vdiff.Core/Cli/CliOptions.cs","src/Vdiff.Core/Diff/ModelDiffer.cs","src/Vdiff.Core/Extraction/CppSidecar.cs","src/Vdiff.Core/Git/ChangeSet.cs","src/Vdiff.Core/Git/ComparisonResolver.cs","src/Vdiff.Core/Git/GitObjectReader.cs","src/Vdiff.Core/Git/PathRules.cs","src/Vdiff.Core/Git/TreeExporter.cs","src/Vdiff.Core/Model/Canonical.cs","src/Vdiff.Core/Model/ExclusionReasons.cs","src/Vdiff.Core/Model/RunMeta.cs","src/Vdiff.Core/Model/SkipFile.cs","src/Vdiff.Core/Output/OutputWriter.cs","src/Vdiff.Core/Output/TreeWorkspace.cs","src/Vdiff.Core/Pipeline/Exclusions.cs","src/Vdiff.Core/Pipeline/TracerPipeline.cs","src/Vdiff.Core/Process/BoundedProcess.cs","tests/Vdiff.FakeSidecar/Program.cs","tests/Vdiff.Tests/Ado/DraftLookupTests.cs","tests/Vdiff.Tests/Ado/PrAnalysisTests.cs","tests/Vdiff.Tests/Ado/PrContextTests.cs","tests/Vdiff.Tests/Ado/PrSkipTests.cs","tests/Vdiff.Tests/CliOptionsTests.cs","tests/Vdiff.Tests/Contract/CanonicalSerialisationTests.cs","tests/Vdiff.Tests/Contract/ContractSamples.cs","tests/Vdiff.Tests/Contract/SchemaFreezeTests.cs","tests/Vdiff.Tests/Contract/SchemaParityTests.cs","tests/Vdiff.Tests/Contract/SchemaSupport.cs","tests/Vdiff.Tests/Contract/SchemaValidationTests.cs","tests/Vdiff.Tests/Diff/ModelBuilderTests.cs","tests/Vdiff.Tests/Diff/ModelDifferTests.cs","tests/Vdiff.Tests/Git/ChangeSetTests.cs","tests/Vdiff.Tests/Git/ExportPlanTests.cs","tests/Vdiff.Tests/Git/HunkTests.cs","tests/Vdiff.Tests/Git/IncompleteCloneTests.cs","tests/Vdiff.Tests/Git/MergeBaseTests.cs","tests/Vdiff.Tests/Git/PathRulesTests.cs","tests/Vdiff.Tests/Git/TreeExportTests.cs","tests/Vdiff.Tests/Git/TreeLocationTests.cs","tests/Vdiff.Tests/Git/UnreadableSideTests.cs","tests/Vdiff.Tests/GitObjectReaderTests.cs","tests/Vdiff.Tests/Output/DeterminismTests.cs","tests/Vdiff.Tests/Process/ChildEnvironmentTests.cs","tests/Vdiff.Tests/Safety/HostileInputTests.cs","tests/Vdiff.Tests/Support/FakeAdoHandler.cs","tests/Vdiff.Tests/Support/SupportTests.cs","tests/Vdiff.Tests/Support/SyntheticRepo.cs","tests/Vdiff.Tests/TracerEndToEndTests.cs"]
covered_digest: "v4:sha256:fa8eb421585893d77e9e31ada2b544e703361363b4185ca972fe5e8d45b4d11b"
behavior_unverified: 0
overrides_applied: 0
deferred:
  - truth: "SC3 for a pipeline run queued by hand without the PR variables (the draft or fork PR's branch queued outside the PR's build validation) exits 0 and posts nothing"
    addressed_in: "Phase 9"
    evidence: "ROADMAP Phase 9 criterion 5: 'The job runs vdiff --pr only when Build.Reason is PullRequest, so a hand-queued run without PR variables neither fails nor posts (carried from Phase 3 SC3, owner decision 2026-11-26)'. CONTEXT D-23."
  - truth: "A full-history checkout (fetchDepth: 0) and the job token mapped into the step, so the git layer has the history it needs and the draft lookup has its token"
    addressed_in: "Phase 9"
    evidence: "CONTEXT Deferred Ideas: 'fetchDepth: 0 and passing the job token in the pipeline template (Phase 9)'."
  - truth: "R-01's second half, 'extract a full model of both commits' (whole-repository extraction over the two exported trees)"
    addressed_in: "Phase 4"
    evidence: "REQUIREMENTS.md coverage note: 'R-01 is owned by Phase 3 (head/base resolution and both trees); extraction of both commits happens in Phase 4.' CONTEXT: whole-repo extraction is not in this phase."
human_verification:
  - test: "UNVERIFIED-PROHIBITION (human review recommended), 03-01: 'MUST NOT leave exported target source on disk after a run ends unless --keep-trees'. Non-authoritative LLM-judge verdict: upheld. Evidence: CliApp.Run finally block calls workspace.Finish(keepTrees); tests A_run_exports_both_trees_and_deletes_them_afterwards_leaving_the_repository_unchanged, A_hook_that_throws_after_the_pipeline_gives_exit_1_and_still_deletes_the_trees, Keep_trees_on_a_failed_run_keeps_the_trees_and_prints_the_same_line_while_a_run_without_the_flag_deletes_them."
    expected: "Owner confirms the prohibition is satisfied, including on a hard kill (a killed process cannot run its finally block; no sweep exists by D-06)."
    why_human: "Judgment-tier prohibition (ADR-550 D3/D4); autonomous verify may not mark it resolved."
  - test: "UNVERIFIED-PROHIBITION (human review recommended), 03-01: 'MUST NOT write anything into the analysed repository while exporting its trees'. Non-authoritative verdict: upheld. Evidence: no git write verb in src (only rev-parse, ls-tree, cat-file, diff-tree, merge-base, version); RepoSnapshot before/after assertions in TreeExportTests and the Phase 1 RepoUnchangedMatrixTests (cited from the orchestrator's full-suite run)."
    expected: "Owner confirms."
    why_human: "Judgment-tier prohibition."
  - test: "UNVERIFIED-PROHIBITION (human review recommended), 03-06: 'MUST NOT fetch, lazy-fetch or contact any git remote'. Non-authoritative verdict: upheld. Evidence: no fetch, pull or clone verb in src; GIT_NO_LAZY_FETCH=1 in GitCommand.BuildEnvironment (BoundedProcess.cs:340); the blob:none and tree:0 tests assert every missing object is still missing after the run; RepoHygieneTests.Test_and_script_sources_cannot_reach_a_remote guards test and script sources."
    expected: "Owner confirms."
    why_human: "Judgment-tier prohibition."
  - test: "UNVERIFIED-PROHIBITION (human review recommended), 03-07: 'MUST NOT report a type as added or removed because its file could not be read on one side'. Non-authoritative verdict: upheld for the side-coded export reasons. Evidence: Exclusions.Build and the 11 UnreadableSideTests. Known residual disclosed in 03-07 SUMMARY: the sidecar's own parse-timeout and parse-error entries stay one-sided, so a type in a file the sidecar gives up on can still read as added or removed."
    expected: "Owner confirms the residual is acceptable until a later phase."
    why_human: "Judgment-tier prohibition with a disclosed residual."
  - test: "UNVERIFIED-PROHIBITION (human review recommended), 03-09: 'MUST NOT send any request to Azure DevOps other than the one read-only GET, and MUST NOT post, update or delete anything'. Non-authoritative verdict: upheld. Evidence: HttpMethod.Get is the only HTTP method in src; DraftLookupTests.The_lookup_is_one_read_only_get_with_the_bearer_token_and_no_body and A_fork_pull_request_makes_no_request_at_all_even_when_the_script_says_draft."
    expected: "Owner confirms."
    why_human: "Judgment-tier prohibition."
  - test: "UNVERIFIED-PROHIBITION (human review recommended), 03-09: 'MUST NOT treat an unreadable or malformed draft state as not-draft'. Non-authoritative verdict: upheld, with the D-22 carve-out that an absent isDraft key is not a draft. Evidence: AdoPullRequestClient.Parse (non-boolean isDraft throws), the 20-case matrix A_lookup_that_cannot_be_read_exits_one_with_a_fixed_message_and_writes_nothing."
    expected: "Owner confirms, and confirms the D-22 absent-key rule against the real response body (next item)."
    why_human: "Judgment-tier prohibition."
  - test: "Draft and fork detection against a real Azure DevOps organisation (03-VALIDATION manual row 1). Open a draft PR and a fork PR; queue the draft PR's build validation by hand from the PR; queue the pipeline by hand for the draft PR's branch."
    expected: "Draft and fork runs exit 0 with skip.json and no thread. The by-hand build validation exits 0 with skip.json. The by-hand pipeline run has no PR variables and exits 1 with the not-a-pull-request-build message and posts nothing; SC3 holds for that shape only once Phase 9 gates on Build.Reason."
    why_human: "No Azure DevOps organisation is connected. The draft path is verified here only against a local fake HttpMessageHandler (CONTEXT specifics require this statement)."
  - test: "Real REST body for D-22 and the token scope. In the real pull-request GET response, check whether isDraft is present for a draft PR and absent or false for a non-draft PR; confirm the job token can read it."
    expected: "A draft PR returns isDraft true. If a draft PR's body ever lacks the key, D-22's absent-means-not-draft rule would run the analysis on a draft and must be revisited."
    why_human: "Needs a real organisation; D-22 itself says 'confirm against the real body at the first connected run'."
  - test: "Merge-commit parent order and origin ref (03-VALIDATION manual row 2, 03-08 assumption A2). In the job log of the first connected run record git log -1 --format=%P of Build.SourceVersion and git branch -r."
    expected: "Build.SourceVersion has two parents with the PR source commit second (D-17), and refs/remotes/origin/<target> exists on the agent. If the parent order differs, D-17 silently uses the origin fallback; if origin/<target> is also absent the run exits 1 with the no-target-tip message."
    why_human: "Needs a real agent checkout."
  - test: "R-26 timing on a full-size target (03-VALIDATION manual row 3). Measure tree export time and the hunk call's time (03-04 call B) at the first connected trial."
    expected: "Export and hunk call finish well inside the 5-minute P90 budget; the hunk call stays under its 5 minute and 256 MiB caps (a breach exits 1 by D-24)."
    why_human: "Only a synthetic probe (about 1,170 files/s) exists."
  - test: "Owner decision on code-review WR-03 and D-17's 'otherwise'. ComparisonResolver.ResolvePullRequest calls reader.ResolveCommit(sourceVersion) unconditionally, so a Build.SourceVersion that is not in the object store aborts with exit 1 instead of using the origin/<target> fallback. The fallback is built and tested for a merge commit whose second parent is not the source commit (MergeBaseTests.A_merge_whose_second_parent_is_another_commit_is_not_trusted_for_its_first_parent) and for Build.SourceVersion equal to the source commit (A_build_source_version_equal_to_the_source_commit_falls_back_to_the_origin_ref). The absent-merge-commit case is neither promised in the 03-08 plan nor tested."
    expected: "Owner states whether 'otherwise fall back' includes an absent merge commit. If yes, change ResolvePullRequest and add a test; if no, say so in D-17 and the class comment."
    why_human: "D-17's wording is ambiguous on this case and SC1 holds for the standard build, where Build.SourceVersion is the checked-out commit."
  - test: "Owner decision on code-review WR-01 (reused --out). WriteAll never removes a stale skip.json and WriteSkip never removes the six run files. No test covers a reused --out; every skip test starts from an empty directory."
    expected: "Owner decides whether each mode should own its directory (delete the other mode's files), or whether Phase 9 guarantees a fresh --out. Phases 8 and 9 detect a skip by reading skip.json, so a stale file would misreport."
    why_human: "Design choice; the plan truth 'skip.json is the only file under --out' holds for a fresh directory."
  - test: "Owner triage of the five open code-review warnings (all 'open' in 03-REVIEW-DISPOSITION.md): WR-01, WR-02, WR-03, WR-04, WR-05."
    expected: "Each is fixed, deferred with a reference, or accepted with a reason. WR-04 (target branch names with + # @ ! or non-ASCII fail closed with exit 1 although the name is used only in the fallback) and WR-05 (git started by bare name on Windows, so a git.exe in the PR's checked-out working directory can win the search) are the two with real-world reach. WR-02 matches 03-05 truth 2 as written and is not a plan violation."
    why_human: "Disposition is the owner's."
---

# Phase 3: Git Layer Verification Report

**Phase Goal:** Given an Azure DevOps PR context, the tool knows exactly what to compare and which PRs to leave alone.
**Verified:** 2026-11-29
**Status:** human_needed
**Re-verification:** No, initial verification

The goal is achieved in the code, and I found no gap that blocks it. The status is `human_needed` for three reasons. Six judgment-tier prohibitions carry only a non-authoritative verdict. The manual-only rows need a real Azure DevOps organisation. Two owner decisions are open (WR-03, WR-01).

## Evidence base

- `Category=Git` run by me: `dotnet test tests/Vdiff.Tests/Vdiff.Tests.csproj -c Release --filter "Category=Git"` gave Passed 364, Failed 0, Skipped 0, 9 m 8 s. It covers all of `tests/Vdiff.Tests/Git/` and `tests/Vdiff.Tests/Ado/`.
- Orchestrator-measured, not re-run by me: full suite 1346 passed on a tree byte-identical to HEAD's source; `cargo test --locked` 105 passed. I cite these for the Contract, `ChildEnvironmentTests`, `DeterminismTests`, `CliOptionsTests`, `HostileInputTests` and `RepoUnchangedMatrixTests` truths, which my filter does not run.
- `verify.artifacts` and `verify.key-links` on all nine plans: every artifact passes (37/37 across the plans) and every key link is verified (22/22).
- No `TBD`, `FIXME`, `XXX`, `TODO`, `HACK` or `NotImplementedException` in any source file changed by the phase. All nine SUMMARYs say "Known Stubs: None"; I confirmed that for the source.
- The repository's `scripts/check-public-diff.sh` does not exist in this clone, so I did not run it. A grep of `src`, `docs`, `tests` and the phase directory for the names I could think of found nothing; I do not have the private name list, so this is not a substitute for the guard.

## Goal Achievement

### Roadmap success criteria (the contract)

| # | Truth | Status | Evidence |
|---|-------|--------|----------|
| SC1 | From the PR variables the tool resolves head and base (base = `merge-base(target tip, head)`), and exports raw trees of both commits to a temp directory so both are available | VERIFIED | `PrContext.FromEnvironment` validates every variable. `ComparisonResolver.ResolvePullRequest` (ComparisonResolver.cs:37-68): head = `ResolveCommit(sourceCommitId)`; tip = merge commit's first parent when its second parent is head, else `refs/remotes/origin/<target>`; base = first line of `git merge-base --all`. `CliApp.Run` creates `TreeWorkspace`, `TracerPipeline.Run` exports both sides with `TreeExporter.Export` and reads changed files only from the exported trees. Tests: `PrAnalysisTests.A_pull_request_is_compared_from_its_branch_point_and_not_from_the_moved_target_or_the_merge_commit`, `When_the_target_did_not_move_the_base_is_the_target_tip_itself`, `MergeBaseTests` (16), `TreeExportTests.Export_writes_the_stored_bytes_whatever_autocrlf_attributes_and_filters_say`, `A_run_exports_both_trees_and_deletes_them_afterwards_leaving_the_repository_unchanged`. Real-agent facts (parent order, `origin/<target>` presence) are in human verification. One warning: WR-03. |
| SC2 | Lists changed files, finds rename pairs with a similarity score, maps diff hunks to source spans; unit tests on a scripted repo pass | VERIFIED (as amended by D-18/D-21) | `GitObjectReader.ListChanges` runs `diff-tree -r -z --raw -M50% -l1000` and a second zero-context, whitespace-blind `-p` call; `ParseDiffTree` keeps every changed path, each side's kind and blob id, and a score on each `RenamePair`; `ParseHunks` returns old/new line ranges joined by blob ids. `ChangeSetTests` (17 facts) and `HunkTests` (31) pass inside the 364. "Source spans" here means line ranges per side; turning them into member spans is Phase 5 (D-18: internal records, no output file). |
| SC3 | A draft PR and a fork PR are each skipped: no thread is posted and the run exits 0, for PR-triggered builds that carry the PR variables (narrowed by D-23) | VERIFIED against a fake endpoint only | `CliApp.Run` lines 145-172: `IsFork` skips before any network or history call; one read-only GET decides draft; `forkSource` in the response is a second fork signal. `Skip` writes `skip.json` only, prints one fixed line, returns 0. Tests: `PrSkipTests` (6, including the depth-1 checkout), `DraftLookupTests` (13, including the fail-closed matrix and token secrecy). The hand-queued shape exits 1 by D-23 (`PrAnalysisTests.Without_the_pull_request_variables_a_hand_queued_run_exits_one_before_any_git_call`); Phase 9 SC5 completes it (deferred). The draft path has never touched a real organisation. |

### Plan truths (grouped by plan)

| # | Plan | Truth group | Status | Evidence |
|---|------|-------------|--------|----------|
| 4 | 03-01 | Offline run exports both whole trees raw to a temp dir, reads from them, never straight from git objects; symlink and gitlink never followed; repo unchanged; trees deleted on success and failure, kept with `--keep-trees`; tree root judged like `--out`; BAD-size exits 1; base = head and empty-tree edges; byte-identical across temp parents | VERIFIED | `TreeExporter`, `TreeWorkspace`, `TracerPipeline.cs:63-64`; `ReadBlobs` is gone (grep finds none). Tests: `TreeExportTests` (29 facts), `TreeLocationTests` (7), all inside the 364. Determinism across temp parents is `DeterminismTests`, taken from the orchestrator run. |
| 5 | 03-02 | `other_merge_bases` optional trailing property, run-meta hash re-pinned once; `vdiff-skip-v1` schema closed, pinned and in parity with `SkipFile`; owner contract review recorded | VERIFIED | `docs/schema/vdiff-skip-v1.schema.json` (closed, required schema/vdiff_version/reason, enum fork/draft); `other_merge_bases` in the run-meta schema (not in `required`); `03-02-SUMMARY.md` carries `contract-review: approved 2026-11-27`. Pins and parity are `SchemaFreezeTests`, `SchemaParityTests`, `SchemaValidationTests`, taken from the orchestrator run. |
| 6 | 03-03 | No git or sidecar child receives `SYSTEM_ACCESSTOKEN` or `AZURE_DEVOPS_EXT_PAT`; git in the C locale with hardening intact; scripted-repo helpers for every history shape | VERIFIED | `ChildEnvironment.SecretVariables` (BoundedProcess.cs:259), `LC_ALL=C` and `GIT_NO_LAZY_FETCH=1` (BoundedProcess.cs:337-340). `ChildEnvironmentTests` (5), `SupportTests`: orchestrator run. The end-to-end token case `DraftLookupTests.The_token_is_read_from_the_process_environment_cleared_and_never_reaches_a_child` ran in the 364. |
| 7 | 03-04 | Change list covers every changed path with explicit 50% and limit 1000; rename limit hit reported on one stdout line; per-side kinds; hunks zero-context, whitespace-blind, attribute-immune, joined by blob ids; ordinal order; internal records only; hunk cap exits 1 (D-24) | VERIFIED | `ChangeSet.cs`, `GitObjectReader.ListChanges`, `ParseDiffTree`, `ParseHunks`, `HunkArguments` (`-w --ignore-blank-lines --text --no-textconv --no-ext-diff`). `ChangeSetTests`, `HunkTests` in the 364. The 5-minute and 256 MiB cap is enforced through `BoundedProcess`; its real-size timing is a human item. |
| 8 | 03-05 | Hostile-tree path rules, case collisions, tiered total and file-count limits, out-of-scope count line | VERIFIED (truth 3 as amended by D-26) | `PathRules.Check`, `TreeExporter.Plan` (collision keys on `Normalize(FormC)` plus `OrdinalIgnoreCase`; `Normalize` is a no-op under `InvariantGlobalization`, so only case collisions are detected, which is what D-26 settles). `CreateNew` stays the safety net. `PathRulesTests` (6), `ExportPlanTests` (10), `TreeExportTests`. The original NFC/NFD wording is not met and is no longer required. |
| 9 | 03-06 | Partial, damaged and shallow clones exit 1 naming `fetchDepth: 0`; nothing fetched | VERIFIED | `GitObjectReader.IsShallow`, `ShallowCloneMessage`, `ResolveCommit` (line 163). `IncompleteCloneTests` (5): blob:none, tree:0, out-of-scope missing object, shallow missing base. Each asserts the missing objects are still missing. |
| 10 | 03-07 | A file unreadable on one side is excluded from both models with `<side>-<reason>`; rename partners go together; D-11 warning; private-fixtures how-to updated | VERIFIED | `Exclusions.Build`, `ExclusionReasons`, `ModelDiffer.ExcludedFilesWarning`, `docs/how-to/private-fixtures.md` (temp copy and full-clone text present). `UnreadableSideTests` (11). Deviation 3 judged below. |
| 11 | 03-08 | `--pr` is the only way into PR mode; head = `SourceCommitId`; D-17 target tip rule with origin fallback and exit 1; base = first of `merge-base --all` with others recorded; no merge base exits 1; shallow messages; PR variables fail closed; trees under `Agent.TempDirectory` | VERIFIED (one case unpromised, see WR-03) | `PrContext`, `ComparisonResolver`, `CliApp.cs:120,185-194`. `PrAnalysisTests` (8), `MergeBaseTests` (16), `PrContextTests` (13). The fallback is tested for a wrong second parent and for `Build.SourceVersion` equal to the source commit. An absent merge commit is not promised by the plan and not tested. |
| 12 | 03-09 | Fork skipped before any request; one read-only GET for non-fork; fail closed on every unreadable result; token read once and removed before the first child; https only, no redirect, 30 s, 2 MiB; depth-1 skips work; shared builders keep 03-08's tests passing | VERIFIED | `AdoPullRequestClient` (`AllowAutoRedirect = false`, `HttpMethod.Get`, 30 s, 2 MiB, content type, `pullRequestId` match, boolean `isDraft`), `CliApp.cs:125-172`. `DraftLookupTests` (13), `PrSkipTests` (6), `PrContextTests`. |

**Score:** 12/12 truths verified (3 roadmap criteria plus 9 plan truth groups); 0 present-but-behavior-unverified. Every behaviour-dependent truth (cleanup on failure, nothing fetched, token never in a child, fork skipped before any request, repository unchanged) has a named passing test.

### D-22 to D-26 as applied

| Decision | Applied | Evidence |
|----------|---------|----------|
| D-22 absent `isDraft` is not a draft | Yes | `AdoPullRequestClient.Parse` lines 137-147; `DraftLookupTests.A_body_without_an_isDraft_key_means_not_a_draft_and_the_analysis_runs`. Real-body confirmation is a human item. |
| D-23 SC3 covers PR-triggered builds | Yes | No PR variables gives `NotAPullRequestBuildMessage`, exit 1; Phase 9 SC5 carries the other shape. |
| D-24 hunk cap exits 1 | Yes | `ListChanges` runs call B over every changed file with the 5 min / 256 MiB limits and throws on a breach. |
| D-25 13-file plans | Not a verifiable code property | Plans 03-01 and 03-02 list 13 files each in `files_modified`. |
| D-26 case-only collisions | Yes | `TreeExporter.Plan`; `Two_spellings_of_one_accented_name_collide_where_the_runtime_normalises_and_never_overwrite_each_other` and `Case_folding_of_non_ascii_names_works_without_normalisation_support`. |

### Judgement calls

- **03-07 deviation 3 (a reason on either side narrowed to in-scope sides).** Accepted. `Exclusions.Build` (lines 38-50) reads a side's reason only when that side's path is in scope. An out-of-scope side is never exported for analysis and has no model entries, so a symlink or oversized file at an out-of-scope path can never turn a type `added` or `removed`. The narrowing matches the prohibition's own wording and `UnreadableSideTests.An_unchanged_in_scope_header_over_4_MiB_in_both_commits_is_listed_in_both_models_and_an_out_of_scope_one_is_only_counted` pins it. The one case it shifts, an in-scope head file renamed from an out-of-scope base path, still models head correctly because the base had no C++ model to begin with.
- **03-08 assumption A2 (`refs/remotes/origin/<target>` exists on the agent).** Unconfirmed until a connected run. It matters only when the merge commit's parents do not give the tip, so the standard path does not depend on it. Recorded as a human item.
- **WR-03 against D-17 and SC1.** D-17 says: first parent "after verifying that the second parent is `SourceCommitId`; otherwise fall back to `origin/<target>`". The "otherwise" attaches to a failed parent check. A merge commit that is absent from the object store fails earlier, in `ResolveCommit`, with exit 1. In a standard PR build `Build.SourceVersion` is the checked-out commit, so SC1 holds. The finding is real and the case is unpromised, so it is a warning and an owner decision, not a FAILED truth.

### Requirements Coverage

| Requirement | Source Plans | Description | Status | Evidence |
|-------------|--------------|-------------|--------|----------|
| R-01 | 03-01, 03-02, 03-03, 03-04, 03-05, 03-06, 03-07, 03-08 | Resolve head and base (merge-base) from ADO PR variables and extract a full model of both commits | SATISFIED for Phase 3's half | Head/base resolution, both exported trees, change list, renames, hunks: SC1 and SC2. The "full model of both commits" half is owned by Phase 4 per the REQUIREMENTS.md note (deferred). |
| R-04 | 03-02, 03-03, 03-09 | Skip draft and fork PRs; no thread, exit 0 | SATISFIED in code, unproven against a real organisation | SC3. The manual-only row stays open. |

Both IDs appear in PLAN frontmatter and in REQUIREMENTS.md (`[x]`, traceability row "Complete"). REQUIREMENTS.md maps no other ID to Phase 3, so nothing is orphaned. Note: both rows were already ticked Complete before the manual-only checks and the owner items above were done.

### Required Artifacts and Key Links

All 37 declared artifacts across the nine plans pass `verify.artifacts` (exist, substantive, contain their pattern). All 22 key links pass `verify.key-links`. Level 3 and 4 spot checks: `PrContext` feeds `ComparisonResolver` and `AdoPullRequestClient` in `CliApp.Run`; `Exclusions.Build` feeds both models in `TracerPipeline`; `OutputWriter.WriteSkip` is called from `CliApp.Skip`; the hunk and rename data reach `PipelineResult.Changes` (D-18: no output file, by design). No hollow or static data sources found.

### Behavioral Spot-Checks and Probes

| Behavior | Command | Result | Status |
|----------|---------|--------|--------|
| Phase 3 git, PR, skip, draft, path, export, exclusion and merge-base behaviour | `dotnet test tests/Vdiff.Tests/Vdiff.Tests.csproj -c Release --filter "Category=Git"` | Passed 364, Failed 0, 9 m 8 s | PASS |
| Full suite and Rust sidecar | not re-run (orchestrator, 1346 and 105 passed) | cited | PASS (cited) |
| Probes | none declared by any plan | n/a | SKIPPED |

### Anti-Patterns Found

| File | Line | Pattern | Severity | Impact |
|------|------|---------|----------|--------|
| none | | no debt markers, no stubs in phase-modified source | | |

Open code-review findings (03-REVIEW.md, 0 critical, 5 warning, 7 info; all dispositions `open`): none contradicts a roadmap success criterion. Against must-have wording: WR-02 is the plan's own rule (03-05 truth 2: an `IOException` while creating a file gives `path-invalid-on-os`), so it is by plan though arguably wrong. WR-01 bears on 03-09's "skip.json is the only file under `--out`", which holds for a fresh directory only. WR-03 is above. WR-04 and WR-05 contradict no must-have. Severity: Warning, owner triage requested (human verification, last item).

### Process notes

- `03-VALIDATION.md` is still `status: draft`, `nyquist_compliant: false`, `wave_0_complete: false`, with every per-task row `pending` and every sign-off box unchecked. The tests the map names exist and pass, but nobody has run the validate step, so the sign-off has not happened. Info only.
- Executors recorded that builds and tests ran inline and that TDD red steps were not always committed. No behavioural impact found.

### Gaps Summary

No gaps. Three items are deferred with roadmap evidence (hand-queued run shape and `fetchDepth: 0` to Phase 9, full-model extraction to Phase 4). The thirteen human-verification items in the frontmatter are the whole remaining list: six prohibition confirmations, four real-environment checks (draft/fork on a real organisation, real `isDraft` body, merge-commit parent order and `origin/<target>`, full-size timing), and three owner decisions (WR-03, WR-01, triage of the five open review warnings).

---

_Verified: 2026-11-29_
_Verifier: Claude (gsd-verifier)_
