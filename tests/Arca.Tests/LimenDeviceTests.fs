/// Clearing this device (LCP-070, LCP-086): nothing the provider has not
/// confirmed is deleted before somebody was told, and the check and the
/// deletion are one step, so another tab cannot lose a change in between.
module Arca.Tests.LimenDeviceTests

open Arca
open Arca.GitHub
open Arca.Limen
open Arca.Tests.LimenHarness
open Limen.Store
open Xunit

type private Mode = Limen.Contract.Store.Types.TransactionMode
type private Reply = Limen.Contract.Store.Types.StoreResult

let private alice = AccountId.ProviderSubject("github", "1001")
let private bob = AccountId.ProviderSubject("github", "2002")
let private signingOut account = { Account = account; Legacy = None }
let private onlyAlice = ClearScope.Account(signingOut alice)

let private queued account identity key queue =
    OfflineQueue.enqueueFor account at (operationAs identity key) queue |> ok |> fst

let private mine key queue = queued alice "Alice" key queue

/// A second namespace of the same application, on the same device.
let private archive =
    Namespace.ofDataset
        { Application = AppId.create "chrona" |> ok
          Environment = { Kind = EnvironmentKind.Test; Name = "limen" }
          Location = DataLocation.create "acme" "data" "main" "apps" |> ok }
        (DatasetId.create "archive" |> ok)
        None
    |> ok

let private archiveKey = IndexedDbQueue.recordKey archive

/// Saves a queue as one tab, which keeps it open.
let private saved (origin: Origin) tab queue =
    let held = own origin tab |> owned
    held.Store.Save queue |> run |> ok
    held

/// Plants a record under any key, as another page of the application would.
let private plant origin key queue =
    writeRecord origin { Namespace = key; Epoch = 1L; Queue = Some(OfflineQueue.encode queue |> ok); Migrated = None }

let private readKey (origin: Origin) key =
    let execute = (origin.Executor "inspector").Execute
    let opened = IndexedDbQueue.openDatabase execute |> run |> ok
    IndexedDbQueue.read execute (Connection.Open opened) key |> run |> ok

let private cached (origin: Origin) =
    let cache = IndexedDbReadCache.openCache (origin.Host "reader") IndexedDbReadCache.DefaultBudget |> run |> ok
    cache.Store.Load(ReadCacheConformance.sample chrona "alice" "p" "t-1" |> _.Key) |> run |> ok |> Option.isSome

let private cacheOne (origin: Origin) =
    let cache = IndexedDbReadCache.openCache (origin.Host "reader") IndexedDbReadCache.DefaultBudget |> run |> ok
    cache.Store.Save(ReadCacheConformance.sample chrona "alice" "p" "t-1") |> run |> ok

let private inspect (origin: Origin) tab = LimenDevice.inspect (origin.Host tab) |> run |> ok

/// The tab's host, running `act` once, just before its first write to the
/// queue database, or the deletion of that database, reaches the browser.
let private interrupted (origin: Origin) tab (act: unit -> unit) =
    let host = origin.Host tab
    let armed = ref true

    { host with
        Store =
            fun request ->
                match request with
                | Wire.Request.Transact(IndexedDbQueue.Database, Mode.Readwrite, _)
                | Wire.Request.DeleteDatabase IndexedDbQueue.Database when armed.Value ->
                    armed.Value <- false
                    act ()
                    host.Store request
                | _ -> host.Store request }

let private expectCleared outcome =
    match outcome with
    | DeviceClearing.Cleared cleared ->
        Assert.Equal(Ok(), cleared.Cache)
        cleared
    | DeviceClearing.Refused(reason, _) -> failwith $"expected Cleared, got Refused {reason}"
    | DeviceClearing.Failed failure -> failwith $"expected Cleared, got Failed {failure.Code}"

