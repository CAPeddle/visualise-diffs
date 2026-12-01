---
phase: "3"
slug: "git-layer"
status: verified
# threats_open = count of OPEN threats at or above workflow.security_block_on severity (the blocking gate)
threats_open: 0
asvs_level: 1
created: "2026-12-01"
---

# Phase 3 — Security

> Per-phase security contract: threat register, accepted risks, and audit trail.
> Built by /gsd-secure-phase 03 (State B) from the `<threat_model>` blocks of 03-01 to 03-13 and the SUMMARY threat flags (all "None"). Verified at HEAD 5b2826c by gsd-security-auditor, ASVS L1 (read and grep depth, file:line evidence). The test suite was not re-run for this audit; pass status is from the 03-13 full-suite run (1393/1393).

---

## Trust Boundaries

| Boundary | Description | Data Crossing |
|----------|-------------|---------------|
| Analysed repository objects → local file system (03-01, 03-05) | Tree entry names and blob bytes from an untrusted commit become files under a temp directory | Path strings, blob bytes, file modes |
| Operator/agent temp location → analysed repository (03-01, 03-08) | The tree directory (also `Agent.TempDirectory` in PR mode) must never land inside the work tree, git directory or a protected directory | Directory path, created directories and files |
| Exported target source → anyone with temp-directory access (03-01) | Private target source sits on disk while the run lasts, and after it with `--keep-trees` | Source file contents |
| vdiff process environment → child processes (03-03, 03-09) | Whatever vdiff inherits, including the job token, reaches git and the C++ sidecar unless removed | `SYSTEM_ACCESSTOKEN`, `AZURE_DEVOPS_EXT_PAT`, locale and `GIT_*` variables |
| Git's localised stderr → vdiff's parser (03-03) | Text in the agent's locale is read to detect the rename limit | stderr text |
| Analysed commit content and attributes → git's diff output (03-04) | A commit can carry `.gitattributes` and author-chosen file names | Raw `-z` records, patch text |
| User/agent git configuration → the comparison (03-04) | `diff.renames`, `diff.renameLimit`, attribute files and drivers could change what is compared | Config values, attribute and textconv settings |
| Tree size → agent disk and job time (03-05) | An unbounded tree can exhaust disk or the 20-minute limit | Entry count, byte totals |
| Analysed clone → its promisor remote (03-06) | A partial clone can lazy-fetch missing objects over the network into `.git` | Object fetches |
| Damaged or partial clone → comparison result (03-06) | Missing objects can silently change what is compared | Object presence, error messages |
| Analysis result → reviewer (03-07) | A false added or removed type misleads the PR reviewer | Model and diff JSON, warning text |
| Public how-to → private runs (03-07) | The recipe tells operators what happens to target source on their machine | Documentation text |
| Pipeline variables → git arguments (03-08, 03-10, 03-12) | Branch names and commit ids from the environment become git arguments | `System.PullRequest.*`, `Build.SourceVersion` |
| Pipeline variables → log and error text (03-08, 03-12) | A value echoed into a message could inject lines or leak an identifier | Message strings |
| vdiff → Azure DevOps REST API (03-09) | The job token crosses the network to the collection URI | Bearer token, one GET, JSON response |
| Pipeline variables → request URI (03-09) | Host and path segments come from the environment | Collection URI, project/repository GUIDs, PR id |
| REST response → skip decision (03-09) | A broken or attacker-influenced response decides whether the PR is analysed | Status, content type, `pullRequestId`, `isDraft`, `forkSource` |
| Fork PR content → the job (03-09) | A fork PR is untrusted and must not get the token used on its behalf | `IsFork` flag, fork-source signal |
| Fetched origin ref → comparison base (03-10) | When the merge commit is absent, `refs/remotes/origin/<target>` decides the base | Commit id of the target tip |
| Earlier `--out` contents → new run (03-11) | Files left by an earlier run, or planted in a reused directory, sit under the fixed names the run removes | Fixed-name output files, links |
| `--out` → its consumers, Phases 8 and 9 (03-11) | Consumers read `skip.json` to decide whether a run was skipped | `skip.json` and run outputs |
| PR checkout (current directory) → process start (03-13) | In a PR build the current directory is the author's checkout | Executable lookup for `git` |
| Process PATH → process start (03-13) | PATH decides which git runs | PATH entries |
| Frozen contracts → later phases (03-02) | A contract change ripples to goldens, fixtures and the Phase 8 and 9 readers | JSON schemas, `skip.json` and run-meta shapes |
| Agent → owner's decision (03-02) | A one-way contract shape must not be chosen without the owner | Contract-review answer |

