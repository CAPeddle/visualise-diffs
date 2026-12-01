---
phase: 03-git-layer
review: 03-REVIEW.md
created: 2026-11-29
counts: {critical: 0, warning: 5, info: 7}
---

# Phase 3 code review disposition

One row per finding in 03-REVIEW.md. Default disposition is `open` until the owner triages it.

Owner triage of the five warnings: 2026-11-30, 03-UAT.md tests 11 to 13; the info findings are not yet triaged.

| Finding | Severity | Disposition | Note |
|---------|----------|-------------|------|
| WR-01 | warning | fixed by 03-11 | A reused `--out` leaves stale `skip.json` or stale run outputs beside the new result. Owner 2026-11-30 (03-UAT.md test 12, gap G-03-12): each mode owns the directory. |
| WR-02 | warning | deferred | `WriteFile` turns any I/O error (disk full, sharing violation) into a quiet `path-invalid-on-os` skip. Owner 2026-11-30 (03-UAT.md test 13): matches 03-05 truth 2 as written; see 03-UAT.md Deferred Follow-Ups (test 13), let disk-full fail the run in a later hardening pass. |
| WR-03 | warning | fixed by 03-10 | A merge commit that is missing from the clone aborts the run instead of using the documented `origin/<target>` fallback. Owner 2026-11-30 (03-UAT.md test 11, gap G-03-11): an absent merge commit falls back to origin/<target>; D-17 amended. |
| WR-04 | warning | fixed by 03-12 | Target-branch validation rejects legal branch names, and a rejection is fatal even when the name is never used. Owner 2026-11-30 (03-UAT.md test 13, gap G-03-13): git's branch-name rules, one validator. |
| WR-05 | warning | fixed by 03-13 | On Windows, `git` is started by bare name, so `CreateProcess` probes the current directory before `PATH`. Owner 2026-11-30 (03-UAT.md test 13, gap G-03-13): git started by an absolute path from PATH. |
| IN-01 | info | open | Invisible characters are typed literally into the source of the `.git` alias check |
| IN-02 | info | open | The Windows reserved-name list is incomplete |
| IN-03 | info | open | `BoundedProcess.Run` inherits the full environment, including the token, when `env` is omitted |
| IN-04 | info | open | `Normalize(FormC)` and `CanNormalise` are dead generality (necessity) |
| IN-05 | info | open | The hunk pass reads whole binary files with `--text`, so a large binary change fails the run |
| IN-06 | info | open | Exported target source is created with default permissions |
| IN-07 | info | open | A magic number is repeated in a user-visible line, and `CliApp.Run` is very long |
