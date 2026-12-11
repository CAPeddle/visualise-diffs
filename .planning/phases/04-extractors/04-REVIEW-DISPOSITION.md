---
phase: 04
review: 04-REVIEW.md
titles: json
findings:
  - id: CR-01
    severity: critical
    disposition: open
    title: "Unbounded loop and unchecked `int.Parse` on the `TargetFramework` of a hostile project"
  - id: CR-02
    severity: critical
    disposition: open
    title: "Recursive-descent condition parser overflows the stack on a long `!` or `(` run"
  - id: CR-03
    severity: critical
    disposition: open
    title: "Property expansion has no size cap, so a few dozen lines of doubling properties exhaust memory"
  - id: WR-01
    severity: warning
    disposition: open
    title: "A static constructor and a parameterless instance constructor read as a repeated member"
  - id: WR-02
    severity: warning
    disposition: open
    title: "A semantically resolved base id can name a type the model does not contain"
  - id: WR-03
    severity: warning
    disposition: open
    title: "Reference-pack downloads run outside the extraction budget"
  - id: WR-04
    severity: warning
    disposition: open
    title: "C++/CLI candidate paths are matched case-sensitively against project items"
  - id: IN-01
    severity: info
    disposition: open
    title: "The \"C++/CLI project item(s) could not be resolved\" note counts every Visual C++ project"
  - id: IN-02
    severity: info
    disposition: open
    title: "Default build-output and vendored segments match any directory with those names"
  - id: IN-03
    severity: info
    disposition: open
    title: "The unknown-key category depends on YamlDotNet's exception message text"
  - id: IN-04
    severity: info
    disposition: open
    title: "A digit separator makes the normaliser read the rest of the line as a character literal"
  - id: IN-05
    severity: info
    disposition: open
    title: "The test reference-pack cache copies the whole runtime directory on every test process start"
open: 12
total: 12
recorded: 2026-12-11T16:15:08.945Z
---

# Phase 04: Code Review Disposition

| Finding | Severity | Disposition | Source |
|---------|----------|-------------|--------|
| CR-01 | critical | open | - |
| CR-02 | critical | open | - |
| CR-03 | critical | open | - |
| WR-01 | warning | open | - |
| WR-02 | warning | open | - |
| WR-03 | warning | open | - |
| WR-04 | warning | open | - |
| IN-01 | info | open | - |
| IN-02 | info | open | - |
| IN-03 | info | open | - |
| IN-04 | info | open | - |
| IN-05 | info | open | - |

Dispositions: `open` (recorded, not yet triaged), `fixed`, `skipped`, `deferred`.
Set `deferred` by hand and put the reason in the Source cell; both are preserved. A `|` in the reason is kept as prose and escaped on the next run.
Re-running the gate keeps every row it can. A row the current review no longer reports is kept and its Source cell flagged, so a finding does not leave this record silently. ONE exception: when a finding id is REUSED by a different finding, the earlier decision cannot keep a row — the id is taken — and it is dropped. A RECORDED decision (anything but `open`) is named on the console when that happens; a row still at `open` is replaced silently, because `open` records no decision to lose.
