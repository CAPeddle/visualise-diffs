---
phase: 04
review: 04-REVIEW.md
titles: json
findings:
  - id: CR-01
    severity: critical
    disposition: fixed
    title: "Unbounded loop and unchecked `int.Parse` on the `TargetFramework` of a hostile project"
  - id: CR-02
    severity: critical
    disposition: fixed
    title: "Recursive-descent condition parser overflows the stack on a long `!` or `(` run"
  - id: CR-03
    severity: critical
    disposition: fixed
    title: "Property expansion has no size cap, so a few dozen lines of doubling properties exhaust memory"
  - id: WR-01
    severity: warning
    disposition: deferred
    title: "A static constructor and a parameterless instance constructor read as a repeated member"
  - id: WR-02
    severity: warning
    disposition: deferred
    title: "A semantically resolved base id can name a type the model does not contain"
  - id: WR-03
    severity: warning
    disposition: fixed
    title: "Reference-pack downloads run outside the extraction budget"
  - id: WR-04
    severity: warning
    disposition: deferred
    title: "C++/CLI candidate paths are matched case-sensitively against project items"
  - id: IN-01
    severity: info
    disposition: deferred
    title: "The \"C++/CLI project item(s) could not be resolved\" note counts every Visual C++ project"
  - id: IN-02
    severity: info
    disposition: deferred
    title: "Default build-output and vendored segments match any directory with those names"
  - id: IN-03
    severity: info
    disposition: deferred
    title: "The unknown-key category depends on YamlDotNet's exception message text"
  - id: IN-04
    severity: info
    disposition: deferred
    title: "A digit separator makes the normaliser read the rest of the line as a character literal"
  - id: IN-05
    severity: info
    disposition: deferred
    title: "The test reference-pack cache copies the whole runtime directory on every test process start"
open: 0
total: 12
recorded: 2026-12-11T16:15:08.945Z
---

# Phase 04: Code Review Disposition

| Finding | Severity | Disposition | Source |
|---------|----------|-------------|--------|
| CR-01 | critical | fixed | quick 261211-ux9 `07afdf9`, `1d6645e` (ASCII digits only) |
| CR-02 | critical | fixed | quick 261211-ux9 `747804d` |
| CR-03 | critical | fixed | quick 261211-ux9 `47755a3` (1 MiB running substitution total per evaluation, not a per-value cap) |
| WR-01 | warning | deferred | predates phase 04 (04-09); key change also changes the README identity rule; open item for a later phase |
| WR-02 | warning | deferred | latent until a writer reads EdgeModel.To (Phase 5); already in the 04-13 open items |
| WR-03 | warning | fixed | quick 261211-ux9 `a4c002b` |
| WR-04 | warning | deferred | already in the 04-13 open items (vcxproj case matching) |
| IN-01 | info | deferred | info; no fix this phase |
| IN-02 | info | deferred | info; heuristic trade-off, switchable through default_exclusions |
| IN-03 | info | deferred | info; no fix this phase |
| IN-04 | info | deferred | info; bounded to one line, surfaces as parse errors |
| IN-05 | info | deferred | info; test-only |

Dispositions: `open` (recorded, not yet triaged), `fixed`, `skipped`, `deferred`.
Set `deferred` by hand and put the reason in the Source cell; both are preserved. A `|` in the reason is kept as prose and escaped on the next run.
Re-running the gate keeps every row it can. A row the current review no longer reports is kept and its Source cell flagged, so a finding does not leave this record silently. ONE exception: when a finding id is REUSED by a different finding, the earlier decision cannot keep a row — the id is taken — and it is dropped. A RECORDED decision (anything but `open`) is named on the console when that happens; a row still at `open` is replaced silently, because `open` records no decision to lose.
