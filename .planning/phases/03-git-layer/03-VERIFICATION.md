---
phase: 03-git-layer
verified: 2026-12-01T12:30:00Z
status: human_needed
score: 17/17 must-haves verified
covered_files: [".planning/phases/03-git-layer/03-01-PLAN.md",".planning/phases/03-git-layer/03-01-SUMMARY.md",".planning/phases/03-git-layer/03-02-PLAN.md",".planning/phases/03-git-layer/03-02-SUMMARY.md",".planning/phases/03-git-layer/03-03-PLAN.md",".planning/phases/03-git-layer/03-03-SUMMARY.md",".planning/phases/03-git-layer/03-04-PLAN.md",".planning/phases/03-git-layer/03-04-SUMMARY.md",".planning/phases/03-git-layer/03-05-PLAN.md",".planning/phases/03-git-layer/03-05-SUMMARY.md",".planning/phases/03-git-layer/03-06-PLAN.md",".planning/phases/03-git-layer/03-06-SUMMARY.md",".planning/phases/03-git-layer/03-07-PLAN.md",".planning/phases/03-git-layer/03-07-SUMMARY.md",".planning/phases/03-git-layer/03-08-PLAN.md",".planning/phases/03-git-layer/03-08-SUMMARY.md",".planning/phases/03-git-layer/03-09-PLAN.md",".planning/phases/03-git-layer/03-09-SUMMARY.md",".planning/phases/03-git-layer/03-10-PLAN.md",".planning/phases/03-git-layer/03-10-SUMMARY.md",".planning/phases/03-git-layer/03-11-PLAN.md",".planning/phases/03-git-layer/03-11-SUMMARY.md",".planning/phases/03-git-layer/03-12-PLAN.md",".planning/phases/03-git-layer/03-12-SUMMARY.md",".planning/phases/03-git-layer/03-13-PLAN.md",".planning/phases/03-git-layer/03-13-SUMMARY.md",".planning/phases/03-git-layer/03-14-PLAN.md",".planning/phases/03-git-layer/03-14-SUMMARY.md","docs/how-to/private-fixtures.md","docs/schema/README.md","docs/schema/vdiff-run-meta-v1.schema.json","docs/schema/vdiff-skip-v1.schema.json","src/Vdiff.Core/Ado/AdoPullRequestClient.cs","src/Vdiff.Core/Ado/PrContext.cs","src/Vdiff.Core/Cli/CliApp.cs","src/Vdiff.Core/Cli/CliOptions.cs","src/Vdiff.Core/Diff/ModelDiffer.cs","src/Vdiff.Core/Extraction/CppSidecar.cs","src/Vdiff.Core/Git/ChangeSet.cs","src/Vdiff.Core/Git/ComparisonResolver.cs","src/Vdiff.Core/Git/GitObjectReader.cs","src/Vdiff.Core/Git/PathRules.cs","src/Vdiff.Core/Git/TreeExporter.cs","src/Vdiff.Core/Model/Canonical.cs","src/Vdiff.Core/Model/ExclusionReasons.cs","src/Vdiff.Core/Model/RunMeta.cs","src/Vdiff.Core/Model/SkipFile.cs","src/Vdiff.Core/Output/OutputWriter.cs","src/Vdiff.Core/Output/TreeWorkspace.cs","src/Vdiff.Core/Pipeline/Exclusions.cs","src/Vdiff.Core/Pipeline/TracerPipeline.cs","src/Vdiff.Core/Process/BoundedProcess.cs","tests/Vdiff.FakeSidecar/Program.cs","tests/Vdiff.Tests/Ado/DraftLookupTests.cs","tests/Vdiff.Tests/Ado/PrAnalysisTests.cs","tests/Vdiff.Tests/Ado/PrContextTests.cs","tests/Vdiff.Tests/Ado/PrSkipTests.cs","tests/Vdiff.Tests/CliOptionsTests.cs","tests/Vdiff.Tests/Contract/CanonicalSerialisationTests.cs","tests/Vdiff.Tests/Contract/ContractSamples.cs","tests/Vdiff.Tests/Contract/SchemaFreezeTests.cs","tests/Vdiff.Tests/Contract/SchemaParityTests.cs","tests/Vdiff.Tests/Contract/SchemaSupport.cs","tests/Vdiff.Tests/Contract/SchemaValidationTests.cs","tests/Vdiff.Tests/Diff/ModelBuilderTests.cs","tests/Vdiff.Tests/Diff/ModelDifferTests.cs","tests/Vdiff.Tests/Git/ChangeSetTests.cs","tests/Vdiff.Tests/Git/ExportPlanTests.cs","tests/Vdiff.Tests/Git/HunkTests.cs","tests/Vdiff.Tests/Git/IncompleteCloneTests.cs","tests/Vdiff.Tests/Git/MergeBaseTests.cs","tests/Vdiff.Tests/Git/PathRulesTests.cs","tests/Vdiff.Tests/Git/TreeExportTests.cs","tests/Vdiff.Tests/Git/TreeLocationTests.cs","tests/Vdiff.Tests/Git/UnreadableSideTests.cs","tests/Vdiff.Tests/GitObjectReaderTests.cs","tests/Vdiff.Tests/Output/DeterminismTests.cs","tests/Vdiff.Tests/Process/ChildEnvironmentTests.cs","tests/Vdiff.Tests/Process/GitExecutableTests.cs","tests/Vdiff.Tests/Safety/HostileInputTests.cs","tests/Vdiff.Tests/Support/FakeAdoHandler.cs","tests/Vdiff.Tests/Support/SupportTests.cs","tests/Vdiff.Tests/Support/SyntheticRepo.cs","tests/Vdiff.Tests/TracerEndToEndTests.cs"]
covered_digest: "v4:sha256:4b6d506d318385cf42cf77cc495b5d445d61e0c6f823a35c3d4c755f07fbca32"
behavior_unverified: 0
overrides_applied: 0
re_verification:
  previous_status: human_needed
  previous_score: 12/12
  gaps_closed:
    - "UAT G-03-11 / review WR-03 (03-10): an absent Build.SourceVersion merge commit falls back to origin/<target> (D-17 amended 2026-11-30)"
    - "UAT G-03-12 / review WR-01 (03-11): each output mode owns --out; a skip removes the six run files and a full run removes skip.json"
    - "UAT G-03-13 / review WR-04 (03-12): target branches are validated by git's branch-name rules, one validator in two places"
    - "UAT G-03-13 / review WR-05 (03-13): every git child starts from an absolute path taken from PATH"
    - "Review WR-06 / threat T-03-30 (03-14): TryResolveCommit returns null only on rev-parse exit 1; any other non-zero exit throws git's message"
  gaps_remaining: []
  regressions: []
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
  - test: "UNVERIFIED-PROHIBITION (human review recommended), 03-14: 'MUST NOT treat a git failure on the Build.SourceVersion lookup (any rev-parse exit other than 1) as an absent merge commit, and MUST NOT finish with exit 0 on a comparison whose base came from the origin/<target> fallback after such a failure'. Non-authoritative LLM-judge verdict: upheld. Evidence: GitObjectReader.TryResolveCommit (GitObjectReader.cs:159-192) returns null only for exit 1 or empty stdout and throws Failure(\"rev-parse\", result) otherwise; ComparisonResolver.cs:54 has no catch around it; PrAnalysisTests.A_merge_commit_that_git_cannot_read_fails_the_run_with_gits_message_and_does_not_fall_back_to_the_origin_ref (live origin ref planted, exit 1, no fallback) and MergeBaseTests.A_merge_commit_git_cannot_read_fails_with_gits_message_even_with_an_origin_ref both pass."
    expected: "Owner confirms. Residual the owner should know: an ambiguous abbreviated id under --verify --quiet was never probed and is believed to exit 1 (read as absent); Azure Pipelines supplies full 40-character ids, so the pipeline cannot reach it. The exit-code contract was probed on git for Windows only; the Linux leg has never run."
    why_human: "Judgment-tier prohibition (ADR-550 D3/D4); autonomous verify may not mark it resolved."
  - test: "UNVERIFIED-PROHIBITION (human review recommended), 03-14: 'MUST NOT fetch, repair, rewrite or delete any object, ref or file of the analysed repository on this error path'. Non-authoritative verdict: upheld. Evidence: the error path is a thrown VdiffException with no git write verb (read-only argv set, GIT_NO_LAZY_FETCH=1); the PrAnalysisTests fact takes RepoSnapshot.Take(repo.Root, repo.OutDir) after the corruption and asserts it equal after the run; --out and the tree sandbox are asserted empty."
    expected: "Owner confirms."
    why_human: "Judgment-tier prohibition."
  - test: "UNVERIFIED-PROHIBITION (human review recommended), 03-14: 'MUST NOT put a target-product name, identifier or target-measured figure into code, tests, messages or committed files'. No verdict: the private name list is not available to this verifier, and the repository's check-public-diff.sh guard was not run by me. Fixtures are scripted synthetic repositories (SyntheticRepo.CommitTree, CorruptLooseObject) and test strings are generic."
    expected: "The orchestrator's private public-repo guard on the commit diff reports clean."
    why_human: "Only the guard holds the private name list; a grep by this verifier is not a substitute."
  - test: "Draft and fork detection against a real Azure DevOps organisation (03-VALIDATION manual row 1; 03-UAT.md test 7, blocked: third-party). Open a draft PR and a fork PR; queue the draft PR's build validation by hand from the PR; queue the pipeline by hand for the draft PR's branch."
    expected: "Draft and fork runs exit 0 with skip.json and no thread. The by-hand build validation exits 0 with skip.json. The by-hand pipeline run has no PR variables and exits 1 with the not-a-pull-request-build message and posts nothing; SC3 holds for that shape only once Phase 9 gates on Build.Reason."
    why_human: "No Azure DevOps organisation is connected. The draft path is verified here only against a local fake HttpMessageHandler."
  - test: "Real REST body for D-22 and the token scope (03-UAT.md tests 6 and 8, blocked: third-party). In the real pull-request GET response, check whether isDraft is present for a draft PR and absent or false for a non-draft PR; confirm the job token can read it."
    expected: "A draft PR returns isDraft true. If a draft PR's body ever lacks the key, D-22's absent-means-not-draft rule would run the analysis on a draft and must be revisited."
    why_human: "Needs a real organisation; D-22 says 'confirm against the real body at the first connected run'."
  - test: "Merge-commit parent order and origin ref (03-VALIDATION manual row 2, 03-08 assumption A2; 03-UAT.md test 9, blocked: third-party). In the job log of the first connected run record git log -1 --format=%P of Build.SourceVersion and git branch -r."
    expected: "Build.SourceVersion has two parents with the PR source commit second (D-17), and refs/remotes/origin/<target> exists on the agent. If the parent order differs, D-17 uses the origin fallback; if origin/<target> is also absent the run exits 1 with the no-target-tip message."
    why_human: "Needs a real agent checkout."
  - test: "R-26 timing on a full-size target (03-VALIDATION manual row 3; 03-UAT.md test 10, blocked: third-party). Measure tree export time and the hunk call's time (03-04 call B) at the first connected trial."
    expected: "Export and hunk call finish well inside the 5-minute P90 budget; the hunk call stays under its 5 minute and 256 MiB caps (a breach exits 1 by D-24)."
    why_human: "Only a synthetic probe (about 1,170 files/s) exists."