let private expectRefused (reason: ClearRefusal) outcome =
    match outcome with
    | DeviceClearing.Refused(given, contents) ->
        Assert.Equal(reason, given)
        contents
    | DeviceClearing.Cleared _ -> failwith $"expected Refused {reason}, got Cleared"
    | DeviceClearing.Failed failure -> failwith $"expected Refused {reason}, got Failed {failure.Code}"

let private entry account identity unsent landed abandoned =
    { AccountId = account
      Actor = identity
      Identity = identity
      Unsent = unsent
      MayHaveLanded = landed
      Abandoned = abandoned }

[<Fact>]
let ``looking at the device counts per queue and account, and changes nothing`` () =
    let origin = Origin()
    let token = InMemoryStore().Provider.ChangeToken chrona |> run |> ok

    let queue =
        empty |> mine "a1" |> mine "a2" |> mine "a3" |> queued bob "Bob" "b1" |> enqueueAs "Alice" "old"
        |> OfflineQueue.markInFlight 1L token |> ok
        |> OfflineQueue.abandon 2L "not needed" |> ok

    let sent = { queue with entries = queue.Entries |> List.map (fun e -> if e.Sequence = 3L then { e with state = EntryState.synchronized "t-2" } else e) }
    saved origin "a" sent |> ignore
    plant origin archiveKey (empty |> mine "x")
    plant origin "arca.queue.zeta" empty
    let before = storedRecord origin, readKey origin archiveKey

    let contents = inspect origin "b"

    Assert.Equal<DeviceQueue list>(
        [ { Namespace = IndexedDbQueue.recordKey chrona
            Entries =
              Some
                  [ entry (Some(AccountId.toWire alice)) "Alice" 1 1 (Map [ "not needed", 1 ])
                    entry (Some(AccountId.toWire bob)) "Bob" 1 0 Map.empty
                    entry None "Alice" 1 0 Map.empty ] }
          { Namespace = archiveKey
            Entries = Some [ entry (Some(AccountId.toWire alice)) "Alice" 1 0 Map.empty ] } ],
        contents.Queues
    )

    Assert.Equal(5, contents.Waiting)
    Assert.False contents.Unreadable
    Assert.Equal(before, (storedRecord origin, readKey origin archiveKey))

[<Fact>]
let ``looking at the device leaves this page's own open queue working`` () =
    let origin = Origin()
    let queue = saved origin "a" (empty |> mine "a1")
    let host = origin.Host "a"
    let opens () = origin.Requests "a" |> List.filter (function Wire.Request.Open(IndexedDbQueue.Database, _, _, _) -> true | _ -> false) |> List.length
    let before = opens ()

    Assert.Equal(1, (LimenDevice.inspect host |> run |> ok).Waiting)

    // Opening again would close the connection a save may be using.
    Assert.Equal(before, opens ())
    Assert.Equal(Ok(), queue.Store.Save(empty |> mine "a1" |> mine "a2") |> run)

[<Fact>]
let ``clearing refuses with the counts while entries wait, and deletes nothing`` () =
    for queue in [ empty |> mine "a1" |> mine "a2"; empty |> mine "a1" |> mine "a2" |> OfflineQueue.abandon 1L "not needed" |> ok ] do
        let origin = Origin()
        let held = saved origin "a" queue
        cacheOne origin
        let before = storedRecord origin

        let contents = LimenDevice.clearSent (origin.Host "b") |> run |> expectRefused ClearRefusal.Waiting

        Assert.Equal(2, contents.Waiting)
        Assert.Equal(before, storedRecord origin)
        Assert.True(cached origin)
        // The owner works on undisturbed.
        Assert.Equal(Ok(), held.Store.Save(queue |> mine "a3") |> run)

[<Fact>]
let ``with everything synchronized, clearing empties the queue and deletes the cache`` () =
    let origin = Origin()
    let queue = empty |> mine "a1"
    saved origin "a" { queue with entries = queue.Entries |> List.map (fun e -> { e with state = EntryState.synchronized "t-2" }) } |> ignore
    cacheOne origin

    let cleared = LimenDevice.clearSent (origin.Host "b") |> run |> expectCleared

    Assert.Equal(0, cleared.Deleted.Waiting)
    Assert.Equal(None, storedQueue origin)
    Assert.False(cached origin)

