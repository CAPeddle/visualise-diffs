---
phase: 03-git-layer
verified: 2026-12-12T12:00:00Z
status: passed
score: 17/17 must-haves verified
covered_files: [".planning/phases/03-git-layer/03-01-PLAN.md",".planning/phases/03-git-layer/03-01-SUMMARY.md",".planning/phases/03-git-layer/03-02-PLAN.md",".planning/phases/03-git-layer/03-02-SUMMARY.md",".planning/phases/03-git-layer/03-03-PLAN.md",".planning/phases/03-git-layer/03-03-SUMMARY.md",".planning/phases/03-git-layer/03-04-PLAN.md",".planning/phases/03-git-layer/03-04-SUMMARY.md",".planning/phases/03-git-layer/03-05-PLAN.md",".planning/phases/03-git-layer/03-05-SUMMARY.md",".planning/phases/03-git-layer/03-06-PLAN.md",".planning/phases/03-git-layer/03-06-SUMMARY.md",".planning/phases/03-git-layer/03-07-PLAN.md",".planning/phases/03-git-layer/03-07-SUMMARY.md",".planning/phases/03-git-layer/03-08-PLAN.md",".planning/phases/03-git-layer/03-08-SUMMARY.md",".planning/phases/03-git-layer/03-09-PLAN.md",".planning/phases/03-git-layer/03-09-SUMMARY.md",".planning/phases/03-git-layer/03-10-PLAN.md",".planning/phases/03-git-layer/03-10-SUMMARY.md",".planning/phases/03-git-layer/03-11-PLAN.md",".planning/phases/03-git-layer/03-11-SUMMARY.md",".planning/phases/03-git-layer/03-12-PLAN.md",".planning/phases/03-git-layer/03-12-SUMMARY.md",".planning/phases/03-git-layer/03-13-PLAN.md",".planning/phases/03-git-layer/03-13-SUMMARY.md",".planning/phases/03-git-layer/03-14-PLAN.md",".planning/phases/03-git-layer/03-14-SUMMARY.md","docs/how-to/private-fixtures.md","docs/schema/README.md","docs/schema/vdiff-run-meta-v1.schema.json","docs/schema/vdiff-skip-v1.schema.json","src/Vdiff.Core/Ado/AdoPullRequestClient.cs","src/Vdiff.Core/Ado/PrContext.cs","src/Vdiff.Core/Cli/CliApp.cs","src/Vdiff.Core/Cli/CliOptions.cs","src/Vdiff.Core/Diff/ModelDiffer.cs","src/Vdiff.Core/Extraction/CppSidecar.cs","src/Vdiff.Core/Git/ChangeSet.cs","src/Vdiff.Core/Git/ComparisonResolver.cs","src/Vdiff.Core/Git/GitObjectReader.cs","src/Vdiff.Core/Git/PathRules.cs","src/Vdiff.Core/Git/TreeExporter.cs","src/Vdiff.Core/Model/Canonical.cs","src/Vdiff.Core/Model/ExclusionReasons.cs","src/Vdiff.Core/Model/RunMeta.cs","src/Vdiff.Core/Model/SkipFile.cs","src/Vdiff.Core/Output/OutputWriter.cs","src/Vdiff.Core/Output/TreeWorkspace.cs","src/Vdiff.Core/Pipeline/Exclusions.cs","src/Vdiff.Core/Pipeline/TracerPipeline.cs","src/Vdiff.Core/Process/BoundedProcess.cs","tests/Vdiff.FakeSidecar/Program.cs","tests/Vdiff.Tests/Ado/DraftLookupTests.cs","tests/Vdiff.Tests/Ado/PrAnalysisTests.cs","tests/Vdiff.Tests/Ado/PrContextTests.cs","tests/Vdiff.Tests/Ado/PrSkipTests.cs","tests/Vdiff.Tests/CliOptionsTests.cs","tests/Vdiff.Tests/Contract/CanonicalSerialisationTests.cs","tests/Vdiff.Tests/Contract/ContractSamples.cs","tests/Vdiff.Tests/Contract/SchemaFreezeTests.cs","tests/Vdiff.Tests/Contract/SchemaParityTests.cs","tests/Vdiff.Tests/Contract/SchemaSupport.cs","tests/Vdiff.Tests/Contract/SchemaValidationTests.cs","tests/Vdiff.Tests/Diff/ModelBuilderTests.cs","tests/Vdiff.Tests/Diff/ModelDifferTests.cs","tests/Vdiff.Tests/Git/ChangeSetTests.cs","tests/Vdiff.Tests/Git/ExportPlanTests.cs","tests/Vdiff.Tests/Git/HunkTests.cs","tests/Vdiff.Tests/Git/IncompleteCloneTests.cs","tests/Vdiff.Tests/Git/MergeBaseTests.cs","tests/Vdiff.Tests/Git/PathRulesTests.cs","tests/Vdiff.Tests/Git/TreeExportTests.cs","tests/Vdiff.Tests/Git/TreeLocationTests.cs","tests/Vdiff.Tests/Git/UnreadableSideTests.cs","tests/Vdiff.Tests/GitObjectReaderTests.cs","tests/Vdiff.Tests/Output/DeterminismTests.cs","tests/Vdiff.Tests/Process/ChildEnvironmentTests.cs","tests/Vdiff.Tests/Process/GitExecutableTests.cs","tests/Vdiff.Tests/Safety/HostileInputTests.cs","tests/Vdiff.Tests/Support/FakeAdoHandler.cs","tests/Vdiff.Tests/Support/SupportTests.cs","tests/Vdiff.Tests/Support/SyntheticRepo.cs","tests/Vdiff.Tests/TracerEndToEndTests.cs"]
covered_digest: "v4:sha256:18a334ad3a91a7e3ea8c414e3c82b8cf733b053cb5bae99cdf066448eb831f67"
behavior_unverified: 0
overrides_applied: 1
overrides:
  - must_have: "the existing unprefixed codes non-utf8-path, parse-timeout and parse-error are unchanged"
    reason: "superseded by 999.2 (Phase 4, plan 04-14): parse failures are side-coded and exclude the path from both models; closes the UAT test 4 residual"
    accepted_by: "cpeddle"
    accepted_at: "2026-12-13T21:46:41Z"
