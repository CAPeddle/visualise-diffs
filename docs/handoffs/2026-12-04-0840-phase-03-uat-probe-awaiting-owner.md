---
artifact_contract: "ce-handoff/v1"
created_at: "2026-12-04T07:40:51Z"
title: "Phase 03 UAT: probe pipeline built, agent guide written, waiting on the owner's ADO choice"
summary: "Quick task 261202-l5h is complete. A guide for running the probe on throwaway ADO branches lives in the private shared-copilot clone. UAT tests 6, 8 and 9 wait on the owner naming an ADO repository and approving the writes."
keywords: ["phase-03", "uat", "ado-probe", "261202-l5h", "verify-work", "compact-safe"]
tags: ["261202-l5h", "03-UAT", "D-17", "D-22", "uat-probe-phase03.yml"]
cwd: "C:/projects/personal/visualise-diffs"
resume_focus: "Ask the owner which ADO organisation/project/repository to probe and whether to proceed; otherwise wait for probe: lines, then /gsd-verify-work 03 from test 6"
repository: "visualise-diffs"
branch: "ccr-c12d6a45-a0eke4"
head: "391d8e9 (before this handoff's commit)"
---

## Re-anchor first

`cd C:\projects\personal\visualise-diffs` (standalone personal repo; no workspace root).

| Repo | Branch | HEAD | Dirty | Upstream |
|---|---|---|---|---|
| `C:\projects\personal\visualise-diffs` | `ccr-c12d6a45-a0eke4` | `391d8e9` | none | 118 commits ahead, 0 behind. The owner pushes this repo personally; do not push. |
| `C:\projects\shared-copilot` (private) | `main` | `e3bec80` | one untracked folder, another session's, not mine | 2 ahead, 2 behind origin. Push deferred: not a fast-forward, and rebasing over other sessions' work is not mine to do. |

Standing rule: run
`C:\projects\shared-copilot\docs\investigations\visualise-diffs\scripts\check-public-diff.sh --cached`
before every commit in this public repo.

## Volatile state

- **No background work.** No subagents, monitors or workflows are running.
- **No skill workflow in progress.** `/gsd-quick` 261202-l5h finished. `/gsd-verify-work 03` is
  paused: `03-UAT.md` has status `partial`, with 8 passed, 3 issues resolved, and tests 6-10
  `blocked`.
- **Session handle.** Cross-session handles change at every restart (`-c5`, `-69` and `-6a` so far).
  The agent guide was changed in `c9adac0` and `e3bec80` to find this session through
  `ListAgents` by the name prefix `visualise-diffs-` instead of a fixed name.
- **Shutdown sweeps.** Peers sent shutdown requests on 2026-12-02 and 2026-12-03, and I replied to
  both. The owner released all sessions on 2026-12-04, relayed by an orchestrator session, with the
  instruction "release all sessions, they should /compact-safe in order to continue with work".
  The orchestrator noted that this approves nothing that was waiting on the owner.
- **Owner decisions this thread:**
  - The aim is to run vdiff in their own ADO pipelines. A separate organisation is not wanted.
  - They chose "Option 2: probe job".
  - They answered "Run as planned" to the plan size.
  - They asked for an agent guide for a throwaway branch pipeline that includes this session's id.

## Waiting on the owner (verbatim from the last report)

"Which Azure DevOps organisation, project and repository to run the Phase 03 probe in. Also the
go-ahead for the Azure DevOps changes listed in
`C:\projects\shared-copilot\docs\handoffs\visualise-diffs-phase-03-probe-agent-guide.md`."

## Resume point

There is no work to do until the owner acts. The choices are:

1. The owner names the repository and approves. Another session, or this one, follows the guide.
   Then record the `probe:` lines: `/gsd-verify-work 03` and resume at test 6. Record 6, 8 and 9
   using only yes/no, true/false, JSON kinds and HTTP status codes (D15). Tests 7 and 10 wait for
   Phase 9.
2. After recording: a `/gsd-quick` that removes `pipelines/uat-probe-phase03.yml`, its
   `.gitattributes` line and `tests/Vdiff.Tests/Ci/UatProbePipelineTests.cs`. The ADO pipeline,
   policy, PRs and branches are deleted by whoever ran the probe.

## Authoritative references

- `.planning/phases/03-git-layer/03-UAT.md`: tests 6-10 and the summary counts.
- `.planning/quick/261202-l5h-ado-probe-pipeline-for-phase-03-uat-test/261202-l5h-SUMMARY.md`:
  the 11 deviations. Deviation 7 is the pwsh 7.7 redirect behaviour; the version on the hosted
  image is unverified.
- `pipelines/uat-probe-phase03.yml`, SHA-256
  `70bcc9f1ecc3fac648b6bd786ee37d30571af0b715874f3f704a0ca16ecb133a`.
- `.planning/ROADMAP.md` backlog 999.2 and 999.3: the deferred UAT follow-ups for tests 4 and 13.
- Agent guide (private): `C:\projects\shared-copilot\docs\handoffs\visualise-diffs-phase-03-probe-agent-guide.md`.
  Its `az` flags were checked against `--help` but never run.

## Earlier handoffs of this thread

- `docs/handoffs/2026-12-01-phase-03-uat-test-16-pending.md`: superseded. Test 16 passed and the
  session completed.
- shared-copilot `docs/handoffs/visualise-diffs-phase-03-uat-probe-quick-task.md`: superseded. It
  says the quick task is still being planned.
- shared-copilot `docs/handoffs/visualise-diffs-2026-12-03-shutdown-probe-pending.md`: still
  holds, except that it names the handle `visualise-diffs-69`, which is stale.
