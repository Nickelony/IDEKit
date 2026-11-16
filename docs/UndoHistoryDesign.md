# Undo history - design rationale

The undo package keeps one history per context, such as a document, a tree or a level, and joins the histories so
that the typing of an editor, a move in an explorer, a rename across files and a delete that cascades through an
object graph undo and redo in the order they were made, each user action as one step. This note records the
decisions behind it and the reasons: the model, the adapters that mirror the undo stack of each editor engine, and the
bridge to the command runner. The [undo guide](UndoGuide.md) owns the usage.

## 1. Why one history

Each undo model does something the others cannot:

| Model | It does | It cannot |
| --- | --- | --- |
| A list of async entries for a tree | Records async entries newest first, keeps a maximum depth, serializes runs, and empties both lists at a barrier. | Group entries, merge them, keep a history per context or mark a saved point. |
| A list of workspace edit steps | Applies a workspace edit and takes it back across every file it changed as one async step, and refuses once a file changed. | Redo a step, restore a deleted or overwritten file, or order a step against the typing that followed it. |
| A seam of the command runner that opens one undo step | Lets a command open one undo step of the host. | Record anything: the host writes the step. |
| The `UndoStack` of an editor engine | Groups the changes of one update, joins a later update to the last group and marks the original file. | Describe a step, undo asynchronously or span documents. |
| `UndoManager` of Tomb Editor | Groups entries, asks each entry whether it is still valid, and builds the redo entry before the undo runs. | Undo asynchronously, keep a history per context or mark a saved point. |

Tomb Editor keeps one manager for its level editor and one for its wad tool, each a subclass of one base manager.
The level editor empties its manager when a level is replaced, and the wad tool empties its own when an editing
form closes or the selected mesh changes. The base manager takes no lock. The changes it cannot represent are the
cascades: removing an object removes the triggers that target it, and the entry that undoes the removal puts the
object back without them. A removal also clears the back-pointer from the object to its room, which the validity
checks of the entries above it read.

The history therefore does four things that no model does: it undoes an entry that spans contexts, it keeps the
typing of an editor in the same order as the commands around it, it says when the open document is back at the
state on disk, and it makes a cascade one step. The undo service of Visual Studio Code draws the same line: an
element belongs to one resource or to a workspace of several, and when later edits cover a workspace element, the
user chooses between undoing the covering edits, undoing one file and canceling.

The terms of this note are fixed here:

- **An entry** is one finished change that can be undone and done again.
- **A history** is the undo list and the redo list of one context, such as a document, a tree or a level.
- **The tracker** is the keyed set of histories. It opens the groups and holds the history that has the focus.
- **A group** is the entries that one user action recorded, undone and redone as one entry.
- **A spanning entry** is one entry that sits on the lists of several histories.
- **A barrier** ends the history that came before it, because the change after it cannot be reverted.
- **The saved point** is the state that the file on disk holds.

The package is `Nickelony.Toolkit.Undo`. It is engine-free and references `Nickelony.Toolkit.AsyncCoordination` for
the dispatcher and nothing else, so a host without a code editor or a command runner takes it as the tree list
does. The command bridge is `Nickelony.Toolkit.Undo.Commands`, and the package and the bridge share the folder
`src/Toolkit/Undo/` as a group.

## 2. The model

### 2.1 The entry

An entry carries what a menu item and a refusal need, and what a group needs to run it in either direction:

- **A description** names the change for a menu item, such as "Rename symbol", which the host shows as
  "Undo Rename symbol".
- **Undo and redo are asynchronous** and return a `ValueTask`, so an entry that runs a file operation awaits it
  and an entry that changes memory completes at once. A synchronous entry is made with `UndoEntryFactory`, which
  takes two delegates, and its run stays on the calling thread unless its history names a dispatcher.
- **A check per direction is asynchronous** and returns an `UndoReadiness`, because the check of a workspace
  edit opens files and publishes the pending text of views before it compares anything. `Ready` lets the run
  start. `Blocked` says the entry cannot run now and may later, as a path that another program occupies does:
  the history keeps it. `Obsolete` says it cannot run again, as an item that the trash lost does: the history
  drops it. Each carries a reason. The entry decides which of the two a condition is. The check of a file
  operation answers `Blocked` for a path that already exists and for a copy that changed, and `Obsolete` for an
  item that is gone.
- **An entry can have no redo.** `CanRedo` is `false` for a change that cannot be done again after it was undone, such
  as the creation of a room that Tomb Editor undoes by deleting it. The undo of such an entry drops it, and the redo list
  is emptied, because the entries on it were made for a state that this undo changed without a way back. A group
  has no redo when one child has none, because a redo of only some children would reach a state that never was.
- **A merge** lets the newest entry absorb the one recorded next, so a slider drag is one step (section 2.5).
- **A dispatcher** is optional. An entry that touches a thread-affine object, such as an editor document, names
  the dispatcher it lives on, and the history hops there for its check, its run and its disposal. An entry that
  names none uses the dispatcher of its history, and an entry of a history without one runs on the caller.
