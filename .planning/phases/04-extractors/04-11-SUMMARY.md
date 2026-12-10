---
phase: 04-extractors
plan: 11
subsystem: extraction
tags: [reference-packs, nuget, sha512, zip-slip, atomic-publish, R-06, R-07, D-07]

requires:
  - phase: 04-extractors
    provides: "04-15 cache read path: ReferencePacks, TryGetReferences, the net10.0 pin row, TestReferencePacks"
  - phase: 04-extractors
    provides: "04-01 package-legitimacy approvals (the approved: lines)"
provides:
  - "ReferencePacks(cacheRoot, offline, handler?, pins?): a miss restores the pack from api.nuget.org, hash-pinned, then reads it"
  - "ReferencePacks.Pins: twelve catalog-verified rows covering every supported target framework"
  - "Limits MaxDownloadBytes, MaxEntries, MaxExtractedBytes, RequestTimeout; internal RestoreLimits so tests shorten them"
  - "ReferencePackTests: hermetic restore, failure and concurrency cases; one opt-in network case (VDIFF_NETWORK_TESTS=1)"
affects: [04-10, 04-12, 04-13]

actuals:
  tokens: 11700
  tasks: 3
  commits: 3
plan_head_before: c9744fee33e0dd967ec0a367a3b088449a3eb503
plan_head_after: 40ea5d13195a3ceb7bd7fccb2f6a7efbd558f352

tech-stack:
  added: []
  patterns:
    - "Restore without a NuGet client: one GET to a URL built from the pin alone, SHA-512 compared before the archive is opened"
    - "Stage in a dot-named sibling of the cache entry, then Directory.Move; a destination that is already complete counts as success"
    - "A failed restore is a false return and a labelled fallback; the caller re-checks the cache once, so a lost race is a success"

key-files:
  created:
    - tests/Vdiff.Tests/Extraction/CSharp/ReferencePackTests.cs
  modified:
    - src/Vdiff.Core/Extraction/CSharp/ReferencePacks.cs

key-decisions:
  - "The restore runs on the thread pool (Task.Run) and is waited on, because HttpClient bounds a body read only through a token and the handler seam may implement SendAsync alone"
  - "One CancellationTokenSource of RequestTimeout covers headers and body together; HttpClient.Timeout is infinite"
  - "A pin whose id or version is not a plain segment, or whose folder is not under ref/ or build/, is refused without a request"
  - "Extraction containment is checked against the pin's folder, not the staging root, so ref/net10.0/../other/x.dll is refused too"
  - "Any unsafe entry fails the whole restore rather than being skipped"

patterns-established:
  - "RecordingHandler (test): an HttpMessageHandler that records requests and answers from an async factory that honours the token"

requirements-completed: [R-06, R-07]

duration: about 1 h wall clock, apart from the full-suite run
completed: 2026-12-10
status: complete
---

# Phase 4 Plan 11: Reference-pack restore Summary

**A missing reference pack is now downloaded from `api.nuget.org` with no NuGet client, no credentials and no redirect, checked against its pinned SHA-512, extracted only from the whitelisted DLL folder and published into the cache in one move; all twelve supported target frameworks have a pin whose hash matched the nuget.org catalog.**

## Accomplishments

