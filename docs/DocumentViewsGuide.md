# Document views guide

`Nickelony.CodeKit.Documents.Views` keeps the views of a host in step with its document store. A **view** is an open
editor pane that shows one document, whether a text editor or a read-only preview, and it owns only the buffer it
renders. The **document store** (`IDocumentStore`) holds the text of the open documents and owns their identity,
version and on-disk stamp; it is headless, and the [document store guide](DocumentStoreGuide.md) describes it. The
store owns the text, so a view shows a copy of it and publishes its edits back.

The `Nickelony.CodeKit.Documents.Views` namespace holds the view contract (`IDocumentView`), and the
`Nickelony.CodeKit.Documents.Views.Coordination` namespace holds the coordinator (`DocumentViewCoordinator`)
that synchronizes attached views with the tracked documents of `Nickelony.CodeKit.Documents`. A view author
imports the first namespace, and a host that runs the coordinator imports both. `WorkspaceEditApplier` sits in
`Nickelony.CodeKit.Documents.Views.Editing`, `DocumentHistoryTracker` in
`Nickelony.CodeKit.Documents.Views.History` and `DocumentSynchronizer` in
`Nickelony.CodeKit.Documents.Views.Synchronization`.

The package is UI-framework-neutral. It references `Nickelony.CodeKit.Documents`,
`Nickelony.CodeKit.LanguageFeatures` and `Nickelony.CodeKit.Text`, and the `Nickelony.Toolkit` packages
`Nickelony.Toolkit.LocalPaths`, `Nickelony.Toolkit.AsyncCoordination`, `Nickelony.Toolkit.Localization`,
`Nickelony.Toolkit.TextDiff`, `Nickelony.Toolkit.TextFiles` and `Nickelony.Toolkit.Undo`. It does not
reference `Nickelony.CodeKit.Editor`. A view reaches an editor through host code, such as a class derived from
`DocumentTextViewBase`. The package is optional: a host that needs only a document store (a headless server, a
tool, a service) adopts `Nickelony.CodeKit.Documents` without it.

Three parts have their own pages:

- [View lifecycle and concurrency](DocumentViewsLifecycleGuide.md) owns the held-back edits, the concurrent operations, the views that complete later or run on their own dispatcher, reuse and closure, reading and closing documents, and the coordinator internals.
- [Language-server edits and mirroring](DocumentViewsEditsGuide.md) owns the edits that a language server asks a view to apply, and the mirroring of documents to a language server.
- [Undo, review and autosave](DocumentViewsHistoryGuide.md) owns the undo and redo of a document, the review of a change, and autosave with drafts.

The tabs and editor groups that show the views are the separate package `Nickelony.Toolkit.EditorGroups`,
which names no document store, and the [editor tabs and groups guide](EditorGroupsGuide.md) owns them.