---

## Threat Register

| Threat ID | Category | Component | Severity | Disposition | Mitigation | Status |
|-----------|----------|-----------|----------|-------------|------------|--------|
| T-03-01 | Information disclosure | TreeWorkspace lifetime | high | mitigate | Workspace finished in `finally` and deleted with retry; only `--keep-trees` keeps it, and prints the path (`CliApp.cs:253-263`, `TreeWorkspace.cs:62-112`; `TreeExportTests.cs:545,626`, `TreeLocationTests.cs:155,184`) | closed |
| T-03-02 | Elevation of privilege | tree root location | high | mitigate | `RefuseUnsafeTreeRoot` runs the `--out` judges; `HeldDirectory.Create` re-judges the held final path (`CliApp.cs:192-197,359-399`, `HeldDirectory.cs:137-168`; `TreeLocationTests.cs:75-133`) | closed |
| T-03-03 | Tampering | TreeExporter path handling | high | mitigate | `.`, `..`, empty and `.git` components rejected; root-prefix assertion; `CreateNew`; no link created (`PathRules.cs:22-36`, `TreeExporter.cs:371-400,508-518`; `TreeExportTests.cs:226,264`) | closed |
| T-03-04 | Tampering | export bytes | medium | mitigate | Content from `cat-file --batch` only; no filter, eol or `export-ignore` (`TreeExporter.cs:438,496-547`; `TreeExportTests.cs:144`) | closed |
| T-03-05 | Denial of service | export of a huge tree | medium | mitigate | 4 MiB per file, chunked reads under BoundedProcess limits (`TreeExporter.cs:29,399-437`, `BoundedProcess.cs:113-185`) | closed |
| T-03-06 | Elevation of privilege | contract shapes decided without the owner | high | mitigate | Blocking-human decision checkpoint; later tasks gated on `contract-review:` line (`03-02-PLAN.md:118,159`; `03-02-SUMMARY.md:49`) | closed |
| T-03-07 | Tampering | schema drift after the freeze | medium | mitigate | `SchemaFreezeTests` pins all four schema files by SHA-256 (`SchemaFreezeTests.cs:16-51`) | closed |
| T-03-08 | Information disclosure | GitCommand.BuildEnvironment | high | mitigate | `SYSTEM_ACCESSTOKEN` and `AZURE_DEVOPS_EXT_PAT` removed from every git child (`BoundedProcess.cs:261-347,432-433`; `ChildEnvironmentTests.cs:33-41`) | closed |
| T-03-09 | Information disclosure | CppSidecar.Extract | high | mitigate | Sidecar receives `ChildEnvironment.Inherited()` (`CppSidecar.cs:273`; `ChildEnvironmentTests.cs:77-103`) | closed |
| T-03-10 | Tampering | rename-limit detection on localised stderr | low | mitigate | `LC_ALL=C`, `LANGUAGE` removed (`BoundedProcess.cs:341-342`; `ChildEnvironmentTests.cs:44-50`) | closed |
| T-03-11 | Tampering | rename and hunk computation | medium | mitigate | Explicit `-M50%`, `-l`, `--text --no-textconv --no-ext-diff --no-color --diff-algorithm=myers` (`GitObjectReader.cs:115-134,505-516`; `HunkTests.cs:191,364-418`) | closed |
| T-03-12 | Tampering | patch header parsing | medium | mitigate | Paths from raw `-z` records only; hunks joined by blob ids (`GitObjectReader.cs:387-463,528-575`; `HunkTests.cs:116`) | closed |
| T-03-13 | Denial of service | hunk output size and time | low | mitigate | 256 MiB stdout cap, 5-minute timeout; breach is exit 1 (`GitObjectReader.cs:80,353-374`) | closed |
| T-03-14 | Tampering | PathRules / TreeExporter | high | mitigate | Per-component rules reject traversal and `.git` aliases on every OS; root-prefix assertion; no write through a link (`PathRules.cs:22-72`, `TreeExporter.cs:378-392,508-512`; `TreeExportTests.cs:264-292`) | closed |
| T-03-15 | Tampering | case-collision overwrite | medium | mitigate | `OrdinalIgnoreCase` collisions at plan time; `CreateNew`. NFC element amended by D-26 (see Accepted Risks) (`TreeExporter.cs:227-243,518`; `TreeExportTests.cs:294,312,341`) | closed |
| T-03-16 | Denial of service | export size | medium | mitigate | 1 GiB and 200,000 files per side, tiered (`TreeExporter.cs:26-27,247-264`, `TracerPipeline.cs:63-64`) | closed |
| T-03-17 | Tampering | lazy fetch into the analysed repository | high | mitigate | `GIT_NO_LAZY_FETCH=1` on every git child, git ≥ 2.45, plumbing only (`BoundedProcess.cs:345`, `GitObjectReader.cs:11,33-41,90-96`; `IncompleteCloneTests.cs:86,102,118`) | closed |
| T-03-18 | Repudiation | wrong result from an incomplete clone | high | mitigate | BAD size, `missing` header or unreadable tree → exit 1 with fixed message; shallow names `fetchDepth: 0`; no partial output (`TreeExporter.cs:141-144,188-191,462-465`, `ComparisonResolver.cs:60,66`; `IncompleteCloneTests.cs:134`) | closed |
| T-03-19 | Spoofing | analysis result for an unreadable side | high | mitigate | `Exclusions.Build` excludes unreadable changes and rename partners from both models; fixed warning (`Exclusions.cs:31,99-120`, `TracerPipeline.cs:74-100`; `UnreadableSideTests.cs`) | closed |
| T-03-20 | Information disclosure | private-fixture recipe | medium | mitigate | How-to states the temp copy and deletion, warns on `--keep-trees` (`docs/how-to/private-fixtures.md:32-37`) | closed |
| T-03-21 | Tampering | PrContext / GitObjectReader | high | mitigate | Shape checks on every variable; `ValidateCommitInput` + prefix check; `--end-of-options` on revision lookups; argument arrays only. Target-branch regex superseded by T-03-34 (`PrContext.cs:82-123,214`, `GitObjectReader.cs:103-107,142-175,221,337,689-695`, `BoundedProcess.cs:47-50`) | closed |
| T-03-22 | Tampering | log and error text | medium | mitigate | Fixed messages name the variable, never its value (`PrContext.cs:70-72,211-212`; `PrContextTests.cs:145`) | closed |
| T-03-23 | Tampering | wrong comparison base | high | mitigate | Second parent verified before the first; else origin ref; else exit 1; shallow fails (`ComparisonResolver.cs:54-67`, `GitObjectReader.cs:218-263`) | closed |
| T-03-24 | Elevation of privilege | tree root under Agent.TempDirectory | medium | mitigate | Same judges as offline (`CliApp.cs:192-197`; `PrAnalysisTests.cs:210-226`) | closed |
| T-03-25 | Information disclosure | token sent to a forged or redirected host | high | mitigate | https-only collection URI, no userinfo/query/fragment; GUID ids; `AllowAutoRedirect=false`; fork check first (`PrContext.cs:130-166`, `AdoPullRequestClient.cs:45-46,87-91`, `CliApp.cs:147-172`; `DraftLookupTests.cs:146,163`) | closed |
| T-03-26 | Information disclosure | token in logs, files, messages or records | high | mitigate | Token never a record member or formatted; marker tests scan stdout, stderr and outputs (`AdoPullRequestClient.cs:39-42,80,95-99`, `CliApp.cs:249-252`; `DraftLookupTests.cs:275,293-323`) | closed |
| T-03-27 | Elevation of privilege | lookup failure treated as not-draft | high | mitigate | Only 200 + JSON + matching id + boolean/absent `isDraft` continue; else exit 1 (`AdoPullRequestClient.cs:87-151`; `DraftLookupTests.cs:235`) | closed |
| T-03-28 | Denial of service | slow or huge response | low | mitigate | 30-second timeout, 2 MiB cap, no retry (`AdoPullRequestClient.cs:26,29,77-78,115-118`) | closed |
| T-03-29 | Information disclosure | token left in the process environment | medium | mitigate | Read once and cleared before the first child; `ChildEnvironment` strips it again (`CliApp.cs:125-139`; `DraftLookupTests.cs:329-365`) | closed |
| T-03-30 | Tampering | ComparisonResolver / TryResolveCommit | high | mitigate | Only `rev-parse --verify --quiet` exit 1 (not a valid object name) or empty output is an absent commit; any other exit throws `Failure("rev-parse", result)` and the run exits 1 with git's message, never the origin fallback (`GitObjectReader.cs:159-192`, `ComparisonResolver.cs:54`; `PrAnalysisTests.A_merge_commit_that_git_cannot_read_fails_the_run_with_gits_message_and_does_not_fall_back_to_the_origin_ref`, `MergeBaseTests.A_merge_commit_git_cannot_read_fails_with_gits_message_even_with_an_origin_ref`, three `GitObjectReaderTests.TryResolveCommit_*` facts). Validation, `--end-of-options`, `^{commit}` and the shadowed-abbreviation throw unchanged. Reopened on code review WR-06, closed by plan 03-14. | closed |
| T-03-31 | Tampering | comparison base when the merge commit is absent | medium | accept | Base follows `origin/<target>`, not pinned across re-runs (AR-03-01) | closed |
| T-03-32 | Tampering | OutputWriter.RemoveIfPresent | medium | mitigate | Fixed names only, inside the held directory; `File.Delete` never follows a link; a directory at a fixed name → exit 1 (`OutputWriter.cs:15-24,80-121`, `CliApp.cs:220-222,279-286`; `PrSkipTests.cs:154`) | closed |
| T-03-33 | Repudiation | stale skip.json read by a consumer | medium | mitigate | Each mode removes the other mode's files; exit-1 residual documented (AR-03-04) (`OutputWriter.cs:75-78,89,115-118`; `PrSkipTests.cs:131,202`) | closed |
| T-03-34 | Tampering | IsValidBranchName | high | mitigate | git's branch-name rules in one function used by `PrContext` and `ResolveRemoteBranch`; single argv element after `--end-of-options` with fixed prefix (`GitObjectReader.cs:265,277-341`, `PrContext.cs:207-209`; `PrContextTests.cs:57-61,185`, `MergeBaseTests.cs:164,184`) | closed |
| T-03-35 | Information disclosure | messages naming the target branch | medium | mitigate | Messages name the variable, not the value (`PrContext.cs:105-108,211-212`, `GitObjectReader.cs:333`; `PrContextTests.cs:145`) | closed |
| T-03-36 | Elevation of privilege | GitCommand.Executable | high | mitigate | git resolved once from PATH's fully qualified entries, skipping empty, relative, `.` and current-directory entries; every `src` call site uses `GitCommand.Start` (`BoundedProcess.cs:357-433`; `GitExecutableTests.cs:43-83,145-183`) | closed |
| T-03-37 | Elevation of privilege | PATH itself | low | accept | PATH is set by the agent or operator, not the PR (AR-03-02) | closed |
| T-03-38 | Information disclosure | GitObjectReader.Failure text on the merge-commit lookup | low | accept | git's stderr tail in the exit-1 line can name the repository path or an object id (AR-03-06) | closed |
| T-03-SC | Tampering | npm/pip/cargo/NuGet installs (03-01 to 03-13) | low | accept | No plan installs a package (AR-03-03) | closed |