- `ReferencePacks.TryGetReferences` keeps its 04-15 signature and behaviour for a cache hit, an unsupported framework and offline mode. On a miss, when not offline, it restores: GET `https://api.nuget.org/v3-flatcontainer/<id-lower>/<version>/<id-lower>.<version>.nupkg`, built from the pin only, refusing any status but 200, streaming into a staging directory under the cache root with the byte count enforced as it reads, hashing as it goes. The hash is compared with `CryptographicOperations.FixedTimeEquals` before the archive is opened.
- Extraction takes only `.dll` entries under the pin's folder (the net4x packs keep `Facades/` beneath it). An entry containing a backslash or a colon, or whose full path leaves the pin folder, fails the whole restore; so does an archive over 5,000 entries, over 512 MiB extracted, or with no DLL in the folder. `.complete` is written into the staged entry and the entry is moved to `<cache>/<id-lower>/<version>`. A move that finds a complete destination counts as success; one without the marker is a crashed run's leftover and is replaced. `Resolve` re-checks the cache once after a failed restore, so a run that lost a race still succeeds.
- Every failure leaves the cache as it was: no entry, no staging directory (verified by enumerating the cache root recursively after each failure test).
- The pin table has twelve rows (below). Each hash was computed from the downloaded bytes with `openssl` and compared with the catalog `packageHash` (`packageHashAlgorithm` SHA512) fetched through the registration index. The 04-15 `net10.0` hash, copied from research, matched.
- The opt-in test `The_real_net10_pack_restores_from_the_fixed_host_when_network_tests_are_enabled` ran once by hand with `VDIFF_NETWORK_TESTS=1`: the default handler (no redirect, no credentials) downloaded the real package, the pinned hash accepted it, and `System.Runtime.dll` is among the references.
- One extra check beyond the plan: a throwaway test (not committed) served each of the twelve real downloaded packages to the real restore code through a file-backed handler. All twelve restored and returned references including a core library (`System.Runtime.dll`, `mscorlib.dll` or `netstandard.dll`); managed DLL counts were 167 (net10.0), 164 (net9.0), 163 (net8.0), 236 (net481, net48, net472, net471), 184 (net47, net462), 185 (net461), 121 (netstandard2.1), 113 (netstandard2.0).

## Pin table (task 3, step 3)

| Framework | Package id | Version | Hash checked against catalog | Layout confirmed | Folder |
|-----------|-----------|---------|------------------------------|------------------|--------|
| net10.0 | Microsoft.NETCore.App.Ref | 10.0.15 | yes | yes | `ref/net10.0/` |
| net9.0 | Microsoft.NETCore.App.Ref | 9.0.23 | yes | yes | `ref/net9.0/` |
| net8.0 | Microsoft.NETCore.App.Ref | 8.0.34 | yes | yes | `ref/net8.0/` |
| net481 | Microsoft.NETFramework.ReferenceAssemblies.net481 | 1.0.3 | yes | yes | `build/.NETFramework/v4.8.1/` |
| net48 | Microsoft.NETFramework.ReferenceAssemblies.net48 | 1.0.3 | yes | yes | `build/.NETFramework/v4.8/` |
| net472 | Microsoft.NETFramework.ReferenceAssemblies.net472 | 1.0.3 | yes | yes | `build/.NETFramework/v4.7.2/` |
| net471 | Microsoft.NETFramework.ReferenceAssemblies.net471 | 1.0.3 | yes | yes | `build/.NETFramework/v4.7.1/` |
| net47 | Microsoft.NETFramework.ReferenceAssemblies.net47 | 1.0.3 | yes | yes | `build/.NETFramework/v4.7/` |
| net462 | Microsoft.NETFramework.ReferenceAssemblies.net462 | 1.0.3 | yes | yes | `build/.NETFramework/v4.6.2/` |
| net461 | Microsoft.NETFramework.ReferenceAssemblies.net461 | 1.0.3 | yes | yes | `build/.NETFramework/v4.6.1/` |
| netstandard2.1 | NETStandard.Library.Ref | 2.1.0 | yes | yes | `ref/netstandard2.1/` |
| netstandard2.0 | NETStandard.Library | 2.0.3 | yes | yes | `build/netstandard2.0/ref/` |

No row was dropped and none was left out as "not approved": every framework has a matching `approved:` line in 04-01-SUMMARY. The research assumption A7 (layouts for net9/net8, the net47x packs and netstandard2.1 match the packs actually opened) held for every row. Package archives also hold `analyzers/dotnet/cs/**.dll` (the .NET packs) which the whitelist leaves behind.

## Task Commits

