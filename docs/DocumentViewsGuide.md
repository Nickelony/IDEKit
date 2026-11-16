# Document views guide

`Nickelony.CodeKit.Documents.Views` keeps the views of a host in step with its document store. A **view** is an open
editor pane that shows one document, whether a text editor or a read-only preview, and it owns only the buffer it
renders. The **document store** (`IDocumentStore`) holds the text of the open documents and owns their identity,
version and on-disk stamp; it is headless, and the [document store guide](DocumentStoreGuide.md) describes it. The
store owns the text, so a view shows a copy of it and publishes its edits back.

Its `Nickelony.CodeKit.Documents.Views` namespace holds the view contract (`IDocumentView`), and its
`Nickelony.CodeKit.Documents.Views.Coordination` namespace holds the coordinator (`DocumentViewCoordinator`) that
synchronizes attached views with the tracked documents of `Nickelony.CodeKit.Documents`. A view author imports the
first namespace and a host that runs the coordinator imports both. `WorkspaceEditApplier` sits in
`Nickelony.CodeKit.Documents.Views.Editing`, `DocumentHistoryTracker` in `Nickelony.CodeKit.Documents.Views.History` and
`DocumentSynchronizer` in `Nickelony.CodeKit.Documents.Views.Synchronization`.

The package is UI-framework-neutral: it depends on `Nickelony.CodeKit.Documents`,
`Nickelony.CodeKit.LanguageFeatures`, `Nickelony.CodeKit.Text`, `Nickelony.Toolkit.LocalPaths` and
`Nickelony.Toolkit.AsyncCoordination`, and it does not reference `Nickelony.CodeKit.Editor`. A view reaches an editor
through host code, such as a class derived from `DocumentTextViewBase`. The package is optional: a host that needs
only a document store (a headless server, a tool, a service) adopts `Nickelony.CodeKit.Documents` without it.

