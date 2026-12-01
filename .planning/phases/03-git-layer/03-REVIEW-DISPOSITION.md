---
phase: 03
review: 03-REVIEW.md
titles: json
findings:
  - id: WR-02
    severity: warning
    disposition: deferred
    title: "`WriteFile` turns any I/O error (disk full, sharing violation) into a quiet `path-invalid-on-os` skip"
  - id: IN-03
    severity: info
    disposition: open
    title: "`BoundedProcess.Run` inherits the full environment, including the token, when `env` is omitted"
  - id: IN-04
    severity: info
    disposition: open
    title: "`Normalize(FormC)` and `CanNormalise` are dead generality (necessity)"
  - id: IN-05
    severity: info
    disposition: open
    title: "The hunk pass reads whole binary files with `--text`, so a large binary change fails the run"
  - id: IN-06
    severity: info
    disposition: open
    title: "Exported target source is created with default permissions"
  - id: IN-07
    severity: info
    disposition: open
    title: "A magic number is repeated in a user-visible line, and `CliApp.Run` is very long"
  - id: IN-08
    severity: info
    disposition: open
    title: "A reused `--out` still holds stale results after a failed run, and a skip now deletes any operator file with a run-output name"
  - id: IN-09
    severity: info
    disposition: open
    title: "The \"no bare git\" guard is a source-text regex and is easy to bypass"
  - id: IN-10
    severity: info
    disposition: open
    title: "The new WR-06 tests pin git's exit code (128) and the `fatal:` wording of the installed git"
  - id: WR-06
    severity: warning
    disposition: fixed
    title: "`TryResolveCommit` maps every non-zero git exit to \"no such commit\", so a git failure silently switches the merge-commit path to the `origin/<target>` fallback"
  - id: IN-01
    severity: info
    disposition: open
  - id: IN-02
    severity: info
    disposition: open
open: 10
total: 12
recorded: 2026-12-01T11:39:54.755Z
---

# Phase 03: Code Review Disposition

| Finding | Severity | Disposition | Source |
|---------|----------|-------------|--------|
| WR-02 | warning | deferred | `WriteFile` turns any I/O error (disk full, sharing violation) into a quiet `path-invalid-on-os` skip. Owner 2026-11-30 (03-UAT.md test 13): matches 03-05 truth 2 as written; see 03-UAT.md Deferred Follow-Ups (test 13), let disk-full fail the run in a later hardening pass. |
| IN-03 | info | open | - |
| IN-04 | info | open | - |
| IN-05 | info | open | - |
| IN-06 | info | open | - |
| IN-07 | info | open | - |
| IN-08 | info | open | - |
| IN-09 | info | open | - |
| IN-10 | info | open | - |
| WR-06 | warning | fixed | fixed by 03-14: only rev-parse exit 1 counts as an absent commit; any other exit fails the run with git's message (T-03-30 closed) (not in the current review) |
| IN-01 | info | open | Invisible characters are typed literally into the source of the `.git` alias check (not in the current review) |
| IN-02 | info | open | The Windows reserved-name list is incomplete (not in the current review) |
| WR-01 | warning | fixed by 03-11 | A reused `--out` leaves stale `skip.json` or stale run outputs beside the new result. Owner 2026-11-30 (03-UAT.md test 12, gap G-03-12): each mode owns the directory. |
| WR-03 | warning | fixed by 03-10 | A merge commit that is missing from the clone aborts the run instead of using the documented `origin/<target>` fallback. Owner 2026-11-30 (03-UAT.md test 11, gap G-03-11): an absent merge commit falls back to origin/<target>; D-17 amended. |
| WR-04 | warning | fixed by 03-12 | Target-branch validation rejects legal branch names, and a rejection is fatal even when the name is never used. Owner 2026-11-30 (03-UAT.md test 13, gap G-03-13): git's branch-name rules, one validator. |
| WR-05 | warning | fixed by 03-13 | On Windows, `git` is started by bare name, so `CreateProcess` probes the current directory before `PATH`. Owner 2026-11-30 (03-UAT.md test 13, gap G-03-13): git started by an absolute path from PATH. |

Dispositions: `open` (recorded, not yet triaged), `fixed`, `skipped`, `deferred`.
Set `deferred` by hand and put the reason in the Source cell; both are preserved. A `|` in the reason is kept as prose and escaped on the next run.
Re-running the gate keeps every row it can. A row the current review no longer reports is kept and its Source cell flagged, so a finding does not leave this record silently. ONE exception: when a finding id is REUSED by a different finding, the earlier decision cannot keep a row — the id is taken — and it is dropped. A RECORDED decision (anything but `open`) is named on the console when that happens; a row still at `open` is replaced silently, because `open` records no decision to lose.
