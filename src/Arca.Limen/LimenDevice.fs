namespace Arca.Limen

open Arca
open Arca.GitHub
open Limen.Store

/// One namespace's queue on this device.
type DeviceQueue =
    { /// The queue's key (`IndexedDbQueue.recordKey`); empty when even that
      /// cannot be read.
      Namespace: string
      /// Who has changes in it; None when the queue cannot be read, so nobody
      /// can say what it holds.
      Entries: DeviceEntries list option }

/// A queue as it was read; None when it cannot be read.
type internal SeenQueue =
    { Key: string
      Waiting: QueueEntry list option }

/// What the device's IndexedDB queues held when they were read. Only
/// `LimenDevice` makes one, so passing it to `LimenDevice.clearSeen` names
/// exactly the entries the person was told about.
[<NoEquality; NoComparison>]
type DeviceContents =
    internal
        { Seen: SeenQueue list }

    /// The queues that hold something the provider has not confirmed, and
    /// those that cannot be read. An empty or synchronized queue is not here.
    member this.Queues =
        this.Seen
        |> List.map (fun queue ->
            { Namespace = queue.Key
              Entries = queue.Waiting |> Option.map DeviceEntries.count })

    /// How many entries the provider has not confirmed, in the queues that
    /// can be read: unsent and abandoned ones.
    member this.Waiting = this.Seen |> List.sumBy (fun queue -> queue.Waiting |> Option.map List.length |> Option.defaultValue 0)

    /// Whether a queue is there that cannot be read, or counted.
    member this.Unreadable = this.Seen |> List.exists _.Waiting.IsNone

/// Whose entries `LimenDevice.clearSeen` may delete.
[<RequireQualifiedAccess>]
type ClearScope =
    /// Only this account's, as at sign-out: entries of another account, and
    /// entries that name no account unless `Legacy` names theirs, refuse the
    /// clear.
    | Account of SignOutAccount
    /// This account's, and the entries that record no account id but this
    /// exact actor id. The caller states that the actor is this account's and
    /// nobody else's; a display name never is. Entries queued before 0.4.0
    /// need it (`DeviceEntries.Actor` shows theirs).
    | AccountAndActor of SignOutAccount * actor: ActorId
    /// Everyone's. The application asked for this explicitly.
    | EveryAccount

/// Why a clear deleted nothing.
[<RequireQualifiedAccess>]
type ClearRefusal =
    /// Entries wait that the provider has not confirmed, and nobody was told.
    | Waiting
    /// The entries are not the ones the person was told about.
    | Changed
    /// Entries of another account, or of no named account, wait here.
    | OtherAccounts
    /// A queue cannot be read, so what it holds, and whose, is unknown.
    | Unreadable

/// What a clear did.
[<NoEquality; NoComparison>]
type DeviceCleared =
    { /// What was deleted.
      Deleted: DeviceContents
      /// What waits on the device now, and was left alone: changes another tab
      /// made while this one was clearing. Tell the person of them too. Usually
      /// empty.
      Remaining: DeviceContents
      /// Whether the read cache is gone. It is only a copy of what the
      /// provider holds; an error means part of it is still on this device.
      Cache: Result<unit, ReadCacheFailure> }

/// The answer to a clear (LCP-070). Only `Cleared` deleted anything.
[<RequireQualifiedAccess; NoEquality; NoComparison>]
type DeviceClearing =
    | Cleared of DeviceCleared
    /// Nothing was deleted. The contents are as they are now: tell the person
    /// and pass them to `clearSeen` when they confirm.
    | Refused of ClearRefusal * DeviceContents
    /// IndexedDB could not be used, or other tabs kept changing it. Nothing
    /// was deleted.
    | Failed of AdapterFailure