re_verification:
  previous_status: human_needed
  previous_score: 17/17
  gaps_closed:
    - "UAT test 4 deferred follow-up (999.2): the sidecar's parse-timeout and parse-error entries are now side-coded and exclude the path from both models (Phase 4, plan 04-14), so the residual the owner accepted on 2026-11-30 no longer holds"
    - "History carried from the previous report: UAT G-03-11 / review WR-03 (03-10), G-03-12 / WR-01 (03-11), G-03-13 / WR-04 (03-12) and WR-05 (03-13), and review WR-06 / T-03-30 (03-14)"
  gaps_remaining: []
  regressions: []
deferred:
  - truth: "SC3 for a pipeline run queued by hand without the PR variables (the draft or fork PR's branch queued outside the PR's build validation) exits 0 and posts nothing"
    addressed_in: "Phase 9"
    evidence: "ROADMAP Phase 9 criterion 5: 'The job runs vdiff --pr only when Build.Reason is PullRequest, so a hand-queued run without PR variables neither fails nor posts (carried from Phase 3 SC3, owner decision 2026-11-26)'. CONTEXT D-23."
  - truth: "On the pipeline agent the merge commit's parents and refs/remotes/origin/<target> exist (UAT test 9, gap G-03-9): a full-history checkout"
    addressed_in: "Phase 9"
    evidence: "ROADMAP Phase 9 criterion 6: 'The job checks out with full history (- checkout: self with fetchDepth: 0), or fetches the target branch explicitly ... and a template test asserts it' (Phase 3 UAT test 9, gap G-03-9, owner decision 2026-12-07)."
human_verification:
  - test: "Draft and fork detection against a real Azure DevOps organisation (03-VALIDATION manual row 1; 03-UAT.md test 7, blocked: third-party). Open a draft PR and a fork PR; queue the draft PR's build validation by hand from the PR; queue the pipeline by hand for the draft PR's branch."
    expected: "Draft and fork runs exit 0 with skip.json and no thread. The by-hand build validation exits 0 with skip.json. The by-hand pipeline run has no PR variables and exits 1 with the not-a-pull-request-build message and posts nothing; SC3 holds for that shape only once Phase 9 gates on Build.Reason."
    why_human: "No Azure DevOps organisation is connected for vdiff itself. The draft path is verified here against a local fake HttpMessageHandler, and against the real REST body only by the 2026-12-04 probe (UAT tests 6 and 8, pass)."
  - test: "R-26 timing on a full-size target (03-VALIDATION manual row 3; 03-UAT.md test 10, blocked: third-party). Measure tree export time and the hunk call's time (03-04 call B) at the first connected trial."
    expected: "Export and hunk call finish well inside the 5-minute P90 budget; the hunk call stays under its 5 minute and 256 MiB caps (a breach exits 1 by D-24). Phase 4 added extraction time on top of these, so the trial now measures the whole run."
    why_human: "Only a synthetic probe exists. Needs a full-size target and a connected run."
  - test: "RE-CONFIRM (Phase 4 changed the evidence base for owner-accepted prohibitions 03-09 #1 and 03-01 #2; UAT tests 5 and 2). (a) The UAT test 5 evidence 'No other HTTP client in src' no longer holds: Phase 4's ReferencePacks (src/Vdiff.Core/Extraction/CSharp/ReferencePacks.cs:358-377) issues GET requests to the fixed host api.nuget.org for pinned reference packs. The prohibition as worded concerns Azure DevOps and still holds (the only Azure DevOps call site is AdoPullRequestClient.cs:79, GET, fork returns earlier), and ReferencePacks sends no credential (class comment :31; the job token is removed from the environment before any other code runs, CliApp.cs:131-132). (b) The UAT test 2 evidence 'every git argv is read-only' still holds, but ReferencePacks writes a cache (CreateDirectory/Move/WriteAllBytes, :314-506) under VDIFF_REFPACK_CACHE or the user's profile, and nothing refuses an operator-set cache path inside the analysed repository. The cache holds public reference assemblies, not target source."
    expected: "Owner confirms that the nuget.org fetch is outside prohibition 03-09 #1 (Azure DevOps only) and that an operator-chosen cache inside the analysed repository is an accepted operator risk, or asks for a containment check like --out's. Phase 4's own security review (04-SECURITY.md) lists the cache row; this item only re-opens the Phase 3 wording."
    why_human: "Judgment-tier prohibitions (ADR-550 D3/D4). Non-authoritative verdict: upheld as worded; not marked resolved by this verifier."
  - test: "CONFIRM SUPERSESSION of a literal plan clause: 03-07 truth 2 says 'the existing unprefixed codes non-utf8-path, parse-timeout and parse-error are unchanged'. Phase 4 plan 04-14 (999.2) deliberately side-codes parse-timeout and parse-error (ExclusionReasons.cs, Exclusions.CodeFor, TracerPipeline.ExcludeParseFailures); only non-utf8-path stays unprefixed."
    expected: "Owner confirms the change is the follow-up the owner deferred on 2026-11-30 (03-UAT.md Deferred Follow-Ups, test 4, target Phase 4 or 5) and accepts the new wording. If accepted, record it as an override on this must-have: must_have 'the existing unprefixed codes non-utf8-path, parse-timeout and parse-error are unchanged', reason 'superseded by 999.2 (04-14)', accepted_by and accepted_at set by the owner."
    why_human: "A verifier may not accept an override on the owner's behalf. The clause is contradicted in the letter and fulfilled in the intent: the prohibition it serves ('MUST NOT report a type as added or removed because its file could not be read on one side') is now upheld for the parse reasons too."
