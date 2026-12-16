# Roadmap: visualise-diffs

## Overview

Nine phases build the `vdiff` CLI, tracer-first. Phase 1 is an offline tracer: the thinnest
end-to-end run of `vdiff` against a local git checkout, with no Azure DevOps contact. It
reads both commits from git objects, extracts C++ types with the Rust tree-sitter sidecar
chosen in ADR-001, diffs them at type and member level, and writes model JSON, diff JSON, a
Mermaid summary and a minimal HTML page. It is also the first test against a real repository.

Phases 2 to 9 then harden what the tracer started, in the order the plan settled: the model
contract and the golden-fixture harness, the git layer, the extractors, the differ, the node
selector, the renderers, the publisher, and finally the pipeline template and the production
trial. Each stage is verified against the five synthetic fixtures before the next one starts.

**What the tracer starts and which phase hardens it:**
- Model JSON: a thin precursor of `vdiff-model/v1`; Phase 2 fixes the contract and determinism.
- Reading git: explicit base and head commits; Phase 3 adds PR variables, merge-base and the draft and fork skips.
- C++ extraction: Phase 4 adds config-driven macro blanking, C#, C++/CLI and honest mode labels.
- Diff: types and members; Phase 5 adds renames, `body-changed`, edges and package pins.
- Diagram: Phase 6 adds the 25-node cap and the text degrade; Phase 7 delivers the final Mermaid, PNG and full offline HTML report.