---

# Phase 3: Git Layer Verification Report

**Phase Goal:** Given an Azure DevOps PR context, the tool knows exactly what to compare and which PRs to leave alone.
**Verified:** 2026-12-01
**Status:** human_needed
**Re-verification:** Yes. This replaces the 2026-11-29 report (plans 03-01 to 03-09) and covers plans 03-01 to 03-14, including the four UAT gap-closure plans (03-10 to 03-13) and the WR-06 gap-closure plan (03-14).

The goal is achieved in the code and I found no gap. The status stays `human_needed` for two reasons. Three judgment-tier prohibitions of 03-14 carry only a non-authoritative verdict, one of them waiting on the private public-repo guard. Four real-environment checks need an Azure DevOps organisation that is not connected (UAT tests 6 to 10, all `blocked: third-party`). The owner-judgment items of the first report (prohibitions 1 to 5, WR-01, WR-03, WR-04, WR-05 triage) are settled in `03-UAT.md` and the disposition file, so they are no longer open here. I did not edit `03-UAT.md`.

## Evidence base

- Full suite, run by the orchestrator, not by me: `dotnet test vdiff.sln --nologo --filter "Category!=MermaidCli"` at e3854d3 gave Passed 1398, Failed 0, Total 1398. `git diff --stat e3854d3 HEAD -- src tests` is empty, so the result stands for HEAD a4b4633. 1398 is the figure the 03-14 plan predicted (1393 + 5), so no test was dropped.
- Targeted run by me: `dotnet test tests/Vdiff.Tests/Vdiff.Tests.csproj --nologo --filter "FullyQualifiedName~TryResolveCommit_|FullyQualifiedName~git_cannot_read|FullyQualifiedName~A_merge_commit_that_git_cannot_read|FullyQualifiedName~Absent|FullyQualifiedName~ResolveCommit_"` gave Passed 32, Failed 0, Total 32 (25 s). It includes all five 03-14 facts and the 03-10 absent-merge-commit facts.
- `verify.artifacts` and `verify.key-links` on 03-10 to 03-14: every artifact passes (5/5, 3/3, 3/3, 4/4, 9/9) and every key link verifies (2/2, 2/2, 2/2, 2/2, 3/3). The first report recorded 37/37 and 22/22 for 03-01 to 03-09 and I did not repeat that run.
- Working tree clean at HEAD a4b4633. No `TBD`, `FIXME`, `XXX`, `TODO`, `HACK` or `NotImplementedException` in `src/`. In `tests/` the only hit is a test-data string (`PrivateFixtureTests.cs:553`, the text `TBD` as an input row to a table validator), not a debt marker.
- Line endings: `03-SECURITY.md`, `03-REVIEW.md`, `03-REVIEW-DISPOSITION.md` and `03-UAT.md` are all LF; `03-VALIDATION.md` is CRLF with CR count equal to LF count (110/110). No mixed file.
- `scripts/check-public-diff.sh` is not in this clone (the plans name the copy under shared-copilot) and I do not hold the private name list, so I did not run it. See the third human item.

