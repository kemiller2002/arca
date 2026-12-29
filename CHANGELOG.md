# Changelog

Notable changes to Arca's packages, `EchelonFoundry.Arca.Core`,
`EchelonFoundry.Arca.GitHub` and (from 0.3.0) `EchelonFoundry.Arca.Limen`,
which share one version. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow
[semantic versioning](https://semver.org/spec/v2.0.0.html). In `0.x`, a minor
release may change the API; pin an exact version.

## [Unreleased]

### Added

- `OfflineQueue.settleUnknown` and `UnknownDecision` (`SendAgain`, `GiveUp`):
  an explicit decision on a queued entry when the provider cannot tell whether
  it landed. It never marks the entry synchronized.
- `GitHubStorage.MaxReconciledCommits` (2,000): how far reconciliation reads
  back.
- `Commit.carriesOperation`: a commit carries an operation's key in its own
  namespace.
- `Skipped` on `Listing`, `Snapshot`, `ExportArchive` and `MigrationReport`:
  the names Arca cannot address, such as `.gitkeep`. An export writes them only
  when there are some, so other archives keep their exact text.
- `OperationError.InvalidText`: a text holds half of a surrogate pair.
- `LimenDevice.inspect`, `clearSent` and `clearSeen`: clearing a device refuses
  while entries wait, with counts per queue and account, abandoned entries by
  reason, and deletes them only when the caller passes back what the person was
  told and it is still the same. Each queue is checked and emptied in one
  transaction, all of them together where they fit the pack's limit. Another
  account's entries need `ClearScope.EveryAccount`, and entries that name only
  an actor need `ClearScope.AccountAndActor`; an unreadable queue is never
  deleted. `LimenDevice.clear` still deletes everything whatever waits.
- `QueueNotice.IndexedDbQueuePending`: the queue is in localStorage or memory
  while IndexedDB still holds entries, with the same counts, or None when they
  cannot be counted. Also when memory is used because Web Locks are missing.

### Changed

- When the provider answers `StillUnknown`, `OfflineSync` returns `Blocked`
  with the entry, still `OutcomeUnknown`, instead of deferring forever.
  `SyncSchedule` then awaits the application, and `SaveState` is
  `FailedPermanently` instead of `CheckingOutcome`.
- `enqueue`, `enqueueFor`, `revise` and `abandon` answer `InvalidOperation` for
  text that could not be saved, a reason included.
- `Operation.create` refuses a credential in the actor id, correlation id and
  idempotency key, as it did in the other fields.
- Source changes: code that builds a `Listing`, `Snapshot`, `ExportArchive` or
  `MigrationReport` sets `Skipped`, and an exhaustive match on `OperationError`
  needs `InvalidText`. An exhaustive match on `QueueNotice` needs
  `IndexedDbQueuePending`.

### Fixed

- With the browser's storage full, opening the IndexedDB database or claiming
  the queue in it gave up at once and fell back to localStorage. Each now frees
  space and is tried once more, as a save is. So is the move of the
  localStorage queue. An open refused for lack of room is now
  `FailureClass.Quota` (`arca.limen.quota.exceeded`), not `Unavailable`.
- `LimenDevice.clear` left the mark that the device held unsent changes, so the
  next open reported `LocalQueueLost` for changes deleted on purpose.
- `LocalQueueLost` was not reported when something else had opened the
  recreated database first, such as another namespace's queue.
- Reconciliation read only the newest 100 commits, so an entry stayed unknown,
  and blocked the queue, once 100 others had landed. It now pages back to the
  commit the entry was built on.
- Reconciliation, on GitHub and in memory, took another application's or
  dataset's commit with an equal idempotency key for the entry's own.
- Half an emoji in one change made the whole stored queue throw when loaded.
  It is refused when the change is created, and a queue that already holds one
  loads as a typed failure.
- A folder at GitHub's listing limit that held a name Arca does not allow was
  reported complete, so an export or migration could miss records.
- A credential in an abandoned entry's reason stopped every later save.
- "Basic responsibilities" and similar plain words after `basic`, `token` or
  `bearer` were taken for a credential. A value in an `Authorization` header
  is refused whatever its letters. The cost: after a bare `bearer`, `token` or
  `basic`, a value made only of plain lower-case or capitalized words, or up to
  23 such letters, is no longer refused.
- GitHub's rate-limit reset time was lost at the identity check and the ref
  update, so the next attempt came too early.
- Under GitHub's secondary limit the primary window's reset time was reported
  too, so an application could wait up to an hour instead of the minutes GitHub
  asked for.

## [0.7.1] — 2026-11-25

A patch release (WI-0044). Arca's source and public API are unchanged from
0.7.0; the packages are rebuilt against Aegis 2.0.2 so that a consumer on
echelon-current 1.42.0 no longer restores Aegis 1.0.0 through Arca.

### Changed

- `EchelonFoundry.Arca.GitHub` and `EchelonFoundry.Arca.Limen` depend on
  `EchelonFoundry.Aegis.Integration.GitHub` 2.0.2 and
  `EchelonFoundry.Aegis.Core` 2.0.2 (both were 1.0.0; WI-0040 to WI-0042).
  `EchelonFoundry.Arca.Core` has no Aegis dependency. The `FSharp.Core` floor stays 10.1.400: Aegis 2.0.1
  restored that floor after 2.0.0 declared 11.0.101, so Arca 0.7.1 restores
  with the .NET 10 SDK and in the WebAssembly browser engine.
- Aegis 2.0 made no public signature change Arca uses, and its behaviour
  changes (a `GitHubStore` query failing closed on unreadable records;
  `GitHubFailure.ofException` mapping an HttpClient timeout to `Timeout`;
  a detached `capture` no longer blocking) are in APIs Arca does not call.
  Arca classifies GitHub answers through `GitHubFailure.ofStatus`, `code`,
  `persistence` and `userMessage`, whose results are the same.
- Consumer note: `CallFailure.Failed` and `CallFailure.ServerError` carry
  Aegis's `GitHubFailure.T`, now from the Aegis 2 assembly. An application
  that also references Aegis directly must be on Aegis 2.0.2 or later
  (echelon-current 1.42.0 already selects it); code that compiled against
  0.7.0 compiles unchanged.
- The browser verification harness runs against `@echelon-foundry/limen`
  0.9.1 (WI-0043); limen-fsharp stays at 0.9.0.

## [0.7.0] — 2026-10-29

A minor release (DF-ARCA-2026-0015; WI-0039). It adds API, and 0.6.0
code compiles and behaves as before except for the fixes below. The one
source-level caveat is that `CallFailure` (Arca.GitHub) gains the case
`ServerError`, so an exhaustive match on it in application code needs that
case. Built and tested against limen-fsharp 0.9.0, as 0.4.x to 0.6.0 are.

Bounded synchronization scheduling (ARCA-OFF-010, WI-0037, R7-REM-002).
Rehearsal 6 (R6-D-003) sent one offline change as 151 POSTs in 60 s: a
commit aborted while `navigator.onLine` stayed true is an unknown outcome,
reconciliation finds it not landed, and a host that re-runs synchronization
on every result sends it again at once. Arca now says when to try again.
Additive: `OfflineSync.step` and `run` keep their results and reason text.

### Added

- `Deferral` and `Deferral.ofFailure`: why an attempt stopped short, typed
  (offline, rate limited, transient, awaiting a credential, permanent).
- `SyncAttempt`, `OfflineSync.attempt` and `OfflineSync.drive`: `step` and
  `run` with the deferral typed.
- `RetryPolicy` (validated: a policy that could spin is refused),
  `SyncSchedule` (pure transitions over `Changed`, `Started`, `Finished`,
  `ConnectivityChanged`; `isDue`, `wakeAt`) and `SaveState.ofQueue`, the
  state to show a person, confirmed only when the queue is synchronized.

### Fixed (independent review of WI-0037)

- GitHub 5xx answers were classified by Aegis as network unavailable
  (502–504) or as a permanent invalid response (500): a server outage read
  as "waiting for the connection", and one 500 was never retried. A 5xx read
  is now `ARCA.GITHUB.SERVER_ERROR`, transient. A 5xx to the ref update, and
  a failed response other than a network failure (unreadable or aborted in
  flight), is an unknown outcome reconciled by idempotency key, never
  assumed unapplied (ARCA-OUT-001).
- `ConnectivityChanged` acts only on a change: a host re-reporting `online`
  (focus, visibility, polling) reset the backoff each time.
- `SyncEvent.Resolved` (added) is the application resolving what waits for
  it; an edit (`Changed`) no longer retries a revoked credential, refusal or
  conflict.
- `SaveState` shows waiting-for-connection, not checking-outcome, while
  offline with an unsettled outcome.
- Re-review: a 5xx while resolving identity (`/user`, the repository, its
  rules) is transient too, through `CallFailure.ServerError(status, aegis)`,
  which keeps Aegis's classification beside the status (a code-level
  deviation from ARCA-ARCH-007, recorded in `Session.ServerError`).
