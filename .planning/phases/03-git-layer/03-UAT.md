---
status: complete
phase: 03-git-layer
source: [03-VERIFICATION.md]
started: 2026-11-29T20:43:46Z
updated: 2026-12-13T21:48:28.918Z
---

## Current Test

[testing complete]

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
result: pass
note: "Owner-accepted 2026-11-30 (option a). Fable 5.2 verified the export-reason exclusion (Exclusions.cs:31-79, TracerPipeline.cs:74-105; UnreadableSideTests 11/11). Accepted residual: sidecar parse-timeout/parse-error entries are added per side after the exclusion (ModelBuilder.cs:34-39), so a type in a file the sidecar gives up on at one commit can still read as added or removed. Tracked under Deferred Follow-Ups for Phase 4 or 5. Closed 2026-12-13: Phase 4 plan 04-14 (backlog 999.2) side-codes parse-timeout and parse-error and excludes the path from both models; see test 18."

### 5. UNVERIFIED-PROHIBITION (human review recommended), 03-09: 'MUST NOT send any request to Azure DevOps other than the one read-only GET, and MUST NOT post, update or delete anything'. Non-authoritative verdict: upheld. Evidence: HttpMethod.Get is the only HTTP method in src; DraftLookupTests.The_lookup_is_one_read_only_get_with_the_bearer_token_and_no_body and A_fork_pull_request_makes_no_request_at_all_even_when_the_script_says_draft.
expected: Owner confirms.
result: pass
evidence: "Fable 5.2 evaluation 2026-11-30 at 7c700f6. Single HttpRequestMessage with HttpMethod.Get (AdoPullRequestClient.cs:79), one SendAsync (:84), no retry, no body, AllowAutoRedirect=false (:46); only call site CliApp.cs:162, fork returns earlier (:147-150). No other HTTP client in src. DraftLookupTests 36/36."
note: "2026-12-13: the phrase 'No other HTTP client in src' is out of date since Phase 4 added the reference-pack restore (ReferencePacks.cs). The Azure DevOps prohibition still holds; see test 17."

### 6. UNVERIFIED-PROHIBITION (human review recommended), 03-09: 'MUST NOT treat an unreadable or malformed draft state as not-draft'. Non-authoritative verdict: upheld, with the D-22 carve-out that an absent isDraft key is not a draft. Evidence: AdoPullRequestClient.Parse (non-boolean isDraft throws), the 20-case matrix A_lookup_that_cannot_be_read_exits_one_with_a_fixed_message_and_writes_nothing.
expected: Owner confirms, and confirms the D-22 absent-key rule against the real response body (next item).
result: pass
evidence: "Code half verified by Fable 5.2 (2026-11-30): non-boolean isDraft throws (AdoPullRequestClient.cs:137-147), 20/20 matrix cases pass. Real-body half from the owner-approved ADO probe (quick task 261202-l5h, 2026-12-04, three runs on one throwaway PR): isDraft present: yes in every run, draft and published; JSON kind True/False (a boolean) every time. A non-boolean value never appeared. The D-22 absent-key rule was never exercised, because the key was never absent; it stays as designed. Run details are kept privately, off this repo (D15)."

### 7. Draft and fork detection against a real Azure DevOps organisation (03-VALIDATION manual row 1). Open a draft PR and a fork PR; queue the draft PR's build validation by hand from the PR; queue the pipeline by hand for the draft PR's branch.
expected: Draft and fork runs exit 0 with skip.json and no thread. The by-hand build validation exits 0 with skip.json. The by-hand pipeline run has no PR variables and exits 1 with the not-a-pull-request-build message and posts nothing; SC3 holds for that shape only once Phase 9 gates on Build.Reason.
result: skipped
reason: "Deferred follow-up: needs a connected Azure DevOps organisation with a draft PR and a fork PR. Local fakes cover the paths (PrSkipTests, DraftLookupTests, PrContextTests). Carried to the Phase 9 trial as success criterion 7 (owner decision 2026-12-13)."