---

# Phase 3: Git Layer Verification Report

**Phase Goal:** Given an Azure DevOps PR context, the tool knows exactly what to compare and which PRs to leave alone.
**Verified:** 2026-12-12
**Status:** human_needed
**Re-verification:** Yes. The 2026-12-01 report (HEAD a4b4633, 17/17) went stale because Phase 4 (Extractors) changed 15 of its covered files. This run checks that those changes kept every Phase 3 must-have, and carries forward what still holds.

The goal is achieved at HEAD ede3c4f and I found no gap and no regression. No Phase 3 plan work happened since the last report. Everything that makes up the git layer (`Git/`, `Ado/`, `Process/`, `Output/`, the schemas, `RunMeta`, `SkipFile`, `Canonical`, `Diff/`) is byte-identical to c5166fb; only the consumers moved. The status stays `human_needed` for two reasons: two real-environment checks (UAT tests 7 and 10) are still `blocked: third-party`, and two owner confirmations are raised by Phase 4's changes (items 3 and 4 of `human_verification`). I did not edit `03-UAT.md`, `03-SECURITY.md` or `03-VALIDATION.md`.

## Evidence base

- Whole suite, run by the orchestrator, not by me: HEAD ede3c4f, clean tree, `dotnet test vdiff.sln -c Release --filter "Category!=MermaidCli"` exit 0, 1807 passed, 0 failed, 0 skipped; `cargo test --locked --manifest-path extractors/cpp-ts/Cargo.toml` exit 0, 158 passed. I did not repeat the full run.
- Targeted run by me: started on the Phase 3 test groups and stopped by me before it finished (see "Behavioral Spot-Checks"); it is not evidence either way. The 1807-test run by the orchestrator is the test evidence of this report.
- Diff of the 15 flagged files against c5166fb (`git diff c5166fb HEAD`, 562 insertions, 107 deletions) read in full for `CliApp.cs`, `CliOptions.cs`, `CppSidecar.cs`, `ExclusionReasons.cs`, `Exclusions.cs`, `TracerPipeline.cs` and every changed test in `Git/`, `TracerEndToEndTests.cs`, `ModelDifferTests.cs`, `CliOptionsTests.cs`. Files outside that list that changed under `src/` and `tests/` since c5166fb are Phase 4 additions (`Config/`, `Extraction/CSharp/`, `CppExtractor`, `ModelBuilder`, `ScopeFilter`, new tests); none is under `Git/`, `Ado/`, `Output/`, `Process/` or the schemas.
- `verify.artifacts` and `verify.key-links` were rerun on all 14 plans. Every artifact passes (03-01 5/5, 03-02 5/5, 03-03 4/4, 03-04 4/4, 03-05 4/4, 03-06 2/2, 03-07 4/4, 03-08 4/4, 03-09 5/5, 03-10 5/5, 03-11 3/3, 03-12 3/3, 03-13 4/4, 03-14 9/9) and every key link verifies (3/3, 3/3, 2/2, 2/2, 3/3, 1/1, 2/2, 3/3, 3/3, 2/2, 2/2, 2/2, 2/2, 3/3). No pattern missed after Phase 4 removed `BuildSide` and the direct `CppSidecar.Extract` call, so no link needed a manual trace; I still traced the two that moved (below).
- Debt markers: no `TBD`, `FIXME`, `XXX`, `TODO`, `HACK` or `NotImplementedException` in any `.cs` file under `src/`.
- `scripts/check-public-diff.sh` is not in this clone and I hold no private name list; I did not run it. I read this report for target product names, private repository or organisation names, PR numbers and figures measured on the private target, and wrote none.
- Requirement IDs from PLAN frontmatter `requirements:` across the 14 plans: R-01 (03-01, 03-03 to 03-08, 03-10, 03-12, 03-13, 03-14), R-04 (03-09, 03-11), both (03-02, 03-03). The union is exactly R-01 and R-04, matching the phase brief.

