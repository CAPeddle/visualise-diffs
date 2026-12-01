---
phase: "3"
slug: "git-layer"
# status lifecycle: draft (seeded by plan-phase) → validated (set by validate-phase §6)
# audit-milestone §5.5 distinguishes NOT-VALIDATED (draft) from PARTIAL (validated + nyquist_compliant: false) (#2117)
status: validated
nyquist_compliant: true
wave_0_complete: true
created: "2026-11-26"
---

# Phase 3 — Validation Strategy

> Per-phase validation contract for feedback sampling during execution.
> Source: `03-RESEARCH.md` § Validation Architecture.

---

## Test Infrastructure

| Property | Value |
|----------|-------|
| **Framework** | xunit 2.9.3, Microsoft.NET.Test.Sdk 17.14.1 (`tests/Vdiff.Tests/Vdiff.Tests.csproj`) |
| **Config file** | none beyond the csproj; traits select categories (`Contract`, `MermaidCli` exist; `Category=Git` is new in this phase) |
| **Quick run command** | `dotnet test tests/Vdiff.Tests/Vdiff.Tests.csproj -c Release --filter "Category=Git"` |
| **Full suite command** | `dotnet test vdiff.sln -c Release --filter "Category!=MermaidCli"` then `cargo test --locked --manifest-path extractors/cpp-ts/Cargo.toml` |
| **Estimated runtime** | quick: under 60 s; full: ~670 s (baseline 934 passed, 11 m 8 s, Debug, Windows) |

---

## Sampling Rate

- **After every task commit:** Run the quick run command for the touched layer (`Category=Git`, or the named `FullyQualifiedName~` filter).
- **After every plan wave:** Run the full suite command.
- **Before `/gsd-verify-work`:** Full suite green, `cargo test` green, and the fixture harness still reports the five fixtures exactly as before (the ratchet must not flip).
- **Max feedback latency:** 60 seconds for per-task runs.

Rules carried from research: any test class that calls `CliApp.Run` or the real sidecar, or sets process-wide environment variables, carries `[Collection("sidecar")]`. PR-mode tests supply variables through `CliHooks.GetEnvironmentVariable`, never the process environment. Every Phase 3 plan ends with the baseline pass count (934) plus its new tests.

---

## Per-Task Verification Map

Filled in by the planner; statuses set by /gsd-validate-phase on 2026-11-30 from the merged full-suite run (1346 passed, 0 failed, HEAD 48006f0) and the verifier's Category=Git run (364 passed). Gap-closure rows (03-10 to 03-13) added from 03-13's full-suite run. Gap-closure row 03-14 (code review WR-06) added from 03-14's full-suite run. Requirement-to-test map from research:

| Req / Criterion | Behaviour | Plan / Task | Test Type | Automated Command | File Exists | Status |
|-----------------|-----------|-------------|-----------|-------------------|-------------|--------|
| R-01 / SC1 | head = SourceCommitId; base = merge-base(target tip, head); target tip = the merge commit's first parent after verifying its second parent is SourceCommitId (D-17 as locked; research's order-independent variant not adopted); `origin/<target>` fallback; no merge-base exits 1; criss-cross records other bases | 03-08 T1, T3 | integration | `--filter "FullyQualifiedName~PrAnalysisTests\|FullyQualifiedName~MergeBaseTests"` | ✅ | ✅ green |
| R-01 / SC1 | both trees exported raw (CRLF/BOM kept), checkout and index untouched, trees deleted on success and failure, `--keep-trees` keeps and prints | 03-01 T1, T2 | integration | `--filter "FullyQualifiedName~TreeExportTests\|FullyQualifiedName~TreeLocationTests"` | ✅ | ✅ green |
| R-01 / SC1 | partial or shallow clone: `BAD`/`missing` object exits 1; shallow message names `fetchDepth: 0`; nothing fetched | 03-01 T1, 03-06 T1, T2 | integration | `--filter "FullyQualifiedName~IncompleteCloneTests\|FullyQualifiedName~HostileInputTests"` | ✅ | ✅ green |
| UAT input | a file unreadable on one side never turns its types `added`/`removed`; every in-scope export skip is excluded on both sides with `<side>-<reason>` | 03-07 T1 | integration | `--filter "FullyQualifiedName~UnreadableSideTests"` | ✅ | ✅ green |
| R-01 / SC2 | change list incl. whitespace-only files, rename pairs with score, rename limit, hunk ranges, CRLF-only change, `-diff` attribute neutralised | 03-04 T1, T2 | unit + integration | `--filter "FullyQualifiedName~ChangeSetTests\|FullyQualifiedName~HunkTests"` | ✅ | ✅ green |
| R-04 / SC3 | fork PR skipped: exit 0, `skip.json` only, zero HTTP requests | 03-09 T1, T2 | integration (fake handler) | `--filter "FullyQualifiedName~PrSkipTests\|FullyQualifiedName~DraftLookupTests"` | ✅ | ✅ green |
| R-04 / SC3 | draft PR skipped: exit 0, `skip.json` schema-valid, no other outputs | 03-09 T2 | integration (fake handler) | `--filter "FullyQualifiedName~DraftLookupTests"` | ✅ | ✅ green |
| R-04 | lookup failures exit 1 with fixed message; token never in stdout, stderr, files or child environment | 03-03 T1, 03-09 T3 | integration | `--filter "FullyQualifiedName~DraftLookupTests\|FullyQualifiedName~ChildEnvironmentTests"` | ✅ | ✅ green |
| D-12 | `other_merge_bases` only with several bases; schema-valid; run-meta hash re-pinned once | 03-02 T2, 03-08 T3 | contract + integration | `--filter "Category=Contract\|FullyQualifiedName~PrAnalysisTests"` | ✅ | ✅ green |
| D-16 | `skip.json` contract: fourth schema pinned, parity, negative row | 03-02 T3 | contract | `--filter "Category=Contract"` | ✅ | ✅ green |
| D-13 | `--pr` with `--base`/`--head` is an error; offline mode unchanged; PR variables fail closed | 03-08 T1, T2 | unit | `--filter "FullyQualifiedName~CliOptionsTests\|FullyQualifiedName~PrContextTests"` | ✅ | ✅ green |
| R-23 | different temp base directory gives byte-identical outputs; no absolute path in outputs | 03-01 T2 | integration | `--filter "FullyQualifiedName~DeterminismTests"` | ✅ | ✅ green |
| D-05/D-06 | temp root inside analysed repo, vdiff repo or through a link is refused | 03-01 T2, 03-08 T1 | integration | `--filter "FullyQualifiedName~TreeLocationTests\|FullyQualifiedName~PrAnalysisTests"` | ✅ | ✅ green |
| Security | hostile tree (`..`, `.git`, reserved names, collisions, non-UTF-8) exports nothing outside the root | 03-05 T1 | unit + integration | `--filter "FullyQualifiedName~PathRulesTests\|FullyQualifiedName~TreeExportTests"` | ✅ | ✅ green |
| D-08 | tiered total and file-count limits, deterministic skips, out-of-scope count line | 03-05 T2 | unit + integration | `--filter "FullyQualifiedName~ExportPlanTests\|FullyQualifiedName~TreeExportTests"` | ✅ | ✅ green |
| R-01 / SC1 (D-17 amended) | an absent Build.SourceVersion merge commit falls back to `origin/<target>`; no origin ref exits 1 with the no-tip message; a shallow clone exits 1 with the `fetchDepth: 0` message; a shadowed abbreviation still fails | 03-10 T1, T2 | integration | `--filter "FullyQualifiedName~PrAnalysisTests\|FullyQualifiedName~MergeBaseTests"` | ✅ | ✅ green |
| D-16 / R-04 | each mode owns `--out` (no stale `skip.json` after a full run, no stale run files after a skip); planted links lose only their entry; a failed run leaves `--out` untouched | 03-11 T1, T2 | integration | `--filter "FullyQualifiedName~PrSkipTests"` | ✅ | ✅ green |
| R-01 / D-15 | the target branch is judged by git's branch-name rules in one validator; the origin fallback resolves non-plain and non-ASCII names; a git-illegal name fails closed without echoing it | 03-12 T1, T2 | unit + integration | `--filter "FullyQualifiedName~PrContextTests\|FullyQualifiedName~MergeBaseTests\|FullyQualifiedName~PrAnalysisTests"` | ✅ | ✅ green |
| WR-05 | every git child starts from an absolute path taken from PATH's fully qualified entries; source guard on the call sites | 03-13 T1 | unit | `--filter "FullyQualifiedName~GitExecutableTests"` | ✅ | ✅ green |
| R-01 / SC1 (WR-06) | a git failure on the merge-commit lookup (rev-parse exit other than 1, for example 128 on a corrupt object) exits 1 with git's message and never falls back to `origin/<target>`; exit 1 stays "no such commit"; the absent-id, shallow, no-tip and shadowed messages are unchanged | 03-14 T1, T2 | unit + integration | `--filter "FullyQualifiedName~GitObjectReaderTests\|FullyQualifiedName~MergeBaseTests\|FullyQualifiedName~PrAnalysisTests"` | ✅ | ✅ green |

