# Concurrency, reload and change sets

This page owns the locks that serialize the operations of a document store, the reload of changed files, the
change-set applier, and the drafts of unsaved text. The [document store guide](DocumentStoreGuide.md) owns the
operations themselves.

## Store collaborators

The internal types of `DocumentStore` sit in the sub-folders of `Documents/Store`, which keep the
`Nickelony.CodeKit.Documents` namespace. `Operations/` holds the collaborators that carry out the store's
members, `Gating/` the admission, the lifetime and the teardown of the operations, `Tracking/` the tracked
documents and the reservations, and `Results/` the helpers that build and map the results. Each collaborator of
`Operations/` has one job:

- **`DocumentOpener`** loads a file as a tracked document and joins an open of the same path in flight.
- **`UntitledDocumentCreator`** tracks a document that has no file, under the lowest free `untitled` name.
- **`DocumentPersister`** saves a document's content and resolves an external conflict.
- **`DocumentReloader`** adopts the file's content into a document, or reports the conflict when the document
  has unsaved changes.
- **`DocumentRelocator`** renames a document and saves it to another path.
- **`DocumentDeleter`** deletes a document's file and stops tracking the document.
- **`FolderOperationRunner`** renames or deletes a folder with every tracked document under it.
- **`LogicalContentReplacer`** replaces or discards the logical content without touching the disk.
- **`DocumentCloser`** stops tracking a document that has no unsaved changes and that no operation holds.
- **`DocumentSnapshotReader`** answers the read-only questions about the tracked documents.
- **`StampedFileWorker`** does the file work of the operations, as [concurrency and
  locking](#concurrency-and-locking) explains.

`StoreTeardown` of `Gating/` runs the ordered shutdown behind `DisposeAsync`.

`AdmittedOperationRunner` is the skeleton that the collaborators of a file operation on one document share. It
admits the operation through the `OperationGate`, runs the operation's step, maps a cancellation or a fault
through the operation's own result when the operation supplies one, releases the operation's reservations, and
then completes the admission. The step runs under a token linked to the store lifetime, unless the operation
observes the caller's token alone. A request the gate refuses never reaches the step.

## Concurrency and locking

One lock, the state lock, guards the tracked documents, the reservations, and the active operations, and it
serializes document mutations and snapshots. The store passes the lock to the internal collaborators that hold
this state: `DocumentTracker` holds the tracked documents with the reservations, because whether a
path is free reads both, and `StopGate` of `Nickelony.Toolkit.AsyncCoordination.Teardown` holds the active operations and the disposal task.
They take no lock of their own. A debug build asserts that the caller holds the store's lock in the tracker,
and `StopGate` throws `InvalidOperationException` when it does not.

`OperationGate` admits an operation in the same critical section that checks for disposal, so disposal waits
for every operation it can observe and no later operation starts. A `DisposeAsync` call from inside such an
operation, a file-system callback of it for example, throws `InvalidOperationException`, because the disposal
would wait for that operation. An open that loads a path is admitted as an operation too, without a disk gate,
so the same holds for a call from inside its read.

`StampedFileWorker` does the reads of a reload and a conflict resolution, the stamped writes of a save and a
save-as, the stamp captures that follow a write or a move, and the descendant scan of a folder operation.
It holds no document state, so the store calls it outside the lock, and it captures the stamp of a write only
after the write returned.

Every operation classifies a failed read, write, move or delete by one rule, `DocumentOperationFailure.FromException`,
which a host can call too: `AccessDenied` for a permission problem, `InvalidEncoding` for content that does not
decode or encode, `EncodingUnavailable` for an encoding the process has not resolved, and the operation's own code
otherwise, which is `LoadFailed` for an open, `ReadFailed` for a reload, `WriteFailed` for a save, a save-as and a
draft, `MoveFailed` for a rename and `DeleteFailed` for a delete. The failure keeps the exception. The decode of the bytes is one step too,
`StampedFileWorker.DecodeContent`, which refuses a binary file with `BinaryFile` before any candidate sees the
bytes.

`StoreLifetime` owns the cancellation that every operation observes. `DisposeAsync` cancels it after it
releases the state lock, because a callback registered on a linked token can run inline on the canceling
thread, and disposes it once every captured reservation and operation has completed. The disposal cancels
before it disposes even when nothing is in flight, because a disposed lifetime drops its registrations without
invoking them. A folder operation that is not yet admitted is not waited for, so it links with
`CreateLinkedCancellationOrNull` and reports `Canceled` when the disposal already completed.

Each document has a disk gate, a `SemaphoreSlim` with one permit. Save, rename, save-as, delete, reload, and
conflict resolution hold the gate of their document, and a folder operation holds the gate of every tracked
descendant. The gate is taken without waiting, under the state lock.

A reload of a document with unsaved changes holds the gate from the stamp capture to the comparison, which
runs under the lock. It reports `Canceled` when the disposal began meanwhile. `Replace` takes no gate, so only
a delete in flight makes it report `OperationInProgress`. An edit can still land while a reload captures its
stamp, and the reload then reports `StaleVersion`.

Reservations are claims under the same lock. A delete is keyed by document, and the others by normalized path:

- **The first open of a path** loads it, and a later open waits for that load and re-evaluates.
- **A destination** is held by the rename, save-as, or folder rename that targets it, until that operation
  completes.
- **A folder rename or delete** holds its source subtree, and a rename holds its destination subtree too,
  until it completes.
- **A delete** holds its document, or for a folder delete each tracked descendant, until it completes. A
  replacement and every gated operation on the document report `OperationInProgress`, and an open for the path
  waits.

Only an open and a folder operation wait for a claim. A gated file operation returns `OperationInProgress` at
once, and that stays the default. A host that meets the refusal in the ordinary course, such as a save that races a
file watcher's reload, waits a bounded time with `DocumentOperationRetry.WhileInProgressAsync`, which repeats the call
while the host's predicate names the refusal and returns the last result when the attempts run out:

```csharp
DocumentSaveResult saved = await DocumentOperationRetry.WhileInProgressAsync(
    token => store.SaveAsync(request, token),
    result => result.Outcome == DocumentSaveOutcome.OperationInProgress,
    attempts: 20,
    delay: TimeSpan.FromMilliseconds(50),
    cancellationToken);
```

A check that the host made before the call can be untrue after the wait, because a reload can have brought newer text:

- **A call that loses text keeps the version it was made for.** A save, a replacement or a delete passes the identity
  and the stamp of the moment that it was asked for, in each attempt, and the store refuses it when they are out of
  date. A host that reads the latest version for the next attempt agrees to lose a text that nobody saw. The delete of
  a folder names its documents in `ExpectedDocuments` for the same reason.
- **Another save of the same version is no newer text.** It gives the file a new stamp, so a save that waited for it
  passes the stamp that the store tracks by then, as long as the identity is still the one of the request.
- **What the store does not know is checked in each attempt**, such as whether a file is empty. The files of a folder
  that no document tracks are checked in `CheckPreconditionAsync` of its delete, right before they go.
- **A call that loses no text reads the latest version**: a rename takes the newer text along, and a close without
  `DiscardUnsavedChanges` refuses unsaved text itself.

An action of several operations waits this way itself: a workspace edit, its undo and its redo, and the file
operations of a tree through `DocumentWritableFileTreeFileSystem`.

A rename or save-as into a path that a claim covers returns `DestinationBusy` at once, or
`DestinationTracked` when another tracked document holds the path, and neither touches the disk. The [document
store guide](DocumentStoreGuide.md#folder-operations) gives the subtree rules.

Releases run under the state lock, and completions resume waiters asynchronously. A file rename or save-as
completes its destination reservation before it releases its gate. A folder operation completes its
destination reservations, then releases its gates in reverse acquisition order, then removes its folder
reservation. A release that throws does not skip the ones after it. A delete completes its reservation before
it releases its gate.

## Reload coordination

`FileReloadCoordinator` reloads the tracked documents whose files changed, one file at a time. `QueueFiles` is
safe on any thread, and `ProcessQueuedFilesAsync` starts a pass on the caller's thread or joins the running one. A
pass drains every path queued before it ends, including a path queued again while it was being reloaded, so a
host needs no loop of its own. A path the store does not track when its turn comes is dropped.

The coordinator asks `DecideConflictAsync` only when `ResolveConflictAsync` is also supplied, so a conflict that nothing resolves is not
prompted. The coordinator passes the decision to the resolver unread, which is why `TDecision` is a type parameter
and why what a default or `null` decision means is the resolver's convention. A hook must not await the pass it
runs in, because that pass waits for the hook.

A reload result other than `Reloaded`, `Unchanged`, `FileMissing`, or `Canceled` is reported through
`ReportReloadFailureAsync` with the original result, unless a conflict resolution succeeds, which
`DocumentConflictResolutionResult.Succeeded` reports for `ResolvedWithDisk` and `ResolvedWithLogical`. A
resolver that is not supplied, one that returns `null` and one that returns any other outcome therefore leave
the conflict to the report. A `Canceled` result stops the pass and leaves the canceled and following entries
pending; a callback exception leaves the failing entry and its followers pending.

A conflict is a reload that reports `ExternalFileConflict`: the document has unsaved changes and its file changed.
`ResolveExternalConflictAsync` settles it with the stamp that the reload observed, so a file that changed again
reports `ExternalFileConflict` instead of being overwritten or adopted:

```csharp
using Nickelony.CodeKit.Documents;

async Task<DocumentConflictResolutionResult?> ReloadAndResolveAsync(
    IDocumentStore store,
    DocumentSnapshot snapshot,
    DocumentConflictResolutionMode mode,
    CancellationToken cancellationToken)
{
    DocumentReloadResult reload = await store.ReloadAsync(
        new DocumentReloadRequest(snapshot.Identity),
        cancellationToken);

    if (reload.Outcome != DocumentReloadOutcome.ExternalFileConflict)
        return null;

    return await store.ResolveExternalConflictAsync(
        new DocumentConflictResolutionRequest(reload.Snapshot!.Identity, reload.ObservedOnDiskStamp!.Value, mode),
        cancellationToken);
}
```

- `ResolveWithDisk` ends in `ResolvedWithDisk`: the document adopts the text of the file and drops its
  unsaved changes.
- `ResolveWithLogical` ends in `ResolvedWithLogical`: the text of the document is written over the file.
- `Unknown`, the default of the enum, is no choice: the call throws `ArgumentOutOfRangeException` and the document keeps
  its unsaved text, as it does for any undefined value.

A hook runs on the thread that started the pass until the pass has to wait for a hook that has not completed,
and the hooks after that run on the thread that completes it, usually a thread-pool thread, so a hook that
touches the UI marshals itself.

A host with a view coordinator takes its hooks from `DocumentViewReloadHooksFactory` of
`Nickelony.CodeKit.Documents.Views`: they have the views publish their held-back edits, reload through the
coordinator, resolve a conflict with the host's answer, and start the host's decision callback and the report
callbacks on the dispatcher thread. A host passes the report callbacks (a failed reload, a reload that changed
the text, a resolution and a faulted pass) as one optional `DocumentViewReloadReportHooks`, whose properties
are all optional, and receives each reload that changed the text, with the snapshots before and after, to
review the outside write in the
[document views history guide](DocumentViewsHistoryGuide.md#an-outside-write-to-an-open-document).

A reload that the views blocked reaches no store, so the hooks report it as `BlockedByViews` with the current
snapshot, and a token canceled during the publication is reported as `Canceled`. A resolution counts as resolved
once the store applied it, even when a view stayed unsynchronized: the coordinator keeps that view marked, and it
blocks the operations that would lose its state until a later refresh succeeds.

A host that watches files with `Nickelony.Toolkit.FileWatching` queues the created and the changed files of
each `FileChangeBatch` (see the [file watching guide](FileWatchingGuide.md#reloading-changed-files)). The
example below is host code, where `dispatcher` is the dispatcher that the view coordinator was constructed
with:

```csharp
var reloads = new FileReloadCoordinator<DocumentConflictResolutionMode?>(
    store,
    DocumentViewReloadHooksFactory.Create(
        coordinator,
        dispatcher,
        (conflict, token) => AskUserAsync(conflict, token),
        new DocumentViewReloadReportHooks
        {
            ReportPassFaultAsync = (exception, token) => ShowStatusAsync($"Reload failed: {exception.Message}", token),
        }));

reloads.QueueFiles(changedPaths);
_ = reloads.StartOrJoinObservedPassAsync(lifetime);
```

`StartOrJoinObservedPassAsync` starts a pass, or joins the running one, without waiting for it, and observes a pass
that it started: a hook that throws faults the pass, and the exception reaches
`FileReloadHooks.ReportPassFaultAsync` (the factory sets it from the `ReportPassFaultAsync` of its
`DocumentViewReloadReportHooks`) instead of an unobserved task. A canceled pass is no fault. The files that the pass
had not reloaded stay queued, and the task it returns never faults, so a host that shuts down awaits it. A
coordinator whose hooks set no `ReportPassFaultAsync` drops the fault, so a host that wants to see it sets the hook,
as the example does. The hook is not serialized: a report can run while a later pass reports its own. A host that
awaits `ProcessQueuedFilesAsync` itself receives the exception from that call. The overload of
`StartOrJoinObservedPassAsync` that takes a `FileChangeBatch` queues its created and changed files and starts or
joins the pass in one call, as `SampleFileReloader` does.

A host that needs to see how a conflict ended sets `ReportResolutionAsync` of its
`DocumentViewReloadReportHooks`, which receives each answer of the resolver that is not `null`, whatever its
outcome, so it does not wrap the resolver.

[`SampleFileReloader`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Documents/SampleFileReloader.cs)
runs the passes for a file watcher, with the hooks that
[`SampleDocuments`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Documents/SampleDocuments.cs)
builds with the `ReportReloadedAsync` and `ReportResolutionAsync` of a `DocumentViewReloadReportHooks` to move
the saved text of the change markers.

## The document change-set applier

`DocumentReplacementApplier` applies whole-content replacements to existing tracked documents through a
replacement delegate, and it awaits each replacement before it attempts the next target. It is narrower than
the Language Server Protocol's `WorkspaceEdit`: it does not create, rename, or delete resources or compute
edits from scratch. The [document views edits guide](DocumentViewsEditsGuide.md#language-server-edits)
describes the applier that carries out the file operations of an edit.

```csharp
var applier = new DocumentReplacementApplier(
    store,
    (request, _) => Task.FromResult(DocumentReplacementAttemptResult.Reached(store.Replace(request))));
DocumentReplacementResult result = await applier.ApplyAsync(targets);
```

A delegate that refuses before it reaches the document returns `DocumentReplacementAttemptResult.Refused` with
a failure whose code its own package owns, and the target is not applied with that failure. A host whose
documents have views applies a language-server edit through the `Nickelony.CodeKit.Documents.Views` package
instead, as the [document views edits guide](DocumentViewsEditsGuide.md#language-server-edits) shows. Its
applier replaces through the view coordinator, so the views follow each replacement.

A prepared target names its document once, through the store's `Identity`, so a result reports each document
by the URI the store gave it. The target carries the content and format before and after the transformation. A
target whose content and format both match is a no-op that never reaches the store. A confirmed change records
both formats.

### Version chaining and rejection

The store advances the document version on each accepted replacement, so every later request for the same
document uses the version confirmed by the earlier result instead of its own stale preflight version. A
replacement that confirms a mutation without returning a snapshot falls back to the version the request was
built with. A rejection carries a current-state snapshot of its own and must not be adopted.

Unless `DocumentReplacementApplierOptions.ContinueOnFailure` is `true`, the applier stops at the first target
that is not applied, which is one the store rejects, the delegate refuses, or reports with an unknown outcome.
It then marks every remaining target `NotApplied`, no-op targets included.

With `ContinueOnFailure`, the applier continues past that target, but later targets for the same
document are not attempted, because they were prepared against a state the applier has not confirmed. A
no-op target of that document is still applied, because it never reaches the store.

A store outcome that proves the replacement did not touch the document, because it returns before any
mutation, is reported as not applied. Any other unrecognized outcome leaves mutation undetermined, so it is
reported as `StateUnknown`. So is a delegate that throws or faults. A target failure carries a code from
`DocumentReplacementFailureCodes`, and the codes of the document store stay in
`DocumentOperationFailureCodes`.

`TargetResults` holds one `DocumentReplacementTargetResult` per target, in application order, and its
`Outcome` is a `DocumentReplacementTargetOutcome`: `Applied` (a confirmed no-op too), `NotApplied` or
`StateUnknown`. `Changes` is the list of `DocumentReplacementChange` records of the confirmed before-and-after
changes, each with both formats, and a replacement that the store reports as `Unchanged` adds none. The result is
not atomic and offers no rollback. A host that persists or undoes the changes does so from `Changes`.

### Cancellation and validation

The applier passes its token to each replacement and checks it before each target, so a cancellation between
two targets ends the application with a canceled or partial result. A delegate that reports that token as
canceled, with an `OperationCanceledException` of that token or a `DocumentMutationOutcome.Canceled` result,
did not reach the document. The target is not applied, and the application ends the same way. An
`OperationCanceledException` of another token propagates to the caller rather than becoming a per-target
outcome, so the caller can stop the session.

`ApplyAsync` throws `ArgumentException` before any application when a target is null, carries no document URI,
or asks for a byte-order mark that its encoding does not support. Without that check, a null entry would
otherwise surface as a `NullReferenceException` while the per-target results are built.

Use the `DocumentReplacementResult` factories so the outcome, failure, and change-set members cannot
contradict each other. Changed and unknown document URIs are de-duplicated with the identity policy of the
`DocumentStoreOptions` supplied to the factories, preserving first-occurrence order. The default follows the
operating system; supply the options that the store uses, so the comparison cannot drift. The applier takes the
reader of the documents instead, so it reads the policy from the store itself.

## Drafts

`DocumentDraftStore` keeps the unsaved text of documents in a folder the host names, one file per document, so
a crash loses at most the typing since the last write of its draft. The host places the folder in the user's data, with a
folder for each workspace, because the store lists every draft in the folder. The store creates the folder when it writes
the first draft.

- **A write is atomic.** The draft is staged beside its name and published by a replace, through
  `Nickelony.Toolkit.AtomicFiles`, so a crash leaves the previous draft or the complete new one.
- **A draft names the file it was typed over.** `DocumentDraft.BaseStamp` is the stamp of the file at the time, so a
  restore can tell that the file changed since. An untitled document keeps its untitled URI and the missing stamp.
- **A draft is named for the document's identity.** The file name hashes the key that the identity policy of the
  documents the store serves gives the URI (`DocumentIdentityPolicy.GetIdentityKey`), so every spelling that the
  policy treats as one document shares one file. A case-only rename on a case-insensitive volume therefore replaces
  and deletes the one draft, and `ReadAllAsync` returns the URI as the document had it.
  An earlier version named the file for a hash of the URI text as given. `ReadAllAsync` still returns such a draft,
  and a write or a delete of that URI removes it too, so a draft survives the upgrade and then moves to its new name;
  when both names hold a draft of one document, the read returns only the one under the new name. The store also
  remembers the earlier-named drafts that its last `ReadAllAsync` found, by the identity key of their document, and a
  write or a delete removes those of every other spelling of the document too, best-effort: a file that cannot be
  removed stays until the next write or delete. So a host that restores such a draft under another spelling and writes
  it, or deletes the draft after a save, leaves no stale draft to come back at the next start. The memory belongs to
  one store instance, so a host reads the drafts through the store that its synchronizer writes to.
- **A file that does not parse stays.** `ReadAllAsync` lists the drafts oldest first and the paths it could not read,
  and deletes none of them.
- **A folder that cannot be listed reports a failure.** An absent folder, and one that vanishes during the read,
  holds no draft. A permission failure or another I/O error of the listing sets `DocumentDraftReadResult.Failure`
  (`AccessDenied` or `ReadFailed`) and leaves the drafts read before it in `Drafts`, as a write and a delete report
  theirs.

`DocumentDraftSynchronizer`, `DocumentDraftRestorer` and `DocumentAutosaver` of
`Nickelony.CodeKit.Documents.Views` keep the drafts current, offer them back and save the files. The [document
views history guide](DocumentViewsHistoryGuide.md#autosave-and-drafts) describes them.
