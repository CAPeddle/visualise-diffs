---
status: complete
phase: 04-extractors
source: [04-VERIFICATION.md]
started: 2026-12-12T00:00:00Z
updated: 2026-12-12T20:36:09.811Z
---

## Current Test

[testing complete]

## Tests

### 1. Confirm the basis of the criterion 1 verdict (at least 95% of members correct on the private C++ sample)
expected: The owner confirms the check counted name, kind, access and signature as recorded in 04-13-SUMMARY, and that counting C++ constructors as kind method (the schema enum has constructor; the C# extractor emits it) did not hide a mismatch. The only public evidence is one SUMMARY sentence; every private-fixture row in docs/trials/private-fixtures.md is PENDING.
result: pass

### 2. Decide whether S3 (SPK-03) may stay closed with the current Outcome
expected: Either accept the Outcome as written (semantic C# did not run on the measured project because its project files use an unsupported import; threshold default kept on absent evidence), or open a follow-up to support the common Import forms and re-measure. The S3 Question asks whether local semantic extraction is useful; the Outcome does not answer it.
result: pass

### 3. Accept or reject the R-03 concurrency truth (04-05, marked verification: backstop)
expected: The owner accepts that the scope decision is a pure function of the path and the base-tree config (read in DefaultExclusions.cs and ScopeFilter.cs: static readonly arrays, no mutable static state, a Matcher built per ScopeFilter instance) with no test that runs two scope decisions concurrently, or asks for one.
result: pass

### 4. Review the judgment-tier prohibitions (unverified-prohibition, human review recommended)
expected: Each prohibition listed under Prohibitions in 04-VERIFICATION.md reads as honoured. The verdicts there are a non-authoritative LLM judgment backed by the cited code and tests, not a deterministic enforcement.
result: pass

## Summary

total: 4
passed: 4
issues: 0
pending: 0
skipped: 0
blocked: 0

## Gaps
