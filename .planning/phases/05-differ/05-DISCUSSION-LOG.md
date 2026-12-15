# Phase 5: Differ - Discussion Log

> **Audit trail only.** Do not use as input to planning, research, or execution.
> Decisions are captured in `05-CONTEXT.md`; this log preserves the alternatives.

**Date:** 2026-12-15
**Phase:** 05-Differ
**Areas discussed:** Package-pin rule, rename thresholds, body-only changes, carried defects

## Package-pin rule

Resumed from checkpoint commit `7b6e49d`; these answers were not re-asked.

| Question | Selected | Other options considered |
|---|---|---|
| Manifest formats | NuGet family and Conan conanfiles | NuGet only; generic pattern only |
| Config rule | Named kind and path glob; unknown kind exits 1 | Add a regex kind; agent discretion |
| No rules | No package nodes; configure the cross-stack fixture explicitly | Built-in defaults enabled |
| Package states | Updated, added, and removed | Updated only |
| Conan source | `conanfile.py` literal requirements and `conanfile.txt` `[requires]`; never execute | Include `conan.lock`; Python only |
| Conan version | Compare and show text after `name/`, excluding `#revision`; channel or range changes count | Version component only; agent discretion |
| Proof for Conan | Extend `cross-stack` with a synthetic conanfile and a reviewed second package entry in its diff golden | Unit tests instead |

## Rename thresholds

| Question | Selected | Other options considered |
|---|---|---|
| Override location | Base commit's `.visualise-diffs.yml` only | CLI flags only |
| Schema freeze | Wording-only update and SHA-256 re-pin; same JSON shape and constraints | Leave schema bytes unchanged and clarify only the README |
| Weight validation | Non-negative integer weights totaling 1000, cutoff on the same scale; invalid settings exit 1 | Accept relative weights and normalize |
| Override completeness | Require all four weights when overriding weights; cutoff is independent | Inherit each omitted weight and validate the total |

The user chose to proceed to body-only changes.

## Body-only changes

| Question | Selected | Other options considered |
|---|---|---|
| Parent state | Mark the type `modified` and the member `body-changed` | Keep the parent unchanged and omit the body-only change under it in v1 |
| Comment-only edits | Count them; keep whitespace-only edits ignored | Ignore comments by detecting them by language |
| C# partial member locations | Track actual declaring files and spans internally | Skip detection when the source file is unknown |
| Hunk overlap | Check either side using that side's file and span | Head-side overlap only |

The user chose to proceed to carried defects.

## Carried defects

| Question | Selected | Other options considered |
|---|---|---|
| W3 / WR-02: dangling C# base targets | Fix the model producer before edge diffing | Guard the differ only; defer the producer fix |
| W4: C++ constructor kind | Emit `constructor` in Phase 5 without changing member-key rules | Keep `method` for now; defer W4 |
| Type file presence | Require paths on existing sides and reject paths on absent sides | Keep the current missing-path check only |

The user chose to save the context rather than explore further gray areas.

## The agent's Discretion

Carry internal locations and configuration using existing patterns, resolve C# targets
from available evidence, and choose focused regression cases.

## Deferred Ideas

None.
