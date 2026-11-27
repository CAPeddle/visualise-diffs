---
phase: 03-git-layer
plan: 02
subsystem: contract
tags: [schema, run-meta, skip, contract, freeze-pins]
requires: []
provides:
  - "RunMeta.OtherMergeBases (optional, trailing) and run-meta schema property other_merge_bases"
  - "SkipFile, SkipReasons and docs/schema/vdiff-skip-v1.schema.json (fourth pinned schema)"
affects: [03-08, 03-09]
tech-stack:
  added: []
  patterns: ["additive optional property inside v1 with one re-pin", "schema frozen at creation with its own SHA-256 pin"]
key-files:
  created:
    - src/Vdiff.Core/Model/SkipFile.cs
    - docs/schema/vdiff-skip-v1.schema.json
  modified:
    - src/Vdiff.Core/Model/RunMeta.cs
    - src/Vdiff.Core/Model/Canonical.cs
    - docs/schema/vdiff-run-meta-v1.schema.json
    - docs/schema/README.md
    - tests/Vdiff.Tests/Contract/ContractSamples.cs
    - tests/Vdiff.Tests/Contract/SchemaFreezeTests.cs
    - tests/Vdiff.Tests/Contract/CanonicalSerialisationTests.cs
    - tests/Vdiff.Tests/Contract/SchemaSupport.cs
    - tests/Vdiff.Tests/Contract/SchemaValidationTests.cs
    - tests/Vdiff.Tests/Contract/SchemaParityTests.cs
key-decisions:
  - "other_merge_bases is an optional array of full commit ids (unique, ordinal order), last in properties, not required; null is omitted by the writer"
  - "skip.json carries only schema, vdiff_version and reason (fork or draft); no pull-request identifier"
requirements-completed: [R-01, R-04]
status: complete
plan_head_before: 6a9fa92a5f48ab7ef1744fd4a602572482ca79dd
plan_head_after: 4fe7f3a1fa69c4303e15c0d08502704ae1f28387
commits: 2
actuals:
  tokens: 12000
  tasks: 3
  commits: 2
---

# Phase 3 Plan 02: Contract changes (other_merge_bases and skip.json) Summary

The run-meta contract gained the optional `other_merge_bases` property and `skip.json` got its own pinned `vdiff-skip/v1` schema, both in the shapes the owner approved.

## Contract review

contract-review: approved 2026-11-27

## What was built

- **Task 1** (checkpoint:decision): the owner chose "Approve A and B" on 2026-11-27 after the earlier 2026-11-26 sign-off on D-12. No commit; the answer is the line above.
- **Task 2** (`d679d84`): `RunMeta` takes `IReadOnlyList<string>? OtherMergeBases = null` as its last parameter; `Canonical.Canonicalise(RunMeta)` sorts it ordinally and leaves null as null; the run-meta schema has `other_merge_bases` as the last property, outside `required`. `FullMeta()` carries two ids in non-ordinal order. The run-meta pin moved once, from `47964D1D...` to `A44ABCD1...`. The model and diff pins did not move. A run with one merge base writes the same bytes as before (null is omitted).
- **Task 3** (`4fe7f3a`): `SkipFile(Schema, VdiffVersion, Reason)` with `SchemaName`, `FileName` and `SkipReasons.Fork` and `Draft`; `vdiff-skip-v1.schema.json` (draft-07, README keyword subset, closed, empty `definitions`); fourth pin `1C015936...`; parity row, a reason-enum fact, a `skip_reason` negative row, `FullSkip()` validated with the other full samples; the load test now accepts a schema with no `$ref` when its `definitions` is empty. README lists four schemas.

## Verification

- `Category=Contract`: 149 passed after task 2, 153 passed after task 3 (Failed: 0).
- Full suite `dotnet test vdiff.sln -c Release --filter "Category!=MermaidCli"`: 939 passed, 0 failed, 0 skipped, Total 939 (baseline 934, plus 5 new tests: one canonical-order fact, one pin row, one parity row, one reason-enum fact, one negative row).
- `cargo test --locked --manifest-path extractors/cpp-ts/Cargo.toml`: 105 passed, 0 failed.
- `git ls-files` for bin and obj under src and tests: empty.
- Public-diff guard `check-public-diff.sh --cached` printed `clean` before both commits.

## Deviations from Plan

None - plan executed exactly as written. Notes:

- The skip tests serialise `SkipFile` through the existing `OutputWriter.Serialize` fall-through (`Json(value)`), so no change to `OutputWriter` was needed; the dedicated writer method stays with plan 03-09.
- The plan's TDD ordering for task 3 (write failing cases first) was done as one edit batch; the first compile failed until `SkipFile.cs` existed.
- Build and test runs were done inline: this executor has no subagent dispatch tool.

## Known Stubs

None.

## Threat Flags

None.

## Self-Check: PASSED

- FOUND: src/Vdiff.Core/Model/SkipFile.cs, docs/schema/vdiff-skip-v1.schema.json
- FOUND: commits d679d84, 4fe7f3a