*Status: open · closed · open — below high threshold (non-blocking)*
*Severity: critical > high > medium > low — only open threats at or above workflow.security_block_on (high) count toward threats_open*
*Disposition: mitigate (implementation required) · accept (documented risk) · transfer (third-party)*

---

## Accepted Risks Log

| Risk ID | Threat Ref | Rationale | Accepted By | Date |
|---------|------------|-----------|-------------|------|
| AR-03-01 | T-03-31 | When the merge commit is absent, the base follows `origin/<target>` and is not pinned across re-runs of one build; the same source the reversed-merge fallback already uses. Recorded in D-17 and the `ComparisonResolver` class comment. | owner (UAT test 11) | 2026-11-30 |
| AR-03-02 | T-03-37 | Whoever controls PATH controls every process of the job, and PATH is set by the agent or operator, not the PR. Off Windows an execute-bit check mirrors `execvp` (`BoundedProcess.cs:423-424`). | plan 03-13 threat register | 2026-11-30 |
| AR-03-03 | T-03-SC | No Phase 03 plan installs a package; no `*.csproj` package reference changed in Phase 03. | plans 03-01 to 03-13 threat registers | 2026-11-30 |
| AR-03-04 | T-03-33 (residual) | A run that exits 1 leaves `--out` untouched (T-01-28), so a stale `skip.json` can survive a failed run. Consumers read the exit code first and `skip.json` only on exit 0 (`OutputWriter.cs:75-78`, `03-11-SUMMARY.md`). | plan 03-11 | 2026-11-30 |
| AR-03-05 | T-03-15 (amendment) | NFC/NFD spellings of one name are not detected at plan time (D-26; `Normalize(FormC)` is a no-op under InvariantGlobalization). `CreateNew` prevents overwrite; the second write is reported as `path-invalid-on-os`. | owner (D-26) | 2026-11-27 |
| AR-03-06 | T-03-38 | git's stderr tail (at most 500 characters, C locale) in the exit-1 line can carry the repository path or an object id into the job log. It is the same Failure text IsShallow, ParentsOf, MergeBases and Locate already print; the job log already shows Build.SourceVersion and the checkout path; nothing reaches --out or a committed file. | plan 03-14 threat register | 2026-12-01 |