[<Fact>]
let ``a device never used clears without error`` () =
    let origin = Origin()
    let cleared = LimenDevice.clearSent (origin.Host "a") |> run |> expectCleared
    Assert.Empty cleared.Deleted.Queues
    Assert.Empty cleared.Remaining.Queues

[<Fact>]
let ``a change another tab saves between the look and the deletion is kept`` () =
    let origin = Origin()
    let other = own origin "a" |> owned
    let host = interrupted origin "b" (fun () -> other.Store.Save(empty |> mine "late") |> run |> ok)

    let contents = LimenDevice.clearSent host |> run |> expectRefused ClearRefusal.Waiting

    Assert.Equal(1, contents.Waiting)
    Assert.Equal<string list>([ "offline-late" ], storedQueue origin |> Option.get |> keysOf)
    Assert.Equal(Ok(), other.Store.Save(empty |> mine "late" |> mine "later") |> run)

[<Fact>]
let ``told of the entries, clearing deletes exactly them, and a tab still open cannot bring them back`` () =
    let origin = Origin()
    let other = saved origin "a" (empty |> mine "a1" |> mine "a2")
    plant origin archiveKey (empty |> mine "x")
    cacheOne origin
    let told = inspect origin "b"

    let cleared = LimenDevice.clearSeen (origin.Host "b") onlyAlice told |> run |> expectCleared

    Assert.Equal(3, cleared.Deleted.Waiting)
    Assert.Equal(None, storedQueue origin)
    Assert.Equal(None, readKey origin archiveKey |> Option.bind _.Queue)
    Assert.False(cached origin)

    // The tab that held the queue is told; it writes nothing.
    Assert.Equal(Error QueueStoreFailure.Unavailable, other.Store.Save(empty |> mine "a1" |> mine "a2" |> mine "a3") |> run)
    Assert.Equal(OwnershipState.OwnedElsewhere, (other.Diagnostics()).Ownership)
    Assert.Equal(None, storedQueue origin)

    // The next owner starts empty, and is not told that the browser lost it.
    other.Release() |> run
    let next = own origin "c" |> owned
    Assert.Empty next.Notices
    Assert.Equal(Ok None, next.Store.Load() |> run)
    Assert.Equal(Ok(), next.Store.Save(empty |> mine "new") |> run)

[<Fact>]
let ``deleting what was confirmed is not reported later as the browser's loss`` () =
    let origin = Origin()
    (saved origin "a" (empty |> mine "a1")).Release() |> run
    LimenDevice.clearSeen (origin.Host "b") onlyAlice (inspect origin "b") |> run |> expectCleared |> ignore
    origin.Inject "a" FakeFault.StorageCleared
    Assert.Empty((own origin "a" |> owned).Notices)

[<Fact>]
let ``the confirmation fails when the count or the entries changed`` () =
    let changes =
        [ "one more", (fun (q: OfflineQueue) -> q |> mine "a3")
          "one fewer", (fun _ -> empty |> mine "a1")
          "the same count, another change", (fun _ -> empty |> mine "a1" |> mine "other")
          "another state", (fun q -> OfflineQueue.abandon 1L "no" q |> ok) ]

    for name, change in changes do
        for whileClearing in [ false; true ] do
            let origin = Origin()
            let queue = empty |> mine "a1" |> mine "a2"
            let other = saved origin "a" queue
            let told = inspect origin "b"
            let act () = other.Store.Save(change queue) |> run |> ok
            let host = if whileClearing then interrupted origin "b" act else (act (); origin.Host "b")

            let now = LimenDevice.clearSeen host onlyAlice told |> run |> expectRefused ClearRefusal.Changed

            Assert.True((storedQueue origin = Some(change queue)), name)
            // The answer carries what is there now, so it can be confirmed anew.
            LimenDevice.clearSeen (origin.Host "b") onlyAlice now |> run |> expectCleared |> ignore
            Assert.Equal(None, storedQueue origin)

