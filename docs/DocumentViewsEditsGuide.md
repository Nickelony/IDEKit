# Language-server edits and mirroring

This page owns the edits that a language server asks a view to apply, and the mirroring of documents to a
language server; the [document views guide](DocumentViewsGuide.md) covers implementing a view.

## Language-server edits

A language server answers a rename or a code action with a `WorkspaceEdit` of line and character edits.
`WorkspaceEditApplier` applies it through the coordinator, so every attached view follows the change:

```csharp
var edits = new WorkspaceEditApplier(
    coordinator,
    new WorkspaceEditApplierOptions { OpenOptions = DocumentOpenOptions.Default with { CreateIfMissing = false } });

WorkspaceEditApplyResult result = await edits.ApplyAsync(edit);

if (!result.Succeeded)
    ShowStatus($"The edit did not apply: {result.Outcome}.");
```

A host that wants the user to see a rename before it applies shows a `RenamePreview`. `IRenameProvider` first
answers `PrepareRenameAsync` with a `RenamePreparationResult`, so the user learns that a position cannot be
renamed before typing a name:

- `Renameable` carries the range and the placeholder of the symbol, and the placeholder fills the prompt.
- `NotRenameable` carries the message of the language server when it gave one.
- `Unsupported` means the provider cannot prepare a rename, so the host prompts without a prefill.
- `Failed` means the provider got no answer, because the language server did not start, did not answer in
  time, or lost its connection.
- `Canceled` means the caller canceled the request.

`GetRenameEditsAsync` then answers a `RenameResult` the same way, so the host learns why there is no edit:

- `Edited` carries the `WorkspaceEdit`.
- `NothingToChange` means the server answered no edit, or one that the provider could not use.
- `Rejected` carries the message of the language server when it gave one, and has none for a blank name.
- `Unsupported` means the provider cannot rename in the document.
- `Failed` means the provider got no answer, and `Canceled` means the caller canceled the request.
- `FileOperationsWithheld` means the server's edit holds file operations that the host did not ask for, so the
  provider held the whole edit back.

`RenamePreviewBuilder.Build` then turns the edit of an `Edited` result, and the current text of
each document, into the `RenamePreview`:

```csharp
RenamePreparationResult symbol = await renames.PrepareRenameAsync(new RenamePreparationRequest(uri, text, caretOffset));

if (symbol.Outcome == RenamePreparationOutcome.NotRenameable)
    ShowStatus(symbol.Message ?? "There is nothing to rename here.");
else if (await renames.GetRenameEditsAsync(new RenameRequest(uri, text, caretOffset, newName)) is { Edit: { } edit })
{
    RenamePreview preview = RenamePreviewBuilder.Build(edit, documentUri => store.TryGetSnapshot(documentUri, out var snapshot) ? snapshot.Content : null);

    foreach (RenamePreviewDocument document in preview.Documents)
    {
        foreach (RenamePreviewEdit change in document.Edits)
            Console.WriteLine($"{document.DocumentUri}: {change.OriginalLine} -> {change.ResultLine}");
    }
}
```

A `RenamePreviewEdit` carries the replaced text, the replacement, the line it starts on, and that line with
the edit applied alone. A document whose text the `getDocumentText` callback cannot supply still lists its
edits, with `null` for the original text and the lines. A position outside the document's text is clamped to
the end of its line or of the document, so the original text is the part of the range that the document
holds. The preview applies nothing, so the applier below applies the edit once the user accepts it.

Use the applier when the documents live in the store. A host with no store applies the edits that name one
editor's document with `CodeEditorWorkspaceEditExtensions.ApplyDocumentEdits` of
`Nickelony.CodeKit.LanguageFeatures.Controllers.Editing`, called on the `CodeEditor` of the editor.

That call edits the one editor directly, and it skips the edits of every other document and every file
operation. It applies several steps that name the document as one batch. It checks no store version, so the
host must reject an edit that was computed for older text before it calls the method. Only the applier plans
every document of the edit against the store version, carries out the steps in order, reaches the documents
that no editor shows, and has every attached view follow the change.

`OpenOptions` opens a document that the store does not track. With `CreateIfMissing = false`, an edit that
names a missing file does not open it as a new empty document. An apply runs in four steps:

1. It opens each document the store does not track, when `OpenOptions` is set.
2. It has the views of each document publish their pending edits, so the edit addresses the text the user
   sees, and it records the version that each publication left.
3. It converts the edits against the snapshot the store holds now into one whole-content replacement per
   document the edit changes.
4. When the plan succeeded, it replaces the documents one at a time.

For an edit of text alone, the `WorkspaceEditPlan` that the result carries as `Plan` is all or nothing, and a plan
with an issue changes no document. An edit with file operations plans each run of text edits on its own and keeps
the steps before a refused run, as [File operations in an edit](#file-operations-in-an-edit) describes. Each
`WorkspaceEditPlanIssue` names a document and a `WorkspaceEditPlanIssueKind`:

| Kind | The document |
| --- | --- |
| `DocumentNotTracked` | is not tracked; when the apply tried to open it, `OpenResult` carries the failed open, and a document that is no `file` URI is never opened, so its issue has no `OpenResult`. |
| `InvalidRange` | has an edit whose range ends before it starts. |
| `EditsConflict` | has edits that overlap. |
| `PendingEditsNotPublished` | has a view that kept edits it could not publish, a conflict or a failed synchronization. |
| `DocumentChanged` | changed after its views published and before the plan, such as by a publication that typing scheduled, or has another store version than the edit states. |
| `ChangeInProgress` | is changed by an undo, a redo or another edit at this moment, as [Undoing an edit across files](#undoing-an-edit-across-files) describes. |

An edit states the version of the text it addresses in `TextDocumentEdit.Version`, as the store numbers it. By
default, the plan refuses a document whose store version differs, because the language server computed the
edit for older text, and its line and character positions would land in the wrong place. An edit that states
no version is planned against the text the document holds. `CheckDocumentVersions = false` makes the plan
ignore a stated version too.

The replacements are not atomic, and `Replacement` reports each document. Each one goes through the
coordinator's `ReplaceAsync`, so a document keeps the user's text in two cases:

- When the user typed after the plan and the publication reached the store, its replacement is stale.
- When the typing is still pending in a view, the replacement is blocked and the target is not applied, with
  `ViewHoldsPendingEdits`.

> [!WARNING]
> An apply can change some documents and then fail on the others, which `Outcome` reports as `PartiallyApplied`,
> so the host reads `Replacement` to learn which documents changed.

`ViewSynchronization` maps each document that the replacements reached or the views blocked to its view
synchronization, so a host sees a view that held edits or did not follow. In both cases, an earlier document
keeps its confirmed change. The [document store concurrency
guide](DocumentStoreConcurrencyGuide.md#the-document-change-set-applier) owns the replacement rules, from
version chaining to cancellation.

A replaced document that no view shows has its change in the store and nowhere a user sees it. The option
`SaveUnattachedDocuments`, off by default, makes the apply save each such document once all the
replacements of a run completed, so the change reaches the file. A replacement that is partial or canceled
saves nothing, because a file would hold half of an edit.

With the option set, the result lists the changed documents that no view shows as `NotSavedDocuments`, each
as the snapshot with its change, for the host to save through `SaveAsync` or to discard. It lists the
saved documents as `SavedDocuments`, each as the clean snapshot the save left. It reports a save
that did not write its file in `FailedSaves`, keyed by document, including a save that the token canceled.
A failed save leaves its document changed and unsaved, and it undoes no replacement and no other save. A
document that a view shows is never saved, because the user who sees it decides whether to save.

A canceled token never throws. A cancellation before the plan returns a plan with no target and no issue, and
a `Canceled` replacement result, so the host reads that no document changed. From the first replacement on, a
cancellation, a stop or a dispatcher that rejects a replacement ends the apply with a `Canceled` or
`PartiallyApplied` replacement result, and its failure keeps the exception, so the host learns which documents
changed. A stop or a disposal of the coordinator before the plan throws `ObjectDisposedException`, and no
document changed.

After an apply, the host saves the documents that no view shows, and then closes the documents that the
apply opened, because the apply leaves every document that its text steps opened tracked. `OpenedDocuments`
names those documents, including after a canceled or partial apply, and it never names a document that the
store tracked before the apply. A host therefore closes a document only when `OpenedDocuments` names it, and
it leaves the others to whatever else holds them. The [view lifecycle and concurrency
guide](DocumentViewsLifecycleGuide.md#closing-documents) describes closing documents.

The option `CloseSavedOpenedDocuments`, off by default, makes the apply do that close for the documents it saved. It
runs after the saves, so it needs `SaveUnattachedDocuments`, and it closes each document of `SavedDocuments` that
`OpenedDocuments` names. A document that the store tracked before the apply, one that a view shows, and one whose save
failed or that stayed unsaved is never closed. A close that did not happen, because another operation holds the
document (`OperationInProgress`), a view attached meanwhile or the token was canceled, leaves the document tracked, and
`NotClosedDocuments` lists it for the host to close again. `OpenedDocuments` still names every document
that the text steps opened, the closed ones included. A close is no part of `Outcome`, as a save is none.

```csharp
var edits = new WorkspaceEditApplier(
    coordinator,
    new WorkspaceEditApplierOptions
    {
        OpenOptions = openOptions,
        SaveUnattachedDocuments = true,
        CloseSavedOpenedDocuments = true,
    });

WorkspaceEditApplyResult result = await edits.ApplyAsync(edit);

foreach (DocumentUri documentUri in result.NotClosedDocuments)
    ShowStatus($"{documentUri} stays open: it could not be closed.");
```

### The verdict of an apply

`Outcome` of the result is the one verdict of an apply, and `Succeeded` is true only for `Applied`. The applier reads
the verdict from the detail members in the order an apply can end, so a host needs no other member to answer the
server or to tell the user:

| `Outcome` | What ended the apply |
| --- | --- |
| `Applied` | Every step completed: the documents hold the new text and each file operation ran. |
| `NotConfirmed` | The host declined an annotated edit, or no hook asked; `Confirmation` says which. Nothing changed. |
| `PlanRefused` | The plan of a run of text edits has an issue, which `Plan` lists, so that run changed no document. The steps before it of an edit with file operations stay applied. An edit with a `ChangeInProgress` issue changed nothing at all. |
| `ResourceOperationFailed` | A file operation failed; `Failure` is its failure, and the steps before it stay applied. |
| `PartiallyApplied` | A replacement was not applied, or the token was canceled after a change; `Failure` says why, and `Replacement` lists the documents that changed. |
| `Canceled` | The token was canceled before the apply changed any document or file; `Failure` says where. |

The saves that `SaveUnattachedDocuments` runs are no part of the verdict: `FailedSaves` and `NotSavedDocuments` report
them, and `NotClosedDocuments` reports the closes after them. A host that switches over `Outcome` keeps a default
branch, because the set can grow, and counts a member it does not know as not applied.

### File operations in an edit

An edit whose `WorkspaceEdit.Changes` lists a `CreateFile`, `RenameFile` or `DeleteFile` applies its steps in
the order of the list. A run of text edits is planned and replaced as above, and each file operation runs on
its own through the coordinator, so the store and every attached view follow it. The first step that fails
ends the apply and keeps the steps before it. That is the `abort` failure handling that a provider advertises
to a server. The provider returns such an edit only when
`LanguageServerFeatureProviderOptions.ApplyResourceOperations` is set.

| Step | What the applier does |
| --- | --- |
| `CreateFile` | writes an empty file, so a later text edit of the new file applies; an existing file is emptied with `Overwrite`, left alone with `IgnoreIfExists`, and otherwise fails the step. |
| `RenameFile` | moves the file or folder and rebases the tracked documents and their views; an existing destination file is replaced with `Overwrite`, left alone with `IgnoreIfExists`, and otherwise fails the step. |
| `DeleteFile` | removes the file and closes its views; a folder needs `Recursive`, and a missing target is skipped with `IgnoreIfNotExists`. |

A step reads the files through the store, so it opens them first, with `OpenOptions` when it is set. A file
the store cannot load as text fails its step, and so does a file whose view holds edits the store lacks. A
file that another program creates while a create without `Overwrite` runs counts as an existing one and keeps its
text, and a file that an overwrite cannot write keeps its text in the document too. A
create or a rename makes the missing folders above its target. A text edit after a rename names the new URI,
as the server sends it. A step closes the documents it opened once its file is written or moved. So
`OpenedDocuments` lists the documents of the text steps alone, and a later open of a file the edit touched
reads the file again.

`ResourceOperations` of the result lists each step that ran, in order, as a `ResourceOperationResult` whose
`ResourceOperationOutcome` is `Applied`, `Ignored` or `Failed`, with the failure of a failed one. The failed step is the last. For an
edit with file operations, `Plan` and `Replacement` cover the runs of text edits that were planned and
applied, so a plan with an issue can come with the replacement of the steps before it. An edit of file
operations alone reports a completed replacement of no document.

### Edits that need confirmation

A server can annotate a change with a label, a description and a request that the user confirm it first. An
edit with such an annotation goes to `WorkspaceEditApplierOptions.ConfirmAnnotatedEditAsync` before the
applier opens, publishes or changes anything. The hook gets the annotated changes as `ChangeAnnotationGroup`
values, one per label with the documents it touches. It answers `true` to apply the whole edit, or `false` to
leave every document and file as it is:

```csharp
var edits = new WorkspaceEditApplier(
    coordinator,
    new WorkspaceEditApplierOptions
    {
        ConfirmAnnotatedEditAsync = (groups, cancellationToken) => ShowChangesAsync(groups, cancellationToken),
    });

WorkspaceEditApplyResult result = await edits.ApplyAsync(edit);
// result.Confirmation: NotRequired, Accepted, Declined, NoHook or Canceled.
// result.Outcome: NotConfirmed after a Declined or a NoHook, and Canceled after a Canceled.
```

The `Confirmation` of the result is a `WorkspaceEditConfirmationOutcome`:

| `Confirmation` | What happened |
| --- | --- |
| `NotRequired` | No annotation of the edit asks for confirmation, so the hook was not asked. |
| `Accepted` | The hook answered `true`, and the apply went on. |
| `Declined` | The hook answered `false`, so no document and no file changed. |
| `NoHook` | An annotation asks for confirmation and the applier has no hook, so it refused the edit. |
| `Canceled` | The token was canceled before the hook answered, so no document and no file changed. |

A declined edit, and one with no hook to ask, comes back with a plan that names nothing, with no `Replacement`
and no file operation, and `Outcome` is `NotConfirmed`. A host that reports the outcome to a server counts an edit as
applied only when `Succeeded` is true: an accepted edit can still have a refused plan.

The hook runs on the thread that called `ApplyAsync`, before the apply first awaits, so it can show a window. Two
applies running at once can ask at once, because the applier does not serialize the hook, so the hook must be
reentrant. An exception of the hook ends the apply with that exception, and no document changed.

A host that sets the hook also sets `LanguageServerFeatureProviderOptions.ConfirmAnnotatedEdits`, which tells
the server that annotations are welcome (the [provider framework guide](ProviderGuide.md#options)). A refused
edit records no undo step.

### Undoing an edit across files

An applier whose options carry a `DocumentHistoryTracker` in `Histories` records the edit in the [undo
histories](UndoGuide.md) of the files it changes, as one group, so a rename across files undoes and redoes as
one step.

```csharp
var histories = new DocumentHistoryTracker(coordinator);
var applier = new WorkspaceEditApplier(coordinator, new WorkspaceEditApplierOptions { OpenOptions = openOptions, Histories = histories });

await applier.ApplyAsync(renameEdit);

UndoResult undone = await histories.UndoAsync(histories.GetOrCreateHistory(DocumentUri.FromLocalPath(path)));
// undone.Outcome: Applied, or Refused with the step that was made over the edit.
```

A command run opens a group through the `BeginUndoGroup` of its `CommandRunnerOptions`, and the apply joins
that group. An apply with no group open in its flow opens one named `UndoDescription`, which is
`Workspace edit` by default. The step belongs to the author that `WorkspaceEditApplierOptions.ResolveAuthor`
names, so an apply inside the group of another author is a step of its own. A host with [several
authors](UndoAuthorsGuide.md#several-authors) passes the function that it gives to its undo commands.

- **A recorder carries the document of a view.** The replacement refreshes the view, so the recorder of the
  view records the change as a mirror entry of the group. An undo of that entry plays the engine groups back
  and restores the caret and the selection.
- **One entry carries the other files.** The text of a file that no recording view shows, a created file, a
  renamed file or folder, and a deleted text file are kept in one entry. Its check answers blocked when a file is not
  as the edit left it: typed in, saved with other text, deleted or created again since. The text of a document that was
  renamed or saved as another file since then changes under its new name. A file that the edit itself created or renamed
  has to have the name that the edit gave it, so the undo is blocked while it has another one.
- **A folder that the edit made for a file goes with it.** The undo deletes such a folder when nothing is left in it. A
  folder that holds something else stays and blocks nothing, and the redo uses it.
- **A command can edit files and move them in one step.** The checks of a step all run before its first change does, so
  each one takes the files as the changes before it will leave them, whether another edit or an operation of
  [`FileOperationService`](FileOperationsGuide.md#undo) makes those changes.
- **The group spans every file it changed.** The entry that carries the other files spans their histories, so
  typing in any of those files lands above the group, and the undo of the edit is refused until that typing is
  undone. `UndoResult.BlockingStep` names the step in the way and its history. Those files are one change, so
  `UndoHereOnlyAsync` is refused for them, but it still undoes the part of a document that a recording view shows.
- **The undo runs newest change first, and the redo runs in the order of the edit.** The undo restores text,
  moves renamed files and folders back, deletes created files, and writes a deleted file again. A document
  that the apply wrote to its file is written again, and so is one that the store did not track before the run, because
  nobody else could save it. The run closes the documents it opened to read when it leaves them clean and shown by no view.
- **A deleted text file comes back.** The entry keeps its text up to
  `WorkspaceEditApplierOptions.MaxKeptContentBytes`, one megabyte by default, and so it does for a file that a
  rename replaced. A file above the limit and a deleted folder record a barrier in the histories of the files
  that went, because no undo can bring their content back, and those histories end there.
- **A file that cannot change blocks the step before anything ran.** A file that another program holds, one
  that this process may not change and a read-only file whose text would be written back are such files. A folder that
  this process may not change blocks the step too when a file goes back to it or is written there again.
- **Each change expects the text that the one before it left.** An edit can change, rename and delete one
  file, and its undo and its redo compare the file with the first text that they will find. Each change looks
  again when it runs, so a text that another program wrote meanwhile stays.
- **A change that fails takes back the ones before it.** The undo or the redo is then refused with all files
  as they were, so a step that met a full disk runs once there is space again. A change of an open document of
  the edit does the same while the undo of the other files runs, because the undo of that document would then
  be refused after the files had changed. Views that closed with a deleted file stay closed. The run fails
  with a barrier only when a change before it cannot be taken back either, because the files are then in no
  state that an entry describes.
- **A cancellation counts before the first change only.** The entry checks the token once, and the changes
  after it run to their end, because files that a canceled run left half changed match no step.
- **The open documents undo after the other files and redo before them, one by one.** When one of them or a
  file cannot follow, such as for a key that the user presses while the undo runs or for a disk that is full
  at that moment, what ran before it runs back. The step then stays with all documents and files as they were,
  and the typed text stays too.
- **Three things can still leave an edit half undone or half redone.** A disk that keeps failing stops the way
  back too. The run then fails with a barrier, and text that the edit moved from one file to another can be in
  neither. An edit that changes an open document before and after a file operation takes several steps back in
  it, and a key that lands there between two of them fails the run with a barrier too. The end of the process
  in the middle of a run leaves the files as they are at that moment, and no step remembers them.
- **A tab can open or close while an edit runs.** A change that no recorder took belongs to the edit. When a
  file opens before the edit ended, the edit records what it did so far, so typing in the new tab lies above
  it. A file that opens in the moment in which the edit renames it can leave its older steps with a history of
  their own. No text is lost, but their undo is refused because the file is away, and `UndoHistory.Discard`
  gives them up.
- **A key can land right before the text of an edit reaches the window.** The view in a window with a UI
  thread of its own then takes the change in with the typing that it publishes next. The recorder records it
  as a step of that document, outside the step of the edit.
- **Two changes of one file never run at the same time.** From its confirmation to its end, an edit holds the
  histories of all files that it names. An undo or a redo there is refused meanwhile. An edit that finds one
  of its files held by an undo, a redo, another edit or the open group of another author changes nothing and
  does not wait. Its `Outcome` is `PlanRefused`, with a `ChangeInProgress` issue for each held file. The host
  asks the language server again or applies the edit once more after the `Changed` event of the history. A
  file that only a file operation of the edit names counts when it has a history.

The [undo history integration design](UndoHistoryIntegrationDesign.md#6-files-and-workspace-edits) records the
reasons.

## Mirroring documents to a language server

A language server tracks each document once, while a host can show one document in several views. The
coordinator's `AttachedDocumentChanged` event therefore reports documents, not views. Its
`AttachedDocumentChangedEventArgs` carry the `Snapshot` of the document and an `AttachedDocumentChangeKind`:

| Kind | Raised when |
| --- | --- |
| `Opened` | The first view of the document attaches. |
| `ContentChanged` | An operation changes the text or the file format of the document, such as a publication, a reload, a discard or a new encoding. |
| `Renamed` | A rename, a save-as or a folder rename gives the document another URI; `OldDocumentUri` names the old one, and the snapshot carries the current text, which can be new. |
| `Saved` | A save, or a conflict resolution in favor of the editor text, writes the text of the document to its file; a save of a document without unsaved changes writes nothing and raises none, and a save-as raises `Renamed` and no `Saved`. |
| `Closed` | The last view of the document detaches, or a delete or a stop closes it. |
| `Edited` | The user changes the text of a view that holds its edits back, as `IDocumentPublishingView.Edited` reports; the snapshot is the store's, which does not carry the edit yet. |

The coordinator raises each change on its dispatcher, one at a time and in the order the operations made them.
`AttachedDocuments` holds the newest snapshot of each document that has a view. When the dispatcher serializes
its actions, an operation raises its changes before it completes, unless it runs inside a handler. Otherwise,
the raise that is already running delivers them, possibly after the operation completed. It runs in the flow
of another operation then, so a handler cannot tell from `UndoTracker.RunningEntry` whether an undo made the
change.

A handler fault never changes the outcome of an operation, and it never costs another handler a change. The
coordinator posts the fault to the dispatcher, where it is rethrown for the toolkit's unhandled-exception
handler.

`DocumentSynchronizer` turns the changes into the calls of an `IDocumentSynchronizationTarget`, which every
language-server provider is:

```csharp
using var luaMirror = new DocumentSynchronizer(
    coordinator,
    luaServer,
    includes: documentUri => documentUri.LocalPath?.EndsWith(".lua", StringComparison.OrdinalIgnoreCase) == true);
```

- The target holds one copy of a document however many views show it, so closing one of two views keeps it
  open.
- The synchronizer calls the target on the dispatcher thread of the coordinator, one call at a time for each document
  and in order, so a target returns quickly and does not block. A target that serves a UI thread gets its calls there.
- A rename between two included URIs renames the document on the target, a rename to an excluded URI closes
  it, and a rename back to an included URI opens it.
- A save that writes the file calls `MarkDocumentSaved` on the target after the update that carries the saved
  text, and a save of a document without unsaved changes calls nothing. A host that writes a file another
  way than a save calls `MarkDocumentSaved` itself.
- A save-as raises no `Saved`: the target receives a rename, so a server learns of the written file as a
  rename and gets no `textDocument/didSave`.
- The constructor opens the documents that already have a view, and `Dispose` closes every document the
  synchronizer opened, so a host that swaps servers disposes the old synchronizer before the old server.
- The target receives the text the store holds, so typed text that a view holds back reaches it when the view
  publishes. A language-feature request carries the editor text, and the provider synchronizes it first.
- The target also receives the store version of each text. A language-server provider returns that version as
  `TextDocumentEdit.Version` on a rename or code action edit that the server computed for that text.
- The semantic tokens that the server computed for a text carry the same version. An editor that carries those
  tokens through its typing maps the store version to the version of its change tracker, as the [semantic
  tokens section](EditorLanguageFeaturesDecorationsGuide.md#semantic-tokens) describes.
- A text that a request synchronized before the store held it, such as typing a view holds back, has no store
  version until the view publishes the same text.
- An edit that the server asks the host to apply has no store version either, so the
  [applier](#language-server-edits) plans those against the text the document holds.
- Create and dispose the synchronizer on the dispatcher thread, because it handles the changes there.

A host that mirrors the documents to something else, such as a search index, subscribes first and then reads
`AttachedDocuments`, so a document that opens in between is not missed. A snapshot can repeat a change that
the event raises later, so the host keeps the newest version of each document:

```csharp
coordinator.AttachedDocumentChanged += (_, e) => index.Upsert(e.Snapshot);

foreach (DocumentSnapshot snapshot in coordinator.AttachedDocuments)
    index.Upsert(snapshot);
```