## Goal Achievement

### Roadmap success criteria (the contract)

| # | Truth | Status | Evidence |
|---|-------|--------|----------|
| SC1 | From the PR variables the tool resolves head and base (base = `merge-base(target tip, head)`), and exports raw trees of both commits to a temp directory | VERIFIED | `ComparisonResolver.ResolvePullRequest` (ComparisonResolver.cs:42-75): head = `ResolveCommit(sourceCommitId)`; merge commit via the optional `TryResolveCommit(sourceVersion)` (:54); tip = first parent when the second parent is head, else `refs/remotes/origin/<target>`; base = first of `git merge-base --all`. `CliApp.Run` creates `TreeWorkspace`; `TracerPipeline` exports both sides with `TreeExporter.Export`. Tests: `PrAnalysisTests` (13), `MergeBaseTests` (34), `TreeExportTests`. The WR-03 caveat of the first report is closed by 03-10 (an absent merge commit now falls back and is tested), and WR-06 by 03-14 (a git failure no longer falls back silently). Real-agent facts (parent order, `origin/<target>`) stay in human verification. |
| SC2 | Lists changed files, finds rename pairs with a similarity score, maps diff hunks to source spans; unit tests on a scripted repo pass | VERIFIED (as amended by D-18/D-21) | `GitObjectReader.ListChanges` (`diff-tree -r -z --raw -M50% -l1000`, then a zero-context whitespace-blind `-p` call), `ParseDiffTree`, `ParseHunks`. `ChangeSetTests` and `HunkTests` pass inside the 1398. "Source spans" means line ranges per side; member spans are Phase 5 (D-18). |
| SC3 | A draft PR and a fork PR are each skipped: no thread, exit 0, for PR-triggered builds that carry the PR variables (D-23) | VERIFIED against a fake endpoint only | `CliApp.Run` skip path: `IsFork` before any network or history call; one read-only GET decides draft; `OutputWriter.WriteSkip` writes `skip.json` only and, since 03-11, removes stale run files. `PrSkipTests` and `DraftLookupTests` pass. The hand-queued shape exits 1 by D-23; Phase 9 SC5 completes it (deferred). The draft path has never touched a real organisation. |