[<Fact>]
let ``another tab opening the queue changes no entry, so the confirmation stands`` () =
    for whileClearing in [ false; true ] do
        let origin = Origin()
        (saved origin "a" (empty |> mine "a1")).Release() |> run
        let told = inspect origin "b"
        let act () = own origin "c" |> owned |> ignore
        let host = if whileClearing then interrupted origin "b" act else (act (); origin.Host "b")
        LimenDevice.clearSeen host onlyAlice told |> run |> expectCleared |> ignore
        Assert.Equal(None, storedQueue origin)

[<Fact>]
let ``another account's entries, or entries that name none, are never deleted unasked`` () =
    let unnamed = empty |> mine "a1" |> enqueueAs "Alice" "old"

    for queue in [ empty |> mine "a1" |> queued bob "Alice" "b1"; unnamed ] do
        let origin = Origin()
        saved origin "a" queue |> ignore
        let told = inspect origin "b"
        LimenDevice.clearSeen (origin.Host "b") onlyAlice told |> run |> expectRefused ClearRefusal.OtherAccounts |> ignore
        Assert.Equal(Some queue, storedQueue origin)

        // Asked for explicitly, everyone's go.
        LimenDevice.clearSeen (origin.Host "b") ClearScope.EveryAccount told |> run |> expectCleared |> ignore
        Assert.Equal(None, storedQueue origin)

    // Naming the identity the unnamed entries were recorded with is explicit too.
    let origin = Origin()
    saved origin "a" unnamed |> ignore
    let scope = ClearScope.Account { Account = alice; Legacy = Some "Alice" }
    LimenDevice.clearSeen (origin.Host "b") scope (inspect origin "b") |> run |> expectCleared |> ignore

[<Fact>]
let ``another account's entries in another queue of the device refuse the clear too`` () =
    let origin = Origin()
    saved origin "a" (empty |> mine "a1") |> ignore
    plant origin archiveKey (empty |> queued bob "Bob" "b1")
    LimenDevice.clearSeen (origin.Host "b") onlyAlice (inspect origin "b") |> run |> expectRefused ClearRefusal.OtherAccounts |> ignore
    Assert.True((storedQueue origin).IsSome)
    Assert.True((readKey origin archiveKey |> Option.bind _.Queue).IsSome)

[<Fact>]
let ``a queue that cannot be read is never deleted, whoever confirms, nor anything beside it`` () =
    let halfEmoji = OfflineQueue.encode (empty |> mine "a1") |> ok |> _.Replace("note a1", "note \\ud83d")

    for text in [ "not a queue"; """{"arcaQueue":99,"entries":[]}"""; halfEmoji ] do
        let origin = Origin()
        saved origin "a" (empty |> mine "a1") |> ignore
        writeRecord origin { Namespace = archiveKey; Epoch = 4L; Queue = Some text; Migrated = None }
        let told = inspect origin "b"
        Assert.True told.Unreadable
        Assert.Contains({ Namespace = archiveKey; Entries = None }, told.Queues)

        for attempt in
            [ LimenDevice.clearSent (origin.Host "b")
              LimenDevice.clearSeen (origin.Host "b") onlyAlice told
              LimenDevice.clearSeen (origin.Host "b") ClearScope.EveryAccount told ] do
            attempt |> run |> expectRefused ClearRefusal.Unreadable |> ignore

        Assert.Equal(Some text, readKey origin archiveKey |> Option.bind _.Queue)
        Assert.True((storedQueue origin).IsSome)