## Goal Achievement

### Roadmap success criteria (the contract)

| # | Truth | Status | Evidence |
|---|-------|--------|----------|
| SC1 | From the PR variables the tool resolves head and base (base = `merge-base(target tip, head)`), and exports raw trees of both commits to a temporary directory | VERIFIED | `ComparisonResolver.ResolvePullRequest` is unchanged and is still called at `CliApp.cs:188`; the workspace is created at `:198`, after the skip returns, and `TracerPipeline.Run` exports both sides with `exporter.Export` (TracerPipeline.cs:96-97) into `workspace.Roots`. Phase 4 changed what happens after the export (config read, extractors), not the resolution or the export. The trees are still deleted in the `finally` at `CliApp.cs:264-274`. Tests: `PrAnalysisTests` (13), `MergeBaseTests` (22), `TreeExportTests` (29), `DeterminismTests` (10) exist, were updated only for the new `Run` signature, and pass in the 1807. Real-agent facts (parent order, `origin/<target>`) are answered by the 2026-12-04 probe: order holds; a depth-1 checkout leaves no parents and no origin ref, which is gap G-03-9 and a Phase 9 item (deferred). |
| SC2 | Lists changed files, finds rename pairs with a similarity score, maps diff hunks to source spans; unit tests on a scripted repo pass | VERIFIED (as amended by D-18/D-21) | `Git/ChangeSet.cs` and `GitObjectReader.ListChanges` unchanged. `ChangeSetTests` (17) and `HunkTests` (31) pass in the 1807. The only edits to `ChangeSetTests` are the new `TracerPipeline.Run` argument list and one stdout expectation that now includes `ConfigLoader.NoConfigLine` before the rename-limit line (ChangeSetTests.cs:416). `CliApp.cs:229-239` still prints the rename-limit line from `result.Changes.RenameLimitHit`. "Source spans" is line ranges per side; member spans are Phase 5 (D-18). |
| SC3 | A draft PR and a fork PR are each skipped: no thread, exit 0, for PR-triggered builds that carry the PR variables (D-23) | VERIFIED against a fake endpoint, and the real body by the 2026-12-04 probe | The skip path is unchanged and still precedes the tree workspace, the pipeline and every extractor: fork at `CliApp.cs:150-153` (no request sent), draft and `forkSource` at `:157-175`, `Skip(...)` writes `skip.json` only. `OutputWriter` is unchanged. `PrSkipTests` (9, 11 with theory rows) and `DraftLookupTests` (13) pass. One Phase 4 behaviour change, recorded as a note not a gap: `BudgetSettings.FromEnvironment` now runs at `CliApp.cs:119`, before the skip, so an invalid `VDIFF_EXTRACT_SOFT_SECONDS` or `VDIFF_EXTRACT_HARD_SECONDS` exits 1 even for a draft or fork PR. That is an operator misconfiguration failing fast with a fixed message, the same class as `VDIFF_PROTECTED_DIRS` at `:116`, which already preceded the skip; a default environment skips as before. The hand-queued shape exits 1 by D-23 and Phase 9 SC5 completes it (deferred). The draft path has still never run through vdiff against a real organisation (human item 1). |

### Plan truths (grouped by plan)

