/// The offline queue when the browser's storage is full, or when IndexedDB
/// cannot be written: opening frees space as saving does, and a queue left in
/// IndexedDB is reported, never silently out of reach.
module Arca.Tests.LimenFullStorageTests

open Arca
open Arca.GitHub
open Arca.Limen
open Arca.Tests.LimenHarness
open Limen.Store
open Xunit

type private Abort = Limen.Contract.Store.Types.AbortReason
type private Mode = Limen.Contract.Store.Types.TransactionMode
type private Reply = Limen.Contract.Store.Types.StoreResult

/// A host whose queue database has no room for a write while `full` holds.
let private withoutRoom (full: bool ref) (host: LimenHost) =
    { host with
        Store =
            fun request ->
                match request with
                | Wire.Request.Transact(IndexedDbQueue.Database, Mode.Readwrite, _) when full.Value -> async { return Reply.Aborted(Abort.Quota, None, None) }
                | other -> host.Store other }

/// Options that free space by `freed`, counting how often they are asked.
let private freeing (full: bool ref) (asked: int ref) (freed: bool) =
    { QueueOptions.standard with
        FreeSpace =
            Some(fun () ->
                async {
                    asked.Value <- asked.Value + 1
                    if freed then full.Value <- false
                    return freed
                }) }

/// Saves a queue in IndexedDB as one tab, which then closes.
let private kept (origin: Origin) (queue: OfflineQueue) =
    let first = own origin "first" |> owned
    first.Store.Save queue |> run |> ok
    first.Release() |> run

/// The unsent and abandoned entries each notice counts.
let private pending (queue: OwnedQueue) =
    Assert.Equal<QueueNotice list>(queue.Notices, (queue.Diagnostics()).Notices)
    queue.Notices |> List.choose (function QueueNotice.IndexedDbQueuePending entries -> Some(entries |> Option.map (List.sumBy (fun person -> person.Unsent + (person.Abandoned |> Map.values |> Seq.sum)))) | _ -> None)

let private openFull (origin: Origin) options =
    LimenQueue.own (withoutRoom (ref true) (origin.Host "a")) options chrona |> run |> owned

[<Fact>]
let ``opening the queue frees space and tries once more when storage is full, as a save does (LCP-087)`` () =
    let origin = Origin()
    kept origin (empty |> enqueue "a" |> enqueue "b")
    let full, asked = ref true, ref 0

    let queue = LimenQueue.own (withoutRoom full (origin.Host "a")) (freeing full asked true) chrona |> run |> owned

    Assert.Equal(DurabilityMode.IndexedDb, queue.Mode)
    Assert.Equal(1, asked.Value)
    Assert.Equal<string list>([ "offline-a"; "offline-b" ], queue.Store.Load() |> run |> ok |> Option.get |> keysOf)

[<Fact>]
let ``opening with the read cache in the way evicts the cache and nothing unsent`` () =
    let origin = Origin()
    kept origin (empty |> enqueue "a")
    let cache = IndexedDbReadCache.openCache (origin.Host "a") IndexedDbReadCache.DefaultBudget |> run |> ok
    cache.Store.Save(ReadCacheConformance.sample chrona "alice" "p" "t-1") |> run |> ok
    let before = storedRecord origin |> Option.get
    let full = ref true

    let free () =
        async {
            let! freed = cache.FreeSpace()
            full.Value <- not freed
            return freed
        }

    let queue = LimenQueue.own (withoutRoom full (origin.Host "a")) { QueueOptions.standard with FreeSpace = Some free } chrona |> run |> owned

    Assert.Equal(DurabilityMode.IndexedDb, queue.Mode)
    Assert.Empty(cache.Store.Partitions "alice" (ReadCache.namespaceId chrona) |> run |> ok)
    Assert.Equal({ before with Epoch = before.Epoch + 1L }, storedRecord origin |> Option.get)

[<Fact>]
let ``opening asks for space once, and falls back when none was freed or it did not help`` () =
    for freed in [ true; false ] do
        let origin = Origin()
        kept origin (empty |> enqueue "a")
        let asked = ref 0
        // `ref true` here is never cleared: freeing does not help.
        let queue = openFull origin (freeing (ref true) asked freed)
        Assert.Equal(DurabilityMode.LocalStorage LocalStorageQueue.DefaultBudget, queue.Mode)
        Assert.Equal(1, asked.Value)

