---
status: testing
phase: 03-git-layer
source: [03-VERIFICATION.md]
started: 2026-11-29T20:43:46Z
updated: 2026-11-29T20:43:46Z
---

## Current Test

number: 1
name: UNVERIFIED-PROHIBITION (human review recommended), 03-01: 'MUST NOT leave exported target source on disk after a run ends unless --keep-trees'. Non-authoritative LLM-judge verdict: upheld. Evidence: CliApp.Run finally block calls workspace.Finish(keepTrees); tests A_run_exports_both_trees_and_deletes_them_afterwards_leaving_the_repository_unchanged, A_hook_that_throws_after_the_pipeline_gives_exit_1_and_still_deletes_the_trees, Keep_trees_on_a_failed_run_keeps_the_trees_and_prints_the_same_line_while_a_run_without_the_flag_deletes_them.
expected: |
  Owner confirms the prohibition is satisfied, including on a hard kill (a killed process cannot run its finally block; no sweep exists by D-06).
awaiting: user response

## Tests

### 1. UNVERIFIED-PROHIBITION (human review recommended), 03-01: 'MUST NOT leave exported target source on disk after a run ends unless --keep-trees'. Non-authoritative LLM-judge verdict: upheld. Evidence: CliApp.Run finally block calls workspace.Finish(keepTrees); tests A_run_exports_both_trees_and_deletes_them_afterwards_leaving_the_repository_unchanged, A_hook_that_throws_after_the_pipeline_gives_exit_1_and_still_deletes_the_trees, Keep_trees_on_a_failed_run_keeps_the_trees_and_prints_the_same_line_while_a_run_without_the_flag_deletes_them.
expected: Owner confirms the prohibition is satisfied, including on a hard kill (a killed process cannot run its finally block; no sweep exists by D-06).
result: pass
note: "Owner-accepted 2026-11-30 (option a). Fable 5.2 verified deletion on normal and failed exits (CliApp.cs:253-263, three cited tests pass). Accepted residuals: a hard kill (incl. the R26 timeout kill) and a failed delete (TreeWorkspace.cs:76 warns, exit 0) leave vdiff-trees-<guid>. PR mode relies on Agent.TempDirectory per-job cleanup, to be confirmed at the first connected run; offline case to be documented. D-06 (no sweep) stands."

### 2. UNVERIFIED-PROHIBITION (human review recommended), 03-01: 'MUST NOT write anything into the analysed repository while exporting its trees'. Non-authoritative verdict: upheld. Evidence: no git write verb in src (only rev-parse, ls-tree, cat-file, diff-tree, merge-base, version); RepoSnapshot before/after assertions in TreeExportTests and the Phase 1 RepoUnchangedMatrixTests (cited from the orchestrator's full-suite run).
expected: Owner confirms.
result: pass
evidence: "Fable 5.2 evaluation 2026-11-30 at 7c700f6, accepted by owner policy (clear passes recorded without per-item prompt). Every git argv in src is read-only: --version, rev-parse, diff-tree (incl. -p hunk call), cat-file --batch, rev-list --parents -n 1, merge-base --all, ls-tree; all prefixed -c core.fsmonitor=false --no-optional-locks (BoundedProcess.cs:301) with GIT_OPTIONAL_LOCKS=0 (:338). TreeExportTests 32/32 and RepoUnchangedMatrixTests 8/8 pass."

### 3. UNVERIFIED-PROHIBITION (human review recommended), 03-06: 'MUST NOT fetch, lazy-fetch or contact any git remote'. Non-authoritative verdict: upheld. Evidence: no fetch, pull or clone verb in src; GIT_NO_LAZY_FETCH=1 in GitCommand.BuildEnvironment (BoundedProcess.cs:340); the blob:none and tree:0 tests assert every missing object is still missing after the run; RepoHygieneTests.Test_and_script_sources_cannot_reach_a_remote guards test and script sources.
expected: Owner confirms.
result: pass
evidence: "Fable 5.2 evaluation 2026-11-30 at 7c700f6. No fetch/pull/clone/ls-remote/remote verb in src; GIT_NO_LAZY_FETCH=1 and GIT_TERMINAL_PROMPT=0 at BoundedProcess.cs:339-340, applied at all five git call sites. blob:none and tree:0 partial-clone tests pass; RepoHygieneTests 50/50."

### 4. UNVERIFIED-PROHIBITION (human review recommended), 03-07: 'MUST NOT report a type as added or removed because its file could not be read on one side'. Non-authoritative verdict: upheld for the side-coded export reasons. Evidence: Exclusions.Build and the 11 UnreadableSideTests. Known residual disclosed in 03-07 SUMMARY: the sidecar's own parse-timeout and parse-error entries stay one-sided, so a type in a file the sidecar gives up on can still read as added or removed.
expected: Owner confirms the residual is acceptable until a later phase.
result: [pending]

### 5. UNVERIFIED-PROHIBITION (human review recommended), 03-09: 'MUST NOT send any request to Azure DevOps other than the one read-only GET, and MUST NOT post, update or delete anything'. Non-authoritative verdict: upheld. Evidence: HttpMethod.Get is the only HTTP method in src; DraftLookupTests.The_lookup_is_one_read_only_get_with_the_bearer_token_and_no_body and A_fork_pull_request_makes_no_request_at_all_even_when_the_script_says_draft.
expected: Owner confirms.
result: pass
evidence: "Fable 5.2 evaluation 2026-11-30 at 7c700f6. Single HttpRequestMessage with HttpMethod.Get (AdoPullRequestClient.cs:79), one SendAsync (:84), no retry, no body, AllowAutoRedirect=false (:46); only call site CliApp.cs:162, fork returns earlier (:147-150). No other HTTP client in src. DraftLookupTests 36/36."