| # | Plan | Truth group | Status | Evidence |
|---|------|-------------|--------|----------|
| 4 | 03-01 | Offline run exports both trees raw to a temp dir, reads from them, never follows symlink or gitlink, repository unchanged, trees deleted on success and failure (kept with `--keep-trees`), byte-identical across temp parents | VERIFIED | `TreeExporter`, `TreeWorkspace`, `HeldDirectory` unchanged. Content reaches the extractors only through `ExtractionSide.TreeRoot` (`TracerPipeline.SideFor`); no file under `Extraction/` or `Config/` references `GitObjectReader` or `GitCommand` (grep), so the "never straight from git objects" clause holds for the new extractors too. The config file is read from the base export (`ConfigLoader.Load(baseListing, baseExport, ...)`), the head tree's copy is never read. `TreeExportTests` (29), `TreeLocationTests` (7), `DeterminismTests` (10) pass. Stdout now carries fixed-text note lines (`NoConfigLine`, exclusion counts), which are no path and no tree location, so the byte-identical-outputs and no-directory-in-output clauses still hold; the tests that pin stdout were updated and pass. |
| 5 | 03-02 | `other_merge_bases` optional in run-meta (one re-pin); `vdiff-skip-v1` schema closed, pinned, in parity with `SkipFile`; contract review recorded | VERIFIED | The two schema files, `RunMeta.cs`, `SkipFile.cs` and `Canonical.cs` have no diff since c5166fb. `SchemaFreezeTests`, `SchemaParityTests`, `SchemaValidationTests` pass. `docs/schema/README.md` gained prose for the side-coded parse reasons and the labels (Phase 4); no schema hash moved. |
| 6 | 03-03 | No git or sidecar child receives `SYSTEM_ACCESSTOKEN` or `AZURE_DEVOPS_EXT_PAT`; git in the C locale; scripted-repo helpers | VERIFIED | `BoundedProcess.cs` unchanged. The only two callers of `BoundedProcess.Run` in `src/` are `GitCommand.Start` (BoundedProcess.cs:433) and `CppSidecar.Extract` (CppSidecar.cs:314, `ChildEnvironment.Inherited()`); Phase 4 added no child process (grep for `ProcessStartInfo`, `Process.Start`: only BoundedProcess.cs). The token is removed from the process environment at `CliApp.cs:131-132`, before any code Phase 4 added runs. `ChildEnvironmentTests`, `DraftLookupTests` pass. |
| 7 | 03-04 | Change list covers every changed path with explicit 50% and limit 1000; per-side kinds; hunks zero-context, whitespace-blind, joined by blob ids; hunk cap exits 1 (D-24) | VERIFIED | `ChangeSet.cs`, `GitObjectReader.ListChanges` unchanged; the rename-pair partner logic moved into `TracerPipeline.RenamePartners` with the same behaviour (extracted, reused by `ExcludeParseFailures`). `ChangeSetTests`, `HunkTests` pass. |
| 8 | 03-05 | Hostile-tree path rules, case collisions, tiered limits, out-of-scope count line | VERIFIED (truth 3 as amended by D-26) | `PathRules`, `TreeExporter` unchanged. The count line now uses `result.Scope` (`CliApp.cs:243-244`), the scope built from the config and every registered extractor's extensions (`TracerPipeline.cs:103`). The config path was added as a priority path (`:86`), so a size or count limit cannot skip it ahead of changed files; this only widens the first tier. `PathRulesTests`, `ExportPlanTests` pass. |
| 9 | 03-06 | Partial, damaged and shallow clones exit 1 naming `fetchDepth: 0`; nothing fetched | VERIFIED | `GitObjectReader.IsShallow` and `ShallowCloneMessage` unchanged; `IncompleteCloneTests` (5) unchanged and passing. No git verb that can reach a remote exists in `src/` (all git argv are built through `GitCommand.Build` with `GIT_NO_LAZY_FETCH=1`). |
| 10 | 03-07 | A file unreadable on one side is excluded from both models with `<side>-<reason>`; rename partners together; D-11 warning | VERIFIED, with one clause superseded | The export reasons are untouched (`Exclusions.Build`, `UnreadableSideTests` 11, same count as before). The D-11 warning is raised when any unmodelled reason `IsSideCoded` (ModelDiffer.cs:88), and the parse reasons are now side-coded, so they raise it too. **Clause superseded:** the plan text "the existing unprefixed codes non-utf8-path, parse-timeout and parse-error are unchanged" is no longer literally true. Phase 4's 999.2 (plan 04-14) side-codes `parse-timeout` and `parse-error` (`Exclusions.CodeFor`, now `internal` and shared; `TracerPipeline.ExcludeParseFailures`, TracerPipeline.cs:333-392) and removes the failed path and its types from both models, rename partner included. That is the follow-up the owner deferred on 2026-11-30 (UAT test 4 residual, target Phase 4 or 5) and it closes that residual: the prohibition is now upheld for the sidecar's failures as well. `OneSidedSidecarFailureTests` (10) pin it, among them `A_head_parse_error_removes_the_path_and_its_type_from_both_models_with_no_added_or_removed_type` and `The_failed_path_of_a_rename_pair_takes_the_other_path_with_it`. Owner confirmation of the changed wording is human item 4. |
| 11 | 03-08 | `--pr` is the only way into PR mode; head = `SourceCommitId`; D-17 tip rule; base = first merge base with the rest recorded; PR variables fail closed | VERIFIED | `PrContext`, `ComparisonResolver`, `GitObjectReader` unchanged; `CliApp.cs:123,188-190` unchanged in substance. `PrAnalysisTests`, `MergeBaseTests`, `PrContextTests` (14) pass. |
| 12 | 03-09 | Fork skipped before any request; one read-only GET; fail closed on every unreadable result; token read once and removed before the first child | VERIFIED | `AdoPullRequestClient` unchanged; the only Azure DevOps call site is `CliApp.cs:165`, after the fork return at `:150-153`; `HttpMethod.Get` at `AdoPullRequestClient.cs:79`. `DraftLookupTests.The_lookup_is_one_read_only_get_with_the_bearer_token_and_no_body` and `A_fork_pull_request_makes_no_request_at_all_even_when_the_script_says_draft` exist and pass. Phase 4's second HTTP client is addressed under prohibitions below. |
| 13 | 03-10 | Absent merge commit falls back to `origin/<target>`; no origin ref gives `NoTargetTipMessage`; shallow gives `ShallowCloneMessage`; D-17 records "not pinned across re-runs" | VERIFIED | `ComparisonResolver`, `GitObjectReader` unchanged since the previous report; the D-17 amendment is in `03-CONTEXT.md`. `PrAnalysisTests` absent-merge facts, `MergeBaseTests`, `IncompleteCloneTests` pass. |
| 14 | 03-11 | A full run removes a stale `skip.json`; a skip removes the six run files; removal touches only the fixed names by the held path | VERIFIED | `OutputWriter.cs` unchanged. `CliApp.cs:225` still calls `OutputWriter.WriteAll(held, ...)` and the skip path `WriteSkip`. `PrSkipTests`, `AliasedOutTests` pass. The consumer contract (read the exit code before any file) is unchanged, see notes. |
| 15 | 03-12 | Any target branch name git accepts is accepted, one validator used by `PrContext` and `ResolveRemoteBranch` | VERIFIED | `GitObjectReader.IsValidBranchName`, `PrContext` unchanged. `PrContextTests` and the `release/1.0+hotfix` end-to-end facts pass. |
| 16 | 03-13 | Every git child starts from an absolute path from PATH; git missing from PATH exits 1 with a fixed message | VERIFIED | `GitCommand.FindExecutable`, `GitNotFoundMessage`, `Start` in `BoundedProcess.cs` unchanged. The only other `BoundedProcess.Run(` caller in `src/` is the sidecar (CppSidecar.cs:314), as before. `GitExecutableTests` (9) pass. Dispositions in `03-REVIEW-DISPOSITION.md` unchanged. |
| 17 | 03-14 | `TryResolveCommit` returns null only on rev-parse exit 1; any other non-zero exit throws git's message; no origin fallback after a git failure | VERIFIED | `GitObjectReader.cs` and `ComparisonResolver.cs` unchanged since the previous report, which read the method line by line. `PrAnalysisTests.A_merge_commit_that_git_cannot_read_fails_the_run_with_gits_message_and_does_not_fall_back_to_the_origin_ref` (:351) and `MergeBaseTests.A_merge_commit_git_cannot_read_fails_with_gits_message_even_with_an_origin_ref` (:335) exist and pass. The exit-0-with-empty-stdout backstop branch remains test-free by design (no real git produces it). |