- **A byte estimate** is optional, for an entry that holds a large state (section 2.9).
- **Disposal.** An entry that implements `IDisposable` is disposed when it leaves the history without a further
  run: it is evicted, a barrier clears it, a record clears the redo list that held it, a failure or an
  `Obsolete` answer drops it, the newest entry absorbs it in a merge, its undo has no redo, or its history is
  removed. An entry that holds a detached object releases it there (section 5). A fault of a disposal or of a merge
  is contained and reaches the `reportFault` that the host gave the tracker.

An entry is reusable: the same object undoes, redoes and undoes again. Tomb Editor builds a twin entry for the
opposite direction before it runs the undo, which costs an allocation and splits one change over two types.
Section 2.4 shows why the twin is not needed.

### 2.2 Histories and the tracker

A host creates a history per context and keys it by something it already has: a `DocumentUri`, a tree or a level.
The tracker holds the histories, so a spanning entry can find its members:

- **The key comparer belongs to the tracker.** A host that keys documents passes the identity comparer of its
  document store, so two spellings of one path are one history.
- **A key is unique.** Creating a history under a key in use throws, and `GetOrCreateHistory` is the call for a
  caller that may find it. A history can change its key (`Rekey`), as the document does when it is renamed. A
  rekey onto a key in use throws, and a host that overwrote a file removes the history of the overwritten file
  first.
- **A history has a creation sequence number** that the tracker assigns. The order of the numbers is the order
  in which a run takes the lanes of several histories (section 2.8).
- **Removing a history disposes its entries**, and a spanning entry leaves every history it was on, because it
  cannot undo as a whole.
- **`ActiveHistory` is the one that the focus selects.** The host sets it, and the tracker raises
  `ActiveHistoryChanged`. The commands of the command set act on it (section 4).
- **`RunCompleted` reports every undo and redo with its result**, so a key press that reaches a history without a
  command run still tells the host about a refusal.

A history holds the two lists, the saved point, its options and its run lane, and it raises `Changed` when they
change.

### 2.3 Groups

A group collects the entries of one user action, so a rename that changes four files and renames one is one step:

- **A group is ambient.** `BeginGroup(description)` opens it for the async flow of the caller, and every entry
  recorded in that flow joins it. A nested `BeginGroup` joins the open group and returns a handle whose disposal
  does nothing, so a command that calls another command makes one step, and only the outermost call names it.
- **A group commits when it is disposed**, whatever happened inside, because the changes that were made are
  made. The command runner disposes the group it opened once the handler ended, so a handler that failed or was
  canceled still leaves the step that undoes what it changed.
- **A group with no entry adds nothing**, and a group with one entry is that entry under the name of the group.
- **A closed group collects nothing.** A recorder that arrives after the group was disposed records an entry of
  its own.
- **Children undo in reverse order and redo in recorded order**, so a child that needs what an earlier child made
  finds it.
- **A group that touches several histories is a spanning entry** (section 2.6), and a group in one history is an
  entry of that history. A child of a group can touch several histories itself: `RecordSpanning` called while a
  group is open adds the entry to the group as one child over those histories.
- **A group combines the checks of its children** by asking each child in the order the children would run and
  stopping at the first `Obsolete`. Otherwise the first `Blocked` decides, and a group with neither is `Ready`.
  The reason names the child. `Obsolete` wins over `Blocked` because a group that can never run again gains
  nothing from waiting. Every check runs before any child does, so a child whose precondition an earlier child
  makes cannot be checked on its own. Such children are recorded as one entry that checks them together, as the
  file changes of a workspace edit are (section 6).
- **A barrier inside an open group** ends the history it was recorded in. The entries already on that history
  are cleared, the children of the open group that touch it are dropped with them, and the children that do not touch it
  stay. A group left with no child adds nothing.

These rules govern the ambient value, because the command runner starts a run in one synchronous call and disposes
its group in another execution context:

- **The slot holds the group object.** The runner calls the group factory and then starts the handler in one
  synchronous method, so the handler inherits the slot.
- **A closed group in the slot counts as none.** The disposal runs in the context that finished the run, where
  clearing the slot has no effect on the context that started it, so nothing relies on the disposal restoring the
  slot.
- **The ambient value does reach work that a dispatcher runs after a post.** Both the WPF and the Avalonia
  dispatcher capture the execution context of the poster, so a handler that the UI thread runs later carries the
  group.
- **It misses some cases:** work queued before the group opened, such as a debounce timer that started earlier;
  code that suppressed the flow of the execution context; and input that a nested dispatcher frame handles, such
  as a modal dialog opened inside the run, which inherits the group of the code that opened the frame. A recorder
  that can be in one of these cases takes the group from the code that started the work and joins with it:
  `history.Record(entry, group)`, and the capture request of section 2.4 carries the group the same way.

### 2.4 Capture and the swap entry

Most changes of an editor have one shape: the state before, the change, the state after. Tomb Editor writes a
class for each, such as `TransformObjectUndoInstance`, that captures the state in its constructor, restores it in
its undo action, and builds a twin that captures the state again. A capture makes that structural:

