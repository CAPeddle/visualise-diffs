---
phase: quick-261207-ljp
plan: 01
type: execute
wave: 1
depends_on: []
files_modified:
  - .gitattributes
files_deleted:
  - pipelines/uat-probe-phase03.yml
  - tests/Vdiff.Tests/Ci/UatProbePipelineTests.cs
autonomous: true
requirements: [R-01, R-04]

estimate:
  tokens: 20000
  raw_tokens: 20000
  tasks: 2
  confidence: low

must_haves:
  truths:
    - "The repository no longer holds the Phase 03 ADO probe: the probe pipeline file, the `pipelines/` folder, its `.gitattributes` rule and its guard test class are all gone, in one local commit"
    - "For `.gitattributes`, `azure-pipelines.yml`, `pipelines`, `tests` and `src`, the committed tree equals the pre-probe commit c355efd byte for byte, so the removal is the exact inverse of quick task 261202-l5h and nothing else changed"
    - "`.gitattributes` keeps its other 13 lines unchanged and is uniform in line endings (13 LF, and either 0 or 13 CR in the working copy)"
    - "The remaining CI guards still pass: `PipelineYamlTests` plus `RepoHygieneTests` run 68 passed, 0 failed (121 with the probe class, minus its 53)"
    - "The full suite (`-c Release`, `Category!=MermaidCli`) passes with Passed 1398, Failed 0, Skipped 0, Total 1398 (1451 recorded at 6e8ece5 minus the 53 probe cases; no file under src or tests changed between 6e8ece5 and the planning HEAD)"
    - "Nothing is pushed; ROADMAP.md, STATE.md, `docs/handoffs/` and `03-UAT.md` are untouched; the target-name guard printed `clean` on the staged diff before the commit (D15)"
  artifacts:
    - path: .gitattributes
      provides: "LF rules for scripts, sources, lock files, fixtures, schemas and azure-pipelines.yml, without the probe line"
    - path: tests/Vdiff.Tests/Ci/PipelineYamlTests.cs
      provides: "Guard for azure-pipelines.yml; stays byte-for-byte unchanged"
  key_links:
    - from: tests/Vdiff.Tests/Ci/PipelineYamlTests.cs
      to: azure-pipelines.yml
      via: "Fixed-path read of the main pipeline file; unaffected by the probe removal"
    - from: .gitattributes
      to: azure-pipelines.yml
      via: "The `azure-pipelines.yml text eol=lf` rule (line 13) stays; only line 14 goes"
---

<objective>
Remove the Phase 03 ADO probe from the repository, on owner approval of 2026-12-07. Quick task 261202-l5h added it to answer Phase 03 UAT tests 6, 8 and 9 (D-17, D-22). Its results are already recorded in `.planning/phases/03-git-layer/03-UAT.md`, so the probe and its guard tests are no longer needed.

Three things go, and nothing else:
1. `pipelines/uat-probe-phase03.yml`, the only file in `pipelines/`, so the folder goes too.
2. Line 14 of `.gitattributes`, the probe's `text eol=lf` rule.
3. `tests/Vdiff.Tests/Ci/UatProbePipelineTests.cs`, the probe's own guard class (53 test cases).

Planning-time evidence (HEAD 0108f4c):
- `git diff --name-status c355efd 6e8ece5` lists exactly these three paths (M `.gitattributes`, A for the other two). The probe commits touched nothing else.
- `git diff --name-only 6e8ece5 HEAD` lists only `.planning/` and `docs/handoffs/` files, so the test tree at HEAD is the one that produced the recorded 1451.
- A search outside `.planning/` and `docs/handoffs/` finds references to the probe only inside the three items being removed. `PipelineYamlTests.cs` in the same folder guards `azure-pipelines.yml` and stays. No `.csproj`, `.props` or `.sln` names either file; the SDK test project picks up sources by glob. The types the probe class used (`RepoRoot`, `ProcessResult`, the `Vdiff.Tests.Support` helpers) are defined elsewhere and keep their other callers.
- The handoffs in `docs/handoffs/` that mention the probe are historical records and stay as written.

Out of scope:
- The ROADMAP change from the same owner request, which the orchestrator already committed in 0108f4c.
- STATE.md updates, which the quick workflow handles.
- Removing the probe pipeline and its Build validation policy in Azure DevOps. That is an owner step outside the repository (step 6 of the 261202-l5h SUMMARY handback).
- Pushing.

