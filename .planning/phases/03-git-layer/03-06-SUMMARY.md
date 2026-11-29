---
phase: 03-git-layer
plan: 06
subsystem: git-layer
tags: [git, shallow-clone, partial-clone, blob-none, tree-zero, no-fetch, csharp]

requires:
  - phase: 03-git-layer
    provides: TreeExporter.IncompleteCloneMessage and the BAD-size and ls-tree mappings (03-01), SyntheticRepo CloneBare and CloneShallow (03-03)
provides:
  - "GitObjectReader.IsShallow() and GitObjectReader.ShallowCloneMessage"
  - "ResolveCommit names the fix (a full clone, fetchDepth: 0) when the commit is missing from a shallow clone"
  - "IncompleteCloneTests: blob:none, tree:0, damaged out-of-scope and shallow runs, each proving nothing is fetched"
affects: [03-08, 03-09]

tech-stack:
  added: []
  patterns:
    - "an incomplete clone is exit 1 with one fixed message that names the fix; the run never fetches"
    - "no-fetch proved by recording the missing object ids before a run and asserting the same list after"

key-files:
  created:
    - tests/Vdiff.Tests/Git/IncompleteCloneTests.cs
  modified:
    - src/Vdiff.Core/Git/GitObjectReader.cs
    - tests/Vdiff.Tests/GitObjectReaderTests.cs

key-decisions:
  - "The tree:0 case needed no production change: 03-01's ls-tree failure mapping already gives the full-clone message, and the test confirms it"
  - "IsShallow runs after a failed rev-parse in ResolveCommit, so a full repository pays no extra git call on the success path"
  - "The tests build their clones only with the 03-03 helpers; the snapshot, sandbox and out-directory assertions use the existing RepoSnapshot and CliHooks.TreesParent"

requirements-completed: [R-01]

coverage:
  - id: D1
    description: "A blob:none partial clone exits 1 with the full-clone message, writes nothing, leaves no exported tree, and fetches nothing (every missing blob is still missing)"
    requirement: R-01
    verification:
      - kind: integration
        ref: "tests/Vdiff.Tests/Git/IncompleteCloneTests.cs#A_blob_none_partial_clone_fails_with_the_full_clone_message_and_fetches_nothing"
        status: pass
    human_judgment: false
  - id: D2
    description: "A missing object fails the run even when the file is out of scope and unchanged; a tree:0 clone fails with the same message"
    requirement: R-01
    verification:
      - kind: integration
        ref: "tests/Vdiff.Tests/Git/IncompleteCloneTests.cs#A_missing_object_for_an_unchanged_out_of_scope_file_fails_the_run_too"
        status: pass
      - kind: integration
        ref: "tests/Vdiff.Tests/Git/IncompleteCloneTests.cs#A_tree_zero_partial_clone_with_missing_trees_fails_with_the_full_clone_message_and_fetches_nothing"
        status: pass
    human_judgment: false
  - id: D3
    description: "In a shallow clone a commit that is not present gives exit 1 with a message that says the clone is shallow, that vdiff never fetches, and names fetchDepth: 0; a full repository keeps the does-not-name-a-commit message"
    requirement: R-01
    verification:
      - kind: integration
        ref: "tests/Vdiff.Tests/Git/IncompleteCloneTests.cs#A_shallow_clone_missing_the_base_commit_fails_with_the_message_that_names_the_fix"
        status: pass
      - kind: integration
        ref: "tests/Vdiff.Tests/Git/IncompleteCloneTests.cs#An_unknown_commit_id_in_a_full_repository_still_gives_the_does_not_name_a_commit_message"
        status: pass
      - kind: unit
        ref: "tests/Vdiff.Tests/GitObjectReaderTests.cs#IsShallow_is_false_for_a_normal_repository_and_true_for_a_depth_one_clone"
        status: pass
      - kind: unit
        ref: "tests/Vdiff.Tests/GitObjectReaderTests.cs#The_incomplete_clone_messages_name_the_fix_and_stay_short_and_fixed"
        status: pass
    human_judgment: false
  - id: D4
    description: "No git command that can reach a remote is ever run, and no credentials are needed (prohibition: MUST NOT fetch, lazy-fetch or contact any remote)"
    requirement: R-01
    verification:
      - kind: integration
        ref: "tests/Vdiff.Tests/Git/IncompleteCloneTests.cs (whole class, 5 tests: missing ids unchanged after each run)"
        status: pass
    human_judgment: true
    rationale: "The plan marks this prohibition judgment tier: the tests show no object was fetched in the four shapes tried, but 'never contacts a remote' over every code path is a reviewer's reading of the git calls (local plumbing with GIT_NO_LAZY_FETCH=1)."

