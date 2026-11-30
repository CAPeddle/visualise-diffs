---
artifact_contract: "ce-handoff/v1"
created_at: "2026-11-30T00:00:00Z"
title: "Phase 03 UAT in progress (verify-work), paused at test 4 for shutdown"
summary: "/gsd-verify-work 03 paused: coverage gate cleared, Fable 5.2 evaluated 13 tests, 4 recorded pass, 5 blocked, test 4 decision awaiting owner"
keywords: ["phase-03", "uat", "verify-work", "fable", "api-coverage", "git-layer"]
cwd: "C:/projects/personal/visualise-diffs"
resume_focus: "Continue /gsd-verify-work 03 from test 4 (owner decision pending), then 11, 12, 13, then decide on the 5 blocked rows"
repository: "visualise-diffs"
branch: "ccr-c12d6a45-a0eke4"
head: "06f2c04"
---

# Phase 03 UAT — paused at test 4

## Objective (user's)

Run `/gsd-verify-work 03`. The user asked for Fable 5.2 to evaluate the 13 UAT items, mark the
clearly passed ones and surface the rest. The user explicitly warned that earlier cycles looped
because the Fable evaluation was not applied correctly. Avoid that.

## Done (all committed)

- `7c700f6` — `.planning/phases/03-git-layer/03-COVERAGE.md`. The `api-coverage.verify-pre` gate
  blocked UAT (ADO REST GET in 03-09). The user chose option 1, so I wrote the matrix: 1
  INTEGRATE (PR Get by id) and 10 OPT-OUT, each with a reason. Re-run of the gate: `block: false`.
- `2c46d9d` — Fable 5.2 verdicts applied to `.planning/phases/03-git-layer/03-UAT.md` in the
  format Phase 02 used (`result: pass` plus an `evidence:` line):
  - tests 2, 3, 5: pass
  - tests 6, 7, 8, 9, 10: `blocked`, `blocked_by: third-party` (they need a real ADO org, a
    connected run or a full-size target)
- `06f2c04` — test 1 owner-accepted. The user chose option (a): accept the hard-kill and
  failed-delete residuals, rely on `Agent.TempDirectory` cleanup, D-06 stands. The details are in
  the test's `note:`.
- I checked `phase uat-passed 03 --uat-only` after the Fable write. It counts 2, 3 and 5 as
  `passing: true`, so the recorded format is accepted by the predicate.

## Waiting on the user

**Test 4** was presented and has no answer yet. It covers the sidecar `parse-timeout` /
`parse-error` entries staying one-sided (`ModelBuilder.cs:34-39`, disclosed at
`03-07-SUMMARY.md:176`). The options are:

- (a) accept it until a later phase (4 or 5) with a tracked reference. Fable recommends this.
- (b) extend the exclusion now.

**Then 11, 12 and 13** are owner decisions on code-review warnings. Fable verified all five
warnings are still open against HEAD; no src or tests commit has landed since `0640ec9`. Fable
recommends:

- test 11 (WR-03, absent merge commit should use the origin fallback): yes, fix it and record the
  loss of base pinning in D-17
- test 12 (WR-01, reused `--out`): option (a), each mode deletes the other mode's files, plus two
  tests
- test 13: fix WR-01, WR-03, WR-04 and WR-05 in a gap-closure plan, defer WR-02

Fable's full per-test report exists only in this session's transcript. The evidence for 1, 2, 3, 5
and 6–10 has already been copied into the UAT rows. For 11–13 the facts are in
`03-REVIEW.md` / `03-REVIEW-DISPOSITION.md`. File:line pointers from Fable:

- `ComparisonResolver.cs:47`
- `OutputWriter.cs:76-99`
- `PrContext.cs:105-108,229`
- `BoundedProcess.cs:39`
- `TreeExporter.cs:521-547`

**Loop risk (my analysis, already told to the user):** the five blocked rows keep
`uat-passed` false, so the phase stays `human_needed` and the next run comes back to them. Phase 02
dealt with this by owner-accepting the connected-run item as `pass` with a `note:` (see
`02-UAT.md` test 1). Ask the user at the end of the session: accept them that way, or leave them
blocked until a connected run.

## Next steps once the decisions are in

1. Record tests 4, 11, 12 and 13. Owner "fix" decisions become `result: issue` plus Gaps entries
   with `gap_id: G-03-N`.
2. Run `gsd_run query uat.complete-session` on the UAT file. If issues exist, the workflow goes on
   to diagnose → `gsd-planner --gaps` → `gsd-plan-checker`.
3. Do not re-run the phase verifier (`verify-phase-goal`). It regenerates the UAT items, which is
   a likely cause of the earlier loops (Phase 01 has three "persist human verification items"
   commits).

## Machine-local state

None. Nothing that matters is left in the scratchpad.