The packages `Nickelony.CodeKit.Documents.Views.Wpf` and `Nickelony.CodeKit.Documents.Views.Avalonia` ship
`EditorDocumentView`, the editor view over a `TextEditor` of their engine, and it derives from the base that
[an editor view](#an-editor-view) describes.

A host passes the coordinator the document store and the dispatcher of the thread that owns its views:

```csharp
IUiDispatcher dispatcher = UiDispatcher.FromCurrent(); // from Nickelony.Toolkit.AsyncCoordination.Wpf or .Avalonia

await using var coordinator = new DocumentViewCoordinator(store, dispatcher);
```

## Concepts

- **A view** implements `IDocumentView`. It reports its relationship to the document through `DocumentKey`,
  `HasPendingEdits`, and `HasConflict`.
- **A registration** is the coordinator's record of one view attached to one tracked document, identified by
  the view's `ViewId`. The coordinator matches views to documents with the store's own identity policy
  (`IDocumentReader.Options`), so both agree on which URIs name the same document.
- **Attaching** happens through `OpenWithViewAsync` and `CreateUntitledWithViewAsync`, which open the document
  when the store does not track it yet and attach the view to it.
- **The open operations** close the document they loaded or created when the view does not end up attached,
  unless a view shows it or a caller without a view opened it meanwhile.
- **`AttachViewAsync`** attaches a further view to a document the store already tracks, named by its
  `DocumentUri`, which is how a second view of an untitled document attaches.
- **`DetachView`** removes the view from the coordinator, which is its registration and its event subscription, and it
  does not close the view. The owner tears a view down with `DetachView` and `CloseAsync`, in either order, and then
  disposes it; the coordinator does both itself for a view of a document that a delete removes.
- **A draft** is the unsaved logical content of a document, which the store keeps beside the saved
  baseline.
- **Draft ownership** belongs to the document store: `DocumentSnapshot` reports the content with the dirty
  flag and the version pair, and a view publishes its edits by raising `ApplyRequested`. The coordinator never
  treats a view as the source of truth for content.
- **The publication point** is the view, where edits originate, not where the draft lives. The view chooses
  when to publish, and the coordinator applies the edit to the store, so the store stays free of
  editor-frequency traffic.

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
  the view shows no document.
- **`RefreshAsync`, `AcknowledgeIdentityAsync`, and `AcknowledgeApplyAsync`** adopt the snapshot of their
  argument, of `change.Snapshot`, and of `result.Snapshot` (`null` when the document was not found), then return
  `Refreshed`, `Updated`, and `Applied`. A view that holds a newer snapshot than the one `RefreshAsync` brings
  keeps it and still returns `Refreshed`.
- **`CloseAsync`** must be idempotent and safe for a view that never attached, because a delete closes a view its
  owner may already have closed and a rejected attach closes the view. It releases the document the view shows
  and does not remove the view from the coordinator; the owner calls `DetachView` as well.
- **Every call** returns a task. A view that applies a snapshot inside the call returns a completed task, as
  above. A view whose editor applies it later returns a task that completes then, and [View lifecycle and
  concurrency](DocumentViewsLifecycleGuide.md#views-that-complete-later) says what the coordinator keeps
  closed meanwhile.
- **Every call** takes a token. A view that waits on anything outside the call, such as a remote editor,
  passes the token on and ends the call with an `OperationCanceledException` for that token when it is canceled; a view
  that finishes inside the call ignores it. The outcome enums of the calls have no canceled member: the coordinator reports a
  call that ended with an `OperationCanceledException` while the token of the call is canceled as an issue of kind `Failed`
  whose failure has the code `Canceled`, which is no fault of the view. A lease acquisition canceled that way ends the
  delete, the folder delete or the folder rename with its own `Canceled` outcome, and an attach ends with the `Canceled`
  outcome of its result. A view that throws anything else, or an `OperationCanceledException` while its token is not
  canceled, has failed. [View lifecycle and concurrency](DocumentViewsLifecycleGuide.md#views-that-complete-later) says
  when the coordinator cancels the token.

### An editor view

A host that shows documents in AvalonEdit or AvaloniaEdit takes `EditorDocumentView` from the package of its engine instead of
writing this class, and a host with another editor control writes it as follows.

An editor view derives from `DocumentTextViewBase`, which implements the view, delete-lease and publishing
contracts. It keeps the synchronized snapshot, the pending edits, the delete leases and the dirty state, and
it follows a rename. The host reads, replaces and locks the editor text, and reports each change of it:

```csharp
public sealed class EditorView : DocumentTextViewBase
{
    private readonly TextEditor _editor;

    public EditorView(string viewId, TextEditor editor, IUiDispatcher dispatcher)
        : base(viewId, dispatcher, publishDebounceDelay: TimeSpan.FromMilliseconds(300))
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

    // ReplaceText replaces only the changed runs of lines, each trimmed to the characters that differ, so the caret, the selection and the scroll stay.
    protected override void ReplaceText(string text) => _editor.GetCodeEditor().ReplaceText(text);
}
```

The publish debounce delay decides when typed text reaches the store:

| `publishDebounceDelay` | The view publishes |
| --- | --- |
| `null` | Only when `PublishPendingEditsAsync` asks. |
| `TimeSpan.Zero` | On each change of the text. |
| A positive delay | Once the text stayed unchanged for the delay, through a `DispatcherDebouncer` on the dispatcher. |

A view takes the delay and the conflict policy as one `DocumentTextViewOptions` too: `new EditorDocumentView(id, editor,
options)` and the protected constructor of `DocumentTextViewBase` that takes the options beside the delay-only one. The
default options publish only when asked and leave a conflict to the host.

- **Another writer's change merges into the pending edits.** The view merges by line hunks, or reports a
  conflict, as [merging another writer's change](#merging-another-writers-change) describes.
- **A publication carries the line terminator style of its text.** The view detects the style of the text it
  publishes, so converting the terminators of the editor needs no call to the store, and undoing the conversion
  publishes the style of the restored text.
- **A text without a line terminator carries the style of the file text the view last saw.** That keeps a
  one-line or an empty file clean when a terminator is typed and then undone. The encoding and the byte-order
  mark are always the document's.
- **A workspace edit, an undo and a review write the style of their text too.** A document that holds the text of its
  file again is therefore clean, whoever wrote the text.
- **One publication is in flight at a time.** A publication asked for before the store acknowledged the last one
  follows that acknowledgment against the new base, and an acknowledgment counts only when it carries the
  identity and, once applied, the text of the publication.
- **An apply that throws ends its publication without an acknowledgment.** The text stays pending, and the
  next change or save publishes it again.
- **The delete leases nest.** The first acquisition saves `IsReadOnly` and sets it, and the release that reaches
  zero restores it.
- **A release with none held reports `Released`.** A release counts down even when the restore throws, and the
  next release that reaches zero or a `CloseAsync` retries the restore.
- **A `ReplaceText` or `IsReadOnly` that throws fails the call.** The call reports the failed or unavailable
  outcome, with a code of `DocumentViewOperationFailureCodes` and the exception attached, and the view keeps
  the state it had. A `ReadText` that throws propagates to the caller.
- **A closed or disposed view answers with a failed outcome.** It answers the coordinator's refresh,
  acknowledgments and lease acquisitions that way, and it leaves the editor alone. A closed view still releases a
  lease it acquired before the close, so the editor does not stay read-only.
- **`DirtyChanged` and `DocumentRenamed` let a tab follow the unsaved state and the path.** The view raises
  `DirtyChanged` on its dispatcher thread, so a handler that updates a tab needs no marshaling. The view raises
  `DocumentRenamed` inside the coordinator's acknowledgment, so a handler posts the attach or detach it
  starts.

#### Merging another writer's change

A view that holds pending edits moves onto text that another writer changed in two cases: the store rejects its
publication as stale, or a rename, a save-as or a folder rename hands it a snapshot whose text changed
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
- When hunks overlap with different lines, `HasConflict` turns `true` and `ConflictChanged` is raised, unless the
  conflict policy of the view settles the conflict. The typed text stays pending and unpublished, and the operations
  that destroy the document block on the view, with an issue that carries no `Failure`.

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

A host that answers every conflict the same way sets the `ConflictPolicy` of the `DocumentTextViewOptions` of the view
instead of handling `ConflictChanged`. `DocumentTextViewConflictPolicy.Raise` is the default and the behavior above.
`KeepViewText` and `TakeStoreText` settle each conflicting region at once with that side, as the two methods do, and keep
every other hunk of both sides, so the merge shows its text and publishes like a merge without a conflict, and the view
never reports a conflict:

```csharp
var view = new EditorDocumentView(
    id,
    editor,
    new DocumentTextViewOptions
    {
        PublishDebounceDelay = TimeSpan.FromMilliseconds(300),
        ConflictPolicy = DocumentTextViewConflictPolicy.KeepViewText,
    });
```

A merged change is a step of the editor's own undo history, as an adopted refresh is. Each document keeps one
history, so undoing the other writer's change in one view publishes that undo to the store and to every other view.

## Result shape

Every operation result except the open result and the publication result derives from
`DocumentViewCoordinatorResult<TStoreResult>`, which composes the document-store outcome (`StoreResult`) with
the view-synchronization outcome (`ViewSynchronization`). `StoreResult` is `null` exactly when attached views
blocked the operation before the store was reached, and then `ViewSynchronization` is `Blocked`; a result
rejects any other combination when it is created. These sealed results cover the operations:

- **`DocumentViewCoordinatorDocumentResult<TStoreResult>`** is the result of a host replacement, close, save,
  reload, conflict resolution and delete, which views can block. A blocked result carries the current snapshot as
  `BlockedSnapshot`.
- **`DocumentViewCoordinatorFolderResult<TStoreResult>`** is the result of a folder rename and a folder
  delete. A blocked result carries the source snapshots as `BlockedSnapshots`.
- **`DocumentViewCoordinatorUnblockedResult<TStoreResult>`** is the result of a discard, a rename and a save-as,
  which views never block, so its `StoreResult` is never `null`.

`StoreResult` is the single source for the document outcome, the failure and the snapshot, so a host logs a failure
and refreshes a snapshot from one shape. Construct these results through their `FromStore` factory, or through
`Blocked` for the operations that can block; both keep the store and view outcomes consistent.

A host that branches on the `Code` of a failure matches it against the codes of the slice that produced it. The failures
of the coordinator and its views, the file operations of a language-server edit and the undo of one carry the
`DocumentViewOperationFailureCodes`, and a failure of the store passes through the coordinator with the
`DocumentOperationFailureCodes` it had. The set of codes is open, so a host keeps a default branch.

The open result (`DocumentViewCoordinatorOpenResult`) has no `ViewSynchronization`, and its `Outcome`, a
`DocumentViewCoordinatorOpenOutcome`, uses the coordinator vocabulary, which can differ from the store outcome. Its
`StoreResult` is `null` when view validation answered before the store was reached. `Succeeded` is true for `Opened`
and `AlreadyOpen`, the two outcomes that leave the document open; `Snapshot` can still be `null` for an `AlreadyOpen`
of a registered view whose document the store does not track, so a host that reads it checks it as well.

The publication result (`DocumentViewCoordinatorPublicationResult`) carries the `ViewSynchronization` and the
`Snapshot` that the final check read, and it has no store result.

`ViewSynchronization` holds one of these `DocumentViewSynchronizationOutcome` values:

| Outcome | Reported when |
| --- | --- |
| `Synchronized` | No attached view needed synchronization, or every view operation succeeded. |
| `Blocked` | An attached view prevented the operation before the store was reached. |
| `Unsynchronized` | The document operation completed, but an attached view stayed unsynchronized. |
| `Canceled` | Only `PublishPendingEditsAsync` reports it, when the caller canceled its token before the final check. Every other operation reports a cancellation through the outcome of its store result. |
| `Unknown` | Never reported; it is the zero value. |

`DocumentViewSynchronizationResult` has no public constructor. `Synchronized`, `Canceled`, `Blocked(issues)`
and `Unsynchronized(issues)` create it.

Its `Issues` holds one `DocumentViewSynchronizationIssue` per view. The list is de-duplicated by view id with
an ordinal comparison and sorted ordinally, so the reported order does not depend on registration or
enumeration order.

When a view is reported more than once, the entry whose `Kind` takes precedence is kept, in the order a
conflict, pending edits, a failure and the attached state. Among entries of one kind, the entry that carries a
`Failure` is kept.

An issue's `Kind`, a `DocumentViewSynchronizationIssueKind` that the constructor rejects as `Unknown` or as an
undefined value, says why the view blocked the operation or stayed unsynchronized, so a host tells a view that
holds state from one that failed without probing the view:

| `Kind` | The view |
| --- | --- |
| `Failed` | Failed a call or an earlier synchronization, or threw while the coordinator probed its state. |
| `PendingEdits` | Holds edits it has not published, and reports no conflict. |
| `Conflict` | Reports a conflict, whether or not it also holds pending edits. |
| `Attached` | Is attached to a document that a close would stop tracking, as [View lifecycle and concurrency](DocumentViewsLifecycleGuide.md#closing-documents) describes. |

An issue's `Failure` is populated when the view reported one. That covers a refresh, acknowledgment, apply,
publication, identity update, delete-lease, close or state-probe failure that the view returned or threw, and
a call that its dispatcher refused. It is `null` when the view blocked the operation through its state, which
`Kind` names and the host can inspect on the view itself. A conflict and pending edits take precedence over a
recorded failure in `Kind`.

## Dispatcher

The coordinator owns no thread or message loop. Every action that touches the coordinator's state or a view
member runs through `IUiDispatcher.InvokeAsync` of the dispatcher supplied to the constructor, except the
members of a view that carries a dispatcher of its own, as [View lifecycle and
concurrency](DocumentViewsLifecycleGuide.md#views-on-their-own-dispatcher) describes:

- The dispatcher must run the action before its returned task completes and let the action's exceptions propagate;
  the task may complete asynchronously, because the coordinator awaits it instead of blocking.
- The action has to run in the execution context of the caller, as the adapters for WPF and Avalonia run it.
  Without it, an undo history takes an edit for typing and records it twice.
- The coordinator consumes the results the action captured right after the task completes.
- A view call whose task has not completed when the action returns is awaited without blocking, and the step
  continues in a new dispatched action, so a view is touched only on the dispatcher thread whatever thread
  completes the task.
- A UI host passes the dispatcher of its message loop; a headless host passes a dispatcher that runs the action on
  the calling thread.
- Actions may arrive from arbitrary threads, from concurrent operations, and re-entrantly from inside a
  dispatched action, such as a view that raises `ApplyRequested`. A dispatcher whose views are not thread-safe
  or reentrancy-safe must serialize or queue the actions itself.
- The coordinator promises no order between concurrent operations. One coordinator coordinates one store, and
  a second coordinator over the same store tracks only its own views.
- The subscription itself is never dispatched. The add runs on the thread that resumes the attach after its
  dispatched action completes, which is not necessarily the caller's thread or the dispatch thread, because
  the store open between them is asynchronous.
- A direct `DetachView` removes the handler on the calling thread, and coordinator-initiated removals
  during a stop or delete teardown run on the dispatch thread. Event accessors must be usable from any thread.
- The event-driven apply runs its store mutation on the raising thread; the acknowledgment that follows is
  dispatched.
- A view member that throws is isolated (reported through the operation result or recorded as unsynchronized
  state). A fault raised by the dispatcher itself fails the operation, except during the best-effort lease
  release on exit, which records the affected views as unsynchronized.
- Host-initiated mutations use `ReplaceAsync`; a view that publishes its own edits raises `ApplyRequested` on its own
  thread and learns the outcome through `AcknowledgeApplyAsync`, and its publication is never blocked.

> [!WARNING]
> On the message-loop thread of a UI dispatcher, await the coordinator's tasks. Never block on one with
> `GetAwaiter().GetResult()`, because a view action then waits for the thread the caller holds, and the call
> deadlocks.

Members that return a task validate their own arguments before any work is dispatched. A `null` request or
view throws from the call itself instead of faulting the returned task. A request is otherwise forwarded
unchanged, so the store's argument errors (a missing document URI, an unencodable replacement format, an
undefined conflict-resolution choice) surface as failures of the returned task.

`ReplaceAsync` and `DiscardAsync` take a cancellation token like the other operations. A token canceled before
the store is reached ends the operation with `DocumentMutationOutcome.Canceled`.

## Blocking policy

Operations that destroy the document behind a view consult attached view state first:

- A host replacement (`ReplaceAsync`) reports `Blocked` while a view has pending edits or a conflict, or its state
  probe throws, because the replacement would overwrite that text. A prior synchronization failure does not block,
  and the replacement refreshes the view.
- The check, the store replacement, and the refresh of a host replacement run in one dispatched action, so
  when the dispatcher runs the views' own thread, typing cannot land between the check and the replacement.
- Once the store changed the document, a host replacement returns its result even when the dispatcher faults
  afterwards. It reports the views it could not refresh as `Unsynchronized`.
- Delete and delete-folder report `Blocked` while a view has pending edits, a conflict, or an unsynchronized
  failure.
- A close reports `Blocked` while any view is attached to the document instance, whatever the view's state,
  because the view shows the document that the store would stop tracking.
- The check of a delete runs in the dispatched action that acquires the delete leases, after they are acquired,
  so typing cannot land between the check and the leases. A blocked delete releases the leases again.
- That action reads the views again, so a view that detached since the delete started is neither leased nor
  checked.
- The recovery operations (save, reload, and conflict resolution) block on pending edits, conflicts, and a state
  probe that throws. They deliberately ignore a prior synchronization failure, so they can be retried, and their
  post-operation refresh retries the failed synchronization.
- Operations that only change the document identity or path (rename, save-as, and folder rename) never block
  on view state. They cannot lose view edits, and the identity change is acknowledged afterwards. A view
  update failure is reported as `Unsynchronized`.
- A folder rename still reports `Blocked` when a view rejects its delete lease (see
  [delete leases](#delete-leases)).

The post-operation report covers view state, not only failures. A view that has pending edits or a conflict
when the report is composed, including one that acquired them while the operation ran, is reported as
unsynchronized.

## Unsynchronized state

A view whose refresh or acknowledgment failed is retained as unsynchronized, with the failure detail for
reporting, until a successful refresh or identity acknowledgment clears that state. The
[blocking policy](#blocking-policy) states which operations block on it.

## Delete leases

Delete operations (file and folder) and folder moves ask attached views that implement
`IDocumentDeleteLeaseView` to acquire a delete lease. A lease is a view-defined barrier, for example
suspending live updates while the move runs. A view without the capability is skipped, because it cannot hold
state that one of those operations would lose.

When a view rejects the lease, the operation is reported as `Blocked` before the store is reached; acquired
leases are always released, including when the operation throws, and a lease whose release started is not
released again.

A lease-release failure is reported as an unsynchronized issue on the result, and it is also recorded as
unsynchronized view state unless the operation closes the view anyway.

The lease is two-phase: the views acquire it, the store operation runs, and the views release it, because a
barrier must hold while the operation runs, which a check made before the operation cannot do. VS Code's
file-operation participants (`workspace.onWillDeleteFiles`, mirrored by the LSP's `workspace/willDeleteFiles`)
contribute edits but cannot block a delete, so they do not replace a view-defined barrier.

## Identity changes

Rename, save-as, and folder rename ask attached views to acknowledge the new identity through
`AcknowledgeIdentityAsync`; a view that cannot accept the change is reported as `Unsynchronized` on the result and
is retained as [unsynchronized](#unsynchronized-state).

A view that attached while a folder move was in flight is acknowledged as well, matched to its moved
document by its document key.

The coordinator raises `PathMoved` right after the file or the folder moved, for every rename through it, whether or not
a document of the file is open. `PathMovedEventArgs` tells the old and the new path, so a host moves what it keeps under
a path, such as a bookmark. The event comes on the thread that ended the move, before the views and `AttachedDocumentChanged` learn of it.
A save-as moves no file and raises none. A host that moves a file without the coordinator reports it with `ReportMove`.

The save-as of an untitled document is such a change: the view keeps its `DocumentKey` and receives the
snapshot of the `file` document, and a `DocumentTextViewBase` raises `DocumentRenamed`. A save, a reload, a
conflict resolution or a delete of an untitled document reports the `NotOnDisk` outcome of its store result,
whatever its views hold, and it leaves the views alone. A host that offers a save for such a document
publishes the held-back edits first, as [View lifecycle and
concurrency](DocumentViewsLifecycleGuide.md#publishing-held-back-edits) describes, and then saves as. The
[document store guide](DocumentStoreGuide.md#untitled-documents) describes untitled documents.