**Score:** 17/17 truths verified (3 roadmap criteria, 9 first-wave plan truth groups, 5 gap-closure truth groups); 0 present-but-behavior-unverified; no coincidental-reliance flag. Every behavior-dependent truth (cleanup on failure, nothing fetched, token never in a child, fork skipped before any request, repository unchanged, no fallback on a git failure) still has a named test in the 1807-test passing run.

### Prohibitions (judgment tier, ADR-550 D3/D4)

Settled in `03-UAT.md` (tests 1 to 6, 14, 15, 16 all `pass`, owner-accepted) and not re-opened except where Phase 4 changed the evidence base. Non-authoritative verdicts from this run:

| Prohibition | Verdict | Flag |
|-------------|---------|------|
| 03-01: no exported target source left on disk unless `--keep-trees` | upheld; unchanged (`CliApp.cs:264-274`). The refpack cache holds public reference assemblies, not target source. The accepted residuals of UAT test 1 (hard kill, failed delete) are unchanged. | none |
| 03-01: nothing written into the analysed repository | upheld for every git call (read-only verbs only, no new git caller). New write path in Phase 4: the reference-pack cache, outside the repository by default, operator-overridable with no containment check | unverified-prohibition, human review recommended (item 3b) |
| 03-06: no fetch or contact of any git remote | upheld; no git verb reaches a remote and no git caller was added. | none |
| 03-07: no type reported added or removed because its file could not be read on one side | upheld, and stronger than at the last report: sidecar parse failures are excluded from both models (999.2) | none (supersession noted, item 4) |
| 03-09: no request to Azure DevOps except the one read-only GET; nothing posted | upheld as worded. Phase 4's `ReferencePacks` adds GET requests to the fixed host `api.nuget.org`, no credential, pinned packages. The UAT test 5 evidence sentence "No other HTTP client in src" is stale. | unverified-prohibition, human review recommended (item 3a) |
| 03-09: an unreadable or malformed draft state is never treated as not-draft | upheld; `AdoPullRequestClient.Parse` unchanged; the real body probe (UAT test 8) found `isDraft` always present as a boolean. | none |
| 03-14 (three) | upheld; `GitObjectReader` and the 03-14 tests unchanged. The private-name guard ran clean on 2026-12-01 (UAT test 16). | none |

