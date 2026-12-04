---
artifact_contract: "ce-handoff/v1"
created_at: "2026-12-04T11:15:00Z"
title: "Phase 03 UAT probe results recorded (6, 8 pass; 9 gap for Phase 9); shutdown handoff"
summary: "Tests 6, 8 and 9 are recorded in 03-UAT.md (commit 2dbc046). Test 9 is gap G-03-9, tagged for Phase 9: the vdiff job needs a fetchDepth 0 checkout. Two follow-ups wait on the owner: a ROADMAP note for Phase 9 and a quick task removing the probe files."
keywords: ["phase-03", "uat", "ado-probe", "fetchDepth", "G-03-9", "shutdown"]
tags: ["03-UAT", "G-03-9", "D-17", "D-22", "uat-probe-phase03.yml", "261202-l5h"]
cwd: "C:/projects/personal/visualise-diffs"
resume_focus: "Ask the owner for the go-ahead on the two follow-ups below"
repository: "visualise-diffs"
branch: "ccr-c12d6a45-a0eke4"
head: "2dbc046 (before this handoff's commit)"
---

## Re-anchor first

`cd C:\projects\personal\visualise-diffs` (standalone personal repo).

| Repo | Branch | HEAD | Dirty | Upstream |
|---|---|---|---|---|
| `C:\projects\personal\visualise-diffs` | `ccr-c12d6a45-a0eke4` | `2dbc046` | none | 122 ahead, not pushed. The owner pushes this repo personally (CAPeddle). |
| `C:\projects\shared-copilot` (private) | `main` | level with origin | one untracked folder from another session, not mine | nothing of mine unpushed |

Run `check-public-diff.sh --cached` before every commit here. Never commit target names,
identifiers or target-measured figures (D15).

## Volatile state

- No background work, no subagents.
- `/gsd-verify-work 03` ran (owner invoked it "from test 6") and finished with status `partial`:
  10 passed, 4 issues (11-13 resolved gaps, 9 open), 2 blocked (7 and 10, waiting for the Phase 9
  trial). I skipped the diagnose and Phase 3 gap-planning sub-flow for test 9 on purpose: the probe
  is the diagnosis and the fix is a pipeline setting owned by Phase 9 (`target_phase: 9` on G-03-9).
- The owner asked earlier whether a visual existed for the probe PR. Answer given: no, the probe only
  printed text lines; vdiff did not run. I offered a local Phase 1 tracer run; no reply.

## Waiting on the owner (verbatim from my last report)

1. "Make sure Phase 9 planning sees this. ... I'd add a line to Phase 9 in `.planning/ROADMAP.md`
   saying the vdiff job checks out with `fetchDepth: 0`, pointing at G-03-9."
2. "Remove the probe files with a `/gsd-quick`: `pipelines/uat-probe-phase03.yml`, its
   `.gitattributes` line and `tests/Vdiff.Tests/Ci/UatProbePipelineTests.cs`."

## Resume point

Ask for the go-ahead on 1 and 2; do nothing until the owner answers.

## Authoritative references

- `.planning/phases/03-git-layer/03-UAT.md`: tests 6, 8, 9 and gap G-03-9.
- Private probe record: the 2026-12 probe file in shared-copilot `docs/investigations/visualise-diffs/`,
  which holds the verbatim probe lines.

## Earlier handoffs

- `docs/handoffs/2026-12-04-1140-phase-03-probe-complete-record-uat.md`: superseded; its step 1 is done,
  steps 2 and 3 are the two items above.
