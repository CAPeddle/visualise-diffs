---
phase: 04-extractors
plan: 01
subsystem: config
tags: [yaml, yamldotnet, config, base-tree, macro-blanking, cli]

requires:
  - phase: 03-git-and-pr-handling
    provides: base-tree export (TreeExporter, TreeListing, ExportResult) that the config is read from
provides:
  - "Vdiff.Core.Config: VdiffConfig YAML model with every Phase 4 key, EffectiveConfig, DefaultExclusionSet, ConfigLoader (Load, Parse, Merge)"
  - "A run reads .visualise-diffs.yml from the base commit's exported tree only; a missing file runs the defaults with a fixed stdout note"
  - "PipelineResult.Config, PipelineResult.Scope, PipelineResult.Notes; TracerPipeline.Run takes cliInclude and cliBlank"
  - "CliOptions.IsMacroName, the single macro-name check (WR-06 closed)"
  - "Package approval record for every NuGet package Phase 4 adds (see Package approvals)"
affects: [04-04, 04-05, 04-07, 04-08, 04-10, 04-11, 04-12]

actuals:
  tokens: 13750
  tasks: 3
  commits: 2
plan_head_before: 22b0e77834d3e3a21f95f3ab33f9dc00617521e5
plan_head_after: 48247bcc544d8ed109c3037a7bfb1458c3c669ae

tech-stack:
  added: [YamlDotNet 18.1.0 (Vdiff.Core)]
  patterns:
    - "Settings come from the base tree only; the CLI extends the file's lists (D-03, D-05)"
    - "Config errors are a fixed category plus line and column, or a key name; never a value or the parser's message (T-04-03)"
    - "One enforcement point for macro names (CliOptions.IsMacroName) and one set of caps for CLI and config"

key-files:
  created:
    - src/Vdiff.Core/Config/VdiffConfig.cs
    - src/Vdiff.Core/Config/ConfigLoader.cs
    - tests/Vdiff.Tests/Config/ConfigFromBaseTreeTests.cs
    - tests/Vdiff.Tests/Config/ConfigLoaderTests.cs
    - tests/Vdiff.Tests/Config/ConfigUnionTests.cs
  modified:
    - src/Vdiff.Core/Vdiff.Core.csproj
    - src/Vdiff.Core/Pipeline/TracerPipeline.cs
    - src/Vdiff.Core/Cli/CliApp.cs
    - src/Vdiff.Core/Cli/CliOptions.cs
    - tests/Vdiff.Tests/CliOptionsTests.cs
    - tests/Vdiff.Tests/Git/ChangeSetTests.cs
    - tests/Vdiff.Tests/Git/TreeExportTests.cs
    - tests/Vdiff.Tests/Git/UnreadableSideTests.cs
    - tests/Vdiff.Tests/TracerEndToEndTests.cs

key-decisions:
  - "Unknown-key detection reads the shape of YamlDotNet 18.1.0's exception (a plain YamlException with no inner exception and a message starting Property '), because the library gives no typed signal; the message is classified and never shown"
  - "The pipeline prints run notes right after the wrote line and before the rename-limit line"
  - "Glob emptiness is checked by building a ScopeFilter over the glob, so ScopeFilter.Normalise stays private"
  - "A duplicate YAML key is not an error: YamlDotNet keeps the last value (left as is, see Issues)"

patterns-established:
  - "Run notes: PipelineResult.Notes holds fixed LF-terminated stdout lines that CliApp prints in order after the success line"
  - "Config keys are accepted and validated in one place before their consumers exist"

requirements-completed: [R-02, R-05]

duration: 90min
completed: 2026-12-09
status: complete
---

# Phase 4 Plan 01: Base-tree configuration Summary

**`.visualise-diffs.yml` is read from the base commit's exported tree only, strictly parsed and validated for every Phase 4 key, and drives scope and macro blanking end to end; WR-06 is closed by one shared macro-name check.**

## Performance