None is silently passed.

### Deferred, superseded and resolved items

- **R-01's second half ("extract a full model of both commits").** The previous report carried this as deferred to Phase 4. Phase 4 is complete, so it is no longer a later phase and I removed it from the `deferred` list. Phase 4's goal is "every in-scope language is extracted into `vdiff-model/v1` for both commits" and `04-VERIFICATION.md` is `status: passed`; the REQUIREMENTS.md coverage note reads "R-01 is owned by Phase 3 (head/base resolution and both trees); extraction of both commits happens in Phase 4". Phase 3's half is verified above; the extraction half is Phase 4's to claim and is not re-verified here. For the record, `TracerPipeline` extracts only changed, in-scope files (comment at TracerPipeline.cs:117); the extractors can read further files in their tree through `ExtractionSide.Scope` (for example project files). Whether that counts as "full model" is Phase 4's verdict, not Phase 3's.
- **UAT test 9 (parent order and origin ref).** The 2026-12-04 probe answered it: raw parent order holds (D-17 order), and a depth-1 checkout is shallow with no parents and no origin ref, so vdiff would exit 1 with the no-target-tip message. Not a Phase 3 code defect; gap G-03-9 (`status: failed`, `target_phase: 9`) in `03-UAT.md`. It is no longer a pending human check; it is the second `deferred` entry, backed by Phase 9 criterion 6. I did not edit `03-UAT.md`.
- **Job token in the pipeline step.** The previous report listed "the job token mapped into the step" as deferred to Phase 9, citing CONTEXT Deferred Ideas. No Phase 9 success criterion in ROADMAP.md names the token (grep of the Phase 9 section: zero hits). Without it a PR-mode run exits 1 with `AdoPullRequestClient.MissingTokenMessage`. It is not a Phase 3 must-have (no template exists yet), so it is not a gap here, but I did not keep it in `deferred` on weaker evidence: Phase 9 planning should add it to criterion 6 or an adjacent one.
- **UAT test 4 residual** (sidecar parse failures one-sided): closed by 999.2, see truth 10.
- **WR-02** (`TreeExporter` turns any `IOException` into a `path-invalid-on-os` skip) stays an owner-accepted deferral (03-UAT.md Deferred Follow-Ups, test 13; disposition `deferred`); it matches 03-05 truth 2 as written. No later roadmap phase names it.
- **IN-08 consumer contract.** A failed run leaves the previous run's files in a reused `--out`; Phases 8 and 9 must read the exit code before any file. Planning note, not a Phase 3 gap.

### Requirements Coverage

| Requirement | Source Plans | Description | Status | Evidence |
|-------------|--------------|-------------|--------|----------|
| R-01 | 03-01 to 03-08, 03-10, 03-12, 03-13, 03-14 | Resolve head and base (merge-base) from ADO PR variables and extract a full model of both commits | SATISFIED for Phase 3's half | SC1 and SC2 with the gap-closure plans. The "full model of both commits" half is owned by Phase 4 (verified `passed` there; see the item above). |
| R-04 | 03-02, 03-03, 03-09, 03-11 | Skip draft and fork PRs; no thread, exit 0 | SATISFIED in code; the real draft body confirmed by probe; the end-to-end skip against a real organisation not yet run | SC3. UAT test 7 stays blocked (human item 1). |

Both IDs appear in PLAN frontmatter and in REQUIREMENTS.md (lines 33 and 36 ticked, traceability rows 111 and 112 "Complete"). REQUIREMENTS.md maps no other ID to Phase 3, so nothing is orphaned.

### Required Artifacts and Key Links

All artifacts of all 14 plans pass `verify.artifacts` and all key links pass `verify.key-links` (counts in the evidence base). Level 3 and 4 trace of the two links Phase 4 moved: the sidecar call now runs `TracerPipeline.Run` -> `extractors[i].Extract(SideFor("base", baseExport, ...), SideFor("head", headExport, ...))` -> `CppExtractor` -> `CppSidecar.Extract` (CppSidecar.cs:314), with each side's files read from that side's own exported tree; the scope link now runs `ConfigLoader.Load` (base tree only) -> `new ScopeFilter(config, extensions)` -> `result.Scope` -> the out-of-scope count in `CliApp.cs:243-244`. Both are wired and fed real data (the exported files and the base-tree config), not static returns.

### Behavioral Spot-Checks

