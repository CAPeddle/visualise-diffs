---
phase: 03-git-layer
plan: 09
subsystem: git-layer
tags: [pr-mode, azure-devops, skip, fork, draft, fail-closed, token-secrecy, csharp]

requires:
  - phase: 03-git-layer
    provides: SkipFile and vdiff-skip-v1 schema (03-02), ChildEnvironment token scrub and the fake sidecar dump-env mode (03-03), PrContext and the --pr check order (03-08)
provides:
  - "PrContext.IsFork, CollectionUri, ProjectId, RepositoryId with fail-closed validation, and the constants IsForkVariable, CollectionUriVariable, TeamFoundationCollectionUriVariable, ProjectIdVariable, RepositoryIdVariable, AccessTokenVariable"
  - "Vdiff.Core.Ado.AdoPullRequestClient (GetPullRequest, CreateDefaultHandler, TimeoutSeconds 30, MaxBodyBytes 2 MiB, ApiVersion 7.1, LookupFailedMessage, MissingTokenMessage) and PullRequestState"
  - "OutputWriter.WriteSkip, CliApp.SkipLine, CliHooks.CreateAdoHandler"
  - "skip.json under --out on a fork or draft pull request (exit 0, stdout one fixed line, stderr empty)"
  - "FakeAdoHandler and the shared PR test builders PrAnalysisTests.PrVariables, PrHooks and BuildPrHistory"
affects: [08, 09]

tech-stack:
  added: []
  patterns:
    - "fork decided from the pipeline variable before any network call or history operation; draft from one read-only GET that fails closed"
    - "the job token lives only in a local of CliApp.Run, is removed from the process environment before the first child, and is never a record member, message, URI or file"
    - "one set of shared PR test builders, so a variable that becomes required is added in one place"

key-files:
  created:
    - src/Vdiff.Core/Ado/AdoPullRequestClient.cs
    - tests/Vdiff.Tests/Ado/PrSkipTests.cs
    - tests/Vdiff.Tests/Ado/DraftLookupTests.cs
    - tests/Vdiff.Tests/Support/FakeAdoHandler.cs
  modified:
    - src/Vdiff.Core/Ado/PrContext.cs
    - src/Vdiff.Core/Cli/CliApp.cs
    - src/Vdiff.Core/Output/OutputWriter.cs
    - tests/Vdiff.Tests/Ado/PrAnalysisTests.cs
    - tests/Vdiff.Tests/Ado/PrContextTests.cs

key-decisions:
  - "A fork or draft is skipped through OutputWriter.WriteSkip (PATTERNS.md's SkipWriter.cs is not created, as the plan directs)"
  - "A forkSource object in the lookup response is a second fork signal and is checked before isDraft; a null forkSource is not one"
  - "The token is read through the same environment getter as the other variables and cleared with Environment.SetEnvironmentVariable right after PrContext is built, before the git version probe"
  - "GetPullRequest reads the body through the same 30-second cancellation source as the send, so a stalled body cannot outlive the timeout"

requirements-completed: [R-04]