### Plan truths (grouped by plan)

| # | Plan | Truth group | Status | Evidence |
|---|------|-------------|--------|----------|
| 4 | 03-01 | Offline run exports both trees raw to a temp dir, reads from them, never follows symlink or gitlink, repo unchanged, trees deleted on success and failure (kept with `--keep-trees`), byte-identical across temp parents | VERIFIED | `TreeExporter`, `TreeWorkspace`, `TracerPipeline`; `TreeExportTests`, `TreeLocationTests`, `DeterminismTests` pass in the 1398. |
| 5 | 03-02 | `other_merge_bases` optional in run-meta (one re-pin); `vdiff-skip-v1` schema closed, pinned and in parity with `SkipFile`; contract review recorded | VERIFIED | `docs/schema/vdiff-skip-v1.schema.json`; `SchemaFreezeTests`, `SchemaParityTests`, `SchemaValidationTests` in the 1398; `03-02-SUMMARY.md` records the review. |
| 6 | 03-03 | No git or sidecar child receives `SYSTEM_ACCESSTOKEN` or `AZURE_DEVOPS_EXT_PAT`; git in the C locale; scripted-repo helpers | VERIFIED | `ChildEnvironment.SecretVariables`, `GitCommand.BuildEnvironment` (`LC_ALL=C`, `GIT_NO_LAZY_FETCH=1`); `ChildEnvironmentTests`, `DraftLookupTests` in the 1398. |
| 7 | 03-04 | Change list covers every changed path with explicit 50% and limit 1000; per-side kinds; hunks zero-context, whitespace-blind, joined by blob ids; hunk cap exits 1 (D-24) | VERIFIED | `ChangeSet.cs`, `GitObjectReader.ListChanges`; `ChangeSetTests`, `HunkTests`. |
| 8 | 03-05 | Hostile-tree path rules, case collisions, tiered limits, out-of-scope count line | VERIFIED (truth 3 as amended by D-26) | `PathRules.Check`, `TreeExporter.Plan`; `PathRulesTests`, `ExportPlanTests`. Only case collisions are detected under `InvariantGlobalization`, which is what D-26 settles. |
| 9 | 03-06 | Partial, damaged and shallow clones exit 1 naming `fetchDepth: 0`; nothing fetched | VERIFIED | `GitObjectReader.IsShallow`, `ShallowCloneMessage`; `IncompleteCloneTests` (5), unchanged by 03-14 and passing. |
| 10 | 03-07 | A file unreadable on one side is excluded from both models with `<side>-<reason>`; rename partners together; D-11 warning | VERIFIED | `Exclusions.Build`, `ExclusionReasons`, `ModelDiffer.ExcludedFilesWarning`; `UnreadableSideTests` (11). |
| 11 | 03-08 | `--pr` is the only way into PR mode; head = `SourceCommitId`; D-17 tip rule; base = first merge base with the rest recorded; PR variables fail closed | VERIFIED | `PrContext`, `ComparisonResolver`, `CliApp.cs`; `PrAnalysisTests`, `MergeBaseTests`, `PrContextTests`. The unpromised absent-merge-commit case of the first report is now promised and tested (03-10). |
| 12 | 03-09 | Fork skipped before any request; one read-only GET; fail closed on every unreadable result; token read once and removed before the first child | VERIFIED | `AdoPullRequestClient`, `CliApp.cs`; `DraftLookupTests`, `PrSkipTests`. |
| 13 | 03-10 | The merge-commit lookup is optional: absent id falls back to `origin/<target>`; no origin ref gives `NoTargetTipMessage`; shallow gives `ShallowCloneMessage`; shadowed abbreviation still throws; head keeps its failures; D-17 and the class comment record "not pinned across re-runs" | VERIFIED | `TryResolveCommit` (GitObjectReader.cs:159) and `ResolvePullRequest` (:54); class comment ComparisonResolver.cs:18-19 holds "not pinned across re-runs"; D-17 amended 2026-11-30 in `03-CONTEXT.md:80-90`. `PrAnalysisTests` absent-merge facts, `MergeBaseTests` rows and `IncompleteCloneTests` pass. |
| 14 | 03-11 | A full run removes a stale `skip.json`; a skip removes the six run files; removal touches only the fixed names by the held path; a failed run leaves `--out` untouched | VERIFIED | `OutputWriter.cs:89` (`RemoveIfPresent(held.Path, SkipFile.FileName)` first in `WriteAll`), `:104` (`RemoveIfPresent`, `File.Delete`, so a planted link is removed as a directory entry), `:115-118` (`WriteSkip` loops `FileNames`). `PrSkipTests` (11) and `AliasedOutTests` pass. Residual stated in the plan: a run that exits 1 before the write leaves a stale `skip.json`, so consumers read the exit code first (review IN-08; Phases 8 and 9 must state it). |
| 15 | 03-12 | Any target branch name git accepts is accepted, one validator (`GitObjectReader.IsValidBranchName`) used by `PrContext` and `ResolveRemoteBranch`; names git refuses still fail closed before any git call with a message that never echoes the value | VERIFIED | `GitObjectReader.cs:291` (validator), `:345` (`ResolveRemoteBranch` guard); `PrContext.cs:209`. `PrContextTests` and the `release/1.0+hotfix` end-to-end facts in `PrAnalysisTests` (through the merge commit and through the origin fallback) pass. |
| 16 | 03-13 | Every git child starts from an absolute path from PATH's fully qualified entries (no relative, empty, `.` or current-directory entry); git missing from PATH exits 1 with a fixed message; messages name `git`; the review disposition and validation map record the triage | VERIFIED | `GitCommand.FindExecutable` (BoundedProcess.cs:375), `GitNotFoundMessage` (:354), `Executable` (:367), `Start` (:432, `displayName: "git"`). The only other `BoundedProcess.Run(` caller in `src/` is `CppSidecar.cs:273`, which runs the sidecar, not git. `GitExecutableTests` (9) pass. Dispositions in `03-REVIEW-DISPOSITION.md` read WR-01 fixed by 03-11, WR-03 fixed by 03-10, WR-04 fixed by 03-12, WR-05 fixed by 03-13, WR-02 deferred. |
| 17 | 03-14 | `TryResolveCommit` returns null only on `rev-parse --verify --quiet` exit 1 (or exit 0 with empty output); any other non-zero exit throws `git rev-parse failed (exit N): <stderr tail>`; an unreadable merge commit fails the run with exit 1, nothing written, repository unchanged, no origin fallback; existing messages unchanged; WR-06 recorded fixed, T-03-30 closed, T-03-38 accepted | VERIFIED | Code read at GitObjectReader.cs:159-192: exit 1 returns null (:163-167), any other non-zero throws `Failure("rev-parse", result)` (:169-172), empty stdout returns null (:174-178), the not-a-full-id and shadowed-abbreviation throws and the lowercase return are unchanged (:180-191). `ResolveCommit` (:199-202) keeps the shallow and does-not-name messages and inherits the mapping. `ComparisonResolver.cs:54` calls it with no catch, so the throw reaches `CliApp`. Tests (all passed in my targeted run): `PrAnalysisTests.A_merge_commit_that_git_cannot_read_fails_the_run_with_gits_message_and_does_not_fall_back_to_the_origin_ref` (exit 1, empty stdout, stderr starts `vdiff: git rev-parse failed (exit 128): `, contains `fatal:`, not `NoTargetTipMessage`, `--out` and sandbox empty, `RepoSnapshot` equal, a live `refs/remotes/origin/main` planted so a regression would turn it red); `MergeBaseTests.A_merge_commit_git_cannot_read_fails_with_gits_message_even_with_an_origin_ref` (also proves the same reader still resolves the readable merge commit); three `GitObjectReaderTests.TryResolveCommit_*` facts pinning exit 1 to null (absent id, abbreviation, blob id) and exit 128 to a throw (corrupt object, not a repository). `SyntheticRepo.CorruptLooseObject` (:204-216) throws on a missing loose file rather than testing nothing. 03-SECURITY.md: `threats_open: 0`, `status: verified`, T-03-30 closed (:83), T-03-38 and AR-03-06 added, both sign-off boxes ticked, audit row 39/39/0. 03-REVIEW-DISPOSITION.md: WR-06 `fixed`. 03-VALIDATION.md: `nyquist_compliant: true`, a `03-14 T1, T2` row. |

