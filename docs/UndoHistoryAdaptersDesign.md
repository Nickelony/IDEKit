# Undo history - editor adapters

This page owns the adapters that mirror each editor engine's undo stack into the history of its document, and
the [undo history design](UndoHistoryDesign.md) owns the model that they feed.

## 3. The editor adapters

An editor document keeps its own undo stack, and the history leaves it where it is: the engine records typing,
coalesces joined groups, and restores the caret and the selection. An adapter per engine mirrors the stack
into the history of its document, so the typing, a replacement from the store and a command sit in one order,
and a rename across files can refuse while the user has typed after it.

### 3.1 What the adapter relies on

Decompiling the engines that the repository pins shows the following, and the adapter tests run on every
engine, so a difference fails there:

- **A top-level undo group is one outermost document update**, from `UpdateStarted` to `UpdateFinished`. A
  call of `StartContinuedUndoGroup` before an update joins it to the previous group, when that group ended and
  nothing was played back since.
- **A group of only optional operations is discarded.** `UndoStack.PushOptional` needs an open group, and the
  text area pushes one optional operation at each update start to restore the caret and the selection. The
  same call gives the adapter a marker that stays only where the update changed text.
- **A playback runs the operations of a group in reverse for an undo and in order for a redo**, synchronously,
  with `AcceptChanges` `false` until it ends. `Undo()` and `Redo()` change nothing when their list is empty.
- **A push clears the redo list of the engine**, so a change that enters the engine while redo entries wait
  ends them.
- **`TextDocument.Version` advances for every change, playback included**, and `CompareAge` orders the
  versions of one document.
- **`PropertyChanged` of the stack reports `CanUndo`, `CanRedo` and `IsOriginalFile`.** `ClearAll` reports
  `CanUndo` only when the undo list held something, and `CanRedo` only when the redo list did.
- **The adapter watches `CanUndo` going `false`.** A clear that leaves only a redo list is found by the
  playback instead: the engine plays no group, so the playback degrades the entries.
- **`SizeLimit` caps the top-level groups of both lists.** It drops the oldest group first.
- **`TextEditor.Document` and `TextDocument.UndoStack` can be replaced.** Setting a new stack clears the old
  one.
- **The default input handler copies its command bindings to the text area when it attaches.** AvaloniaEdit
  binds redo to Ctrl or Cmd plus Y alone. `TextEditor.Undo()` and `Redo()` raise the routed command and return
  as soon as its handler returns, which for an asynchronous handler is before the run ends.
- **`TextDocument.CreateSnapshot()` is thread-safe and snapshots the rope of the document, which shares
  structure with it.** The cost of a snapshot per entry is a figure for the adapter tests to confirm on a
  large file.

### 3.2 The recorder

One recorder serves each document. It subscribes to the update events and the stack of the engine, pushes a
marker into the engine for every update, and records one mirror entry for it.

- **A marker per update.** At `UpdateStarted` of an outermost update that is not a playback, the recorder
  pushes a marker with `PushOptional`.
- **An update that changed the text keeps its marker.** At `UpdateFinished` the marker stays in the engine
  group, and the recorder records a mirror entry. An update that changed no text lets the engine discard its
  group, unless it continued a group, and then its marker joins the entry that owns that group.
- **Every update of the recording editor is recorded.** A group that the history did not start, such as a
  refresh of a view, a reload or a replacement the store made, is a mirror entry like typing, so an engine
  group and its mirror entry stay one to one.