Purpose: leave no temporary CI file or orphaned guard in a public repository once its job is done.
Output: one local commit (two deletions and a one-line `.gitattributes` change), plus full-suite evidence that nothing else depended on the removed files.
</objective>

<execution_context>
@~/.claude/gsd-core/workflows/execute-plan.md
@~/.claude/gsd-core/templates/summary.md
</execution_context>

<context>
@.planning/STATE.md
@.claude/CLAUDE.md
@.planning/quick/261202-l5h-ado-probe-pipeline-for-phase-03-uat-test/261202-l5h-SUMMARY.md
@.gitattributes

Environment notes for the executor:
- Run every command from the checkout root. All paths in this plan are repo-relative.
- `core.autocrlf=true`. The working copy of `.gitattributes` is uniform CRLF (14 CR, 14 LF). Its index blob is LF. Git normalises on add, so a uniform CRLF or uniform LF working copy both stage the same LF blob. A mixed file is the failure to avoid.
- Use Edit for the `.gitattributes` change, not a patch script or sed.
- Public repository (D15). Before the commit, run `bash C:/projects/shared-copilot/docs/investigations/visualise-diffs/scripts/check-public-diff.sh --cached`. The script lives outside the repo and its absolute path is intended. It prints `clean: no target names in diff (--cached)`, so treat a line starting with `clean` as the pass signal. It checks only added lines, and this change adds none.
- The full suite takes 16 to 19 minutes, which is over the 10-minute foreground limit. Run it in the background (or dispatch it to a subagent, per the operator's build-and-verify mandate) and wait for the completion notification. Do not poll.
</context>

<tasks>

<task type="tracer">
  <name>Task 1: Remove the probe file, its .gitattributes rule and its guard class; prove the remaining guards still pass; commit</name>
  <files>pipelines/uat-probe-phase03.yml, .gitattributes, tests/Vdiff.Tests/Ci/UatProbePipelineTests.cs</files>
  <action>
1. Baseline, before any change. Run `dotnet build vdiff.sln -c Release`, then `dotnet test vdiff.sln -c Release --no-build --filter "FullyQualifiedName~UatProbePipelineTests|FullyQualifiedName~PipelineYamlTests|FullyQualifiedName~RepoHygieneTests"`. This is the 261202-l5h Task 3 verify command, reused verbatim. Expect Passed 121, Failed 0 (53 probe cases plus 68 in the two remaining classes). Record the figure for the SUMMARY. If it is not 121, stop and report the number. Do not adjust any later expectation.

2. Delete the two files with `git rm pipelines/uat-probe-phase03.yml tests/Vdiff.Tests/Ci/UatProbePipelineTests.cs`. Git removes the emptied `pipelines/` folder with it. If `pipelines/` still exists afterwards, list its contents. Remove it with rmdir if it is empty. If it is not empty, stop and report what is in it.

3. Use Edit on `.gitattributes` to delete line 14 (the `text eol=lf` rule for the probe pipeline file) and nothing else. Line 13 (`azure-pipelines.yml text eol=lf`) becomes the last line and keeps its line ending, so the file still ends with a newline. The comment block and the other twelve rules stay byte-identical. Then run `git add .gitattributes`.

4. Check the staged set before committing:
   - `git diff --cached --name-status` shows exactly three lines: D for the probe pipeline file, D for the probe test class, M for `.gitattributes`.
   - `git diff --cached --quiet c355efd -- .gitattributes azure-pipelines.yml pipelines tests src` exits 0. This shows the staged tree equals the pre-probe commit for those paths, including the `.gitattributes` blob byte for byte.
   - In the working copy of `.gitattributes`, the LF count is 13 and the CR count is 0 or 13. Measure both with `tr -cd` and `wc -c`.

5. Prove the build and the remaining guards. Run `dotnet build vdiff.sln -c Release`, which must exit 0. Then run the same three-class command as in step 1. It now matches only the two remaining classes, so expect Passed 68, Failed 0, Skipped 0, Total 68: 121 minus the 53 removed probe cases, with the remaining guards still green. Record the build's warning count for the SUMMARY; 6e8ece5 built with 0 warnings. If either count is off, stop and report. Do not edit other tests and do not restore the removed files.

6. Run the target-name guard (see context) on the staged diff. It must print a line starting with `clean`.

7. Commit only these three paths with an explicit pathspec, `git commit -F <message file> -- .gitattributes pipelines/uat-probe-phase03.yml tests/Vdiff.Tests/Ci/UatProbePipelineTests.cs`, never a bare commit. The subject is exactly `chore(quick-261207-ljp): remove the Phase 03 ADO probe pipeline and its guard tests`, because the verify gate finds the commit by that subject. The body says that quick task 261202-l5h added the probe for Phase 03 UAT tests 6, 8 and 9, that its results are recorded in `.planning/phases/03-git-layer/03-UAT.md`, and that this commit removes the probe file, its `.gitattributes` rule and its guard class, restoring those paths to c355efd. End with the commit attribution trailer your session requires. Do not push.
  </action>
  <verify>
    <automated>C=$(git log -1 --format=%H --fixed-strings --grep="chore(quick-261207-ljp): remove the Phase 03 ADO probe") && test -n "$C" && dotnet build vdiff.sln -c Release && dotnet test vdiff.sln -c Release --no-build --filter "FullyQualifiedName~UatProbePipelineTests|FullyQualifiedName~PipelineYamlTests|FullyQualifiedName~RepoHygieneTests" 2>&1 | grep -E "Passed! +- Failed: +0, Passed: +68, Skipped: +0, Total: +68" && test ! -e pipelines && test ! -e tests/Vdiff.Tests/Ci/UatProbePipelineTests.cs && git diff --quiet c355efd "$C" -- .gitattributes azure-pipelines.yml pipelines tests src && names=$(git diff --name-only "$C^" "$C") && test "$(printf '%s\n' "$names" | wc -l)" -eq 3 && ns=$(git diff --numstat "$C^" "$C" -- .gitattributes) && test "$ns" = "$(printf '0\t1\t.gitattributes')" && lf=$(tr -cd '\n' < .gitattributes | wc -c) && cr=$(tr -cd '\r' < .gitattributes | wc -c) && test "$lf" -eq 13 && { test "$cr" -eq 0 || test "$cr" -eq 13; }</automated>
  </verify>
  <acceptance_criteria>
The gates run against `$C`, the executor's own commit found by its subject, so a commit from another session cannot shift them. Baselines were measured at planning HEAD 0108f4c.
- Three-class filter run (probe class plus `PipelineYamlTests` plus `RepoHygieneTests`), Passed and Total: [HEAD=121 EXPECT==68]. After the change the filter matches only the two remaining classes. 68 is the 121 recorded by 261202-l5h minus its 53, with Failed 0.
- Paths under `pipelines/` on disk: [HEAD=1 EXPECT==0].
- Probe test class on disk: [HEAD=1 EXPECT==0].
- Paths differing between c355efd and the commit (.gitattributes, azure-pipelines.yml, pipelines, tests, src): [HEAD=3 EXPECT==0].
- Paths changed by the commit: [HEAD=0 EXPECT==3]. At planning time this commit does not exist.
- `.gitattributes` lines deleted by the commit: [HEAD=0 EXPECT==1], with 0 lines added.
- `.gitattributes` LF count in the working copy: [HEAD=14 EXPECT==13]. CR count must be 0 or 13 (HEAD 14).
  </acceptance_criteria>
  <done>
- One local, unpushed commit removes exactly the three items.
- The three-class filter's figures before (121) and after (68) the change are recorded.
- The target-name guard printed `clean` before the commit.
  </done>
</task>

<task type="auto">
  <name>Task 2: Run the full suite and confirm the pass count dropped by exactly the probe's cases</name>
  <files>(none modified; verification only)</files>
  <action>
1. Make sure the Release build is current with `dotnet build vdiff.sln -c Release`, which must exit 0, because the inherited full-suite command uses `--no-build`. The build is incremental after Task 1.

2. Fix the log path as `LOG="${SCRATCH:-$TEMP}/261207-ljp-full-suite.log"`, where `SCRATCH` is your session scratchpad. It sits outside the repository. Shell state does not persist between Bash calls, so define `LOG` the same way in every call that uses it, including the verify gate.

3. In one background Bash call (or via a subagent), run `rm -f "$LOG"` and then the full-suite command used for the recorded 1451, verbatim, with all of its output redirected into the log: `dotnet test vdiff.sln -c Release --no-build --filter "Category!=MermaidCli" > "$LOG" 2>&1`. Removing the log first means a stale log cannot satisfy the gate. Expect 16 to 19 minutes. Wait for the completion notification, and run the suite only once. The verify gate only reads this log.

4. Expect exactly Passed 1398, Failed 0, Skipped 0, Total 1398, on the summary line `Passed!  - Failed: 0, Passed: 1398, Skipped: 0, Total: 1398, Duration: ...`. That is 1451, the figure recorded at 6e8ece5 with this filter (no file under src or tests has changed since), minus the 53 probe cases.

5. If the figures differ:
   - Report both the expected and the actual Passed, Failed, Skipped and Total.
   - Name any failing tests, taken from the log's failed-test lines.
   - Stop.
   - Do not change the expectation, do not restore the removed files, and do not edit other tests. A failure that traces back to the removed files would mean something did depend on them, which the owner must decide on.
   - Plan 02-08 recorded a `TraceRunScriptTests` flake. If that class holds the only failures, rerun it alone once and report both results. Do not count the rerun as a pass of the full suite.

6. Record the four figures, the duration and the build warning count in the SUMMARY. This task changes no file and makes no commit.
  </action>
  <verify>
    <automated>LOG="${SCRATCH:-$TEMP}/261207-ljp-full-suite.log" && test -s "$LOG" && grep -E "Passed! +- Failed: +0, Passed: +1398, Skipped: +0, Total: +1398" "$LOG"</automated>
  </verify>
  <acceptance_criteria>
- Full-suite Passed and Total: [HEAD=1451 EXPECT==1398]. 1451 was recorded at 6e8ece5 on the same test tree. Failed and Skipped stay 0.
  </acceptance_criteria>
  <done>
- The SUMMARY records the figures, the duration and the warning count.
- The working tree is unchanged by this task (`git status --porcelain` shows no tracked-file change).
- Nothing is pushed.
  </done>
</task>

</tasks>

<threat_model>
## Trust Boundaries

| Boundary | Description |
|----------|-------------|
| local repo → public origin | Anything committed here can become public on a later push (D15). This task commits locally and does not push. |
| repo → owner's Azure DevOps org | The probe pipeline and its Build validation policy exist in the owner's organisation outside this repository. Removing the file here does not remove them. |

## STRIDE Threat Register

| Threat ID | Category | Component | Severity | Disposition | Mitigation Plan |
|-----------|----------|-----------|----------|-------------|-----------------|
| T-ljp-01 | Information disclosure | commit content (public repo, D15) | high | mitigate | Before the commit, the target-name guard `check-public-diff.sh --cached` must print `clean`. The change adds no lines; the commit body names only repo paths, quick-task ids and UAT test numbers. |
| T-ljp-02 | Tampering | remaining CI guards (`PipelineYamlTests`, `RepoHygieneTests`, `.gitattributes` LF rules) | medium | mitigate | The inverse gate (`git diff --quiet c355efd HEAD -- .gitattributes azure-pipelines.yml pipelines tests src`) shows that only the probe's own additions were removed. The two remaining guard classes still run 68 passed, and the full suite runs 1398 passed. |
| T-ljp-03 | Elevation of privilege | probe pipeline in the owner's ADO org (job token mapped into one step) | low | transfer | Removing the pipeline and the policy in Azure DevOps is the owner's step (261202-l5h SUMMARY handback, step 6) and is reported back, not done here. With the file gone from this repo, nobody can copy a fresh instance from it. |
| T-ljp-SC | Tampering | npm/pip/cargo installs | high | accept | This plan installs no package. No package-legitimacy checkpoint is needed. |
</threat_model>

<verification>
- Task 1 automated gate passes after the commit: build exit 0, the two remaining guard classes give 68, the probe items are absent, the tree equals c355efd for the five paths, the commit touches exactly three paths, `.gitattributes` loses exactly one line and stays uniform.
- Task 2 automated gate: the full suite gives Passed 1398, Failed 0, Skipped 0, Total 1398.
- `git show --name-status` on the executor's commit (found by its subject, as in the Task 1 gate) shows the three items only. `git status -sb` shows the branch ahead of its upstream, if it has one, and not pushed.
- ROADMAP.md, STATE.md, `docs/handoffs/` and `.planning/phases/03-git-layer/03-UAT.md` are unchanged by the executor's commit (follows from the three-path check).
</verification>

<success_criteria>
- The probe pipeline file, the `pipelines/` folder, the probe's `.gitattributes` line and `UatProbePipelineTests.cs` are gone in one local commit, whose tree for the affected paths equals pre-probe commit c355efd.
- Exact counts are recorded: 121 before for the three classes, 68 after for the two classes, 1398 for the full suite (1451 − 53).
- The target-name guard printed `clean`. Nothing is pushed.
</success_criteria>

<output>
Create `.planning/quick/261207-ljp-phase-03-uat-follow-ups-phase-9-checkout/261207-ljp-SUMMARY.md` when done
</output>