```csharp
using UndoCaptureHandle<RoomGeometry> capture = history.BeginCapture(
    new UndoCaptureRequest<RoomGeometry>
    {
        Description = "Raise sectors",
        CaptureState = () => room.CaptureGeometry(),
        ApplyState = state => room.ApplyGeometry(state),
        CheckState = state => state.Area.Size == room.SectorSize
            ? UndoReadiness.Ready
            : UndoReadiness.Obsolete("The room changed size."),
    }
);

room.Raise(selection, 1);

capture.Commit();
```

- **The capture takes the state before the change** when it begins, and `Commit` records one entry. A capture
  disposed without `Commit` records nothing, so a change that failed leaves no entry.
- **The entry swaps.** An undo captures the state now, applies the held state and holds the captured one, and a
  redo does the same, so one entry serves both directions and the redo state is whatever the state was when the
  undo ran.
- **The check receives the held state**, because the question is often whether the state fits the object as it is
  now, as it does for the geometry of a room whose size changed. A request with no check is `Ready`.
- **An unchanged state records nothing.** `Commit` compares the captured state with the state now through the
  comparer of the request or, with none, the default equality of the state, so a drag that ends where it started
  leaves no entry.
- **The state is a copy that the entry owns.** A capture of a large state costs its size per step, so a change
  that touches a part captures that part, as `ChangeObjectPropertyUndoInstance` of Tomb Editor captures one
  object, and a request may estimate the bytes of a held state (section 2.9). The entry never disposes a state.
- **A request can name its group and its dispatcher.** The group joins the entry to a group that the ambient value
  does not reach (section 2.3), and the dispatcher is the one of the thread that the object belongs to.

An add or a remove is no swap: removing an object and adding it again are different operations, so that entry
holds two delegates, which `UndoEntryFactory` makes from synchronous or asynchronous code. An entry made from one
delegate has no redo. Section 5 shows how a removal records the links that it cut.

### 2.5 Merge

`TryMerge(newer)` runs on the newest entry with the entry that was recorded after it, and returns `true` when the
newest absorbed it, in which case nothing is pushed and the absorbed entry is disposed:

- **Only a plain entry merges.** A group is never merged into or from, because its children are one decision.
- **Nothing merges across an undo, a redo, a barrier or the saved point.** An undo or a redo ends the run, and a
  merge into the entry that the file holds would make the saved state unreachable, so a save seals the newest
  entry.
- **A swap entry merges by key.** A capture request takes an optional merge key, and entries with equal keys merge
  by keeping the older held state and discarding the newer one. A drag that records a capture for each move is one
  step, because the state to return to is the state before the drag.
- **Merge runs under the lock of the tracker**, so it reads its two arguments and calls nothing else.

An editor adapter merges only a run of typing through this call, because the engine defines its own steps and the
adapter joins them by its own rule (section 3.2).

A change that continues the newest entry adds no step through `TryAmendNewest(entry, group)`: the recorder asks the
history first and extends the entry only when the call returns `true`, because an entry that the history declined
must stay as it was. The history then moves the revision of the newest step to the state after the change, as a
merge does, and leaves the saved point where it was. `group` is the optional group of `Record`.

A call made while an undo or a redo runs in the calling flow returns `false`, because the change belongs to the
running entry. Otherwise, a group that is open for the calling flow, or the explicit `group`, and holds a child for
this history answers before every other check: `true` when the entry is the last child for this history and `false`
otherwise, because the group commits the entry with the state after the change. Without such a group, the call
succeeds when the newest step is the entry, or a group that holds this history alone and has the entry as its last
child. It returns `false` and changes nothing in these cases:

- The history is at its saved point, because a save seals the newest entry.
- The redo list holds an entry.
- The history is removed, or its `MaxDepth` is zero.
- A run, or a record that waits for a run, holds the history.
- The newest step spans several histories or does not hold the entry.

### 2.6 Spanning entries

A rename in the explorer, the typing in `a.lua`, the typing in `b.lua` and a rename across both files fall in
different histories, and the last one is a spanning entry:

```text
history a.lua     history b.lua     history explorer
  Typing            Typing            Move "notes"
  Rename symbol     Rename symbol
```

The two `Rename symbol` rows are one entry. The rules follow from that:

- **A spanning entry runs only when it is the newest entry of every history it spans.** Otherwise the call is
  `Refused`, and the result names the first history with an entry above it (`BlockingHistory`), the description
  of that entry (`BlockingDescription`) and the number of entries above the spanning entry in that history
  (`BlockingEntryCount`), so the host can say "Undo 3 steps in b.lua first". The history never undoes the
  blocking entries on its own, because the user asked for one step.
- **Redo mirrors undo.** A spanning entry redoes only when it is the newest redo entry of every history.
- **A record clears the redo list of its history**, and a spanning entry that leaves one redo list leaves all of
  them, because it cannot be done again as a whole.
- **A spanning entry that leaves one undo list leaves all of them.** An eviction by depth, a barrier and the
  removal of a history each do it, because an entry that part of its histories dropped cannot undo as a whole.
