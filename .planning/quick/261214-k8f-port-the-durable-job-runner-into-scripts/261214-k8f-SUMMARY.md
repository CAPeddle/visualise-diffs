---
phase: quick-261214-k8f
plan: 01
subsystem: developer-tooling
tags: [python, job-runner, scripts]
status: complete
requires: []
provides:
  - scripts/job-runner.py
  - scripts/_job_supervisor.py
  - scripts/tests/test_job_runner.py
key-files:
  created:
    - scripts/job-runner.py
    - scripts/_job_supervisor.py
    - scripts/tests/test_job_runner.py
  modified:
    - .gitattributes
    - .gitignore
decisions:
  - "Ported byte for byte from a pinned source commit; only docstring text changed in the runner"
actuals:
  tasks: 2
  commits: 2
plan_head_before: aac6d0bdcc12ec058c7ebc6dba589bb617f38bc5
plan_head_after: 1f1759a
completed: 2026-12-14
---

# Phase quick-261214-k8f Plan 01: Port the durable job runner Summary

The durable job runner (submit/status/wait/log/cancel/list, WMI launcher on Windows) is now in `scripts/`, with its supervisor and 51-test unittest suite, ported with no functional change.

## Commits

- `aff836d` feat(quick-261214-k8f): port the durable job runner into scripts/ (`.gitattributes`, `.gitignore`, `scripts/job-runner.py`, `scripts/_job_supervisor.py`)
- `1f1759a` test(quick-261214-k8f): port the job runner's unittest suite (`scripts/tests/test_job_runner.py`)

Nothing pushed.

## Results

- Smoke job (real WMI launcher, from the repository root): id `20261214-1456-d0c1`, status line `20261214-1456-d0c1 succeeded exit=0 label=smoke ...`, `exit_code` 0, log `ok`. Its folder is left under `%LOCALAPPDATA%\agent-jobs\jobs\`.
- `python -m unittest discover -s scripts/tests -v`: `Ran 51 tests in 25.809s`, `OK`, on Python 3.15. No import change was needed.
- `RepoHygieneTests`: `Passed! - Failed: 0, Passed: 51` (includes the scripts-folder remote guard).
- `git diff 2ee17e6 HEAD -- docs src tests azure-pipelines.yml`: empty.
- Blob ids: supervisor `e165c07...` and suite `54d8623...` equal the source; the runner equals the source rebuilt with the three docstring edits (`cmp` clean). CR count 0 in all three; `git check-attr eol` reports `lf`.
- `check-public-diff.sh --cached` printed `clean` before both commits; leak pattern finds 0 hits in the files and in both commit messages.

## Deviations from Plan

The planned deviations, as executed:

1. `scripts/job-runner.py` docstring line 5 replaced with this repository's suite command.
2. Docstring line 6 replaced with a `--env VDIFF_REFPACK_CACHE` example.
3. Docstring gained a blank line and a one-line provenance note.
4. `.gitignore` gained `__pycache__/` (scope addition beyond the brief's file list; the owner can drop it if unwanted).
5. No doc edited. Usage lives in the job-runner.py docstring only. If the owner wants a note, `docs/how-to/private-fixtures.md` "Running" is the candidate.

No unplanned deviations. Rules 1-4 not triggered.

## Known Stubs

None.

## Self-Check: PASSED

Created files exist and both commits are ancestors of HEAD (`aff836d`, `1f1759a`).