[<Fact>]
let ``a tab that claimed while space was being freed keeps the queue`` () =
    let origin = Origin()
    kept origin (empty |> enqueue "a")
    let full = ref true

    let free () =
        async {
            let current = storedRecord origin |> Option.get
            writeRecord origin { current with Epoch = current.Epoch + 1L }
            full.Value <- false
            return true
        }

    match LimenQueue.own (withoutRoom full (origin.Host "a")) { QueueOptions.standard with FreeSpace = Some free } chrona |> run with
    | QueueOpening.OwnedElsewhere -> ()
    | _ -> failwith "expected OwnedElsewhere"

[<Fact>]
let ``moving the localStorage queue frees space and tries once more when storage is full (LCP-066)`` () =
    let origin = Origin()
    let store = LocalStorageQueue.store origin.LocalStorage.Execute LocalStorageQueue.DefaultBudget chrona
    store.Load() |> run |> ok |> ignore
    store.Save(empty |> enqueue "old") |> run |> ok
    let full, asked = ref false, ref 0
    let queue = LimenQueue.own (withoutRoom full (origin.Host "a")) (freeing full asked true) chrona |> run |> owned
    full.Value <- true

    Assert.Equal<string list>([ "offline-old" ], queue.Store.Load() |> run |> ok |> Option.map keysOf |> Option.defaultValue [])
    Assert.Equal(1, asked.Value)

[<Fact>]
let ``falling back to localStorage reports how many entries IndexedDB still holds`` () =
    let origin = Origin()
    let held = empty |> enqueue "a" |> enqueue "b" |> enqueue "c"
    let token = InMemoryStore().Provider.ChangeToken chrona |> run |> ok
    kept origin (held |> OfflineQueue.markInFlight 1L token |> ok |> OfflineQueue.abandon 2L "not needed" |> ok)

    let queue = openFull origin QueueOptions.standard
    Assert.Equal(DurabilityMode.LocalStorage LocalStorageQueue.DefaultBudget, queue.Mode)
    Assert.Equal<int option list>([ Some 3 ], pending queue)

    match queue.Notices with
    | [ QueueNotice.IndexedDbQueuePending(Some [ alice ]) ] ->
        Assert.Equal(("alice", 2, 1), (alice.Actor, alice.Unsent, alice.MayHaveLanded))
        Assert.Equal<Map<string, int>>(Map [ "not needed", 1 ], alice.Abandoned)
    | other -> failwith $"expected one person's counts, got {other}"

    // It stays said while the page works on, and the entries stay in place.
    queue.Store.Load() |> run |> ok |> ignore
    queue.Store.Save(empty |> enqueue "new") |> run |> ok
    Assert.Equal<int option list>([ Some 3 ], pending queue)
    Assert.Equal(3, (storedQueue origin |> Option.get).Entries.Length)

[<Fact>]
let ``falling back to memory reports the queue left in IndexedDB too`` () =
    let origin = Origin()
    kept origin (empty |> enqueue "a")
    let queue = openFull origin { QueueOptions.standard with Order = [ DurabilityChoice.IndexedDb; DurabilityChoice.MemoryOnly ] }
    Assert.Equal(DurabilityMode.MemoryOnly, queue.Mode)
    Assert.Equal<int option list>([ Some 1 ], pending queue)

[<Fact>]
let ``a fallback with nothing left in IndexedDB says nothing`` () =
    let origin = Origin()
    Assert.Empty(pending (openFull origin QueueOptions.standard))

    let token = InMemoryStore().Provider.ChangeToken chrona |> run |> ok
    let sent = empty |> enqueue "a" |> OfflineQueue.markInFlight 1L token |> ok
    let synchronized = { sent with entries = sent.Entries |> List.map (fun entry -> { entry with state = EntryState.synchronized "t-2" }) }
    let other = Origin()
    kept other synchronized
    Assert.Empty(pending (openFull other QueueOptions.standard))

[<Fact>]
let ``entries that cannot be read are reported as unknown, never as none`` () =
    for text in [ "not a queue"; """{"arcaQueue":99,"entries":[]}""" ] do
        let origin = Origin()
        kept origin (empty |> enqueue "a")
        plantQueueText origin text
        Assert.Equal<int option list>([ None ], pending (openFull origin QueueOptions.standard))

