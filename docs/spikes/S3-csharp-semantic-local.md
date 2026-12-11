---
spike: S3
question: Can Roslyn, given only a .csproj evaluated without MSBuild and reference assemblies from pinned NuGet reference packs, give useful semantic C# extraction on the development laptop against a local clone?
closes: O4
gates: U4
status: closed
date: 2026-12-10
---

# Spike S3: Semantic C# extraction on the development laptop

Closes open item O4 in [../requirements/requirements.md](../requirements/requirements.md)
and gates the C# extractor (unit U4). This record holds the method, the metrics and the
decision rule. It holds no figures measured on a target and no target names, because this
repository is public (D15).

## Question

Can Roslyn, given only a `.csproj` evaluated without MSBuild (D-06) and reference
assemblies from pinned NuGet reference packs (D-07), give useful semantic C# extraction on
the development laptop against a local clone?

The original S3 compared Ubuntu and Windows type counts. The PO said its premise came from
a mis-report and decided O4 on 2026-12-08: the first C# pass runs on the development laptop
against a local clone. S3 is reframed accordingly (D-09).

## Method

Run vdiff from this repository on the laptop against a local clone, through the
private-fixture recipe in [../how-to/private-fixtures.md](../how-to/private-fixtures.md).
Set `VDIFF_FIXTURES_DIR` and `VDIFF_PRIVATE_OUT` to directories outside the repository.
Read the base and head model files the run writes under `VDIFF_PRIVATE_OUT`.

## Metrics

- The share of C# types and members in files labelled `semantic` versus `syntax-only`.
- `unresolved_symbols`, and the unresolved share per project.
- Wall time per run.
- The fallback reasons seen.

## Decision rule

The default `csharp.max_unresolved_share` (0.25, set in plan 04-01, behaviour pinned by
plan 04-12) stays when a project whose framework references are all present stays at or
below it and a project missing its references exceeds it. Otherwise this record names the
new default and the reason.

Package and project references are outside D-06 and D-07 (research Pitfall 8), so the
record notes whether they dominate the unresolved count, in words, not figures.

The reference-pack download carries the package-cache and credentials risk that
[../requirements/requirements.md](../requirements/requirements.md) numbers risk 4. vdiff
sends no credentials.

## Where the figures live

Target-measured numbers stay in the private record under `VDIFF_PRIVATE_OUT`. This file and
`docs/trials/private-fixtures.md` hold only method, decision and date (D15).

## Outcome

Semantic C# extraction did not run on the measured project because its project files use an
unsupported import, so every file fell back to syntax-only. The default threshold stays until
import support exists.

Decision: the default `csharp.max_unresolved_share` is kept. The unresolved share could not be
measured on this run, so there is no evidence for changing it. The figures, where there are
any, are in the private record.

## Superseded test

The plan's original check, an Ubuntu type count within a fixed tolerance of a Windows
baseline, is superseded by D-09. The Ubuntu-versus-Windows runner choice (D18) moves to the
Phase 9 trial.