### 8. Real REST body for D-22 and the token scope. In the real pull-request GET response, check whether isDraft is present for a draft PR and absent or false for a non-draft PR; confirm the job token can read it.
expected: A draft PR returns isDraft true. If a draft PR's body ever lacks the key, D-22's absent-means-not-draft rule would run the analysis on a draft and must be revisited.
result: pass
evidence: "ADO probe 2026-12-04 (quick task 261202-l5h). HTTP status 200 with the job token in every run. isDraft present: yes; value true while the PR was a draft, false once it was published, JSON kind True/False (a boolean). The draft body never lacked the key, so D-22 needs no revisit."

### 9. Merge-commit parent order and origin ref (03-VALIDATION manual row 2, 03-08 assumption A2). In the job log of the first connected run record git log -1 --format=%P of Build.SourceVersion and git branch -r.
expected: Build.SourceVersion has two parents with the PR source commit second (D-17), and refs/remotes/origin/<target> exists on the agent. If the parent order differs, D-17 silently uses the origin fallback; if origin/<target> is also absent the run exits 1 with the no-target-tip message.
result: skipped
reason: "Deferred follow-up: not a Phase 3 code defect. The pipeline job must check out with full history; recorded as Phase 9 success criterion 6 (owner decision 2026-12-13)."
probe: "ADO probe 2026-12-04 (quick task 261202-l5h). On the existing pipeline's default checkout (fetchDepth 1): shallow repository: true; git log -1 --format=%P and rev-list --parents print no parents; parent objects present: no / no; origin ref for the target: no. The raw commit header still lists the source commit second (D-17 order holds), but vdiff on that checkout would exit 1 with the no-target-tip message. Re-run with checkout: self, fetchDepth: 0: shallow: false; both parents listed and present: yes / yes; second parent equals source commit: yes; origin ref for the target: yes. Fix belongs to Phase 9: the vdiff job must check out with fetchDepth 0 (or fetch the target branch explicitly)."

### 10. R-26 timing on a full-size target (03-VALIDATION manual row 3). Measure tree export time and the hunk call's time (03-04 call B) at the first connected trial.
expected: Export and hunk call finish well inside the 5-minute P90 budget; the hunk call stays under its 5 minute and 256 MiB caps (a breach exits 1 by D-24).
result: skipped
reason: "Deferred follow-up: needs a full-size target and a connected run. Covered at whole-job level by Phase 9 success criterion 4 (P90 job time under 5 minutes over 10 consecutive PR runs); the owner accepted whole-run timing in place of separate export and hunk timings (2026-12-13)."

### 11. Owner decision on code-review WR-03 and D-17's 'otherwise'. ComparisonResolver.ResolvePullRequest calls reader.ResolveCommit(sourceVersion) unconditionally, so a Build.SourceVersion that is not in the object store aborts with exit 1 instead of using the origin/<target> fallback. The fallback is built and tested for a merge commit whose second parent is not the source commit (MergeBaseTests.A_merge_whose_second_parent_is_another_commit_is_not_trusted_for_its_first_parent) and for Build.SourceVersion equal to the source commit (A_build_source_version_equal_to_the_source_commit_falls_back_to_the_origin_ref). The absent-merge-commit case is neither promised in the 03-08 plan nor tested.
expected: Owner states whether 'otherwise fall back' includes an absent merge commit. If yes, change ResolvePullRequest and add a test; if no, say so in D-17 and the class comment.
result: issue
reported: "Follow Fable recommendations — yes, 'otherwise' includes an absent merge commit: make the merge-commit resolve optional, keep the shallow-clone message, add a test, and record in D-17 that the base is no longer pinned across re-runs in that case."
severity: major