- Re-review: after an uncertain ref update that reconciles as not landed, a
  commit resends once at once; a second time it fails transiently and the
  schedule backs off, instead of up to five ref updates in seconds.
- Re-review: `SyncSchedule` keeps what the host reported apart from what
  attempts found. Only a change of the report acts, so re-reported `online`
  cannot reset the backoff after a network failure; any answer from the
  provider marks the device online, so the queue drains without an `online`
  event. `Resolved` is documented as one attempt per application act.
- Third review: a resend that reconciled as not landed fails as
  `ARCA.GITHUB.NOT_LANDED` (not a server error); only results the provider
  answered mark the device online. Known volume: when every ref update fails
  (a 5xx or a lost answer), the first minute carries up to 36 write requests
  (12 ref updates over 6 backed-off attempts), decaying after (48 in 5 min);
  Rehearsal 6 sent 151 in one minute.
- Not changed: with `QueueOptions.standard` and no Web Locks, `LimenQueue`
  opens a per-tab memory-only queue (no cross-tab loss, but unsent changes
  do not survive closing the tab) and `SaveState` does not show the
  durability mode; read `OwnedQueue.Mode` and say so, or leave `MemoryOnly`
  out of the order to fail closed.

### Fixed

- A permanent refusal while reading the change token (for example a revoked
  credential) was reported as an untyped deferral, so hosts retried it
  forever. It is now `Deferral.AwaitingCredential` or `Deferral.Permanent`,
  and the schedule waits for the application.