- **Duration:** about 90 min after the Task 1 approval (not timed at the start; the three test runs, 3 to 17 minutes each, are most of it)
- **Tasks:** 3 (task 1 the package checkpoint, approved by the human before this run; tasks 2 and 3 executed here)
- **Files modified:** 14 (5 created)

## Accomplishments

- `ConfigLoader.Load` reads `.visualise-diffs.yml` from the exported base tree and never from head or the working tree. A config that exists only in head, or a head edit of it, has no effect on the run (D-03); `ConfigFromBaseTreeTests` pins both.
- A base commit with no config runs the built-in defaults and prints the fixed line `vdiff: config: no .visualise-diffs.yml in the base commit, built-in defaults applied`. A config that is listed but was not exported (a symlink here) exits 1 with `... could not be exported (symlink); fix or remove it`, never a fallback to defaults (D-04).
- Every Phase 4 key is accepted and validated now (`include`, `exclude`, `blank`, `default_exclusions.*`, `csharp.projects`, `csharp.max_unresolved_share`, `cpp_cli.include`, `cpp_cli.exclude`) so 04-05, 04-08, 04-10 and 04-12 only wire consumers. Bad values exit 1 with a fixed message naming the key; parse errors give one of `invalid YAML`, `unknown key`, `wrong value type` plus line and column, and no key text or value is echoed.
- R-02 empty, adjacency and ordering hold: an empty or comment-only file is the defaults; file values come first in file order, then new CLI values in CLI order, each once; the 256-name and 64-glob caps apply to the union.
- Macros in the base config's `blank` list are blanked by the sidecar, recorded in `macros_blanked`, and keep exact spans (R-05, D-05), shown end to end with the real sidecar.
- WR-06: `CliOptions.IsMacroName` ends its pattern with `\z`, so a name with a trailing line feed is refused by `--blank` and by the config's `blank` list through the same check.

## Task Commits

1. **Task 1: Package legitimacy approval** - no commit (read-only evidence; approved by the human, recorded below)
2. **Task 2 (tracer): A base-commit .visualise-diffs.yml drives scope and macro blanking end to end** - `40ceb3b` (feat)
3. **Task 3: Every Phase 4 key validated strictly, shared caps, WR-06 closed** - `48247bc` (feat)

The tracer feedback gate ran after task 2: interactive mode, `human_verify_mode` end-of-phase, automated-only `<verify>`, so the verify command was re-run end to end (172 passed, 0 failed) before task 3 expanded the slice.

## Package approvals

Human response to the Task 1 checkpoint: "approved" for exactly this list. Plans 04-07 and 04-11 check these lines as preconditions.

approved: YamlDotNet 18.1.0
approved: Microsoft.CodeAnalysis.CSharp 5.0.0
approved: Microsoft.CodeAnalysis.Common 5.0.0
approved: Microsoft.NETCore.App.Ref 10.0.15
approved: Microsoft.NETCore.App.Ref 9.0.23
approved: Microsoft.NETCore.App.Ref 8.0.34
approved: Microsoft.NETFramework.ReferenceAssemblies.net48 1.0.3
approved: Microsoft.NETFramework.ReferenceAssemblies.net481 1.0.3
approved: Microsoft.NETFramework.ReferenceAssemblies.net472 1.0.3
approved: Microsoft.NETFramework.ReferenceAssemblies.net471 1.0.3
approved: Microsoft.NETFramework.ReferenceAssemblies.net47 1.0.3
approved: Microsoft.NETFramework.ReferenceAssemblies.net462 1.0.3
approved: Microsoft.NETFramework.ReferenceAssemblies.net461 1.0.3
approved: NETStandard.Library.Ref 2.1.0
approved: NETStandard.Library 2.0.3

Catalog `packageHash` (SHA512, base64) seen on nuget.org at approval time. Every row: owners include Microsoft or the named author, listed, no deprecation, no vulnerabilities. The two rows marked MATCH equal the values pinned in 04-RESEARCH.md; for every other row 04-RESEARCH.md recorded none, so 04-11 pins the value below and records its own check at pin time.