| Behavior | Command | Result | Status |
|----------|---------|--------|--------|
| Whole suite at HEAD ede3c4f | `dotnet test vdiff.sln -c Release --filter "Category!=MermaidCli"` (orchestrator) | 1807 passed, 0 failed, 0 skipped | PASS (cited) |
| Sidecar crate | `cargo test --locked --manifest-path extractors/cpp-ts/Cargo.toml` (orchestrator) | 158 passed | PASS (cited) |
| Phase 3 test groups at HEAD (Git, Ado, Output, Process, Contract, Diff, end-to-end, CLI options) | `dotnet test tests/Vdiff.Tests/Vdiff.Tests.csproj -c Release --filter "FullyQualifiedName~Vdiff.Tests.Git\|...Ado\|...Output\|...Process\|...Contract\|...Diff\|~TracerEndToEnd\|~CliOptionsTests"` (mine) | Stopped by me after 15m49s of a slower-than-expected run: 675 passed, 0 genuine failures; the one reported failure (`TreeLocationTests.A_tree_parent_inside_the_work_tree_is_refused_and_nothing_is_created`) is my own kill signal: its snapshot differs only in `stash list -> exit 143`, git being terminated mid-call | INCOMPLETE (not counted as evidence; the orchestrator's full run is the evidence) |
| Named behavioral tests still exist | grep of the facts named in truths 12 and 17 | all four present at the cited lines | PASS |

### Probe Execution

No plan declares a probe and the repository has no `scripts/*/tests/probe-*.sh`. SKIPPED.

### Anti-Patterns Found

| File | Line | Pattern | Severity | Impact |
|------|------|---------|----------|--------|
| none | | no debt markers or stubs in phase-modified source | | |

Open code-review items (03-REVIEW.md): 0 critical, 1 warning (WR-02, deferred by the owner), 8 info (IN-03 to IN-10). None contradicts a roadmap success criterion or a must-have as written. The `VDIFF_EXTRACT_*` parse order noted under SC3 is Info.

### Process notes

- `ROADMAP.md` line 45 still shows Phase 3 as `[ ]` while its Plans line reads 14/14 executed. That is correct for a phase whose verification is open; the orchestrator ticks it when this phase closes. The stale "1 more gap-closure plan (03-14) planned" text noted in the previous report is gone.
- `STATE.md` line 156 recorded this verification as stale; this report regenerates it, and `covered_files` and `covered_digest` above came from `verification.fingerprint`.

## Human Verification Required

### 1. Draft and fork detection against a real Azure DevOps organisation (UAT test 7, blocked: third-party)

**Test:** Open a draft PR and a fork PR; queue the draft PR's build validation by hand from the PR; queue the pipeline by hand for the draft PR's branch.
**Expected:** Draft and fork runs exit 0 with `skip.json` and no thread. The by-hand build validation exits 0 with `skip.json`. The by-hand pipeline run has no PR variables, exits 1 with the not-a-pull-request-build message and posts nothing; SC3 holds for that shape only once Phase 9 gates on `Build.Reason`.
**Why human:** No Azure DevOps organisation is connected for vdiff itself.

### 2. R-26 timing on a full-size target (UAT test 10, blocked: third-party)

**Test:** Measure tree export time and the hunk call's time at the first connected trial.
**Expected:** Both finish well inside the 5-minute P90 budget; the hunk call stays under its 5 minute and 256 MiB caps.
**Why human:** Needs a full-size target and a connected run. Phase 4 added extraction time, so the trial should time the whole run.

### 3. Re-confirm two owner-accepted prohibitions whose evidence Phase 4 changed

**Test:** (a) Read `ReferencePacks.cs:358-377`: GET to the fixed host `api.nuget.org`, no credential. (b) Read `ReferencePacks.FromEnvironment` (:176-193): cache under `VDIFF_REFPACK_CACHE` or the user's profile, with no check against the analysed repository.
**Expected:** The nuget.org fetch is outside "no request to Azure DevOps other than the one GET"; an operator-set cache inside the analysed repository is an accepted operator risk or gets a containment check like `--out`.
**Why human:** Judgment-tier prohibition; non-authoritative verdict upheld as worded.

### 4. Confirm the supersession of 03-07 truth 2's last clause

**Test:** Compare 03-07's "parse-timeout and parse-error are unchanged" with `ExclusionReasons.cs` and `Exclusions.CodeFor`.
**Expected:** Owner confirms 999.2 is the follow-up deferred on 2026-11-30 and records an override on that must-have.
**Why human:** A verifier cannot accept an override for the owner.

**This looks intentional.** To accept the 03-07 deviation, add to this file's frontmatter:

```yaml
overrides:
  - must_have: "the existing unprefixed codes non-utf8-path, parse-timeout and parse-error are unchanged"
    reason: "superseded by 999.2 (Phase 4, plan 04-14): parse failures are side-coded and exclude the path from both models; closes the UAT test 4 residual"
    accepted_by: "{owner}"
    accepted_at: "{ISO timestamp}"
```

## Gaps Summary

No gaps and no regressions. Phase 4 changed the consumers of the git layer and left the git layer itself untouched; every Phase 3 must-have still holds at HEAD ede3c4f. Two deferred items carry roadmap evidence (hand-queued run shape and the full-history checkout, both Phase 9). The four human items are the whole remaining list: two real-environment checks that need an organisation, and two owner confirmations raised by Phase 4 (an HTTP client and a cache path the Phase 3 evidence did not know about, and one plan clause that Phase 4 deliberately superseded).

---

_Verified: 2026-12-12_
_Verifier: Claude (gsd-verifier)_
