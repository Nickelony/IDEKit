# Undo history - editor adapters

This page owns the adapters that mirror each editor engine's undo stack into the history of its document, and
the [design note](UndoHistoryDesign.md) owns the model that they feed.

## 3. The editor adapters

An editor document keeps its own undo stack, and the history leaves it where it is: the engine records typing,
coalesces joined groups, and restores the caret and the selection. An adapter per engine mirrors the stack into
the history of its document, so the typing, a replacement from the store and a command sit in one order, and a
rename across files can refuse while the user has typed after it.

### 3.1 What the adapter relies on

Decompiling the engines that the repository pins shows the following, and the adapter tests run on every engine,
so a difference fails there:

- **A top-level undo group is one outermost document update**, from `UpdateStarted` to `UpdateFinished`. A call of
  `StartContinuedUndoGroup` before an update joins it to the previous group, when that group ended and nothing
  was played back since.
- **A group of only optional operations is discarded.** `UndoStack.PushOptional` needs an open group, and the text
  area pushes one optional operation at each update start to restore the caret and the selection. The same call
  gives the adapter a marker that stays only where the update changed text.
- **A playback runs the operations of a group in reverse for an undo and in order for a redo**, synchronously,
  with `AcceptChanges` `false` until it ends. `Undo()` and `Redo()` change nothing when their list is empty.
- **A push clears the redo list of the engine**, so a change that enters the engine while redo entries wait ends
  them.
- **`TextDocument.Version` advances for every change, playback included**, and `CompareAge` orders the versions of
  one document.
- **`PropertyChanged` of the stack reports `CanUndo`, `CanRedo` and `IsOriginalFile`.** `ClearAll` reports
  `CanUndo` only when the undo list held something and `CanRedo` only when the redo list did. The adapter watches
  `CanUndo` going `false`, and a clear that leaves only a redo list is found by the playback: the engine plays no group,
  so the playback degrades the entries. `SizeLimit` caps the top-level groups of both lists and drops the oldest.
- **`TextEditor.Document` and `TextDocument.UndoStack` can be replaced.** Setting a new stack clears the old one.
- **The default input handler copies its command bindings to the text area when it attaches.** AvaloniaEdit binds
  redo to Ctrl or Cmd plus Y alone. `TextEditor.Undo()` and `Redo()` raise the routed command and return as soon
  as its handler returns, which for an asynchronous handler is before the run ends.
- **`TextDocument.CreateSnapshot()` is thread-safe and snapshots the rope of the document, which shares structure
  with it.** The cost of a snapshot per entry is a figure for the adapter tests to confirm on a large file.

### 3.2 The recorder

One recorder serves each document. It subscribes to the update events and the stack of the engine, pushes a marker
into the engine for every update, and records one mirror entry for it.

- **A marker per update.** At `UpdateStarted` of an outermost update that is not a playback, the recorder pushes
  a marker with `PushOptional`. At `UpdateFinished` the update either changed the text, so the marker stays in
  the engine group and the recorder records a mirror entry, or it did not, so the engine discards the group.