1. Task 1 (tracer): `6814331` feat(04-11): restore reference packs from one fixed host, hash-pinned
2. Task 2: `0a0c7b4` test(04-11): reference-pack failure paths and concurrent restores
3. Task 3: `40ea5d1` feat(04-11): reference-pack pins for every supported target framework

The tracer gate: after task 1 its `<verify>` command was re-run end to end (17 passed, 0 failed, including the synthetic net10.0 project that comes out `semantic` over a restored pack) before task 2 started.

## Verification

- Task verify commands: 17 passed (task 1), 21 passed (task 2), 24 passed with the throwaway all-pins test (task 3), all 0 failed.
- Mutation check on the new tests: disabling the containment check, the hash comparison and the download cap made exactly the traversal, hash-mismatch and undeclared-length cap tests fail; the code was then restored.
- Full suite, Release, `Category!=MermaidCli`: `Passed!  - Failed: 0, Passed: 1664, Skipped: 0, Total: 1664, Duration: 31 m 42 s` (a Release build with 0 warnings first, then `--no-build`). Three executors ran full suites on the machine at once, so the run was slow; no timing-sensitive test flaked. The suite shares one scratchpad file name with another executor's run, so the log file was overwritten by theirs; the result line above is the one whose duration matches this run's start and end times (process start 02:16, exit 02:48), and the tests were all in one `Vdiff.Tests.dll` in this worktree. `cargo test` was not run: this plan changes no Rust file, and the plan lists it as a wave-level check for the orchestrator.
- The suite made no network request: `%LOCALAPPDATA%/vdiff` (the default cache, which nothing wrote to before this plan) did not exist after the run, and a search of the repository for `VDIFF_REFPACK` finds only `ReferencePacks.cs` and `TestReferencePacks.cs`, which sets offline mode.
- The opt-in network test takes 2 ms without `VDIFF_NETWORK_TESTS` and 419 ms with it, so the real download did run.
- No `NuGet.Protocol` or `NuGet.Packaging` reference in `Vdiff.Core.csproj`; no `nuget.config` read. The first restore test asserts no `Authorization` header and the exact URL on the one request; every other recorded request carries the same flag in `Recorded` and is asserted only where a case needs it.

## Deviations from Plan

None that changed scope. Two notes:

- The plan's artifact table lists the constructor with `handler` and `pins`; there is also an internal overload carrying `RestoreLimits`, which is how the plan's "internal constructor parameters" for shortened caps is realised. The public two-argument call (`new ReferencePacks(root, offline)`) still compiles and `FromEnvironment` is unchanged.
- The reason codes in `ReferencePackTests` are literals (`"reference-pack-unavailable"`, `"unsupported-target-framework"`), matching the convention 04-15 settled on and the task 2 acceptance grep; this landed in the task 3 commit because it touched the same file.

## Known limits

- A staging directory (`.stage-<guid>`, up to the package size) is deleted in a `finally`, but a process killed mid-restore leaves it behind. It is never read as a cache entry. A sweep of old staging directories is not part of this plan.
- Two runs that both find a stale, marker-less entry can both try to delete it; one then fails its move and the caller's re-check finds the other's complete entry, so the outcome is still a complete entry. A reader that arrives in that window sees an incomplete entry and falls back to `reference-pack-unavailable` for that run only.
- `TryGetReferences` is synchronous and blocks for up to `RequestTimeout` (100 seconds) on a stalled connection, once per framework per `ReferencePacks` instance (the result, including a failure, is memoised).
- Reachability of api.nuget.org from pipeline agents remains the Phase 9 question the plan names (assumption A13).

## Known Stubs

None.

## Threat Flags

None. The only new network surface is the one the plan's threat model covers (T-04-25 to T-04-29, T-04-SC): a single fixed host, URL built from the pin table, hash verified before extraction. The containment check is for `/gsd-secure-phase 04` to verify, as the plan notes.

## Self-Check: PASSED

Both files exist; commits 6814331, 0a0c7b4 and 40ea5d1 are ancestors of HEAD.