[<Fact>]
let ``IndexedDB that cannot be opened is unknown when this device held unsent changes, and nothing otherwise`` () =
    for fault in [ FakeFault.Missing; FakeFault.OpenFails "UnknownError" ] do
        let origin = Origin()
        kept origin (empty |> enqueue "a")
        origin.Inject "a" fault
        Assert.Equal<int option list>([ None ], pending (LimenQueue.own (origin.Host "a") QueueOptions.standard chrona |> run |> owned))

        let fresh = Origin()
        fresh.Inject "a" fault
        Assert.Empty(pending (LimenQueue.own (fresh.Host "a") QueueOptions.standard chrona |> run |> owned))

[<Fact>]
let ``a database another page recreated still reports the lost changes (LCP-062)`` () =
    let origin = Origin()
    kept origin (empty |> enqueue "a")
    origin.Inject "a" FakeFault.StorageCleared
    // Something opens the database first, as looking at the device does.
    Assert.Equal(None, storedRecord origin)

    let queue = own origin "a" |> owned
    Assert.Equal<QueueNotice list>([ QueueNotice.LocalQueueLost ], queue.Notices)

/// A host where opening a database fails for lack of room while `full` holds:
/// every one, the probe of `availability` included, or the queue's only.
let private cannotOpen (full: bool ref) (probe: bool) (host: LimenHost) =
    { host with
        Store =
            fun request ->
                match request with
                | Wire.Request.Availability when full.Value && probe ->
                    async { return Reply.Availability(Limen.Contract.Store.Types.AvailabilityClass.Broken, Some "QuotaExceededError") }
                | Wire.Request.Open(IndexedDbQueue.Database, _, _, _) when full.Value -> async { return Reply.Unavailable "QuotaExceededError" }
                | other -> host.Store other }

[<Fact>]
let ``a database that cannot be opened for lack of room asks for space and opens (LCP-087)`` () =
    for probe in [ false; true ] do
        let origin = Origin()
        kept origin (empty |> enqueue "a")
        let full, asked = ref true, ref 0
        let queue = LimenQueue.own (cannotOpen full probe (origin.Host "a")) (freeing full asked true) chrona |> run |> owned
        Assert.Equal(DurabilityMode.IndexedDb, queue.Mode)
        Assert.Equal(1, asked.Value)
        Assert.Equal<string list>([ "offline-a" ], queue.Store.Load() |> run |> ok |> Option.get |> keysOf)

[<Fact>]
let ``a database that still cannot be opened falls back, and says so when changes may be there`` () =
    let origin = Origin()
    kept origin (empty |> enqueue "a")
    let asked = ref 0
    let queue = LimenQueue.own (cannotOpen (ref true) true (origin.Host "a")) (freeing (ref true) asked true) chrona |> run |> owned
    Assert.Equal(DurabilityMode.LocalStorage LocalStorageQueue.DefaultBudget, queue.Mode)
    Assert.Equal(1, asked.Value)
    Assert.Equal<int option list>([ None ], pending queue)

[<Fact>]
let ``memory used because Web Locks are missing reports the queue left in IndexedDB, and claims nothing`` () =
    let origin = Origin()
    kept origin (empty |> enqueue "a" |> enqueue "b")
    let before = storedRecord origin
    origin.Locks.Supported <- false

    let queue = LimenQueue.own (origin.Host "a") QueueOptions.standard chrona |> run |> owned
    Assert.Equal(DurabilityMode.MemoryOnly, queue.Mode)
    Assert.Equal<int option list>([ Some 2 ], pending queue)
    Assert.Equal(before, storedRecord origin)

    // Unknown where IndexedDB cannot be read; nothing where it was never declared.
    origin.Inject "c" (FakeFault.OpenFails "UnknownError")
    Assert.Equal<int option list>([ None ], pending (LimenQueue.own (origin.Host "c") QueueOptions.standard chrona |> run |> owned))
    let memoryOnly = { QueueOptions.standard with Order = [ DurabilityChoice.MemoryOnly ] }
    Assert.Empty(pending (LimenQueue.own (origin.Host "a") memoryOnly chrona |> run |> owned))
