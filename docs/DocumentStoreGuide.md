# Document store guide

`Nickelony.CodeKit.Documents` is a headless **document store**: it holds the text of the open documents and owns
each document's identity (a `DocumentKey` and a normalized path), its `Version`, and the `FileStamp` of its file on
disk, together with the file operations behind them. It references no UI framework and contains no view or editor
types, so a service or a tool can use it alone. `Nickelony.CodeKit.Documents.Views` adds the **views**, the open
editor panes that show these documents, as the [document views guide](DocumentViewsGuide.md) describes.

A VS Code workspace is the folders a host opens, which is a different thing. The store tracks documents by path and
holds no folder set, and this guide uses the word only for the language-server terms, such as `WorkspaceEdit`.

Two parts have their own pages:

- [Concurrency, reload and change sets](DocumentStoreConcurrencyGuide.md) owns the locks, reloads, the change-set applier and drafts.
- [Document store file systems](DocumentStoreFileSystemGuide.md) owns the `IDocumentFileSystem` seam, atomic writes, stamps and text encoding.

## Layers

The namespaces depend on each other in one direction, from the root outward, as the
[namespace rule](ArchitectureNamespacesGuide.md#namespaces) requires:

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
[quick pick guide](QuickPickPaletteGuide.md#files) owns it.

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
- **Directory stamp.** `FileStamp.Directory` marks a path that exists as a folder rather than a file, so
  a missing-source rename, a save-as destination, and a write onto an occupied path reject a folder
  instead of treating it as absent.
- **Disk gate.** The per-document semaphore that serializes the operations touching one document's file,
  including the stamp capture of a reload of a document with unsaved changes.
- **Reservation.** The store-internal claim on a path or subtree, held by an open, a destination, or a
  folder operation. How each claim blocks a caller is covered in
  [concurrency and locking](DocumentStoreConcurrencyGuide.md#concurrency-and-locking).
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
stamp, and a folder rename or delete validates each tracked descendant's stamp internally.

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
documents lie under a folder, and whether a move that only changes case is a rename. A folder that holds a
nested volume with another rule contains the documents of that volume, each read by the rule of its own volume.

- **A case-only rename on a case-sensitive volume is a rename.** The document keeps its `DocumentKey` and takes a
  new identity, so the old spelling is free to open again.
- **A case-only rename on a case-insensitive volume keeps the identity.** Either spelling finds the document, and
  the document takes the new spelling as its display name.
- **A folder rename that gathers two documents into one identity is refused.** A case-sensitive volume can hold
  two documents that differ only by case, and the case-insensitive volume that receives them would name them as one.
  The store then reports `DocumentFolderRenameOutcome.DestinationInUse` and moves nothing.

### Document scope

A document is a file or an [untitled document](#untitled-documents). A missing path opens as a new empty document that
can be saved there by default; set `CreateIfMissing` to `false` in the open options to report
`DocumentOpenOutcome.NotFound` instead.

A commit or a save-as into a folder that does not exist fails with the write failure, because the store never
creates folders. A host provisions the destination first with `IDocumentFileSystem.CreateDirectoryAsync`, which
creates the missing folders above the path. Its `FileDirectoryCreationResult` carries a
`FileDirectoryCreationOutcome` of `Created`, or `AlreadyExists` when nothing changed. A file system that is not the
local disk implements it over its own storage.

Saving as onto the document's own file saves in place and reports `SavedAs` instead of a destination
collision. A save-as that meets several failures reports the first of these: a source whose stamp differs
from the request's (`ExternalFileConflict`), a second path that already exists (`DestinationExists`), and content
that the target encoding cannot hold (`WriteFailed` with the `InvalidEncoding` failure code).

Renaming a document whose expected source stamp is missing retargets the document identity
without a file-system move, so a not-yet-saved document can be renamed and later saved at the new path.
A folder rename does the same when the source folder does not exist on disk and every tracked document below it
has no file: it retargets them without a move and reports `DestinationExists` when anything exists at the
destination.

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
A destination that another tracked document shows reports `DestinationInUse`, a destination folder reports
`DestinationExists`, and a rename of an unsaved document never replaces anything.

A folder rename accepts `ReplaceExisting` too, with the same set-aside order, put-back and `LeftoverPath` for the
destination folder and everything below it. It requires the source to be an existing folder before it touches
the destination, and reports `MoveFailed` otherwise. A destination that is an ancestor of the source or a folder inside it reports
`DestinationExists`, and a rename that only changes the case of the folder replaces nothing.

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
  see a rename, as the [provider internals](ProviderDocumentsInternals.md#untitled-save-as-a-close-followed-by-an-open)
  describe.
- **An operation that needs the file reports `NotOnDisk`.** A commit, a reload, a conflict resolution, a delete
  and a rename report the `NotOnDisk` outcome of their own enum after the identity checks, and they touch no
  file. A host that shows a save command for the document routes it to a save-as.
- **Everything else works as for a file document.** A replacement and a discard track the dirty state, a
  release refuses a dirty document with `UnsavedChanges`, and a release of a clean one frees the name.
- **A folder operation and a file change never reach it.** The folder queries and operations hold only
  documents that have a file, and the reload coordinator reloads paths, which name files.

### Folder operations

A folder rename or recursive delete reserves its source subtree (including the folder path itself)
while it runs, and a rename reserves its destination subtree too, because the move brings files there.

An open for a path in either subtree waits for the operation and then reads the post-operation state (the
vacated path after a rename, the moved file at the destination). A file rename, save-as, or folder rename into
either subtree reports a busy destination. The operation awaits the in-flight loads and writes inside the source
subtree before the physical move or delete. A load or write already in flight below the destination makes a
rename report `DestinationBusy` instead, because the move would bring files there while it lands.

The operation validates every tracked descendant against the stamp the store currently tracks; a
descendant whose file changed stops the operation with `ExternalFileConflict`.

`FolderOperationRunner` runs a rename and a delete in one order: it publishes the folder reservation,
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

Folder results differ by design: they report a `Snapshots` list and the folder path instead of one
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
| `OpenAsync`: `IsDirectory` | The path is a folder, which cannot be tracked as a document. |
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
| `CommitAsync`: `WriteFailed` | The write failed, for example because another process kept the file locked through every [retry](DocumentStoreFileSystemGuide.md#sharing-and-lock-violations); `Failure` says why. |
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
| `Release`: `OperationInProgress` | A commit, reload, rename, save-as, delete, or folder operation holds the document. |

The stale-version, stale-instance, and not-found outcomes read as they do for `Replace`. A release runs under the
state lock and takes no disk gate, and it reports `OperationInProgress` while any operation holds the document's gate,
so it never removes a document from under an operation. A replacement that ran first has made the document dirty or
advanced its version, and the release reports `UnsavedChanges` or `StaleDocument` accordingly.

After a release, a request that carries the released identity reports `DocumentNotFound`, and `OpenAsync` of the
path reads the file again as a new document with a new `DocumentKey`. The reload coordinator drops a file change
for the path, because the store tracks nothing at that path.

The store does not know the views of a document. A host with a view coordinator releases through
[`ReleaseAsync`](DocumentViewsLifecycleGuide.md#releasing-documents), which refuses a document that has a view, and finds the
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
conflict state. The reader lists every tracked document with `GetSnapshots`, the documents under one folder with
`GetSnapshotsUnderFolder`, and one document with `TryGetSnapshot`, which takes the `DocumentUri` of the document. The store is the public facade: it checks its arguments and disposal and hands each member to an
internal collaborator, described under [Store collaborators](DocumentStoreConcurrencyGuide.md#store-collaborators).

### Deletion policy

The store's delete members follow the policy on [`IDocumentFileSystem.DeleteAsync`](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/Documents/Nickelony.CodeKit.Documents/FileSystem/IDocumentFileSystem.cs).
A host that needs recoverable deletion (a trash folder or the Windows Shell recycle bin) supplies a
`DocumentFileSystemDecorator` instead. A file delete on a folder reports `DeleteFailed` with the
`IsDirectory` failure code, and a folder delete on a file reports `DeleteFailed` with `NotDirectory`.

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