### 12. Owner decision on code-review WR-01 (reused --out). WriteAll never removes a stale skip.json and WriteSkip never removes the six run files. No test covers a reused --out; every skip test starts from an empty directory.
expected: Owner decides whether each mode should own its directory (delete the other mode's files), or whether Phase 9 guarantees a fresh --out. Phases 8 and 9 detect a skip by reading skip.json, so a stale file would misreport.
result: issue
reported: "Follow Fable recommendations — option (a): each mode owns the directory. WriteAll deletes a stale skip.json and WriteSkip deletes the six run files, with two tests."
severity: major

### 13. Owner triage of the five open code-review warnings (all 'open' in 03-REVIEW-DISPOSITION.md): WR-01, WR-02, WR-03, WR-04, WR-05.
expected: Each is fixed, deferred with a reference, or accepted with a reason. WR-04 (target branch names with + # @ ! or non-ASCII fail closed with exit 1 although the name is used only in the fallback) and WR-05 (git started by bare name on Windows, so a git.exe in the PR's checked-out working directory can win the search) are the two with real-world reach. WR-02 matches 03-05 truth 2 as written and is not a plan violation.
result: issue
reported: "Follow Fable recommendations — fix WR-01, WR-03, WR-04 and WR-05 in a gap-closure plan; defer WR-02."
severity: major
note: "WR-01 is gap G-03-12 and WR-03 is gap G-03-11; this test's gap G-03-13 covers WR-04 and WR-05. WR-02 is deferred (Deferred Follow-Ups)."

### 14. UNVERIFIED-PROHIBITION (human review recommended), 03-14: 'MUST NOT treat a git failure on the Build.SourceVersion lookup (any rev-parse exit other than 1) as an absent merge commit, and MUST NOT finish with exit 0 on a comparison whose base came from the origin/<target> fallback after such a failure'. Non-authoritative LLM-judge verdict: upheld. Evidence: GitObjectReader.TryResolveCommit (GitObjectReader.cs:159-192) returns null only for exit 1 or empty stdout and throws Failure("rev-parse", result) otherwise; ComparisonResolver.cs:54 has no catch around it; PrAnalysisTests.A_merge_commit_that_git_cannot_read_fails_the_run_with_gits_message_and_does_not_fall_back_to_the_origin_ref and MergeBaseTests.A_merge_commit_git_cannot_read_fails_with_gits_message_even_with_an_origin_ref pass.
expected: Owner confirms. Residuals: an ambiguous abbreviated id under --verify --quiet was never probed and is believed to exit 1 (read as absent); Azure Pipelines supplies full 40-character ids, so the pipeline cannot reach it. The exit-code contract was probed on git for Windows only; the Linux leg has never run.
result: pass

### 15. UNVERIFIED-PROHIBITION (human review recommended), 03-14: 'MUST NOT fetch, repair, rewrite or delete any object, ref or file of the analysed repository on this error path'. Non-authoritative verdict: upheld. Evidence: the error path is a thrown VdiffException with no git write verb (read-only argv set, GIT_NO_LAZY_FETCH=1); the PrAnalysisTests fact takes RepoSnapshot.Take(repo.Root, repo.OutDir) after the corruption and asserts it equal after the run; --out and the tree sandbox are asserted empty.
expected: Owner confirms.
result: pass

### 16. UNVERIFIED-PROHIBITION (human review recommended), 03-14: 'MUST NOT put a target-product name, identifier or target-measured figure into code, tests, messages or committed files'. No verifier verdict (the private name list is not available to the verifier). Fixtures are scripted synthetic repositories (SyntheticRepo.CommitTree, CorruptLooseObject) and test strings are generic.
expected: The private public-repo guard on the commit diff reports clean.
result: pass
evidence: "Orchestrator ran check-public-diff.sh over ee774e3..a4b4633 on 2026-12-01: 'clean: no target names in diff'. Each 03-14 executor commit was also guarded --cached before commit."

### 17. RE-CONFIRM (Phase 4 changed the evidence base for owner-accepted prohibitions 03-09 #1 and 03-01 #2; UAT tests 5 and 2). (a) The UAT test 5 evidence 'No other HTTP client in src' no longer holds: Phase 4's ReferencePacks (src/Vdiff.Core/Extraction/CSharp/ReferencePacks.cs:358-377) issues GET requests to the fixed host api.nuget.org for pinned reference packs. The prohibition as worded concerns Azure DevOps and still holds (the only Azure DevOps call site is AdoPullRequestClient.cs:79, GET, fork returns earlier), and ReferencePacks sends no credential (class comment :31; the job token is removed from the environment before any other code runs, CliApp.cs:131-132). (b) The UAT test 2 evidence 'every git argv is read-only' still holds, but ReferencePacks writes a cache (CreateDirectory/Move/WriteAllBytes, :314-506) under VDIFF_REFPACK_CACHE or the user's profile, and nothing refuses an operator-set cache path inside the analysed repository. The cache holds public reference assemblies, not target source.
expected: Owner confirms that the nuget.org fetch is outside prohibition 03-09 #1 (Azure DevOps only) and that an operator-chosen cache inside the analysed repository is an accepted operator risk, or asks for a containment check like --out's. Phase 4's own security review (04-SECURITY.md) lists the cache row; this item only re-opens the Phase 3 wording.
result: pass
evidence: "Fable 5.2 evaluation 2026-12-13 at dd3c546, accepted by the owner. (a) Azure DevOps is contacted only by the one GET in AdoPullRequestClient (AdoPullRequestClient.cs:79-84; sole call site CliApp.cs:165; fork returns earlier at :150-153). The reference-pack restore sends header-less GETs to one fixed public package host (ReferencePacks.cs:47, :358, :376) through a handler with no credentials, cookies or redirects (:364-371), and never reads the job token. The prohibition concerns Azure DevOps and holds. Correction to the item text: the job token is removed only in PR mode, at CliApp.cs:129-133, after the earlier setup lines; the no-credential property rests on the handler and the header-less request, not on that removal. (b) As worded ('while exporting its trees') prohibition 03-01 #2 holds: the cache is written at extraction (CliApp.cs:202), not during export."
note: "Residual (b): the reference-pack cache root is the only write root not checked by FindRefusal (CliApp.cs:394-410), and a relative VDIFF_REFPACK_CACHE resolves against the working directory (ReferencePacks.cs:182), normally the checked-out repository in a pipeline. Owner chose a containment check as a follow-up (Deferred Follow-Ups, test 17; backlog 999.4)."

### 18. CONFIRM SUPERSESSION of a literal plan clause: 03-07 truth 2 says 'the existing unprefixed codes non-utf8-path, parse-timeout and parse-error are unchanged'. Phase 4 plan 04-14 (999.2) deliberately side-codes parse-timeout and parse-error (ExclusionReasons.cs, Exclusions.CodeFor, TracerPipeline.ExcludeParseFailures); only non-utf8-path stays unprefixed.
expected: Owner confirms the change is the follow-up the owner deferred on 2026-11-30 (03-UAT.md Deferred Follow-Ups, test 4, target Phase 4 or 5) and accepts the new wording. If accepted, record it as an override on this must-have: must_have 'the existing unprefixed codes non-utf8-path, parse-timeout and parse-error are unchanged', reason 'superseded by 999.2 (04-14)', accepted_by and accepted_at set by the owner.
result: pass
evidence: "Fable 5.2 evaluation 2026-12-13 at dd3c546, accepted by the owner. The clause is 03-07-PLAN.md:30. Exclusions.CodeFor (Exclusions.cs:113-125) returns only non-utf8-path unprefixed; TracerPipeline.ExcludeParseFailures (TracerPipeline.cs:333-391, called at :182) side-codes both parse reasons and removes the path from both sides; OneSidedSidecarFailureTests.cs:93 and :227. It is the test 4 follow-up, closed by 04-14 (ROADMAP 999.2). Override recorded in 03-VERIFICATION.md frontmatter."

## Summary

total: 18
passed: 12
issues: 3
pending: 0
skipped: 3
blocked: 0

## Gaps

<!-- Diagnosis: root causes below come from the Fable 5.2 UAT evaluation of 2026-11-30, which checked each code-review claim against HEAD 7c700f6 (no src/tests commit since review 0640ec9). Not re-diagnosed by separate debug agents: the defects are the reviewed ones, located to file:line. -->
- gap_id: G-03-11
  truth: "A Build.SourceVersion merge commit that is absent from the object store falls back to origin/<target> (D-17 'otherwise'), instead of aborting with exit 1"
  status: resolved
  resolved_by: 03-10-PLAN.md
  resolved_at: 2026-12-01
  reason: "User reported: Follow Fable recommendations — yes, 'otherwise' includes an absent merge commit (code-review WR-03)"
  severity: major
  test: 11
  root_cause: "ComparisonResolver.ResolvePullRequest calls reader.ResolveCommit(sourceVersion) unconditionally; GitObjectReader throws 'does not name a commit' (or the shallow message) for an absent id, so the run exits 1 before reaching the origin/<target> fallback"
  artifacts:
    - path: "src/Vdiff.Core/Git/ComparisonResolver.cs"
      issue: "line 47 resolves the merge commit unconditionally; fallback at lines 50-52 unreachable for an absent commit; class comment lines 13-19"
    - path: "src/Vdiff.Core/Git/GitObjectReader.cs"
      issue: "lines 160-163 throw for an absent commit id"
    - path: ".planning/phases/03-git-layer/03-CONTEXT.md"
      issue: "D-17 must record that the base is not pinned across re-runs when the merge commit is absent"
  missing:
    - "Make the merge-commit resolve optional in ResolvePullRequest (absent → origin/<target> fallback), keeping the shallow-clone message for a genuinely shallow checkout"
    - "PR-mode test: Build.SourceVersion absent from the object store uses the origin fallback"
    - "D-17 and class comment note: base not pinned across re-runs in this case"
  debug_session: ""
- gap_id: G-03-12
  truth: "Reusing an --out directory across a skip run and a full run never leaves the other mode's files behind (Phases 8/9 read skip.json to detect a skip)"
  status: resolved
  resolved_by: 03-11-PLAN.md
  resolved_at: 2026-12-01
  reason: "User reported: Follow Fable recommendations — option (a), each mode owns the directory (code-review WR-01)"
  severity: major
  test: 12
  root_cause: "OutputWriter.WriteAll writes the six run files and deletes nothing; WriteSkip writes skip.json only; CliApp adds no cleanup, so a stale skip.json or stale run files survive a mode change"
  artifacts:
    - path: "src/Vdiff.Core/Output/OutputWriter.cs"
      issue: "WriteAll lines 76-91 never removes skip.json; WriteSkip lines 98-99 never removes the six run files"
    - path: "src/Vdiff.Core/Cli/CliApp.cs"
      issue: "lines 279-286 no cleanup of the other mode's files"
    - path: "tests/Vdiff.Tests/Ado/PrSkipTests.cs"
      issue: "line 117 deletes skip.json by hand before a second run, masking the defect"
  missing:
    - "WriteAll deletes a stale skip.json; WriteSkip deletes the six run files"
    - "Two tests: full run into a dir holding skip.json; skip run into a dir holding run files"
  debug_session: ""
- gap_id: G-03-13
  truth: "A target branch name git accepts does not fail the run (WR-04), and git is not resolved by bare name from the working directory on Windows (WR-05)"
  status: resolved
  resolved_by: 03-13-PLAN.md
  resolved_at: 2026-12-01
  reason: "User reported: Follow Fable recommendations — fix WR-04 and WR-05 (WR-01, WR-03 in G-03-12, G-03-11; WR-02 deferred)"
  severity: major
  test: 13
  root_cause: "WR-04: PrContext allows only [A-Za-z0-9._/-] for the target branch and fails the run otherwise, though the name is used only in the origin fallback; GitObjectReader repeats a similar check. WR-05: BoundedProcess starts the bare name \"git\" with no working directory and no NoDefaultCurrentDirectoryInExePath, so Windows exe search can pick a git.exe from the current directory (inferred from review, not observed)"
  artifacts:
    - path: "src/Vdiff.Core/Ado/PrContext.cs"
      issue: "line 229 character whitelist; lines 105-108 fail the run for any other target branch"
    - path: "src/Vdiff.Core/Git/GitObjectReader.cs"
      issue: "lines 264-270 repeat a similar branch-name check"
    - path: "src/Vdiff.Core/Process/BoundedProcess.cs"
      issue: "line 39 starts bare \"git\""
  missing:
    - "Validate the target branch with git's refname rules (or defer the check to the fallback path), with tests for + # @ ! and non-ASCII names; if a strict set is kept, record it in D-17 as an accepted limit"
    - "Resolve git to an absolute path from PATH once (excluding the current directory) and start that; test or guard that a git.exe in the working directory is not used"
  debug_session: ""
- gap_id: G-03-9
  truth: "On the pipeline agent, Build.SourceVersion has two parents with the PR source commit second (D-17), and refs/remotes/origin/<target> exists"
  status: deferred
  deferred_to: "Phase 9 success criterion 6"
  deferred_at: 2026-12-13
  reason: "User reported: ADO probe 2026-12-04. Under fetchDepth 1 the clone is shallow, the parents and origin/<target> are absent, so vdiff would exit 1 (no-target-tip). With fetchDepth 0 every check holds."
  severity: major
  test: 9
  target_phase: 9
  root_cause: "Not a Phase 3 code defect. The existing PR pipeline checks out with fetchDepth 1, which leaves a shallow clone holding only the merge commit. The git layer's D-17 logic is correct (raw parent order matches; MergeBaseTests 22/22). The probe itself is the diagnosis."
  artifacts:
    - path: "pipelines/uat-probe-phase03.yml"
      issue: "probe only; removed after recording (no pipelines/ directory remains). Its run 3 variant used checkout: self with fetchDepth: 0"
  missing:
    - "Phase 9: the vdiff job checks out with fetchDepth 0, or fetches the target branch explicitly, and a template test asserts it"
  debug_session: ""

## Deferred Follow-Ups

- test: 4
  idea: "Sidecar parse-timeout/parse-error entries stay one-sided (ModelBuilder.cs:34-39), so a type in a file the sidecar gives up on at one commit can read as added or removed. Extend the one-side exclusion to sidecar failures."
  target_phase: "4 or 5"
  deferred_at: 2026-11-30
  closed_by: "04-14 (backlog 999.2)"
- test: 13
  idea: "WR-02: TreeExporter.cs:521-547 turns any IOException (disk full, sharing violation) into a path-invalid-on-os skip and exits 0. Matches 03-05 truth 2 as written. Let disk-full fail the run in a later hardening pass."
  deferred_at: 2026-11-30
- test: 7
  idea: "Real draft and fork detection: in the trial, a draft PR and a fork PR each exit 0 with skip.json and no thread."
  target_phase: 9
  roadmap: "Phase 9 success criterion 7"
  deferred_at: 2026-12-13
- test: 9
  idea: "The vdiff job checks out with full history (fetchDepth 0) or fetches the target branch explicitly; a template test asserts it."
  target_phase: 9
  roadmap: "Phase 9 success criterion 6"
  deferred_at: 2026-12-13
- test: 10
  idea: "R-26 timing on a full-size target, measured as whole-job time in the Phase 9 trial."
  target_phase: 9
  roadmap: "Phase 9 success criterion 4"
  deferred_at: 2026-12-13
- test: 17
  idea: "Refuse a relative reference-pack cache path, and one inside the analysed repository or a protected directory, using the same judge as --out (FindRefusal)."
  roadmap: "backlog 999.4"
  deferred_at: 2026-12-13