duration: not measured (start time not captured as a number; the full suite alone took about 20 min)
completed: 2026-11-29
status: complete
actuals:
  tokens: 3000
  tasks: 2
  commits: 2
plan_head_before: 6fb20335bc61185c6343bbc3efc06c0816e2dc77
plan_head_after: 895656acb6c53d06a1045c091c47c0a3831f9cfa
commits: 2
---

# Phase 3 Plan 06: Incomplete clones fail with the fix named Summary

**A shallow clone that lacks a commit now exits 1 with a message naming a full clone and `fetchDepth: 0`, and blob:none, tree:0 and damaged clones are proved to exit 1 with the full-clone message while every missing object stays missing: the tool never fetches.**

## Performance

- **Duration:** not measured
- **Tasks:** 2 of 2
- **Files:** 3 (1 new, 2 edited), as the plan's `files_modified` states

## Accomplishments

- `GitObjectReader.ShallowCloneMessage` (a fixed constant, no id or path in it) and `IsShallow()` (`rev-parse --is-shallow-repository`, `true` or `false`, anything else is a failure). `ResolveCommit` throws the shallow message when rev-parse finds no commit and the repository is shallow, the existing message otherwise. The class doc comment now says the reader never fetches.
- `IncompleteCloneTests` (5 tests, `Category=Git`, `[Collection("sidecar")]`): a `blob:none` bare clone, a `tree:0` bare clone, a full repository with one unchanged out-of-scope loose object deleted, a depth-1 clone whose `--base` is the parent, and a full repository with an unknown id. Each failing run is checked for exit 1, stderr exactly `vdiff: <message>` plus LF, nothing under `--out`, an empty trees sandbox, and an unchanged `RepoSnapshot`. The blob:none and tree:0 runs also check that the list of missing ids (blobs, or the two commit trees) is the same after the run as before.
- `GitObjectReaderTests` gained 3 cases: `IsShallow` false and true, and a two-case theory pinning both messages (contain `never fetch` and `fetchDepth: 0`, no `{`, under 200 characters).

## Task Commits

1. **Task 1 (tracer): partial, damaged and shallow clones fail with the fix named** - `6de185e` (feat). The shallow test failed first (stderr was the does-not-name-a-commit message) and passed after `IsShallow`; the other three cases passed on 03-01's mappings.
2. **Task 2: tree:0, the shallow check itself, the wording** - `895656a` (test)

**Plan metadata:** the commit holding this SUMMARY.

## Verification

- Task 1 filter: `IncompleteCloneTests` 4 passed, 0 failed (the fifth, tree:0, is task 2's).
- Task 2 filter (`IncompleteCloneTests` and `GitObjectReaderTests`): 67 passed, 0 failed. Per class: IncompleteCloneTests 5, GitObjectReaderTests 62 (59 before plus the 3 cases this task adds, as its acceptance criterion requires).
- Full suite: `dotnet test vdiff.sln -c Release --filter "Category!=MermaidCli"` **Passed 1048, Failed 0, Total 1048** (18 m 5 s). Baseline 1040; this plan adds 8 (5 + 3), so 1048 is expected. Plan 03-05 runs in a parallel worktree and its tests are not in this tree.
- `cargo test --locked --manifest-path extractors/cpp-ts/Cargo.toml`: 105 passed, 0 failed.
- Acceptance greps: `ShallowCloneMessage` 3 in GitObjectReader.cs (at least 2), `is-shallow-repository` 1 (the flag is a constant used by the argument list and the failure label), `fetchDepth: 0` 1, `tree:0` in the test file at least 1, `IsShallow` in GitObjectReaderTests at least 2. No tracked bin/obj files. The target-name guard printed `clean` before both commits.
- The build and test runs were made directly in this agent rather than through a subagent, because this run's tool set has no agent dispatch; only summary lines were read.

## Deviations from Plan

None - plan executed as written. The tree:0 case needed no production change, as the plan expected.

Two small implementation choices inside the plan's latitude: the `--is-shallow-repository` flag is held in a private constant so the acceptance grep for the literal counts exactly one, and the test helper takes its `RepoSnapshot` inside `AssertRefusedWith`, after the trees sandbox directory is created, because a snapshot taken before the sandbox exists sees the new directory as a change.

## Known Stubs

None.

## Threat Flags

None. The plan adds a local `rev-parse` question and tests; no new network, auth or file surface.

## Self-Check: PASSED
