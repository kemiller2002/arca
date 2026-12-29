# Work Queue

| ID | Work | Status | Tags | Priority |
|---|---|---|---|---|
| ROS-INSTALL-3-7-2 | ROS-INSTALL-3-7-2 | complete |  |  |
| WI-0001 | Bootstrap Arca with Conditor: Praxis 3.7.2, Ordo 1.5.0, Communication Engineering 1.0.0 from echelon-current 1.2.0, plus the fsharp-nuget-library scaffold (foundations, build-and-test, release workflow) | complete | bootstrap, conditor | high |
| WI-0002 | Derive Arca's storage requirements from Signal, Chrona and Summa, record the decisions, re-anchor the charter, and capture the dependency-ordered backlog | complete | planning, requirements | high |
| WI-0003 | Arca slice 1: package layout - pure core and GitHub adapter packages, WASM-safe, Aegis-bound (ARCA-ARCH-001..007) | complete | arca, slice:1, minimal, architecture | high |
| WI-0004 | Arca slice 2: per-deployment data location, app-owned namespaces and path safety (ARCA-LOC-001..010) | complete | arca, slice:2, minimal, data-location | high |
| WI-0005 | Arca slice 3: canonical JSON record format, stable ids, manifests and schema versioning (ARCA-REC-001..007) | complete | arca, slice:3, minimal, record-format | high |
| WI-0006 | Arca slice 4: optimistic concurrency, conflict detection, three-way merge and commit/audit format (ARCA-CON-001..004, ARCA-COMMIT-001..006) | complete | arca, slice:4, minimal, concurrency, commit | high |
| WI-0007 | Arca slice 5: token-provider port, identity resolution and capability snapshot (ARCA-AUTH-001..005) | complete | arca, slice:5, minimal, auth | high |
| WI-0008 | Arca slice 6: GitHub adapter - atomic commits, conditional requests, rate limits, OutcomeUnknown and idempotency (ARCA-API-001..005, ARCA-OUT-001..002, ARCA-COMMIT-001/006) | complete | arca, slice:6, minimal, github-adapter | high |
| WI-0009 | Arca slice 7: provider conformance suite, in-memory provider and real-browser WASM verification (ARCA-TEST-001..004) | complete | arca, slice:7, conformance, testing | high |
| WI-0010 | Arca slice 8: storage content is untrusted input - validation, manual-edit and tamper detection (ARCA-INT-001..004) | complete | arca, slice:8, integrity | high |
| WI-0011 | Arca slice 9: offline change queue as data with durable browser persistence through Limen (ARCA-OFF-001..006) | complete | arca, slice:9, offline | high |
| WI-0012 | Arca slice 10: rebuildable derived indexes, explicit migration workflow and canonical export (ARCA-MIG-001..003, ARCA-LOC-009) | complete | arca, slice:10, derived-state, migration | medium |
| WI-0013 | Arca first release: interim distribution as Sigstore-attested GitHub release assets, echelon-registry entry, Conditor local-feed install; nuget.org Trusted Publishing kept dormant until NUGET_USER exists | complete | arca, release, registry | high |
| WI-0014 | (Deferred, possible future) per-application at-rest encryption for co-located data | captured | arca, deferred, future, encryption | low |
| WI-0015 | Align Arca to echelon-current 1.3.0 (conditor upgrade --current) and regenerate the test project as a real xUnit dotnet test project (conditor#54) | complete | arca, conditor, release-set, testing | high |
| WI-0016 | Limen IndexedDB adapter for Arca's offline queue-store port (ARCA-OFF-002) in a new EchelonFoundry.Arca.Limen package, replacing the interim localStorage adapter (Limen LCP-046, LCP-059, LCP-060, LCP-062, LCP-065) | complete | arca, offline, limen, indexeddb, follow-up | medium |
| WI-0017 | Release Arca 0.2.0 (slices 7-10) as attested GitHub release assets and register it in echelon-registry | complete |  | medium |
| WI-0018 | Namespace-scoped change tokens: condition a commit on the application's own namespace, not the whole repository | complete | arca, concurrency, limen, chrona | medium |
| WI-0019 | Queue-store port conformance suite: one executable contract that the localStorage, in-memory and (later) IndexedDB QueueStore implementations all pass (ARCA-OFF-002; Limen LCP-046, LCP-060, LCP-075) | complete | arca, offline, limen, indexeddb | medium |
| WI-0020 | One-time move of the localStorage queue into IndexedDB: idempotent, drain-then-adopt, safe at every interruption point (ARCA-OFF-002, ARCA-MIG-002; Limen LCP-066, LCP-067) | complete | arca, offline, limen, indexeddb | medium |
| WI-0021 | Read-cache port in Arca.Core: Cached and Fresh values, token-stamped partitions, freshness rules, an in-memory implementation and a read-cache conformance suite (Limen LCP-082..LCP-086) | complete | arca, offline, limen, indexeddb | medium |
| WI-0022 | IndexedDB read cache in EchelonFoundry.Arca.Limen: compound-keyed partitions, online revalidation, policy-driven clearing, budget and least-recently-used eviction (Limen LCP-082..LCP-087) | complete | arca, offline, limen, indexeddb | medium |
| WI-0023 | Cross-reference Limen's IndexedDB requirements (LCP-043..087, DF-LIMEN-2026-0005) from Arca's requirements and backlog plan; refine WI-0016 and capture WI-0019..WI-0022 | complete | arca, limen, indexeddb | medium |
| WI-0024 | Fix multi-tab loss in the interim localStorage offline queue: two tabs saving one whole snapshot lose entries (last save wins); single owner per namespace behind the unchanged QueueStore port (Limen LCP-059, LCP-060, DF-LIMEN-2026-0005) | complete | arca, offline, bug, data-loss | high |
| WI-0025 | Release Arca 0.2.1 (multi-tab localStorage queue fix) as attested GitHub release assets and register it in echelon-registry | complete | arca, release, registry | high |
| WI-0026 | Release Arca 0.3.0 (EchelonFoundry.Arca.Core, .GitHub and the new .Limen: IndexedDB queue, migration, read cache) as attested GitHub release assets and register it in echelon-registry | complete | arca, release, registry | high |
| WI-0027 | Move Arca's build from limen-fsharp 0.8.0 to 0.9.0 through Conditor (echelon-current 1.12.0); re-verify the queue, read cache and Limen vectors | complete | arca, conditor, limen | medium |
| WI-0028 | Explicit erasure of immutable records for retention (ARCA-INT-005): Erasure operation behind Capability.Erase, tombstone with hash/time/reason in the same commit, reads report Erased, nothing recreates it; current tree only | complete | arca, integrity, erasure, signal | high |
| WI-0029 | Sign-out discard matches accounts by a stable account id (GitHub numeric user id or an app-supplied actor id), not a display name; never discard in-flight entries (LCP-070, ARCA-OFF-007) | complete | arca, offline, sign-out, chrona | high |
| WI-0030 | Release Arca 0.4.0 (namespace-scoped change tokens, explicit erasure, stable account ids at sign-out; built on limen-fsharp 0.9.0) as attested GitHub release assets and register it in echelon-registry | complete | arca, release, registry | high |
| WI-0031 | Fix: OfflineQueue.revise drops the entry's AccountId, so a revised entry no longer matches at sign-out (ARCA-OFF-007); release 0.4.1 | complete | arca, offline, bug, sign-out, release | high |
| WI-0032 | ReadCacheStore batch save (arca#38): SaveMany writes many read-cache partitions in one IndexedDB transaction, all or nothing, in the same order and with the same content as sequential saves (ARCA-OFF-008; Limen LCP-083, LCP-087; Chrona WI-0077) | complete | arca, offline, limen, indexeddb, performance | high |
| WI-0033 | GitHub provider: reads pinned to a commit skip the ref fetch (arca#39): the branch is resolved once per snapshot, unpinned reads still resolve it, snapshot consistency unchanged (ARCA-API-006; Chrona WI-0077, Summa SUM0-034) | complete | arca, github-adapter, performance | high |
| WI-0034 | Release Arca 0.5.0 (batched read-cache save ARCA-OFF-008, pinned GitHub reads ARCA-API-006; arca#38, arca#39) as attested GitHub release assets, record it in echelon-registry and select it in echelon-current | complete | arca, release, registry | high |
| WI-0035 | Measurement baseline index: docs/measurement/baseline-sources.md lists where Arca's historical evidence lives and when each Echelon capability was adopted (Echelon measurement amendment 2026-10-13) | complete | measurement, docs | medium |
| WI-0036 | Persistence safety by construction (EII Workstream D): Synchronized entry states, CommitReceipts and QueueEntry.State unforgeable outside Arca; compile-failure fixtures; application-level queue scenario tests; breaking minor release 0.6.0 | complete | arca, offline, integrity, eii | high |
| WI-0037 | R7-REM-002: bounded queue-sync scheduling, typed deferrals and save state (R6-D-003) | complete | arca, offline, r7-remediation | high |
| WI-0038 | R7-REM-001: real-browser multi-tab safety evidence for the IndexedDB queue (R6-D-002) | complete | arca, offline, r7-remediation | high |
| WI-0039 | Release Arca 0.7.0 (bounded sync scheduling ARCA-OFF-010: SyncSchedule, RetryPolicy, SaveState, Deferral, CallFailure.ServerError; arca#47) as attested GitHub release assets | complete | arca, release | high |
| WI-0040 | Upgrade Aegis 1.0.0 -> 2.0.0 (echelon-current 1.40.0) | complete |  | medium |
| WI-0041 | Retarget Aegis 2.0.0 to 2.0.1 (FSharp.Core 10.1.400 floor) | complete |  | medium |
| WI-0042 | Retarget Aegis 2.0.1 -> 2.0.2 (detached capture no longer blocks single-threaded WebAssembly hosts) | complete |  | medium |
| WI-0043 | Upgrade to echelon-current 1.42.0 (Praxis 3.25.0, Ordo 1.20.0, Limen npm 0.9.1) | complete |  | medium |
| WI-0044 | Release Arca 0.7.1 built against Aegis 2.0.2 (patch: dependency move only, public API unchanged) | complete |  | medium |
| WI-0045 | Upgrade to echelon-current 1.43.0 (Praxis 3.25.0 -> 3.26.0) | complete |  | medium |
| WI-0046 | Pin workflow actions to commits | complete |  | medium |
| WI-0047 | Test sync-schedule rules that no test checked | complete |  | medium |
| WI-0048 | Fix six offline queue, export and credential check defects | complete |  | medium |
| WI-0049 | Clear a device without losing unsent changes | complete |  | medium |