This guide covers implementing a view, the result shape, the dispatcher, the blocking policy, delete leases,
identity changes, views that complete later, views on their own dispatcher, reuse and closure, reading documents,
applying a language-server edit and undoing it across files, mirroring documents to a language server, autosave and
drafts, and the tabs and editor groups that show the views. The packages `Nickelony.CodeKit.Documents.Views.Wpf` and
`Nickelony.CodeKit.Documents.Views.Avalonia` ship `EditorDocumentView`, the editor view over a `TextEditor` of their
engine, and it derives from the base that [an editor view](#an-editor-view) describes.

A host passes the coordinator the document store and the dispatcher of the thread that owns its views:

```csharp
IUiDispatcher dispatcher = UiDispatcher.FromCurrent(); // from Nickelony.Toolkit.AsyncCoordination.Wpf or .Avalonia

await using var coordinator = new DocumentViewCoordinator(store, dispatcher);
```

## Concepts

- **View** - an open editor pane that implements `IDocumentView`. It owns only the buffer it renders, and it
  reports its relationship to the document through `DocumentKey`, `HasPendingEdits`, and `HasConflict`.
- **Registration** - the coordinator's record of one view attached to one tracked document, identified by the
  view's `ViewId`. The coordinator tracks membership with the store's own identity policy
  (`IDocumentReader.Options`), so the coordinator and the store agree on which URIs are the same document.
- **Attach and detach** - `OpenWithViewAsync` opens the document when it is not tracked yet and attaches the view to
  it, which creates the registration, and `CreateUntitledWithViewAsync` does the same for a new untitled document.
  Both release the document they loaded or created again when the view does not end up attached, unless a view
  shows it or a caller without a view opened it meanwhile.
  `AttachViewAsync` attaches a further view to a document the store already tracks, named by its `DocumentUri`, which
  is how a split view or a preview joins an untitled document. `DetachView` removes the registration and the event
  subscription, and it does not close the view.
- **Draft** - the unsaved logical content of a document, which the store keeps beside the persisted baseline.
- **Draft ownership** - the document store owns the draft: `DocumentSnapshot` reports the content
  with the dirty flag and the version pair, and a view publishes edits by raising `ApplyRequested`. The coordinator
  never treats a view as the source of truth for content.
- **Publication point** - a view is where edits originate, not where the draft lives. The view chooses when to
  publish, and the coordinator applies the edit to the store. The store stays free of editor-frequency traffic.
- **Synchronization outcome** - `DocumentViewSynchronizationOutcome` is `Synchronized`, `Blocked` (an
  attached view prevented the operation before the store was reached), `Unsynchronized` (the document
  operation completed but a view stayed unsynchronized), or `Canceled` (only `PublishPendingEditsAsync` reports
  it; every other operation reports a cancellation through the outcome of its store result). `Unknown` is the zero
  value, which no operation reports.

## Implementing a view

A view implements `IDocumentView`. This read-only view has no editable buffer, so it never has
pending edits or a conflict and never raises `ApplyRequested`:

```csharp
public sealed class PreviewView : IDocumentView
{
    public event EventHandler<ApplyRequestedEventArgs> ApplyRequested
    {
        add { }
        remove { }
    }

    public string ViewId => "preview";
    public DocumentKey? DocumentKey { get; private set; }
    public bool HasPendingEdits => false;
    public bool HasConflict => false;

    public ValueTask<DocumentViewOpenResult> OpenAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        DocumentKey = snapshot.DocumentKey; // show snapshot.Content
        return ValueTask.FromResult(new DocumentViewOpenResult(DocumentViewOpenOutcome.Opened));
    }

    // RefreshAsync, AcknowledgeIdentityAsync, and AcknowledgeApplyAsync adopt a snapshot the same way.

    public ValueTask CloseAsync(CancellationToken cancellationToken = default)
    {
        DocumentKey = null;
        return ValueTask.CompletedTask;
    }
}
```

- **`ViewId`** stays the same, and is not blank, while the view is registered; `DocumentKey` is `null` while
  the view is detached.
- **`RefreshAsync`, `AcknowledgeIdentityAsync`, and `AcknowledgeApplyAsync`** adopt the snapshot of their
  argument, of `change.Snapshot`, and of `result.Snapshot` (`null` when the document was not found), then return
  `Refreshed`, `Updated`, and `Applied`.
- **`CloseAsync`** must be idempotent and safe for a view that never attached, because a delete closes a view its
  owner may already have closed and a rejected attach closes the view. It does not detach the view; the
  owner calls `DetachView`.
- **Every call returns a task.** A view that applies a snapshot inside the call returns a completed task, as
  above. A view whose editor applies it later returns a task that completes then, and
  [the section on views that complete later](#views-that-complete-later) states what the coordinator keeps
  closed meanwhile.
- **Every call takes a token.** A view that waits on anything outside the call, such as a remote editor, passes the
  token on and ends the call with an `OperationCanceledException` when it is canceled; a view that finishes inside
  the call ignores it. The section on views that complete later says when the coordinator cancels it.

### An editor view

A host that shows documents in AvalonEdit or AvaloniaEdit takes `EditorDocumentView` from the package of its engine instead of
writing this class, and a host with another editor control writes it as follows.

An editor view derives from `DocumentTextViewBase`, which implements the view, delete-lease and
publishing contracts, keeps the synchronized snapshot, the pending edits, the delete leases and the dirty state,
and follows a rename. The host reads, replaces and locks the editor text, and reports each change of it:

```csharp
public sealed class EditorView : DocumentTextViewBase
{
    private readonly TextEditor _editor;

    public EditorView(string viewId, TextEditor editor, IUiDispatcher dispatcher)
        : base(viewId, dispatcher, publishDelay: TimeSpan.FromMilliseconds(300))
    {
        _editor = editor;
        _editor.TextChanged += (_, _) => HandleTextChanged();
    }

    protected override bool IsReadOnly
    {
        get => _editor.IsReadOnly;
        set => _editor.IsReadOnly = value;
    }

    protected override string ReadText() => _editor.Text;

    // ReplaceContent of the editor contract replaces only the lines and characters that differ, so the caret, the selection and the scroll stay.
    protected override void ReplaceText(string text) => _editor.GetCodeEditor().ReplaceContent(text);
}
```

The publish delay decides when typed text reaches the store:

| `publishDelay` | The view publishes |
| --- | --- |
| `null` | Only when `PublishPendingEditsAsync` asks. |
| `TimeSpan.Zero` | On each change of the text. |
| A positive delay | Once the text stayed unchanged for the delay, through a `DispatcherDebouncer` on the dispatcher. |

- **Another writer's change merges into the pending edits.** The view merges by line hunks, or reports a
  conflict, as [merging another writer's change](#merging-another-writers-change) describes.
- **A publication carries the line terminator style of its text.** The view detects the style of the text it
  publishes, so converting the terminators of the editor needs no call to the store, and undoing the conversion
  publishes the style of the restored text.
- **A text without a line terminator** carries the style of the file text the view last saw, so typing a terminator and
  undoing it leaves a one-line or an empty file clean. The encoding and the byte-order mark are always the document's.
- **One publication is in flight at a time.** A publication asked for before the store acknowledged the last one
  follows that acknowledgment against the new base, and an acknowledgment counts only when it carries the
  identity and, once applied, the text of the publication.
- **An apply that throws** ends the publication without an acknowledgment, so the text stays pending and the next
  change or save publishes it again.
- **The delete leases nest.** The first entry saves `IsReadOnly` and sets it, the last release restores it, and
  a release with none held reports `Released`. A release counts down even when the restore throws, and the next
  release of the last lease or `CloseAsync` retries the restore.
- **A `ReplaceText` or `IsReadOnly` that throws** turns into the failed or unavailable outcome of the call, with a
  code of `DocumentViewOperationFailureCodes` and the exception attached, and the view keeps the state it had. A
  `ReadText` that throws propagates to the caller.
- **A closed or disposed view** answers the coordinator's refresh, acknowledgments and lease entries with their
  failed outcome and leaves the editor alone. A closed view still releases a lease it entered before the close,
  so the editor does not stay read-only.
- **`DirtyChanged` and `DocumentRenamed`** let a tab follow the unsaved state and the path. The view raises
  `DocumentRenamed` inside the coordinator's acknowledgment, so a handler posts the attach or detach it starts.

#### Merging another writer's change

A view that holds pending edits moves onto text that another writer changed in two cases: the store rejects its
publication as stale, or a rename, a save-as or a directory rename hands it a snapshot whose text changed
meanwhile. The view then merges the two changes by line hunks against the text it last synchronized, and a line
terminator counts as part of its line:

- A hunk of one side that overlaps no hunk of the other side is applied, so typing at the top and at the bottom
  merges with a change in between.
- Two hunks that change the same lines to the same text count once, so a view whose publication the store took
  without an acknowledgment reaching the view does not conflict with its own text.
- An insertion at the edge of a run that the other side replaced lands beside it, and two insertions at the same
  point overlap.
- When no hunks overlap, the view shows the merged text, with the caret where the typing put it, and after a
  rejected publication it publishes that text.
- When hunks overlap with different lines, `HasConflict` turns `true` and `ConflictChanged` is raised. The typed
  text stays pending and unpublished, and the operations that destroy the document block on the view, with an
  issue that carries no `Failure`.

The host ends a conflict with `KeepViewText`, which takes the view's side of each conflicting region, or with
`TakeStoreText`, which takes the store's side. Both keep every other hunk of both sides and publish the result, and
a discard or `CloseAsync` ends the conflict too. The view raises `ConflictChanged` inside the coordinator's
acknowledgment, which a UI dispatcher runs inline on its thread, so a handler posts its resolution:

```csharp
view.ConflictChanged += (_, _) => dispatcher.Post(() =>
{
    if (view.HasConflict)
        view.KeepViewText();
});
```

A host that lets the user decide shows the choice from the handler, and each button resolves on the dispatcher:

```csharp
view.ConflictChanged += (_, _) => dispatcher.Post(() => conflictBar.IsVisible = view.HasConflict);

keepButton.Click += (_, _) => view.KeepViewText();
takeButton.Click += (_, _) => view.TakeStoreText();
```

A merged change is a step of the editor's own undo history, as an adopted refresh is. Each editor keeps one
history, so undoing the other writer's change in one view publishes that undo to the store and to every other view.

## Result shape

Every operation result except the open result derives from `DocumentViewCoordinatorResult<TStoreResult>`, which
composes the document-store outcome (`StoreResult`) with the view-synchronization outcome
(`ViewSynchronization`). `StoreResult` is `null` exactly when attached views blocked the operation before the
store was reached, and then `ViewSynchronization` is `Blocked`; a result rejects any other combination when it
is created. These sealed results cover the operations:

- **`DocumentViewCoordinatorDocumentResult<TStoreResult>`** is the result of a host replacement, release, commit,
  reload, conflict resolution and delete, which views can block. A blocked result carries the current snapshot as
  `BlockedSnapshot`.
- **`DocumentViewCoordinatorDirectoryResult<TStoreResult>`** is the result of a directory rename and a directory
  delete. A blocked result carries the source snapshots as `BlockedSnapshots`.
- **`DocumentViewCoordinatorUnblockedResult<TStoreResult>`** is the result of a discard, a rename and a save-as,
  which views never block, so its `StoreResult` is never `null`.

`StoreResult` is the single source for the document outcome, the failure and the snapshot, so a host logs a failure
and refreshes a snapshot from one shape. Construct these results through their `FromStore` factory, or through
`Blocked` for the operations that can block; both keep the store and view outcomes consistent.

The open result (`DocumentViewCoordinatorOpenResult`) has no `ViewSynchronization`, and its `Outcome` uses
the coordinator vocabulary, which can differ from the store outcome. Its `StoreResult` is `null` when view
validation answered before the store was reached.

`DocumentViewSynchronizationResult` has no public constructor: `Synchronized`, `Canceled`, `Blocked(issues)` and
`Unsynchronized(issues)` create it, and its `Issues`, one `DocumentViewSynchronizationIssue` per view, are
de-duplicated by view id with an ordinal comparison and sorted ordinally, so the reported order does not depend on
registration or enumeration order. When a view is reported more than once, the entry whose `Kind` takes precedence
is kept (a conflict, then pending edits, then a failure, then the attached state), and among entries of one kind
the one that carries a `Failure`.

An issue's `Kind`, a `DocumentViewSynchronizationIssueKind` that the constructor takes and rejects as `Unknown`,
says why the view blocked the operation or stayed unsynchronized, so a host tells a view that holds state from one
that failed without probing the view:

| `Kind` | The view |
| --- | --- |
| `Failed` | Failed a call or an earlier synchronization, or threw while the coordinator probed its state. |
| `PendingEdits` | Holds edits it has not published, and reports no conflict. |
| `Conflict` | Reports a conflict, whether or not it also holds pending edits. |
| `Attached` | Is attached to a document that a [release](#releasing-documents) would stop tracking. |

An issue's `Failure` is populated when the view reported one: a refresh, acknowledgment, identity update,
delete-lease, close, or state-probe failure, returned or thrown by the view. It is `null` when the view
blocked the operation through its state, which `Kind` names and the host can inspect on the view itself.
A conflict and pending edits take precedence over a recorded failure in `Kind`.

## Dispatcher

The coordinator owns no thread or message loop. Every action that touches the coordinator's state or a view member
runs through `IUiDispatcher.InvokeAsync` of the dispatcher supplied to the constructor, except the members of a view
that carries a dispatcher of its own, which [the section on that case](#views-on-their-own-dispatcher) describes:

- The dispatcher must run the action before its returned task completes and let the action's exceptions propagate;
  the task may complete asynchronously, because the coordinator awaits it instead of blocking.
- The coordinator consumes the results the action captured right after the task completes.
- A view call whose task has not completed when the action returns is awaited without blocking, and the step
  continues in a new dispatched action, so a view is touched only on the dispatcher thread whatever thread
  completes the task.
- A UI host passes the dispatcher of its message loop; a headless host passes a dispatcher that runs the action on
  the calling thread.
- A caller on the message-loop thread of a UI dispatcher awaits the coordinator's tasks and never blocks on one
  with `GetAwaiter().GetResult()`, because a view action then waits for the thread the caller holds, and the call
  deadlocks.
- Actions may arrive from arbitrary threads, from concurrent operations, and re-entrantly from inside a
  dispatched action (a view raising `ApplyRequested`). A dispatcher whose views are not thread-safe or
  reentrancy-safe must serialize or queue the actions itself. The coordinator promises no order between concurrent
  operations. One coordinator coordinates one store, and a second coordinator over the same store tracks only its own
  views.
- The subscription itself is never dispatched: the add runs on the thread that resumes the attach after its
  dispatched action completes - not necessarily the caller's thread or the dispatch thread, because the store
  open between them is asynchronous.
- A direct `DetachView` removes the handler on the calling thread, and coordinator-initiated removals
  during a stop or delete teardown run on the dispatch thread. Event accessors must be usable from any thread.
- The event-driven apply runs its store mutation on the raising thread; the acknowledgment that follows is
  dispatched.
- A view member that throws is isolated (reported through the operation result or recorded as unsynchronized
  state). A fault raised by the dispatcher itself fails the operation, except during the best-effort lease
  release on exit, which records the affected views as unsynchronized.
- Host-initiated mutations use `ReplaceAsync`; a view that publishes its own edits raises `ApplyRequested` and
  learns the outcome through `AcknowledgeApplyAsync`, and its publication is never blocked.

Members that return a task validate their own arguments before any work is dispatched: a `null` request or view
throws from the call itself instead of faulting the returned task. A request is otherwise forwarded unchanged, so
the store's argument errors (a missing document URI, an unencodable replacement format, an undefined conflict-resolution
choice) surface as failures of the returned task. `ReplaceAsync` and `DiscardAsync` take a cancellation token like
the other operations; a token canceled before the store is reached ends the operation with `DocumentMutationOutcome.Canceled`.

## Blocking policy

Operations that destroy the document behind a view consult attached view state first:

- A host replacement (`ReplaceAsync`) reports `Blocked` while a view has pending edits or a conflict, or its state
  probe throws, because the replacement would overwrite that text. A prior synchronization failure does not block,
  and the replacement refreshes the view.
- The check, the store replacement and the refresh of a host replacement run in one dispatched action, so when the
  dispatcher runs the views' own thread, typing cannot land between the check and the replacement.
- Once the store changed the document, a host replacement returns its result even when the dispatcher faults
  afterwards, and it reports the views it could not refresh as `Unsynchronized`.
- Delete and delete-directory report `Blocked` while a view has pending edits, a conflict, or an unsynchronized
  failure.
- A release reports `Blocked` while any view is attached to the document instance, whatever the view's state,
  because the view shows the document that the store would stop tracking.
- The check of a delete runs in the dispatched action that enters the delete leases, after they are entered, so
  typing cannot land between the check and the leases, and a blocked delete releases the leases again.
- That action reads the views again, so a view that detached since the delete started is neither leased nor
  checked.
- The recovery operations - commit, reload, and conflict resolution - block only on pending edits and conflicts
  and deliberately ignore a prior synchronization failure, so they can be retried and their post-operation refresh
  retries the failed synchronization.
- Operations that only change the document identity or path - rename, save-as, and directory rename -
  never block on view state. They cannot lose view edits, and the identity change is acknowledged
  afterwards; a view update failure is reported as `Unsynchronized`.
- A directory rename still reports `Blocked` when a view rejects its delete lease (see
  [delete leases](#delete-leases)).

The post-operation report covers view state, not only failures: a view that has pending edits or a conflict when
the report is composed - including one that acquired them while the operation ran - is reported as
unsynchronized.

## Publishing held-back edits

A view that holds typed text back, for example until typing pauses, implements `IDocumentPublishingView`.
Before an operation that must see the text the user sees, such as a save or a reload, the host calls
`PublishPendingEditsAsync`, and `WorkspaceEditApplier` calls it before a [language-server edit](#language-server-edits):
each such view raises `ApplyRequested` with its text, and the call completes once the store applied it.

A view that holds text back also raises `Edited` after each change of its text, and the coordinator reports it as
`AttachedDocumentChangeKind.Edited`, because no publication or change of the store announces the typing. That is what
arms the idle autosave and the draft write for such a view: `DocumentTextViewBase`, and so `EditorDocumentView` with
its default publish delay, raise it, and a view that holds edits back without raising it starts neither timer.

```csharp
DocumentViewCoordinatorPublicationResult published = await coordinator.PublishPendingEditsAsync(DocumentUri.FromLocalPath(path));

// The publication moved the version on, so the commit takes the snapshot the final check read.
if (published.Snapshot is { } snapshot)
    await coordinator.CommitAsync(new DocumentCommitRequest(snapshot.Identity, snapshot.OnDiskStamp));
```

The result carries a snapshot only when no view blocks, and the coordinator reads it in the dispatched action of
its final check, so a publication that typing scheduled cannot land between the check and the snapshot. A view
that cannot publish, that throws, or that holds a conflict is reported as `Blocked`. Without the publication a
store operation leaves the held-back text behind it: a save writes older text, and the view's next publication
overwrites a language-server edit.

A token that the caller cancels before the final check ends the call with `Canceled`, whether it was canceled
before the call, while the views publish or while the call waits for an apply in flight, and the result carries no
snapshot. The store still applies the edits that a view raised before the cancellation. Once the final check
started, the call returns its result whatever the token does afterwards.

`ApplyRequested` stays on the base contract, and a raise has no completion of its own:
`PublishPendingEditsAsync` is its completion channel. The call also awaits an apply that a view raised before
the call and that is still in flight, and an apply that a view raises inside the acknowledgment of one, so its
report covers every edit the views of the document published.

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
        await coordinator.CommitAsync(new DocumentCommitRequest(changed.Identity, changed.OnDiskStamp));
}
```

- **The replacement refreshes every view.** The views keep their text and publish the new encoding with their later
  edits, and the document reports unsaved changes until the commit writes it.
- **Typing between the publication and the replacement blocks the replacement.** The result is `Blocked`, and the
  host publishes again.
- **A commit that fails keeps the new encoding on the document.** A character the encoding cannot represent fails
  the commit with the `InvalidEncoding` failure code, so the host replaces the previous format back or discards.
- **A reload with another encoding needs a clean document.** The coordinator's `ReloadAsync` takes the request that
  the [document store guide](DocumentStoreGuide.md#encoding) describes, and a document with unsaved changes answers
  `UnsavedChanges`, so the host saves or discards before it asks again.

## Unsynchronized state

A view whose refresh or acknowledgment failed is retained as unsynchronized, with the failure detail for
reporting, until a successful refresh or identity acknowledgment clears that state. The
[blocking policy](#blocking-policy) states which operations block on it.

## Delete leases

Delete operations (file and directory) and directory moves ask attached views that implement
`IDocumentDeleteLeaseView` to enter a delete lease. A lease is a view-defined barrier, for example
suspending live updates while the move runs. A view without the capability is skipped, because it cannot hold
state that one of those operations would lose.

When a view rejects the lease, the operation is reported as `Blocked` before the store is reached; entered
leases are always released, including when the operation throws, and a lease whose release started is not
released again.

A lease-release failure is reported as an unsynchronized issue on the result, and it is also recorded as
unsynchronized view state unless the operation closes the view anyway.

The lease is two-phase - the views enter it, the store operation runs, and the views release it - because a
barrier must hold while the operation runs, which a check made before the operation cannot do. VS Code's
file-operation participants (`workspace.onWillDeleteFiles`, mirrored by the LSP's `workspace/willDeleteFiles`)
contribute edits but cannot block a delete, so they do not replace a view-defined barrier.

## Identity changes

Rename, save-as, and directory rename ask attached views to acknowledge the new identity through
`AcknowledgeIdentityAsync`; a view that cannot accept the change is reported as `Unsynchronized` on the result and
is retained as [unsynchronized](#unsynchronized-state).

A view that attached while a directory move was in flight is acknowledged as well, matched to its moved
document by its document key.

The save-as of an untitled document is such a change: the view keeps its `DocumentKey` and receives the
snapshot of the `file` document, and a `DocumentTextViewBase` raises `DocumentRenamed`. A commit, a reload, a
conflict resolution or a delete of an untitled document reports the `NotOnDisk` outcome of its store result
whatever its views hold, and leaves the views alone, so a host that offers a save for it
[publishes the held-back edits](#publishing-held-back-edits) and then saves as.
The [document store guide](DocumentStoreGuide.md#untitled-documents) describes the document.

## Concurrent operations

Operations on one document can overlap, and the coordinator promises no order between them. These rules keep an
overlap from leaving a view on older text or on a document the store stopped tracking, provided the
[dispatcher](#dispatcher) serializes its actions:

- A view that attaches while a replacement runs opens on the newest snapshot of the document, and
  `OpenWithViewAsync` returns that snapshot instead of the one the open loaded.
- A view whose document a release, a delete or a move removed from the store after the open is not opened on it.
  When the store had answered `AlreadyOpen`, because another caller loaded the document and then released it after
  its own view refused it, `OpenWithViewAsync` opens the path once more and attaches the view to the document that
  open loads. When the call loaded the document itself, it returns `OpenFailed` without a snapshot, the view is
  neither opened nor registered, and the host opens the path again. `AttachViewAsync` returns `NotFound` for a
  document the store no longer tracks.
- A discard whose acknowledgment arrives after a newer snapshot reached a view leaves that view alone, so the
  restore cannot move it back.
- A view that acknowledges a rename, a save-as or a directory rename follows the newest snapshot of the moved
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
  records the view as [unsynchronized](#unsynchronized-state), or fails the attach.

The coordinator does not serialize the calls to one view, because a view can raise `ApplyRequested` inside a call
and the apply it starts calls the same view again, so a wait for the earlier call would deadlock. A view that
completes later orders its own calls: it ignores a snapshot older than the one it holds, as `DocumentTextViewBase`
does, and it keeps text typed while a call runs. It also closes a document that an open adopts after a
cancellation closed the view. Each call must complete, because a task that never completes holds its operation
and a stop.

Each call takes a token so that a view that waits learns the coordinator stops waiting for it:

- **The stop cancels every token.** `StopAsync` cancels the token of the coordinator before it waits for the active
  operations, so a view that passes its token on ends the call, and the operation and the stop end with it. A view
  that ignores the token still holds the stop.
- **The caller of an operation that can be canceled cancels the token of the calls it waits for.** An attach
  cancels the token of `OpenAsync` when the caller cancels the token of the attach. A call that finishes a change
  the store already made, such as `RefreshAsync` or `AcknowledgeApplyAsync`, receives the stop alone, because a view
  that abandoned it would diverge from the document.
- **A close receives the stop alone.** `CloseAsync` and `ReleaseDeleteLeaseAsync` run to their end whatever the caller
  does. A close during the stop receives a canceled token, and a view that observes it releases what it holds without
  waiting for anything that can be skipped.

Each step that checks a state and then acts on it stays closed while a call is pending:

| Step | While a call is pending | Kept closed by |
| --- | --- | --- |
| Attach | The view is opening and is not registered. | The attach holds a claim on the view instance, so a second attach of it waits. It reports `AlreadyOpen` when the first registered the view, and opens the view itself when the first failed. The registration action looks at the store again after the open. A document that was released, deleted or moved fails the attach with `OpenFailed` and closes the view, after one more open of the path when the store had answered `AlreadyOpen`, and a document that changed meanwhile refreshes the view once it is registered, so later changes reach it. A token canceled while the view opens, or while the attach waits for another attach of the view, ends the call with `Canceled` at once. The call closes a view it was opening, and leaves alone a view that another attach is opening. |
| Release | An attach is opening a view, so no view is registered and the release is not blocked. | The attach refuses a view whose document is gone, as above. A release checks the registrations and releases in one action that calls no view, so a registered view always blocks it. |
| Delete lease | A view is entering or releasing its lease. | The check of the views runs after every entry completed, so typing that landed before an entry completed blocks the delete, and the lease of the view refuses typing after it. A view that rejects the lease, or a check that blocks, rolls the entered leases back after the other entries completed. Each entry is released once, and a delete closes its views after the releases completed. |
| Publication | A view is publishing. | The call waits for every `PublishPendingEditsAsync` task, then for the applies in flight, and reads the snapshot in the action of the final check. A token canceled meanwhile ends the wait with `Canceled`. |
| Identity change | A view acknowledges a rename. | The registration moves to the new path when the acknowledgment completes, and the view then follows the newest snapshot of the moved document, so a replacement that reached it meanwhile still arrives. An acknowledgment of an older rename that completes after a newer one leaves the registration at the newer path. |
| Teardown | A view is closing. | The stop removes the registrations and refuses new operations before it closes any view, so nothing attaches to the view or calls it meanwhile. The stop completes after every close completed. |

One window stays open. A replacement checks the pending edits of the views and replaces the text in one action,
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

A call marshaled to another dispatcher is a call that [completes later](#views-that-complete-later): the section
awaits it without blocking and continues in a new action of the coordinator's dispatcher. Each row of that table
therefore holds across dispatchers, because the pending call is all it depends on, and a read of the state of a view
is such a call too. The delete lease holds the barrier in the window of the view itself, so the check that follows
the last entry reads a state that typing in any window cannot change.

The window that stays open grows by one: a host replacement checks the state of each view and then calls the store,
and typing in a window can land between the two, which no dispatcher can prevent because the check and the store
call run on different threads. The refresh probes and refreshes a view in one action on its dispatcher, so the view
keeps that typing, and the result reports it as an unsynchronized view with the kind `PendingEdits`.

- A view raises `ApplyRequested` on its own thread, and the store mutation of the apply runs there.
- A dispatcher of a view that refuses a call, as the dispatcher of a closed window does, fails that view only. The
  failure has the code `ViewDispatcherUnavailable`, and the coordinator treats the view as one whose member threw:
  it records the view as unsynchronized and reports it as a `Failed` issue. A replacement still reaches the store
  and the other views, a publication or a delete is blocked by the view like by any view that failed, and a stop
  still unsubscribes and closes every other view. Detach a view before the dispatcher of its window shuts down.

## Reuse and closure

- A view that is already registered is reported as `AlreadyOpen` with the snapshot of the document it is attached
  to.
- A different view that duplicates a registered view id is `ViewInUse`, and the result carries no snapshot when
  the coordinator sees the duplicate before it loads the document.
- A view whose own `OpenAsync` answers `AlreadyOpen` is `ViewInUse` and stays untouched, unless a concurrent open
  registered the same instance, which is a no-op reported as `AlreadyOpen`.
- A view that already has a document, pending edits or a conflict is `ViewUnavailable`; when a view member threw
  while the coordinator read the id or the state, the failure of the result carries the exception.
- Any other unexpected exception of the open or attach phase is `OpenFailed` without a snapshot.
- A file or directory delete that completes closes and detaches every attached view of the removed
  documents, including a view that attached to a removed document while the delete ran. A view that the host
  attached to another document while the delete ran stays open. A delete issued with the URI that a rename vacated
  answers `DocumentNotFound` and closes no view of a document that the store still tracks under its new URI.
- A directory rename leases and acknowledges only the captured views that still show the moved document: a view that
  the host detached, closed, or attached to another document while the rename ran is left alone, and
  `AcknowledgeIdentityAsync` of a view answers `Failed` for a change of another document key.
- A view whose `CloseAsync` throws is still detached, and the result reports it as an `Unsynchronized` issue whose
  `Failure` has the code `ViewCloseFailed` and carries the exception.
- Stopping the coordinator (`StopAsync`/`DisposeAsync`) rejects new operations, waits for active ones, closes and
  detaches every registered view, and releases all view-tracking state.
- A `StopAsync` or `DisposeAsync` call from inside a view member, a dispatched action, or the dispatcher
  of an active operation throws `InvalidOperationException`, because the stop would wait for that
  operation. Request the stop from outside the operation.
- The check follows the operation's flow, so work the member starts, a `Task.Run` call included, and code that
  runs on the member's thread meanwhile, a nested message loop included, throws too.
- A coordinator dispatcher that faults before it runs its action, which breaks the dispatcher contract, faults the
  stop completion. Every later caller observes the same fault, the registered views may stay unclosed and
  subscribed, and the coordinator stays stopped.

## Reading documents

`IDocumentViewCoordinator.Documents` returns the coordinator's own store as an `IDocumentReader`, so a
consumer that only inspects document state reads snapshots through the coordinator's reader without taking the full
store. Its `Options` carry the identity policy the coordinator uses to match views to documents; the
[document store guide](DocumentStoreGuide.md#read-side-slice) describes the reader.

`GetAttachedViews` lists the views attached to the document of a `DocumentUri`, in the order they attached, for any spelling
the identity policy treats as the same document, and `IsViewAttached` tells whether the coordinator tracks a view. Both read the coordinator's records
and no view member, and they return an empty list and `false` after a stop.

## Releasing documents

The store keeps a document tracked until the host stops it, so a document that `OpenAsync` or a
[language-server edit](#language-server-edits) opened stays in memory with its text. `ReleaseAsync` stops tracking
a document that no view shows and that has no unsaved changes:

```csharp
DocumentViewCoordinatorDocumentResult<DocumentReleaseResult> released =
    await coordinator.ReleaseAsync(new DocumentReleaseRequest(snapshot.Identity));

if (released.StoreResult is null)
    Console.WriteLine($"{released.ViewSynchronization.Issues.Count} view(s) show the document.");
```

- A view attached to the document instance blocks the release, whatever its state, and the issues name the views.
  The host detaches or closes them first.
- A document with unsaved changes reports `UnsavedChanges` in `StoreResult`, so the host commits or discards first.
- The check of the views and the store release run in one dispatched action, so a registration cannot land between
  them. A registration before the check blocks the release, and one after it is
  [refused](#concurrent-operations) because the document is gone.
- A release raises no `AttachedDocumentChanged`, because that event covers the documents that have a view.
- A canceled token ends the release with `Canceled` before it reaches the store, and the document stays tracked.

A release changes neither a view nor the file. A later `OpenAsync` of the path reads the file again as a new
document, and a request that carries the released identity reports `DocumentNotFound`.

## Language-server edits

A language server answers a rename or a code action with a `WorkspaceEdit` of line and character edits.
`WorkspaceEditApplier` applies it through the coordinator, so every attached view follows the change:

```csharp
var edits = new WorkspaceEditApplier(
    coordinator,
    new WorkspaceEditApplierOptions { OpenOptions = DocumentOpenOptions.Default with { CreateIfMissing = false } });

WorkspaceEditApplyResult result = await edits.ApplyAsync(edit);
```

A host that wants the user to see a rename before it applies shows a `RenamePreview`. `IRenameProvider` first
answers `PrepareRenameAsync` with a `RenamePreparationResult`, so the user learns that a position cannot be
renamed before typing a name:

- `Renameable` carries the range and the placeholder of the symbol, and the placeholder fills the prompt.
- `NotRenameable` carries the message of the language server when it gave one.
- `Unsupported` means the provider cannot prepare a rename, so the host prompts without a prefill.
- `Failed` means the question got no answer, and `Canceled` means the caller canceled it.

`RenamePreviewBuilder.Build` then turns the edit of `GetRenameEditsAsync` and the current text of each document
into the model:

```csharp
RenamePreparationResult symbol = await renames.PrepareRenameAsync(new RenamePreparationRequest(uri, text, caretOffset));

if (symbol.Outcome == RenamePreparationOutcome.NotRenameable)
    ShowStatus(symbol.Message ?? "There is nothing to rename here.");
else if (await renames.GetRenameEditsAsync(new RenameRequest(uri, text, caretOffset, newName)) is { } edit)
{
    RenamePreview preview = RenamePreviewBuilder.Build(edit, documentUri => store.TryGetSnapshot(documentUri, out var snapshot) ? snapshot.Content : null);

    foreach (RenamePreviewDocument document in preview.Documents)
    {
        foreach (RenamePreviewChange change in document.Changes)
            Console.WriteLine($"{document.DocumentUri}: {change.OriginalLine} -> {change.ResultLine}");
    }
}
```

A change carries the replaced text, the replacement, the line it starts on, and that line with the change applied
alone. A document whose text the callback cannot give still lists its changes, with `null` for the original text and
the lines. The model applies nothing; the applier below applies the edit once the user accepts it.

Use the applier when the documents live in the store. A host with no store applies the edits that name one editor's
document with `CodeEditorWorkspaceEditExtensions.ApplyDocumentEdits` of `Nickelony.CodeKit.LanguageFeatures.Controllers`,
called on the `CodeEditor` of the editor. That call edits the one editor directly, skips the edits of every
other document and every file operation, applies several steps that name the document as one batch, and checks no store
version, so the host rejects an edit that was computed for older text before it applies it. Only the applier plans every
document of the edit against the store version, carries out the steps in order, reaches the documents that no editor
shows, and has every attached view follow the change.

The options open a document the store does not track; `CreateIfMissing = false` keeps an edit that names a missing
file from opening it as a new empty document. An apply runs in four steps:

1. It opens each document the store does not track, when `OpenOptions` is set.
2. It has the views of each document publish their pending edits, so the edit addresses the text the user sees, and
   it records the version each publication left.
3. It converts the edits against the snapshot the store holds now into one whole-content replacement per document
   the edit changes.
4. When the plan succeeded, it replaces the documents one at a time.

The `WorkspaceEditPlan` that the result carries as `Plan` is all or nothing, and a plan with an issue changes no
document. Each `WorkspaceEditPlanIssue` names a document and a `WorkspaceEditPlanIssueKind`:

| Kind | The document |
| --- | --- |
| `DocumentNotTracked` | is not tracked; when the apply tried to open it, `OpenResult` carries the failed open, and a document that is no `file` URI is never opened, so its issue has no `OpenResult`. |
| `InvalidRange` | has an edit whose range ends before it starts. |
| `EditsConflict` | has edits that overlap. |
| `PendingEditsNotPublished` | has a view that kept edits it could not publish, a conflict or a failed synchronization. |
| `DocumentChanged` | changed after its views published and before the plan, such as by a publication that typing scheduled, or has another store version than the edit states. |

An edit states the version of the text it addresses in `TextDocumentEdit.Version`, as the store numbers it. The plan
refuses a document whose store version differs, because the language server computed the edit for older text and its
line and character positions would land in the wrong place. An edit that states no version is planned against the
text the document holds, and `ChecksDocumentVersions = false` makes the plan ignore a stated version too.

The replacements are not atomic, and `Replacement` reports each document. Each one goes through `ReplaceAsync`,
so a document keeps the user's text in two cases:

- When the user typed after the plan and the publication reached the store, its replacement is stale.
- When the typing is still pending in a view, the replacement is blocked and the target is not applied, with
  `ViewHoldsPendingEdits`.

`ViewSynchronization` maps each document the replacements
reached or the views blocked to its view synchronization, so a host sees a view that held edits or did not follow.
Either way an earlier document keeps its confirmed change. The [change-set applier](DocumentStoreGuide.md#the-document-change-set-applier)
owns the replacement rules, from version chaining to cancellation.

A replaced document that no view shows has its change in the store and nowhere a user sees it. The option
`CommitsUnattachedDocuments`, off by default, makes the apply commit each such document once all the replacements of a run
completed, so the change reaches the file. A replacement that is partial or canceled commits nothing, because a file would
hold half of an edit; the result lists the changed documents that no view shows as `UncommittedDocuments`, each as the snapshot
with its change, for the host to save through `CommitAsync` or to discard. The result lists the committed documents as
`CommittedDocuments`, each as the clean snapshot the commit left, and it reports a commit that did not write its file in
`FailedCommits`, keyed by document, a commit that the token canceled included. A failed commit leaves its document changed and
unsaved, and it undoes no replacement and no other commit. A document that a view shows is never committed, because the person
who sees it decides whether to save.

A canceled token never throws. A cancellation before the plan returns a plan with no target and no issue and a
`Canceled` replacement result, so the host reads the same outcome as after the first replacement, and no document
changed. From the first replacement on, a cancellation, a stop or a dispatcher that rejects a replacement ends the
apply with a `Canceled` or `PartiallyApplied` replacement result, whose failure carries the fault, so the host learns
which documents changed. A stop of the coordinator before the plan throws `ObjectDisposedException`, and no document
changed.

What follows an apply is host code, such as saving the documents that no view shows and then
[releasing](#releasing-documents) them, because the apply leaves every document its text steps opened tracked.
`OpenedDocuments` names them, a canceled or partial apply included, and never a document the store tracked before the
apply, so a host releases a committed document only when `OpenedDocuments` names it and leaves the others to whatever
else holds them.

### File operations in an edit

An edit that `WorkspaceEdit.Changes` lists with a `CreateFile`, `RenameFile` or `DeleteFile` applies its steps in the
order of the list. A run of text edits is planned and replaced as above, and each file operation runs on its own through the
coordinator, so the store and every attached view follow it. The first step that does not complete ends the apply and keeps
the steps before it, which is the `abort` failure handling that a provider advertises to a server. The provider returns such
an edit only when `LanguageServerFeatureProviderOptions.ApplyResourceOperations` is set.

| Step | What the applier does |
| --- | --- |
| `CreateFile` | writes an empty file, so a later text edit of the new file applies; an existing file is emptied with `Overwrite`, left alone with `IgnoreIfExists`, and otherwise fails the step. |
| `RenameFile` | moves the file or folder and rebases the tracked documents and their views; an existing destination file is replaced with `Overwrite`, left alone with `IgnoreIfExists`, and otherwise fails the step. |
| `DeleteFile` | removes the file and closes its views; a folder needs `Recursive`, and a missing target is skipped with `IgnoreIfNotExists`. |

A step reads the files through the store, so it opens them first, with `OpenOptions` when it is set. A file the
store cannot load as text fails its step, and so does a file whose view holds edits the store lacks. A create or a
rename makes the missing folders above its target. A text edit after a rename names the new URI, as the server sends
it. A step releases the documents it opened once its file is written or moved, so `OpenedDocuments` lists the
documents of the text steps alone, and a later open of a file the edit touched reads the file again.

`ResourceOperations` of the result lists each step that ran, in order, as a `ResourceOperationResult` with an
`Applied`, `Ignored` or `Failed` outcome and the failure of a failed one; the failed step is the last. For an edit with file
operations, `Plan` and `Replacement` cover the runs of text edits that were planned and applied, so a plan with an issue can come
with the replacement of the steps before it. An edit of file operations alone reports a completed replacement of no document.

### Edits that need confirmation

A server can annotate a change with a label, a description and a request that the person confirm it first. An edit with
such an annotation goes to `WorkspaceEditApplierOptions.ConfirmAnnotatedEditAsync` before the applier opens, publishes
or changes anything. The hook gets the annotated changes as `ChangeAnnotationGroup` values, one per label with the
documents it touches, and answers `true` to apply the whole edit or `false` to leave every document and file as it is:

```csharp
var edits = new WorkspaceEditApplier(
    coordinator,
    new WorkspaceEditApplierOptions
    {
        ConfirmAnnotatedEditAsync = (groups, cancellationToken) => ShowChangesAsync(groups, cancellationToken),
    });

WorkspaceEditApplyResult result = await edits.ApplyAsync(edit);
// result.Confirmation: NotRequired, Accepted, Declined, NoHook or Canceled.
```

| `Confirmation` | What happened |
| --- | --- |
| `NotRequired` | No annotation of the edit asks for confirmation, so the hook was not asked. |
| `Accepted` | The hook answered `true`, and the apply went on. |
| `Declined` | The hook answered `false`, so no document and no file changed. |
| `NoHook` | An annotation asks for confirmation and the applier has no hook, so it refused the edit. |
| `Canceled` | The token was canceled before the hook answered, so no document and no file changed. |

A declined edit, and one with no hook to ask, comes back with a plan that names nothing, no `Replacement` and no file
operation, so a host that reports the outcome to a server counts an edit as applied only for `NotRequired` and
`Accepted`. The hook runs on the thread that called `ApplyAsync`, before the apply first awaits, so it can show a
window. Two applies at once can ask at once. An exception of the hook ends the apply with that exception, and no
document changed.

A host that sets the hook also sets `LanguageServerFeatureProviderOptions.ConfirmAnnotatedEdits`, which tells the server
that annotations are welcome (the [provider guide](ProviderGuide.md#options)). A refused edit leaves no step to undo.

### Undoing an edit across files

An applier whose options carry a `DocumentHistoryTracker` in `Histories` records the edit in the
[undo histories](UndoGuide.md) of the files it changes, as one group, so a rename across files undoes and redoes as one
step.

```csharp
var histories = new DocumentHistoryTracker(coordinator);
var applier = new WorkspaceEditApplier(coordinator, new WorkspaceEditApplierOptions { OpenOptions = openOptions, Histories = histories });

await applier.ApplyAsync(renameEdit);

UndoResult undone = await histories.UndoAsync(histories.GetHistory(DocumentUri.FromLocalPath(path)));
// undone.Outcome: Applied, or Refused with the blocking history and the number of newer steps above the edit.
```

A command run opens a group through the undo group factory of the runner, and the apply joins it. An apply with no group
open in its flow opens one named `UndoDescription`, which is `Workspace edit` by default.

- **A recorder carries the document of a view.** The replacement refreshes the view, so the recorder of the view records
  the change as a mirror entry of the group, and the undo plays the engine groups and restores the caret and the selection.
- **One entry carries the other files.** The text of a file that no recording view shows, a created file, a renamed file or
  folder, and a deleted text file are kept in one entry, because the checks of a group run before any child does. The check
  follows each path through the renames that came after the change, and it answers blocked when a file is not as the edit
  left it: typed in, saved with other text, renamed, deleted or created again since.
- **The group spans every file it changed.** The entry that carries the other files spans their histories, so typing in
  any of those files lands above the group, and the undo of the edit is refused until that typing is undone. The result
  names the history, the newest step above and the number of steps (`BlockingEntryCount`). Those files are one change,
  so `UndoHereOnlyAsync` is refused for them, and it still undoes the part of a document that a recording view shows.
- **The undo runs newest change first and the redo in the order of the edit.** The undo restores text, moves renamed files
  and folders back, deletes created files and writes a deleted file again, and a document that the apply wrote to its file is
  written again. The run releases the documents it opened to read when it left them clean and shown by no view.
- **A deleted text file comes back.** The entry keeps its text up to `WorkspaceEditApplierOptions.MaxKeptContentBytes`,
  one megabyte by default. A deleted file above the limit, a deleted folder and a file that a rename replaced record a
  barrier in the histories of the files they deleted or overwrote, and those histories end there.
- **A failure after the first change sets a barrier.** The files are then in no state that an entry describes.
- **A cancellation counts before the first change only.** The entry checks the token once, and the changes after it run
  to their end, because files that a canceled run left half changed match no step.

The [undo history design](UndoHistoryDesign.md#6-files-and-workspace-edits) records the reasons.

## Undo and redo of a document

`DocumentHistoryTracker` of the `Nickelony.CodeKit.Documents.Views.History` namespace keeps one [undo history](UndoGuide.md)
for each document that a view shows, under the URI of the document, in an `UndoTracker` that the other contexts of the
host join. `EditorUndoRecorder` of `Nickelony.CodeKit.Documents.Views.Wpf` and `Nickelony.CodeKit.Documents.Views.Avalonia`
mirrors the undo stack of one editor into that history, so typing, a replacement from the store and a command sit in one
order.

```csharp
var histories = new DocumentHistoryTracker(coordinator);
UndoHistory explorer = histories.Tracker.CreateHistory("explorer");

// Once the view is attached to its document:
var recorder = new EditorUndoRecorder(editor, view, histories);

// A menu item or a command undoes the history of the document, after the views published what they hold back:
UndoResult undone = await histories.UndoAsync(recorder.History);
```

- **The engine keeps recording.** It restores the caret and the selection, and the recorder pushes a marker into the group
  of every update and records one entry for it. An undo or a redo of the entry plays the engine groups that hold the
  markers, then waits until the store and the other views hold the new text.
- **A run of typed characters is one step.** One character typed or deleted next to the previous one within
  `EditorUndoRecorderOptions.TypingMergeWindow` joins the step before it. The default is one second, and a window of zero
  records every character. A save, an undo, a redo, a barrier and a command seal the step.
- **The gesture goes to the history.** The recorder replaces the undo and redo bindings of the editor, so a key, a menu item
  and `TextEditor.Undo()` reach `DocumentHistoryTracker.UndoAsync`. The routed command returns before the run ends, and
  the result reaches the host through `UndoTracker.RunCompleted`.
- **One recorder records a document.** The first recorder of a document holds the recording, and the typing in another
  view of the document is recorded when the store refreshes the recording view with it. The other recorders only route the
  gestures, and the next in line takes the recording over when the first is disposed. Typing that this view had not published yet is
  one step of the history from then on, which undoes through the store.
- **An entry degrades to a text entry** that puts the text before or after back through the store, when the engine cannot
  play its group: the editor replaced or cleared its stack, a replacement of the store pushed a group into it, the
  recorder was disposed, or a step that left the history, such as one that a barrier of another file removed, sits
  above the entry in the engine stack. An update that the editor continued into the group before it, as a paste
  reindent does, extends the step of that group and adds none. When a save or a later step sits between the two,
  the update and its step are text entries, which each take one press, and every earlier entry of the recorder
  becomes a text entry with them, so those steps lose the caret restore too. The check of such an entry is blocked
  once the text is not what the step left.
  A document that the store does not track, such as a file that the host released after its tab closed, is undone
  through its file: the entry opens it, writes and commits the other text, and releases it again.
- **Code that bypasses the history ends it.** A call of `UndoStack.Undo()` or `ClearAll()` on the engine records a barrier
  that names it, a new undo stack does the same, and an editor that shows another document does the same unless the text matches.
- **The history follows the document.** A rename moves it to the new URI, and a commit, a save-as, a reload from
  disk or a discard marks its saved point, because the store reports the document clean with the text of its file.
  The last view that closes drops the entries that sit on it alone. An entry that spans several histories stays, as a
  text entry, with its history. A document that opens again with other text than it closed with ends the history with a barrier.

## Reviewing a change

A person decides hunk by hunk what a change does to one or more documents. `ChangeReviewSession` of the
`Nickelony.CodeKit.Documents.Views.Review` namespace keeps that decision for two kinds of change. A **proposal** is
the new text of a document that an agent or an outside tool puts forward, and nothing changes until the person
accepts a hunk. An **applied change** is a change the document holds already, such as a write of another program to
its file, and nothing changes until the person rejects a hunk. Accepting always means the document holds the lines
of the after text, and rejecting means it holds the lines of the before text:

```csharp
using ChangeReviewSession review = await ChangeReviewSession.StartAsync(
    coordinator,
    [new ChangeProposal(DocumentUri.FromLocalPath(path), proposedText)]);

ChangeReviewDocument document = review.Documents[0];

await review.AcceptHunkAsync(document.DocumentUri, document.Diff.Hunks[0]); // the document takes this hunk
await review.RejectAllAsync();                                             // the proposal drops the rest
```

- **The documents must be open.** `StartAsync` and `StartAppliedAsync` throw `ArgumentException` for a document the
  store does not track or that no view shows, `InvalidOperationException` for a document whose view holds edits it
  cannot publish or a conflict, and `OperationCanceledException` when the token is canceled, because a hunk that
  lands in a document nobody sees would change it unseen.
- **The pending hunks are the diff of the before text against the after text.** `ChangeReviewDocument.Diff` lists
  them, `BeforeText` and `AfterText` are its two sides, `IsApplied` says which of the two the document holds, and the
  counts say how many hunks the person accepted and rejected.
- **A proposal replaces the document when the person accepts.** The document becomes its current text plus the hunk,
  so every view follows and an editor records one undo step. Rejecting touches no document, and `AcceptAllAsync`
  replaces each document once.
- **An applied change replaces the document when the person rejects.** The document gets the earlier lines of the
  hunk in one replacement, so an editor records one undo step and the document has unsaved changes. Accepting touches
  no document, and `RejectAllAsync` replaces each document once with its text before the change.
- **A hunk is found by its line runs.** The hunk of a diff that another component computed with the same options
  names the same pending hunk, and a hunk that is not pending is `UnknownHunk`.
- **A document that changed meanwhile is diffed again.** Every action has the views publish their edits and compares
  the text of the store with the text the review addressed. When they differ, because the person typed or undid a
  decision, the review takes the new text as its current and original text, the action does nothing and reports
  `Rebased`, and the person decides on the new hunks. `ReviewedDocumentChanged` tells a host to call `RefreshAsync`.
  A decision that changed the document and that the person undid in the editor is pending again after that refresh,
  so `AcceptedHunkCount` and `RejectedHunkCount` do not count it.
- **Typing carries into the other side of the change.** The review merges the typed text into the proposal, or into
  the text before an applied change, with `ThreeWayMerger` of `Nickelony.Toolkit.TextDiff`, against the text it last
  diffed. A hunk therefore never removes a line the person typed, and Accept all and Reject all keep it. Where the
  typing and the change touch the same lines, the document keeps the typed lines and the hunk adds the lines of the
  other side after them, so the person decides about the second version. A proposal that deletes lines the person
  edited loses that hunk.
- **A renamed document stays in the review, and a closed document leaves it.** The session finds a renamed document
  by its key and names it by its new URI. The action that notices a closed document skips it, lets the other
  documents take the action and reports `DocumentClosed` with its URI, and `Documents` does not list it.
  `ReviewedDocumentChanged` also fires for a rename and a close, so a host calls `RefreshAsync`.
- **`RestoreAsync` takes the decisions that changed the documents back.** It gives each document the text it held
  when the review started or last diffed it again, in one replacement, so those hunks are pending again and the
  other decisions stay. A document that changed after the last action keeps its text and the call reports `Rebased`.
- **Disposing ends the waiting actions.** The action that runs finishes, and an action that waits behind it throws
  `ObjectDisposedException`, so a host that disposes the session on `Resolved` leaves no call pending.

### An outside write to an open document

The file of an open document that has no unsaved changes reloads at once when another program writes it. A host
that passes `reportReloaded` to `DocumentViewReloadHooksFactory.Create` receives the snapshot before and the
snapshot after each reload that changed the text, and starts the review from it:

```csharp
// One review per document, keyed by the identity policy of the store.
DocumentUriComparer identity = coordinator.Documents.Options.DocumentIdentity.Comparer;
var reviews = new Dictionary<DocumentUri, ChangeReviewSession?>(identity);

FileReloadHooks<DocumentConflictResolutionMode?> hooks = DocumentViewReloadHooksFactory.Create(
    coordinator,
    dispatcher,
    decideConflict,
    reportReloaded: async (before, after, cancellationToken) =>
    {
        // The key is taken before the first await, so a second write that arrives meanwhile starts nothing.
        if (!reviews.TryAdd(after.DocumentUri, null))
            return;

        try
        {
            reviews[after.DocumentUri] = await ChangeReviewSession.StartAppliedAsync(
                coordinator,
                [new AppliedChange(after.DocumentUri, before.Content)],
                cancellationToken);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            reviews.Remove(after.DocumentUri);
            ShowStatus($"{after.DocumentUri} changed on disk, and the change cannot be reviewed: {exception.Message}");
        }
    });
```

- **The review starts after every view follows the file.** The callback runs on the dispatcher thread and the reload
  pass waits for it, so it starts the review and returns, and the person decides later.
- **A document with unsaved changes keeps the conflict path.** The reload reports a conflict instead of replacing the
  text, so no review starts.
- **A second write extends the review.** The session sees the new text of the document, diffs it again against the
  text before the first write, and the person decides on the combined change. The callback starts a review only for
  a document that has none, because a second session over one document would compete with the first.
- **A fault of the callback does not fail the reload.** The reload has succeeded by then, so the hooks post the
  fault to the dispatcher, where the unhandled-exception handler sees it, and the files that wait behind it still
  reload. A start that cannot succeed, such as a document that closed meanwhile, is caught in the callback.

### Showing a review

`ChangeReviewPanel` of `Nickelony.CodeKit.Documents.Views.Wpf` and `Nickelony.CodeKit.Documents.Views.Avalonia` shows a
session in a [diff view](EditorGuide.md#diff-view): the text before the change on the original side and the text
after it on the modified side, with the stage icon of a hunk accepting it and the revert icon rejecting it. A host
that closes its window when the person decided everything listens to `Resolved`. The panel follows every change of
the session, so a decision made through an inline presenter or a command shows in the panel too, and a click on a
hunk of texts the session has left behind decides nothing and shows the review again.

The panel is a lookless control, so its default template names the parts `PART_AcceptAll`,
`PART_RejectAll`, `PART_Restore`, `PART_Previous`, `PART_Next`, `PART_DocumentList` and
`PART_DiffHost`, and `StatusText` and `HasSeveralDocuments` are the properties that a template binds or triggers on.
Its colors are the keys of `DocumentViewsResourceKeys`, and the [theming guide](ThemingGuide.md) says how a host
includes the theme and overrides a key. The tints and icons of the diff, and of an inline presenter, are the
`DiffPanel` keys of `EditorResourceKeys`, so one override colors both.

`InlineReviewPresenter` of the same packages shows one document of a session inside the editor that holds it, so the
person decides in the text itself:

```csharp
using var presenter = new InlineReviewPresenter(editor, review, documentUri);

presenter.Resolved += (_, _) => review.Dispose(); // every hunk is decided
```

- **The editor keeps its text, its caret and its undo history.** The lines of a hunk that the editor holds are tinted,
  and the lines that it does not hold stand above them as a read-only block that no caret or selection enters.
- **Which lines the editor holds follows the kind of change.** An applied change leaves the added lines in the editor
  and shows the removed lines in the block. A proposal leaves the lines it would replace in the editor and shows the
  proposed lines in the block after them, or below the last line when nothing follows.
- **A gutter offers an accept icon and a reject icon at the first line of each hunk.** A click runs
  `AcceptHunkAsync` or `RejectHunkAsync` of the session, so the document changes in one undo step of every view, and
  `ReviewActionCompleted` reports how the action ended. A host that decides without a click calls the session.
- **Typing hides the marks until the session diffs the new text.** A mark names a line number, so the presenter clears
  every mark at the first edit. Once typing pauses, it asks the session to look at the document, which publishes the
  edit of a view that publishes only on request, and it draws the hunks again when the session answers `Rebased`.
- **A rename keeps the marks.** The presenter finds its document again with `ChangeReviewSession.TryGetCurrent`, which
  matches the `DocumentKey` that a rename keeps, so the marks stay once the session names the document by its new URI.
- **A second editor of the document needs a presenter of its own.** Every presenter follows
  `ChangeReviewSession.DocumentsChanged`, so a decision made through one editor updates the marks of the others.
- **Accept all and reject all belong to the session.** `AcceptAllAsync` and `RejectAllAsync` settle every document of
  the review, and each presenter shows the result.

## Mirroring documents to a language server

A language server tracks each document once, while a host can show one document in several views. The
coordinator's `AttachedDocumentChanged` event therefore reports documents, not views. Its
`AttachedDocumentChangedEventArgs` carry the `Snapshot` of the document and an `AttachedDocumentChangeKind`:

| Kind | Raised when |
| --- | --- |
| `Opened` | The first view of the document attaches. |
| `ContentChanged` | An operation changes the text or the file format of the document, such as a publication, a reload, a discard or a new encoding. |
| `Renamed` | A rename, a save-as or a directory rename gives the document another URI; `OldDocumentUri` names the old one, and the snapshot carries the current text, which can be new. |
| `Saved` | A commit, or a conflict resolution in favor of the editor text, writes the text of the document to its file; a commit of a document without unsaved changes writes nothing and raises none, and a save-as raises `Renamed` and no `Saved`. |
| `Closed` | The last view of the document detaches, or a delete or a stop closes it. |
| `Edited` | The user changes the text of a view that holds its edits back, as `IDocumentPublishingView.Edited` reports; the snapshot is the store's, which does not carry the edit yet. |

The coordinator raises each change on its dispatcher, in the order the operations made them, and
`AttachedDocuments` holds the newest snapshot of each document that has a view. When the dispatcher serializes its
actions, an operation raises its changes before it completes, unless it runs inside a handler; otherwise, the raise
that is running delivers them, possibly after the operation completed. A handler fault never changes the outcome
of an operation and never costs another handler a change: the coordinator posts the fault to the dispatcher, where
it is rethrown for the toolkit's unhandled-exception handler.

`DocumentSynchronizer` turns the changes into the calls of an `IDocumentSynchronizationTarget`, which every
language-server provider is:

```csharp
using var luaMirror = new DocumentSynchronizer(
    coordinator,
    luaServer,
    includes: documentUri => documentUri.LocalPath?.EndsWith(".lua", StringComparison.OrdinalIgnoreCase) == true);
```

- The target holds one copy of a document however many views show it, so closing one of two views keeps it open.
- A rename between two included URIs renames the document on the target, a rename to an excluded URI closes it, and
  a rename back to an included URI opens it.
- A commit that writes the file calls `SaveDocument` on the target after the update that carries the saved text, and
  a commit of a document without unsaved changes calls nothing. A host that writes a file another way than a commit
  calls `SaveDocument` itself.
- A save-as raises no `Saved`: the target receives a rename, so a server learns of the written file as a rename and
  gets no `textDocument/didSave`.
- The constructor opens the documents that already have a view, and `Dispose` closes every document the
  synchronizer opened, so a host that swaps servers disposes the old synchronizer before the old server.
- The target receives the text the store holds, so typed text that a view holds back reaches it when the view
  publishes; a language-feature request carries the editor text, and the provider synchronizes it first.
- The target also receives the store version of each text, and a language-server provider returns it as
  `TextDocumentEdit.Version` on a rename or code action edit that the server computed for that text. It states the same
  version with the semantic tokens the server computed for that text, and an editor that carries those
  tokens through its typing maps the store version to the version of its change tracker, as the
  [editor language features guide](EditorLanguageFeaturesGuide.md#semantic-tokens) describes.
- A text that a request synchronized before the store held it, such as typing a view holds back, has no store
  version until the view publishes the same text.
- An edit that the server asks the host to apply has no store version either, so the
  [applier](#language-server-edits) plans those against the text the document holds.
- Create and dispose the synchronizer on the dispatcher thread, because it handles the changes there.

A host that mirrors the documents to something else, such as a search index, subscribes first and then reads
`AttachedDocuments`, so a document that opens in between is not missed. A snapshot can repeat a change that the
event raises later, so the consumer keeps the newest version of each document:

```csharp
coordinator.AttachedDocumentChanged += (_, e) => index.Upsert(e.Snapshot);

foreach (DocumentSnapshot snapshot in coordinator.AttachedDocuments)
    index.Upsert(snapshot);
```

## Autosave and drafts

Two collaborators in the `Nickelony.CodeKit.Documents.Views.Autosave` and
`Nickelony.CodeKit.Documents.Views.Drafts` namespaces protect typing a host has not saved. They are independent:
autosave writes the files, and a draft keeps the text apart from the file, so a host that never autosaves still loses
nothing to a crash. Both arm on the edits of a view that holds its text back through its `Edited` event, which
[publishing held-back edits](#publishing-held-back-edits) describes.

`DocumentAutosaver` saves every document with a file and unsaved changes, as a user's save does: the views publish
first, then the document commits against the stamp it was read at.

```csharp
using var autosaver = new DocumentAutosaver(
    coordinator,
    dispatcher,
    new DocumentAutosaveOptions { SavesOnFocusLoss = true, IdleDelay = TimeSpan.FromSeconds(5) });

autosaver.Autosaved += (_, e) => statusBar.Show($"Saved {e.Result.Saved.Count} files");

window.Deactivated += (_, _) => autosaver.HandleFocusLost();

// Before a close:
DocumentAutosaveResult result = await autosaver.SaveAllAsync();
bool mayClose = result.NotSaved.Count == 0;
```

- **The file wins a conflict.** A document whose file changed since it was read is not written, by this save or by
  any later one, until the host resolves the conflict. It is listed in `NotSaved` with the untitled documents, the
  documents a view held back, and the documents whose write failed, and the autosaver never resolves a conflict or
  asks.
- **Saves run one at a time.** `SaveAllAsync` waits for a save in progress, so its result describes the documents as
  they stand when it returns.
- **`Autosaved` is raised on the dispatcher** after a save the autosaver started, and only when that save wrote or
  left a document.

`DocumentDraftSynchronizer` writes the text of each document with unsaved changes to a `DocumentDraftStore` once the
document has been quiet for `DocumentDraftSynchronizerOptions.WriteDelay`, and deletes the draft when the document is
saved or returns to its saved text. A close, and a rename of a document without unsaved changes, delete only a
draft that this synchronizer wrote in this run, so a draft that the restore refused lasts until the next edit of that
document, or until a rename of it while it holds unsaved changes.
`FlushAsync` writes the pending drafts now, for a host that wants them as new as the text when the window loses the
focus. `Dispose` stops the synchronizer and deletes nothing, so the drafts of a normal exit stay for the next start.
Keep one synchronizer for the life of the coordinator: it knows the drafts it wrote only while it lives, so a second
one leaves a draft of the first behind when the text returns to the saved text, and the next start restores it.

A draft that could not be written or deleted raises `DraftFailed` on a thread of the pool, with the failure code of the
store, so the host marshals it to its UI thread before it shows anything. A document that opens clean leaves the
draft it already has for the host to restore or delete, and so does the close of that document's view.

At the next start, the host lists the drafts and offers them back:

```csharp
var drafts = new DocumentDraftStore(Path.Combine(userDataFolder, "drafts"));
var restorer = new DocumentDraftRestorer(coordinator);

DocumentDraftReadResult found = await drafts.ReadAllAsync();

foreach (DocumentDraft draft in found.Drafts)
{
    if (draft.IsUntitled)
    {
        // An untitled document has no file to restore over: create one that holds draft.Content.
        continue;
    }

    DocumentDraftRestoreResult restored = await restorer.RestoreAsync(draft);
    // Restored: the document holds the draft as an unsaved change.
    // FileChanged: the file differs from the one the draft was typed over, so nothing changed.
}
```

- **A restore writes nothing.** The document comes back with unsaved changes and the user saves them or not.
- **A restore never hides a change on disk.** It compares the file stamp the draft recorded with the file as it is, and
  reports `FileChanged` when they differ, because saving the restored text would overwrite the other change without a
  word. A refused save does not move the stamp the draft records, so a draft typed after a refused save is refused too.
  The draft stays on disk, so the host can show it next to the file.
- **A restore never discards typing.** A document with unsaved changes reports `DocumentHasChanges`, and a document
  that already holds the text of the draft reports `AlreadySaved`, which is what a crash between a save and the delete
  of the draft leaves.
- **The restorer deletes no draft.** The synchronizer deletes it when the document is saved, and a host that gives a draft
  up deletes it through `DocumentDraftStore.DeleteAsync`.

The [document store guide](DocumentStoreGuide.md#drafts) describes the draft files.

## Tabs and editor groups

`EditorLayout` in the `Nickelony.CodeKit.Documents.Views.Layout` namespace holds which documents an editor area shows
and where: the **groups**, which are strips of tabs, the tabs of each group and how the groups are arranged. It makes
no view and touches no control, so a host draws its tab strips from the layout and keeps the view of a tab in
`EditorTab.Tag`:

```csharp
var layout = new EditorLayout(store.Options.DocumentIdentity);

layout.Changed += (_, _) => RedrawTabStrips(layout);
layout.TabClosed += (_, e) => ((MyDocumentView)e.Tab.Tag!).Dispose();

// The host makes and attaches the view first, so a failed open changes nothing.
var view = new MyDocumentView("main", editor, dispatcher);
await coordinator.OpenWithViewAsync(path, DocumentOpenOptions.Default, view);

EditorTab tab = layout.Open(DocumentUri.FromLocalPath(path), tag: view);
layout.Pin(tab);

// A split shows the same document in a second group, with a view of its own.
var beside = new MyDocumentView("main (2)", otherEditor, dispatcher);
await coordinator.AttachViewAsync(tab.DocumentUri, beside);
layout.Split(tab, EditorSplitKind.Right, tag: beside);
```

- **A group holds one tab of a document, and a document may have a tab in every group.** `Open` returns the tab a
  group already has and ignores the new tag, so a host calls `FindTab` first and makes a view only for a document
  the group does not show.
- **The pinned tabs stand first.** `Pin` and `Unpin` move a tab to the border between the pinned and the other tabs,
  `Open` and `Move` keep a tab on its side of that border, and the rules that close several tabs spare the pinned ones.
- **A preview tab holds a document that was looked at and not chosen.** `Open` with `isPreview` gives the group a
  preview tab and replaces the one it holds, in its place, so a group has at most one. `KeepOpen` makes a tab a
  tab that the next preview leaves alone, and so does pinning it and opening its document again without `isPreview`.
  The layout never sees an edit and closes the replaced tab without a question, so a host calls `KeepOpen` on the
  first edit of a preview tab.
- **Each group keeps its tabs in the order they were shown.** `EditorGroup.RecentTabs` lists the most recent first. A
  close gives the group to the tab shown most recently before the closed one, and `ActivateRecent` steps along the
  list: 1 shows the tab shown before the active one, which is what Ctrl+Tab does, and -1 shows the one shown least
  recently. `Activate` shows a tab and makes its group the active group, whereas `Select` shows it and leaves the
  active group and the order of use of the groups alone, as a view does for a pane that has no focus.
- **A split holds any number of groups.** `Split` puts a new group on one of the four sides of a group
  (`EditorSplitKind.Right`, `Down`, `Left` or `Up`). A group in a split of the same orientation gets the new group as a
  sibling and shares its room with it, so three columns are one `EditorSplit` of three `Children`, and a group in a split
  of the other orientation is replaced by a split of the two. `Sizes` holds the share of each child, which `SetSizes`
  keeps when a person drags a splitter, so a redraw and a restart show them. A group that loses its last tab leaves the
  layout and its share goes to the other children in proportion to theirs, and the only group of the main area stays,
  even when it is empty. The new group shows the document of the tab by default, and a host that opens something else
  beside it, such as a preview, names that document in `documentUri`.
- **A window of groups is an area.** `MainArea` is the one the host draws in its window, and each `EditorArea` of
  `FloatingAreas` is a window that holds a group or a split of groups, with its `Bounds` in the pixels of the virtual
  desktop and its `IsMaximized` flag. `Float` takes a tab, or a whole group, out of its area into a new floating area and
  keeps its pin, its preview state, its tag, and the identity of a group that floats whole. A floating area that loses
  its last group leaves the layout. `EditorArea.Root` is the arrangement of an area, `EditorArea.Groups` lists its
  groups and `EditorLayout.Groups` those of every area, and `ActiveGroup` may stand in a floating area. A host that
  draws the areas with a docking library takes an adapter from the [docking guide](DockingGuide.md), which keeps
  the library and the layout in step.
- **A tab or a group moves whole.** `MoveToNewGroup` moves a tab itself beside a group on any side, so no tab closes and
  nothing asks about unsaved text, and `MoveGroup` moves a group, with its tabs, its order of use and its id, beside
  another group, into another area, or, with a `null` kind, into the strip of its target by the rule of `Move`.
- **`Arrange` reshapes the groups and keeps every tab.** An `EditorArrangement` holds an `EditorAreaArrangement` for each
  area, made of `EditorArrangementNode`s that name a group by `EditorGroup.Id` or split nodes. A group it omits merges its
  tabs into the first group of the main area, which shows the tab the omitted group showed when that group was the
  active one, a group id the layout lacks is created empty, and a floating area is matched by its id, so it keeps its
  `Tag`. An arrangement that cannot be read throws `ArgumentException` and changes nothing.
- **One notification per operation.** `TabClosed` names each tab that left, and `IsLastTabOfDocument` tells the host
  that no group shows the document any more, so it can release the document. `Changed` follows once. A tab that
  moves to another group closes nothing, and a tab that moves into a group that already shows its document closes.
- **A rename follows.** `RenameDocument` gives the tabs of a document in every group its new URI, which the
  [identity changes](#identity-changes) of the coordinator report.
- **A host stores the layout as plain records.** `Capture` writes an `EditorLayoutState` with an `EditorGroupState` for
  each group and an `EditorTabState` for each tab, which the host serializes with its own context, and `Restore` rebuilds
  the layout from it:

```csharp
EditorLayoutState state = layout.Capture();           // save it as editor-layout.json

// at the next start, after the host made the views of the documents that remain
layout.Restore(
    state,
    (saved, groupId) => store.Exists(saved.Document)
        ? EditorTabRestoreDecision.Keep(MakeView(saved.Document))
        : EditorTabRestoreDecision.Drop);
```

  `Restore` keeps the ids of the groups and areas, drops a document that the restorer drops together with the groups and
  windows that held only it, and replaces the old layout without asking about unsaved text, so every old tab closes and
  `TabClosed` reports it. A state it cannot read throws `ArgumentException` and changes nothing. A host that makes a view
  lazily answers `Keep()` and calls `SetTag` later, which raises `Changed`, and a floating window that was saved on a
  screen that is gone is fitted with `WindowFitPlanner` (see the [windowing guide](WindowingGuide.md)) before it shows.

`EditorTabCloser` applies the close rules over the layout and the coordinator, and asks the host before the last
tab of an unsaved document goes:

```csharp
using var closer = new EditorTabCloser(layout, coordinator, ConfirmCloseAsync, dispatcher);

await closer.CloseOthersAsync(tab);        // the unpinned tabs of its group, but this one
await closer.CloseToTheRightAsync(tab);    // the unpinned tabs after it
await closer.CloseSavedAsync();            // the unpinned tabs whose documents have no unsaved changes
EditorTabCloseResult result = await closer.CloseAllAsync(group);
await closer.CloseAreaAsync(floatingArea);   // the tabs of a window, as one operation

// Saves or drops the changes of tab.DocumentUri, which only the host knows how to do, then answers.
async Task<EditorTabCloseDecision> ConfirmCloseAsync(EditorTab tab, CancellationToken cancellationToken) =>
    await SaveOrAskAsync(tab, cancellationToken) ? EditorTabCloseDecision.Close : EditorTabCloseDecision.Keep;
```

- **Only the last tab of an unsaved document asks.** A document is unsaved when its snapshot is dirty or a view
  holds pending edits. A tab whose document another tab still shows closes without a question.
- **`Keep` stops the close at that tab.** The tabs closed before it stay closed, the ones after it stay open, and the
  result is `Declined` with the `DeclinedTab`. The default answer is `Keep`, so an answer nothing set loses no text.
- **`CloseAsync` closes any tab, pinned or not.** The other rules spare the pinned tabs, and `CloseAllAsync` and
  `CloseAreaAsync` close them only with `includePinned`.
- **A set of tabs and a window close as one operation.** `CloseAsync` with a list of tabs and `CloseAreaAsync` ask once for
  each unsaved document, one at a time, and a `Keep` answer stops the rest, so a host that closes a window never keeps
  closing after a person kept a document.
- **A window that left the layout closes no tab.** `CloseAreaAsync` of an area that docked back, or that belongs to
  another layout, closes nothing, because the tabs of its group stand in another area now.
- **Operations run one after another.** The host is asked on the dispatcher thread, never twice at once, and a token
  that is canceled or a closer that is disposed ends the operation as `Canceled` with the tabs closed so far.

## Internals

The coordinator composes internal collaborators behind one lock, and none of them reads or invokes a view
member while it holds that lock. The coordinator validates its arguments and hands each operation that the
[blocking policy](#blocking-policy) names to the runner of that policy. The open and detach paths go to the
`ViewAttacher`, and the publication paths go to the `PublicationRunner`:

- **`ViewTracker`** holds the attached views by instance, view id and document and answers queries about them.
- **`ViewTracker` admits a registration** under the same critical section that checks for a stop, so no view
  registers after the stop drained the tracker.
- **`AttachedDocumentTracker`** holds the attached documents, counted by document key, and queues their
  changes. The `ViewTracker` calls it under the lock that changes the registrations, so the queue order is the
  operation order.
- **`AttachedDocumentChangeForwarder`** raises the queued changes through the dispatcher, one raise and one
  handler at a time, so a change that a handler causes is raised after that handler returns.
- **`ViewAttacher`** runs the registration check, the view's open and the registration in one dispatched
  action when the open completes inside the call, and in the action that resumes after it otherwise. It closes and
  detaches the views of a removed document.
- **`ViewAttacher` undoes a subscription that lost the race with a detach** through the registration's own handler,
  so it never strips the handler of a later attach.
- **`ViewSynchronizer`** probes, refreshes and acknowledges the views of a document through the dispatcher,
  records a failing view as unsynchronized and reports it as an issue.
- **`ViewDispatcher`** runs the coordinator's actions on the coordinator's dispatcher and starts a call to a view that
  carries another dispatcher on that dispatcher.
- **`ViewSection`** runs one dispatched step. It starts the view calls inside the action, continues in the same
  action for a task that completed and in a new dispatched action for one that has not, and orders the steps
  that depend on those calls.
- **`DeleteLeaseCoordinator`** runs a leased operation: it enters the delete leases and checks the views in one
  dispatched action when every entry completes inside the call, otherwise as soon as the last entry completed. It
  then runs the store operation, and releases the leases in the dispatched action that updates the views.
- **The set of entered leases is `IAsyncDisposable`**, so an exit path that left a lease held still releases it.
- **`DestroyOperationRunner`** runs the operations that destroy the document behind a view. It checks the views
  before the store changes anything and reports `Blocked` when a view would lose state, or, for a release, when
  any view is attached.
- **`RecoverOperationRunner`** runs the recovery operations. It blocks only on pending edits and conflicts, and
  its refresh retries a failed synchronization.
- **`FollowOperationRunner`** runs the operations that no view state blocks, so the views follow the store.
- **`PublicationRunner`** applies the edit that a view publishes without blocking the view, and runs the
  publication that a host asks for. It tracks the applies in flight, so that publication completes once the store
  applied what the views published, and it reports a view that cannot publish as `Blocked`.
- **`CoordinatorOperationRunner`** registers each operation with the `StopGate` of `Nickelony.Toolkit.AsyncCoordination.Teardown` under the same
  lock, so a stop waits for it, and raises the attached-document changes the operation queued before it completes.
  The gate memoizes the stop task and rejects a stop requested from inside an active operation.
- **`CoordinatorTeardown`** runs the stop: it begins it through `StopGate.TryStop`, waits for the active operations,
  closes the registered views and raises the close of their documents.