/// "Clear this device" (LCP-070, LCP-086): Arca's databases in the
/// application's namespace, the queue and the read cache.
///
///     match! LimenDevice.clearSent host with
///     | DeviceClearing.Refused(ClearRefusal.Waiting, contents) ->
///         // name contents.Queues to the person; when they confirm:
///         LimenDevice.clearSeen host (ClearScope.Account who) contents
///     | ...
[<RequireQualifiedAccess>]
module LimenDevice =

    let private delete (host: LimenHost) (database: string) =
        async {
            match! Store.deleteDatabase host.Store Connection.NotOpened database with
            | Ok() -> return Ok()
            | Error DeleteFailure.VersionBlocked -> return Error(database, ReadCacheFailure.Blocked)
            | Error _ -> return Error(database, ReadCacheFailure.Unavailable)
        }

    // -----------------------------------------------------------------------
    // Reading every queue of the device.
    // -----------------------------------------------------------------------

    /// How many queues one device is read for; a namespace has one.
    [<Literal>]
    let private MaxQueues = 1000

    /// A queue as it is read, with its record when that decodes.
    type private Found =
        { Seen: SeenQueue
          Record: QueueRecord option }

    let private keyOnly =
        Codec.record (fun (key: string) -> Codec.fields [ Codec.field "namespace" Codec.string key ]) (Codec.required "namespace" Codec.string)

    let private found (raw: Limen.Contract.RawJson) =
        let decoded codec = IndexedDbQueue.readable (fun () -> Codec.decode codec raw) |> Option.bind Result.toOption

        match decoded IndexedDbQueue.codec with
        | Some record ->
            { Seen =
                { Key = record.Namespace
                  Waiting = IndexedDbQueue.waiting record }
              Record = Some record }
        | None ->
            { Seen =
                { Key = decoded keyOnly |> Option.defaultValue ""
                  Waiting = None }
              Record = None }

    /// The queues that matter to a person: with something in them, or unreadable.
    let private contentsOf (queues: SeenQueue list) =
        { DeviceContents.Seen = queues |> List.filter (fun queue -> queue.Waiting <> Some []) }

    let private seen (queues: Found list) = queues |> List.map _.Seen |> contentsOf

    let private problem operation failureClass specific detail =
        AdapterFailure.create operation IndexedDbQueue.Database (Some IndexedDbQueue.Records) failureClass specific detail

    let private everyQueue () = Op.query IndexedDbQueue.Records None None MaxQueues false

    let private queried operation (result: Wire.OperationResult) =
        match result with
        | Wire.OperationResult.Queried raws when raws.Length < MaxQueues -> Ok(raws |> List.map found)
        | Wire.OperationResult.Queried _ -> Error(problem operation FailureClass.Unavailable "too-many" $"{MaxQueues} queues or more")
        | _ -> Error(problem operation FailureClass.Unavailable "unexpected" "not a query result")

    /// Runs a transaction on the queue database, opening it only when this
    /// page has not: opening again closes the connection that this page's own
    /// queue may be saving through.
    let private transact (host: LimenHost) operation (transaction: Result<Transaction<'Mode>, BuildProblem>) =
        let connection =
            Connection.Open
                { Version = 1L
                  UpgradedFrom = 1L
                  Created = None
                  Limits = None }

        let failed failure = Error(AdapterFailure.ofTransact operation IndexedDbQueue.Database IndexedDbQueue.Records failure)

        async {
            match transaction with
            | Error refused -> return Error(problem operation FailureClass.Invalid "request" refused.Problem)
            | Ok transaction ->
                match! Store.transact host.Store connection transaction with
                | Ok results -> return Ok results
                | Error TransactFailure.NotOpen ->
                    match! IndexedDbQueue.openDatabase host.Store with
                    | Error failure -> return Error failure
                    | Ok opened ->
                        match! Store.transact host.Store (Connection.Open opened) transaction with
                        | Ok results -> return Ok results
                        | Error failure -> return failed failure
                | Error failure -> return failed failure
        }

    let private look (host: LimenHost) =
        async {
            match! transact host "inspect" (Transaction.readOnly IndexedDbQueue.Database [ everyQueue () ]) with
            | Ok [ result ] -> return queried "inspect" result
            | Ok _ -> return Error(problem "inspect" FailureClass.Unavailable "unexpected" "not one result")
            | Error failure -> return Error failure
        }

    // -----------------------------------------------------------------------
    // Clearing.
    // -----------------------------------------------------------------------

    /// Removes the evidence that this device held unsent changes, so the
    /// browser is not later blamed for losing what a person deleted.
    let private forgetEvidence (host: LimenHost) (queues: Found list) =
        async {
            for key in queues |> List.choose (_.Seen.Key >> IndexedDbQueue.heldKeyOf) do
                do! host.LocalStorage(LocalStorageRequest.Remove key) |> Async.Ignore
        }

    /// Puts the evidence back for a queue another tab saved to again.
    let private keepEvidence (host: LimenHost) (deleted: Found list) (now: DeviceContents) =
        let keys = deleted |> List.map _.Seen.Key |> Set.ofList

        async {
            for key in now.Seen |> List.map _.Key |> List.filter keys.Contains |> List.choose IndexedDbQueue.heldKeyOf do
                do! host.LocalStorage(LocalStorageRequest.Set(key, "1")) |> Async.Ignore
        }

    /// Deletes both databases at once, unsent changes included, whoever made
    /// them, without a count. It cannot tell whether another tab saved a
    /// change a moment before. Prefer `clearSent` and `clearSeen`; use this
    /// only to erase a device on purpose, for example one whose queue cannot
    /// be read. No queue it deletes is reported as lost afterwards. Typed:
    /// Blocked while another tab holds a connection, never a silent partial
    /// clear.
    let clear (host: LimenHost) =
        async {
            // Which queues there are: only the database names them.
            let! queues = look host

            match! delete host IndexedDbQueue.Database with
            | Error failure -> return Error failure
            | Ok() ->
                do! forgetEvidence host (queues |> Result.defaultValue [])
                return! delete host IndexedDbReadCache.Database
        }

    /// What replaces a record: no queue, at a higher epoch, so a tab that
    /// still holds it is fenced and cannot write it back. The marker of a
    /// moved localStorage queue stays, so that queue is not moved again. A
    /// record without a queue is only checked, not changed.
    let private emptied (record: QueueRecord) =
        match record.Queue with
        | None -> record
        | Some _ -> { record with Epoch = record.Epoch + 1L; Queue = None }

    /// One transaction where the queues fit in one: every record must still be
    /// exactly as it was read, or nothing is written. Over the pack's limit
    /// for a transaction, half the queues at a time, so each is still checked
    /// and emptied in one step. Answers the queues emptied, and what stopped it.
    let rec private empty (host: LimenHost) (queues: Found list) =
        async {
            match queues |> List.choose _.Record with
            | [] -> return [], None
            | records ->
                let puts = records |> List.map (fun record -> Op.putIf IndexedDbQueue.Records IndexedDbQueue.codec (emptied record) (Some record))

                match! transact host "clear" (Transaction.readWrite IndexedDbQueue.Database puts) with
                | Ok _ -> return queues |> List.filter (_.Record >> Option.bind _.Queue >> Option.isSome), None
                | Error { Class = FailureClass.Invalid } when queues.Length > 1 ->
                    let first, second = queues |> List.splitAt (queues.Length / 2)

                    match! empty host first with
                    | done', Some failure -> return done', Some failure
                    | done', None ->
                        let! rest, stopped = empty host second
                        return done' @ rest, stopped
                | Error failure -> return [], Some failure
        }

    /// Ends a clear that emptied `deleted`, or found nothing to empty.
    let private finish (host: LimenHost) (deleted: Found list) =
        async {
            do! forgetEvidence host deleted

            let! remaining =
                async {
                    match! look host with
                    | Ok now -> return seen now
                    // It cannot be said that nothing remains.
                    | Error _ -> return contentsOf [ { Key = ""; Waiting = None } ]
                }

            do! keepEvidence host deleted remaining
            let! cache = delete host IndexedDbReadCache.Database

            return
                DeviceClearing.Cleared
                    { Deleted = seen deleted
                      Remaining = remaining
                      Cache = cache |> Result.mapError snd }
        }

    /// Looks, decides, and empties what it looked at, or looks again when
    /// something changed in between. `decide` answers why not to clear, given
    /// the keys already emptied and what is there now. Once a queue was
    /// emptied it never answers that nothing was: the rest is `Remaining`.
    let private clearing (host: LimenHost) (decide: Set<string> -> DeviceContents -> ClearRefusal option) =
        let rec attempt left (deleted: Found list) =
            async {
                match! look host with
                | Error failure when deleted.IsEmpty -> return DeviceClearing.Failed failure
                | Error _ -> return! finish host deleted
                | Ok queues ->
                    let contents = seen queues
                    let keys = deleted |> List.map _.Seen.Key |> Set.ofList

                    match if contents.Unreadable then Some ClearRefusal.Unreadable else decide keys contents with
                    | Some refusal when deleted.IsEmpty -> return DeviceClearing.Refused(refusal, contents)
                    | Some _ -> return! finish host deleted
                    | None ->
                        let! more, stopped = empty host queues
                        let deleted = deleted @ more

                        match stopped with
                        | None -> return! finish host deleted
                        | Some { Class = FailureClass.Quota } when left > 1 ->
                            // The cache goes in any case; now it makes room.
                            do! delete host IndexedDbReadCache.Database |> Async.Ignore
                            return! attempt (left - 1) deleted
                        | Some { Class = FailureClass.Conflict } when left > 1 -> return! attempt (left - 1) deleted
                        | Some failure when deleted.IsEmpty -> return DeviceClearing.Failed failure
                        | Some _ -> return! finish host deleted
            }

        attempt 5 []

    /// What the device's queues hold now, per queue and account. It changes
    /// nothing. It reads IndexedDB only: a queue kept in localStorage, because
    /// IndexedDB could not be used, is not in it.
    let inspect (host: LimenHost) : Async<Result<DeviceContents, AdapterFailure>> =
        async {
            let! queues = look host
            return queues |> Result.map seen
        }

    /// Clears the device when nothing waits there: empties every queue and
    /// deletes the read cache. While any entry waits that the provider has not
    /// confirmed, an abandoned one included, it refuses and answers the counts.
    /// Each queue is checked and emptied in one transaction, all of them in the
    /// same one where they fit the pack's limit, so a change another tab saves
    /// in between is never lost: it refuses the clear, or is `Remaining`.
    ///
    /// Afterwards a tab that still holds a queue, this one included, is
    /// fenced: open the queue and the cache again. What stays is each queue's
    /// name, epoch and move marker, with no person's data. A queue in
    /// localStorage is left alone.
    let clearSent (host: LimenHost) : Async<DeviceClearing> =
        clearing host (fun _ now -> if now.Seen.IsEmpty then None else Some ClearRefusal.Waiting)

    /// Clears the device, the waiting entries included, after the person was
    /// told of exactly these `contents` and confirmed. It refuses, and deletes
    /// nothing, when the entries are no longer the same (`Changed`, with what
    /// is there now), when one is outside `scope`, or when a queue cannot be
    /// read. Otherwise as `clearSent`. Entries that may have landed are
    /// deleted too: `MayHaveLanded` counts them.
    let clearSeen (host: LimenHost) (scope: ClearScope) (contents: DeviceContents) : Async<DeviceClearing> =
        let mayDelete =
            match scope with
            | ClearScope.EveryAccount -> fun _ -> true
            | ClearScope.Account who -> QueueSignOut.belongsToAccount who
            | ClearScope.AccountAndActor(who, actor) ->
                fun entry ->
                    QueueSignOut.belongsToAccount who entry
                    || (entry.Operation.AccountId.IsNone && entry.Operation.ActorId = ActorId.value actor)

        clearing host (fun deleted now ->
            if now.Seen <> (contents.Seen |> List.filter (fun queue -> not (deleted.Contains queue.Key))) then
                Some ClearRefusal.Changed
            elif now.Seen |> List.forall (_.Waiting >> Option.exists (List.forall mayDelete)) then
                None
            else
                Some ClearRefusal.OtherAccounts)