**Score:** 17/17 truths verified (3 roadmap criteria, 9 first-wave plan truth groups, 5 gap-closure truth groups); 0 present-but-behavior-unverified. Every behavior-dependent truth (cleanup on failure, nothing fetched, token never in a child, fork skipped before any request, repository unchanged, no fallback on a git failure) has a named passing test.

The 03-14 backstop truth (the exit-0-with-empty-stdout branch returns null) is not test-covered by design: no real git produces that output. I confirmed it by reading GitObjectReader.cs:174-178. It is a defensive branch, not a path the phase depends on.

### Prohibitions (03-14, judgment tier)

| Prohibition | Verdict | Flag |
|-------------|---------|------|
| MUST NOT treat a git failure on the lookup as an absent merge commit, nor exit 0 on a fallback base after one | upheld (non-authoritative) | unverified-prohibition, human review recommended |
| MUST NOT fetch, repair, rewrite or delete anything on the error path | upheld (non-authoritative) | unverified-prohibition, human review recommended |
| MUST NOT put a target-product name, identifier or figure into committed files | no verdict from me | unverified-prohibition, waits on the private guard |

None is silently passed; all three are in `human_verification`.

### D-22 to D-26 as applied

Unchanged from the first report and not touched by 03-10 to 03-14: D-22 (absent `isDraft` is not a draft; `DraftLookupTests`), D-23 (no PR variables exits 1; Phase 9 SC5), D-24 (hunk cap exits 1), D-26 (case-only collisions). D-17 is amended 2026-11-30 and the amendment is in the code and the tests (truth 13).