coverage:
  - id: D1
    description: "A fork PR (IsFork True in any letter case) exits 0 before any network call or history operation, with skip.json (reason fork, schema-valid) as the only file under --out, on a full and on a depth-1 checkout"
    requirement: R-04
    verification:
      - kind: integration
        ref: "tests/Vdiff.Tests/Ado/PrSkipTests.cs#A_fork_pull_request_exits_zero_with_skip_json_only"
        status: pass
      - kind: integration
        ref: "tests/Vdiff.Tests/Ado/PrSkipTests.cs#A_fork_pull_request_on_a_depth_one_checkout_is_still_skipped_before_any_history_operation"
        status: pass
      - kind: integration
        ref: "tests/Vdiff.Tests/Ado/DraftLookupTests.cs#A_fork_pull_request_makes_no_request_at_all_even_when_the_script_says_draft"
        status: pass
    human_judgment: false
  - id: D2
    description: "A non-fork PR gets exactly one read-only GET (method, URI, Bearer header, Accept, no body); isDraft true or a forkSource skips, isDraft false or an absent key analyses"
    requirement: R-04
    verification:
      - kind: integration
        ref: "tests/Vdiff.Tests/Ado/DraftLookupTests.cs (draft, request shape, isDraft false, absent isDraft, forkSource, null forkSource)"
        status: pass
    human_judgment: true
    rationale: "Verified against a local fake endpoint only; no Azure DevOps organisation is connected. The real body (absent isDraft, forkSource) is checked at the first connected run (03-VALIDATION.md manual row)."
  - id: D3
    description: "Every unreadable lookup (no or empty token, 401/403/404/500, 302, wrong media type, bad, empty, non-object or oversized body, wrong or missing id, non-boolean isDraft, timeout, network and IO errors) exits 1 with a fixed message carrying at most the status, writes nothing, sends at most one request"
    requirement: R-04
    verification:
      - kind: integration
        ref: "tests/Vdiff.Tests/Ado/DraftLookupTests.cs#A_lookup_that_cannot_be_read_exits_one_with_a_fixed_message_and_writes_nothing (20 cases)"
        status: pass
    human_judgment: false
  - id: D4
    description: "The token never reaches stdout, stderr, an output file or a sidecar child's environment, and is gone from the process environment once read"
    requirement: R-04
    verification:
      - kind: integration
        ref: "tests/Vdiff.Tests/Ado/DraftLookupTests.cs#The_token_appears_in_no_stdout_stderr_or_output_file"
        status: pass
      - kind: integration
        ref: "tests/Vdiff.Tests/Ado/DraftLookupTests.cs#The_token_is_read_from_the_process_environment_cleared_and_never_reaches_a_child"
        status: pass
    human_judgment: false
  - id: D5
    description: "The collection address, project id and repository id are validated (https, trailing slash, no user info, query or fragment; GUIDs of exactly 36 characters) with variable-named messages that never echo the value; IsFork must be True or False"
    requirement: R-04
    verification:
      - kind: unit
        ref: "tests/Vdiff.Tests/Ado/PrContextTests.cs (96 cases)"
        status: pass
    human_judgment: false

duration: not measured (the full suite alone took most of the run)
completed: 2026-11-29
status: complete
actuals:
  tokens: 17625
  tasks: 3
  commits: 3
plan_head_before: a7ab26905221996de13c26ebcb5b80747668db27
plan_head_after: f80f9a5
---

# Phase 3 Plan 09: Skip draft and fork pull requests Summary

**`vdiff --pr` skips a fork PR from `System.PullRequest.IsFork` with no network call, and a draft (or `forkSource`) PR after one read-only GET with the job token; both exit 0 with a schema-valid `skip.json` only, every unreadable lookup exits 1, and the token is cleared from the process environment and never leaks.**

## Accomplishments

- `PrContext` gains `IsFork` (True or False in any case, else `System.PullRequest.IsFork (SYSTEM_PULLREQUEST_ISFORK) is missing or malformed`) and the three URL parts: `CollectionUri` (absolute https, printable ASCII, trailing slash, no user info, query or fragment; `SYSTEM_COLLECTIONURI`, else `SYSTEM_TEAMFOUNDATIONCOLLECTIONURI`), `ProjectId` and `RepositoryId` (36-character GUIDs). The token is never a member and `FromEnvironment` never reads it.
- `AdoPullRequestClient`: one GET to `{CollectionUri}{ProjectId}/_apis/git/repositories/{RepositoryId}/pullrequests/{id}?api-version=7.1`, `Authorization: Bearer`, `Accept: application/json`. The default handler is a `SocketsHttpHandler` with no redirect and no cookies. 30-second cancellation over send and body read, 2 MiB cap, no retry. Only 200 with an `application/json` media type, a matching `pullRequestId` and a boolean or absent `isDraft` gives a state; everything else throws `LookupFailedMessage(status)` (numeric status or none) with no URI, token, body or exception text.
- `CliApp.Run`: reads the token once through the environment getter and clears it with `Environment.SetEnvironmentVariable(..., null)` straight after `PrContext` is built, so it is gone before the git version probe starts the first child. Check order: variables, token read and clear, repository, first `--out` check, fork skip, token required, lookup (forkSource skips as fork, isDraft skips as draft), then the 03-08 history work. A skip runs the second `--out` check, holds `--out`, writes `skip.json` through `OutputWriter.WriteSkip` and prints `CliApp.SkipLine(reason)`; the tree workspace is created only afterwards, so a skip creates no temporary directory.
- `FakeAdoHandler` records method, URI, Authorization, Accept and body presence and answers from a scripted factory that may throw. `PrAnalysisTests` now exposes `PrVariables`, `PrHooks` and `BuildPrHistory`; `PrHooks` supplies a not-draft fake unless a test passes its own handler, so no PR-mode test reaches the network.

