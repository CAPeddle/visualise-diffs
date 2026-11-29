---
phase: 03-git-layer
review: 03-REVIEW.md
created: 2026-11-29
counts: {critical: 0, warning: 5, info: 7}
---

# Phase 3 code review disposition

One row per finding in 03-REVIEW.md. Default disposition is `open` until the owner triages it.

| Finding | Severity | Disposition | Note |
|---------|----------|-------------|------|
| WR-01 | warning | open | A reused `--out` leaves stale `skip.json` or stale run outputs beside the new result |
| WR-02 | warning | open | `WriteFile` turns any I/O error (disk full, sharing violation) into a quiet `path-invalid-on-os` skip |
| WR-03 | warning | open | A merge commit that is missing from the clone aborts the run instead of using the documented `origin/<target>` fallback |
| WR-04 | warning | open | Target-branch validation rejects legal branch names, and a rejection is fatal even when the name is never used |
| WR-05 | warning | open | On Windows, `git` is started by bare name, so `CreateProcess` probes the current directory before `PATH` |
| IN-01 | info | open | Invisible characters are typed literally into the source of the `.git` alias check |
| IN-02 | info | open | The Windows reserved-name list is incomplete |
| IN-03 | info | open | `BoundedProcess.Run` inherits the full environment, including the token, when `env` is omitted |
| IN-04 | info | open | `Normalize(FormC)` and `CanNormalise` are dead generality (necessity) |
| IN-05 | info | open | The hunk pass reads whole binary files with `--text`, so a large binary change fails the run |
| IN-06 | info | open | Exported target source is created with default permissions |
| IN-07 | info | open | A magic number is repeated in a user-visible line, and `CliApp.Run` is very long |