[<Fact>]
let ``a record that is not a queue record at all refuses the clear`` () =
    let origin = Origin()
    saved origin "a" (empty |> mine "a1") |> ignore
    let raw = Codec.record (fun (key: string) -> Codec.fields [ Codec.field "namespace" Codec.string key ]) (Codec.required "namespace" Codec.string)
    let execute = (origin.Executor "inspector").Execute
    let opened = IndexedDbQueue.openDatabase execute |> run |> ok
    Transaction.readWrite IndexedDbQueue.Database [ Op.put IndexedDbQueue.Records raw "arca.queue.strange" ] |> ok |> Store.transact execute (Connection.Open opened) |> run |> ok |> ignore

    let told = LimenDevice.clearSent (origin.Host "b") |> run |> expectRefused ClearRefusal.Unreadable
    Assert.Contains({ Namespace = "arca.queue.strange"; Entries = None }, told.Queues)

[<Fact>]
let ``a queue another tab creates while clearing is left alone and named`` () =
    let origin = Origin()
    saved origin "a" (empty |> mine "a1") |> ignore
    let told = inspect origin "b"
    let host = interrupted origin "b" (fun () -> plant origin archiveKey (empty |> mine "x"))

    let cleared = LimenDevice.clearSeen host onlyAlice told |> run |> expectCleared

    Assert.Equal<string list>([ archiveKey ], cleared.Remaining.Queues |> List.map _.Namespace)
    Assert.Equal(1, cleared.Remaining.Waiting)
    Assert.True((readKey origin archiveKey |> Option.bind _.Queue).IsSome)
    Assert.Equal(None, storedQueue origin)

[<Fact>]
let ``with storage full, clearing gives up the read cache first and still clears`` () =
    let origin = Origin()
    saved origin "a" (empty |> mine "a1") |> ignore
    cacheOne origin
    let told = inspect origin "b"
    let host = origin.Host "b"
    let full = ref true

    let withoutRoom =
        { host with
            Store =
                fun request ->
                    match request with
                    | Wire.Request.Transact(IndexedDbQueue.Database, Mode.Readwrite, _) when full.Value ->
                        async { return Reply.Aborted(Limen.Contract.Store.Types.AbortReason.Quota, None, None) }
                    | Wire.Request.DeleteDatabase IndexedDbReadCache.Database ->
                        full.Value <- false
                        host.Store request
                    | _ -> host.Store request }

    LimenDevice.clearSeen withoutRoom onlyAlice told |> run |> expectCleared |> ignore
    Assert.Equal(None, storedQueue origin)

[<Fact>]
let ``a cache that could not be deleted is said, with the queue cleared`` () =
    let origin = Origin()
    let host = origin.Host "b"

    let held =
        { host with
            Store =
                fun request ->
                    match request with
                    | Wire.Request.DeleteDatabase _ -> async { return Reply.Blocked }
                    | _ -> host.Store request }

    match LimenDevice.clearSent held |> run with
    | DeviceClearing.Cleared cleared -> Assert.Equal(Error ReadCacheFailure.Blocked, cleared.Cache)
    | _ -> failwith "expected Cleared"

[<Fact>]
let ``IndexedDB that cannot be opened fails, and claims nothing`` () =
    let origin = Origin()
    origin.Inject "a" FakeFault.Missing
    Assert.True(LimenDevice.inspect (origin.Host "a") |> run |> Result.isError)

    match LimenDevice.clearSent (origin.Host "a") |> run with
    | DeviceClearing.Failed _ -> ()
    | _ -> failwith "expected Failed"

[<Fact>]
let ``a localStorage queue already moved is not brought back by clearing`` () =
    let origin = Origin()
    let legacy = LocalStorageQueue.store origin.LocalStorage.Execute LocalStorageQueue.DefaultBudget chrona
    legacy.Load() |> run |> ok |> ignore
    legacy.Save(empty |> mine "old") |> run |> ok
    // The copy committed, but the source could not be removed.
    origin.LocalStorage.FailRemoves <- true
    let queue = own origin "a" |> owned
    Assert.Equal(1, (queue.Store.Load() |> run |> ok |> Option.get).Entries.Length)
    origin.LocalStorage.FailRemoves <- false
    queue.Release() |> run

    LimenDevice.clearSeen (origin.Host "b") onlyAlice (inspect origin "b") |> run |> expectCleared |> ignore

    Assert.Equal(Ok None, (own origin "a" |> owned).Store.Load() |> run)