## Task Commits

1. **Task 1 (tracer): a fork PR is skipped with skip.json only** - `25c507c` (feat). The tracer gate (task 1's verify filter, PrSkipTests + PrContextTests + PrAnalysisTests) was green (75 passed) before task 2 started.
2. **Task 2: the draft state from one read-only GET** - `d8a7f67` (feat)
3. **Task 3: fail closed on every lookup failure; the token never leaks** - `f80f9a5` (test; also carries a one-line production fix, see Deviations)

## Verification

- Task 1 filter: Failed 0, Passed 75, Total 75.
- Task 2 filter (DraftLookupTests, PrSkipTests, PrAnalysisTests, PrContextTests): Failed 0, Passed 84, Total 84.
- Task 3 filter (those four plus ChildEnvironmentTests): first run Passed 151, Failed 2 of 153 (the GUID line-feed rows); after the fix PrContextTests alone Passed 96, Failed 0. The task 3 filter was not re-run as a whole after the fix; the full suite below covers it.
- Acceptance greps (all met): `AllowAutoRedirect = false` 1, `HttpMethod.Get` 1, `CreateAdoHandler` 3 in CliApp.cs and 1 in PrAnalysisTests.cs, `SetEnvironmentVariable` 1, `WriteSkip` 1, `IsFork` 1, `SkipReasons` 6, `internal static CliHooks PrHooks` 1, `PrHooks` 6 in PrSkipTests.cs, `example.invalid` 1 in PrAnalysisTests.cs, `MissingTokenMessage` 3, `LookupFailedMessage` 6 in DraftLookupTests.cs.
- `cargo test --locked --manifest-path extractors/cpp-ts/Cargo.toml`: 105 passed, 0 failed.
- No tracked `bin` or `obj` files (`git ls-files` over the four patterns returned nothing).
- `check-public-diff.sh --cached` printed `clean` before every commit.
- Full suite `dotnet test vdiff.sln -c Release --filter "Category!=MermaidCli"` (one run, after the last commit): Failed 0, Passed 1346, Skipped 0, Total 1346, 30 m 28 s. Reconciliation: baseline 1251 + 95 new tests = 1346. Per-class totals measured with `--list-tests`: PrContextTests 96 (was 45, +51), PrSkipTests 8 (new), DraftLookupTests 36 (new), PrAnalysisTests 8 (unchanged); 51 + 8 + 36 = 95, so nothing was dropped or undiscovered. The fixture ratchet tests ran inside this suite and passed.

## Notes for the verification report

- **The draft path is verified against a local fake endpoint only.** No Azure DevOps organisation is connected. The manual checks stay in 03-VALIDATION.md for the first connected trial: draft and fork PRs, the real response body (an absent `isDraft` for a non-draft PR is owner-accepted, owner decision 2026-11-26; a `forkSource` on a fork PR), the merge-commit parent order, presence of `origin/<target>`, Build Service read permission, and export and hunk-call timing.
- **ROADMAP criterion 3 is conditional for one run shape.** A run that carries the PR variables (a build validation queued by hand from a draft PR included) skips a draft with exit 0. A pipeline run queued by hand outside the PR's build validation has no PR variables and exits 1 with `PrContext.NotAPullRequestBuildMessage`, posting nothing; its exit 0 depends on Phase 9's template running the step only when `Build.Reason` is `PullRequest`.
- **A5 (assumed).** If the project Build Service identity cannot read the repository, every PR build exits 1 at the lookup (`HTTP 401/403/404`) until permission is granted; Phase 9's template must document it.
- Only one request is ever sent: a single GET of the pull request. Nothing is posted, updated or deleted. `DraftLookupTests` asserts a single recorded GET and zero requests for a fork.

## Deviations from Plan

### Auto-fixed Issues

**1. [Rule 1 - Bug] A GUID with a trailing line feed passed validation**
- **Found during:** task 3 (PrContextTests rows `ProjectId` and `RepositoryId` with `...555555555555\n`)
- **Issue:** `Guid.TryParseExact(value, "D", ...)` tolerates surrounding white space, so a project or repository id with a trailing line feed was accepted and would have been placed into the request URI.
- **Fix:** `RequireGuid` also requires `value.Length == 36`.
- **Files modified:** src/Vdiff.Core/Ado/PrContext.cs
- **Commit:** `f80f9a5`

### Other deviations

- **Files outside a task's list.** Task 2's commit changed `PrContextTests.cs` (the plan says it stays unchanged until task 3): the record's shape changed, so its valid-set equality and its "never reads the token" count (6 to 9 distinct variables) had to follow in the same commit or the task's own verify filter went red. Task 2's commit also touched `PrSkipTests.cs` (two helpers made `internal` for reuse). Task 3 added `PrContextTests`, `PrSkipTests` and `DraftLookupTests` rows as planned, and its commit carries the `PrContext` fix above.
- **`PrHooks` takes `IReadOnlyDictionary<string, string>`, not `<string, string?>`.** The nullable value type produced nullability warnings (CS8620) at every call site, and no caller passes a null value.
- **One extra constant.** `PrContext.TeamFoundationCollectionUriVariable` names the fallback variable; the plan listed it only in prose.
- **TDD red evidence.** Task 1's red was the compile error on `PrContext.IsForkVariable`. Task 2's red was the compile errors on `CollectionUriVariable`, `CreateAdoHandler` and the missing client. Task 3's failure matrix passed on its first run because task 2's client was written fail-closed from the start; the only red was the two GUID rows. Each task landed as one commit with its tests (the plan sets the commit scope per task, not per RED/GREEN step), so no separate RED commit exists.
- **Tracer gate.** Run as the task 1 verify filter and read before starting task 2; it was not repeated as a separate step.
- **Process.** Builds and test runs were made directly in this agent because it has no subagent dispatch tool; only summary lines were read. Commits end with the trailer the orchestrator's project rules require (`Claude Opus 5.5`); the harness attribution names a different model. History was not rewritten.
- Python edits that carried backslashes were mangled by the shell layer twice (a `\n` and a `\u007f` literal); both were repaired before any build, and later edits used the Edit tool.

## Known Stubs

None.

## Threat Flags

None. The one new network surface (the GET) is the plan's T-03-25 to T-03-29 register: https-only validated address, no redirect, fork check before any request, token only in a local and a Bearer header, 30 s and 2 MiB bounds, fail-closed decisions. T-03-27's "lookup failure treated as not-draft" is covered by the 20-case matrix.

## Handoff to Phase 9

The pipeline step must run `vdiff --pr` only when `Build.Reason` is `PullRequest`, because a pipeline run queued by hand outside a PR's build validation has no PR variables and exits 1 (ROADMAP criterion 3 for that run shape depends on it).

## Self-Check: PASSED

- FOUND: src/Vdiff.Core/Ado/AdoPullRequestClient.cs, tests/Vdiff.Tests/Ado/PrSkipTests.cs, tests/Vdiff.Tests/Ado/DraftLookupTests.cs, tests/Vdiff.Tests/Support/FakeAdoHandler.cs
- FOUND: commits 25c507c, d8a7f67, f80f9a5 in HEAD's history (`git rev-list --count` from the dispatch base `a7ab269` = 3 before this SUMMARY's own commit)
- No STATE.md or ROADMAP.md change; `git status` showed only this SUMMARY before it was committed.
