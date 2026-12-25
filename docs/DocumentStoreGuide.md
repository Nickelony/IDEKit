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

The namespaces depend on each other in one direction, from the root outward, as the [namespaces
page](ArchitectureNamespacesGuide.md#namespaces) requires:

- `Nickelony.CodeKit.Documents.Failures` holds the failure record and the failure codes that every other
  namespace shares, and it references none of them.
- `Nickelony.CodeKit.Documents.FileSystem` holds file access, the results of its operations, and the file
  stamp, and it builds on `Failures`. The text codec and `TextFileFormat` come from
  `Nickelony.Toolkit.TextFiles`.
- `Nickelony.CodeKit.Documents` holds the document store and its options, which build on `FileSystem` and
  `Failures`.
- `Nickelony.CodeKit.Documents.Reloading` and `Nickelony.CodeKit.Documents.Replacement` build on `Documents`,
  and neither references the other.

The file list of a quick open is the separate `Nickelony.Toolkit.QuickPick.Files` package, which references
nothing of this one, so a host that only stores documents takes no quick-pick or file-watching package. The
[quick pick palette guide](QuickPickPaletteGuide.md#files) owns it.

## Concepts

- **A document store** is `DocumentStore`, the one owner of the logical content of the open documents and
  their persistence state; it is the single point that decides whether a change is written, reloaded, or
  reported as a conflict.
- **A view** is an open editor pane that shows one document. It lives in `Nickelony.CodeKit.Documents.Views`,
  and the store neither knows nor references it.
- **A document URI** is the `DocumentUri` that identifies a document: the `file` URI of its normalized full
  path, or the `untitled` URI of a document that has no file yet. The `DocumentIdentityPolicy` of the options
  decides which spellings are one document.
- **A stamp** (`FileStamp`) is the captured disk state (existence, length, last-write time, and a SHA-256
  content hash) that requests use as a precondition and results report as an observation.
- **A directory stamp** (`FileStamp.Directory`) marks a path that exists as a folder rather than a file, so a
  missing-source rename, a save-as destination, and a write onto an occupied path reject a folder instead of
  treating it as absent.
- **A disk gate** is the per-document semaphore that serializes the operations touching one document's file,
  including the stamp capture of a reload of a document with unsaved changes.
- **A reservation** is the store-internal claim on a path or subtree, held by an open, a destination, a folder
  operation, or a delete. How each claim blocks a caller is in the [concurrency
  guide](DocumentStoreConcurrencyGuide.md#concurrency-and-locking).
- **A snapshot** captures the logical content as an immutable string and builds line metadata on first
  line-oriented access. Creating one neither builds the line index nor scans the content, and the dirty
  comparison runs only when a mutating member changes the content or format.
- **The saved version** (`SavedVersion`) trails `Version` when a logical edit advanced the document
  after an earlier version was saved, or when a rename or save-as advanced `Version` for the identity
  change while `SavedVersion` stayed on the version whose content was saved.

## Operation model

### Optimistic concurrency

Requests carry a `DocumentRequestIdentity` (document key, document URI, and expected version).
The disk-mutating operations (`save`, `rename`, `save-as`, `delete`) additionally carry the expected
`FileStamp`. A conflict-resolution request carries the stamp it observed, a reload validates the tracked
stamp, and a folder rename or delete validates each tracked descendant's stamp internally.

A stale expectation produces a result outcome such as `StaleVersion` or `ExternalFileConflict` instead
of mutating a different state; a `null` document URI is an argument error.

The request's document URI is validated after the disposal check, so a disposed store reports
`ObjectDisposedException` before an argument error. `OpenAsync` reports a null, blank, relative, or unnormalizable
path as `InvalidPath`. The path members of the rename, save-as, folder rename, and folder delete requests reject
`null` with an `ArgumentNullException` at the call, and report a blank or unnormalizable one through the result. A
lookup by a URI that no document of the store has reports that the document is not tracked.

### Document identity

A document is identified by the `file` URI of its normalized full path, or by an `untitled` URI until a save-as
gives it a file, and the shared `Nickelony.Toolkit.LocalPaths.DocumentIdentityPolicy` decides which spellings are
one document: the [local paths guide](LocalPathsGuide.md#document-identity) owns the rules. The default follows the
operating system (case-insensitive on Windows and macOS, ordinal elsewhere, as
`LocalPathComparisonPolicy.ForCurrentPlatform`).

Only fully qualified paths are accepted; a relative path is invalid input because resolving it against
the process current directory would bind document identity to ambient process state.

The platform value is an operating-system assumption, not a probe of the volume. On a case-sensitive macOS
volume, set `DefaultPathComparison` of the policy to `LocalPathComparisonPolicy.CaseSensitive`, or declare the volume in
`VolumePathComparisons`; on a case-insensitive Linux volume, set it to `LocalPathComparisonPolicy.CaseInsensitive`. Pass that
one `DocumentStoreOptions` value to the store, and the comparison cannot drift between the components that share it:

```csharp
var options = new DocumentStoreOptions
{
    IdentityPolicy = new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive },
};

await using var store = new DocumentStore(new LocalDocumentFileSystem(), options);
```

- **The store hands its policy to the file system.** Each move carries the `IdentityPolicy` of the options, so the
  file system holds no copy of it.
- **A consumer of the store reads `store.Options`.** A reload coordinator, a view coordinator and the other consumers
  take the policy from the store they are given.
- **A component with no store takes the policy as a required argument.** A diagnostics controller, a
  `Subscribe` extension, a workspace symbol mode and the editor commands each take the `DocumentIdentityPolicy`
  of the host, with no default, so a host that declares a volume cannot miss one of them.
- **The quick-pick file list takes the `DefaultPathComparison` of the policy**, because it lists files and has no documents.

Every decision about a path reads the volume that holds it: whether two spellings are one document, which
tracked documents lie under a folder, and whether a move that only changes case is a rename. A folder that
holds a nested volume with another rule contains that volume's documents, each read by its own rule.

- **A case-only rename on a case-sensitive volume is a rename.** The document keeps its `DocumentKey` and takes a
  new identity, so the old spelling is free to open again.
- **A case-only rename on a case-insensitive volume keeps the identity.** Either spelling finds the document, and
  the document takes the new spelling as its display name.
- **A folder rename that gathers two documents into one identity is refused.** A case-sensitive volume can hold
  two documents that differ only by case, and the case-insensitive volume that receives them would name them as one.
  The store then reports `DocumentFolderRenameOutcome.DestinationTracked` and moves nothing.

### Document scope

A document is a file or an [untitled document](#untitled-documents). A missing path opens as a new empty document that
can be saved there by default; set `CreateIfMissing` to `false` in the open options to report
`DocumentOpenOutcome.NotFound` instead.

A save or a save-as into a folder that does not exist fails with the write failure, because the store never
creates folders. A host provisions the destination first with `IDocumentFileSystem.CreateDirectoryAsync`, which
creates the missing folders above the path. Its `FileDirectoryCreationResult` carries a
`FileDirectoryCreationOutcome` of `Created`, or `AlreadyExists` when nothing changed. A file system that is not the
local disk implements it over its own storage.

Saving as onto the document's own file saves in place and reports `SavedAs` instead of a destination
collision. A save-as that meets several failures reports the first of these: a source whose stamp differs from
the request's (`ExternalFileConflict`), a destination that already exists (`DestinationExists`), and content
that the target encoding cannot hold (`WriteFailed` with the `InvalidEncoding` failure code).

Renaming a document whose expected source stamp is missing retargets the document identity
without a file-system move, so a document whose file does not exist yet can be renamed and later saved at the new
path. An untitled document has no file at all, and its rename reports `NotOnDisk`.
A folder rename does the same when the source folder does not exist on disk and at least one tracked document
is below it, and none of them has a file: it retargets them without a move and reports `DestinationExists`
when anything exists at the destination.

A rename with `Overwrite` takes these steps once the source file proved current. `Overwrite` is an init member of
the request and not a positional argument, so the destructive choice reads `{ Overwrite = true }` at the call site:

1. It sets the file at the destination aside as a sibling named `.<8 hex>.replaced`, which the leading dot hides on
   Unix-like systems and Windows does not hide, so that a destination whose name takes the whole length of a path
   component can be replaced.
2. It moves the document's file onto the freed path.
3. It deletes the aside copy only after the move succeeded, so a document follows its file onto a path that an
   overwrite replaces.

A failed move puts the replaced file back, so the destination survives it. When the put-back fails too, or the
move answers `MoveStateUnknown`, the rename reports `MoveStateUnknown` and its failure names the path that
still holds the replaced file. A file system that throws is handled the same way.

The delete of the aside copy goes through the file system's `DeleteAsync`, so a recoverable deletion policy
applies to it. A delete that the file system refuses clears the read-only attribute of the copy, and of
everything below it for a folder, and runs once more. A delete that still fails does not fail the rename,
because the move took the path: the result reports `Renamed` and its `LeftoverPath` names the copy, so a host
can tell the user to remove it.

A destination that another tracked document shows reports `DestinationTracked`, a destination folder reports
`DestinationExists`, and a rename of a document with no file never replaces anything.

A folder rename accepts `Overwrite` too, with the same set-aside order, put-back and `LeftoverPath` for the
destination folder and everything below it. It requires the source to be an existing folder before it touches
the destination, and reports `MoveFailed` otherwise, unless the source folder is missing and at least one
tracked document is below it, and none of them has a file: that rename retargets them without a move, as
described above, and replaces nothing. A destination that is an ancestor of the source or a folder inside it
reports `DestinationExists`, and a rename that only changes the case of the folder replaces nothing.

A change of a document's identity is a rename in this package and in the language-server provider, whose
`RenameDocument` receives it.

The package has no read-only document model, and documents are always text. A file whose bytes do not decode
in any candidate encoding fails to open or reload with the `InvalidEncoding` failure code, and a binary file
fails with the `BinaryFile` failure code.

A file is binary when one of its first 8,000 bytes is zero, unless a UTF-16 or UTF-32 byte-order mark starts
it or a candidate encoding is UTF-16, because UTF-16 text holds zero bytes by design
(`TextFileCodec.LooksBinary`). A host that shows such a file opens it with a viewer of its own.

Opening an already tracked path returns `AlreadyOpen` without reading again. When a delete of that document
is in flight, the call waits and then re-evaluates: a failed delete reports `AlreadyOpen`, and a completed
delete makes the call a fresh open.

The path is normalized for the document URI, including trailing directory separators. The supplied path is
kept as `DisplayName`.

### Untitled documents

`CreateUntitled` tracks a document that has no file yet, as the "new file" command of an editor does:

```csharp
DocumentOpenResult untitled = store.CreateUntitled("print('hello')");   // Opened today, so Succeeded is true

if (untitled.Succeeded)
{
    DocumentSnapshot created = untitled.Snapshot;   // untitled:Untitled-1

    var saved = await store.SaveAsAsync(new(created.Identity, created.OnDiskStamp, path), cancellationToken);
}
```

`CreateUntitled` returns a `DocumentOpenResult` like `OpenAsync`, and answers `Opened` today. A host that wants no
check of its own reads `Snapshot` after `Succeeded`.

The document starts clean, with its text as the saved baseline and the new-file format of the open options.
It takes the lowest name among `untitled:Untitled-1`, `untitled:Untitled-2` and so on that no tracked document
holds, so a document that was saved to a file or closed frees its number, and the next untitled document takes
it. Its `DisplayName` is that name, and its stamp is `FileStamp.Missing`.

State that a host keys by an `untitled` URI, such as navigation history or a late diagnostics answer, therefore outlives
its document unless the host drops it when the document leaves the store. The `DocumentKey` tells two
documents of one URI apart.

- **A save-as gives the document its file.** The write is atomic, the document URI changes from the untitled
  URI to the `file` URI, and the `DocumentKey` stays, so the editors that hold the document keep it. The views
  and the language-server provider see a rename, as the [provider documents
  internals](ProviderDocumentsInternals.md#untitled-save-as-a-close-followed-by-an-open) describe.
- **A save-as to a taken path fails.** The request carries the snapshot's missing stamp, so the destination
  must not exist: one that does reports `DestinationExists`, and one that another tracked document holds
  reports `DestinationTracked`.
- **An operation that needs the file reports `NotOnDisk`.** A save, reload, conflict resolution, delete or
  rename reports the `NotOnDisk` outcome of its own enum after the identity checks, and touches no file. A
  host routes the save command of such a document to a save-as.
- **Everything else works as for a file document.** A replacement and a discard track the dirty state, a
  close refuses a dirty document with `UnsavedChanges`, and a close of a clean one frees the name.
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
descendant whose file changed stops the operation with `ExternalFileConflict`. A delete request can name the
documents that the caller agreed to lose in `ExpectedDocuments`, each with its version. A descendant that is not among
them, or that has another version by then, stops the delete with `StaleVersion`. The store knows nothing of the other
files of the folder, so a caller that must not lose a newer one compares them in `CheckPreconditionAsync`, which runs
directly before the delete and stops it with `ExternalFileConflict` when it answers `false`.

`FolderOperationRunner` runs a rename and a delete in one order: it publishes the folder reservation,
waits for the loads and writes already in flight, checks the destination (a rename only), takes every
descendant's disk gate without waiting, validates the stamps, and then moves or deletes the tree. A gate that
is held stops the operation with `OperationInProgress` before anything changes.

### Result shape

Every persist-lifecycle result shares one shape: an identity describing what the caller asked for, the
resulting tracked state (null when the document was not found), the stamp the operation closed on when one
was observed, and a failure present only when the operation failed.

A host can write one routine that logs the failure, refreshes its snapshot, and re-baselines its stamp, and
use the concrete result type only where the outcome enum matters. The outcome enums stay per-operation
deliberately: each names its own success and rejection states, and a merged enum would mix one operation's
successes with another's. A shared result core would fit only some of the operations while lengthening every
signature.

Folder results differ by design: they report a `Snapshots` list and the folder path instead of one
identity, and logical mutations report neither a stamp nor a failure because they never touch disk.

A minor release can add a member to an outcome enum. A host that switches over one keeps a default branch and
treats a member it does not know as not done and reads the result's `Failure`, when it carries one, for the reason.

### Open, replace, save, and discard

A host opens a document, replaces its logical content, and saves the change in three calls. Each later call
passes the identity from the previous result, so a call against a stale document is rejected with an outcome;
see [optimistic concurrency](#optimistic-concurrency).

```csharp
await using var store = new DocumentStore(new LocalDocumentFileSystem());

var open = await store.OpenAsync(path, DocumentOpenOptions.Default, cancellationToken);
DocumentSnapshot opened = open.Snapshot!;   // check open.Succeeded first in real code

DocumentSnapshot edited = store.Replace(new(opened.Identity, newText, opened.FileFormat)).Snapshot!;

var saved = await store.SaveAsync(new(edited.Identity, edited.OnDiskStamp), cancellationToken);
```

The example reads `Snapshot` with `!` for brevity. Check `Succeeded` before you use a snapshot, because a
failed open has none.

The results of an open, a save, a save-as, a rename, a folder rename, a delete, a folder delete, a close, a
reload and a conflict resolution name their success set in one predicate, `Succeeded`, so a host does not
spell the set itself: `Opened` or `AlreadyOpen` for an open, `Saved` for a save, `SavedAs` for a save-as,
`Renamed` or `Unchanged` for a rename and a folder rename, `Deleted` for a delete and a folder delete,
`Closed` for a close, `Reloaded` or `Unchanged` for a reload (`FileMissing` is no success), and
`ResolvedWithDisk` or `ResolvedWithLogical` for a conflict resolution. Where a success carries the snapshot
(all of them but the two folder operations), the predicate tells the compiler that `Snapshot` is set.

1. `OpenAsync` returns the tracked snapshot. A missing path opens as a new empty document, and nothing
   reaches disk until the save.
2. `Replace` installs the new content and format and advances `Version`. It never writes to disk, so the
   snapshot keeps the `OnDiskStamp` that the open observed.
3. `SaveAsync` takes the `OnDiskStamp` that the host last observed as its precondition. A write checks that
   stamp against the file before it replaces the file, and a `Saved` result installs the captured content
   as the saved baseline.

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
| `Replace`: `Unchanged` | The content and format already match, and `Version` stays the same. |
| `Replace`: `StaleVersion` | The version differs from the request; `Snapshot` is current. |
| `Replace`: `StaleInstance` | The key differs from the tracked instance; `Snapshot` is current. |
| `Replace`: `DocumentNotFound` | No document is tracked at the request's URI. |
| `Replace`: `OperationInProgress` | A delete of the document is active. |
| `SaveAsync`: `Saved` | The captured content was written, or a clean document saved as a no-op. |
| `SaveAsync`: `ExternalFileConflict` | The file differs from the expected stamp; nothing was written. |
| `SaveAsync`: `WriteFailed` | The write failed, for example because another process kept the file locked through every [retry](DocumentStoreFileSystemGuide.md#sharing-and-lock-violations); `Failure` says why. |
| `SaveAsync`: `ReplacementStateUnknown` | The write may have completed, but its final state is unknown. |
| `SaveAsync`: `Canceled` | The save was canceled, so the file was not written. |
| `SaveAsync`: `StaleVersion` | The version differs from the request; nothing was written. |
| `SaveAsync`: `StaleInstance` | The key differs from the tracked instance; nothing was written. |
| `SaveAsync`: `DocumentNotFound` | No document is tracked at the request's URI. |
| `SaveAsync`: `OperationInProgress` | A delete or another disk operation holds the document. |

Each outcome enum starts with `Unknown = 0`, so a result built without an outcome never reads as a success. No
operation returns it.

A save that reports `ExternalFileConflict` or `WriteFailed` leaves the tracked stamp as it was, because
nothing was written, so the stamp stays that of the file the text was read from. A second save built from
the returned snapshot, a reload of the dirty document and the base of a draft therefore still see another
program's change, and `ObservedOnDiskStamp` carries the stamp that differed for
`ResolveExternalConflictAsync`. A save that reports `ReplacementStateUnknown` installs the observed stamp
when the file system reports one, because the write may have happened, and the next explicit save recovers
from it.

`Discard` reports the same mutation outcomes as `Replace`, and it never writes to disk:

| Call and outcome | Meaning |
| --- | --- |
| `Discard`: `Changed` | The unsaved content and format were restored from the saved baseline, and `Version` advances by one. |
| `Discard`: `Unchanged` | The document has no unsaved changes, and `Version` stays the same. |
| `Discard`: `OperationInProgress` | A delete or another disk operation holds the document. |

### Close

`Close` stops tracking a document and drops its text from memory, so a host that opens many documents, such
as one that applies language-server edits, does not keep them all until the store is disposed. `Discard` keeps
a document tracked, so a host closes it when done. `Close` writes nothing:

```csharp
DocumentCloseResult closed = store.Close(new DocumentCloseRequest(snapshot.Identity));
```

| Call and outcome | Meaning |
| --- | --- |
| `Close`: `Closed` | The store stopped tracking the document, and `Snapshot` is its state before the removal. |
| `Close`: `UnsavedChanges` | The document has unsaved changes and stays tracked, so the host saves or discards first. |
| `Close`: `OperationInProgress` | A save, reload, rename, save-as, delete, or folder operation holds the document. |

The stale-version, stale-instance, and not-found outcomes read as they do for `Replace`. A close runs under the
state lock and takes no disk gate, and it reports `OperationInProgress` while any operation holds the document's gate,
so it never removes a document from under an operation. A replacement that ran first has made the document dirty or
advanced its version, and the close reports `UnsavedChanges` or `StaleVersion` accordingly.

A close that gives up the unsaved text sets `DiscardUnsavedChanges` on the request, so the close-without-saving
flow takes one call and no edit can land between a `Discard` and the `Close`:

```csharp
DocumentCloseResult closed = store.Close(new DocumentCloseRequest(snapshot.Identity) { DiscardUnsavedChanges = true });
```

The close still checks the identity, so an edit that landed after the host read the snapshot reports `StaleVersion`
instead of dropping text the host never saw, and a document that an operation holds still reports
`OperationInProgress`. The coordinator of the views package takes the same request.

After a close, a request that carries the closed identity reports `DocumentNotFound`, and `OpenAsync` of the
path reads the file again as a new document with a new `DocumentKey`. The reload coordinator drops a file change
for the path, because the store tracks nothing at that path.

The store does not know the views of a document. A host with a view coordinator closes through
`CloseAsync`, which the [document views lifecycle guide](DocumentViewsLifecycleGuide.md#closing-documents)
describes. It refuses a document that has a view, and it finds the documents to close with `GetSnapshots` of
the reader, which lists every tracked document.

### Cancellation and disposal

Cancellation is observed before a file-system mutation starts, so a `Canceled` result means the file was not
written, moved, or deleted. A token canceled after a completed replacement reports `ReplacementStateUnknown`
rather than `Canceled`, because a completed write must not be reported as canceled.

Store operations are safe to call concurrently; the store does not capture the caller's context, so its
continuations may resume on the thread pool.

An operation that has already started when the store is disposed reports its `Canceled` outcome. That
includes a reload of a document with unsaved changes. Only a call made after disposal throws
`ObjectDisposedException`.

A reload of a document with unsaved changes holds the document's disk gate while it captures the stamp, so a
save, rename, save-as, or delete of that document reports `OperationInProgress` while the reload runs, and
the reload reports `OperationInProgress` while one of them is in flight. The stamp it compares is never one
that another operation is replacing.

### Read-side slice

`IDocumentReader` exposes the read-only surface, so a consumer that only inspects document state can depend on
a smaller contract than the full store. The store composes the reader with its logical-mutation and
disk-persistence members, which stay together because they share the store's version, disk gate, and conflict
state. The reader lists every tracked document with `GetSnapshots`. `GetSnapshotsUnderFolder` lists the
documents under one folder, and `TryGetSnapshot` returns one document by its `DocumentUri`, or by its `DocumentKey`, which a
rename and a save-as keep. The store checks arguments and disposal, then hands each member to an internal collaborator ([concurrency
guide](DocumentStoreConcurrencyGuide.md#store-collaborators)).

### Deletion policy

The store's delete members follow the policy on [`IDocumentFileSystem.DeleteAsync`](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/Documents/Nickelony.CodeKit.Documents/FileSystem/IDocumentFileSystem.cs).
A host that needs recoverable deletion (a trash folder or the Windows Shell recycle bin) supplies a
`DocumentFileSystemDecorator` instead. A file delete on a folder reports `DeleteFailed` with the
`IsDirectory` failure code, and a folder delete on a file reports `DeleteFailed` with `NotDirectory`.

## Optional architecture

No editor binding of `Nickelony.CodeKit.Editor` references the document store, so an editor-only host does not take
this package.

A host that also wants an editor view kept in sync with the store adds `Nickelony.CodeKit.Documents.Views`.
For AvalonEdit or AvaloniaEdit, it adds the `EditorDocumentView` of `Nickelony.CodeKit.Documents.Views.Wpf` or
`.Avalonia`. Another editor control derives its view from `DocumentTextViewBase`, which the [document views
guide](DocumentViewsGuide.md#an-editor-view) covers.

A host that runs its file operations with `Nickelony.Toolkit.FileOperations`, such as a file explorer built on
`Nickelony.Toolkit.TreeList.Files`, adds `Nickelony.CodeKit.Documents.Views.FileOperations`, so a rename or a
delete re-keys or closes the open documents, as the [file operations
guide](FileOperationsGuide.md#participants) describes. The [root
README](https://github.com/Nickelony/Toolkit/blob/main/README.md#package-notes-and-non-goals) states the
package boundary.