- **An update during a run is not recorded.** An update that happens while the history runs an entry binds to
  that entry ([section 2.10 of the undo history design](UndoHistoryDesign.md#210-threads)). Its push clears
  the redo stack of the engine, so the entries recorded before it can only play through the store.
- **A mirror entry** holds its markers and the snapshots of the text before and after its change. It describes
  itself as "Typing" for a run of single characters typed or deleted, and as "Edit" for anything else.
- **The entry runs the engine and then waits for the store.** Its undo calls `UndoStack.Undo()` for each
  engine group it owns, until all its markers flipped, with the recorder marked as the player. The engine
  restores the caret and the selection. Its redo calls `Redo()` the same way.
- **The entry awaits the publication before it completes.** The call returns before the view has published the
  new text to the store, so the entry awaits the publication and the refresh of the other views. An agent that
  reads the document after the command then sees the undone text.
- **The markers tell what happened.** After a playback each marker says whether it flipped. A playback checks
  the document first, because the text may have changed since the check of the run.
- **A group that the entry does not own is played back at once.** That happens when the engine played no
  group, as it does after `SizeLimit` evicted the group, or when the group on top is one that code of the host
  pushed. The playback restores the text, and the recorder then degrades its entries.
- **A playback that the recorder did not start cannot be mirrored.** Code of the host that calls
  `UndoStack.Undo()` is one. The recorder records a barrier for it, described as an undo outside the history.
- **One engine group has one owner.** The editing code calls `StartContinuedUndoGroup` with
  `UndoGroupDescriptor.Continuation` for a line terminator and for a paste reindent. The engine then puts the
  marker of the next update into the group before it.
- **A continuation joins the step that owns its group.** The recorder reads `UndoStack.LastGroupDescriptor` at
  the start of the update, gives that marker to the entry that owns the newest group, and records no entry for
  the update.
- **The history extends that entry.** The recorder asks the history to extend it with
  `UndoHistory.TryAmendNewest` ([section 2.5 of the undo history design](UndoHistoryDesign.md#25-merge)). That
  succeeds for the newest plain step, for the last child of the newest group, and for an entry that a group
  still collects, so one press undoes both.
- **A continuation that no step can take is a text entry.** The history declines when a save came between the
  two, because the saved text stays one undo away, when a later step stands above the owner, and when the step of the
  owner spans other histories.
- **The owner degrades with it.** The engine cannot play a group in halves, so the owner becomes a text entry
  with the continuation, and each takes one press that restores its own text. The degrade is a new epoch of
  the recorder, so every earlier entry of the recorder becomes a text entry too and loses the caret restore.
- **A continuation whose owner is gone is a text entry alone.** That happens because an eviction, or a barrier
  of another history that removed the spanning step holding the group, removed the owner. No step then plays
  the group of an owner that is gone, and nothing degrades.
- **A run of typing is one step.** The engine makes one update for each text input, so every keystroke would
  be an entry. A mirror entry absorbs the next entry in `TryMerge` when both are one character typed or
  deleted and the pause between them is within `TypingMergeWindow`. The entry then owns several engine groups
  and plays them all.
- **A typed or deleted character continues a run only at a set position.** After an insertion, the next
  character continues the run. After a deletion, the character before or at the deletion does, as a backspace
  or a forward delete does.
- **A save, an undo, a redo, a barrier or a command's group seals the entry**, because the history merges only
  into the newest plain entry that nothing sealed. The window is an option of the recorder, one second by
  default, and a window of zero turns the merge off.
- **A clear of the engine stack ends the mirror.** The diff and merge editors call `ClearAll` when they load a
  text, and `CanUndo` going `false` with no playback tells the recorder. It records a barrier whose
  description says the editor cleared its undo stack.
- **The engine's size limit follows the entries.** The recorder sets `SizeLimit` to one more than the markers
  that the entries of the recorder own, so the groups of a dropped entry leave the engine with it. The one
  extra group is the update in flight, whose group closes before the recorder counts its marker.
- **A mirror entry degrades to a text entry** when the engine cannot play its group. That is so when the stack
  was replaced or cleared, when a replacement of the store pushed a group into it, or when the recorder was
  disposed.
- **A step that leaves alone above an older entry degrades the older entry.** `ClearOwnEntries` keeps a spanning step
  below typing that it drops, and an obsolete step leaves the ones below it. The engine then cannot reach the older
  group without playing the group above it.
- **A step that takes the older ones along degrades nothing.** A barrier, a limit and an ended redo leave no entry
  below the one that they drop ([section 3 of the design for several
  authors](UndoAuthorsDesign.md#3-one-list-in-the-order-of-the-changes)), so the engine drops the oldest groups and
  plays the rest.
- **A text entry restores the text through the store.** Each degrade raises the epoch, and an entry plays
  through the engine only while its epoch is current. A text entry replaces the text with its before snapshot
  for an undo and its after snapshot for a redo. It checks that the text is what the entry left and answers
  `Blocked` otherwise. It restores no caret.
- **A replaced document keeps or ends the history.** The recorder subscribes to the `Document` property of the
  editor. A new document with the text that the history expects keeps the history through text entries, and a
  different text ends it with a barrier.
- **A replaced stack ends the history with a barrier.** The recorder subscribes to the `UndoStack` property of
  the document. The recorder reads the replacement as a clear, because the engine clears the old stack as it
  replaces it.

### 3.3 Routing the engine's own gesture

The recorder replaces the undo and redo bindings of the editor with calls to the history, so a key and a menu
item that use the application command reach it. The bindings that the input handler copied to the text area
are replaced there, because the input handler copies its bindings when it attaches, so a change to its own
list later reaches no text area.

A host that routes Ctrl+Z through the key binding service never reaches the engine at all. AvaloniaEdit
gestures redo with Ctrl or Cmd plus Y only, so a host that wants Ctrl+Shift+Z binds it. The binding publishes
what the views hold back, then calls `UndoAsync` of the history, or of the author that
`EditorUndoRecorderOptions.ResolveAuthor` names, and reports the result through `RunCompleted`, because the routed
command handler cannot await. The option has the name and the shape of the one of the command set, so a host gives both
the same function and a key never takes back another step than the menu item beside it.

### 3.4 Views of one document

A document can have several views. The samples give each split view its own `TextDocument`, so each view has
its own engine stack, and the store keeps their texts in step. A history is recorded by one recorder, the one
that joined the line of the document first, and the other recorders only route the gesture:

- **The recording view sees every change.** Typing in another view reaches the store when that view publishes
  it, and the store refreshes the recording view with it. The recorder records that refresh like any other
  update, so one change is one entry, and no echo needs to be told from typing.
- **A view that does not record makes one entry per publication**, not one per keystroke.
- **The typing keeps its author and its group.** The refresh runs in the flow of whoever published, which can
  be a save, a workspace edit or the undo of another person. The lease of each view therefore notes the
  author, the open group and the flow of an edit as the text changes. The publication takes that note along,
  the coordinator keeps it with the text of the document, and `DocumentRecordingLease.Record` records the
  refresh with it. A group that ended meanwhile takes nothing, so the typing is a step of its own.
- **A held-back text is published once for each typist.** `DocumentTextViewBase` keeps the text that a typist
  left when another author or another group goes on typing, and publishes these texts in order. It drops them
  when the document changed under the view, because they no longer fit, and the last typist has the whole
  change then.
- **An entry plays back in the recording view.** The other views follow through the store, and a run completes
  only after they have followed (section 3.2), so an undo in one view never meets a stale peer.
- **A gesture in a view that does not record publishes first.** It publishes what the views hold back, so its
  typing is the newest entry when the undo starts. The key is offered by the same rule as the commands: while
  another view holds typing back, there is something to undo and nothing to redo.
- **The recording moves when its view closes.** The history is released with the text that its entries left.
  The recorder of the next view in line takes it over an engine stack that holds none of the earlier groups,
  so the earlier entries become text entries.
- **Unpublished typing becomes a text entry.** A view that holds typing it has not published shows a different
  text than the one released, and the engine groups of that typing carry no marker. The hand-over therefore
  records the difference as one text entry.
- **Closing the recording view takes its typing with it.** If the closing view is the recording one, the
  typing it had not published leaves with it, and the hand-over records that loss as a second text entry. The
  first undo brings the typing back before the second takes it away.

A view that opens after an edit starts with an empty engine stack, so the earlier entries of the history are
text entries. A view that closes ends the engine groups of its document, so every mirror entry becomes a text
entry.

When the last view closes, the entries that touch only this history are dropped, because typing history
belongs to the open document, as it does in the editors a user compares with. The spanning entries stay as
text entries, because they are the only way to take a rename back.

The tracker hands the recording over through one contract object. A recorder calls
`DocumentHistoryTracker.JoinRecording` and holds the `DocumentRecordingLease` that it gets back. `IsRecording` says
whether the recorder records, and `Release` gives the recording to the next in line with the text its entries
left.

The contract is public because the recorders live in the engine bindings, which read no internals of the
package that holds the tracker, and because a host view with no editor engine joins the recording as well: it
records its changes with `Record` and `CreateTextEntry` only while `IsRecording` is true and disposes the
lease when it closes. The other members that a recorder calls, such as the text entry and the publication of
the views, serve a host as well.

### 3.5 A change that the store makes

A replacement from the store, such as a reload or an outside write, enters the engine as an ordinary batch and
the recorder mirrors it like typing. A workspace edit goes the same way: the applier opens a group, each view
that it changes records its mirror entry in that group, and the files that no view shows record one entry of
the applier that restores their text through the store ([section 6 of the integration
design](UndoHistoryIntegrationDesign.md#6-files-and-workspace-edits)). The group is one step across all of
them.

A store entry that runs on a document that a view holds pushes engine groups of its own: its undo replaces the
text through the store and the view applies the replacement. Those groups bind to the entry, and the push
clears the engine redo list, so each mirror entry on the redo list of that document becomes a text entry
first. The older entries below such an entry cannot be engine entries, because the entry covers a document
through the store only when no view held it when the entry was recorded.

### 3.6 The history of a document and the store

The histories of the documents live in the tracker under the `DocumentUri` of the document, and a history
outlives the tracking of the store while it holds an entry that spans histories. `DocumentHistoryTracker` of
`Nickelony.CodeKit.Documents.Views` creates the history for the first view of a document and rekeys it with
the document. It marks the saved point when the document is saved.

An entry of a text belongs to a document and not to a URI, because another file can have the URI later: a save-as leaves
the old file behind, and a new file can take the name that a rename freed. The entry therefore holds the history of the
document and asks it for the URI at each check and each run. The coordinator raises an event for a document that a view
shows. For any other document, the tracker keeps the `DocumentKey` of the store, which stays through a rename and a
save-as, and finds the document by it before it hands out a history or runs an entry.

A document that is closed and opened again gets a new `DocumentKey`, as one does whose file an undo writes
back. So whatever moves a file for a workspace edit or its undo tells the tracker, which then looks for no
event and no key.

A rename can bring a document to a name whose history is that of a file that is gone, such as the undo of a
rename after the undo of a creation at the old name. The steps of that history are the way back to its file,
so the tracker keeps the history beside the others, where no document finds it, and gives it its name back
once the moved document leaves the name. Until then a step of it touches no file at that name.

The tracker drops the entries that sit on the history alone when the last view closes, and it removes the
history when nothing is left. An undo or a redo that deletes the file closes the document too, and drops
nothing, because the steps around it bring the file back. The tracker notes which entry runs when the
coordinator queues the close, because another operation can raise the event, also after the run ended. A view
that reopens a file finds the history under its key and compares the text it opened, and the one that the
store holds by then, with the text the history held when the last view closed. A file that changed while it
was closed ends the history with a barrier that says so, if the history still holds entries.

The tracker remembers the text that an entry of the history left in a document, so an undo or a redo that ran
while the document was closed does not end the history when the document opens again.

A text entry of a document that the store does not track, such as a file that the host closed after its tab
closed, goes through the file and shares the code of the files entry of a workspace edit ([section 6 of the
integration design](UndoHistoryIntegrationDesign.md#6-files-and-workspace-edits)). It opens the file, checks
that its text is what the step left, writes and saves the other text, and closes the document again.

The entry answers `Blocked` while that file is gone, as the files entry does, because the undo of a delete or
the redo of a creation can bring it back. It answers `Obsolete` only for an untracked document that has no
file. A host that closed the files an apply opened therefore keeps the rename undoable, because
the entry holds the content it needs.

### 3.7 Where the code lives

The recorder, its mirror entry and its marker are shared source under `shared/Editor.Documents.Views/` that
`Nickelony.CodeKit.Documents.Views.Wpf` and `Nickelony.CodeKit.Documents.Views.Avalonia` compile, with one
`#if AVALONIA` block for the engine namespaces and one for the command bindings of the gesture.

They sit beside the editor view because a mirror entry that cannot play its group falls back on the store,
which the editor bindings do not reference. The editor bindings keep one public object, `UndoGroupDescriptor`,
which the editing code passes to `StartContinuedUndoGroup`. The manager of the histories and the text entry
are engine-free and live in `Nickelony.CodeKit.Documents.Views`.
