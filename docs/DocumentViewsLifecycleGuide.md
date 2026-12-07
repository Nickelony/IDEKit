# View lifecycle and concurrency

This page owns the coordinator's work while a view is attached, from held-back edits to closing documents.
The [document views guide](DocumentViewsGuide.md) covers implementing a view.

## Publishing held-back edits

A view that holds typed text back, for example until typing pauses, implements `IDocumentPublishingView`.
Before an operation that must see the text the user sees, such as a save or a reload, the host calls
`PublishPendingEditsAsync`, and `WorkspaceEditApplier` calls it before a language-server edit (see
[language-server edits and mirroring](DocumentViewsEditsGuide.md#language-server-edits)). Each such view
raises `ApplyRequested` with its text, and the call completes once the store applied it.

A view that holds text back also raises `Edited` after each change of its text. The coordinator reports that
as `AttachedDocumentChangeKind.Edited`, because no publication or store change announces the typing. That
event arms the idle autosave and the draft write for such a view. `DocumentTextViewBase`, and so
`EditorDocumentView` with its default publish debounce delay of `null`, raises it. A view that holds edits back without
raising it starts neither timer.

```csharp
DocumentViewCoordinatorPublicationResult published = await coordinator.PublishPendingEditsAsync(DocumentUri.FromLocalPath(path));

// The publication moved the version on, so the save takes the snapshot the final check read.
if (published.Snapshot is { } snapshot)
    await coordinator.SaveAsync(new DocumentSaveRequest(snapshot.Identity, snapshot.OnDiskStamp));
```

The result carries a snapshot only when no view blocks, and the coordinator reads it in the dispatched action
of its final check, so a publication that typing scheduled cannot land between the check and the snapshot. A
view that cannot publish, that throws, or that holds a conflict is reported as `Blocked`. Without the
publication, a store operation leaves the held-back text behind it: a save writes older text, and the view's
next publication overwrites a language-server edit.

A token that the caller cancels before the final check ends the call with `Canceled`, and the result carries
no snapshot. That covers a token canceled before the call, while the views publish, and while the call waits
for an apply in flight. The store still applies the edits that a view raised before the cancellation. Once the
final check started, the call returns its result whatever the token does afterwards.

`ApplyRequested` stays on the base contract, but a raise has no completion of its own.
`PublishPendingEditsAsync` is its completion channel: the call also awaits an apply that a view raised before
the call and that is still in flight, and an apply that a view raises inside the acknowledgment of one, so its
report covers every edit that the views of the document published.

### Changing the encoding of a document with views

A view cannot choose the encoding of its publication, so the host changes it through the coordinator. A view that
holds pending edits blocks the replacement, so the host publishes first, and a save follows the replacement:

```csharp
DocumentViewCoordinatorPublicationResult published = await coordinator.PublishPendingEditsAsync(DocumentUri.FromLocalPath(path));

if (published.Snapshot is { } snapshot)
{
    TextFileFormat format = snapshot.FileFormat with { Encoding = TextEncoding.Utf16LittleEndian, HasBom = true };

    var replaced = await coordinator.ReplaceAsync(new DocumentReplaceRequest(snapshot.Identity, snapshot.Content, format));

    if (replaced.StoreResult is { Applied: true, Snapshot: { } changed })
        await coordinator.SaveAsync(new DocumentSaveRequest(changed.Identity, changed.OnDiskStamp));
}
```

- **The replacement refreshes every view.** The views keep their text and publish the new encoding with their later
  edits, and the document reports unsaved changes until the save writes it.
- **Typing between the publication and the replacement blocks the replacement.** The result is `Blocked`, and the
  host publishes again.
- **A save that fails keeps the new encoding on the document.** A character the encoding cannot represent fails
  the save with the `InvalidEncoding` failure code, so the host replaces the previous format back or discards.
- **A reload with another encoding needs a clean document.** The coordinator's `ReloadAsync` takes the request
  that the encoding section of [document store file systems](DocumentStoreFileSystemGuide.md#encoding)
  describes, and a document with unsaved changes answers `UnsavedChanges`, so the host saves or discards
  before it asks again.

## Concurrent operations

Operations on one document can overlap, and the coordinator promises no order between them. These rules keep
an overlap from leaving a view on older text or on a document that the store stopped tracking, provided the
dispatcher serializes its actions, as the [document views guide](DocumentViewsGuide.md#dispatcher) requires:

- A view that attaches while a replacement runs opens on the newest snapshot of the document, and
  `OpenWithViewAsync` returns that snapshot instead of the one the open loaded.
- A view whose document a close, a delete or a move removed from the store after the open is not opened on
  it.
- The exception is a store that had answered `AlreadyOpen`, because another caller loaded the document and
  then closed it after its own view refused it. `OpenWithViewAsync` then opens the path once more and
  attaches the view to the document that open loads.
- When the call loaded the document itself, `OpenWithViewAsync` returns `OpenFailed` without a snapshot. The
  view is then neither opened nor registered, and the host opens the path again.
- `AttachViewAsync` returns `NotFound` for a document the store no longer tracks.
- A discard whose acknowledgment arrives after a newer snapshot reached a view leaves that view alone, so the
  restore cannot move it back.
- A view that acknowledges a rename, a save-as or a folder rename follows the newest snapshot of the moved
  document afterwards, so a replacement that ran before the acknowledgment still reaches it.

## Views that complete later

Every call the coordinator makes on a view returns a task, so a view whose editor applies a snapshot
asynchronously does not block the dispatcher. The coordinator starts each call inside a dispatched action and
reads the task before the action returns:

- **A task that completed** is handled in the same action. A view that completes inside the call, such as a
  `DocumentTextViewBase`, therefore keeps every check-then-act step as atomic as a synchronous view does.
- **A task that has not completed** is awaited without blocking, and the step continues in a new dispatched action
  when it completes. Another operation can run between the two actions, and the table below says what that
  operation meets.
- **A call that throws or faults** is handled as a call that throws: the operation reports the failed outcome,
  records the view as unsynchronized, as the [document views
  guide](DocumentViewsGuide.md#unsynchronized-state) describes, or fails the attach.

The coordinator does not serialize the calls to one view, because a view can raise `ApplyRequested` inside a
call and the apply it starts calls the same view again, so a wait for the earlier call would deadlock. A view
that completes later orders its own calls: it ignores a snapshot older than the one it holds, as
`DocumentTextViewBase` does, and it keeps text typed while a call runs. It also closes a document that its
open adopts after the call was canceled, because the coordinator has already called its `CloseAsync`.

> [!WARNING]
> Each call must complete. A task that never completes holds its operation and a stop.

Each call takes a token, so that a view that waits learns when the coordinator stops waiting for it:

- **The stop cancels every token.** `StopAsync` cancels the token of the coordinator before it waits for the active
  operations, so a view that passes its token on ends the call, and the operation and the stop end with it. A view
  that ignores the token still holds the stop. A view ends a canceled call by throwing `OperationCanceledException` while
  its token is canceled. Where the store was already changed (a refresh, an acknowledgment or a release), the operation
  reports that view as an issue of kind `Failed` whose failure has the code `Canceled` and keeps the exception. A lease
  acquisition canceled that way, before the store was reached, ends the delete, the folder delete or the folder rename with
  its own `Canceled` outcome after the leases are rolled back, and the canceled acquisition names no failed view.
- **A caller's token cancels the calls that its operation waits for.** An attach cancels the token of
  `OpenAsync` when the caller cancels the token of the attach. A call that finishes a change the store already
  made, such as `RefreshAsync` or `AcknowledgeApplyAsync`, receives the stop alone, because a view that
  abandoned it would diverge from the document.
- **A close receives the stop alone.** `CloseAsync` and `ReleaseDeleteLeaseAsync` run to their end whatever the caller
  does. A close during the stop receives a canceled token, and a view that observes it releases what it holds without
  waiting for anything that can be skipped.

A view of a host that implements `IDocumentView` without `DocumentTextViewBase` takes part in a delete by implementing
`IDocumentDeleteLeaseView`. Its `AcquireDeleteLeaseAsync` and `ReleaseDeleteLeaseAsync` each return a
`DocumentViewDeleteLeaseResult`, whose `DocumentViewDeleteLeaseOutcome` is `Acquired` or `Released`, or `Failed` with a
failure when the view cannot change its lease state. A view that implements only `IDocumentView` is skipped, because it holds no
state that a delete would lose.

Each step that checks a state and then acts on it stays closed while a call is pending:

| Step | While a call is pending | Kept closed by |
| --- | --- | --- |
| Attach | The view is opening and is not registered. | The attach holds a claim on the view instance, and the registration checks the store again. The cases are listed below the table. |
| Close | An attach is opening a view, so no view is registered and the close is not blocked. | The attach refuses a view whose document is gone. A close checks the registrations and closes in one action that calls no view, so a registered view always blocks it. |
| Delete lease | A view is acquiring or releasing its lease. | The check of the views runs after every acquisition completed, so typing that landed before an acquisition completed blocks the delete, and the lease of the view refuses typing after it. A view that rejects the lease, or a check that blocks, rolls the acquired leases back after the other acquisitions completed. Each acquisition is released once, and a delete closes its views after the releases completed. |
| Publication | A view is publishing. | The call waits for every `PublishPendingEditsAsync` task, then for the applies in flight, and reads the snapshot in the action of the final check. A token canceled meanwhile ends the wait with `Canceled`. |
| Identity change | A view acknowledges a rename. | The registration moves to the new path when the acknowledgment completes, and the view then follows the newest snapshot of the moved document, so a replacement that reached it meanwhile still arrives. An acknowledgment of an older rename that completes after a newer one leaves the registration at the newer path. |
| Teardown | A view is closing. | The stop removes the registrations and refuses new operations before it closes any view, so nothing attaches to the view or calls it meanwhile. The stop completes after every close completed. |

An attach that is still opening a view behaves as follows:

- A second attach of the same view instance waits for the first. It reports `AlreadyOpen` when the first
  registered the view, and it opens the view itself when the first failed.
- The registration action looks at the store again after the open. A document that was closed, deleted or
  moved fails the attach with `OpenFailed` and closes the view, after one more open of the path when the store
  had answered `AlreadyOpen`.
- A document that changed meanwhile refreshes the view once the view is registered, so later changes reach it.
- A token canceled while the view opens, or while the attach waits for another attach of the view, ends the
  call with `Canceled` at once. The call closes a view it was opening, and it leaves alone a view that another
  attach is opening.

One gap stays open. A replacement checks the pending edits of the views and replaces the text in one action,
and the same action starts the refresh of each view. A view whose refresh completes later can receive typing
before it adopts the snapshot. `DocumentTextViewBase` keeps that typing and answers `MarkedStale`, which the
result reports as an unsynchronized view, and any other view decides for itself.

## Views on their own dispatcher

A host with windows on several UI threads runs one coordinator, on the dispatcher it passes to the constructor, and
each view carries the dispatcher of its own thread by implementing `IDocumentDispatcherView`. `DocumentTextViewBase`
implements it with the dispatcher of its constructor, and `EditorDocumentView` passes the dispatcher of its editor,
so a view in a second window needs no code of its own.

The serialization rule is that the coordinator's own state belongs to the coordinator's dispatcher and each view's
members belong to the view's dispatcher:

| What | Runs |
| --- | --- |
| A registration, a claim, a store call and the order of a section's steps | In an action of the coordinator's dispatcher, one at a time. |
| A call to a view, and a read of its `DocumentKey`, `HasPendingEdits` or `HasConflict` | As one action on the view's dispatcher, started from the coordinator's action. |
| `ViewId`, `Dispatcher` and the `ApplyRequested` accessors | On any thread, so they must not depend on the thread. |

A view whose dispatcher is the coordinator's, whose dispatcher owns the thread that runs the step, or that
implements only `IDocumentView`, is called inline in the coordinator's action.

A call marshaled to another dispatcher completes later, so the section on [views that complete
later](#views-that-complete-later) applies: it awaits the call without blocking and continues in a new action
of the coordinator's dispatcher. Each row of the table holds across dispatchers, because a pending call is all
that row depends on, and a read of a view's state is such a call too. The delete lease holds the barrier in
the window of the view itself, so the check that follows the last acquisition reads a state that typing in any
window cannot change.

With views on several threads, a host replacement has one more gap in which typing can land. It checks the
state of each view and then calls the store, and typing in another window can land between the two. No
dispatcher can close that gap, because the check and the store call run on different threads. The refresh
probes and refreshes a view in one action on its dispatcher, so the view keeps that typing, and the result
reports it as an unsynchronized view with the kind `PendingEdits`.

- A view raises `ApplyRequested` on its own thread, and the store mutation of the apply runs there.
- A view whose dispatcher refuses a call, as the dispatcher of a closed window does, fails that view only,
  with the code `ViewDispatcherUnavailable`. The coordinator treats the view as one whose member threw: it
  records the view as unsynchronized and reports it as a `Failed` issue.
- A replacement still reaches the store and the other views. A publication or a delete is blocked by the view,
  as by any view that failed, and a stop still unsubscribes and closes every other view.
- Detach a view before the dispatcher of its window shuts down.

## Reuse and closure

- A view that is already registered is reported as `AlreadyOpen` with the snapshot of the document it is attached
  to.
- A different view that duplicates a registered view id is `ViewInUse`, and the result carries no snapshot when
  the coordinator sees the duplicate before it loads the document.
- A view whose own `OpenAsync` answers `AlreadyOpen` is `ViewInUse` and stays untouched, unless a concurrent open
  registered the same instance, which is a no-op reported as `AlreadyOpen`.
- A view that already has a document, pending edits or a conflict is `ViewUnavailable`. When a view member
  threw while the coordinator read the id or the state, the failure of the result carries the exception.
- Any other unexpected exception of the open or attach phase is `OpenFailed` without a snapshot.
- A file or folder delete that completes closes and detaches every attached view of the removed documents,
  including a view that attached to a removed document while the delete ran.
- A view that the host attached to another document while the delete ran stays open.
- A delete issued with the URI that a rename vacated answers `DocumentNotFound` and closes no view of a
  document that the store still tracks under its new URI.
- A folder rename leases and acknowledges only the captured views that still show the moved document. A view
  that the host detached, closed, or attached to another document while the rename ran is left alone, and
  `AcknowledgeIdentityAsync` of such a view answers `Failed` for a change of another document key.
- A view whose `CloseAsync` throws is still detached, and the result reports it as an `Unsynchronized` issue whose
  `Failure` has the code `ViewCloseFailed` and carries the exception.
- Stopping the coordinator (`StopAsync`/`DisposeAsync`) rejects new operations, waits for active ones, closes and
  detaches every registered view, and releases all view-tracking state.
- A `StopAsync` or `DisposeAsync` call from inside a view member, a dispatched action, or the dispatcher
  of an active operation throws `InvalidOperationException`, because the stop would wait for that
  operation. Request the stop from outside the operation.
- The check follows the flow of the operation. Work that the member starts, a `Task.Run` call included, throws
  too, and so does code that runs on the member's thread meanwhile, a nested message loop included.
- A coordinator dispatcher that faults before it runs its action, which breaks the dispatcher contract, faults
  the stop completion. Every later caller observes the same fault; the registered views may stay unclosed and
  subscribed, and the coordinator stays stopped.

## Reading documents

`IDocumentViewCoordinator.Documents` returns the coordinator's own store as an `IDocumentReader`, so a
consumer that only inspects document state reads snapshots through the coordinator's reader without taking the
full store. Its `Options` carry the identity policy that the coordinator uses to match views to documents. The
[document store guide](DocumentStoreGuide.md#read-side-slice) describes the reader.

`GetAttachedViews` lists the views attached to the document of a `DocumentUri`, in the order they attached,
for any spelling that the identity policy treats as the same document. `IsViewAttached` tells whether the
coordinator tracks a view. Both read the coordinator's records and no view member, and they return an empty
list and `false` after a stop.

## Closing documents

The store keeps a document tracked until the host stops it. A document that `OpenAsync` or a language-server
edit opens (see [language-server edits and mirroring](DocumentViewsEditsGuide.md#language-server-edits)) stays
in memory with its text. `CloseAsync` stops tracking a document that no view shows and that has no unsaved
changes, or whose request sets `DiscardUnsavedChanges`, which drops them in the same step:

```csharp
DocumentViewCoordinatorDocumentResult<DocumentCloseResult> closed =
    await coordinator.CloseAsync(new DocumentCloseRequest(snapshot.Identity));

if (closed.StoreResult is null)
    Console.WriteLine($"{closed.ViewSynchronization.Issues.Count} view(s) show the document.");
```

- A view attached to the document instance blocks the close, whatever its state, and the issues name the views.
  The host detaches or closes them first.
- A document with unsaved changes reports `UnsavedChanges` in `StoreResult`, so the host saves or discards first,
  unless the request sets `DiscardUnsavedChanges`, which drops them in the same step. The [store
  guide](DocumentStoreGuide.md#close) gives the identity and `OperationInProgress` rules that still apply.
- The check of the views and the store close run in one dispatched action, so a registration cannot land between
  them. A registration before the check blocks the close, and one after it is
  [refused](#concurrent-operations) because the document is gone.
- A close raises no `AttachedDocumentChanged`, because that event covers the documents that have a view.
- A canceled token ends the close with `Canceled` before it reaches the store, and the document stays tracked.

A close changes neither a view nor the file. A later `OpenAsync` of the path reads the file again as a new
document, and a request that carries the closed identity reports `DocumentNotFound`.

## Internals

The coordinator composes internal collaborators behind one lock, and none of them reads or invokes a view
member while it holds that lock. The coordinator validates its arguments and hands each operation that the
blocking policy in the [document views guide](DocumentViewsGuide.md#blocking-policy) names to the runner of
that policy. The open and detach paths go to the `ViewAttacher`, and the publication paths go to the
`PublicationRunner`:

- **`ViewTracker`** holds the attached views by instance, view id and document, and it answers queries about
  them. It admits a registration under the same critical section that checks for a stop, so no view registers
  after the stop drained the tracker.
- **`AttachedDocumentTracker`** holds the attached documents, counted by document key, and queues their
  changes. The `ViewTracker` calls it under the lock that changes the registrations, so the queue order is the
  operation order.
- **`AttachedDocumentChangeForwarder`** raises the queued changes through the dispatcher, one raise at a time,
  so a change that a handler causes is raised after that handler returns.
- **`ViewAttacher`** runs the registration check, the view's open and the registration in one dispatched
  action when the open completes inside the call, and in the action that resumes after it otherwise. It closes and
  detaches the views of a removed document.
- **`ViewAttacher`** undoes a subscription that lost the race with a detach through the registration's own
  handler, so it never strips the handler of a later attach.
- **`ViewSynchronizer`** probes, refreshes and acknowledges the views of a document through the dispatcher,
  records a failing view as unsynchronized and reports it as an issue.
- **`ViewDispatcher`** runs the coordinator's actions on the coordinator's dispatcher and starts a call to a view that
  carries another dispatcher on that dispatcher.
- **`ViewSection`** runs one dispatched step. It starts the view calls inside the action, continues in the same
  action for a task that completed and in a new dispatched action for one that has not, and orders the steps
  that depend on those calls.
- **The set of acquired leases** is `IAsyncDisposable`, so an exit path that left a lease held still releases
  it.
- **`DeleteLeaseCoordinator`** runs a leased operation. It acquires the delete leases and checks the views in
  one dispatched action when every acquisition completes inside the call, otherwise as soon as the last acquisition
  completed. It then runs the store operation, and releases the leases in the dispatched action that updates
  the views.
- **`DestroyOperationRunner`** runs the operations that destroy the document behind a view. It checks the views
  before the store changes anything and reports `Blocked` when a view would lose state, or, for a close, when
  any view is attached.
- **`RecoverOperationRunner`** runs the recovery operations. It blocks on pending edits, conflicts, and a state
  probe that throws, not on a prior synchronization failure, and its refresh retries a failed synchronization.
- **`FollowOperationRunner`** runs the operations that no view state blocks, so the views follow the store.
- **`PublicationRunner`** applies the edit that a view publishes without blocking the view, and runs the
  publication that a host asks for. It tracks the applies in flight, so that a publication completes only
  after the store applied what the views published, and it reports a view that cannot publish as `Blocked`.
- **`CoordinatorOperationRunner`** registers each operation with the `StopGate` of `Nickelony.Toolkit.AsyncCoordination.Teardown` under the same
  lock, so a stop waits for it, and raises the attached-document changes the operation queued before it completes.
  The gate memoizes the stop task and rejects a stop requested from inside an active operation.
- **`CoordinatorTeardown`** runs the stop: it begins it through `StopGate.TryStop`, waits for the active operations,
  closes the registered views and raises the close of their documents.
