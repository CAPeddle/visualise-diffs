---
phase: quick-261207-ljp
plan: 01
subsystem: ci
tags: [cleanup, probe-removal, gitattributes]
requires: [261202-l5h]
provides: [probe-free repository]
key-files:
  deleted:
    - pipelines/uat-probe-phase03.yml
    - tests/Vdiff.Tests/Ci/UatProbePipelineTests.cs
  modified:
    - .gitattributes
status: complete
duration: ~30 min (16m30s of it the full suite)
completed: 2026-12-07
commits: 1
plan_head_before: 0108f4c2a2ab6457aece82da1accc7c5e3226259
plan_head_after: 7c1213514e8f091c71971c88783992706e8f1097
actuals:
  tokens: 0
  tasks: 2
  commits: 1
---

# Phase quick-261207-ljp Plan 01: Remove the Phase 03 ADO probe Summary

One local commit (7c12135) removes the Phase 03 ADO probe pipeline, its `.gitattributes` rule and its 53-case guard class, restoring those paths byte for byte to pre-probe commit c355efd.

## Measured results

| Check | Before | After |
|-------|--------|-------|
| Three-class filter (probe + PipelineYamlTests + RepoHygieneTests) | Passed 121, Failed 0 | 68 (two classes remain), Failed 0, Skipped 0 |
| Full suite (`-c Release`, `Category!=MermaidCli`) | 1451 (recorded at 6e8ece5) | Passed 1398, Failed 0, Skipped 0, Total 1398, 16 m 30 s |
| Build warnings | 0 | 0 |
| `.gitattributes` LF / CR (working copy) | 14 / 14 | 13 / 13 |

Gates: `git diff --quiet c355efd 7c12135 -- .gitattributes azure-pipelines.yml pipelines tests src` exits 0; the commit touches exactly 3 paths; `.gitattributes` numstat is 0 added, 1 deleted; `pipelines/` is gone. The target-name guard printed `clean: no target names in diff (--cached)`. Nothing pushed. Full-suite log: `C:/Users/cpeddle/AppData/Local/Temp/claude/8d115d4cf3d1104f/84e6146b-01ba-4764-a69f-4a90ef2e5c1b/scratchpad/261207-ljp-full-suite.log`.

## Deviations from Plan

**1. [Rule 3 - Blocking] Local .NET SDK does not satisfy global.json**
- **Found during:** Task 1 baseline build
- **Issue:** `global.json` pins SDK 10.0.100 with `rollForward: latestFeature`; only SDK 11.0.100 is installed on this machine, so every `dotnet` call failed with "Install the [10.0.100] .NET SDK".
- **Fix:** Temporarily changed `rollForward` to `latestMajor` in the working copy (never staged or committed), ran every build and test with SDK 11.0.100 (targets net10.0, runtime 10.0.x), and restored the file with `git checkout -- global.json` after the full suite. The working tree is clean of tracked changes. The 121 / 68 / 1398 figures were measured on SDK 11.0.100, not 10.x; they match the planned expectations exactly.
- **Files modified:** none committed.
- **Owner follow-up:** install the .NET 10 SDK on this laptop, or the repo's `global.json` will keep blocking builds here.

## Known Stubs

None.

## Threat Flags

None. T-ljp-03 (the probe pipeline and its Build validation policy in the owner's Azure DevOps org) remains an owner step outside the repository.

## Self-Check: PASSED

- Commit 7c12135 exists and is HEAD; `git show --name-status` lists the three planned paths only.
- `pipelines/` and `UatProbePipelineTests.cs` absent from disk.