*Accepted risks do not resurface in future audit runs.*

---

## Security Audit Trail

| Audit Date | Threats Total | Closed | Open | Run By |
|------------|---------------|--------|------|--------|
| 2026-12-01 | 38 | 38 | 0 | gsd-security-auditor (sonnet), via /gsd-execute-phase 03 verify:post |
| 2026-12-01 | 38 | 37 | 1 | orchestrator correction: T-03-30 reopened on code review WR-06 (`TryResolveCommit` nulls every non-zero exit) |
| 2026-12-01 | 39 | 39 | 0 | plan 03-14 executor: T-03-30 closed on the WR-06 fix (exit 1 only is an absent commit; any other exit fails with git's message); T-03-38 added and accepted |

Notes: all thirteen SUMMARY `## Threat Flags` sections read "None". Out of scope and not PR-job code: `scripts/trace-run.ps1:144` and test helpers start git by bare name (the 03-13 source guard covers `src/` only, as planned). Review findings IN-01..IN-07 and deferred WR-02 are not register threats. T-03-30 was re-verified and T-03-38 added by plan 03-14 (code review WR-06).

---

## Sign-Off

- [x] All threats have a disposition (mitigate / accept / transfer)
- [x] Accepted risks documented in Accepted Risks Log
- [x] `threats_open: 0` confirmed (T-03-30 closed)
- [x] `status: verified` set in frontmatter

**Approval:** verified 2026-12-01; T-03-30 closed by plan 03-14 (code review WR-06), threats_open: 0

## Security Audit 2026-12-01

| Metric | Count |
|---|---|
| Threats found | 39 |
| Closed | 39 |
| Open | 0 |