- **A blocked spanning entry offers an escape, so it never wedges the histories it spans.** Without one, typing in
  `b.lua` after a rename would refuse the undo in `a.lua` for good. The host chooses, and neither call runs
  unprompted:
  - `UndoHereOnlyAsync` undoes the part of the newest entry that belongs to this history. A child that touches
    several histories ties them together, so the part of a history is the set of histories that its children tie to
    it. The call is available when no child ties this history to another, and the rest stay as an entry of each set
    of tied histories, below the entries that blocked them. A group that a child ties to another history is refused,
    because that child cannot be cut. The history checks the part first and cuts only a part that is not blocked, so a
    refusal leaves the entry whole.
  - `DiscardNewest(description)` drops the newest entry from every history it spans without running it, and
    records a described barrier in each of them. The entries older than it are cleared too, because they were
    made for the state it changed. The entries above it stay.
  - The third choice needs no call: the host undoes the blocking entries itself, as many as
    `BlockingEntryCount` names, and tries again.

### 2.7 The saved point

`MarkSaved()` records the current revision as the one the file holds, and `IsDirty` tells whether the
history is anywhere else. Each recorded entry makes a revision from a counter of the tracker, and the entry keeps
the revision that its history had before it. A record moves the history to the revision of the new entry, and an
undo and a redo move it to the revision before or after the entry, so an undo back to the saved entry reports no
unsaved changes.

- **A new history starts at its saved point**, because the host opens a document in the state it read. A host
  whose document has no file yet calls `MarkUnsaved()`, and the history tracker does it for the history of a document
  that has no file.
- **Clearing the entries of one history keeps the point where the history is at it.** `ClearOwnEntries()` changes no
  text, so the revision stays. The point survives when the history is at it, and any other history loses it, because
  the states between the entries that stay are gone.
- **A barrier loses the point, and so does a change that leaves the state without a path.** A barrier moves the
  history to a revision of its own. An eviction of the entry that follows the saved state and a record that clears
  the redo list that holds it leave the state unreachable, so `IsDirty` stays `true` until the next
  `MarkSaved`. The last case is the user who saves, undoes and types: the saved state sat on the redo list. An
  eviction of the entry that made the saved state keeps the point, because the undo of the entries above it returns
  to that state.
- **A document history follows the store.** `IsDirty` of the document store compares content and stays the
  authority for a document, because typed text that equals the saved text is clean whichever steps led there. The
  saved point serves a history that has no content to compare, such as a level or a tree.

### 2.8 Running an entry

An undo or a redo returns an `UndoResult`: an `UndoOutcome`, the description of the entry, and a message. A token
that was canceled is reported as `Canceled` at every point the history can observe it, and the call never throws
for it.

| Outcome | Meaning | The history afterward |
| --- | --- | --- |
| `Applied` | The entry ran in the asked direction. | The entry moved to the opposite list. |
| `NothingToApply` | No entry waited; after a barrier, the message names it. | Unchanged. |
| `Refused` | A check said `Blocked` or `Obsolete`, an entry reported that it changed nothing, or a spanning entry has an entry above it. | `Blocked` and a covered spanning entry stay. `Obsolete` is dropped, from every history that holds it. |
| `Failed` | An entry threw, and it or an earlier child of its group had changed state, or a check threw. | The entry is dropped and every history it was on gets a barrier. |
| `Canceled` | The token was canceled before any change. | Unchanged. |

- **One run lane per history.** A run on a history waits for the run before it on the same history. A plain
  entry takes one lane, so a slow explorer undo does not hold back the typing undo of a document. A spanning
  entry takes the lanes of every history it spans in the order of their creation sequence numbers, so two
  spanning runs over the same histories cannot wait for each other.
- **The run is check, then change.** It takes the lanes, confirms that the entry is the newest of each history,
  hops to the dispatcher of each child for its check, and runs the children in order. A spanning entry that is
  `Blocked` or `Obsolete` is judged by its group check (section 2.3).
- **An entry can fail and change nothing.** The entry throws `UndoRefusedException` with a readiness when it
  refused before it changed anything, or `OperationCanceledException` when its token was canceled before the
  first change. The history maps them to `Refused` and `Canceled` with no barrier. A file operation that was
  refused at its first step, or whose first step failed, is the first case, and one that stopped between two
  steps is a failure.
- **A run that changed state is never canceled halfway.** Once a child of a group has completed, the later
  children receive a token that is never canceled, because a group half applied is worse than one applied. The
  token of the caller reaches only the checks and the children before the first change.
- **A failure sets a barrier.** The entry may have changed part of the state, and the older entries were made for
  the state before, so each history it was on empties both lists, loses the saved point and takes the description of the failed run, such
  as `the failed undo of "Rename symbol"`, as the description of its barrier. The result carries the message and the exception, and the command set makes the
  command fail so that a host hears it through the channels it already watches.
- **`RecordBarrier(description)` is for an operation that cannot be reverted**, such as a permanent delete, and
  empties both lists of the history it names. The description is what the host shows when the list ends there:
  `NothingToApply` carries "Nothing to undo after {description}". A barrier removes a spanning entry from every
  history it was on.
- **`Clear()` forgets every entry and any barrier**, as a host does when it closes the folder or replaces the
  level that the histories belong to. `UndoTracker.Clear()` does it for every history.
- **Older entries check themselves.** A dropped entry does not drop the ones below it: each carries its own check,
  as the validity function of a Tomb Editor entry does.

