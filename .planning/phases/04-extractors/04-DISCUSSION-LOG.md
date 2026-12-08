# Phase 4: Extractors - Discussion Log

> **Audit trail only.** Do not use as input to planning, research, or execution agents.
> Decisions are captured in CONTEXT.md — this log preserves the alternatives considered.

**Date:** 2026-12-07 to 2026-12-08, interrupted by a shutdown sweep and resumed from the committed checkpoint
**Phase:** 4-extractors
**Areas discussed:** Extraction scope, Config file source, C# depth and fallback, C++/CLI lane detection

Before the discussion the owner answered O4 with "Can run on this machine": the C# first pass runs on this laptop.

---

## Extraction scope

**What should Phase 4 extract for each commit?**

| Option | Description | Selected |
|--------|-------------|----------|
| Changed + related | Changed files, plus every file of each touched C# project; C++ changed files only | ✓ |
| Whole repo, both commits | Every in-scope file of both commits; most complete, slowest | |
| Changed files only | Keep today's rule; fastest, C# loses semantic resolution | |

**If extraction would exceed the time budget?**

| Option | Description | Selected |
|--------|-------------|----------|
| Degrade and label | Narrow scope or fall back to syntax-only, label with a reason, still publish | ✓ |
| Skip and exit 0 | Post nothing, or a short "too large" note | |
| You decide | Leave to research | |

## Config file source

**Which tree supplies .visualise-diffs.yml?**

| Option | Description | Selected |
|--------|-------------|----------|
| Target branch (base) | A PR cannot change how its own diff is drawn | ✓ |
| PR head | Config changes take effect at once, but a PR can exclude its own changes | |
| Checkout on disk | Simple, but offline and pipeline runs differ | |

**Missing or malformed config?**

| Option | Description | Selected |
|--------|-------------|----------|
| Missing ok, malformed fails | Defaults when missing; exit 1 on a parse error or unknown key | ✓ |
| Both fall back to defaults | Never fail on config | |
| Both fail | Require a valid file in every repo | |

**How do --blank and --include combine with the file?**

| Option | Description | Selected |
|--------|-------------|----------|
| Flags add to the file | Union, file values first | ✓ |
| Flags replace the file | A flag replaces that key | |
| Remove the flags | Config only, add --config | |

## C# depth and fallback

**How far to evaluate .csproj without MSBuild?**

| Option | Description | Selected |
|--------|-------------|----------|
| Common subset | SDK globs, Include/Remove, legacy items, Directory.Build.props; the rest becomes a fallback reason | ✓ |
| Explicit items only | Least code, more misses | |
| Fuller evaluator | A mini MSBuild; most code and risk | |

**Where do reference assemblies come from?**

| Option | Description | Selected |
|--------|-------------|----------|
| Pinned NuGet ref packs | Restored into a cache; the same on any machine | ✓ |
| Installed SDK packs | No download; depends on what is installed | |
| You decide | Leave to SPK-03 | |

**When does a project fall back to syntax-only?**

| Option | Description | Selected |
|--------|-------------|----------|
| Threshold per project | Report unresolved symbols; fall back above a configurable share | ✓ |
| Any unresolved symbol | Strict | |
| Never fall back | Always semantic | |

**What should the SPK-03 record measure now?**

| Option | Description | Selected |
|--------|-------------|----------|
| Local semantic quality | On this laptop: share semantic, unresolved counts, run time | ✓ |
| Close SPK-03 as obsolete | Rely on fixtures and the private sample | |
| Keep both platforms | Measure on Windows and Ubuntu | |

## C++/CLI lane detection

**How is a file judged C++/CLI?**

| Option | Description | Selected |
|--------|-------------|----------|
| Project flag + content | vcxproj CLR support, and only types with managed constructs go to cpp-cli; config globs override | ✓ |
| Config globs only | Explicit, needs upkeep | |
| Content check only | Simple, may misfire | |

**How are gcroot<T> and T^ members modelled?**

| Option | Description | Selected |
|--------|-------------|----------|
| Members + association edge | First emitter of the association edge kind | ✓ |
| Plain members only | No edges | |

**How is the scanner built?**

| Option | Description | Selected |
|--------|-------------|----------|
| Reuse the C++ sidecar | tree-sitter plus a token check; error nodes tolerated | ✓ |
| Separate C# scanner | A token/regex scanner in Vdiff.Core | |
| You decide | Leave to research | |

---

## Claude's Discretion

The owner did not select these topics:
- the extractor code shape;
- the config reader placement;
- where the default exclusions are wired in;
- the Phase 4 testing approach while the diff goldens stay pending;
- folding in backlog 999.2.

## Deferred Ideas

- The Ubuntu-versus-Windows runner question: Phase 9.
- Backlog 999.3: later hardening.
- The package-pin config key: Phase 5.
- Whole-repo extraction: revisit with Phase 6.