## [0.6.0] — 2026-10-28

A **breaking** minor release (DF-ARCA-2026-0014; owner approval 2026-10-28,
Echelon Engineering Improvement Initiative, Workstream D; WI-0036). Only a
provider can now confirm a write (ARCA-OFF-009). In 0.5.0 any application
could build `EntryState.Synchronized "x"`, a `CommitReceipt`, or
`{ entry with State = ... }`, and so mark unsaved work as persisted, which a
rehearsal application did (indy-init-rehearsal-004 T33, DCT-002-B, R2-01).
From 0.6.0 the compiler refuses all three outside Arca, as compile-failure
fixtures prove. Reads keep their 0.5 syntax. The persisted queue format is
unchanged (`arcaQueue` 1), so stored queues load as before.

### Changed (breaking)

- `EntryState` is opaque. Its cases are internal to Arca; the public
  `EntryState` patterns (`Pending`, `InFlight`, `Synchronized`,
  `Conflicted`, `OutcomeUnknown`, `Refused`, `Abandoned`) read it with the
  same syntax as before. Application code cannot construct a state.
- `QueueEntry` and `OfflineQueue` have internal representations. Their
  fields read as before (`Sequence`, `Operation`, `EnqueuedAt`, `State`;
  `Policy`, `NextSequence`, `Entries`), but neither can be built or
  copy-and-updated outside Arca. Only OfflineQueue's commands, `OfflineSync`
  and `OfflineQueue.decode` make or change them.
- `CommitReceipt` has an internal representation and is minted only by
  providers (the in-memory provider and the GitHub adapter). It gains
  `IdempotencyKey`, the key of the operation it confirms.
- `OfflineQueue.recordResult` and `recordReconciliation` accept a receipt
  only for the entry carrying its idempotency key. Another operation's
  receipt is refused with the new `QueueError.ReceiptMismatch`, and the queue
  is unchanged. A result for an entry that is no longer in flight (stale or
  out of order) is `NotApplicable`, as before.
- `QueueStoreConformance.queueOf`, which set arbitrary states, is internal.
  `QueueStoreConformance.samples` and the suite are unchanged.

### Added

- `EntryState.isSynchronized` and `EntryState.name`.
- `OfflineQueue.discardUnsent owned queue`: removes the selected entries that
  have not reached the provider (pending, conflicted, refused) and returns
  how many. `QueueDiagnostics.discard` and `discardAccount` (Limen) now use
  it; their behaviour is unchanged.

### Migration (0.5.x to 0.6.0)

| 0.5.x | 0.6.0 |
|---|---|
| `match entry.State with EntryState.Synchronized t -> ...` | unchanged |
| `entry.State = EntryState.Pending` | `match entry.State with EntryState.Pending -> true \| _ -> false` |
| equality with any constructed state, such as `entry.State = EntryState.Synchronized t` | `EntryState.isSynchronized entry.State`, or match the pattern |
| `EntryState.Synchronized "x"` (constructing any state) | not possible: send through `OfflineSync`, or `markInFlight` then `recordResult` with the provider's answer |
| `{ entry with State = s }` | not possible: use the command for the transition (`markInFlight`, `recordResult`, `recordReconciliation`, `recover`, `revise`, `abandon`) |
| `{ queue with Entries = es }` | `OfflineQueue.prune`, `OfflineQueue.discardUnsent owned`, or `abandon` then `prune` |
| building an `OfflineQueue` record | `OfflineQueue.create policy`, or `OfflineQueue.decode text` |
| `{ ChangeToken = t; Revisions = r }` (a receipt) | not possible: a provider returns it; a test fake commits through `InMemoryStore().Provider` |
| `ReconcileOutcome.Landed { ChangeToken = ...; Revisions = ... }` | `ReconcileOutcome.Landed receipt` with a receipt from `provider.Reconcile` |
| an exhaustive match on `QueueError` | add `QueueError.ReceiptMismatch _` |
| `receipt.ChangeToken`, `receipt.Revisions` | unchanged; `receipt.IdempotencyKey` is new |

Behaviour is otherwise unchanged: every 0.5.0 test passes, with only its
hand-built states and receipts moved to Arca's internal constructors.

### Remaining runtime-only risks

The types close the application-code path. They cannot close these:

- A first-party adapter (Arca.GitHub, through InternalsVisibleTo) could mint
  a receipt dishonestly. Its receipts come only from GitHub's answers: a
  published ref update, or a reconciliation that found the key in history.