### 2.9 Depth and what a host reads

Each history keeps at most `MaxDepth` entries and drops the oldest first. A group counts as one. The default is
100, a value below zero throws, and zero keeps nothing: every record is disposed at once and `CanUndo` stays
`false`, which is how a host turns the history of one context off. A history with `MaxDepth` zero takes no part
in a spanning entry. The unit is the entry and not the byte, because the entry is the step the user counts. An
entry that holds a large state estimates its bytes, and a history with `MaxEstimatedBytes` evicts the oldest
entries beyond it too. The budget counts the undo list, and the newest entry stays even when it alone is larger.
An evicted entry is disposed, and a spanning entry leaves every history (section 2.6).

A host that shows a drop-down of steps reads `UndoDescriptions` and `RedoDescriptions`, newest first, and undoes
as many entries as the user picked. `NextUndoDescription` and `NextRedoDescription` serve a menu item.

### 2.10 Threads

- **Recording and reading are thread-safe.** A file operation finishes on a pool thread and records there, and a
  history reads from the UI thread.
- **Runs continue on the caller's context.** The history awaits with `ConfigureAwait(true)`, so an entry that
  touches an editor resumes where it started, and it hops to the dispatcher of an entry before it calls it.
- **A change from outside the run waits for the run.** A record that arrives while a run moves an entry of the
  same history is held and applied when the run ends, and so is a barrier, a clear, a save and a removal of the
  history, so the lists show the order of the changes: the change of the run first and the new record on top. The
  record then clears the redo list. An undo that was moving an entry to the redo list therefore drops that entry,
  because it would sit above a state that came after it, and a redo leaves the redone entry below the record.
- **A group made by the run binds to the run.** The run marks its async flow with the entry it moves. An entry or
  a group that a recorder creates in that flow, such as the engine group that a replacement into an editor
  pushes, belongs to the running entry and is no step of its own, so the playback of an adapter records no new
  step. `UndoTracker.RunningEntry` names the entry that the run moves, so a recorder can ask before it records. The
  marker belongs to the run and not to the flow: a flow that the run forked and that outlives it, and the thread of
  a dispatcher that the run called, see no running entry once the run ended, and their records are steps again.
- **`Changed` is raised on the thread that changed the lists, outside the lock.** A handler that touches the UI
  marshals, and the command set coalesces the notifications it forwards (section 4).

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
- **Every update of the recording editor is recorded.** A group that the history did not start, such as a refresh of a
  view, a reload or a replacement the store made, is a mirror entry like typing, so an engine group and its mirror
  entry stay one to one. An update that happens while the history runs an entry binds to that entry (section 2.10)
  and is not recorded. Its push clears the redo stack of the engine, so the entries recorded before it can only
  play through the store.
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
  `UndoGroupDescriptor.Continuation` for a line terminator and for a paste reindent, and the engine then puts the
  marker of the next update into the group before it. The recorder reads `UndoStack.LastGroupDescriptor` while the
  update runs and gives that marker to the entry that owns the newest group, and it records no entry for the
  update. It asks the history to extend the entry with `UndoHistory.TryAmendNewest` (section 2.5), which succeeds
  for the newest plain step, for the last child of the newest group, and for an entry that a group still collects,
  so the step that holds the group covers the continuation and one press undoes both.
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

A replacement from the store, such as a reload or an outside write, enters the engine as an ordinary batch and the
recorder mirrors it like typing. A workspace edit goes the same way: the applier opens a group, each view that it
changes records its mirror entry in that group, and the files that no view shows record one entry of the applier
that restores their text through the store (section 6). The group is one step across all of them.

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

A text entry of a document that the store does not track, such as a file that the host released after its tab closed,
goes through the file and shares the code of the files entry of a workspace edit (section 6): it opens the file,
checks that its text is what the step left, writes and commits the other text, and releases the document again. The
entry is obsolete only when the document has no file or the file is gone. A host that released the files an apply
opened therefore keeps the rename undoable, because the entry holds the content it needs.

### 3.7 Where the code lives

The recorder, its mirror entry and its marker are shared source under `shared/Editor.Documents.Views/` that
`Nickelony.CodeKit.Documents.Views.Wpf` and `Nickelony.CodeKit.Documents.Views.Avalonia` compile, with one `#if AVALONIA`
block for the engine namespaces and one for the command bindings of the gesture. They sit beside the editor view
because a mirror entry that cannot play its group falls back on the store, which the editor bindings do not reference.
The editor bindings keep one public object, `UndoGroupDescriptor`, which the editing code passes to
`StartContinuedUndoGroup`. The manager of the histories and the text entry are engine-free and live in
`Nickelony.CodeKit.Documents.Views`.

## 4. The command bridge

`UndoCommandSet` of `Nickelony.Toolkit.Undo.Commands` references `Nickelony.Toolkit.Undo` and
`Nickelony.Toolkit.Commands`, and the undo package references no command package, so an application without the command
runner uses it as the tree list does:

- **It registers `edit.undo` and `edit.redo`** over the active history, and binds no key: an editor routes its own
  gesture through the recorder (section 3.3), and a tree list keeps its own key handler. Their availability reads
  `CanUndo` and `CanRedo`, and the reason is "Nothing to undo". The titles come from `WithContextTitle`, such as
  "Undo Rename symbol".