### Judgement calls

- **WR-02 is deferred, not fixed.** `TreeExporter` still turns any `IOException` into a `path-invalid-on-os` skip. The owner deferred it on 2026-11-30 (03-UAT.md Deferred Follow-Ups, test 13; disposition `deferred`). It matches 03-05 truth 2 as written, so it breaks no must-have. No later roadmap phase names it, so it is not in the `deferred` list above; it is an owner-accepted deferral.
- **IN-08 consumer contract.** A failed run leaves the previous run's files in a reused `--out`. 03-11 accepted this by design (T-01-28). Phases 8 and 9 must read the exit code before any file. This is a planning note for those phases, not a Phase 3 gap.
- **IN-10 test brittleness.** Four assertions pin git's exit 128 and `fatal:` wording. If a future git reports a corrupt loose object with exit 1, `TryResolveCommit` would read it as absent. The unit rows turn red on such a git instead of passing silently, so I rate it Info, as the reviewer did.
- **Unprobed edges of 03-14, as the plan flagged them.** Ambiguous abbreviated ids under `--quiet`, and the Linux leg of git's exit contract (the Linux leg has never run, STATE.md Phase 2 blocker). Reach is very low because the pipeline passes full ids.

### Requirements Coverage

| Requirement | Source Plans | Description | Status | Evidence |
|-------------|--------------|-------------|--------|----------|
| R-01 | 03-01 to 03-08, 03-10, 03-12, 03-13, 03-14 | Resolve head and base (merge-base) from ADO PR variables and extract a full model of both commits | SATISFIED for Phase 3's half | SC1 and SC2 with the gap-closure plans above. The "full model of both commits" half is owned by Phase 4 per the REQUIREMENTS.md note (deferred). |
| R-04 | 03-02, 03-03, 03-09, 03-11 | Skip draft and fork PRs; no thread, exit 0 | SATISFIED in code, unproven against a real organisation | SC3. The manual-only rows stay open (human verification). |

