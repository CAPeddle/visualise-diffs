---
schema: ce-handoff/v1
created_at: 2026-12-08T22:31:51Z
cwd: C:\projects\personal\visualise-diffs
repo: visualise-diffs
branch: ccr-c12d6a45-a0eke4
head: a62da16 (before this handoff's commit)
resume_focus: Handle the gsd-planner return for Phase 4 (step 9 of plan-phase), then run the gsd-plan-checker loop and commit the plans.
keywords: [phase-04, extractors, plan-phase, gsd-planner, plan-checker, roslyn, cpp-cli, association-edges]
tags: [D-11, D-13, O4, SPK-03, R-02, R-03, R-05, R-06, R-07, R-08, R-09, 999.2]
---

# Phase 4 plan-phase: planner subagent running

## Re-anchor first

`cd C:\projects\personal\visualise-diffs` (standalone repo under `C:\projects\personal`).

| Repo | Branch | HEAD | Dirty |
|---|---|---|---|
| `C:\projects\personal\visualise-diffs` | `ccr-c12d6a45-a0eke4` | a62da16 before this handoff | clean when written. The planner may since have added untracked `.planning/phases/04-extractors/04-NN-PLAN.md` files; these are expected. Unpushed; the owner pushes via CAPeddle. |
| `C:\Users\cpeddle\.claude` | dot-claude | memory commit 0dd9d75 | clean for this project's memory |
| `C:\projects\shared-copilot` | `main` | level with origin | an interim handoff from 2026-12-08 21:57 is already on origin |

## Volatile state

- **Skill in progress:** `/gsd-plan-phase 4 . Use subagents`. The owner said "Use subagents", so every role runs as its own Agent. Workflow: `~/.claude/gsd-core/workflows/plan-phase.md`.
  - Done: init; research (commit 5e68ea8); VALIDATION.md (ea88f82); pattern map (a62da16); spec-less edge probe; planner spawned.
  - At: **step 8 is running, step 9 (handle the planner return) is next.**
- **Background agent:** `gsd-planner` (opus), description "Plan Phase 4", run in background.
  - It writes `.planning/phases/04-extractors/04-NN-PLAN.md` and does **not** commit.
  - It returns one marker: `## PLANNING COMPLETE`, `## PHASE SPLIT RECOMMENDED`, `## ⚠ Source Audit: Unplanned Items Found`, `## CHECKPOINT REACHED` or `## PLANNING INCONCLUSIVE`.
  - If its notification never arrives (compacted or restarted), apply the step 9a filesystem fallback: count the PLAN files with `node ~/.claude/gsd-core/bin/gsd-tools.cjs query find-phase 4`. If there are any, offer the owner Accept, Retry or Stop.
- **Next steps after the return** (read plan-phase.md from line 1002 onward):
  - §10: spawn `gsd-plan-checker` (model haiku, per the init JSON).
  - §11/§12: revision loop, up to 3 rounds, re-spawning the planner with the checker's issues.
  - §13: requirements coverage gate (every ID in a plan's `requirements`); §13a: decision coverage gate (D-01..D-13).
  - §13b: STATE.md; §13c: ROADMAP wave annotations; §13d: commit the plans, after running the public-diff guard first.
  - §13e: plan:post hooks; §14: final status; §15: auto-advance (off).
- **Planner prompt inputs, if it has to be re-run:**
  - Required reading: STATE, ROADMAP, REQUIREMENTS, 04-CONTEXT, 04-RESEARCH, 04-PATTERNS, 04-VALIDATION.
  - Contributions: security (ASVS level 1, block on high), a threat_model per plan; the assumption-delta note, an identity question for TracerPipeline/ModelBuilder in the foundation plan.
  - Modes: TRACER_MODE true; REVERSIBILITY_GATES true; MVP false; granularity standard.
  - Spec-less fallback: EDGE_ABSENT=1, PROHIB_ABSENT=1. The edge coverage JSON was in the session scratchpad (`...\scratchpad\coverage.json`: 18 applicable, 0 resolved, 2 unclassified), which can be cleaned at any time. To regenerate it, build the requirements JSON from the `**R-xx**:` lines in REQUIREMENTS.md and run `node ~/.claude/gsd-core/bin/lib/edge-probe.cjs <reqs.json>`.
  - The planner was told to add a checkpoint:human-verify before the first NuGet install, and to choose whether to put a foundation plan first, recording why if it departs from the roadmap's three parallel plans.

## Owner decisions this session (2026-12-08, quoted)

- O4: "Can run on this machine". The C# first pass runs on this laptop. This is in memory and in 04-CONTEXT.
- "No need for exact test counts, as long as all tests are run."
- Discuss-phase answers D-01..D-12. All are recorded in `.planning/phases/04-extractors/04-CONTEXT.md` (04d26c2).
- After research, the owner chose:
  - "Follow the golden": D-11 amended. An association edge is emitted only to a resolved, modelled target; an unresolved target such as `System::Object` gets no edge.
  - "Phase 4, all languages": new D-13. Plain-field association edges in C++, C# and C++/CLI are emitted in Phase 4.
  - Both are in 04-CONTEXT (5e68ea8).
- My call, not the owner's: to research before planning (the research prompt was skipped).

## Research findings that matter for the plan check

These come from `04-RESEARCH.md` and the subagent report.
- **D-12:** raw tree-sitter loses every `ref class`. A length-preserving normaliser is required, and signatures are cut from the original bytes.
- **C# identity:** comes from one syntax walker in both modes. Semantics add only the base `to`, the unresolved count and association targets.
- **Roslyn 5.0.0** was tested on net10.0 against Microsoft.NETCore.App.Ref 10.0.15. Reference packs are fetched over plain HTTPS from the nuget.org flat container with a SHA-512 pin. Filter non-managed DLLs with `PEReader.HasMetadata`.
- **D-08:** the share is declaration-level type references that bind to error types. The proposed default is 0.25 [ASSUMED]. Mode is decided per project from both sides.
- **Config:** can only be read after the base export, so ScopeFilter construction moves into `TracerPipeline.Run`. A config that is listed but not exported exits 1.
- **999.2:** needs two passes, plus updates to the ExclusionReasons comment and the ModelDifferTests theory. ModelBuilder's id counting must be keyed by language. WR-06 (trailing LF) must not be copied into the config path.

## Resume point

Wait for, or check, the planner's return, then continue at plan-phase §9. Do not start the checker until the planner has returned.

## Earlier handoffs

- `docs/handoffs/2026-12-08-1646-phase-04-discuss-answered-write-context.md`: superseded. The discussion is done.
- shared-copilot `docs/handoffs/2026-12-08-2157-visualise-diffs-phase-04-plan-phase-researching.md`: superseded. Research is done and committed.

## Standing constraints

- Run `bash C:/projects/shared-copilot/docs/investigations/visualise-diffs/scripts/check-public-diff.sh --cached` before every commit. No target names, identifiers or target-measured figures (D15).
- Do not push this repo. Use `C:\Users\cpeddle\AppData\Local\Python\bin\python.exe` if Python is needed.