*Status: ⬜ pending · ✅ green · ❌ red · ⚠️ flaky*

---

## Wave 0 Requirements

- [x] `SyntheticRepo` extensions: `WriteTree`/`CommitTree`, `Merge` with an advancing clock, `Branch`, helpers for a `blob:none` clone and a depth-1 clone of the sandbox (local `file://` with `uploadpack.allowFilter`)
- [x] `tests/Vdiff.Tests/Git/` test classes named above, tagged `Category=Git`
- [x] A fake ADO `HttpMessageHandler` that records requests, and a fake child that dumps its environment for the token test
- [x] Updates to existing tests: `HostileInputTests`, `GitObjectReaderTests`, `ModelBuilderTests`, `ModelDifferTests`, `CliOptionsTests`, `RepoUnchangedMatrixTests`, `TracerEndToEndTests`, `SchemaValidationTests`, `SchemaFreezeTests`
- [x] `docs/how-to/private-fixtures.md` updated: private runs write target source to a deleted temp directory; a full clone is required

---

## Manual-Only Verifications

| Behavior | Requirement | Why Manual | Test Instructions |
|----------|-------------|------------|-------------------|
| Draft/fork detection against a real Azure DevOps organisation | R-04 | No organisation is connected; automated tests use a fake handler only | At the first connected pipeline trial, open a draft PR and a fork PR and confirm each run exits 0 with `skip.json` and no thread. Also queue the draft PR's build validation by hand from the PR (expected: exit 0, `skip.json`), and queue the pipeline by hand for the draft PR's branch (expected: no PR variables, exit 1 with the not-a-pull-request-build message, nothing posted); criterion 3 holds for the second run shape only once Phase 9 runs the step when `Build.Reason` is `PullRequest` (03-09 records this) |
| ADO merge-commit parent order, `origin/<target>` presence, Build Service read permission | R-01 | Needs a real agent checkout | At the first connected trial, record `git log -1 --format=%P` of `Build.SourceVersion` and `git branch -r` in the job log |
| R-26 P90 timing on a full-size target | R-01 | Synthetic probe only (~1,170 files/s) | Measure tree export time and the hunk call's time (03-04 call B, which runs over every changed file and exits 1 past 5 minutes or 256 MiB) at the first connected trial |

---

## Validation Sign-Off

- [x] All tasks have `<automated>` verify or Wave 0 dependencies
- [x] Sampling continuity: no 3 consecutive tasks without automated verify
- [x] Wave 0 covers all MISSING references
- [x] No watch-mode flags
- [x] Feedback latency < 60s
- [x] `nyquist_compliant: true` set in frontmatter

**Approval:** validated 2026-11-30 (/gsd-validate-phase). Manual-only rows remain open in 03-UAT.md.

## Validation Audit 2026-11-30

| Metric | Count |
|---|---|
| Gaps found | 0 |
| Resolved | 0 |
| Escalated | 0 |
