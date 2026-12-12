# API Coverage — nuget.org (reference-pack restore)

> Full coverage by default. Opt-outs are explicit, reasoned decisions.

The detector fired on "SDK" (SDK-style .NET project files are what the phase reads). The only
external service the phase calls is nuget.org, in `ReferencePacks.cs` (04-11): one anonymous GET
per hash-pinned reference pack from the v3 flat container. There is no NuGet client, feed
configuration or credential.

| capability | decision | reason |
|---|---|---|
| package-content download (v3-flatcontainer .nupkg) | INTEGRATE | |
| package version listing (v3-flatcontainer index.json) | OPT-OUT | versions are pinned in the hash table; listing would let the feed choose the version |
| service index discovery (v3/index.json) | OPT-OUT | one fixed host and path; discovery adds a request and a moving part for no gain |
| search (SearchQueryService) | OPT-OUT | not needed: packs are named in the pin table, never searched |
| autocomplete | OPT-OUT | not needed: no user-facing package input |
| registration metadata | OPT-OUT | not needed: integrity comes from the pinned SHA-512, not feed metadata |
| catalog | OPT-OUT | used once by hand to read packageHash when a pin row was added; not called at run time |
| package publish and delete | OPT-OUT | explicitly out of scope: the tool never writes to a feed |
| symbol packages | OPT-OUT | not needed: reference assemblies only |
| vulnerability info | OPT-OUT | not needed: packs are compile references, never loaded or executed |
| private feeds and credentials | OPT-OUT | explicitly out of scope (privacy constraint; nuget reachability is a Phase 9 trial item) |