- A receipt is bound to an idempotency key, not to a provider instance. An
  application that deliberately commits a queued operation to another
  provider (such as an in-memory store) gets a genuine receipt for that key.
- "Accepted" means "applied on the state the operation was built on" only
  because the provider enforces its expected-head guard (a non-forced ref
  update on GitHub). A provider that ignored it would still return a receipt.
- `OfflineQueue.decode` trusts well-formed text: a queue edited in browser
  storage to say `synchronized` decodes as synchronized.

## [0.5.0] — 2026-10-13

A minor release. It adds API and changes none: every 0.4.1 call compiles
and behaves as before (DF-ARCA-2026-0013). The one source-level caveat is
that `IndexedDbCache` gains two fields, so code that builds that record
itself would need them. Only `IndexedDbReadCache.openCache` builds it. It is the performance release
Chrona WI-0077 and Summa SUM0-034 measured for: report refreshes and
commands no longer spend a request on the ref before every pinned read, or
a transaction on every cached partition. Built and tested against
limen-fsharp 0.9.0, as 0.4.x is.

### Added

- Batched read-cache save (ARCA-OFF-008; WI-0032; arca#38). `IndexedDbCache`
  gains `SaveMany` and `KeepMany`, which write many partitions in one
  IndexedDB transaction. A batch is all or nothing. Its order, contents,
  evictions and diagnostics are those of calling `Save` for each entry in
  turn, and `Save` is now the batch of one. The in-memory cache gains
  `MemoryReadCache.saveMany`, and `ReadCache.saveSequentially` is the
  in-turn reference. `ReadCacheStore` is unchanged.
- Pinned reads in the GitHub provider (ARCA-API-006; WI-0033; arca#39).
  `GitHubStorage.connect` returns the provider together with `Pin` and
  `PinAt`, which share its session. `Pin` resolves the branch once, and
  `PinAt` takes a commit you already have, such as
  `NamespaceState.RepositoryToken`. Reads, listings and the namespace state
  through the returned `PinnedReads` go straight to that commit, one
  request each, with no `GET /git/ref/heads/...`. A pin that is not a
  commit SHA is refused before anything is sent. `Snapshot.at` takes a
  snapshot at a pin. The provider's own unpinned reads still resolve the
  branch every time, and `Snapshot.take` is unchanged. `PinnedReads` is a
  new Core type. `StorageProvider` and `GitHubStorage.provider` are
  unchanged.

## [0.4.1] — 2026-10-09

A patch release. The API is unchanged from 0.4.0.

### Fixed

- `OfflineQueue.revise` dropped the entry's `AccountId`, so a revised entry
  no longer matched its account at sign-out (ARCA-OFF-007; WI-0031; found by
  Chrona's 0.4.0 adoption). A revision now replaces only what the operation
  determines. The entry keeps its sequence, enqueue time and account
  through the revision, a save and a reload.
- `OfflineQueue.revise` accepted an erasure, which `enqueue` refuses. It
  now refuses it too (ARCA-INT-005).
- Audit: no other path rebuilds a queued operation. The stores and the
  localStorage-to-IndexedDB move encode and decode whole queues, and keep
  `accountId`.
- Conformance: the queue-store suite gains "a revised entry keeps its account
  through a reload" (in-memory, localStorage and IndexedDB over Limen's
  FakeStore). A Limen test checks `unsentOfAccount` and `DiscardAccount`
  after a revise, and again after another tab reloads the queue.

## [0.4.0] — 2026-10-09

A minor release that changes the API: namespace-scoped change tokens for
shared repositories, explicit erasure of immutable records for retention, and
stable account ids at sign-out. It is built and tested against Limen 0.9.0's
F# packages (`limen-fsharp` 0.9.0, echelon-current 1.12.0). Their store and
contract code is IL-identical to 0.8.0, so 0.8.0 or later still works.
`docs/consuming-arca.md` sections 3a, 3b and 5a/5b show the moves from
0.3.0, and the list under *Changed (breaking)* says which 0.3.0 code needs
changing.

### Added

- **Namespace-scoped change tokens** (WI-0018, ARCA-CON-005,
  DF-ARCA-2026-0011). In a repository several applications share, another
  application's commit no longer makes this application's read cache stale
  or its conditioned writes fail.
  - `NamespaceToken`, `NamespaceState` and `StorageProvider.NamespaceState`
    observe the repository's change token and the namespace's own token at
    one commit. On GitHub the namespace token is the Git tree SHA of the
    namespace root (`GitHubStorage.namespaceState`). The in-memory provider
    hashes the namespace's objects.
  - `Operation.requireNamespaceToken` holds a commit to the namespace's
    state only. The commit is still atomic, with unchanged `OutcomeUnknown`
    semantics. A change inside the namespace gives the new
    `StorageFailure.StaleNamespaceToken`.
  - The `Capability.NamespaceToken` capability; both providers declare it.
  - The read cache's entries carry a `TokenScope`, persisted as `tokenScope`.
    An entry without one (written by 0.3.x) reads as repository-wide.
  - Conformance: storage cases "namespace token ignores other namespaces"
    and "stale namespace token"; read-cache cases "token scopes survive a
    reopen" and "an entry without a scope is repository-wide".
  - The offline queue persists the namespace condition, as
    `expectedNamespaceToken`, only when set.

- **Explicit erasure of immutable records** (WI-0028, ARCA-INT-005,
  DF-ARCA-2026-0012), for retention.
  - `Erasure.request`, `Erasure.operation` and `Erasure.commit`, behind the
    new `Capability.Erase`; both providers declare it.
  - In one commit, the record's blob in the current tree is replaced by a
    `Tombstone`: the erased content hash, revision, time and reason. The
    content itself is never recorded.
  - Reads return `ReadOutcome.Erased`. Creating, changing, deleting or
    erasing an erased record again is refused (`IntegrityRefusal.ErasedRecord`).
  - `Snapshot.Erased` lists tombstones separately. Exports and migrations
    carry them; indexes skip them. `ReadCache.purgeErased` drops cached
    partitions that hold an erased record. An erasure is never queued
    offline.
  - **Git history still holds the erased content.** Removing it permanently
    needs a history rewrite by the repository owner, which Arca does not do.

- **Sign-out matches accounts by a stable id** (WI-0029, ARCA-OFF-007).
  - `AccountId` is either the provider subject (GitHub's numeric user id,
    `AccountId.ofIdentity`) or an application-supplied actor id
    (`AccountId.ofActor`).
  - `OfflineQueue.enqueueFor` records it on the entry, persisted as
    `accountId` only when set.
  - New `QueueSignOut.unsentOfAccount`, `QueueSignOut.discardAccount` and
    `OwnedQueue.DiscardAccount` take a `SignOutAccount`.
  - Two accounts that share a display name no longer discard each other's
    entries. An entry without an id matches only an explicitly named legacy
    identity. In-flight and outcome-unknown entries are still never
    discarded.

### Changed (breaking)

- `Fresh.read` takes a `NamespaceState`, not a `ChangeToken`, and
  `ProviderObservation.Current` carries a `NamespaceState`. The
  repository-wide behaviour remains only as an explicit fallback:
  `Fresh.readRepositoryWide` and `ProviderObservation.CurrentRepository`.
  `docs/consuming-arca.md` section 5b shows the 0.3.0 to 0.4.0 changes.
- `ReadOutcome.Erased`, `Snapshot.Erased`, `Capability.Erase` and the
  `IntegrityRefusal` cases `ErasedRecord` and `NotErasable` are new.
  Exhaustive matches over them must handle the new cases.
- New members of public types: `StorageProvider.NamespaceState`,
  `CacheEntry.Scope`, `QueuedOperation.ExpectedNamespaceToken`,
  `QueuedOperation.AccountId`, `OwnedQueue.DiscardAccount` and
  `StorageFailure.StaleNamespaceToken`. Code that builds these records, or
  matches `StorageFailure` exhaustively, must add them.

## [0.3.0] — 2026-10-08

A minor release. It adds the IndexedDB offline queue and the offline-start
read cache over Limen 0.8.0, in a new package, `EchelonFoundry.Arca.Limen`,
released at the same version as the other two. Every 0.2.1 API is
unchanged. That includes the `QueueStore` port, `LocalStorageQueue.own` and
the localStorage layout, so an application can stay on the localStorage
queue. Moving to the new queue changes only the composition root, and the
queue is moved once, with nothing lost (`docs/consuming-arca.md` section 5a).
Requires Limen 0.8.0's F# packages (`limen-fsharp`) for `Arca.Limen`.

### Manual iPad Safari checklist (OQ-LIMEN-IDB-006)

Playwright WebKit runs every browser page in CI. It is not iPad Safari, so
check these by hand on an iPad with an application on this release:

1. **Open:** the queue opens, and its mode shows `IndexedDb`.
2. **Write:** an offline write is queued, and Safari is asked for
   persistence then, not at first load.
3. **Reload:** the queued write is still there.
4. **Two tabs:** the second tab says another tab holds the unsent changes.
   "Use this tab instead" takes over, and the first tab's next save is
   refused.
5. **Private mode:** the mode shown is what the browser allowed (IndexedDb,
   LocalStorage or MemoryOnly), and nothing claims durability it lacks.

iOS eviction of script-writable storage cannot be automated. It is detected
instead, as `LocalQueueLost`.

### Added

- **`EchelonFoundry.Arca.Limen`**, a new opt-in package. It contains Arca's
  IndexedDB offline queue over Limen 0.8.0's `limen.store` (WI-0016;
  DF-LIMEN-2026-0005, DF-ARCA-2026-0010; Limen LCP-046, LCP-059, LCP-060,
  LCP-062, LCP-065, LCP-068, LCP-070, LCP-072, LCP-073). `Arca.Core` and
  `Arca.GitHub` take no Limen dependency.
  - `LimenQueue.own` and `LimenQueue.takeOver` take the namespace's Web Lock,
    the same `arca.queue/<app>[/<dataset>]` lock as the localStorage queue.
    They then obtain one store in the declared order (IndexedDB, then
    localStorage, then memory) and answer one of:
    - `Owned queue`, which carries the unchanged `QueueStore` and its
      `DurabilityMode`;
    - `OwnedElsewhere`;
    - `OwnershipUnsupported`;
    - `NothingUsable`.
  - Fencing: one IndexedDB record per namespace holds the snapshot and the
    fencing epoch. Every new owner raises the epoch, and every save is a
    `putIf` over what that owner last read or wrote. A pre-empted owner's
    save writes nothing.
  - `LocalQueueLost` is reported when the database is found recreated after
    the device held unsent changes. The evidence for this is kept in
    localStorage.
  - Persistence is asked for once, after the first offline write.
  - Sizes are checked against the pack's limits before anything is sent.
  - `QueueDiagnostics` reports the mode, the ownership, depth by state, the
    snapshot size against the budget, the last save, the last sync,
    whether storage is persisted, any notices, and the last failure. Every
    failure has a stable `arca.limen.*` code and an Aegis mapping.
  - `OwnedQueue.Discard` and `QueueSignOut` remove an account's discardable
    entries at sign-out, counted. In-flight entries are kept.
  - Tested against Limen's `FakeStore` and Limen 0.8.0's 32 shared store
    vectors (pinned by digest), and in real Chromium and WebKit tabs.
- The browser verification now runs every page in WebKit as well as
  Chromium (OQ-LIMEN-IDB-006), on Limen 0.8.0.
- **The IndexedDB read cache** (WI-0022; Limen LCP-082..LCP-087).
  `IndexedDbReadCache.openCache host budget` implements the read-cache port
  over `limen.store`:
  - Entries are keyed `[account, namespace, partition]`.
  - Sign-out clears an account with one `deleteRange` over the `[account]`
    prefix.
  - Each namespace has a budget. A save evicts the least recently used
    partitions in the same transaction. `Show` marks a partition used.
  - `Keep` never fails the read that produced an entry; a failure goes to
    `CacheDiagnostics`.
  - `QueueOptions.FreeSpace = Some cache.FreeSpace`: a queue save that hits
    the browser's quota evicts the cache, then tries once more.
  - `LimenDevice.clear` deletes the queue and cache databases, typed
    `Blocked`.
  - Any tab may write the cache.
  - Passes the read-cache conformance suite over the fake, and in real
    Chromium and WebKit.
- **The one-time move of the localStorage queue into IndexedDB**
  (WI-0020; Limen LCP-066, LCP-067; DF-ARCA-2026-0008). The IndexedDB store
  runs the move's next step on every `Load`:
  - **Copy:** a `putIf` of the decoded queue, with the SHA-256 marker of
    the localStorage text, fenced by the epoch.
  - **Verify:** it reads the queue back and compares it.
  - **Retire:** it removes `arca.queue.<app>[.<dataset>]`.

  A matching marker means only the removal remains. If IndexedDB holds
  entries, the move waits (`LegacyQueuePending`), and nothing is merged or
  dropped. A corrupt or foreign localStorage queue is left in place
  (`LegacyQueueUnreadable`). Tested at every cut point over the fake, with
  a property over arbitrary interruptions, and in Chromium and WebKit tabs.

- **Queue-store conformance suite** (WI-0019; Limen LCP-046, LCP-060,
  LCP-075). `QueueStoreConformance` in `Arca.Core` is one executable
  contract for every `QueueStore`. It checks that an absent queue loads
  nothing; that a round-trip keeps order, sequences, states and policy,
  through the store and after a reopen; that a save replaces the whole
  snapshot; that an over-budget save is `QuotaExceeded` with nothing
  truncated; that another namespace's queue and unreadable text are
  `Corrupt`; that unavailable storage is `Unavailable`; and that a queue
  carrying a credential is refused. A fault the harness cannot arrange is
  reported `Unsupported`, never passed. `QueueStoreConformance.roundTrip`
  serves property tests. The in-memory and localStorage stores pass it.
- **`MemoryQueueStore`**: a `QueueStore` in memory. It encodes, budgets and
  checks the namespace like a durable store, so it serves tests and the
  memory-only durability mode.
- **Read-cache port** (WI-0021; Limen LCP-082..LCP-086, DF-LIMEN-2026-0005
  section 4), pure, in `Arca.Core`:
  - `CacheEntry`: keyed by `[account, namespace, partition]`. It carries the
    change token it reflects, every record's content hash, the record schema
    version and the read time. Only a `Fresh` provider read makes one
    (`ReadCache.entry`).
  - `Cached<'T>` and `Fresh<'T>` are distinct types. A cached value's token
    is a `CachedToken`, not a `ChangeToken`, so it cannot condition a write.
    A compile-failure fixture proves this (LCP-085).
  - `ReadCache.revalidate`: an equal token confirms (`Fresh` at the
    provider's token); a different one asks for a refresh and is shown
    stale; a removed partition is removed; an unreachable provider leaves
    the entry shown as of its token.
  - `ReadCache.load` validates the token and hashes. A failing entry is
    `Corrupt` and is dropped.
  - The `ReadCacheStore` port, the `MemoryReadCache` implementation, and a
    `ReadCacheConformance` suite of 13 cases.
  - `SharedDevicePolicy` (`Ask` | `DiscardOnSignOut`) and `SignOut.plan`.
    Under `Ask`, keeping the unsent changes keeps the account's cache
    (OQ-LIMEN-IDB-002); otherwise sign-out clears it. `Keep` is not offered
    under `DiscardOnSignOut`.

## [0.2.1] — 2026-10-08

A patch release for the offline queue across browser tabs. The `QueueStore`
port, the storage layout and every 0.2.0 API are unchanged; `own` is added.

### Fixed

- **Two tabs no longer lose offline-queue entries** (WI-0024,
  DF-ARCA-2026-0009). Tabs share localStorage, and the queue is saved as one
  snapshot, so a tab saving a stale snapshot overwrote an entry another tab
  had saved. `LocalStorageQueue.store` now fences every save on the stored
  text: it writes only over what it last loaded or saved. Otherwise it fails
  as `QueueStoreFailure.Unavailable`, with nothing written. The `QueueStore`
  port and the storage layout are unchanged, and a 0.2.0 queue is adopted in
  place.

### Added

- **`LocalStorageQueue.own`**: one owner per namespace through a Web Lock,
  with Limen LCP-059's semantics. It returns `Owned store`, `OwnedElsewhere`
  or `OwnershipUnsupported`. `QueueLockRequest` is shaped like Limen's
  coordination `acquire`, and `LocalStorageQueue.lockName` names the lock.
  `LocalStorageQueue.encodeWithin` and `mayReplace` expose the pure steps.
- Multi-tab tests: a deterministic interleaving, properties over arbitrary
  interleavings of tabs (with and without ownership), hand-off on close, and
  ownership moved mid-send (exactly one commit). A real-browser test runs two
  Chromium tabs through Limen's Storage effect and coordination pack.

## [0.2.0] — 2026-10-08

Backlog slices 7–10: conformance and an in-memory provider, integrity of
stored content, the offline change queue, and derived indexes, export and
migration.

### Added

- **Provider conformance suite** (`Conformance`, ARCA-TEST-001). Eighteen
  cases run through the provider-neutral interface against a fresh subject
  each. A harness arranges faults, and one that cannot is reported
  `Unsupported`, never `Passed`.
- **In-memory provider** (`InMemory`, `InMemoryStore`). A pure, deterministic
  implementation of the storage contract, with faults you can arrange
  (OutcomeUnknown landed or lost, rate limit, revoked credential, read-only,
  listing limit, size limit), for consumers' tests.
- **`Operation.requireChangeToken`.** An operation may also be conditioned on
  the provider's whole state; if the state has moved, the result is a typed
  `StaleChangeToken`.
- **`GitHubConfig.MaxObjectBytes` and `ListingLimit`.** The adapter now
  refuses an oversized write up front with `ObjectTooLarge`.

- **Real-browser verification** (`verification/browser`, ARCA-TEST-003).
  - A Limen engine runs Arca's GitHub adapter on the .NET WebAssembly
    runtime, with Limen 0.7.1's `BrowserKernel` executing every request
    through `fetch` in Chromium.
  - It commits a record and reads it back against a simulated GitHub,
    including a ref update whose answer is lost: Limen reports it as
    `OutcomeUnknown`, and Arca reconciles it as landed without resending.
  - CI runs it on every pull request (`browser-verification.yml`).

- **Integrity of stored content** (ARCA-INT-001..004).
  - `Integrity.validate` checks every record read: size, canonical envelope,
    the id and type its path names, and schema support. Each failure is a
    typed `IntegrityFailure`.
  - `Integrity.unchanged` and `immutableUnchanged` detect content-hash
    changes.
  - `Integrity.origin` and `externalEdits` tell Arca commits from edits made
    outside the application.
  - `StorageProvider.History` (both providers) lists the commits that
    touched an object, with their origin.
  - Both providers refuse, as `IntegrityRefused`, to update or delete a record
    whose stored state is not a valid record, and to change or delete an
    immutable record.
  - Three new conformance cases cover this.

- **Offline change queue** (`OfflineQueue`, `OfflineSync`, ARCA-OFF-001..006).
  - The queue is plain data: ordered entries with idempotency keys, expected
    revisions and states (pending, in flight, synchronized, conflicted,
    outcome unknown, refused, abandoned). An application can inspect it, and
    `OfflineQueue.status` never reports unsynchronized work as synchronized.
  - Offline writes are opt-in: under `OfflinePolicy.ReadOnlyWhenOffline`,
    `enqueue` refuses with `OfflineWritesDisabled`.
  - `OfflineSync.step` and `run` synchronize in strict order and write ahead:
    an entry is persisted as in flight before it is sent. After a restart an
    in-flight entry becomes `OutcomeUnknown` and is reconciled, never resent
    blindly. A conflicted or refused entry blocks the entries after it until
    the application revises (`revise`) or abandons (`abandon`) it.
  - The queue is persisted through a `QueueStore` port. Its first adapter,
    `Arca.GitHub.LocalStorageQueue`, describes Limen `Storage` effect requests
    as data. It enforces a size budget, so an over-budget queue fails whole
    with `QuotaExceeded` and is never truncated (DF-ARCA-2026-0005). A Limen
    IndexedDB adapter can replace it later (WI-0016).

- **Snapshots** (`Snapshot.take`). A snapshot is every object a namespace
  holds, read between two equal change tokens.
  - It excludes the application's dataset sub-namespaces.
  - A partial listing fails as `Incomplete`. If the namespace keeps changing,
    the result is `Unstable`.
- **Rebuildable derived indexes** (`Derived`, ARCA-MIG-001).
  - An `IndexDefinition` is a pure projection over validated records.
  - Each index records its source set (count, and a hash over each path and
    content hash) and is stored under `derived/indexes/`.
  - `check` returns Current, Stale, OtherVersion or Missing, and `compare`
    gives the differences between two indexes.
  - `rebuild` is idempotent and conditioned on the change token. It refuses
    to build on a record that does not validate.
- **Canonical export** (`Export`, ARCA-MIG-003). An export is a canonical JSON
  archive of everything a namespace stores, byte for byte, with each object's
  SHA-256. `decode` verifies every hash.
- **Migration workflow** (`Migration`, ARCA-MIG-002, ARCA-LOC-009;
  DF-ARCA-2026-0008).
  - It validates, copies, verifies and activates into a different location,
    with an optional record transform for schema migrations.
  - Progress is kept in the target manifest, so a run is resumable and
    idempotent. The source is untouched until `Migration.retire`, an explicit
    step conditioned on the source being unchanged.
  - Manifest phases gain `completed` and `retired`, and `ManifestProblem`
    gains `Retired`.
- **`Layout.keyOf`.** It returns the record key an authoritative path names.

### Changed

- **Reflection-free compilation.** Both packages compile with
  `--reflectionfree`, as Limen's engines do, so a trimmed browser WASM host
  keeps no F# printf. `LocationError.describe` and `JsonError.describe` give
  readable messages.

## [0.1.0] — 2026-10-08

The first release: the slices Chrona's storage needs (backlog slices 1–6).
It ships as Sigstore-attested GitHub release assets, which Conditor installs
into a local feed. nuget.org publication is dormant until `NUGET_USER` exists
(DF-ARCA-2026-0006).

### Arca.Core (pure: no I/O, clock or randomness)

- **Capability model.** Provider-neutral capabilities, with explicit refusal
  of anything a provider does not declare (ARCA-ARCH-003). The `StorageProvider`
  interface and typed `StorageFailure`.
- **Data location.**
  - The location (repository, branch, base path) is configured per deployment.
  - Each application owns its namespace, which cannot be escaped, and never
    assumes it is alone in the repository.
  - Dataset sub-namespaces may live in another repository.
  - The environment identity is part of every binding.
  - Production data in a public repository needs an explicit override.
  - Changing a location requires a migration (ARCA-LOC).
- **Records.**
  - Canonical JSON (format 1) with exact decimal numbers and content hashes.
  - A closed record envelope with a stable id inside the record.
  - Schema support decisions, deterministic partitioned layout, and
    application and dataset manifests (ARCA-REC).
- **Concurrency and commits.**
  - Conditional changes, typed conflicts, and a three-way merge over record
    sets.
  - The deterministic commit message with `Arca-*` trailers, and credential
    guards (ARCA-CON, ARCA-COMMIT).
- **Credentials.**
  - A redacting `AccessToken` and the `TokenProvider` port; Arca has no Fides
    dependency.
  - The non-secret identity and capability snapshot (ARCA-AUTH).

### Arca.GitHub (effects described as data; the host executes HTTP)

- **Conversations.** `Conversation<'a>` (Send, Wait, RequestToken, Done) can
  be driven by a Limen engine step by step, or by `Conversation.run`.
- **Identity.** `Identity.resolve` reads the identity, the repository and the
  branch rulesets.
- **`GitHubStorage`.**
  - `read`, `list`, `measure`, `changeToken`, `commit` and `reconcile`, and
    `provider` for async hosts.
  - One atomic commit per operation through one fast-forward ref update.
  - Expectations are checked at the exact head, and fast-forward races are
    resolved without lost updates.
  - An unknown outcome is reconciled through the candidate commit or the
    idempotency key.
  - ETag and immutable caching, rate-limit evidence, back-off with
    deterministic jitter, and typed size and partial-listing results (ARCA-API,
    ARCA-OUT).
- **Failures.** Operational failures are classified through Aegis's GitHub
  failure model (ARCA-ARCH-007).