- **It forwards changes in a coalesced form.** A history raises `Changed` for every keystroke, and
  `RaiseStateChanged` of the runner would then run for every key. The set posts one notification per turn of
  the dispatcher for each command, because the titles and the availability are read again from the history at that
  time.
- **It supplies the undo group of a run.** `CommandRunnerOptions.UndoGroupFactory` is the seam, and
  `UndoCommandSet.CreateGroup` is the function that a host wrote by hand: it opens a group named by the title of the
  command without a trailing ellipsis, and opts the two undo commands out so they record nothing. A `Query` command opens no group, and a run
  that is `Unavailable` opens none either, as the runner already decides.
- **A command that returns its inverse records it.** `UndoableCommandFactory.Create` takes a handler that returns
  an `UndoableAnswer` with the entry, unwraps the answer for the caller, and records the entry in the group of the
  run, so an agent that runs the command sees only the typed answer.
- **The commands answer in data.** `Applied`, `Refused` and `NothingToApply` come back as the `UndoCommandResult`
  of the command, which names the blocking step of a refusal. `Canceled` ends the run as `Canceled`, and `Failed`
  throws, so the run ends as `Failed` and `Ran` reports it.
- **A host can prepare the run.** `UndoCommandOptions.UndoAsync` and `RedoAsync` replace the call of the history,
  such as one that first has the views of a document publish the typing they hold back.
- **The escapes of a refusal belong to the host.** The set answers a refusal as data and offers no command that
  cuts the step. A host that wants "undo in this file only" or "discard the blocked step" calls `UndoHereOnlyAsync`
  and `DiscardNewest` from commands of its own, because it decides whether the choice is a menu item, a dialog or
  a status line.

`Nickelony.Toolkit.Commands` keeps the seam and takes no reference to the undo package. The seam opens a group and
is named for it, because a history is the list of one context and no word of the command runner means that.

## 5. Undoing a deletion in an object graph

A deletion in a graph does two things: it removes the object, and it cuts every link that pointed at it.
`DeleteObjectWithoutUpdate` of Tomb Editor does both, and its entry restores only the first, so the undo of a
delete leaves the triggers that targeted the object behind. A portal is the same case: removing one removes the
opposite portal of the neighboring room.

- **The deleted object stays alive and detached.** The entry holds the object. The deletion removes it from the
  collection that owned it and leaves its own fields alone, so the entry can put it back with the identity it
  had, and a reference elsewhere stays valid.
- **Every cut link is an entry of the deletion's group, recorded before the removal.** The code that cuts a link
  records it at that moment: the owner, the link and its index in the owner's collection. Tomb Editor removes the
  object and then cuts the triggers, and a port cuts the links first and removes the object last, so the group
  holds one entry for each trigger, portal or parent link and the removal of the object after them.
- **The undo restores in reverse order, so the object returns before its links.** Each link returns at its index,
  and a trigger returns through `Room.AddObject`, which needs its target in place. The redo cuts the links again
  in the order they were cut, so a cascade is exact in both directions.
- **A cut link that is derived is recorded where it is cut.** A deletion that computes the links first and cuts
  them later records the entries from the list it computed, so no link is missed by a second query that finds
  fewer of them.
- **An entry reports `Obsolete` when its owner is gone.** A link whose owner left the graph cannot return, and the
  check says so, which drops that entry.
- **Disposal waits for the entry.** The code that releases what the object holds, such as a buffer on the GPU,
  runs when the entry is disposed, which is when the history lets go of the group, and not when the delete runs.

The same rule holds for any change that cascades: a rename that updates references, a move that retargets portals,
and a delete that detaches children each record what they touched as entries of their group.

A port of Tomb Editor meets two differences in how a group runs. The base manager runs the children of an entry in
list order for the undo and builds the redo entries of all children before it runs any of them. This package
runs the children in reverse and a swap entry captures the redo state when it runs. A port records the children
of a group in the order the changes were made, and a group whose list order was chosen to make the undo work is
recorded in the reverse of that list.

## 6. Files and workspace edits

### 6.1 File operations

The entry of a file operation maps the outcome of the operation to the rules of section 2.8: a run that was
canceled before a step is a cancellation, one whose first step was refused or failed is a refusal that changed
nothing, and one that stopped after a step is a failure that sets a barrier. The barrier stays for what cannot be
reverted: a permanent delete, a move or a copy that replaces an item, and a copy that cannot be snapshotted for its
undo. A tree with a trash deletes into it, and that delete undoes.

The barrier lands in the history of the tree only, described by the label of the operation. A document that the
operation deleted or overwrote ends its own history through the history tracker (section 3.6): the history of an
overwritten document records a barrier, and the close of a deleted one drops its own entries.

### 6.2 Workspace edits

`WorkspaceEditApplier` records what an edit changed in the group that is open for its flow when its options carry a
`DocumentHistoryTracker`, and opens a group of its own named by `UndoDescription` when none is open. The records are:

- **A mirror entry for each document that a recording view shows.** Its text change is recorded by the recorder of that
  document (section 3.5), as the replacement refreshes the view.