### 6. UNVERIFIED-PROHIBITION (human review recommended), 03-09: 'MUST NOT treat an unreadable or malformed draft state as not-draft'. Non-authoritative verdict: upheld, with the D-22 carve-out that an absent isDraft key is not a draft. Evidence: AdoPullRequestClient.Parse (non-boolean isDraft throws), the 20-case matrix A_lookup_that_cannot_be_read_exits_one_with_a_fixed_message_and_writes_nothing.
expected: Owner confirms, and confirms the D-22 absent-key rule against the real response body (next item).
result: blocked
blocked_by: third-party
reason: "Code half verified by Fable 5.2 (2026-11-30): non-boolean isDraft throws (AdoPullRequestClient.cs:137-147), 20/20 matrix cases pass. D-22 confirmation needs the real GET body from test 8 (no ADO organisation connected)."

### 7. Draft and fork detection against a real Azure DevOps organisation (03-VALIDATION manual row 1). Open a draft PR and a fork PR; queue the draft PR's build validation by hand from the PR; queue the pipeline by hand for the draft PR's branch.
expected: Draft and fork runs exit 0 with skip.json and no thread. The by-hand build validation exits 0 with skip.json. The by-hand pipeline run has no PR variables and exits 1 with the not-a-pull-request-build message and posts nothing; SC3 holds for that shape only once Phase 9 gates on Build.Reason.
result: blocked
blocked_by: third-party
reason: "Needs a real Azure DevOps organisation with a draft PR and a fork PR; none connected. Local fakes cover the paths (PrSkipTests, DraftLookupTests, PrContextTests)."

### 8. Real REST body for D-22 and the token scope. In the real pull-request GET response, check whether isDraft is present for a draft PR and absent or false for a non-draft PR; confirm the job token can read it.
expected: A draft PR returns isDraft true. If a draft PR's body ever lacks the key, D-22's absent-means-not-draft rule would run the analysis on a draft and must be revisited.
result: blocked
blocked_by: third-party
reason: "Needs the real pullrequests/{id}?api-version=7.1 response fetched with the job token, for one draft and one non-draft PR."

### 9. Merge-commit parent order and origin ref (03-VALIDATION manual row 2, 03-08 assumption A2). In the job log of the first connected run record git log -1 --format=%P of Build.SourceVersion and git branch -r.
expected: Build.SourceVersion has two parents with the PR source commit second (D-17), and refs/remotes/origin/<target> exists on the agent. If the parent order differs, D-17 silently uses the origin fallback; if origin/<target> is also absent the run exits 1 with the no-target-tip message.
result: blocked
blocked_by: third-party
reason: "Needs the job log of the first connected run. MergeBaseTests 22/22 cover both parent orders and the origin fallback on synthetic history."

### 10. R-26 timing on a full-size target (03-VALIDATION manual row 3). Measure tree export time and the hunk call's time (03-04 call B) at the first connected trial.
expected: Export and hunk call finish well inside the 5-minute P90 budget; the hunk call stays under its 5 minute and 256 MiB caps (a breach exits 1 by D-24).
result: blocked
blocked_by: third-party
reason: "Needs a full-size target repository and a connected run to time the export and the hunk call."

### 11. Owner decision on code-review WR-03 and D-17's 'otherwise'. ComparisonResolver.ResolvePullRequest calls reader.ResolveCommit(sourceVersion) unconditionally, so a Build.SourceVersion that is not in the object store aborts with exit 1 instead of using the origin/<target> fallback. The fallback is built and tested for a merge commit whose second parent is not the source commit (MergeBaseTests.A_merge_whose_second_parent_is_another_commit_is_not_trusted_for_its_first_parent) and for Build.SourceVersion equal to the source commit (A_build_source_version_equal_to_the_source_commit_falls_back_to_the_origin_ref). The absent-merge-commit case is neither promised in the 03-08 plan nor tested.
expected: Owner states whether 'otherwise fall back' includes an absent merge commit. If yes, change ResolvePullRequest and add a test; if no, say so in D-17 and the class comment.
result: [pending]

### 12. Owner decision on code-review WR-01 (reused --out). WriteAll never removes a stale skip.json and WriteSkip never removes the six run files. No test covers a reused --out; every skip test starts from an empty directory.
expected: Owner decides whether each mode should own its directory (delete the other mode's files), or whether Phase 9 guarantees a fresh --out. Phases 8 and 9 detect a skip by reading skip.json, so a stale file would misreport.
result: [pending]

### 13. Owner triage of the five open code-review warnings (all 'open' in 03-REVIEW-DISPOSITION.md): WR-01, WR-02, WR-03, WR-04, WR-05.
expected: Each is fixed, deferred with a reference, or accepted with a reason. WR-04 (target branch names with + # @ ! or non-ASCII fail closed with exit 1 although the name is used only in the fallback) and WR-05 (git started by bare name on Windows, so a git.exe in the PR's checked-out working directory can win the search) are the two with real-world reach. WR-02 matches 03-05 truth 2 as written and is not a plan violation.
result: [pending]

## Summary

total: 13
passed: 3
issues: 0
pending: 5
skipped: 0
blocked: 5

## Gaps
