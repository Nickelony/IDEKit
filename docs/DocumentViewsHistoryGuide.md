# Undo, review and autosave

This page owns undo and redo of a document, the review of a change, and autosave with drafts; the [document
views guide](DocumentViewsGuide.md) covers implementing a view.

## Undo and redo of a document

`DocumentHistoryTracker` of the `Nickelony.CodeKit.Documents.Views.History` namespace keeps one [undo
history](UndoGuide.md) for each document that a view shows, under the URI of the document, in an `UndoTracker`
that the other contexts of the host join. `EditorUndoRecorder` of `Nickelony.CodeKit.Documents.Views.Wpf` and
`Nickelony.CodeKit.Documents.Views.Avalonia` mirrors the undo stack of one editor into that history, so
typing, a replacement from the store and a command sit in one order.

```csharp
var histories = new DocumentHistoryTracker(coordinator);
UndoHistory explorer = histories.UndoTracker.CreateHistory("explorer");

// Once the view is attached to its document:
var recorder = new EditorUndoRecorder(view, histories);

// A menu item or a command undoes the history of the document, after the views published what they hold back:
UndoResult undone = await histories.UndoAsync(recorder.History);
```

An undo in another way publishes first too: `PublishAsync(history)` has the views publish what they hold back,
and `history.ForAuthor(author).UndoAsync()` then finds all typing. The undo commands of
[`Nickelony.Toolkit.Undo.Commands`](UndoGuide.md#the-command-bridge) take it as
`UndoCommandOptions.PrepareAsync`, and `HasPendingChanges(history)` as the option of the same name, so a key,
a menu item and `UndoAsync` give the same answer:

```csharp
var undoCommands = new UndoCommandSet(
    histories.UndoTracker,
    new UndoCommandOptions
    {
        Dispatcher = dispatcher,
        PrepareAsync = histories.PublishAsync,
        HasPendingChanges = histories.HasPendingChanges,
    }
);

// The history learns of held-back typing when it is published, so the tracker tells of it before that.
histories.PendingChangesChanged += (_, _) => undoCommands.RaiseCommandStateChanged();
```

`HasPendingChanges` counts typing that the history has no step of yet. The view that records the document has
its typing in the history at once, and typing in a conflict waits for the host, so neither counts. While the
answer is true, the undo is offered and the redo is not, because the typing is the next step and ends the redo
list.

All of them go on in the synchronization context of the caller once the views published, so an entry without a
dispatcher runs on the thread that asked for the undo, also when a view belongs to the thread of another window.

- **The engine keeps recording.** It restores the caret and the selection, and the recorder pushes a marker
  into the group of every update and records one entry for it. An undo or a redo of the entry plays the engine
  groups that hold the markers, then waits until the store and the other views hold the new text.
- **A run of typed characters is one step.** A single character typed or deleted within
  `EditorUndoRecorderOptions.TypingMergeWindow` of the character before it joins that step. The default window
  is one second, and a window of zero records every character. A save, an undo, a redo, a barrier and a
  command seal the step.
- **The gesture goes to the history.** The recorder replaces the undo and redo bindings of the editor, so a
  key, a menu item and `TextEditor.Undo()` reach `DocumentHistoryTracker.UndoAsync`. The routed command
  returns before the run ends, and the result reaches the host through `UndoTracker.RunCompleted`.
- **The recorder can follow one author.** `EditorUndoRecorderOptions.ResolveAuthor` names whoever works in the
  editor. The changes of the editor then belong to that author, and the gesture undoes and redoes the steps of
  that author. A host with [several authors](UndoAuthorsGuide.md#several-authors) passes the function that it
  gives to `UndoCommandOptions`, so a key and a menu item act on the same step.
- **Typing belongs to whoever typed it.** A view that holds text back notes the author and the open group as
  the text changes, whoever publishes it later. A save, a workspace edit or another command that publishes
  inside its own group therefore leaves that typing a step of its own, and so does an undo that starts in
  another document. A recorder of the host asks `IsTakingTyping` of the lease when it leaves out what a
  running undo changes.
- **Two who type into one held-back text have a step each.** The view publishes the text that the first one
  left, then the text of the second one. When it cannot do that, because the document changed meanwhile or an
  earlier publication is still in flight, the typing is one step of whoever typed last. That also holds for a
  view that implements `IDocumentPublishingView` without `DocumentTextViewBase`.
- **One recorder records a document.** The first recorder of a document holds the recording, and the typing in
  another view of the document is recorded when the store refreshes the recording view with it. The other
  recorders only route the gestures, and the next in line takes the recording over when the first is disposed.
  When the recording passes to a recorder, the typing that its view has not published becomes a text entry,
  which undoes through the store. Two windows with a UI thread each can miss one publication when both publish
  in the same moment. Views that hold typing back do that whenever a save, an undo or an edit asks them to,
  however long before the text was typed. The view that lacks the text of the other one takes it over with its
  next edit or save, which also frees an undo that is refused until then, and nothing is overwritten.
- **An entry degrades to a text entry.** A text entry puts the text before or after back through the store. An
  entry degrades when the engine cannot play its group:
  - The editor replaced or cleared its undo stack.
  - A replacement of the store pushed a group into the stack.
  - The recorder was disposed.
  - A step that left the history and kept the older ones, such as an obsolete one, sits above the entry in the
    engine stack.
- **A continued update extends the step of its group.** An update that the editor continued into the group
  before it, as a paste reindent does, extends that step and adds none.
- **A save or a later step between two updates makes both text entries.** The update and its step each take
  one press, and every earlier entry of the recorder becomes a text entry with them, so those steps lose the
  caret restore too. The check of such an entry is blocked once the text is not what the step left.
- **A view without an editor engine needs no entry class.** A string table or a property grid joins with
  `JoinRecording`, which returns a `DocumentRecordingLease`. While `IsRecording` of the lease is true, the
  view passes each change to `Record` with an entry of `CreateTextEntry`, and it disposes the lease when it
  closes. Such an entry checks the text and follows a rename, and the document undoes without the view too.
- **A document that the store does not track is undone through its file.** The entry opens the file, writes
  and saves the other text, and closes it again. This applies to a file that the host closed after its
  tab closed.
- **A step waits while its file is gone.** The undo of a delete and the redo of a creation can bring the file
  back, so the undo or the redo of a text is refused until then, and the step stays. For a file that never
  comes back, `UndoHistory.Discard` gives up a step that is to be undone, and `UndoHereOnlyAsync` first takes
  back [what the step did in the other documents](UndoAuthorsGuide.md#several-histories). A step that waits
  for a redo goes with the next change at its place. A closed document that never had a file cannot come back,
  so its step leaves.
- **An entry of the host can stand in a step with text entries.** The checks of a step all run before its first
  entry does, so a text entry has to know which text the entries before it will leave. A host whose own entry changes the
  text of a document implements [`IForeseeableFileChange`](LocalPathsGuide.md#what-a-step-will-leave) on it and
  answers with `DocumentHistoryTracker.ForeseeText`.
- **Code that bypasses the history ends it.** A call of `UndoStack.Undo()` or `ClearAll()` on the engine
  records a barrier that names it, and an editor that shows another document does the same unless the text
  matches. When the engine replaces the undo stack, the entries of the recorder become text entries without a
  barrier, because the engine clears the old stack when it replaces it, so the entries cannot play their
  groups.
- **The history follows the document.** A rename and a save-as move it to the new URI, and its entries with it: an undo
  changes the document under the name that it has now, and never the file that a save-as left behind or another file
  that took the old name. A file that no document is open for moves with its history too, whether the coordinator or
  `DocumentWritableFileTreeFileSystem` renames it or a folder above it. A host that moves such a file itself calls
  `ReportMove` of the coordinator right after the move, because nobody can tell a move of another program from a delete
  and a new file. A history whose file is gone when another file moves to its place changes nothing there.
- **The saved point follows the store.** A save, a save-as, a reload from disk or a discard marks the saved
  point of the history, because the store reports the document clean with the text of its file. When a person
  typed on while the file was written, the history has unsaved changes until the next save, because the file
  lacks that typing. An undo while the file is written does the same. A point of an earlier text stays while
  the file still holds that text, such as after a rename while a view holds typing back. A save of a document
  without unsaved changes writes nothing, but it brings back a point that a barrier took. A text that an undo
  puts back marks none, because the history knows whether that state is the saved one. A view on another UI
  thread answers a moment after the save. The history is free meanwhile, and an edit that lands before the
  answer leaves it with unsaved changes until the next save. The
  `UndoHistory.DisplayName` is the name of the file, which the message of a refused undo then shows. The last
  view that closes drops the entries that sit on it alone, with `ClearOwnEntries`. A step that spans several
  histories stays with its history when all of its entries [check the
  content](UndoAuthorsGuide.md#entries-that-check-the-content), as text entries and workspace edits do. An
  entry of the host in such a step has to declare `ChecksContent`, or the step can leave every history that it
  is on. A document that opens again with other text than it closed with gets a barrier in its history, unless
  an edit or an undo of the same histories changed it.
- **An undo can close a document under its tab.** The undo of a created file and the redo of a delete remove
  the file and close its document, although a view shows it. `AttachedDocumentChanged` then reports `Closed`,
  and the host closes the tab, because what a user types there reaches no document.

## Reviewing a change

The user decides hunk by hunk what a change does to one or more documents. `ChangeReviewSession` of the
`Nickelony.CodeKit.Documents.Views.Review` namespace keeps that decision for two kinds of change. A
**proposal** is the new text of a document that an agent or an outside tool puts forward, and nothing changes
until the user accepts a hunk. An **applied change** is a change the document holds already, such as a write
of another program to its file, and nothing changes until the user rejects a hunk. Accepting always means the
document holds the lines of the after text, and rejecting means it holds the lines of the before text:

```csharp
ChangeReviewStartResult started = await ChangeReviewSession.StartAsync(
    coordinator,
    [new ChangeProposal(DocumentUri.FromLocalPath(path), proposedText)]);

if (!started.Succeeded)
    return; // started.Outcome says why: DocumentNotTracked, NoView, Blocked or Canceled.

using ChangeReviewSession review = started.Session;

ChangeReviewDocument document = review.Documents[0];

await review.AcceptHunkAsync(document.DocumentUri, document.Diff.Hunks[0]); // the document takes this hunk
await review.RejectAllAsync();                                             // the proposal drops the rest
```

- **The documents must be open.** A hunk that lands in a document nobody sees would change it unseen, so
  `StartAsync` and `StartAppliedAsync` refuse such documents through their `ChangeReviewStartResult`, whose
  `ChangeReviewStartOutcome` is `DocumentNotTracked` when the store tracks no such document, `NoView` when no view
  shows it, `Blocked` when a view of a document holds edits it cannot publish or a conflict, and `Canceled` when
  the token is canceled. Every later action of the session reports its state the same way. Only an empty list and a
  document named twice throw `ArgumentException`.
- **The pending hunks are the diff of the before text against the after text.** `ChangeReviewDocument.Diff`
  lists them, `BeforeText` and `AfterText` are its two sides, `IsApplied` says which of the two the document
  holds, and `AcceptedHunkCount` and `RejectedHunkCount` count the hunks the user accepted and rejected.
- **A proposal replaces the document when the user accepts.** The document becomes its current text plus the
  hunk, so every view follows and an editor records one undo step. Rejecting touches no document, and
  `AcceptAllAsync` replaces each document once.
- **An applied change replaces the document when the user rejects.** The document gets the earlier lines of
  the hunk in one replacement, so an editor records one undo step and the document has unsaved changes.
  Accepting touches no document, and `RejectAllAsync` replaces each document once with its text before the
  change.
- **A hunk is found by its line runs.** A hunk that another component computed with the same options names the
  same pending hunk, because the match compares the line runs of both sides. A hunk that is not pending is
  `HunkNotFound`.
- **A document that changed meanwhile is diffed again.** Every action has the views publish their edits and
  compares the store's text with the text the review addressed. When they differ, because the user typed or
  undid a decision, the review takes the new text as its current and original text. The action does nothing
  and reports `Rebased`, and the user decides on the new hunks.
- **A change that the review did not make needs a refresh.** `ReviewedDocumentChanged` tells the host to call
  `RefreshAsync`. After that refresh, a decision that changed the document and that the user undid in the
  editor is pending again, so `AcceptedHunkCount` and `RejectedHunkCount` do not count it.
- **Typing carries into the other side of the change.** The review merges the typed text into the proposal, or
  into the text before an applied change, with `ThreeWayMerger` of `Nickelony.Toolkit.TextDiff`, against the
  text it last diffed. A hunk therefore never removes a line the user typed, and `AcceptAllAsync` and
  `RejectAllAsync` keep it.
- **Typing and a change on the same lines keep both.** Where they touch the same lines, the document keeps the
  typed lines, and the hunk adds the lines of the other side after them, so the user decides about the second
  version. A proposal that deletes lines the user edited loses that hunk.
- **A renamed document stays in the review, and a closed document leaves it.** The session finds a renamed
  document by its key and names it by its new URI. The action that notices a closed document skips it and lets
  the other documents take the action, and it reports `DocumentClosed` with the URI. `Documents` does not list
  that document. `ReviewedDocumentChanged` also fires for a rename and a close, so a host calls
  `RefreshAsync`.
- **`RestoreAsync` takes the decisions that changed the documents back.** It gives each document the text it
  held when the review started or last diffed it again, in one replacement, so those hunks are pending again
  and the other decisions stay. A document that changed after the last action keeps its text, and the call
  reports `Rebased`.
- **Disposing ends the waiting actions.** The action that runs finishes, and an action that waits behind it
  throws `ObjectDisposedException`, so a host that disposes the session on `Resolved` leaves no call pending.

### An outside write to an open document

The file of an open document that has no unsaved changes reloads at once when another program writes it. A
host that sets `ReportReloadedAsync` of the `DocumentViewReloadReportHooks` it passes to
`DocumentViewReloadHooksFactory.Create` receives the snapshot before and the snapshot after each reload that
changed the text, and starts the review from it:

```csharp
// One review per document, keyed by the identity policy of the store.
DocumentUriComparer identity = coordinator.Documents.Options.IdentityPolicy.Comparer;
var reviews = new Dictionary<DocumentUri, ChangeReviewSession?>(identity);

FileReloadHooks<DocumentConflictResolutionMode?> hooks = DocumentViewReloadHooksFactory.Create(
    coordinator,
    dispatcher,
    decideConflictAsync,
    new DocumentViewReloadReportHooks
    {
        ReportReloadedAsync = async (before, after, cancellationToken) =>
        {
            // The key is taken before the first await, so a second write that arrives meanwhile starts nothing.
            if (!reviews.TryAdd(after.DocumentUri, null))
                return;

            ChangeReviewStartResult started = await ChangeReviewSession.StartAppliedAsync(
                coordinator,
                [new AppliedChange(after.DocumentUri, before.Content)],
                cancellationToken);

            if (started.Session is null)
            {
                reviews.Remove(after.DocumentUri);
                ShowStatus($"{after.DocumentUri} changed on disk, and the change cannot be reviewed: {started.Outcome}");
            }
            else
            {
                reviews[after.DocumentUri] = started.Session;
            }
        },
    });
```

- **The review starts after every view follows the file.** The callback runs on the dispatcher thread, and the
  reload pass waits for it. So the callback starts the review and returns, and the user decides later.
- **A document with unsaved changes keeps the conflict path.** The reload reports a conflict instead of
  replacing the text, so no review starts.
- **A second write extends the review.** The session sees the new text of the document, diffs it again against
  the text before the first write, and the user decides on the combined change. The callback starts a review
  only for a document that has none, because a second session over one document would compete with the first.
- **A fault of the callback does not fail the reload.** The reload has succeeded by then, so the hooks post
  the fault to the dispatcher, where the unhandled-exception handler sees it, and the files that wait behind
  it still reload. A start that cannot succeed, such as a document that closed meanwhile, ends through its result,
  which the callback reads.

### Showing a review

`ChangeReviewPanel` of `Nickelony.CodeKit.Documents.Views.Wpf` and
`Nickelony.CodeKit.Documents.Views.Avalonia` shows a session in a [diff
view](EditorProblemsAndDiffGuide.md#diff-view): the text before the change on the original side and the text
after it on the modified side, with the stage icon of a hunk accepting it and the revert icon rejecting it. A
host that closes its window when the user decided everything listens to `Resolved`, which the panel raises once when
the review turns resolved, whatever settled the last hunk.

The panel follows every change of the session, so a decision made through an inline presenter or a command
shows in the panel too and counts for `Resolved` as a decision of the panel does. A click on a hunk of texts that
the session has left behind decides nothing and shows the review again.

The panel is a lookless control, so its default template names the parts `PART_AcceptAll`, `PART_RejectAll`,
`PART_Restore`, `PART_Previous`, `PART_Next`, `PART_DocumentList` and `PART_DiffHost`, and `StatusText` and
`HasSeveralDocuments` are the properties that a template binds or triggers on. Its colors are the keys of
`DocumentViewsResourceKeys`, and the [theming guide](ThemingGuide.md) says how a host includes the theme and
overrides a key. The tints and icons of the diff, and of an inline presenter, are the `DiffPanel` keys of
`EditorResourceKeys`, so one override colors both.

A host that translates the panel assigns `ChangeReviewPanel.Labels`, a `ChangeReviewLabels` record that holds the
captions of the buttons, the status sentences, the format of a failure and the automation name. A status sentence
that follows an action takes the sentence of the review itself as `{0}`, and a change of `Labels` words the status
and the restore button again while the panel is shown:

```csharp
panel.Labels = ChangeReviewLabels.Default with
{
    AcceptAllCaption = localizer["Review.AcceptAll"],
    PendingChangesFormat = localizer.GetPluralText("Review.PendingChanges"), // "{0} changes to review" in English
    PendingFilesFormat = localizer.GetPluralText("Review.PendingFiles"),     // "in {0} files" in English
};
```

The status sentence of pending changes counts two things, so `PendingChangesFormat` and `PendingFilesFormat` are plural
texts of their own, and `PendingSummaryFormat` joins their results as `{0} {1}.`, so each count takes the form of its
own number.

`InlineReviewPresenter` of the same packages shows one document of a session inside the editor that holds it,
so the user decides in the text itself:

```csharp
using var presenter = new InlineReviewPresenter(editor, documentUri, review);

presenter.Resolved += (_, _) => review.Dispose(); // every hunk is decided
```

- **The editor keeps its text, its caret and its undo history.** The lines of a hunk that the editor holds are
  tinted, and the lines that it does not hold stand next to them as a read-only block that no caret or selection
  enters.
- **Which lines the editor holds follows the kind of change.** An applied change leaves the added lines in the
  editor and shows the removed lines in the block. A proposal leaves the lines it would replace in the editor
  and shows the proposed lines in the block after them, or below the last line when nothing follows.
- **A gutter offers an accept icon and a reject icon at the first line of each hunk.** A click runs
  `AcceptHunkAsync` or `RejectHunkAsync` of the session, so the document changes in one undo step of every
  view, and `ReviewActionCompleted` reports how the action ended. A host that decides without a click calls
  the session.
- **Typing hides the marks until the session diffs the new text.** A mark names a line number, so the
  presenter clears every mark at the first edit. Once typing pauses, it asks the session to look at the
  document. The session publishes the edit of a view that publishes only on request, and the presenter draws
  the hunks again when the session answers `Rebased`.
- **A rename keeps the marks.** The presenter finds its document again with
  `ChangeReviewSession.TryGetCurrent`, which matches the `DocumentKey` that a rename keeps, so the marks stay
  once the session names the document by its new URI.
- **A second editor of the document needs a presenter of its own.** Every presenter follows
  `ChangeReviewSession.DocumentsChanged`, so a decision made through one editor updates the marks of the
  others.
- **Accept all and reject all belong to the session.** `AcceptAllAsync` and `RejectAllAsync` settle every
  document of the review, and each presenter shows the result.

## Autosave and drafts

Two collaborators in the `Nickelony.CodeKit.Documents.Views.Autosave` and
`Nickelony.CodeKit.Documents.Views.Drafts` namespaces protect typing that a host has not saved. They are
independent: autosave writes the files, and a draft keeps the text apart from the file, so a host that never
autosaves still keeps its typing across a crash, except the typing of the last `WriteDelay`. Both react to a
change of the store that leaves a document with unsaved text, and to the edits that a view holds back and
announces through its `Edited` event, which [publishing held-back
edits](DocumentViewsLifecycleGuide.md#publishing-held-back-edits) describes.

`DocumentAutosaver` saves every document with a file and unsaved changes, as the user's save does: the views
publish first, then the document saves against the stamp it was read at.

```csharp
using var autosaver = new DocumentAutosaver(
    coordinator,
    dispatcher,
    new DocumentAutosaveOptions { SaveOnFocusLoss = true, IdleDelay = TimeSpan.FromSeconds(5) });

autosaver.Autosaved += (_, e) => statusBar.Show($"Saved {e.Result.Saved.Count} files");

window.Deactivated += (_, _) => autosaver.HandleFocusLost();

// Before a close:
DocumentAutosaveResult result = await autosaver.SaveAllAsync();
bool mayClose = result.NotSaved.Count == 0;
```

- **The file wins a conflict.** A document whose file changed since it was read is not written, by this save
  or by any later one, until the host resolves the conflict. It is listed in `NotSaved` as `SaveFailed`, with the
  untitled documents, the documents a view held back (`HeldByView`), and the documents whose write failed. Each
  entry is a `DocumentAutosaveSkip` that names the document and a `DocumentAutosaveSkipKind` as the reason, and a
  failed save carries the store's `DocumentSaveResult`, so a host tells a conflict from a busy document and from a
  write that may have happened. The autosaver never resolves a conflict or asks.
- **Saves run one at a time.** `SaveAllAsync` waits for a save in progress, so its result describes the
  documents as they stand when it returns. A token canceled before or during a publication or a save throws
  `OperationCanceledException`, and the documents saved by then stay saved.
- **`Autosaved` is raised on the dispatcher.** It is raised after a save that the autosaver started, and only
  when that save wrote or left a document.

`DocumentDraftSynchronizer` writes the text of each document with unsaved changes to a `DocumentDraftStore`
once the document has been quiet for `DocumentDraftSynchronizerOptions.WriteDelay`. It deletes the draft when
the document is saved or returns to its saved text.

A close, and a rename of a document without unsaved changes, delete only a draft that this synchronizer wrote
in this run. So a draft that a restore refused lasts until the next edit of that document, or until a rename
of it while it holds unsaved changes.

`FlushAsync` writes the pending drafts now, for a host that wants them as new as the text when the window
loses the focus. A flush that its token cancels throws `OperationCanceledException` and leaves the drafts it did
not write pending, so a host that bounds its exit flush with a timeout learns that the drafts were not all written.
`Dispose` stops the synchronizer and deletes nothing, so the drafts of a normal exit stay for the next start. It
also drops the writes that still wait for their quiet period, so a host that wants them calls `FlushAsync` first.

Keep one synchronizer for the life of the coordinator. It knows the drafts it wrote only while it lives, so a
second one leaves a draft of the first behind when the text returns to the saved text, and the next start
restores it.

A draft that could not be written or deleted raises `DraftFailed` on any thread, such as a thread of the pool or the
dispatcher's thread, with the failure code of the store, so the host marshals it to its UI thread before it shows
anything. A document that opens clean leaves the draft it already has for the host to restore or delete, and so
does the close of that document's view.

At the next start, the host lists the drafts and offers them back. It reads them through the store that its
synchronizer writes to, because that store removes the earlier-named drafts that the read finds:

```csharp
var drafts = new DocumentDraftStore(coordinator.Documents, Path.Combine(userDataFolder, "drafts"));
var restorer = new DocumentDraftRestorer(coordinator);

DocumentDraftReadResult found = await drafts.ReadAllAsync();

if (found.Failure is not null)
{
    // The folder could not be listed: found.Drafts holds the drafts read before it failed.
}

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
    // ReplaceFailed: restored.Failure says why: the answer of the store, or the views that hold edits.
}
```

- **A restore writes no file.** The document comes back with unsaved changes, and the user saves them or not.
- **A restore never hides a change on disk.** It compares the file stamp the draft recorded with the file as
  it is, and reports `FileChanged` when they differ, because saving the restored text would overwrite the
  other change without a word. A refused save does not move the stamp the draft records, so a draft typed
  after a refused save is refused too. The draft stays on disk, so the host can show it next to the file.
- **A host can restore over a changed file.** A host that asked the user and heard yes passes
  `new DocumentDraftRestorerOptions { RestoreOverChangedFile = true }` to the restorer. The restore then replaces the text
  of the document anyway and reports `RestoredOverChangedFile`, so the host tells the user that a later save overwrites the
  other change. The library does the replace, checks its result and keeps the other checks: unsaved changes, a view that
  holds edits and a document that already holds the draft are reported as without the option.
- **A restore that did not replace says why.** `ReplaceFailed` carries a `Failure`: the answer of the store, or a
  `ViewHoldsPendingEdits` failure that names the views whose edits the store does not have. A draft of an untitled
  document is still an `ArgumentException`, because the host tests `IsUntitled` from the draft before the call.
- **A restore never discards typing.** A document with unsaved changes reports `UnsavedChanges`, and a
  document that already holds the text of the draft reports `AlreadySaved`. The second case is what a crash
  between a save and the delete of the draft leaves.
- **The restorer deletes no draft.** The synchronizer deletes it when the document is saved, and a host that
  gives a draft up deletes it through `DocumentDraftStore.DeleteAsync`.

The [drafts section](DocumentStoreConcurrencyGuide.md#drafts) of the document store concurrency guide
describes the draft files.
