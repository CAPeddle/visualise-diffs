---
artifact_contract: "ce-handoff/v1"
created_at: "2026-12-04T10:31:23Z"
title: "Phase 03 UAT probe: runs 1-2 recorded off-repo, run 3 (full checkout) in flight in another session"
summary: "Tests 6 and 8 pass on a real Azure DevOps PR, and test 9 fails on a depth-1 checkout. The owner approved a third run with fetchDepth 0, which another session is running now. The private details are in a shared-copilot handoff."
keywords: ["phase-03", "uat", "ado-probe", "fetchDepth", "D-17", "D-22", "compact-safe"]
tags: ["03-UAT", "D-17", "D-22", "uat-probe-phase03.yml", "261202-l5h"]
cwd: "C:/projects/personal/visualise-diffs"
resume_focus: "Wait for the reviews session's run 3 probe: lines and its cleanup confirmation, then /gsd-verify-work 03 from test 6"
repository: "visualise-diffs"
branch: "ccr-c12d6a45-a0eke4"
head: "6fe4f5a (before this handoff's commit)"
---

## Re-anchor first

`cd C:\projects\personal\visualise-diffs` (standalone personal repo).

| Repo | Branch | HEAD | Dirty | Upstream |
|---|---|---|---|---|
| `C:\projects\personal\visualise-diffs` | `ccr-c12d6a45-a0eke4` | `6fe4f5a` | none | far ahead, not pushed; the owner pushes personally |
| `C:\projects\shared-copilot` (private) | `main` | `d227c34` | one untracked folder belonging to another session | level with origin |

**The private details are here, not in this public repo:**
`C:\projects\shared-copilot\docs\handoffs\2026-12-04-visualise-diffs-phase-03-probe-results-run3-pending.md`.
It holds the organisation, repository, PR, build ids, verbatim probe lines and the exact run 3
change. Read it first. Nothing from it may be committed here (D15). Run
`check-public-diff.sh --cached` before every commit.

## Volatile state

- **Run 3 is in flight in another session.** That is the reviews session, whose name starts with
  `reviews-`; find it with `ListAgents`, because names change on restart.
  - The owner said "Yes, one more run" to me, then told me: "i have told review session to proceed".
  - A live check at 10:31Z showed the PR source moved to a new commit and two policy builds queued.
  - Run 3 adds `- checkout: self` / `fetchDepth: 0` and raises the timeout from 5 to 20 minutes.
  - The reviews session will report the probe lines, the checkout duration and any timeout. It
    abandons the PR and deletes the throwaway branch only after I confirm.
- **No background work in this session.** The result arrives as a cross-session message.
- **Verdict so far (mine), from runs 1 and 2:**
  - Test 6: pass. The `isDraft` key is always present, so the absent-key rule (D-22) was never
    exercised.
  - Test 8: pass. HTTP 200 with the job token; `isDraft` is a boolean, true while the PR was a
    draft and false once published.
  - Test 9: fails as the test is worded.
    - The raw parent order matches D-17.
    - But a depth-1 checkout shows no parents to `git log`/`rev-list`, and no
      `origin/<target>`, so vdiff would exit 1 with the no-target-tip message.
    - Phase 9's job needs a deeper checkout or an explicit target fetch.
  - The output "JSON kind True/False" is by design: those are JsonValueKind names.
- **Skill state:** `/gsd-verify-work 03` is paused at status `partial`, with tests 6-10 blocked.
  Nothing is recorded yet.

## Resume point

When run 3 reports back:
1. Check whether full history shows both parents and `origin/<target>`. If it does not, the
   Phase 9 fix is an explicit `git fetch` of the target branch.
2. Reply to the reviews session: either "sufficient, clean up", or ask for more.
3. Run `/gsd-verify-work 03` and resume at test 6.
   - Record 6 and 8 as pass.
   - Record 9 as an issue (gap) with the shallow-checkout finding and run 3's outcome.
   - Use only yes/no, true/false, JSON kinds and HTTP status codes.
   - Tests 7 and 10 stay blocked until Phase 9.
4. Make sure Phase 9 planning sees the checkout requirement, through the gap or a ROADMAP note.
5. Run a `/gsd-quick` that removes `pipelines/uat-probe-phase03.yml`, its `.gitattributes` line
   and `tests/Vdiff.Tests/Ci/UatProbePipelineTests.cs`.

## Authoritative references

- `.planning/phases/03-git-layer/03-UAT.md`: the wording of tests 6-10.
- `.planning/quick/261202-l5h-ado-probe-pipeline-for-phase-03-uat-test/261202-l5h-SUMMARY.md`.
- The private agent guide:
  `C:\projects\shared-copilot\docs\handoffs\visualise-diffs-phase-03-probe-agent-guide.md`.

## Earlier handoffs of this thread

- `docs/handoffs/2026-12-04-0840-phase-03-uat-probe-awaiting-owner.md`: superseded. The owner's
  choice of repository and approval now exist.
- shared-copilot `2026-12-04-visualise-diffs-phase-03-probe-results-run3-pending.md`: still holds.
  It is the private companion to this one. The only thing it lacks is that the owner has since
  told the reviews session to proceed.