**Gates and parallelism:**
- SPK-02 (S2) is recorded in Phase 1 as ADR-001 (Accepted: Rust sidecar). The tracer is built on it, and it also gates the C++ extractor plan in Phase 4.
- SPK-03 (S3) is owned by Phase 4 and attached to the C# plan. It gates that plan. S3 was reframed when the PO decided O4 on 2026-12-08: it measures local semantic C# quality on the development laptop against a local clone (D-09), and the runner choice moves to the Phase 9 trial.
- SPK-01 (S1) is owned by Phase 8. It is a manual run of the synthetic sample on a scratch PR with no code dependency, so it can run at any time. It must be recorded before Phase 7 closes, because it confirms the renderer default and the trailing member-tag format, and it gates the PR-thread renderer default in Phase 8. Local Mermaid rendering is not gated by it.
- Phase 4 delivers U3, U4 and U5 as 15 plans in 8 waves; plans run in parallel only where they share no file (see Phase 4). O4 is decided (the C# first pass runs on the development machine); 04-03 records it.

**Coverage note:** ACC-01 (five fixtures green) is owned by Phase 2, which delivers the
fixtures and harness red. The fixtures turn green progressively: `diff.json` in Phase 5,
node sets in Phase 6, summaries in Phase 7. ACC-01 cannot be checked off until Phase 7.
The tracer's first cuts of R-05, R-10, R-13, R-20 and R-22 do not give Phase 1 ownership of
them: each requirement stays with the phase that hardens it.

## Phases

**Phase Numbering:**
- Integer phases (1, 2, 3): Planned milestone work
- Decimal phases (2.1, 2.2): Urgent insertions (marked with INSERTED)

Decimal phases appear between their surrounding integers in numeric order.

- [x] **Phase 1: Offline Tracer** - Run `vdiff` offline against a local git repository, commit to commit, and write C++ model, diff, Mermaid and HTML outputs (completed 2026-11-19)
- [x] **Phase 2: Model Contract and Fixture Harness** - Fix `vdiff-model/v1` and a golden-fixture harness with five synthetic fixtures (completed 2026-11-24)
- [x] **Phase 3: Git Layer** - Resolve head and merge-base from PR variables, list changes, skip draft and fork PRs (completed 2026-12-13)
- [x] **Phase 4: Extractors** - Extract C++ (tree-sitter), C# (Roslyn) and C++/CLI (scanner) into the model with honest mode labels, and record the C# runner decision (S3 reframed 2026-12-08) (completed 2026-12-12)
- [ ] **Phase 5: Differ** - Turn two models into tagged type, member and edge states with scored rename matching
- [ ] **Phase 6: Node Selector** - Pick changed types plus greyed 1-hop neighbours under the 25-node cap, or degrade to text
- [ ] **Phase 7: Renderers** - Render Mermaid, PNG and the offline HTML report
- [ ] **Phase 8: Publisher** - Post or update one sticky PR thread, handle no-change, offer dry-run, and record how Azure DevOps renders Mermaid (S1)
- [ ] **Phase 9: Pipeline Template and Trial** - Ship the advisory pipeline job, config reference and README, and prove time limits

## Phase Details

### Phase 1: Offline Tracer
**Goal**: A user can run `vdiff --repo <path> --base <sha> --head <sha> --out <dir>` offline against a local git repository and get a C++ type- and member-level diff in the output directory, with no Azure DevOps contact and no change to the repository that was read.
**Depends on**: Nothing (first phase)
**Requirements**: SPK-02, TRC-01, TRC-02, TRC-03
**Plan units**: S2 (ADR-001, already written) and the tracer itself, a thin slice through U1, U2, U3, U6 and U8
  - Reading git: both commits are read straight from git objects. The tool never checks out, and never changes the working tree, branch, index or refs of the repository it reads.
  - Extraction: C++ types, syntax-only, through the Rust tree-sitter sidecar from ADR-001 (sidecar crate, blanking pass and process wrapper, as listed in its Consequences). The macro names to blank are given on the command line; reading them from `.visualise-diffs.yml` (R-02) and the verified, config-driven blanking (R-05) stay in Phase 4.
  - Diff and outputs: types and members; model JSON, diff JSON, a Mermaid `classDiagram` summary and a minimal self-contained HTML page. The model JSON is a thin precursor of `vdiff-model/v1`; Phase 2 fixes the contract, so its shape may change then.
  - Out of scope here, hardened later: C#, C++/CLI, the 25-node cap, rename matching and the full model. Which files are parsed (changed files only or the whole tree) is a planning decision; whole-repository extraction (R-01) stays in Phase 3.
**Success Criteria** (what must be TRUE):
  1. A test script builds a synthetic two-commit C++ git repository (public code, no target content). Running `vdiff --repo <path> --base <sha> --head <sha> --out <dir>` on it writes model JSON, diff JSON, a Mermaid summary and an HTML page to the output directory, and the diff JSON lists exactly the expected added, removed and modified types and members.
  2. A run never changes the repository it reads: before and after, `git status`, HEAD, the current branch, the index, every ref and `git worktree list` are identical, including when neither commit is the one checked out. This is checked on the synthetic repository in tests and on a private local clone in the trial. Everything the run writes lands in the given output directory and nowhere else.
  3. The Mermaid summary is a `classDiagram` with a `classDef` per type state and trailing member state tags (the plan's provisional format until S1 confirms it), and it passes a Mermaid syntax check in the test run. The HTML page is one self-contained file that opens in a browser with no network access and lists the changed types and members with their states.
  4. A run against a small real C++ PR (its base and head commits) on a private local clone completes well inside the R26 budget (P90 under 5 minutes, 20-minute hard limit), with its output in a directory outside this repository. The outcome is recorded in this repository, if at all, only as pass or fail against that budget, with no target identifiers and no target-measured figures.
  5. ADR-001 in `docs/decisions/` records the C++ tree-sitter packaging choice (.NET binding or Rust sidecar with `tree-sitter` 0.27 + `tree-sitter-cpp`), with the comparison on package size, Linux agent install, speed and macro-blanking ease, and the tracer's C++ extraction runs through the sidecar it chose. ADR-001 was accepted by the PO on 2026-11-16; the tracer is built on it, and the choice is reversible behind the model JSON.
**Plans**: 18/18 plans complete in 5 waves (2 gap-closure plans added from 01-VERIFICATION.md; 2 more from its re-review residuals; 1 more from its re-verification; 2 more from UAT gap G-01-1; 1 more from the second re-verification, review finding CR-01)

Plans:
**Wave 1**
- [x] 01-01-PLAN.md — Wave 1: Rust sidecar crate from ADR-001 (pinned lock, stdin protocol, blanking, tracer-level extraction)
- [x] 01-02-PLAN.md — Wave 1: .NET core read path (solution scaffold, bounded process runner, read-only git object reader, scope filter, sidecar client, synthetic-repo test support)

**Wave 2** *(blocked on Wave 1 completion)*
- [x] 01-03-PLAN.md — Wave 2: end-to-end tracer (model, differ, writers, CLI, repository-unchanged assertion) plus the npm package-legitimacy checkpoint

**Wave 3** *(blocked on Wave 2 completion)*
- [x] 01-04-PLAN.md — Wave 3: repository-unchanged matrix, hostile arguments and content, public-repository guards
- [x] 01-05-PLAN.md — Wave 3: fake-sidecar bounds (timeout, caps, exit, schema) and the timeout override
- [x] 01-06-PLAN.md — Wave 3: sidecar depth (enums, nested types, special members, `--blank` proof, error-node labelling, robustness)
- [x] 01-07-PLAN.md — Wave 3: differ and scope hardening (member-level states, duplicate policy, canonical order, `--include` globs)
- [x] 01-08-PLAN.md — Wave 3: Mermaid and HTML writers hardened, determinism and no-local-path output

**Wave 4** *(blocked on Wave 3 completion)*
- [x] 01-09-PLAN.md — Wave 4: local mermaid-cli syntax check (pinned install, check script, tests)

**Wave 5** *(blocked on Wave 4 completion)*
- [x] 01-10-PLAN.md — Wave 5: trial script, merged-suite check, orchestrator run on the private Windows clone, public record, SPK-02 closure

**Gap closure** *(from 01-VERIFICATION.md; the two gaps are independent, but 01-12 runs after 01-11 because both build the same test assembly)*
- [x] 01-11-PLAN.md — Gap closure: prefix every Mermaid class id with `C_` so a keyword-named global type cannot make `summary.mmd` unparseable (CR-01, TRC-02)
- [x] 01-12-PLAN.md — Gap closure: `--out` containment resolves symbolic links and junctions in `CliApp` and `trace-run.ps1` (WR-01, TRC-01, TRC-03)

**Gap closure 2** *(from the 01-VERIFICATION.md re-review residuals, option (b); 01-14 runs after 01-13 because it reuses its test helpers)*
- [x] 01-13-PLAN.md — Gap closure: --out containment hardening in the CLI: refuse non-drive Windows namespaces, write outputs through a temp name plus move, re-check containment before the write (CR-01, WR-01, WR-02, TRC-01)
- [x] 01-14-PLAN.md — Gap closure: the same hardening in trace-run.ps1 (namespace refusal, volume GUID link target, log written without following a planted link) plus SPK-02 bookkeeping (CR-01, WR-01, WR-02, TRC-03, SPK-02)

**Gap closure 3** *(from the 01-VERIFICATION.md re-verification, gaps_found: a junction with an NT-namespace target bypasses both guards; one plan covers the CLI and the script because the script tests reuse the new junction helper)*
- [x] 01-15-PLAN.md — Gap closure: refuse every Windows link whose reported target is not a drive-letter path in `FinalPath` and `trace-run.ps1`, with unprivileged raw-junction regression tests on both PowerShell hosts, the T-01-39/T-01-41 comments re-worded, WR-02 and the stale handoff (IN-01) cleaned up (TRC-01, TRC-03)

**Gap closure 4** *(from UAT gap G-01-1 in 01-UAT.md; scope fixed by the product owner on 2026-11-18: the check-to-write swap window only, the subst, mapped-drive and 8.3 residual AR-04 stays; 01-17 runs after 01-16 because it builds on the CLI's held directory and both build the same test assembly)*
- [x] 01-16-PLAN.md — Gap closure: hold the CLI's output directory without delete sharing, judge its final path by handle against the protected roots and create and move every output by that path, with held-handle rename/delete, retargeted-link and swap-before-hold tests and one swap-interval paragraph at the CLI sites (TRC-01)
- [x] 01-17-PLAN.md — Gap closure: the same hold for trace-run.ps1's `-LogPath` write on both PowerShell hosts (temp name plus move by final path), the vdiff repository root as a protected directory for `-Out` through `VDIFF_PROTECTED_DIRS`, staged-swap tests during a real run, and the T-01-43/T-01-46 register rows updated (TRC-01, TRC-03)

**Gap closure 5** *(from the second re-verification of 01-VERIFICATION.md, gaps_found: review finding CR-01, `--out` given as a drive root is held as the process's current directory; the product owner chose a fix plan over an override; 01-18 builds on the held directories of 01-16 and 01-17)*
- [x] 01-18-PLAN.md — Gap closure: never trim a drive root to its drive-relative form in `HeldDirectory`, so `--out` at a drive root is held as that root; a root-rows unit theory, a `CliApp.Run` case that stops before the first byte through the `AfterHeld` seam, a two-host script parity test for `trace-run.ps1` (script unchanged), register and validation rows (TRC-01, TRC-02)

**Note**: The HTML page here is deliberately minimal; the full offline report (no cap, per-language tabs, search, mode banner) is Phase 7 (R-22). Spikes S1 and S3 are no longer in this phase: S1 is in Phase 8 and S3 in Phase 4.

### Phase 2: Model Contract and Fixture Harness
**Goal**: Every later phase works against one fixed `vdiff-model/v1` contract and a golden-fixture harness that proves determinism, so each stage can be turned from red to green.
**Depends on**: Phase 1 (the tracer's thin model JSON is what this phase turns into the fixed contract)
**Requirements**: R-10, R-23, ACC-01, ACC-02
**Plan units**: U1
**Success Criteria** (what must be TRUE):
  1. `vdiff-model/v1` is defined (types, members, bases, derived edges, spans, extraction metadata) with volatile metadata kept apart from the canonical body, and a model written by any extractor validates against it.
  2. Given base, head and config, the harness compares the tool's output with the expected `diff.json` and the expected summary for a fixture, and it runs in CI.
  3. Five synthetic fixtures (small C++, C#, cross-stack with C++/CLI, extract-class refactor, rename) are in the repository, and the CI harness reports each as failing against its expected output, as intended before any extractor exists.
  4. Serialising the same model twice, with collections supplied in any order, yields byte-identical JSON.
  5. A documented private-fixture recipe lets five real PRs of the same shapes be checked inside the target organisation without their content entering this repository.
**Plans**: 13/13 plans complete in 8 waves, including gap-closure plan 02-13
**Note**: ACC-01 ("green in CI") is owned here but only reaches green in later phases; see the coverage note in the Overview.

Plans:
**Wave 1**
- [x] 02-01-PLAN.md — Wave 1: one shared output-file-name constant; every test reads it (pure refactor)
- [x] 02-02-PLAN.md — Wave 1: NuGet legitimacy checkpoint and pins, two-leg `azure-pipelines.yml` with its static guard, LF rules

**Wave 2** *(blocked on Wave 1 completion)*
- [x] 02-11-PLAN.md — Wave 2: volatile metadata in `run.meta.json`, added end to end; `report.html` reads `RunMeta`; the diff record drops its commit fields (tracer)
- [x] 02-04-PLAN.md — Wave 2: backlog 999.1 portability fixes; pure expected-failure ratchet, report table and shape names

**Wave 3** *(blocked on Wave 2 completion)*
- [x] 02-03-PLAN.md — Wave 3: model records to `vdiff-model/v1` (no commit or tool version), one `Canonical` ordering module, base edges

**Wave 4** *(blocked on Wave 3 completion)*
- [x] 02-12-PLAN.md — Wave 4: diff records to `vdiff-diff/v1` keyed by (language, id), canonical diff order, separation test; provisional schema names deleted

**Wave 5** *(blocked on Wave 4 completion)*
- [x] 02-05-PLAN.md — Wave 5: three JSON Schema files, tracer output validated, parity, keyword allow-list with negative documents, presence checker

**Wave 6** *(blocked on Wave 5 completion)*
- [x] 02-06-PLAN.md — Wave 6: seeded-shuffle proof of criterion 4; blocking schema-freeze decision; hash pins
- [x] 02-07-PLAN.md — Wave 6: fixture harness (strict loader, CLI run, byte compare, ratchet, unified diff, report), accept mode, CR/BOM guard

**Wave 7** *(blocked on Wave 6 completion)*
- [x] 02-08-PLAN.md — Wave 7: small-cpp, rename and extract-class fixtures with hand-written goldens; guard change with the first golden; fixtures README; local Mermaid parse of the summary goldens
- [x] 02-09-PLAN.md — Wave 7: private-fixture mode, its refusals and leak checks, `docs/how-to/private-fixtures.md` and the header-only public record

**Wave 8** *(blocked on Wave 7 completion)*
- [x] 02-10-PLAN.md — Wave 8: csharp and cross-stack fixtures, five-shape assertion, all ten outputs RED, all five summary goldens parsed locally

**Gap closure** *(from 02-VERIFICATION.md)*
- [x] 02-13-PLAN.md — ACC-01 back to Partial (ticked at Phase 7); R-10, R-23, ACC-02 re-marked Complete; ACC-01 moved out of five SUMMARY `requirements-completed` lists

### Phase 3: Git Layer
**Goal**: Given an Azure DevOps PR context, the tool knows exactly what to compare and which PRs to leave alone.
**Depends on**: Phase 2
**Requirements**: R-01, R-04
**Plan units**: U2
**Success Criteria** (what must be TRUE):
  1. From the Azure DevOps PR variables the tool resolves head and base, where base is `merge-base(target branch tip, head)` (the same comparison Azure DevOps shows for the PR), and exports raw trees of the base and head commits to a temporary directory (CONTEXT D-01 replaced the base worktree) so both trees are available for whole-repository extraction.
  2. The tool lists changed files, finds rename pairs with a similarity score, and maps diff hunks to source spans; unit tests on a scripted repo pass.
  3. A draft PR and a PR from a fork are each skipped: no thread is posted and the run exits 0. This holds for PR-triggered builds that carry the PR variables. A pipeline run queued by hand without them exits 1 here; Phase 9 runs the step only when `Build.Reason` is `PullRequest` (owner decision 2026-11-26).
**Input from Phase 2 UAT (2026-11-23)**: an offline run of the Phase 1 tracer on three merged PRs of a private target clone showed that reading the base side from git objects fails silently on a partial (`blob:none`) clone: base files come back `object-missing`, and their types then show as `added` instead of `modified`. Product-owner direction: git only establishes what to compare (branch against target branch); extraction runs on the code of the branch and of the target, two checked-out trees, and a compare step highlights the differences. Criterion 1 above already takes this route. A file that cannot be read on one side must never turn its types into `added`. The pipeline checkout must also fetch enough history for the merge-base (Azure DevOps fetches shallow by default).
**Plans**: 14/14 plans complete: 9 in 5 waves (03-02 has a blocking contract-review checkpoint), plus 4 gap-closure plans from 03-UAT.md in 3 waves; 1 gap-closure plan (03-14) from code review WR-06

Plans:
**Wave 1**
- [x] 03-01-PLAN.md — Wave 1 (tracer): offline runs read both sides from exported temp trees; tree-root containment; `--keep-trees`; BAD-size objects exit 1; blob-batch reader removed
- [x] 03-02-PLAN.md — Wave 1: owner contract review, then `other_merge_bases` in run-meta (one re-pin) and the pinned `vdiff-skip-v1` schema
- [x] 03-03-PLAN.md — Wave 1: no child process sees the access token; git in the C locale; scripted-repository helpers for every Phase 3 history shape

**Wave 2** *(blocked on Wave 1 completion)*
- [x] 03-04-PLAN.md — Wave 2: change set of every changed file with git rename pairs (50%, limit 1000) and whitespace-blind zero-context hunks joined by blob ids

**Wave 3** *(blocked on Wave 2 completion)*
- [x] 03-05-PLAN.md — Wave 3: hostile-tree path rules, case collisions, tiered total and file-count export limits, out-of-scope count line
- [x] 03-06-PLAN.md — Wave 3: partial, damaged and shallow clones exit 1 naming `fetchDepth: 0`; nothing fetched

**Wave 4** *(blocked on Wave 3 completion)*
- [x] 03-07-PLAN.md — Wave 4: a file unreadable on one side is excluded from both models with `<side>-<reason>`; D-11 warning; private-fixture recipe updated
- [x] 03-08-PLAN.md — Wave 4: `--pr` mode: PR variables fail closed, head = source commit, base = merge-base of the D-17 target tip, several bases recorded

**Wave 5** *(blocked on Wave 4 completion)*
- [x] 03-09-PLAN.md — Wave 5: fork and draft PRs skipped with `skip.json` only; one read-only GET; fail closed; token never leaks

**Gap closure** *(from 03-UAT.md gaps G-03-11, G-03-12 and G-03-13, owner triage 2026-11-30; 03-10 and 03-11 share no file and run in parallel; 03-12 runs after 03-10 because it edits GitObjectReader.cs, MergeBaseTests.cs and PrAnalysisTests.cs after it; 03-13 runs last because it edits GitObjectReader.cs after 03-12 and records the review disposition and validation rows for all four)*
- [x] 03-10-PLAN.md — Gap closure: a merge commit absent from the clone falls back to `origin/<target>`; shallow message kept; D-17 amended (G-03-11, review WR-03)
- [x] 03-11-PLAN.md — Gap closure: each output mode owns `--out`: a full run removes a stale `skip.json`, a skip removes the six run files (G-03-12, review WR-01)
- [x] 03-12-PLAN.md — Gap closure: target branch judged by git's branch-name rules in one validator (G-03-13, review WR-04)
- [x] 03-13-PLAN.md — Gap closure: git started by an absolute path from PATH; review disposition WR-01 to WR-05 and validation rows recorded (G-03-13, review WR-05)

**Gap closure 2** *(from code review WR-06 in 03-REVIEW.md, which reopened T-03-30 in 03-SECURITY.md; one plan, wave 1)*
- [x] 03-14-PLAN.md — Gap closure: `TryResolveCommit` treats only rev-parse exit 1 as an absent commit; any other git failure exits 1 with git's message instead of falling back to `origin/<target>`; WR-06 recorded fixed, T-03-30 closed (review WR-06, R-01)

### Phase 4: Extractors
**Goal**: Every in-scope language is extracted into `vdiff-model/v1` for both commits, and each file and language states honestly how it was extracted.
**Depends on**: Phase 3 (and the Phase 2 model contract); Phase 1 for the tracer and the C++ packaging decision (SPK-02 / ADR-001)
**Requirements**: R-02, R-03, R-05, R-06, R-07, R-08, R-09, SPK-03
**Plan units**: U3, U4, U5, delivered as 15 plans in 8 waves (see Plans below): a foundation stage first, because all three units edit the same pipeline, model-builder and schema files, then the language plans in parallel wherever they share no file
  - C++ plan (U3): hardens the Phase 1 tracer's sidecar and blanking pass; gated by SPK-02 / ADR-001, recorded in Phase 1.
  - C# plan (U4): opens with the S3 record (SPK-03), reframed by O4 (see criterion 2).
  - C++/CLI scanner plan (U5): not gated.
**Success Criteria** (what must be TRUE):
  1. C++ classes, structs, enums, nested types, bases and members with access sections are extracted syntax-only (templates kept as names), after the macros configured in `.visualise-diffs.yml` are blanked in a length-preserving way so source spans stay valid. Synthetic C++ fixtures pass, and a private sample checked in the target organisation shows at least 95% of members correct.
  2. C# files are listed from `.csproj` compile items (SDK-style and legacy), and types, members, accessibility, partials and generics are extracted with Roslyn from the project file and the target framework's reference assemblies, with no MSBuild or Visual Studio. When references are insufficient the extractor falls back to syntax-only and reports the unresolved-symbol count and the reason. Synthetic C# fixtures pass and the output is deterministic. The S3 record (SPK-03) states the method and decision for local semantic quality measured on the development laptop against a local clone (D-09); which agent runner extracts C# (Ubuntu or Windows, D18) is decided by the Phase 9 trial.
  3. In the cross-stack fixture the scanner places the C++/CLI wrapper type in its own "managed wrapper" lane (the managed-type declarations and `gcroot<>` members listed in R-08).
  4. Every target-specific setting (include/exclude globs, C# projects, macros to blank) is read from `.visualise-diffs.yml`, and the default exclusions (tests opt-in, `*.Designer.cs`, generated files, build output, vendored and `dist/` trees) apply unless the config overrides them.
  5. Every language and file is labelled `semantic`, `syntax-only` or `scanner`; each fallback has a stated reason; files that could not be modelled are listed; C++ is always `syntax-only`; no partial extraction is presented as complete.
**Plans**: 15/15 plans complete in 8 waves. The expected three parallel plans became fifteen: the units share the pipeline, model builder, schema README and config files, so they cannot run as one parallel wave, and each plan is kept to two or three tasks and inside the context budget. 04-14 and 04-15 were split out of 04-04 and 04-07 at revision and kept the next free numbers, so they are listed under the wave they run in.

Plans:
**Wave 1**
- [x] 04-01-PLAN.md — Wave 1: package approvals; `.visualise-diffs.yml` loaded from the base commit with every key validated (R-02, R-05)
- [x] 04-02-PLAN.md — Wave 1: sidecar C++/CLI normalisation and managed type kinds (R-08)
- [x] 04-03-PLAN.md — Wave 1: the S3 record (SPK-03) and the O4 decision written into the planning documents

**Wave 2** *(blocked on Wave 1 completion)*
- [x] 04-04-PLAN.md — Wave 2: the extractor seam with one pipeline entry point, per-language labels (R-09)

**Wave 3** *(blocked on Wave 2 completion)*
- [x] 04-05-PLAN.md — Wave 3: default exclusions and the scope decision; fixtures configured through the file (R-03, R-02)
- [x] 04-06-PLAN.md — Wave 3: association edges for plain fields; unions, typedefs, empty and encoding cases (R-05, R-09)

**Wave 4** *(blocked on Wave 3 completion)*
- [x] 04-07-PLAN.md — Wave 4: C# through Roslyn, syntax-only end to end: minimal project reader, one walker, UTF-8 spans (R-06, R-07, R-09)
- [x] 04-08-PLAN.md — Wave 4: the C++/CLI lane from `.vcxproj` candidates, fail-closed sidecar feature check (R-08, R-09)
- [x] 04-14-PLAN.md — Wave 4: side-coded parse reasons; a one-sided parse failure excludes the path from both models (999.2, R-09)

**Wave 5** *(blocked on Wave 4 completion)*
- [x] 04-15-PLAN.md — Wave 5: C# semantic mode from cached reference packs, unresolved counts, the signature rule (R-06, R-07, R-09)

**Wave 6** *(blocked on Wave 5 completion)*
- [x] 04-09-PLAN.md — Wave 6: C# partial types and every declaration shape, documented (R-06)
- [x] 04-10-PLAN.md — Wave 6: the D-06 project subset and the D-01 touched-project rules (R-06, R-07, R-03)
- [x] 04-11-PLAN.md — Wave 6: hash-pinned reference-pack restore for every supported framework (R-06, R-07)

**Wave 7** *(blocked on Wave 6 completion)*
- [x] 04-12-PLAN.md — Wave 7: unresolved threshold, time budget, C# field associations (R-07, R-09, R-06)

**Wave 8** *(blocked on Wave 7 completion)*
- [x] 04-13-PLAN.md — Wave 8: private run on the local clone: member check and the S3 outcome (SPK-03)

### Phase 5: Differ
**Goal**: Two models become a trustworthy structural diff: every type, member and edge carries a state, renames are matched by a pinned score, and a package-pin bump shows as one node.
**Depends on**: Phase 4
**Requirements**: R-13, R-14, R-15
**Plan units**: U6
**Success Criteria** (what must be TRUE):
  1. Every type, member and edge is tagged `added`, `removed`, `modified`, `renamed` or `unchanged`; a member is `modified` when its signature, type, visibility or static/virtual/override changes, and `body-changed` when a diff hunk overlaps its span and nothing else changed.
  2. A removed type and an added type of the same language and kind are reported as a rename only when their score (0.5 x Jaccard(member names) + 0.2 x same file or git rename pair + 0.2 x same namespace + 0.1 x same base set) is at least 0.6 and each is the other's unique best match; ties are not renamed; members of matched types are renamed when parameter list and return type are identical and the pair is unique; the thresholds are configurable and pinned by the rename fixture.
  3. A changed dependency-package pin, detected by a configured rule, appears as a single `package updated: name old → new` node.
  4. The `diff.json` of all five synthetic fixtures matches its expected file in CI.
**Plans:** 7/9 plans executed

Plans:
**Wave 1**
- [x] 05-01-PLAN.md — CLI body-change tracer and both-side member provenance

**Wave 2** *(blocked on Wave 1 completion)*
- [x] 05-02-PLAN.md — C# base-edge target integrity (W3)
- [x] 05-03-PLAN.md — C++ constructor classification and stable member keys (W4)
- [x] 05-04-PLAN.md — Type rename scoring and base-tree configuration

**Wave 3** *(blocked on Wave 2 completion)*
- [x] 05-05-PLAN.md — Member and edge diff states
- [x] 05-06-PLAN.md — Diff file-presence checks and rename-score prose re-pin

**Wave 4** *(blocked on Wave 3 completion)*
- [x] 05-07-PLAN.md — NuGet and Conan package-pin diffs

**Wave 5** *(blocked on Wave 4 completion)*
- [ ] 05-08-PLAN.md — Owner review and exact matches for all five fixture diffs

**Wave 6** *(blocked on Wave 5 completion)*
- [ ] 05-09-PLAN.md — Strict fixture diff ratchets and CI acceptance

### Phase 6: Node Selector
**Goal**: A diff becomes a bounded, readable node set, or a text table when a diagram would be unreadable.
**Depends on**: Phase 5
**Requirements**: R-18, R-19
**Plan units**: U7
**Success Criteria** (what must be TRUE):
  1. The selection starts with the changed types and adds their 1-hop neighbours (bases, derived types, association targets) marked as greyed context; the total never exceeds 25 nodes, neighbours included; changed types rank first (public API before internal), neighbours by edge count.
  2. Anything dropped is summarised as "+N more changed" or "+N context types".
  3. When changed types exceed 2N, or the Mermaid output would exceed its limits (50,000 characters / 500 edges), the summary degrades to a text table grouped by namespace or project; a 600-type change degrades to text; the node cap always wins and the Mermaid limits are only a hard ceiling.
  4. The selected node sets for the synthetic fixtures match their expected sets.
**Plans**: TBD

### Phase 7: Renderers
**Goal**: The selected nodes are rendered in the format a reviewer will actually see in the PR, and a full report is available offline.
**Depends on**: Phase 6. SPK-01 (owned by Phase 8, a manual run with no code dependency) must be recorded before this phase closes, because S1 confirms the renderer default and the member-tag format; local Mermaid rendering itself is not gated by it.
**Requirements**: R-20, R-21, R-22
**Plan units**: U8
**Success Criteria** (what must be TRUE):
  1. The summary is a Mermaid `classDiagram` with a `classDef` for each type state (`added`, `removed`, `modified`, `renamed`, `context`) and trailing member state tags in the format S1 fixed; the golden summaries for the synthetic fixtures match.
  2. A PNG render (via mermaid-cli) is produced, the default between Mermaid and PNG follows the S1 result, and the config can switch it.
  3. The HTML report opens in a browser with no network access, has no node cap, offers per-language tabs and search, and shows a banner stating the extraction mode.
  4. All five synthetic fixtures are green in CI against their expected summaries (completes ACC-01).
**Input from Phase 2 UAT (2026-11-23)**: in the same offline run, a data member whose type contains parentheses (a `std::function<void()>` field) made `summary.mmd` unparseable; Mermaid read it as a method and its member parser threw. Member text needs escaping for Mermaid, with a fixture for function-typed fields. A `[modified]` tag alone also left the reviewer unable to see what changed (the before and after signatures were only in `diff.json`); the summary or the report should show them.
**Plans**: TBD
**UI hint**: yes

### Phase 8: Publisher
**Goal**: The result reaches reviewers in the PR as one quiet, self-updating thread, the whole flow can be rehearsed without contacting Azure DevOps, and how Azure DevOps renders the summary is known, so the renderer default rests on evidence.
**Depends on**: Phase 7 (S1, the spike owned here, has no code dependency and can run earlier)
**Requirements**: R-24, R-25, R-28, SPK-01
**Plan units**: U9, and S1 (a manual spike, time-boxed to about one day)
**Success Criteria** (what must be TRUE):
  1. Using `System.AccessToken`, the tool posts one PR thread, finds it again by a hidden marker on a later run, updates it in place without recreating it, and links the HTML artifact. Verified manually on a scratch PR, run by the PO or an agent in the target organisation; nothing with target content is posted to Azure DevOps or an external renderer without explicit PO approval.
  2. On a PR with no structural change nothing is posted, and a thread left by an earlier run is updated to say "no structural changes".
  3. Dry-run mode writes the thread body, the PNG and the HTML locally and makes no call to Azure DevOps.
  4. The S1 record in `docs/spikes/S1-mermaid-in-ado-pr.md` is filled in from a manual run of the synthetic sample on a scratch PR (run by the PO or an agent in the target organisation): it says whether `classDiagram` + `classDef` renders in a PR comment and a PR description, O3 is closed, the renderer default is set, and the trailing member-tag format is recorded. The record carries no target identifiers. It is recorded before Phase 7 closes.
**Plans**: TBD

### Phase 9: Pipeline Template and Trial
**Goal**: A target repository can adopt the tool as a separate, advisory pipeline job that never blocks a PR or lengthens its build, and that claim is measured.
**Depends on**: Phase 8; the Phase 9 trial decides the C# runner (D18), informed by the SPK-03 record (Phase 4)
**Requirements**: R-26, R-27, ACC-03
**Plan units**: U10
**Success Criteria** (what must be TRUE):
  1. The pipeline template defines a separate job that never sits on the build's critical path, with the runner chosen from the S3 outcome (Ubuntu by default, Windows as the D18 fallback) and a 20-minute hard timeout.
  2. The job uses `continueOnError: true`; after a crash or timeout the existing thread is untouched and a pipeline warning is raised; the exit code is 0 when published or skipped and 1 on a tool failure.
  3. A `.visualise-diffs.yml` reference and the README let someone adopt the tool in a target repository without reading the source.
  4. A trial on the target PR pipeline, run by the PO or an agent in the target organisation, shows that over 10 consecutive PR runs none extends the PR build's wall-clock and the P90 job time is under 5 minutes. The result is recorded here without target identifiers.
  5. The job runs `vdiff --pr` only when `Build.Reason` is `PullRequest`, so a hand-queued run without PR variables neither fails nor posts (carried from Phase 3 SC3, owner decision 2026-11-26).
  6. The job checks out with full history (`- checkout: self` with `fetchDepth: 0`), or fetches the target branch explicitly, so the merge commit's parents and `origin/<target>` exist on the agent, and a template test asserts it. A depth-1 checkout leaves a shallow clone in which vdiff exits 1 with the no-target-tip message (Phase 3 UAT test 9, gap G-03-9 in `.planning/phases/03-git-layer/03-UAT.md`; owner decision 2026-12-07).
  7. In the trial, a draft PR and a fork PR each exit 0 with `skip.json` and post no thread, and the job maps the job token into the vdiff step's environment as `SYSTEM_ACCESSTOKEN`, without which PR mode exits 1 with the missing-token message (Phase 3 UAT test 7; owner decision 2026-12-13).
**Plans**: TBD

## Progress

**Execution Order:**
Phases execute in numeric order: 1 → 2 → 3 → 4 → 5 → 6 → 7 → 8 → 9. Phase 1 (the offline
tracer) comes first and Phase 2 depends on it. S1 (Phase 8) and S3 (Phase 4) are decision
records, not code. S1 has no code dependency and can run whenever the PO or an agent in the
target organisation is available; it must be recorded before Phase 7 closes. S3 was reframed when O4 was decided (2026-12-08). The gates are listed in the Overview.

| Phase | Plans Complete | Status | Completed |
|-------|----------------|--------|-----------|
| 1. Offline Tracer | 18/18 | Complete    | 2026-11-19 |
| 2. Model Contract and Fixture Harness | 13/13 | Complete    | 2026-11-24 |
| 3. Git Layer | 14/14 | Complete    | 2026-12-13 |
| 4. Extractors | 15/15 | Complete    | 2026-12-12 |
| 5. Differ | 7/9 | In Progress | - |
| 6. Node Selector | 0/TBD | Not started | - |
| 7. Renderers | 0/TBD | Not started | - |
| 8. Publisher | 0/TBD | Not started | - |
| 9. Pipeline Template and Trial | 0/TBD | Not started | - |

## Backlog

### Phase 999.1: Follow-up — Phase 01 deferred UAT follow-up: Test 10 (BACKLOG)

**Goal:** Resolve the UAT checkpoint deferred during Phase 01 verification
**Source phase:** 01
**Deferred at:** 2026-11-19 during /gsd-verify-work 01 session completion
**Follow-ups:**
- [x] Test 10: Off-Windows test portability, found in the test 10 runs (not a product defect): (1) TraceRunScriptTests.A_core_fsmonitor_hook_is_never_run_by_the_script and RepoUnchangedMatrixTests.A_core_fsmonitor_hook_is_never_run_by_a_vdiff_run_or_by_the_snapshot write the hook without the execute bit, so their positive control fails on Linux and macOS and C47 is unverified off Windows (set File.SetUnixFileMode on the hook when not on Windows); (2) GitObjectReaderTests.ToplevelOrGitDir_* fail on macOS because SamePath (GitObjectReaderTests.cs:38) does not resolve /var to /private/var (deferred 2026-11-19) Closed in Phase 2 by plan 02-04 (D-11).

### Phase 999.2: Follow-up — Phase 03 deferred UAT follow-up: Test 4 (BACKLOG)

**Goal:** Resolve the UAT checkpoint deferred during Phase 03 verification
**Source phase:** 03
**Deferred at:** 2026-12-02 during /gsd-verify-work 03 session completion
**Follow-ups:**
- [x] Test 4: Sidecar parse-timeout/parse-error entries stay one-sided (ModelBuilder.cs:34-39), so a type in a file the sidecar gives up on at one commit can read as added or removed. Extend the one-side exclusion to sidecar failures. Target phase 4 or 5. (deferred 2026-11-30) Closed in Phase 4 by plan 04-14.

### Phase 999.3: Follow-up — Phase 03 deferred UAT follow-up: Test 13 (BACKLOG)

**Goal:** Resolve the UAT checkpoint deferred during Phase 03 verification
**Source phase:** 03
**Deferred at:** 2026-12-02 during /gsd-verify-work 03 session completion
**Follow-ups:**
- [ ] Test 13: WR-02: TreeExporter.cs:521-547 turns any IOException (disk full, sharing violation) into a path-invalid-on-os skip and exits 0. Matches 03-05 truth 2 as written. Let disk-full fail the run in a later hardening pass. (deferred 2026-11-30)

### Phase 999.4: Follow-up — Phase 03 deferred UAT follow-up: Test 17 (BACKLOG)

**Goal:** Resolve the UAT checkpoint deferred during Phase 03 verification
**Source phase:** 03
**Deferred at:** 2026-12-13 during /gsd-verify-work 03 session completion
**Follow-ups:**
- [ ] Test 17: The reference-pack cache root (VDIFF_REFPACK_CACHE, ReferencePacks.cs:178-190) is the only write root not checked by FindRefusal (CliApp.cs:394-410), and a relative value resolves against the working directory, normally the checked-out repository in a pipeline. Refuse a relative cache path and one inside the analysed repository or a protected directory, using the same judge as --out. (deferred 2026-12-13)
