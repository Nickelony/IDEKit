# Document store guide

`Nickelony.CodeKit.Documents` is a headless **document store**: it holds the text of the open documents and owns
each document's identity (a `DocumentKey` and a normalized path), its `Version`, and the `FileStamp` of its file on
disk, together with the file operations behind them. It references no UI framework and contains no view or editor
types, so a service or a tool can use it alone. `Nickelony.CodeKit.Documents.Views` adds the **views**, the open
editor panes that show these documents, as the [document views guide](DocumentViewsGuide.md) describes.

A VS Code workspace is the folders a host opens, which is a different thing. The store tracks documents by path and
holds no folder set, and this guide uses the word only for the language-server terms, such as `WorkspaceEdit`.

This guide covers the [layers](#layers) of the package, the [concurrency model](#concurrency-and-locking),
the path and stamp identity rules, the custom file-system seam, the reload coordinator, and the
document change-set applier.

## Layers

The namespaces depend on each other in one direction, from the root outward, as the
[namespace rule](ArchitectureGuide.md#namespaces) requires:

- `Nickelony.CodeKit.Documents.Failures` holds the failure record, the failure codes, and the encoding
  exception that every other namespace shares, and it references none of them.
- `Nickelony.CodeKit.Documents.FileSystem` holds file access, the text codec, and the file-format and stamp
  types, and it builds on `Failures`.
- `Nickelony.CodeKit.Documents` holds the document store and its options, which build on `FileSystem` and
  `Failures`.
- `Nickelony.CodeKit.Documents.Reloading` and `Nickelony.CodeKit.Documents.Replacement` build on `Documents`, and
  neither references the other.

The file list of a quick open is the separate `Nickelony.Toolkit.QuickPick.Files` package, which references
nothing of this one, so a host that only stores documents takes no quick-pick or file-watching package. The
[quick pick guide](QuickPickGuide.md#files) owns it.

## Concepts

- **Document store.** `DocumentStore`, the one owner of the logical content of the open documents and their
  persistence state; it is the single point that decides whether a change is written, reloaded, or reported as a
  conflict.
- **View.** An open editor pane that shows one document. A view lives in `Nickelony.CodeKit.Documents.Views`,
  and the store neither knows nor references it.
- **Document URI.** The `DocumentUri` that identifies a document: the `file` URI of its normalized full path, or the
  `untitled` URI of a document that has no file yet; the `DocumentIdentityPolicy` of the options decides which
  spellings are one document.
- **Stamp (`FileStamp`).** The captured disk state - existence, length, last-write time, and a SHA-256
  content hash - that requests use as a precondition and results report as an observation.
- **Directory stamp.** `FileStamp.Directory` marks a path that exists as a directory rather than a file, so
  a missing-source rename, a save-as destination, and a write onto an occupied path reject a directory
  instead of treating it as absent.
- **Disk gate.** The per-document semaphore that serializes the operations touching one document's file,
  including the stamp capture of a reload of a document with unsaved changes.
- **Reservation.** The store-internal claim on a path or subtree, held by an open, a destination, or a
  directory operation. How each claim blocks a caller is covered in
  [concurrency and locking](#concurrency-and-locking).
- **Snapshot.** A snapshot captures the logical content as an immutable string and builds line metadata on
  first line-oriented access, so creating one neither builds the line index nor scans the content, because the
  dirty comparison runs only when a mutating member changes the content or format.
- **Persisted version.** `PersistedVersion` trails `Version` when a logical edit advanced the document after
  an earlier version was persisted, or when a rename or save-as advanced `Version` for the identity change
  while `PersistedVersion` stayed on the version whose content was persisted.

## Operation model

### Optimistic concurrency

Requests carry a `DocumentRequestIdentity` (document key, document URI, and expected version).
The disk-mutating operations (`commit`, `rename`, `save-as`, `delete`) additionally carry the expected
`FileStamp`. A conflict-resolution request carries the stamp it observed, a reload validates the tracked
stamp, and a directory rename or delete validates each tracked descendant's stamp internally.

A stale expectation produces a result outcome such as `StaleDocument` or `ExternalFileConflict` instead
of mutating a different state; a `null` document URI is an argument error.

The request's document URI is validated after the disposal check, so a disposed store reports
`ObjectDisposedException` before an argument error. Path-taking members treat a null, blank, or
unnormalizable path as invalid input reported through the result rather than thrown, and a lookup by a URI
that no document of the store has reports that the document is not tracked.

### Document identity

A document is identified by the `file` URI of its normalized full path, or by an `untitled` URI until a save-as
gives it a file, and the shared `Nickelony.Toolkit.LocalPaths.DocumentIdentityPolicy` decides which spellings are
one document: the [local paths guide](LocalPathsGuide.md#document-identity) owns the rules. The default follows the
operating system (case-insensitive on Windows and macOS, ordinal elsewhere, as
`LocalPathComparisonPolicy.ForCurrentPlatform`).

Only fully qualified paths are accepted; a relative path is invalid input because resolving it against
the process current directory would bind document identity to ambient process state.

The platform value is an operating-system assumption, not a probe of the volume. On a case-sensitive macOS
volume, set `FileDefault` of the policy to `LocalPathComparisonPolicy.CaseSensitive`, or declare the volume in
`Volumes`; on a case-insensitive Linux volume, set it to `LocalPathComparisonPolicy.CaseInsensitive`. Pass that
one `DocumentStoreOptions` value to the store, and the comparison cannot drift between the components that share it:

```csharp
var options = new DocumentStoreOptions
{
    DocumentIdentity = new DocumentIdentityPolicy { FileDefault = LocalPathComparisonPolicy.CaseSensitive },
};

await using var store = new DocumentStore(new LocalDocumentFileSystem(), options);
```

- **The store hands its policy to the file system.** Each move carries the `DocumentIdentity` of the options, so the
  file system holds no copy of it.
- **A consumer of the store reads `store.Options`.** A reload coordinator, a view coordinator and the other consumers
  take the policy from the store they are given.
- **A component with no store takes the policy as a required argument.** A diagnostics controller, a
  `Subscribe` extension, a workspace symbol mode and the editor commands each take the `DocumentIdentityPolicy`
  of the host, with no default, so a host that declares a volume cannot miss one of them.
- **The quick-pick file list takes the `FileDefault` of the policy**, because it lists files and has no documents.

Every decision about a path reads the volume that holds it: whether two spellings are one document, which tracked
documents lie under a directory, and whether a move that only changes case is a rename. A directory that holds a
nested volume with another rule contains the documents of that volume, each read by the rule of its own volume.

- **A case-only rename on a case-sensitive volume is a rename.** The document keeps its `DocumentKey` and takes a
  new identity, so the old spelling is free to open again.
- **A case-only rename on a case-insensitive volume keeps the identity.** Either spelling finds the document, and
  the document takes the new spelling as its display name.
- **A directory rename that gathers two documents into one identity is refused.** A case-sensitive volume can hold
  two documents that differ only by case, and the case-insensitive volume that receives them would name them as one.
  The store then reports `DocumentDirectoryRenameOutcome.DestinationInUse` and moves nothing.

### Document scope

A document is a file or an [untitled document](#untitled-documents). A missing path opens as a new empty document that
can be saved there by default; set `CreateIfMissing` to `false` in the open options to report
`DocumentOpenOutcome.NotFound` instead.

A commit or a save-as into a directory that does not exist fails with the write failure, because the store never
creates directories. A host provisions the destination first with `IDocumentFileSystem.CreateDirectoryAsync`, which
creates the missing directories above the path. Its `FileDirectoryCreationResult` carries a
`FileDirectoryCreationOutcome` of `Created`, or `AlreadyExists` when nothing changed. A file system that is not the
local disk implements it over its own storage.

Saving as onto the document's own file saves in place and reports `SavedAs` instead of a destination
collision. A save-as that meets several failures reports the first of these: a source whose stamp differs
from the request's (`ExternalFileConflict`), a second path that already exists (`DestinationExists`), and content
that the target encoding cannot hold (`WriteFailed` with the `InvalidEncoding` failure code).

Renaming a document whose expected source stamp is missing retargets the document identity
without a file-system move, so a not-yet-saved document can be renamed and later saved at the new path.
A directory rename does the same when the source directory does not exist on disk and tracked documents lie below
it: it retargets them without a move and reports `DestinationExists` when anything exists at the destination.

A rename with `ReplaceExisting` sets the file at the destination aside under a short hidden sibling name
(`.<8 hex>.replaced`, so a destination whose name takes the whole length of a path component can be replaced), once the
source file proved current, moves the document's file onto the freed path, and deletes the aside copy only after the
move succeeded, so a document follows its file onto a path that an overwrite replaces. A failed move puts the
replaced file back, so the destination survives it. When the put-back fails too, or the move answers
`MoveStateUnknown`, the rename reports `MoveStateUnknown` and its failure names the path that still holds the
replaced file; a file system that throws is handled the same way.

The delete of the aside copy goes through the file system's `DeleteAsync`, so a recoverable deletion policy applies to
it. A delete that the file system refuses clears the read-only attribute of the copy, and of everything below it for a
folder, and runs once more. A delete that still fails does not fail the rename, because the move took the path:
the result reports `Renamed` and its `LeftoverPath` names the copy, so a host can tell the user to remove it.
A destination that another tracked document shows reports `DestinationInUse`, a destination directory reports
`DestinationExists`, and a rename of an unsaved document never replaces anything.

A directory rename accepts `ReplaceExisting` too, with the same set-aside order, put-back and `LeftoverPath` for the
destination directory and everything below it. It requires the source to be an existing directory before it touches
the destination, and reports `MoveFailed` otherwise. A destination that is an ancestor of the source or a directory inside it reports
`DestinationExists`, and a rename that only changes the case of the directory replaces nothing.

A change of a document's identity is a rename in this package and in the language-server provider, whose
`RenameDocument` receives it.

The package has no read-only document model, and documents are always text: a file whose bytes
do not decode in any candidate encoding fails to open or reload with the `InvalidEncoding` failure code, and a binary
file fails with the `BinaryFile` failure code. A file is binary when one of its first 8,000 bytes is zero, unless a
UTF-16 or UTF-32 byte-order mark starts it or a candidate encoding is UTF-16, because UTF-16 text holds zero bytes by
design (`TextFileCodec.LooksBinary`). A host that shows such a file opens it with a viewer of its own.
`Discard` keeps the document tracked, so the host stops tracking it with [`Release`](#release).

Opening an already tracked path returns `AlreadyOpen` without reading again. When a delete of that document
is in flight, the call waits and then re-evaluates: a failed delete reports `AlreadyOpen`, and a completed
delete makes the call a fresh open.

The path is normalized for the document URI, including trailing directory separators, while the supplied path is
retained as `DisplayName`.

### Untitled documents

`CreateUntitled` tracks a document that has no file yet, as the "new file" command of an editor does:

```csharp
DocumentSnapshot created = store.CreateUntitled("print('hello')").Snapshot!;   // untitled:Untitled-1

var saved = await store.SaveAsAsync(new(created.Identity, created.OnDiskStamp, path), cancellationToken);
```

The document starts clean, with its text as the persisted baseline and the new-file format of the open options.
It takes the lowest name among `untitled:Untitled-1`, `untitled:Untitled-2` and so on that no tracked document
holds, so a document that was saved to a file or released frees its number, and the next untitled document takes
it. Its `DisplayName` is that name, and its stamp is `FileStamp.Missing`.

State that a host keys by an `untitled` URI, such as navigation history or a late diagnostics answer, therefore
outlives its document unless the host drops it when the document leaves the store. The `DocumentKey` tells two
documents of one URI apart.

- **A save-as gives the document its file.** The write is atomic, the document URI changes from the untitled
  URI to the `file` URI, and the `DocumentKey` stays, so the editors and bookmarks that hold the document keep
  it. The request carries the missing stamp of the snapshot, the destination must not exist, and a destination
  that another tracked document holds reports `DestinationInUse`. The views and the language-server provider
  see a rename, as the [provider internals](ProviderInternals.md#untitled-save-as-a-close-followed-by-an-open)
  describe.
- **An operation that needs the file reports `NotOnDisk`.** A commit, a reload, a conflict resolution, a delete
  and a rename report the `NotOnDisk` outcome of their own enum after the identity checks, and they touch no
  file. A host that shows a save command for the document routes it to a save-as.
- **Everything else works as for a file document.** A replacement and a discard track the dirty state, a
  release refuses a dirty document with `UnsavedChanges`, and a release of a clean one frees the name.
- **A directory operation and a file change never reach it.** The directory queries and operations hold only
  documents that have a file, and the reload coordinator reloads paths, which name files.

### Directory operations

A directory rename or recursive delete reserves its source subtree (including the directory path itself)
while it runs, and a rename reserves its destination subtree too, because the move brings files there.

An open for a path in either subtree waits for the operation and then reads the post-operation state (the
vacated path after a rename, the moved file at the destination). A file rename, save-as, or directory rename into
either subtree reports a busy destination. The operation awaits the in-flight loads and writes inside the source
subtree before the physical move or delete. A load or write already in flight below the destination makes a
rename report `DestinationBusy` instead, because the move would bring files there while it lands.

The operation validates every tracked descendant against the stamp the store currently tracks; a
descendant whose file changed stops the operation with `ExternalFileConflict`.

`DirectoryOperationRunner` runs a rename and a delete in one order: it publishes the directory reservation,
waits for the loads and writes already in flight, checks the destination (a rename only), takes every
descendant's disk gate without waiting, validates the stamps, and then moves or deletes the tree. A gate that
is held stops the operation with `OperationInProgress` before anything changes.

### Result shape

Every persist-lifecycle result shares one shape: an identity describing what the caller asked for, the
resulting tracked state (null when the document was not found), the stamp the operation closed on when one
was observed, and a failure present only when the operation failed.

A host can therefore write one routine that logs the failure, refreshes its snapshot, and re-baselines its
stamp, and use the concrete result type only where the operation-specific outcome enum matters. The
outcome enums stay per-operation deliberately: each names its own success and rejection states, and a merged
enum would mix one operation's successes with another's. A shared result core would fit only some of the
operations while lengthening every signature.

Directory results differ by design: they report a `Snapshots` list and the directory path instead of one
identity, and logical mutations report neither a stamp nor a failure because they never touch disk.

### Open, replace, commit, and discard

A host opens a document, replaces its logical content, and commits the change in three calls. Each later call
passes the identity from the previous result, so a call against a stale document is rejected with an outcome
instead of changing the document; see [optimistic concurrency](#optimistic-concurrency).

```csharp
await using var store = new DocumentStore(new LocalDocumentFileSystem());

var open = await store.OpenAsync(path, DocumentOpenOptions.Default, cancellationToken);
DocumentSnapshot opened = open.Snapshot!;

DocumentSnapshot edited = store.Replace(new(opened.Identity, newText, opened.FileFormat)).Snapshot!;

var committed = await store.CommitAsync(new(edited.Identity, edited.OnDiskStamp), cancellationToken);
```

The example reads `Snapshot` with `!` for brevity. Check `Outcome` before you use a snapshot, because a
failed open has none.

1. `OpenAsync` returns the tracked snapshot. A missing path opens as a new empty document, and nothing
   reaches disk until the commit.
2. `Replace` installs the new content and format and advances `Version`. It never writes to disk, so the
   snapshot keeps the `OnDiskStamp` that the open observed.
3. `CommitAsync` takes the `OnDiskStamp` that the host last observed as its precondition. A write checks that
   stamp against the file before it replaces the file, and a `Committed` result installs the captured content
   as the persisted baseline.

| Call and outcome | Meaning |
| --- | --- |
| `OpenAsync`: `Opened` | The file was loaded, or the path was missing and a new empty document was created. |
| `OpenAsync`: `AlreadyOpen` | The path is tracked, and its snapshot is returned without a reload. |
| `OpenAsync`: `InvalidPath` | The path is null, blank, relative, or cannot be normalized. |
| `OpenAsync`: `NotFound` | The path is missing, and `CreateIfMissing` is `false`. |
| `OpenAsync`: `IsDirectory` | The path is a directory, which cannot be tracked as a document. |
| `OpenAsync`: `LoadFailed` | The load failed; `Failure` says why, for example `InvalidEncoding` or `BinaryFile`. |
| `OpenAsync`: `Canceled` | The token was canceled, or the store was disposed while the open was in flight. |
| `Replace`: `Changed` | The content or format differs, and `Version` advances by one. |
| `Replace`: `NoChange` | The content and format already match, and `Version` stays the same. |
| `Replace`: `StaleDocument` | The version differs from the request; `Snapshot` is current. |
| `Replace`: `StaleDocumentInstance` | The key differs from the tracked instance; `Snapshot` is current. |
| `Replace`: `DocumentNotFound` | No document is tracked at the request's URI. |
| `Replace`: `OperationInProgress` | A delete of the document is active. |
| `CommitAsync`: `Committed` | The captured content was written, or a clean document committed as a no-op. |
| `CommitAsync`: `ExternalFileConflict` | The file differs from the expected stamp; nothing was written. |
| `CommitAsync`: `WriteFailed` | The write failed, for example because another process kept the file locked through every [retry](#sharing-and-lock-violations); `Failure` says why. |
| `CommitAsync`: `ReplacementStateUnknown` | The write may have completed, but its final state is unknown. |
| `CommitAsync`: `Canceled` | The commit was canceled, so the file was not written. |
| `CommitAsync`: `StaleDocument` | The version differs from the request; nothing was written. |
| `CommitAsync`: `StaleDocumentInstance` | The key differs from the tracked instance; nothing was written. |
| `CommitAsync`: `DocumentNotFound` | No document is tracked at the request's URI. |
| `CommitAsync`: `OperationInProgress` | A delete or another disk operation holds the document. |

Each outcome enum starts with `Unknown = 0`, so a result built without an outcome never reads as a success. No
operation returns it.

A commit that reports `ExternalFileConflict` or `WriteFailed` leaves the tracked stamp as it was, because nothing was
written, so the stamp stays that of the file the text was read from. A second commit built from the returned snapshot, a
reload of the dirty document and the base of a draft therefore still see another program's change, and
`ObservedOnDiskStamp` carries the stamp that differed for `ResolveExternalConflictAsync`. A commit that reports
`ReplacementStateUnknown` installs the observed stamp instead, because the write may have happened, and the next
explicit save recovers from it.

`Discard` reports the same mutation outcomes as `Replace`, and it never writes to disk:

| Call and outcome | Meaning |
| --- | --- |
| `Discard`: `Changed` | The unsaved content and format were restored from the persisted baseline, and `Version` advances by one. |
| `Discard`: `NoChange` | The document has no unsaved changes, and `Version` stays the same. |
| `Discard`: `OperationInProgress` | A delete or another disk operation holds the document. |

The stale-version, stale-instance, and not-found outcomes read as they do for `Replace`.

### Release

`Release` stops tracking a document and drops its text from memory, so a host that opens many documents, such as
one that applies language-server edits, does not keep them all until the store is disposed. It writes nothing:

```csharp
DocumentReleaseResult released = store.Release(new DocumentReleaseRequest(snapshot.Identity));
```

| Call and outcome | Meaning |
| --- | --- |
| `Release`: `Released` | The store stopped tracking the document, and `Snapshot` is its state before the removal. |
| `Release`: `UnsavedChanges` | The document has unsaved changes and stays tracked, so the host commits or discards first. |
| `Release`: `OperationInProgress` | A commit, reload, rename, save-as, delete, or directory operation holds the document. |

The stale-version, stale-instance, and not-found outcomes read as they do for `Replace`. A release runs under the
state lock and takes no disk gate, and it reports `OperationInProgress` while any operation holds the document's gate,
so it never removes a document from under an operation. A replacement that ran first has made the document dirty or
advanced its version, and the release reports `UnsavedChanges` or `StaleDocument` accordingly.

After a release, a request that carries the released identity reports `DocumentNotFound`, and `OpenAsync` of the
path reads the file again as a new document with a new `DocumentKey`. The reload coordinator drops a file change
for the path, because the store tracks nothing at that path.

The store does not know the views of a document. A host with a view coordinator releases through
[`ReleaseAsync`](DocumentViewsGuide.md#releasing-documents), which refuses a document that has a view, and finds the
documents to release with `GetSnapshots` of the reader, which lists every tracked document.

### Cancellation and disposal

Cancellation is observed before a file-system mutation starts, so a `Canceled` result means the file was not
written, moved, or deleted. A token canceled after a completed replacement reports `ReplacementStateUnknown`
rather than `Canceled`, because a completed write must not be reported as canceled.

Store operations are safe to call concurrently; the store does not capture the caller's context, so its
continuations may resume on the thread pool.

An operation that has already started when the store is disposed reports its `Canceled` outcome. That
includes a reload of a document with unsaved changes. Only a call made after disposal throws
`ObjectDisposedException`.

A reload of a document with unsaved changes holds the document's disk gate while it captures the file's stamp,
so it reports `OperationInProgress` while a commit, rename, save-as, or delete of the same document is in
flight, and it makes those report `OperationInProgress` while it runs. The stamp it compares is therefore never
one of a file that another operation of the store is replacing.

### Read-side slice

`IDocumentReader` exposes the read-only surface, so a consumer that only inspects document state can
depend on a smaller contract than the full store. The store composes the reader with its logical-mutation and
disk-persistence members; they stay together because they share the store's version, disk gate, and
conflict state. The reader lists every tracked document with `GetSnapshots`, the documents under one directory with
`GetSnapshotsUnderDirectory`, and one document with `TryGetSnapshot`, which takes the `DocumentUri` of the document. The store is the public facade: it checks its arguments and disposal and hands each member to an
internal collaborator, described under [Store collaborators](#store-collaborators).

### Deletion policy

The store's delete members follow the policy on [`IDocumentFileSystem.DeleteAsync`](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/Documents/Nickelony.CodeKit.Documents/FileSystem/IDocumentFileSystem.cs).
A host that needs recoverable deletion (a trash folder or the Windows Shell recycle bin) supplies a
`DocumentFileSystemDecorator` instead. A file delete on a directory reports `DeleteFailed` with the
`IsDirectory` failure code, and a directory delete on a file reports `DeleteFailed` with `NotDirectory`.

## Store collaborators

The internal types of `DocumentStore` sit in the sub-folders of `Documents/Store`, which keep the
`Nickelony.CodeKit.Documents` namespace. `Operations/` holds the collaborators that carry out the store's
members, `Gating/` the admission, the lifetime and the teardown of the operations, `Tracking/` the tracked
documents and the reservations, and `Results/` the helpers that build and map the results. Each collaborator of
`Operations/` has one job:

- **`DocumentOpener`** loads a file as a tracked document and joins an open of the same path in flight.
- **`DocumentPersister`** commits a document's content and resolves an external conflict.
- **`DocumentReloader`** adopts the file's content into a document, or reports the conflict when the document
  has unsaved changes.
- **`DocumentRelocator`** renames a document and saves it to another path.
- **`DocumentDeleter`** deletes a document's file and stops tracking the document.
- **`DirectoryOperationRunner`** renames or deletes a directory with every tracked document under it.
- **`LogicalContentReplacer`** replaces or discards the logical content without touching the disk.
- **`DocumentReleaser`** stops tracking a document that has no unsaved changes and that no operation holds.
- **`DocumentSnapshotReader`** answers the read-only questions about the tracked documents.

`StoreTeardown` of `Gating/` runs the ordered shutdown behind `DisposeAsync`.

`AdmittedOperationRunner` is the skeleton that the collaborators of a file operation on one document share. It
admits the operation through the `OperationGate`, runs the operation's step under a token linked to the store
lifetime, maps a cancellation or a fault through the operation's own result, releases the operation's
reservations, and then completes the admission. A request the gate refuses never reaches the step.

## Concurrency and locking

One lock, the state lock, guards the tracked documents, the reservations, and the active operations, and it
serializes document mutations and snapshots. The store passes the lock to the internal collaborators that hold
this state: `DocumentTracker` holds the tracked documents with the reservations, because whether a
path is free reads both, and `StopGate` of `Nickelony.Toolkit.AsyncCoordination.Teardown` holds the active operations and the disposal task.
They take no lock of their own. A debug build asserts that the caller holds the store's lock in the tracker,
and `StopGate` throws `InvalidOperationException` when it does not.

`OperationGate` admits an operation in the same critical section that checks for disposal, so disposal
waits for every operation it can observe and no later operation starts. A `DisposeAsync` call from inside such
an operation, a file-system callback of it for example, throws `InvalidOperationException`, because the
disposal would wait for that operation. An open that loads a path is admitted as an operation too, so the same
holds for a call from inside its read.

`StampedFileWorker` does the reads of a reload and a conflict resolution, the stamped writes of a commit and a
save-as, the stamp captures that follow a write or a move, and the descendant scan of a directory operation.
It holds no document state, so the store calls it outside the lock, and it captures the stamp of a write only
after the write returned.

An open and the reload reads classify a failed read by one rule, `DocumentOperationFailureCodes.ClassifyReadFailure`:
`AccessDenied` for a permission problem, `InvalidEncoding` for content that does not decode, and the
operation's own code otherwise, which is `LoadFailed` for an open and `ReadFailed` for a reload. The decode of
the bytes is one step too, `StampedFileWorker.DecodeContent`, which refuses a binary file with `BinaryFile` before any
candidate sees the bytes.

`StoreLifetime` owns the cancellation that every operation observes. `DisposeAsync` cancels it after it
releases the state lock, because a callback registered on a linked token can run inline on the canceling thread,
and disposes it once every captured reservation and operation has completed. The disposal cancels before it
disposes also when nothing is in flight, so a reload in flight sees its token canceled. A directory operation
that is not yet admitted is not waited for, so it links with `CreateLinkedCancellationOrNull` and reports
`Canceled` when the disposal already completed.

Each document has a disk gate, a `SemaphoreSlim` with one permit. Commit, rename, save-as, delete, reload, and
conflict resolution hold the gate of their document, and a directory operation holds the gate of every tracked
descendant. The gate is taken without waiting, under the state lock.

A reload of a document with unsaved changes holds it from the stamp capture to the comparison, which runs under the lock, and it reports `Canceled` when the
disposal began meanwhile. `Replace` takes no gate, so only a delete in flight makes it report
`OperationInProgress`, and an edit can still land while a reload captures its stamp: the reload then reports
`StaleDocument`.

Reservations are claims under the same lock. A delete is keyed by document and the others by normalized path:

- **Open.** The first open of a path loads it; a later open waits for that load and re-evaluates.
- **Destination.** A rename, save-as, or directory rename holds its target paths until it completes.
- **Directory.** A directory rename or delete holds its source subtree, and a rename its destination subtree, until it
  completes.
- **Delete.** A file delete holds its document and a directory delete each tracked descendant, until it
  completes. A replacement and every gated operation on the document report `OperationInProgress`, and an open
  for the path waits.

Only an open and a directory operation wait for a claim. A gated file operation returns `OperationInProgress`
at once. A rename or save-as into a path that a claim covers returns `DestinationBusy` at once, or
`DestinationInUse` when another tracked document holds the path, and neither touches the disk.
[Directory operations](#directory-operations) gives the subtree rules.

Releases run under the state lock, and completions resume waiters asynchronously. A file rename or save-as
completes its destination reservation before it releases its gate. A directory operation completes its
destination reservations, releases its gates in reverse acquisition order, and removes its directory
reservation last, and a release that throws does not skip the ones after it. A delete completes its reservation
before it releases its gate.

## Custom file systems

`DocumentStore` is the one implementation of `IDocumentStore`. A host that needs other storage
implements `IDocumentFileSystem`, which the store calls for every disk operation.

`LocalDocumentFileSystem` is the `IDocumentFileSystem` for local disk paths; the store decodes and encodes the
bytes with the stateless `TextFileCodec`.

Hosts override individual members with `DocumentFileSystemDecorator`, which forwards every member to an
inner implementation. `LocalDocumentFileSystem` is the intended inner implementation; a decorator that
changes the forwarding guarantees changes them for the document store too.

Implementations need not run asynchronous work: synchronous I/O in a completed task is fine, and callers must
not assume off-thread completion. An implementation should await with `ConfigureAwait(false)`, because a host
can block its thread on a store call (for example a synchronous open) and a continuation that captured that
thread's context would deadlock.

### The atomic write

`WriteFileAsync` owns the atomic write: it stages the bytes in a temporary file beside the destination,
re-validates against `expectedStamp`, publishes the temporary file, and removes it on every path. It is one
member on purpose. Splitting those steps across members would move their ordering guarantees onto each caller.
The default staging name is `.{guid}.tmp`, which a host watcher ignores; an implementation that differs must
document its pattern. An optional metadata pre-probe rejects a stale destination without staging.

The default implementation stages, flushes and publishes through `AtomicFileWriter` of
`Nickelony.Toolkit.AtomicFiles`, which an application with no document store takes alone, and adds the check
against `expectedStamp` around it. The write publishes a new file, so on Windows the replace of an existing file
keeps its attributes and access control entries when the file system can merge them and otherwise saves the content
without them, as [the atomic files guide](AtomicFilesGuide.md#the-replacement-is-a-new-file) describes. On a
Unix-like system the write restores the old file mode (the executable bit) best-effort; ownership and extended
attributes are not preserved. A write goes through a symlink at the destination to its target and keeps the link,
and a move carries the link itself. The stamp of a link describes the file behind it, because a stamp records the bytes
a read returns.

- A write whose destination appears after a missing-stamp check, or whose destination is removed between
  the check and the publish, reports `ExternalFileConflict`.
- A directory where a missing file was expected reports `DestinationExists`.
- A write of a not-yet-existing file into a directory that does not exist reports `Failed` with the
  `WriteFailed` failure code, because the library never creates directories; a host creates the directory
  before a commit or a save-as.
- A token canceled before the destination is touched reports `Canceled`.
- A throw after the destination may have been touched reports `ReplacementStateUnknown`.
- A publish that another process keeps locked through every [retry](#sharing-and-lock-violations) reports
  `Failed` with `WriteFailed`, because nothing was published.
- A replace that removed the destination but could not move the temporary file into place is completed by
  moving that file onto the free destination.
- When that move fails too, the result is `ReplacementStateUnknown`, and the temporary file, which then holds the
  only copy of the new content, is kept and named in the failure.

Nothing sweeps leftovers. A process crash during a write, or a process that holds the temporary file open past
the cleanup's retries, leaves the `.{guid}.tmp` file beside the destination, and a crash or a failed rollback
during a case-only move leaves the file at `<sourcePath>.{guid}.rename`.
A host that needs a clean tree removes them itself.

The write flushes the staged bytes to the device before it publishes them, but it does not fsync the directory
that the publishing replace or move changes. A power loss shortly after a reported write can therefore leave the
previous content at the destination, with the temporary file beside it.

### Stamp cost and consistency

Stamp capture reads and hashes the whole file (SHA-256), so large files and network shares pay that cost
on every commit, rename, save-as, delete, reload, and conflict resolution. A clean no-op commit skips stamp
capture because no write occurs.

A host that needs cheaper stamps keeps one stamp computation across every stamp-producing member, because
the store compares stamps across those sources: overriding a single member mixes stamp vocabularies and
turns cross-source comparisons into spurious external conflicts.

The store compares `FileStamp` values for equality and reads the existence and directory flags; it does not
interpret the hash or timestamp, and it re-captures the stamp after a write when the write result does not
report one. The full-content hash is deliberately not replaced by an mtime-plus-size fast path: it is what
detects a rewrite that keeps the previous last-write time (a coarse timestamp or a network share).

### Case-only moves

The store passes the `DocumentIdentity` of its `DocumentStoreOptions` to each `MoveAsync` and `MoveDirectoryAsync` of the
file system. A move on a case-insensitive volume routes a case-only move through an intermediate path because the
destination resolves to the source file; a move on a case-sensitive volume treats the spellings as distinct paths. A
file system that decorates another passes the policy on to it.

### Sharing and lock violations

On Windows, a scanner or an indexer that opens a file briefly makes a replace, a move or a delete fail with a
sharing or lock violation, which leaves every file under its own name. `LocalDocumentFileSystem` runs such an
operation again a bounded number of times after short delays:

- The write's publish, `MoveAsync`, `MoveDirectoryAsync` and `DeleteAsync` check their precondition again
  before each retry, so a path that changed in between reports `ExternalFileConflict` or `DestinationExists`
  instead of being overwritten.
- The steps of a case-only move after the first one, and the removal of the temporary file, retry in place
  without observing the token, because a cancellation there would leave a file under its temporary name.
- `DeleteDirectoryAsync` is not retried, because a recursive delete that fails midway has already removed part
  of the tree.
- An access-denied failure is not retried, because it also means a real permission failure, which a retry
  would only delay.

### Encoding

A document records the `TextEncoding` it was read with in its `TextFileFormat`, and a save writes that encoding.
`TextEncoding`, the codec, `TextFileFormat` and the line-terminator types belong to the
[`Nickelony.Toolkit.TextFiles`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Nickelony.Toolkit.TextFiles/README.md)
package, which an application with no document store takes alone. A `TextEncoding` is a value keyed by
code page. The presets, such as `TextEncoding.Utf8`, need no factory; `TextEncoding.FromCodePage(932)` makes any
other, and `FromCodePage(65001)` equals `TextEncoding.Utf8`. UTF-32 and UTF-7 are rejected.

A host that wants the encoding, the line ending, the indentation and the final newline that a project asks for reads them with
`EditorConfigReader.Read` of the same package, which returns an `EditorConfigSettings` with an `IndentStyle`, a `LineTerminatorStyle`
and a `CharsetKind`, and leaves a setting `null` where no `.editorconfig` file sets it. The store applies none of them: a host maps them onto
`DocumentOpenOptions` itself, and a host with an editor applies the final newline, the trailing whitespace and
the line ending to the text before a save with the [save pass](EditorUsageGuide.md#save-pass).

The stateless `TextFileCodec` decodes and encodes strictly. An invalid sequence fails a decode, and a
character the encoding cannot represent fails a save, both with the `InvalidEncoding` failure code. A Windows
single-byte code page also refuses the bytes and characters it leaves undefined, which the runtime would otherwise
pass through as a control or private-use character; the remarks of `TextEncoding` state the rule and the set. The
DOS, Mac and multi-byte code pages keep the runtime's own strictness.

A file without a byte-order mark can be in any encoding, so the open options list the candidates:

1. A UTF-8 or UTF-16 byte-order mark decides the encoding whatever the candidates are, and a UTF-32 mark fails
   the decode.
2. Otherwise, the first of `DocumentOpenOptions.NoBomEncodings` that decodes the bytes strictly wins,
   and the document records it. The default list holds UTF-8 alone.
3. When no candidate decodes the bytes, the open or reload fails with `InvalidEncoding`, and nothing is tracked
   or changed.

```csharp
Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); // once, during startup

DocumentOpenOptions options = DocumentOpenOptions.Default with
{
    NoBomEncodings = [TextEncoding.Utf8, TextEncoding.FromCodePage(1250)],
};
```

A host that opens every file the same way sets the options once on the store. An open without options of its own
uses `DocumentStoreOptions.OpenDefaults`, and an open that passes `DocumentOpenOptions` replaces those defaults as a
whole:

```csharp
var storeOptions = new DocumentStoreOptions { OpenDefaults = options };

await using var store = new DocumentStore(new LocalDocumentFileSystem(), storeOptions);

DocumentOpenResult opened = await store.OpenAsync(path); // decodes with the candidates above
```

List only the encodings the host's files use, because every candidate after UTF-8 also claims files that are
really in another code page. A single-byte code page accepts nearly every byte sequence, so it ends the search
and a candidate after it never runs, and a multi-byte code page such as Shift-JIS accepts many sequences that are
Windows-1250 text. With `[Utf8, <code page>]`, a UTF-8 file with one bad byte opens entirely in the code page, and a
save writes it back in that code page.

A recorded format is the format the store reads back with. A commit or a save-as that persists a no-BOM encoding
other than the one the document decoded with makes that encoding the document's only candidate, so an external
rewrite of the file in the same encoding decodes with it.

A save in the encoding the document decoded with leaves the
candidates as they are, and so does the first write of a document opened from a missing path in the encoding of
`NewFileFormat`, so that encoding should be one of the candidates. A plain reload of a file whose stamp the store already tracks, such
as the host's own save, reports `Unchanged` without decoding.

A host reopens a document with another encoding through the reload request, which decodes the file's bytes
with that encoding instead of the candidates:

```csharp
var request = new DocumentReloadRequest(snapshot.Identity, TextEncoding.FromCodePage(1250));
DocumentReloadResult result = await store.ReloadAsync(request, cancellationToken);
```

- The reload re-reads a file that did not change, and reports `Unchanged` only when the text and format it
  decodes match the document's.
- A byte-order mark still decides the encoding, and a reopen never overrides one: a Windows-1252 file that starts
  with the bytes of a UTF-8 mark cannot be reopened as Windows-1252.
- When the requested encoding decoded the bytes, which the recorded format shows by naming it without a mark, it
  becomes the document's only candidate, so a later reload without one, such as a file watcher's, decodes with it
  first.
- A reload that a mark decided leaves the candidates as they were, and another reload with an encoding replaces
  the choice.
- A document with unsaved changes is never re-read, because adopting the disk would discard them. Its reload with an
  encoding reports `UnsavedChanges` even when the file did not change, so the host saves or discards first. A reload
  without an encoding keeps the usual outcomes.
- The file system must return the file's bytes. A read that returns decoded content fails the reload with
  `ReadFailed` and the `EncodingNotApplicable` failure code, and changes nothing, so a custom file system that
  decodes inside its read cannot reopen a document with another encoding.

When the chosen encoding cannot decode a later version of the file, the reload fails with `InvalidEncoding` and
the document keeps its text. It does not fall back to the candidates of the open, because those would show the file in
an encoding the user did not choose, and a save would write that text back over the file. The host reopens with
another encoding instead.

A host saves a document in another encoding by replacing its format and committing, because a commit writes the
encoding that the document records:

```csharp
TextFileFormat format = snapshot.FileFormat with { Encoding = TextEncoding.Utf16LittleEndian, HasBom = true };

DocumentSnapshot changed = store.Replace(new(snapshot.Identity, snapshot.Content, format)).Snapshot!;
var committed = await store.CommitAsync(new(changed.Identity, changed.OnDiskStamp), cancellationToken);
```

- The replacement marks the document dirty, because the format is part of the logical state, and `Discard` restores
  the format of the file.
- A byte-order mark exists only for UTF-8 and UTF-16, so `HasBom` is `false` for any other encoding.
- A character the encoding cannot represent fails the commit with `WriteFailed` and the `InvalidEncoding` failure
  code. The file stays as it was and the document keeps the new format as an unsaved change, so the host replaces
  the previous format back or discards.
- A host with views publishes their pending edits first, as the [views guide](DocumentViewsGuide.md#changing-the-encoding-of-a-document-with-views)
  shows.

`TextFileFormat.EncodingDisplayName` names a format for a status bar: "UTF-8", "UTF-8 with BOM", "UTF-16 LE" and
"UTF-16 BE" with or without the byte-order mark, "Windows-1250" to "Windows-1258" and "Windows-874" for the
Windows single-byte code pages, and the runtime's name for any other encoding, such as "Japanese (Shift-JIS)".

The library never registers the code-page provider, because that is a process-wide side effect: the host calls
`Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)` once during startup. `FromCodePage` throws a
`NotSupportedException` that names the provider when the process cannot resolve the encoding. An open, a reload, a
conflict resolution or a save that needs an encoding the process has not resolved reports the `EncodingUnavailable`
failure code and changes nothing. `TextEncoding.Windows1252` is such an encoding before the host registers the
provider, and registering recovers, because nothing is cached for the failure. A direct call of
`TextFileCodec.Decode` or `Encode` throws `EncodingUnavailableException`, a `NotSupportedException`, instead.

### Line terminators

`TextFileFormat.LineTerminatorStyle` records the style that the store found in the decoded text on read: `Lf`, `CrLf`,
`Cr`, `Mixed` for a text with more than one, and `None` for a text without a line terminator. The store never
recomputes it and the codec never detects or applies it, so a host that changes the terminators replaces the
content and the style together:

```csharp
string converted = LineTerminatorNormalizer.NormalizeToLineFeeds(snapshot.Content);
var format = snapshot.FileFormat with { LineTerminatorStyle = LineTerminatorStyle.Lf };

store.Replace(new(snapshot.Identity, converted, format));
```

- A commit writes the content as it is, so the next save writes the terminators of the content.
- The replacement marks the document dirty, whether the content or only the style differs from the file, and
  `Discard` restores both. A replacement with the content and the style the document already has changes
  nothing.
- A view publishes the style of the text it holds, so a host with an editor converts the editor text and calls
  nothing else; the [views guide](DocumentViewsGuide.md#an-editor-view) describes the publication.
- `GetDisplayName` of `LineTerminatorStyle` names a style for a status bar: "LF", "CRLF", "CR" and "Mixed". A text
  without a line terminator reads as the terminator that the editors insert for its first new line, which is
  the platform's.

### A trash decorator

```csharp
sealed class TrashFileSystem(IDocumentFileSystem inner) : DocumentFileSystemDecorator(inner)
{
    public List<string> TrashedPaths { get; } = [];

    public override async Task<FileDeleteResult> DeleteAsync(
        string path,
        FileStamp expectedStamp,
        CancellationToken cancellationToken = default
    )
    {
        FileStamp actual = await Inner.CaptureStampAsync(path, cancellationToken).ConfigureAwait(false);

        if (actual != expectedStamp)
            return new FileDeleteResult(FileDeleteOutcome.ExternalFileConflict, actual);

        TrashedPaths.Add(path); // a host moves the file to its trash or recycle bin here

        return new FileDeleteResult(FileDeleteOutcome.Deleted);
    }
}
```

An override must still validate `expectedStamp` before it touches the file, or the trash move loses the
store's conflict guarantee. `DeleteDirectoryAsync` follows the same deletion policy and forwards to the inner
file system until the decorator overrides it as well.

## Reload coordination

`FileReloadCoordinator` reloads the tracked documents whose files changed, one file at a time. `QueueFiles` is
safe on any thread, and `ProcessQueuedFilesAsync` starts a pass on the caller's thread or joins the running one. A
pass drains every path queued before it ends, including a path queued again while it was being reloaded, so a
host needs no loop of its own. A path the store does not track when its turn comes is dropped.

The coordinator asks `DecideReload` only when `ResolveConflict` is also supplied, so a conflict that nothing resolves is not
prompted. A hook must not await the pass it runs in, because that pass waits for the hook.

A reload result other than `Reloaded`, `Unchanged`, `FileMissing`, or `Canceled` is reported through
`ReportReloadFailure` with the original result, unless a conflict resolution returns `ResolvedWithDisk` or
`ResolvedWithLogical`. A `Canceled` result stops the pass and leaves the canceled and following entries pending; a
callback exception leaves the failing entry and its followers pending.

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

A hook runs on the thread that started the pass until the pass has to wait for a hook that has not completed,
and the hooks after that run on the thread that completes it, usually a thread-pool thread, so a hook that
touches the UI marshals itself.

A host with a view coordinator takes its hooks from `DocumentViewReloadHooksFactory` of
`Nickelony.CodeKit.Documents.Views`: they have the views publish their held-back edits, reload through the
coordinator, resolve a conflict with the host's answer, and start the host's decision and failure callbacks on the
dispatcher thread. A host can also receive each reload that changed the text, with the snapshots before and after,
to [review the outside write](DocumentViewsGuide.md#an-outside-write-to-an-open-document).

A reload that the views blocked reaches no store, so the hooks report it as `OperationInProgress` with the current
snapshot, and a token canceled during the publication is reported as `Canceled`. A resolution counts as resolved
once the store applied it, even when a view stayed unsynchronized: the coordinator keeps that view marked, and it
blocks the operations that would lose its state until a later refresh succeeds.

A host that watches files with `Nickelony.Toolkit.FileWatching` queues the created and the changed files of each
`FileChangeBatch` (see the [file watching guide](FileWatchingGuide.md#reloading-changed-files)). The decision
below stands for host code, with `dispatcher` the dispatcher that the view coordinator was constructed with:

```csharp
var reloads = new FileReloadCoordinator<DocumentConflictResolutionMode?>(
    store,
    DocumentViewReloadHooksFactory.Create(
        coordinator, dispatcher, (conflict, token) => AskUserAsync(conflict, token)));

reloads.QueueFiles(changedPaths);
_ = reloads.ProcessQueuedFilesAsync(lifetime);
```

A hook that throws faults the task of its pass, so the discarded task above loses the exception. A host that wants to
report it awaits the task inside a method that catches, as `SampleFileReloader` does.

[`SampleFileReloader`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Documents/SampleFileReloader.cs) runs the passes for a file watcher, with the
hooks [`SampleDocuments`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Documents/SampleDocuments.cs) decorates to move the change-marker baseline.

## The document change-set applier

`DocumentReplacementApplier` applies whole-content replacements to existing tracked documents through a
replacement delegate, and it awaits each replacement before it attempts the next target. It is narrower than the
Language Server Protocol's `WorkspaceEdit`: it does not create, rename, or delete resources or compute edits from
scratch. The [document views guide](DocumentViewsGuide.md#language-server-edits) describes the applier that carries out
the file operations of an edit.

```csharp
var applier = new DocumentReplacementApplier(
    (request, _) => Task.FromResult(DocumentReplacementAttemptResult.Reached(store.Replace(request))),
    store.Options);
DocumentReplacementResult result = await applier.ApplyAsync(targets);
```

A delegate that refuses before it reaches the document returns `DocumentReplacementAttemptResult.Refused` with a
failure whose code its own package owns, and the target is not applied with that failure. A host whose documents
have views applies a language-server edit through the `Nickelony.CodeKit.Documents.Views` package instead, as the
[document views guide](DocumentViewsGuide.md#language-server-edits) shows. Its applier replaces through the view
coordinator, so the views follow each replacement.

A prepared target names its document once, through the store's `Identity`, so a result reports each document
by the URI the store gave it, and the target carries the content and format before and after the
transformation. A target whose content and format
both match is a no-op that never reaches the store, and confirmed changes record both formats.

### Version chaining and rejection

The store advances the document version on each accepted replacement, so every later request for the same
document uses the version confirmed by the earlier result instead of its own stale preflight version. A
replacement that confirms a mutation without returning a snapshot falls back to the version the request was
built with. A rejection carries a current-state snapshot of its own and must not be adopted.

Unless `DocumentReplacementApplierOptions.ContinueOnFailure` is `true`, the applier stops at the first target
that is not applied (a deterministic rejection or an unknown outcome) and marks every remaining target
`NotApplied`, no-op targets included.

With `ContinueOnFailure`, the applier continues past that target, but later targets for the same
document are not attempted, because they were prepared against a state the applier has not confirmed. A
no-op target of that document is still applied, because it never reaches the store.

A store outcome that proves the replacement did not touch the document (a deterministic rejection, returned
before any mutation) is reported as not applied; any other unrecognized outcome leaves mutation undetermined
and is reported as `StateUnknown`, and so is a delegate that throws or faults. A target failure carries a code from
`DocumentReplacementFailureCodes`; the codes of the document store stay in `DocumentOperationFailureCodes`.

`TargetResults` holds one `DocumentReplacementTargetResult` per target, in application order, and its `Outcome` is a
`DocumentReplacementTargetOutcome`: `Applied` (a confirmed no-op too), `NotApplied` or `StateUnknown`. `Changes` is a
`DocumentReplacementChanges` of the confirmed before-and-after changes. It is not atomic and offers no rollback, so
a host that persists or undoes the changes does so from it.

### Cancellation and validation

The applier passes its token to each replacement and checks it before each target, so a cancellation between
two targets ends the application with a canceled or partial result. A delegate that reports that token as canceled,
with an `OperationCanceledException` of that token or a `DocumentMutationOutcome.Canceled` result, did not reach the
document: the target is not applied, and the application ends the same way. An `OperationCanceledException` of another token
propagates to the caller rather than becoming a per-target outcome, so the caller can stop the session.

Targets are validated before any application: a null entry would otherwise surface as a
`NullReferenceException` while the per-target results are built, and an unencodable format would surface as
an unknown per-target outcome.

Use the `DocumentReplacementResult` factories so the outcome, failure, and change-set members cannot
contradict each other. Changed and unknown document URIs are de-duplicated with the identity policy of the
`DocumentStoreOptions` supplied to the factory (the default follows the operating system; supply the options that
the store uses so the comparison cannot drift), preserving first-occurrence order.

A producer that applies changes without format knowledge leaves both format values null.

## Drafts

`DocumentDraftStore` keeps the unsaved text of documents in a folder the host names, one file per document, so a crash
loses no typing. The host places the folder in the data of the user, apart for each workspace, because the store lists
every draft in the folder. The store creates the folder when it writes the first draft.

- **A write is atomic.** The draft is staged beside its name and published by a replace, through
  `Nickelony.Toolkit.AtomicFiles`, so a crash leaves the previous draft or the complete new one.
- **A draft names the file it was typed over.** `DocumentDraft.BaseStamp` is the stamp of the file at the time, so a
  restore can tell that the file changed since. An untitled document keeps its untitled URI and the missing stamp.
- **A file that does not parse stays.** `ReadAllAsync` lists the drafts oldest first and the paths it could not read,
  and deletes none of them.

`DocumentDraftSynchronizer`, `DocumentDraftRestorer` and `DocumentAutosaver` of
`Nickelony.CodeKit.Documents.Views` keep the drafts current, offer them back and save the files, and the
[document views guide](DocumentViewsGuide.md#autosave-and-drafts) describes them.

## Optional architecture

No editor binding package references the document store, so an editor-only host does not take this package.
A host that also wants an editor view kept in sync with the store adds `Nickelony.CodeKit.Documents.Views` and, for AvalonEdit or
AvaloniaEdit, the `EditorDocumentView` of `Nickelony.CodeKit.Documents.Views.Wpf` or `.Avalonia`; another editor control derives
its view from `DocumentTextViewBase`, which the
[document views guide](DocumentViewsGuide.md#an-editor-view) covers. A host that runs its file operations with
`Nickelony.Toolkit.FileOperations`, such as a file explorer built on `Nickelony.Toolkit.TreeList.Files`, adds
`Nickelony.CodeKit.Documents.Views.FileOperations`, so a rename or a delete re-keys or closes the open documents, as
the [file operations guide](FileOperationsGuide.md#participants) describes. The
[root README](https://github.com/Nickelony/Toolkit/blob/main/README.md#package-notes-and-non-goals)
states the package boundary.