[<Fact>]
let ``abandoned entries are counted by reason, so the application can tell which still matter`` () =
    let origin = Origin()

    let queue =
        empty |> mine "a1" |> mine "a2" |> mine "a3"
        |> OfflineQueue.abandon 1L "already stored" |> ok
        |> OfflineQueue.abandon 2L "already stored" |> ok
        |> OfflineQueue.abandon 3L "it waits for the person" |> ok

    saved origin "a" queue |> ignore
    let contents = LimenDevice.clearSent (origin.Host "b") |> run |> expectRefused ClearRefusal.Waiting

    Assert.Equal<DeviceEntries list>(
        [ entry (Some(AccountId.toWire alice)) "Alice" 0 0 (Map [ "already stored", 2; "it waits for the person", 1 ]) ],
        contents.Queues |> List.collect (_.Entries >> Option.get)
    )

[<Fact>]
let ``an entry that names only its actor goes when the caller says that exact actor is this account's`` () =
    let actor = ActorId.create "github:1001" |> ok

    let operation key identity =
        Operation.create
            chrona
            { Summary = $"note {key}"
              Actor = { Kind = ActorKind.Human; Id = actor }
              ProviderIdentity = identity
              ExecutionId = None
              CorrelationId = CorrelationId.create $"c-{key}" |> ok
              IdempotencyKey = IdempotencyKey.create $"offline-{key}" |> ok }
            [ Change.Create(RelativePath.parse $"notes/{key}.json" |> ok, "{}") ]
        |> ok

    let old key identity queue = OfflineQueue.enqueue at (operation key identity) queue |> ok |> fst
    let queue = empty |> old "o1" (Some "Alice") |> old "o2" None |> mine "a1"

    let origin = Origin()
    saved origin "a" queue |> ignore
    let host = origin.Host "b"
    let told = inspect origin "b"
    Assert.Equal<string list>([ "github:1001"; "github:1001"; "Alice" ], told.Queues |> List.collect (_.Entries >> Option.get) |> List.map _.Actor)

    // Nothing is guessed: not from the shared display name's owner, nor from a like actor.
    let like = [ "github:100"; "github:10011"; "GitHub:1001" ] |> List.map (ActorId.create >> ok)

    for scope in onlyAlice :: (like |> List.map (fun other -> ClearScope.AccountAndActor(signingOut alice, other))) do
        LimenDevice.clearSeen host scope told |> run |> expectRefused ClearRefusal.OtherAccounts |> ignore

    LimenDevice.clearSeen host (ClearScope.AccountAndActor(signingOut alice, actor)) told |> run |> expectCleared |> ignore
    Assert.Equal(None, storedQueue origin)

[<Fact>]
let ``saying whose an actor is never takes an entry that records another account`` () =
    let origin = Origin()
    saved origin "a" (empty |> queued bob "Alice" "b1") |> ignore
    let scope = ClearScope.AccountAndActor(signingOut alice, ActorId.create "Alice" |> ok)
    LimenDevice.clearSeen (origin.Host "b") scope (inspect origin "b") |> run |> expectRefused ClearRefusal.OtherAccounts |> ignore

[<Fact>]
let ``erasing the device removes the marks of its queues, so no loss is reported afterwards`` () =
    let origin = Origin()
    (saved origin "a" (empty |> mine "a1")).Release() |> run
    let second = LimenQueue.own (origin.Host "a") indexedDbOnly archive |> run |> owned
    second.Store.Save(empty |> mine "x") |> run |> ok
    second.Release() |> run

    Assert.Equal(Ok(), LimenDevice.clear (origin.Host "a") |> run)

    for ns in [ chrona; archive ] do
        Assert.Empty((LimenQueue.own (origin.Host "a") indexedDbOnly ns |> run |> owned).Notices)