- **Every update of the recording editor is recorded.** A group that the history did not start, such as a
  refresh of a view, a reload or a replacement the store made, is a mirror entry like typing, so an engine
  group and its mirror entry stay one to one. An update that happens while the history runs an entry binds to
  that entry ([section 2.10](UndoHistoryDesign.md#210-threads)) and is not recorded. Its push clears the redo
  stack of the engine, so the entries recorded before it can only play through the store.
- **A mirror entry holds** its markers and the snapshots of the text before and after its change. It describes
  itself as "Typing" for a run of single characters and as "Edit" for anything else.
- **The entry runs the engine and waits for the store.** Its undo calls `UndoStack.Undo()` for each engine group it
  owns, and stops when all its markers flipped, with the recorder marked as the player. The engine restores the caret
  and the selection. The call returns before the view has published the new text to the store, so the entry awaits
  the publication and the refresh of the other views before it completes, and an agent that reads the document
  after the command sees the undone text. Its redo calls `Redo()` the same way.
- **The markers tell what happened.** After a playback each marker says whether it flipped. A playback checks the
  document first, because the text may have changed since the check of the run. An engine that played no group, as it
  does after `SizeLimit` evicted the group, or a group that the entry does not own, such as one that code of the host
  pushed, is played back at once, which restores the text. The recorder then degrades its entries, and the entry
  that was running goes on as a text entry. A playback that the recorder did not start, such as `UndoStack.Undo()`
  called by code of the host, cannot be mirrored, so the recorder records a barrier that names it.
- **One engine group has one owner.** The editing code calls `StartContinuedUndoGroup` with the descriptor
  `UndoGroupDescriptor.Continuation` for a line terminator and for a paste reindent, and the engine then puts
  the marker of the next update into the group before it. The recorder reads `UndoStack.LastGroupDescriptor`
  while the update runs and gives that marker to the entry that owns the newest group, and it records no entry
  for the update. It asks the history to extend the entry with `UndoHistory.TryAmendNewest` ([section
  2.5](UndoHistoryDesign.md#25-merge)), which succeeds for the newest plain step, for the last child of the
  newest group, and for an entry that a group still collects, so the step that holds the group covers the
  continuation and one press undoes both.
- **A continuation that no step can take is a text entry.** The history declines when a save came between the two,
  because the saved text stays one undo away, and when a later step or a step that spans other histories stands
  above the owner. The engine cannot play a group in halves, so the owner degrades to a text entry with the
  continuation, and each takes one press that restores its own text. The degrade is a new epoch of the recorder,
  so every earlier entry of the recorder becomes a text entry too and loses the caret restore. A continuation
  whose owner left the history, because of an eviction or because a barrier of another history removed the
  spanning step that held it, finds no owner and is a text entry alone, so no step plays the group of an owner
  that is gone and nothing degrades.
- **A run of typing is one step.** The engine makes one update for each text input, so every keystroke would be an
  entry. A mirror entry absorbs the next entry in `TryMerge` when both are one character typed or deleted, the
  later one touches the end of the earlier one, and it arrives within `TypingMergeWindow`. The entry then owns several
  engine groups and plays them all. A save, an undo, a redo, a barrier or a group of a command seals the entry,
  because the history merges only into the newest plain entry that nothing sealed. The window is an option of the
  recorder and is one second by default, and a window of zero turns the merge off.
- **A clear of the engine stack ends the mirror.** The diff and merge editors call `ClearAll` when they load a
  text, and `CanUndo` going `false` with no playback tells the recorder. It records a barrier whose
  description says the editor cleared its undo stack.
- **The engine's size limit follows the entries.** The recorder sets `SizeLimit` to one more than the markers that the
  entries of the recorder own, so the groups of a dropped entry leave the engine with it. The one extra group is the
  update in flight, whose group closes before the recorder counts its marker.
- **A mirror entry degrades to a text entry** when the engine cannot play its group: the stack was replaced or
  cleared, a replacement of the store pushed a group into it, the recorder was disposed, or the group of an entry
  that left the history lies above the group of one that stays. The last case is a barrier, an eviction or a redo
  clear that took one step of a spanning group out of this history while an older entry remains below it, and the
  engine cannot reach the older group without playing the group above it. The oldest group of the stack and a
  whole redo list leave nothing below them, so they degrade nothing. Each of these raises an epoch
  number of the recorder, and an entry plays through the engine only while its epoch is the current one. A text entry
  replaces the document text through the store with its before snapshot for an undo and its after snapshot for a
  redo. It checks that the text is what the entry left and answers `Blocked` otherwise. It restores no caret.
- **A replaced document or stack re-attaches.** The recorder subscribes to the `Document` property of the editor
  and to the `UndoStack` property of the document. A new document with the text that the history expects keeps the
  history through text entries. A different text ends it with a barrier. A new stack ends the history with a barrier
  too, because the engine clears the old stack as it replaces it, which the recorder reads as a clear.

### 3.3 Routing the engine's own gesture

The recorder replaces the undo and redo bindings of the editor with calls to the history, so a key and a menu
item that use the application command reach it. The bindings the input handler copied to the text area are
replaced there, because the input handler copies its bindings when it attaches, so a change to its own list later
reaches no text area. A host that routes Ctrl+Z through the key binding service never reaches the engine at all.
AvaloniaEdit gestures redo with Ctrl or Cmd plus Y only, so a host that wants Ctrl+Shift+Z binds it. The binding
publishes what the views hold back, then calls `UndoAsync` of the history, and reports the result through
`RunCompleted`, because the routed command handler cannot await.

### 3.4 Views of one document

A document can have several views. The samples give each split view its own `TextDocument`, so each view has its
own engine stack, and the store keeps their texts in step. A history is recorded by one recorder, the one that joined
the line of the document first, and the other recorders only route the gesture:

- **The recording view sees every change.** Typing in another view reaches the store when that view publishes it, and
  the store refreshes the recording view with it, so the recorder records it as an update like any other, in the
  engine stack that plays it back. One change is therefore one entry, and no echo needs to be told from typing.
  The typing of a view that does not record is one entry for each publication, not one for each keystroke.
- **An entry plays back in the recording view.** The other views follow through the store as they do for any change,
  and a run completes only after the other views have followed (section 3.2), so an undo in one view never meets a
  stale peer. A gesture in a view that does not record first publishes what the views hold back, so its typing is the
  newest entry when the undo starts.
- **The recording moves when its view closes.** The history is released with the text that its entries left, and the recorder
  of the next view in line takes it with an engine stack that holds none of the earlier groups, so the earlier entries are text
  entries. A view that holds typing that it had not published yet shows a different text than the one released, and the
  engine groups of that typing carry no marker, so the hand-over records the difference as one text entry. When the
  closing view is the recording one and holds typing it had not published, the typing leaves with the view, so the
  hand-over records the loss as a second text entry, and the first undo brings the typing back before the second takes
  it away.

A view that opens after an edit starts with an empty engine stack, so the earlier entries of the history are text
entries. A view that closes ends the engine groups of its document, so every mirror entry becomes a text entry,
and the entries that touch only this history are then dropped when the last view closes, because typing history belongs
to the open document, as it does in the editors a user compares with. The spanning entries stay as text entries,
because they are the only way to take a rename back.

The tracker hands the recording over through one contract object. A recorder calls `DocumentHistoryTracker.Join` and
holds the `DocumentRecordingLease` it gets back: `IsRecording` says whether it records, and `Release` gives the recording to
the next in line together with the text its entries left. The contract is public because the recorders live in the engine
bindings, which read no internals of the package that holds the tracker. The other members that a recorder calls, such as
the text entry and the publication of the views, serve a host as well.

### 3.5 A change that the store makes

A replacement from the store, such as a reload or an outside write, enters the engine as an ordinary batch and
the recorder mirrors it like typing. A workspace edit goes the same way: the applier opens a group, each view
that it changes records its mirror entry in that group, and the files that no view shows record one entry of
the applier that restores their text through the store ([section
6](UndoHistoryIntegrationDesign.md#6-files-and-workspace-edits)). The group is one step across all of them.

A store entry that runs on a document that a view holds pushes engine groups of its own: its undo replaces the
text through the store and the view applies the replacement. Those groups bind to the entry, and the push clears
the engine redo list, so each mirror entry on the redo list of that document becomes a text entry first. The
older entries below such an entry cannot be engine entries, because the entry covers a document through the store
only when no view held it when the entry was recorded.

### 3.6 The history of a document and the store

The histories of the documents live in the tracker under the `DocumentUri` of the document, and a history
outlives the tracking of the store while it holds an entry that spans histories. `DocumentHistoryTracker` of
`Nickelony.CodeKit.Documents.Views` creates the history for the first view of a document and rekeys it with the
document. It marks the saved point when the document is committed, and drops the entries that sit on the history alone
when the last view closes. It removes the history when nothing is left. A view that reopens a file finds the history
under its key and compares the text it opened with the text the history held when the last view closed. A file that
changed while it was closed ends the history with a barrier that says so. The tracker remembers the text that an entry of
the history left in a document, so an undo or a redo that ran while the document was closed does not end the history
when the document opens again.

A text entry of a document that the store does not track, such as a file that the host released after its tab
closed, goes through the file and shares the code of the files entry of a workspace edit ([section
6](UndoHistoryIntegrationDesign.md#6-files-and-workspace-edits)): it opens the file, checks that its text is
what the step left, writes and commits the other text, and releases the document again. The entry is obsolete
only when the document has no file or the file is gone. A host that released the files an apply opened
therefore keeps the rename undoable, because the entry holds the content it needs.

### 3.7 Where the code lives

The recorder, its mirror entry and its marker are shared source under `shared/Editor.Documents.Views/` that
`Nickelony.CodeKit.Documents.Views.Wpf` and `Nickelony.CodeKit.Documents.Views.Avalonia` compile, with one `#if AVALONIA`
block for the engine namespaces and one for the command bindings of the gesture. They sit beside the editor view
because a mirror entry that cannot play its group falls back on the store, which the editor bindings do not reference.
The editor bindings keep one public object, `UndoGroupDescriptor`, which the editing code passes to
`StartContinuedUndoGroup`. The manager of the histories and the text entry are engine-free and live in
`Nickelony.CodeKit.Documents.Views`.