| Package | Version | Owners (nuget.org search) | Downloads (total) | packageHash | vs 04-RESEARCH |
|---|---|---|---|---|---|
| YamlDotNet | 18.1.0 | aaubry, YamlDotNet | 650287642 | `uexuIxt7kIGaWlp+Kj5VTtEAEiBflxLokLafpX9XDQKb2jaTddiolLlHbFcXZrmFxe6va0dLrpu51HtZQnSrzg==` | none recorded |
| Microsoft.CodeAnalysis.CSharp | 5.0.0 | Microsoft, RoslynTeam | 2072015274 | `wwT/CJOQyQ72Ldouy7gjS/3Vi92hbAAoU3Y0e/6mb39+Vp7aXr3PxuBD73U2QrK1zzgTyv3QhvJPrQX0EiWS8Q==` | none recorded |
| Microsoft.CodeAnalysis.Common | 5.0.0 | Microsoft, RoslynTeam | 2180681359 | `uK5yslTJQ2UznzYlttFuDCa/6KruN1aQW/ZNFFHvK+yyA6q7vZ5o0BSPvLj+Com1/R7wGJ07c2O0lPcbDrmQdw==` | none recorded |
| Microsoft.NETCore.App.Ref | 10.0.15 | dotnetframework, Microsoft | 598059427 | `fS+R/OlE7AEqsnQ5FzHYUAR5dw4l3jF4eXpmk8dCCas0BFRd4LNlpzZ4BYcLoOOY3IM7JuEoF/1gwdgr8rfF8Q==` | MATCH |
| Microsoft.NETCore.App.Ref | 9.0.23 | dotnetframework, Microsoft | 598059427 | `+Ry23+CwUQr6X/qIST4CXk5gqyvHInI/MSX1oqWAF0cwHcxiZN8uJqBYwgD3JytVDw4ToAqkV4G3FwXTe55YwA==` | none recorded |
| Microsoft.NETCore.App.Ref | 8.0.34 | dotnetframework, Microsoft | 598059427 | `QLps42KPNzKF1BPqXDJmCsUlImQbvXOs4J9ZaKJPAOGaH3Js0MCalnq213Hu93+meiiIu1GnajfDJb9EYOkBZg==` | none recorded |
| Microsoft.NETFramework.ReferenceAssemblies.net48 | 1.0.3 | dotnetframework, Microsoft | 43775158 | `XWKgyeNadNcTQaIVvQB8BrdCNrEar6fo/de1OdQRZ9HFy0jcBSaM8IV5q64ZampsSnC8AlTsACaGZUuoFw41RA==` | MATCH |
| Microsoft.NETFramework.ReferenceAssemblies.net481 | 1.0.3 | dotnetframework, Microsoft | 13875249 | `7q2vMYIMeNF2TU1/z8ZStlyALlfQjPRa3eCLwTT+6ErueWvXZsKF6MkjPXU0vglvjCP/5iXxhTMPzvuWRKJ1Ew==` | none recorded |
| Microsoft.NETFramework.ReferenceAssemblies.net472 | 1.0.3 | dotnetframework, Microsoft | 58415683 | `PvZKpFbtsxtJBi6hJyzt/iaK71qGdu9mNVpJT43+i1Wp23ym57YVuQI+BEnO/99K2pxPMEgYtz62n7yZFEgi2A==` | none recorded |
| Microsoft.NETFramework.ReferenceAssemblies.net471 | 1.0.3 | dotnetframework, Microsoft | 5932671 | `Vxmc1FxJLU4hA0b2mcELn4O5S6P3AfxtlFHjg1Gw6oMaBPL8gMRt9XT+IODkzDWeJ9bX/yYN4EPiJMz9Zh/2hQ==` | none recorded |
| Microsoft.NETFramework.ReferenceAssemblies.net47 | 1.0.3 | dotnetframework, Microsoft | 6509063 | `x2ENtw+CyAOV9EO1V5okeMkPkR8LGWW8F6xG+ndxwEq3GMlNmDo0CDBZtI690PP/0jMHTwlPwyQTvYBhUpGiZA==` | none recorded |
| Microsoft.NETFramework.ReferenceAssemblies.net462 | 1.0.3 | dotnetframework, Microsoft | 26529702 | `HMn0QQmPYcJsVuKet9WA8IQbBweZvc7US88N39itSRqcn/1XOT/Kao1QiiykxU+vx8k7/zim11cVmKtunju4MA==` | none recorded |
| Microsoft.NETFramework.ReferenceAssemblies.net461 | 1.0.3 | dotnetframework, Microsoft | 44420459 | `txfcwV2rUr4Dxr0r2jU637Dsx4W9Wo1PxHI5oTJPRsSsGHWV2QLS75DGm7vJ2e7sl9BMZZn174/ro3SDO/oBxg==` | none recorded |
| NETStandard.Library.Ref | 2.1.0 | dotnetframework, Microsoft | 16663822 | `Jr0OqnqkaJJGEVq3w9oNQrIEteD/4QBNg3YOh1cvRjydzwop07+5aWjO/SfEYu6CwBn+dSBKXj8niEvTNy2brA==` | none recorded |
| NETStandard.Library | 2.0.3 | dotnetframework, Microsoft | 3942695039 | `548M6mnBSJWxsIlkQHfbzoYxpiYFXZZSL00p4GHYv8PkiqFBnnT68mW5mGEsA/ch9fDO9GkPgkFQpWiXZN7mAQ==` | none recorded |