[<Fact>]
let ``an erase that was blocked keeps the marks`` () =
    let origin = Origin()
    saved origin "a" (empty |> mine "a1") |> ignore
    let host = origin.Host "b"

    let blocked =
        { host with
            Store =
                fun request ->
                    match request with
                    | Wire.Request.DeleteDatabase _ -> async { return Reply.Blocked }
                    | _ -> host.Store request }

    Assert.Equal(Error(IndexedDbQueue.Database, ReadCacheFailure.Blocked), LimenDevice.clear blocked |> run)
    Assert.True(origin.LocalStorage.Items.ContainsKey(IndexedDbQueue.heldKey chrona))

/// Six queues of one person, together over a transaction limit that each fits.
let private large () =
    let origin = Origin(limits = { MaxValueBytes = 20_000L; MaxTransactionBytes = 45_000L })
    let filled = [ 1..15 ] |> List.fold (fun queue n -> queue |> mine $"k{n}") empty
    let keys = [ 1..6 ] |> List.map (fun n -> $"arca.queue.chrona.org{n}")
    keys |> List.iter (fun key -> plant origin key filled)
    origin, keys, filled

[<Fact>]
let ``queues over the transaction limit together are cleared, each checked and emptied in one step`` () =
    let origin, keys, _ = large ()
    let told = inspect origin "b"

    let cleared = LimenDevice.clearSeen (origin.Host "b") onlyAlice told |> run |> expectCleared

    Assert.Equal(90, cleared.Deleted.Waiting)
    Assert.Empty cleared.Remaining.Queues
    Assert.All(keys, fun key -> Assert.Equal(None, readKey origin key |> Option.bind _.Queue))

/// The tab's host, running `act` once, just after its first committed write
/// to the queue database.
let private afterFirstCommit (origin: Origin) tab (act: unit -> unit) =
    let host = origin.Host tab
    let armed = ref true

    { host with
        Store =
            fun request ->
                async {
                    let! result = host.Store request

                    match request, result with
                    | Wire.Request.Transact(IndexedDbQueue.Database, Mode.Readwrite, _), Reply.Committed _ when armed.Value ->
                        armed.Value <- false
                        act ()
                    | _ -> ()

                    return result
                } }

[<Fact>]
let ``a change made between two steps of a large clear is kept and told, never lost`` () =
    let origin, keys, filled = large ()
    let told = inspect origin "b"
    let last = List.last keys
    let host = afterFirstCommit origin "b" (fun () -> plant origin last (filled |> mine "late"))

    let cleared = LimenDevice.clearSeen host onlyAlice told |> run |> expectCleared

    Assert.Contains(last, cleared.Remaining.Queues |> List.map _.Namespace)
    Assert.Equal(16, (readKey origin last |> Option.bind _.Queue |> Option.map (OfflineQueue.decode >> ok) |> Option.get).Entries.Length)
    // Every queue was either told as deleted, or as still there.
    Assert.Equal(6, cleared.Deleted.Queues.Length + cleared.Remaining.Queues.Length)

    // What remains can be confirmed as it is.
    LimenDevice.clearSeen (origin.Host "b") onlyAlice cleared.Remaining |> run |> expectCleared |> ignore
    Assert.Equal(None, readKey origin last |> Option.bind _.Queue)

[<Fact>]
let ``a queue used again between two steps of a large clear is not emptied a second time`` () =
    let origin, keys, _ = large ()
    let told = inspect origin "b"
    let first = List.head keys
    let host = afterFirstCommit origin "b" (fun () -> plant origin first (empty |> mine "new"))
    let cleared = LimenDevice.clearSeen host onlyAlice told |> run |> expectCleared
    Assert.Contains(first, cleared.Remaining.Queues |> List.map _.Namespace)
    Assert.True((readKey origin first |> Option.bind _.Queue).IsSome)