Both IDs appear in PLAN frontmatter (03-14 declares `requirements: [R-01]`) and in REQUIREMENTS.md (lines 33 and 36 ticked, traceability rows 111 and 112 "Complete"). REQUIREMENTS.md maps no other ID to Phase 3, so nothing is orphaned. Both rows were ticked Complete before the manual-only checks were done.

### Required Artifacts and Key Links

All artifacts of 03-10 to 03-14 pass `verify.artifacts` and all key links pass `verify.key-links` (counts above). Level 3 and 4 spot checks: `TryResolveCommit` feeds `ResolvePullRequest` (:54) and `ResolveCommit`; `IsValidBranchName` feeds `PrContext` and `ResolveRemoteBranch`; `GitCommand.Start` is the single path to a git child; `RemoveIfPresent` runs inside `WriteAll` and `WriteSkip`. No hollow or static data sources found.

### Behavioral Spot-Checks and Probes

| Behavior | Command | Result | Status |
|----------|---------|--------|--------|
| 03-14 and 03-10 resolver behavior | targeted `dotnet test` filter above | Passed 32, Failed 0 | PASS |
| Whole suite | `dotnet test vdiff.sln --filter "Category!=MermaidCli"` at e3854d3 (orchestrator; src and tests identical at HEAD) | Passed 1398, Failed 0, Total 1398 | PASS (cited) |
| Probes | none declared by any plan | n/a | SKIPPED |

