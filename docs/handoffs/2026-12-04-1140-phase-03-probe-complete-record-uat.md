---
artifact_contract: "ce-handoff/v1"
created_at: "2026-12-04T10:40:00Z"
title: "Phase 03 UAT probe complete (3 runs, cleaned up); next: record tests 6, 8, 9"
summary: "All three probe runs are reported and the Azure DevOps setup has been removed. Tests 6 and 8 pass. Test 9 fails on a depth-1 checkout and holds with fetchDepth 0, so Phase 9 needs a full-history checkout in the vdiff job."
keywords: ["phase-03", "uat", "ado-probe", "fetchDepth", "D-17", "D-22", "verify-work"]
tags: ["03-UAT", "D-17", "D-22", "uat-probe-phase03.yml", "261202-l5h"]
cwd: "C:/projects/personal/visualise-diffs"
resume_focus: "With the owner's go-ahead, /gsd-verify-work 03 from test 6: record 6 and 8 as pass, 9 as an issue with the fetchDepth finding"
repository: "visualise-diffs"
branch: "ccr-c12d6a45-a0eke4"
head: "d104ead (before this handoff's commit)"
---

## Re-anchor first

`cd C:\projects\personal\visualise-diffs`. The branch is `ccr-c12d6a45-a0eke4` at `d104ead`, the
tree is clean, and nothing is pushed; the owner pushes this repo personally. The private
details (organisation, PR, builds, verbatim lines) are in shared-copilot. The reviews session
keeps a record there, and the companion handoff is
`C:\projects\shared-copilot\docs\handoffs\2026-12-04-visualise-diffs-phase-03-probe-results-run3-pending.md`.
None of it may be committed here (D15). Run `check-public-diff.sh --cached` before every commit.

## Results (my verdict, from the reviews session's verbatim lines)

| Test | Finding | Verdict |
|---|---|---|
| 6 | `isDraft` present in every run (draft and published). The D-22 absent-key rule was never exercised. A non-boolean value never appeared. | pass |
| 8 | HTTP 200 with the job token. `isDraft` is a JSON boolean: true while a draft, false once published. | pass |
| 9 | The existing pipeline's checkout is depth 1 (shallow: true). It shows no parents to `git log`/`rev-list`, the parent objects are absent, and there is no `origin/<target>`, so vdiff would exit 1 with the no-target-tip message. The raw parent order still matches D-17. With `checkout: self, fetchDepth: 0`: shallow false, both parents present, product view shows two parents with the source commit second, `origin/<target>` exists, and the checkout took about 23 s. | issue: Phase 9's job must check out with fetchDepth 0 (or fetch the target explicitly) |

The Azure DevOps cleanup is done: the PR is abandoned and the throwaway branch deleted, and no
definition or policy was touched. The reviews session confirmed this, and I have closed the thread
with it.

## Resume point

The owner must give the go-ahead (asked in this session's last report). Then:
1. Run `/gsd-verify-work 03`, resume at test 6, and record the table above as public-safe text.
   Test 9 becomes a gap whose fix lands in Phase 9. Tests 7 and 10 stay blocked until Phase 9.
2. Make the checkout requirement visible to Phase 9 planning.
3. Run a `/gsd-quick` that removes `pipelines/uat-probe-phase03.yml`, its `.gitattributes` line and
   `tests/Vdiff.Tests/Ci/UatProbePipelineTests.cs`.

## Earlier handoffs

- `docs/handoffs/2026-12-04-1131-phase-03-probe-run3-in-flight.md`: superseded, because run 3 is
  done.
- `docs/handoffs/2026-12-04-0840-phase-03-uat-probe-awaiting-owner.md`: superseded.