- **One store entry for the file changes that no recording view carries:** the text of files that are not open or whose view
  records nothing, created files, renamed files or folders, and deleted text files. Its check follows each path through
  the renames that came after it, because the checks of a group run before any child does (section 2.3), and it compares
  each text with the document as the store holds it after the views published. A file whose text changed since is
  `Blocked`. A redo checks the files as they were before the edit, in the order of the changes.
- **The store entry spans the histories of the files it changes.** It is recorded with `RecordSpanning` while the group of the
  apply is open, so the group sits on each of those histories, typing in any of those files after the edit lands above the
  group, and the undo of the edit refuses until that typing is undone. The files are one change, so "undo in this file only"
  is refused for any of them, and it still cuts the view of a document out of the step.
- **The content of a deleted text file is kept** under `MaxKeptContentBytes` of the options of the applier, which is 1 MB
  for each file by default, and the undo writes the file again through the store. A deleted folder, a deleted file above the
  cap and a file that a rename replaced are a barrier, recorded in the group when the apply made the change. It names the
  histories of the files the change deleted or overwrote, and it ends them. A file that an overwriting create emptied is a
  text change, so its content comes back.
- **The entry releases the documents its run opened.** The check and the run open a file that the store did not track so
  that they can read and replace it, and the entry releases the file again when it did not leave it dirty or attached to
  a view, so no result carries a list of opened documents.
- **A cancellation counts before the first change only.** The store entry checks the token once, before it changes a
  file, and runs every change after that with a token that is never canceled, because files that a canceled run left
  half changed match no step. A cancellation that arrives later is ignored, and the run ends as `Applied`.

The group of a workspace edit is the unit the user sees: one `Rename symbol` that changes four files and renames one undoes
and redoes as one step, and it refuses while typing sits above it in any file it changed.

## 7. The API sketch

The sketch shows the public surface of the package, and the capture handle follows it in words:

```csharp
public sealed class UndoTracker
{
    public UndoTracker(UndoTrackerOptions? options = null, Action<Exception>? reportFault = null);

    public UndoHistory CreateHistory(object key, UndoHistoryOptions? options = null);
    public UndoHistory GetOrCreateHistory(object key, UndoHistoryOptions? options = null);
    public bool TryGetHistory(object key, [NotNullWhen(true)] out UndoHistory? history);
    public void Rekey(object oldKey, object newKey);
    public void RemoveHistory(object key);
    public void Clear();

    public UndoHistory? ActiveHistory { get; set; }
    public event EventHandler? ActiveHistoryChanged;
    public event EventHandler<RunCompletedEventArgs>? RunCompleted;
    public IUndoEntry? RunningEntry { get; }

    public UndoGroup BeginGroup(string description);
    public void RecordSpanning(IUndoEntry entry, IReadOnlyList<UndoHistory> histories);
}

public sealed class UndoGroup : IDisposable
{
    public string Description { get; }
    public bool IsClosed { get; }
}

public sealed class UndoHistory
{
    public object Key { get; }
    public string? NextUndoDescription { get; }
    public string? NextRedoDescription { get; }
    public IReadOnlyList<string> UndoDescriptions { get; }
    public IReadOnlyList<string> RedoDescriptions { get; }
    public bool CanUndo { get; }
    public bool CanRedo { get; }
    public bool IsDirty { get; }
    public event EventHandler? Changed;

    public void Record(IUndoEntry entry, UndoGroup? group = null);
    public UndoCaptureHandle<TState> BeginCapture<TState>(UndoCaptureRequest<TState> request);

    public void RecordBarrier(string description);
    public void Clear();
    public void ClearOwnEntries();
    public void MarkSaved();
    public void MarkUnsaved();

    public ValueTask<UndoResult> UndoAsync(CancellationToken cancellationToken = default);
    public ValueTask<UndoResult> RedoAsync(CancellationToken cancellationToken = default);
    public ValueTask<UndoResult> UndoHereOnlyAsync(CancellationToken cancellationToken = default);
    public void DiscardNewest(string description);
    public bool TryAmendNewest(IUndoEntry entry, UndoGroup? group = null);
}

public interface IUndoEntry
{
    string Description { get; }
    IUiDispatcher? Dispatcher => null;
    bool CanRedo => true;
    long EstimatedBytes => 0;
    ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken) => new(UndoReadiness.Ready);
    ValueTask<UndoReadiness> CheckRedoAsync(CancellationToken cancellationToken) => new(UndoReadiness.Ready);
    ValueTask UndoAsync(CancellationToken cancellationToken);
    ValueTask RedoAsync(CancellationToken cancellationToken);
    bool TryMerge(IUndoEntry newer) => false;
}

public readonly record struct UndoReadiness(UndoReadinessKind Kind, string? Reason)
{
    public static UndoReadiness Ready { get; }
    public static UndoReadiness Blocked(string reason);
    public static UndoReadiness Obsolete(string reason);
}

public enum UndoReadinessKind { Ready = 0, Blocked = 1, Obsolete = 2 }

public sealed class UndoRefusedException : Exception
{
    public UndoRefusedException(UndoReadiness readiness);
    public UndoReadiness Readiness { get; }
}

public static class UndoEntryFactory
{
    public static IUndoEntry Create(string description, Action undo, Action redo);
    public static IUndoEntry Create(string description, Func<CancellationToken, ValueTask> undo, Func<CancellationToken, ValueTask> redo);
    public static IUndoEntry CreateWithoutRedo(string description, Action undo);
    public static IUndoEntry CreateWithoutRedo(string description, Func<CancellationToken, ValueTask> undo);
}

public sealed record UndoCaptureRequest<TState>
{
    public required string Description { get; init; }
    public required Func<TState> CaptureState { get; init; }
    public required Action<TState> ApplyState { get; init; }
    public Func<TState, UndoReadiness>? CheckState { get; init; }
    public object? MergeKey { get; init; }
    public IEqualityComparer<TState>? Comparer { get; init; }
    public UndoGroup? Group { get; init; }
    public IUiDispatcher? Dispatcher { get; init; }
    public Func<TState, long>? EstimateBytes { get; init; }
}

public sealed record UndoTrackerOptions
{
    public IEqualityComparer<object>? KeyComparer { get; init; }
    public static UndoTrackerOptions Default { get; } = new();
}

public sealed record UndoHistoryOptions
{
    public int MaxDepth { get; init; }               // 100 by default
    public long? MaxEstimatedBytes { get; init; }    // no budget by default
    public IUiDispatcher? Dispatcher { get; init; }
    public static UndoHistoryOptions Default { get; } = new();
}

public enum UndoOutcome { Unknown = 0, Applied = 1, NothingToApply = 2, Refused = 3, Failed = 4, Canceled = 5 }

public sealed record UndoResult(UndoOutcome Outcome, string? Description, string? Message)
{
    public UndoHistory? BlockingHistory { get; init; }
    public string? BlockingDescription { get; init; }
    public int BlockingEntryCount { get; init; }
    public Exception? Exception { get; init; }
}

public sealed class RunCompletedEventArgs : EventArgs
{
    public UndoHistory History { get; }
    public bool IsRedo { get; }
    public UndoResult Result { get; }
}
```