### Anti-Patterns Found

| File | Line | Pattern | Severity | Impact |
|------|------|---------|----------|--------|
| none | | no debt markers or stubs in phase-modified source | | |

Open code-review items (03-REVIEW.md, incremental after 03-14): 0 critical, 1 warning (WR-02, deferred by the owner), 8 info (IN-03 to IN-10). None contradicts a roadmap success criterion or a must-have as written.

### Process notes

- `03-VALIDATION.md` is now `status: validated`, `nyquist_compliant: true`, `wave_0_complete: true`, with a row for each gap-closure plan. This closes the first report's process note.
- `ROADMAP.md` line 169 still says "1 more gap-closure plan (03-14) ... planned" while line 198 ticks 03-14 and the same line says 14/14 executed. That is stale text in a file the orchestrator owns; I did not edit it.

### Gaps Summary

No gaps. Three items are deferred with roadmap evidence (hand-queued run shape and `fetchDepth: 0` to Phase 9, full-model extraction to Phase 4). The seven human-verification items in the frontmatter are the whole remaining list: three prohibition confirmations for 03-14 (one waiting on the private guard) and four real-environment checks. UAT tests 6 to 10 stay `blocked: third-party` in `03-UAT.md`.

---

_Verified: 2026-12-01_
_Verifier: Claude (gsd-verifier)_