Other evidence from the same read: the highest stable `Microsoft.NETCore.App.Ref` 9.0.x is 9.0.23 and the highest stable 8.0.x is 8.0.34; 10.0.15 is in the flat-container index. YamlDotNet 18.1.0 was published 2026-06-26 from `github.com/aaubry/YamlDotNet`; Microsoft.CodeAnalysis.CSharp 5.0.0 and Common 5.0.0 were published 2025-11-18 from `github.com/dotnet/roslyn`. The `Microsoft.NETCore.App.Ref` rows share one download total because nuget.org reports it per package id, not per version.

Only YamlDotNet 18.1.0 was installed by this plan (already the test project's version and already in the local package cache). Nothing else in the list is installed here.

## Decisions Made

- **Unknown-key classification.** The plan expected the unknown-key case to be recognisable by the exception's inner type. In YamlDotNet 18.1.0 it is a plain `YamlException` with no inner exception and a message of the form `Property '<name>' not found on type '<type>'`; a wrong-shaped node is the same plain type with a different message or an inner cast or format exception, and syntax and semantic errors are subclasses. `ConfigLoader` classifies by exact type plus that message shape and never shows the message, so the category stays fixed text. The cases are covered in `ConfigLoaderTests` and `ConfigFromBaseTreeTests`; a YamlDotNet upgrade that changes the message would turn `unknown key` into `wrong value type` and fail those tests.
- **Run notes come right after the `wrote` line, before the rename-limit line.** Follows the plan's wording ("right after the `vdiff: wrote` line"); `ChangeSetTests` asserts `wrote + NoConfigLine + RenameLimitLine`.
- **No change to `ScopeFilter`.** The loader checks a glob by constructing a `ScopeFilter` over it, which runs the same normalisation and empty-glob rule, instead of widening `Normalise` to internal.
- **`EffectiveConfig.Defaults` and `DefaultExclusionSet.AllOn`** are static, shared values; `FromFile` is true exactly when the base commit carried a config, including an empty one.
- **Config path is a priority export path**, so a size or count limit never skips it ahead of unchanged files.

## Deviations from Plan

### Auto-fixed Issues

None - the plan executed as written. Two items are recorded for the reader rather than as fixes:

- The plan's Task 3 file list did not include `ScopeFilter.cs`; no change to it was needed (see Decisions Made).
- The `<automated>` verify command pipes through `grep -E "Passed! ..."`. The runs here showed the xunit summary line directly (`Passed!  - Failed: 0, Passed: 172` after task 2 and `Passed: 171` after task 3, filters as in the plan plus `DraftLookupTests`, `PrSkipTests`, `TreeLocationTests`, `ScopeFilterTests` for the exact-stdout checks). Exact totals are not tracked (owner decision 2026-12-08).

## Authentication gates

None. Task 1 was a `blocking-human` package-legitimacy checkpoint, approved before this run; it is not an authentication gate.

## Issues Encountered

- A pipeline run that is not given a config now prints one more stdout line. The plan's grep of `Assert.Equal("", stdout)` found hits in `DraftLookupTests`, `PrAnalysisTests`, `PrSkipTests`, `CliOptionsTests` and `TreeLocationTests`; each is a run that stops before the pipeline (skips, refusals, argument errors), and all passed unchanged. Only `ChangeSetTests` line 415 needed the note added.
- A duplicate YAML key (`include: [a]` then `include: [b]`) is not an error; YamlDotNet keeps the last value. A PR cannot exploit this (the file comes from the base tree), and the plan names no duplicate-key rule, so it is left as is. A reviewer who wants it strict can add a check in `Parse`; filed here, not applied.

## Known Stubs

None. `exclude`, `default_exclusions.*`, `csharp.*` and `cpp_cli.*` are accepted, validated and carried in `EffectiveConfig`, and nothing reads them yet; that is the plan's stated design (consumers land in 04-05, 04-08, 04-10 and 04-12) and is not a stub that blocks this plan's goal.

## Threat Flags

None beyond the plan's threat model. T-04-01 (head config never read), T-04-02 (64 KiB cap, typed deserialisation, list caps on file values and the union), T-04-03 (fixed messages, key text absent from stderr), T-04-04 (listed-but-unexported exits 1, config is a priority path), T-04-05 (shared `IsMacroName` with `\z`) and T-04-SC (the Task 1 checkpoint before the install) are each implemented and each has a test or the recorded approval.

## Verification

- Task 2 filter (ConfigFromBaseTreeTests, BlankingEndToEndTests, ChangeSetTests, TracerEndToEndTests, UnreadableSideTests, TreeExportTests, FixtureHarnessTests, PrAnalysisTests): Failed 0, Passed 172.
- Task 3 filter (ConfigLoaderTests, ConfigUnionTests, CliOptionsTests, ConfigFromBaseTreeTests, plus DraftLookupTests, PrSkipTests, TreeLocationTests, ScopeFilterTests): Failed 0, Passed 171.
- Acceptance greps: `YamlDotNet` in `Vdiff.Core.csproj` 1; `ConfigLoader.Load` in `TracerPipeline.cs` 1; `new ScopeFilter(options.Include)` in `CliApp.cs` 0; old `$"` identifier anchor in `CliOptions.cs` 0; `IsMacroName` in `ConfigLoader.cs` 2; `Alias = "max_unresolved_share"` 1.
- No tracked `bin` or `obj` files. The public-diff guard printed `clean` before both commits.
- Full non-MermaidCli suite on the worktree (Debug, owner decision 2026-12-08: the full suite must run): Failed 0 (about 17 minutes; the total is not tracked).
- Not run here: `cargo test` (the plan lists it for after the wave; this plan changes no Rust).

## Next Phase Readiness

- 04-04 can take `PipelineResult.Config` and `Notes` as the seam for extractor selection; 04-05 maps its fixture harness onto `VdiffConfig`; 04-07 and 04-11 can cite the `approved:` lines above.
- Open point for 04-05: `ScopeFilter` is built from `config.Include` alone, so `exclude` and the default exclusions are carried but not applied yet.

## Self-Check: PASSED

All five created files exist; commits `40ceb3b` and `48247bc` are ancestors of HEAD; `commits: 2` is measured from the recorded base `22b0e77`.