An `UndoCaptureHandle<TState>` is the value the caller holds while a capture is open: `Commit()` records the entry
and returns `false` for an unchanged state, and disposal without it records nothing. A spanning entry is recorded by
a group that touches several histories, or directly with `UndoTracker.RecordSpanning`, which joins the group that is open.

Names follow the vocabulary of the conventions, and three need a row where they first appear:

- **`UndoHistory` is the history of one context**, and no type is named for the namespace `Undo`, so the tracker
  is `UndoTracker`. The `History` row of the concept nouns names the list pair of one context.
- **`UndoReadiness` is a record struct, not an enum**, because an enum must end in a word that the naming rule for
  enums lists. The enum is `UndoReadinessKind`, and the `Readiness` row of the concept nouns names the answer of a
  check.
- **`Capture` is retired as the last word of a type name**, so the request is `UndoCaptureRequest` and the value
  held while a capture is open is `UndoCaptureHandle`, which the `Handle` row describes. The helper that makes a
  command record its inverse is `UndoableCommandFactory`, so its last word is a row of the table.

## 8. Rejected alternatives

- **A snapshot of the whole state per step.** It records and restores without a class per change, but it costs
  the size of the state for each step, and an undo of an old snapshot overwrites changes that a later entry made
  to other parts. A capture of the part that changed keeps the idea at the size of the change.
- **Inverse-only commands.** A command that returns its inverse is the cheapest to write, and it has no redo, no
  check against the state at undo time, and no merge. `UndoableCommandFactory` keeps it as a way to record an entry,
  and the entry stays two-directional.
- **One undo stack per document and no spanning entry.** It is the engine's model, and a rename across files is
  then as many steps as files, with nothing that orders them against the typing around them.
- **One linear stack for the application.** An undo in one editor would take back a change made in another that
  the user has not looked at, and a focus change would change what an undo does.
- **Replace the stack of the engine.** The history would record each change as an offset and two texts and play
  them back. It loses the caret and selection restoration of the engine, the groups that the editing code of the
  repository builds with `StartContinuedUndoGroup`, and every feature that relies on the stack of the engine
  staying its own, and the mirror gives the same order at the cost of one recorder per engine. The snapshot text
  entry keeps the idea as the fallback where the engine cannot play a group.
- **Route the engine's undo by a version check alone.** Playback advances the version, so an entry that expects
  the version after its group answers `Obsolete` after the first undo, and a call site that continues a group
  makes two entries for one engine step. The marker in the group names the entry without a guess.
- **A thread-static ambient group.** It would lose the group at each `await` that resumes on another thread, and
  the command runner awaits its handler.
- **The history undoes the blockers.** An undo of a spanning entry that is covered would undo the covering
  entries to reach it. The user asked for one step, and the host offers the rest.
- **A twin entry built at undo time.** It is the way of Tomb Editor, and the swap entry reaches the same redo
  state with one object and no factory.
- **Keep the three models and add an interface.** A published model replaced after publication breaks a compiled
  host, so the models move onto the history before the first release.
