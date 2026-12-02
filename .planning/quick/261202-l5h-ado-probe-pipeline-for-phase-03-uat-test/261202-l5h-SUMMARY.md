---
phase: quick-261202-l5h
plan: 01
subsystem: ci
tags: [azure-pipelines, uat-probe, pwsh, phase-03-uat, d-17, d-22, r-01, r-04]
requires:
  - phase: 03-git-layer
    provides: PrContext variable names, AdoPullRequestClient URL shape, GitObjectReader git calls
provides:
  - pipelines/uat-probe-phase03.yml: temporary two-step pwsh probe (git facts, one read-only PR GET) for Phase 03 UAT tests 6, 8 and 9
  - tests/Vdiff.Tests/Ci/UatProbePipelineTests.cs: offline behavioural runs of both steps plus static guard rules with single-defect negatives
affects: [03-UAT tests 6, 8, 9 (still blocked until the owner's logs come back)]
tech-stack:
  added: []
  patterns:
    - "Run an extracted pipeline pwsh step unmodified in a child pwsh, with a shadowing function standing in for the web cmdlet"
    - "Per-file guard class instead of widening PipelineYamlTests or RepoHygieneTests"
key-files:
  created:
    - pipelines/uat-probe-phase03.yml
    - tests/Vdiff.Tests/Ci/UatProbePipelineTests.cs
  modified:
    - .gitattributes
key-decisions:
  - "The response of the single GET is read from an output variable (-OutVariable), because the real cmdlet raises a refused 302 as an error that carries no response; only the output variable still holds its status"
  - "PipelineYamlTests, RepoHygieneTests and azure-pipelines.yml are untouched; the probe has its own guard class"
status: complete
commits: 3
plan_head_before: c355efd2b1ed97e8351c8f6f1f3514901eac9c25
plan_head_after: 6e8ece5e847d50e7f72a574b05f645492183204a
duration: "about 25 minutes (start 2026-12-02T15:09:33Z, last commit before 15:35Z; the full suite alone took 15 m 41 s)"
actuals:
  tokens: 13234
  tasks: 3
  commits: 3
completed: 2026-12-02
---

# Phase quick-261202-l5h Plan 01: ADO probe pipeline for Phase 03 UAT tests 6, 8 and 9 Summary

A self-contained, temporary Azure Pipelines file (`pipelines/uat-probe-phase03.yml`) with two pwsh steps that print fixed `probe:` lines: local git facts for test 9 (D-17) and one read-only pull-request GET for tests 6 and 8 (D-22), both proven offline against synthetic repositories and a shadowed web cmdlet, and guarded by 53 tests of its own.

## Commits

| Task | Commit | Message |
|------|--------|---------|
| 1 (tracer) | `0c344a1` | test(quick-261202-l5h): probe pipeline git-facts step for UAT test 9 |
| 2 | `c585d74` | test(quick-261202-l5h): probe pipeline draft-state step for UAT tests 6 and 8 |
| 3 | `6e8ece5` | test(quick-261202-l5h): guard rules for the UAT probe pipeline |

Nothing was pushed. The target-name guard (`check-public-diff.sh --cached`) printed `clean: no target names in diff (--cached)` before each of the three commits.

## Results

- Full suite, `dotnet test vdiff.sln -c Release --no-build --filter "Category!=MermaidCli"`: **1451 passed, 0 failed, 0 skipped, total 1451** (15 m 41 s). Build: 0 warnings, 0 errors.
- `UatProbePipelineTests`: **53 passed** (2 + 2 git cases, 16 answer-shape cases, redirect and exception cases, no-token, 6 non-https addresses, 3 malformed ids, 2 skip-line cases, 17 single-defect negatives, baseline and LF tests). The explicit three-class run (`UatProbePipelineTests`, `PipelineYamlTests`, `RepoHygieneTests`) after the Task 3 code: **121 passed, 0 failed**.
- `git diff --stat 6a077df -- tests/Vdiff.Tests/Ci/PipelineYamlTests.cs tests/Vdiff.Tests/Safety/RepoHygieneTests.cs azure-pipelines.yml` is empty, checked before and after the Task 3 commit.
- Probe file: 0 carriage returns, ends with a line feed; `.gitattributes` has the one `pipelines/uat-probe-phase03.yml text eol=lf` line; `git ls-files --error-unmatch` exits 0.

## Measured: the depth-1 raw-parent-header check (deviation 2)

On a depth-1 clone (`CloneShallow`, depth 1) whose tip is a merge commit with parents (target tip, source):
`shallow repository: true`, `git log -1 --format=%P` shows `(none)`, the product's `rev-list --parents` view shows `(none)`, **the raw `parent` headers of the commit object still list both ids**, both parent objects are absent, and the second raw parent equals the source commit. The assumption behind deviation 2 holds, so the plan's stop condition did not fire. This is a local clone; what a real agent's default checkout does is exactly what the probe is for.

## Observation of the real web cmdlet (Task 2 scratch check)

Done on pwsh 7.7.0 (Windows) against a plain-http `HttpListener` on 127.0.0.1, in the session scratchpad, outside the repository, with the probe's argument set (`-Method Get -Headers ... -MaximumRedirection 0 -MaximumRetryCount 0 -TimeoutSec 30 -SkipHttpErrorCheck -ErrorAction Stop`):

1. The argument set binds, retry count 0 included.
2. On a 200: `StatusCode` is `System.Int32`; `Headers['Content-Type']` is `System.String[]` (`application/json; charset=utf-8`); the body property is `System.String`.
3. A 302 under `-MaximumRedirection 0 -SkipHttpErrorCheck -ErrorAction Stop` is **thrown**: `System.InvalidOperationException`, message "Operation is not valid due to the current state of the object.", FullyQualifiedErrorId `MaximumRedirectExceeded,Microsoft.PowerShell.Commands.InvokeWebRequestCommand`, `TargetObject` an `HttpRequestMessage`, and **no response on the exception**. The redirect is not followed (the listener saw one request). With `-OutVariable ov` added, `$ov[0]` is the 302 response (status 302, `Location` present), also in the thrown case; `-ErrorAction SilentlyContinue -ErrorVariable ev` returns it too.
4. A 401 is **returned** (not thrown), `StatusCode` 401, `Content-Type` `text/plain`.
5. `-OutVariable` also holds the answer on the success path when the call is assigned to `$null`.

The test fake follows these shapes: returned answers as in 2 and 4; for the refused redirect it writes the answer and then raises the same FullyQualifiedErrorId through the cmdlet error channel. In a scratch run the fake was exercised through the `-ErrorAction Stop -OutVariable` variant only (the one the probe uses), where it matched the real cmdlet: exception type `InvalidOperationException`, same error id, `$ov[0].StatusCode` 302. The other two real-cmdlet variants (`SilentlyContinue` with `-ErrorVariable`, and plain `Stop`) were not run against the fake. The caveat is that the hosted Ubuntu image's pwsh may be older than 7.7; the probe's body handling does not depend on the version, and a plainly returned 3xx has its own test.

## Deviations from the plan

### The planner's six deviations from the brief (reported as the plan asked)

1. URL mirrors the product, not the brief's literal: `SYSTEM_TEAMPROJECTID` (GUID) instead of `System.TeamProject`, lowercase `pullrequests`, exactly as `AdoPullRequestClient.GetPullRequest` builds it. A non-https collection address gets no request (mirrors PrContext, T-03-25).
2. A shallow tip reports no parents to git, so with a default depth of 1 `git log -1 --format=%P` likely prints nothing. The git step therefore also prints the raw `parent` header ids of the merge commit object and the product's own `rev-list --parents -n 1` view; "second parent equals source" is computed from the raw headers. Measured above.
3. Extra booleans beyond the brief so "isDraft absent" can be told apart from "this was not the PR body": media type is `application/json`, `pullRequestId` matches; also merge-commit presence, git and pwsh versions. None is body content.
4. No explicit `checkout` step: the implicit default checkout is what the owner's pipeline gets, and an explicit step invites `fetchDepth` drift.
5. Each step ends with an explicit `exit 0`, because several git calls are expected to fail and an Azure Pipelines pwsh step otherwise ends with the last native exit code.
6. Ref listing stays `refs/remotes/origin` as settled; the UAT row's `git branch -r` would also show the pull merge ref. Not widened.

### Auto-fixed or own deviations

**7. [Rule 1 - Bug in the plan's premise] The status of a refused redirect is read from an output variable, not from the exception.**
- Found during: Task 2 scratch observation of the real cmdlet.
- Issue: the plan expected a thrown error "that carries the response". The real cmdlet raises the refused 302 as `InvalidOperationException` with no response attached, so a catch block reading the exception's response could never print `probe: HTTP status: 302`.
- Fix: the call passes `-OutVariable ov`; the response is taken from `$ov` after the try/catch, so a returned and a thrown answer both print their numeric status. The catch records only the exception type name. I did not add a fallback that reads a response from the exception: it would be dead code for the measured shape, and I could not test it. One scratch attempt to throw an `HttpResponseException` carrying a response from a script printed a `RuntimeException` with no `Response` property, which is also what a failed constructor call looks like, so I left the fallback out untested rather than claim it is impossible. `-OutVariable` is one extra common parameter; the plan's argument set is otherwise intact.
- Files: `pipelines/uat-probe-phase03.yml`, `tests/Vdiff.Tests/Ci/UatProbePipelineTests.cs`. Commit: `c585d74`.

**8. [Rule 2 - robustness] Extra fixed lines and guards the plan did not list.** `probe: step error: <exception type>` (a top-level catch in each step, so an unexpected script error still exits 0, T-l5h-05); `(git call failed)` markers for the `%P` and `rev-list` lines; `probe: done` also after the early no-request exits of the draft step; a pull-request-id/GUID validation line (`a pull-request variable is missing or malformed; no request sent`), with tests for it; a depth cap (`MaxDepth` 32) and an object-root check on the parsed body (`probe: body is JSON: no`), mirroring the product. No body content is printed on any of these paths.

**9. [Process] TDD ordering and commit shape.** Tasks are `tdd="true"` but the plan's done criteria say one commit per task, so there is no separate RED commit. Task 1: tests written first and run red (the probe file was missing), then green. Task 2: the step was written before its tests, which passed on the first run, so no red state was observed for it; the cases are strict (exact call line, exact probe lines, canary and token absence), and the redirect case only passes because of deviation 7. Task 3: the static rules have a single-defect negative each, which is the both-directions proof; the `remote` rule has none by design (RepoHygieneTests already covers `RemoteAccessProblems` in both directions, and a remote-verb sample would trip the hygiene scan of this very file).

**10. [Tracer gate]** The Task 1 tracer's build and its two git cases passed immediately before the Task 1 commit, and Task 2 then expanded. The other two `<verify>` items (`git ls-files --error-unmatch` and the `.gitattributes` count) were run only after Task 3, and both passed. The gate was therefore satisfied on the tests, but the full `<verify>` list was not re-run at the tracer boundary.

**11. [Wording]** The target-name guard prints `clean: no target names in diff (--cached)`, not the bare word `clean`; read as clean.

The fix-attempt limit was never reached.

## Check against the Azure launch shape

The tests run each step with `pwsh -File`. Azure's pwsh step, as far as I know, dot-sources the generated file through `-Command` with an `$ErrorActionPreference = 'stop'` line prepended; I could not verify that from here. As a proxy, in the scratchpad I ran the extracted `git_facts` text both ways, with `BUILD_SOURCESDIRECTORY` set to this worktree and `BUILD_SOURCEVERSION` set to HEAD: once as `-File`, once as `pwsh -NoLogo -NoProfile -NonInteractive -Command ". '<file>'"` with that preamble. Output was identical line for line and both exited 0, so `$script:GitExit` and the final `exit 0` behave the same under dot-sourcing. This was not done for `draft_facts`, which uses the same pattern but no `$script:` state.

## Handback for the owner

1. Copy `pipelines/uat-probe-phase03.yml` (one file, no other dependency) into the Azure Repos repository whose pull requests you want to probe.
2. Create a pipeline from the existing YAML file and leave its checkout and Shallow fetch settings as they are.
3. Azure Repos ignores the YAML `pr:` key: add a Build validation branch policy on the target branch for this pipeline, set to **Optional**.
4. Open one draft PR and one ordinary PR (queue the draft PR's build from the PR's policy panel if it does not start on its own).
5. Send back the `probe:` lines of both steps for both runs, plus whether the pipeline was new or existing and whether its Shallow fetch setting was changed. Commit ids and ref names stay private; record in `03-UAT.md` only yes/no, true/false, JSON kinds and HTTP status codes (D15).
6. Afterwards delete the file, its `.gitattributes` line and `UatProbePipelineTests.cs`, and remove the pipeline and the policy in Azure DevOps.

UAT rows 6, 8 and 9 in `.planning/phases/03-git-layer/03-UAT.md` stay `blocked` until those logs come back. Tests 7 and 10 are out of scope (Phase 9).

## Known Stubs

None.

## Threat Flags

None beyond the plan's threat model. The probe's one network call, the single token mapping and the no-body-output rule are each enforced by a static rule with a negative test (T-l5h-01 to T-l5h-07).

## Self-Check: PASSED

- `pipelines/uat-probe-phase03.yml`: FOUND (15,445 bytes, 0 carriage returns, ends with a line feed)
- `tests/Vdiff.Tests/Ci/UatProbePipelineTests.cs`: FOUND
- `.gitattributes` line: FOUND (count 1)
- Commits `0c344a1`, `c585d74`, `6e8ece5`: FOUND on HEAD (`git rev-list --count c355efd..HEAD` is 3)
- Working tree clean after the Task 3 commit apart from this uncommitted SUMMARY.
