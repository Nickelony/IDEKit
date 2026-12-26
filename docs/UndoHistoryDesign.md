# Undo history - design rationale

The undo package keeps one history per context, such as a document, a tree or a level, and joins the histories
so that the typing of an editor, a move in an explorer, a rename across files and a delete that cascades
through an object graph undo and redo in the order they were made, each user action as one step. The [undo
guide](UndoGuide.md) owns the usage.

This page records the decisions behind the package and the reasons for its model, in sections 1 and 2, and
three more pages hold the rest:

- [Editor adapters](UndoHistoryAdaptersDesign.md) owns section 3, the mirror of each editor engine's undo
  stack in the history of its document.
- [Integration design](UndoHistoryIntegrationDesign.md) owns sections 4 to 8, from the bridge to the command
  runner through the rejected alternatives.
- [Undo with several authors](UndoAuthorsDesign.md) owns the rules that decide which step may run and which steps
  leave together. They are the rules of every history, and a history with one author that names no places gets the
  undo list and the redo list of this page from them.

| Sections | Page |
| --- | --- |
| 1 and 2 | This page |
| 3 | [Editor adapters](UndoHistoryAdaptersDesign.md) |
| 4 to 8 | [Integration design](UndoHistoryIntegrationDesign.md) |

## 1. Why one history

Each undo model does something the others cannot:

| Model | It does | It cannot |
| --- | --- | --- |
| A list of async entries for a tree | Records async entries newest first, keeps a maximum depth, serializes runs, and empties both lists at a barrier. | Group entries, merge them, keep a history per context or mark a saved point. |
| A list of workspace edit steps | Applies a workspace edit and takes it back across every file it changed as one async step, and refuses once a file changed. | Redo a step, restore a deleted or overwritten file, or order a step against the typing that followed it. |
| A seam of the command runner that opens one undo step | Lets a command open one undo step of the host. | Record anything: the host writes the step. |
| The `UndoStack` of an editor engine | Groups the changes of one update, joins a later update to the last group and marks the original file. | Describe a step, undo asynchronously or span documents. |
| `UndoManager` of Tomb Editor | Groups entries, asks each entry whether it is still valid, and builds the redo entry before the undo runs. | Undo asynchronously, keep a history per context or mark a saved point. |

Tomb Editor keeps one manager for its level editor and one for its wad tool, each a subclass of one base
manager. The level editor empties its manager when a level is replaced, and the wad tool empties its own when
an editing form closes or the selected mesh changes. The base manager takes no lock.

The changes it cannot represent are the cascades. Removing an object removes the triggers that target it, and
the entry that undoes the removal puts the object back without them. A removal also clears the back-pointer
from the object to its room, which the validity checks of the entries above it read.

The history therefore does four things that no model does: it undoes an entry that spans contexts, it keeps
the typing of an editor in the same order as the commands around it, it says when the open document is back at
the state on disk, and it makes a cascade one step. The undo service of Visual Studio Code draws the same
line: an element belongs to one resource or to a workspace of several, and when later edits cover a workspace
element, the user chooses between undoing the covering edits, undoing one file and canceling.

The terms of this note are fixed here:

- **An entry** is one finished change that can be undone and done again.
- **A history** is the undo list and the redo list of one context, such as a document, a tree or a level.
- **A step** is what one undo takes back: an entry, or a group of them.
- **The tracker** is the keyed set of histories. It opens the groups and holds the history that has the focus.
- **A group** is the entries that one user action recorded, undone and redone as one step.
- **A spanning step** is one step that sits on the lists of several histories.
- **A barrier** ends the history that came before it, because the change after it cannot be reverted.
- **The saved point** is the state that the file on disk holds.

The package is `Nickelony.Toolkit.Undo`. It is engine-free and references
`Nickelony.Toolkit.AsyncCoordination` for the dispatcher and nothing else, so a host without a code editor or
a command runner can use it on its own. The command bridge is `Nickelony.Toolkit.Undo.Commands`, and the
package and the bridge share the folder `src/Toolkit/Undo/` as a group.

## 2. The model

### 2.1 The entry

An entry carries what a menu item and a refusal need, and what a group needs to run it in either direction:

- **A description** names the change for a menu item, such as "Rename symbol", which the host shows as "Undo
  Rename symbol".
- **Undo and redo are asynchronous.** They return a `ValueTask`, so an entry that runs a file operation awaits
  it, and an entry that changes memory completes at once. `UndoEntryFactory` makes a synchronous entry from
  two delegates.
- **A check per direction is asynchronous.** It returns an `UndoReadiness`, because a workspace edit's check
  opens files and publishes the views' pending text before it compares anything.
- **An entry can have no redo.** `CanRedo` is `false` for a change that cannot be done again after it was
  undone, such as the creation of a room that Tomb Editor undoes by deleting it.
- **A merge** lets the newest entry absorb the one recorded next, so a slider drag is one step (section 2.5).
- **A dispatcher** is optional. It names the thread that an entry touches, such as the one that an editor
  document lives on.
- **A byte estimate** is optional, for an entry that holds a large state (section 2.9).
- **Disposal.** An entry that implements `IDisposable` is disposed when it leaves the history without a
  further run, as the paragraph below lists.

A check answers one of three things. `Ready` lets the run start. `Blocked` says that the entry cannot run now
and may later, as a path that another program occupies does, so the history keeps it. `Obsolete` says that it
cannot run again, as an item that the trash lost does, so the history drops it. The entry decides which of the
two a condition is, and each answer carries a reason. A file operation answers `Blocked` for a path that
already exists and for a copy that changed, and `Obsolete` for an item that is gone.

A history hops to the dispatcher of an entry for the entry's check, run and disposal. An entry that names none
uses the dispatcher of its history, and an entry of a history without one runs on the caller. A synchronous
entry from `UndoEntryFactory` runs on the calling thread unless its history names a dispatcher. A spanning
entry that names none uses the dispatcher of the oldest of its histories that has one. A dispatcher that
rejects or loses the call of an entry refuses the undo or the redo, and the step stays.

The undo of an entry that has no redo drops it and every undone step that was made over it, because those were made
for a state that the undo changed without a way back. A group has no redo when one child has none,
because a redo of only some children would reach a state that never was.

The history disposes an entry when its step leaves for good or an older entry absorbs it in a merge: the step
is beyond a limit, a barrier ends it, a record ends its redo, a failure or an `Obsolete` answer drops it, its
undo has no redo, the host drops it with `Discard`, or its history is removed. An entry is disposed once,
whichever of these comes first, also when its step joined with others, and never while an undo, a merge or an
amend works with it. An entry that holds a detached object releases it there ([section 5 of the integration
design](UndoHistoryIntegrationDesign.md#5-undoing-a-deletion-in-an-object-graph)).

Entries that leave together are disposed from the far end of their list, the oldest done one first. An entry that
mirrors a stack of its own then never finds one below it that is about to leave as well. A fault of a disposal or of a
merge is contained and reaches the `reportFault` that the host gave the tracker, and so does the fault of a handler of
`Changed`, `StepChanged`, `ActiveHistoryChanged` or `RunCompleted`. The message of an exception is code of the host too,
so the result of a failed run names the type of an exception whose message throws. What `reportFault` throws itself is
dropped, because the call would otherwise end between the change of the document and the change of the lists.

These calls come in the order of the changes, across all histories of the tracker, and `RunCompleted` comes
last of what its run owes. A handler or a disposal that changes a history on its thread gets its answer at
once, and what that change owes comes after the rest of what the first one owes. Two threads wait for each
other in none of this, so their events have no order.

An entry is reusable: the same object undoes, redoes and undoes again. Tomb Editor builds a twin entry for the
opposite direction before it runs the undo, which costs an allocation and splits one change over two types.
Section 2.4 shows why the twin is not needed.

### 2.2 Histories and the tracker

A host creates a history per context and keys it by something it already has: a `DocumentUri`, a tree or a
level. The tracker holds the histories, so a spanning entry can find its members:

- **The key comparer belongs to the tracker.** A host that keys documents passes the identity comparer of its
  document store, so two spellings of one path are one history.
- **A key is unique.** Creating a history under a key in use throws, so a caller that may find one calls
  `GetOrCreateHistory`.
- **A history can change its key.** `Rekey` moves it, as a document does when it is renamed. A rekey onto a
  key in use throws, so a host that overwrote a file records a barrier on the history of the overwritten file and
  removes that history first.
- **A history has a creation sequence number,** counted over the trackers of the process. The numbers say
  which history a run inside another run may wait for (section 2.8).
- **Removing a history disposes its entries**, and a spanning entry leaves every history it was on, because it
  cannot undo as a whole.
- **`ActiveHistory` is the one that the focus selects.** The host sets it, and the tracker raises
  `ActiveHistoryChanged`. The commands of the command set act on it ([section 4 of the integration
  design](UndoHistoryIntegrationDesign.md#4-the-command-bridge)).
- **`RunCompleted` reports every undo and redo with its result**, so a key press that reaches a history
  without a command run still tells the host about a refusal. The revert of a group raises none, because its
  caller has the answer.

A history holds the two lists, the saved point, its options and its run lane, and it raises `Changed` when the
lists or `IsDirty` change. `StepChanged` says what happened to each step.

### 2.3 Groups

A group collects the entries of one user action, so a rename that changes four files and renames one is one
step:

- **A group is ambient.** `BeginGroup(description)` opens it for the async flow of the caller, and every entry
  recorded in that flow joins it.
- **A nested `BeginGroup` joins the open group,** so a command that calls another command makes one step, and only the
  outermost call names it. A nested group that outlives the outer one goes on alone, and one that names another author
  joins nothing ([section 6 of the design for several authors](UndoAuthorsDesign.md#6-how-the-engine-keeps-the-order)).
- **A group commits when it is disposed**, whatever happened inside, because the changes that were made are
  made. The command runner disposes the group it opened once the handler ends, so a handler that failed or was
  canceled still leaves the step that undoes what it changed.
- **A group with no entry adds nothing**, and a group with one entry is that entry under the name of the
  group.
- **A closed group collects nothing.** A recorder that arrives after the group was disposed records into the outer group
  that it had joined, as long as that one is open, and otherwise an entry of its own.
- **Children undo in reverse order and redo in recorded order**, so that a child that needs what an earlier
  child made finds it.
- **A group that touches several histories is a spanning step** (section 2.6), and a group in one history is
  a step of that history. A child of a group can touch several histories itself: `RecordSpanning` called
  while a group is open, or given a group, adds the entry to the group as one child over those histories.
- **A group combines the checks of its children.** It asks each child in the order that the children would
  run. The first `Blocked` refuses the group, and the reason names the child.
- **A child that is `Obsolete` leaves the group, and the others run.** The run answers `Incomplete` and names
  the child. After an undo, `UndoStep.PartWithoutUndo` names it too, as a barrier of the group, because
  nothing takes back its change any more. The run also leaves out the children at its place that would run
  after it, unless their checks compare the content. In a redo their undo would bring its change back, and in
  an undo they would write over that change, which no way back restores. A group whose children are all
  obsolete is refused and dropped. To drop the whole group for one child would leave the changes of the others
  in the document without a step, and the next undo would take back what lies under them. Only a capture that
  has another change in its middle leaves no other way, because the two cannot stay without each other: one
  obsolete child refuses the undo of their group and drops it.
- **An open group holds what it changed.** An undo from outside the group that would touch it is refused, because it
  would run under a change that is not finished ([section 4 of the design for several
  authors](UndoAuthorsDesign.md#4-a-change-in-progress-holds-its-places)).
- **A barrier inside an open group** ends the history it was recorded in. The entries already on that history
  are cleared, and the children of the open group that touch it are dropped with them. A barrier that names
  places does so at those places. What becomes of the other children depends on who recorded it:
  - **The flow of the group itself.** The host knows that a part of its action has no undo, so the others stay
    a step. `UndoStep.PartWithoutUndo` has the text of the barrier, and the undo of the step answers
    `Incomplete`.
  - **Anybody else.** Nobody said that half of the action is worth an undo, and "Applied" would claim that all
    of it is gone. So the others leave when the group commits, as a listed step leaves as a whole. A discard,
    a limit, a run that wrote over a change and a capture that could not be recorded do the same.
- **A clear cuts an open group in two.** What it did before belongs to a document that is gone and leaves at
  the commit, in every history. What it does afterward is a step of the new document.

`Blocked` wins over `Obsolete`, because the group can run once the condition passes, and nothing leaves it
until then. Every check runs before any child does, so a child whose precondition an earlier child makes
cannot be checked on its own. Such children are recorded as one entry that checks them together, as the file
changes of a workspace edit are ([section 6 of the integration
design](UndoHistoryIntegrationDesign.md#6-files-and-workspace-edits)).

These rules govern the ambient value, because the command runner starts a run in one synchronous call and
disposes its group in another execution context:

- **The slot holds the groups of the flow, the inner one first.** The runner calls the group factory and then starts the
  handler in one synchronous method, so the handler inherits the slot.
- **A closed group in the slot is passed over.** The disposal runs in the context that finished the run, where
  clearing the slot has no effect on the context that started it, so nothing relies on the disposal restoring
  the slot.
- **The ambient value does reach work that a dispatcher runs after a post.** Both the WPF and the Avalonia
  dispatcher capture the execution context of the poster, so a handler that the UI thread runs later carries
  the group.
- **The ambient value misses some cases.** It misses work queued before the group opened, such as a debounce
  timer that started earlier, and code that suppressed the flow of the execution context.
- **An `async` method keeps its slot to itself.** A group that it opens does not reach its caller, which names
  the group instead.
- **A nested dispatcher frame is a miss too.** Input that a nested dispatcher frame handles, such as a modal
  dialog opened inside the run, inherits the group of the code that opened the frame.

A recorder that can be in one of these cases takes the group from the code that started the work and passes it
to `Record`, as in `history.Record(entry, group)`. The capture request of section 2.4 carries the group the
same way.

### 2.4 Capture and the swap entry

Most changes of an editor have one shape: the state before, the change, the state after. Tomb Editor writes a
class for each, such as `TransformObjectUndoInstance`, that captures the state in its constructor, restores it
in its undo action, and builds a twin that captures the state again. A capture makes that structural:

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

- **The capture takes the state before the change** when it begins, and `Commit` records one entry. The disposal does
  the same when no commit came before it, so a change that failed halfway is a step that takes it back, and one that was
  put back leaves no entry. `EndUnchanged` says that the host changed nothing, and then the history stays as it is.
- **The entry swaps.** An undo captures the state now, applies the held state and holds the captured one. A
  redo does the same, so one entry serves both directions, and the redo state is whatever the state was when
  the undo ran.
- **The check receives the held state**, because the question is often whether the state fits the object as it
  is now, as it does for the geometry of a room whose size changed. A request with no check is `Ready`.
- **An unchanged state records nothing.** `Commit` compares the captured state with the state now, through the
  comparer of the request or, with none, the default equality of the state. A drag that ends where it started
  leaves no entry, unless another change was recorded in the same places meanwhile and becomes one step with it.
- **The state is a copy that the entry owns.** Each step costs the size of the state, so a change that touches
  a part captures that part, as `ChangeObjectPropertyUndoInstance` of Tomb Editor does for one object. The
  entry never disposes a state.
- **A request can name its group and its dispatcher.** The group joins the entry to a group that the ambient value does
  not reach (section 2.3), and the dispatcher runs the undo and the redo on the thread that the object belongs to. The
  begin and the end of the capture read the state on the thread of the caller, where the change is made.

An add or a remove is no swap, because removing an object and adding it again are different operations. Such
an entry holds two delegates, which `UndoEntryFactory` makes from synchronous or asynchronous code, and an
entry made from one delegate has no redo. [Section 5 of the integration
design](UndoHistoryIntegrationDesign.md#5-undoing-a-deletion-in-an-object-graph) shows how a removal records
the links that it cut.

### 2.5 Merge

`TryMerge(newer)` runs on the newest entry of the author with the entry that was recorded after it. It returns `true`
when the newest absorbed it, in which case nothing is pushed and the absorbed entry is disposed:

- **Only a plain entry merges.** A group is never merged into or from, because its children are one decision.
- **Nothing merges across an undo or a redo of a step of the same author, nor across a barrier or a save.** An
  undo or a redo ends the run of its author and leaves those of others. A merge into the entry that the file
  holds would make the saved state unreachable, so a save seals the newest entry. The entry stays sealed when
  the save failed or its point is lost later, so what one undo takes back does not depend on that.
- **Nothing merges past a change of the same place,** by whoever made it. A step of another author in another place
  does not end the run.
- **A swap entry merges by key.** A capture request takes an optional merge key, and entries with equal keys
  merge by keeping the older held state and discarding the newer one. The places of the older entry have to
  cover those of the newer one, because the older state brings back nothing else. A drag that records a
  capture for each move is one step, because the state to return to is the state before the drag.
- **`TryMerge` runs outside the lock,** as all code of a host does. The history keeps both entries and their places
  until the answer, so no undo and no other record comes between the two.

An editor adapter merges only a run of typing through this call, because the engine defines its own steps and
the adapter joins them by its own rule ([section 3.2 of the editor
adapters](UndoHistoryAdaptersDesign.md#32-the-recorder)).

A change that continues the newest entry adds no step through `TryAmendNewest(entry, extend, group)`. The
history decides first and calls `extend` only when it agrees, because an entry that it declined must stay as
it was. It then reads the text and the size of the entry again, so a step never shows the text of one change
before. `extend` is code of the host and runs outside the lock, while the step is in use and its places are
held, as for `TryMerge`. The step of the entry then counts as changed now, as after a merge, and the saved
point stays where it was. The change has to stay at the places of the entry. `group` is the optional group of
`Record`.

A call made while an undo or a redo runs in the calling flow returns `false`, because the change belongs to
the running entry, and so does a call that names a group which a running entry opened. Otherwise, the explicit
`group`, or the group that the calling flow has open, answers before every other check when it holds a child
for this history. The answer is `true` when the entry is the last child for this history, because the group
commits the entry with the state after the change. It is `false` for another child, for one that the last save
holds and for one whose places a later change touched. A child of several histories stands for its places in
all of them, so each is asked.

Without such a group, the call succeeds when a step of this history alone ends with the entry. It returns `false` and
changes nothing in these cases:

- The last save holds the entry, because a save seals the newest entry.
- A later change touched a place of the entry, also one of a group that is open or one whose step was dropped alone, or an
  open capture holds a place.
- The history is removed.
- A run, a merge or another amend uses the entry.
- The step of the entry spans several histories, or no step ends with it.

### 2.6 Spanning steps

A move in the explorer, the typing in `a.lua`, the typing in `b.lua` and a rename across both files fall in
different histories, and the last one is a spanning step:

```text
history a.lua     history b.lua     history explorer
  Typing            Typing            Move "notes"
  Rename symbol     Rename symbol
```

The two `Rename symbol` rows are one step. The rules follow from that:

- **A spanning step runs only when nothing lies over it in any history it spans.** Without places, this makes it the
  newest step of each. Otherwise the call is `Refused`, and `UndoResult.BlockingStep` names the step to undo first
  and its history. A host can then say "Undo 'Typing' in b.lua first". Nothing lies in the way of that step, because the
  search goes on through the histories until it finds one that can run.
- **The history never undoes the step in the way on its own**, because the user asked for one step.
- **Redo mirrors undo.** A spanning step redoes only when it was made over no other undone step in any history it
  spans.
- **A record ends the redo in its history**, and a spanning step that leaves one redo list leaves all of them,
  because it cannot be done again as a whole.
- **A spanning step that leaves one undo list leaves all of them.** A limit, a barrier and the removal of a history
  each do it, because a step that part of its histories dropped cannot undo as a whole. The steps that it was
  made over leave with it in each history, because nobody can undo below a change that stays.
- **A refused spanning step offers escapes, so it never wedges the histories it spans.** Without one, typing
  in `b.lua` after a rename would refuse the undo in `a.lua` for good. The host chooses one of these escapes,
  and neither call runs unprompted:
  - `UndoHereOnlyAsync(step)` undoes the part of the step that belongs to this history. A child that touches
    several histories ties them together, so the call refuses a group that ties this history to another,
    because that child cannot be cut. It also refuses any other spanning step.
  - `Discard(step, description)` drops the step from every history it spans without running it, and each of them shows
    the description when its list ends there. The older steps that it was made over are dropped too, because the
    change under which they lie stays. The later steps stay.

  The host can also undo the step that the result names and try again, until the result names no other one.
  The part that `UndoHereOnlyAsync` cuts is checked first, and the cut comes with the start of its first
  entry, so a part that is blocked, canceled or refused before leaves the step whole. When that entry then
  refuses, the parts are one step again, unless another flow used the rest or a history dropped its own part
  meanwhile. A part of which every entry is obsolete is cut and dropped, as any such step is. The rest of the
  group stays as a step of each other set of tied histories, at the place in the order that the whole had.

### 2.7 The saved point

A save records which changes are done as the state that the file holds, and `IsDirty` tells whether other
changes are done now. An undo back to the saved step therefore reports no unsaved changes, and a set needs no order,
which two authors who undo beside each other do not have.

- **A new history starts at its saved point**, because the host opens a document in the state it read. A host
  whose document has no file yet calls `MarkUnsaved()`, and the document history tracker does it for a
  document that has no file.
- **A save has a begin and an end.** `TryBeginSave()` gives a handle, and the save counts as failed until the
  host says that the file was written, so no exception leaves a clean history beside a broken file. An undo
  keeps it out also when one of its own entries makes the call, because the entry has done a part of its
  change. `MarkSaved()` is for a history that follows a document store, which saves on its own.
- **Clearing the entries of one history keeps the point where the file holds them.** `ClearOwnEntries()`
  changes no text, so dropping steps that are in the state of the file changes nothing. The point is lost when
  a dropped step is in another state than in the file. A step that stays next to a dropped one was made for a
  state with that change or without it, so its next undo or redo leaves a state that the file need not hold,
  and the history is dirty then.
- **A history is dirty while an entry of a run works in it,** because the document is between two states, of
  which the file holds one at the most. The run moves its step at its end, and the set of the done changes
  answers again.
- **A barrier loses the point,** because the document holds a change that no step describes.
- **A change can leave the saved state without a path.** A step that is dropped while it is done and the file does
  not hold it, or a record that ends the redo of a step that the file holds, leaves the state unreachable, so `IsDirty`
  stays `true` until the next save.
- **A user who saves, undoes and types loses the saved state.** The undo moved a saved step to the redo list, and the
  typing ends its redo.
- **A limit that drops a step of the file keeps the point,** because the undo of the later steps returns to that state.
- **A group that was saved while it was open** is clean until it goes on. The commit keeps the point, and the undo of
  the group makes the history dirty.
- **A save in the middle of a change loses the point.** While an entry of a run works, a capture is open or an
  entry is extended, the file can hold a half of the change, and nothing tells the history which half.
  [Section 6 of the design for several authors](UndoAuthorsDesign.md#6-how-the-engine-keeps-the-order) has the
  rule.
- **A document history follows the store.** `IsDirty` of the document store compares content and stays the authority for
  a document, because typed text that equals the saved text is clean whichever steps led there. The document history
  marks nothing in the flow of an undo, because the set of the done steps answers there already. The saved point serves
  a history that has no content to compare, such as a level or a tree.

### 2.8 Running an entry

An undo or a redo returns an `UndoResult`: an `UndoOutcome`, the description of the step, its authors, and a message. A
token that was canceled is reported as `Canceled` at every point the history can observe it, and the call
never throws for it.

| Outcome | Meaning | The history afterward |
| --- | --- | --- |
| `Applied` | The entry ran in the asked direction. | The entry moved to the opposite list. |
| `NothingToApply` | No entry waited; after a barrier, the message names it. | Unchanged. |
| `Refused` | A check said `Blocked`, every entry is `Obsolete`, an entry threw `UndoRefusedException` before it changed anything and the children before it ran back, a step or a change in progress is in the way, one author asked for the joint step of several, the call came from inside a run that holds the history or a history that its next step spans, or the next step came or changed after the call. | The step stays, except one whose entries are all `Obsolete`, which is dropped from every history that holds it. A call from inside a run changes nothing. |
| `Failed` | An entry threw an exception other than `UndoRefusedException` or the cancellation that the token asked for, and no check of its content says that nothing changed, or a child of a group refused and an earlier child could not run back. | The step is dropped, and every history it was on gets a barrier at its places. |
| `Canceled` | The token was canceled before any change. | Unchanged. |
| `Incomplete` | A part of the action has no way back. An undo answers it for a step whose group recorded a barrier itself, and an undo or a redo for a step with an `Obsolete` entry, and the step moves to the other list. A revert of a group also answers it when a barrier or a clear dropped entries of the group, a step over them left for good, a run of another flow wrote over them or a capture in it could not be recorded. | The entries that remained are undone, and the document keeps what no entry takes back. |

- **One run lane per history.** A run waits for the run before it on the same history, so a slow explorer undo
  does not hold back the typing undo of a document.
- **The runs of a history keep the order of their calls,** also when the next step spans several histories.
  Undo, undo, redo and redo in a row therefore end where they began, whichever steps they meet.
- **A call that waited never takes what came after it.** It chooses its step when its turn comes, so two quick
  undo calls take two steps. A step that came to the history after the call, or took in a later change, is
  refused, because nobody asked to take that back. The call notes one number, the last one that the tracker
  counted, and every change on a list knows the number at which the list took it in. The call does not go on
  to an older step, because the user would not know what the key takes back. The result names no `Step`, so no
  host offers to discard the newer one.
- **A run takes all its histories in one moment.** A call first waits for its own history, because only then
  it is known which step is the next one. It then waits until every history of that step is free, holds none
  of them meanwhile, and asks for the step again after each change. Two calls whose steps span the same
  histories cannot wait for each other so. What comes later to one of these histories waits behind the call,
  so other runs cannot pass it forever.
- **The step begins in the moment in which its run gets the histories,** under the lock, so nothing comes
  between the choice of the step and its start. When the first entry starts, the run gives back the histories
  that none of its entries belongs to, such as those of the rest of a step that `UndoHereOnlyAsync` cut, or
  one in which a group lost everything before its revert.
- **A run inside another run waits only for a newer history,** one that was created after every history that
  the runs around it hold. It takes any other one that is free, and a busy one refuses the call. It passes the
  calls that wait, because they can wait for the run around it.
- **Two trackers share these rules.** An entry of one tracker can undo in another one, whose entry can come
  back, so the mark of a run and the order of the histories count for the trackers of the process together.
  What such an entry records in the first tracker belongs to the entry that runs there, unless a handler
  started the undo between them.
- **A run never waits for itself.** A call of `UndoAsync`, `RedoAsync` or `UndoHereOnlyAsync` from the flow of
  a run, for a history that the run holds, would wait for the lane of the run that waits for it. The run marks
  its flow, as it does for the running entry, and a call that finds the mark of a run that holds its history
  answers `Refused` before it takes a lane. A run holds the histories of its entry, so a spanning entry covers
  all of them. A call for a free history whose next entry spans a held history is refused as well, because the
  entry would wait for the held lane. A history that no run of the flow holds and whose next entry spans none
  that a run holds is not refused. A run remembers the run whose flow started it, so an undo that an entry
  starts on another history cannot call back into the history of the first run, also from a flow that the
  inner run left behind and that calls after the inner run ended, as long as the first run lasts. The refusal
  comes before the token is looked at, as it does in the file-operations service. The mark ends with the run,
  and a flow that suppressed the capture of the execution context carries none, so those queue behind the run
  as any other call does. A call that the run starts and does not await is inside the run too, so it is
  refused and not queued.
- **The run is check, then change.** It takes the lanes, confirms that nothing lies in the way of the step in any
  history, and checks each child on its dispatcher before it runs the children in order. A spanning step that is
  `Blocked` or `Obsolete` is judged by its group check (section 2.3). A check takes time, so the history asks the rules
  again when the first child starts, on the dispatcher of that child and with nothing in between.
- **Only an entry that ran can fail.** A check changes nothing, so one that throws damages nothing and must not cost
  the user every older step. The exception is reported and counts as `Blocked` with its message, whatever the
  siblings answer.
- **An entry can fail and change nothing.** It throws `UndoRefusedException` when it refused before it changed
  anything, or `OperationCanceledException` when its token was canceled before the first change. The history
  maps them to `Refused` and `Canceled`, with no barrier. A cancellation that the caller did not ask for, such as a time
  limit of the entry, counts as any other exception, as it does for a command and for a view: the history cannot tell
  whether the entry had changed something, and an entry that knows refuses.
- **A step runs as a whole or stays.** When a later child of a group refuses, the children before it run in
  the other direction, the last one first. The lists never moved, so nothing on them has to go back: the step
  keeps its place among the steps of others, the saved point holds again, and the only event is the refusal.
  The run keeps its histories meanwhile, so whoever waits for one finds the step where it was.
- **The way back never writes over a change.** Each child is asked for the other direction first, and the
  history asks on the thread of the child, right before it runs, what came to its places since. The run
  notes that itself, because a step that came can have left again. A change over the child, a barrier there, a
  `Clear`, a child without a redo, one that is blocked or obsolete and one that throws end the way back, and
  the run is then the failure that it would have been without it. The message names both reasons. The loss of
  the step alone does not end it, because that says nothing about the places of the child.
- **An exception says nothing about the state,** so an entry that threw one of another type counts as half
  done, alone in its step or not. Only the undo and the redo checks of one that declares `ChecksContent` can
  tell, so it is asked again, and the run is a refusal when it is still ready. A child that says that it
  refused after it changed something breaks its promise. The history believes it, and only a child before it
  that checks the content of the same place finds out.
- **A change over a child that is still to run stops the run** when that child checks the content, because it
  was asked before the change came. What ran runs back, and the run fails when that is not possible. A child
  without that declaration writes over the change, because a step half applied is worse. It can run back
  later, because its place then holds what it left there itself.
- **A run that changed state is never canceled halfway.** After a child of a group completes, the later
  children receive a token that is never canceled, because a group half applied is worse than one applied. The
  caller's token reaches the checks and the first child only.
- **A failure sets a barrier.** The entry may have changed part of the state, so each history it was on drops the
  steps that overlap its places, done and undone, and loses the saved point, because those steps were made for the
  state before.
- **A failed run names its barrier.** The barrier takes the description of the failed run, such as
  `the failed undo of "Rename symbol"`. The result carries the message and the exception, and the command set
  makes the command fail, so that a host hears of it through the channels it already watches.
- **`RecordBarrier(description)` is for an operation that cannot be reverted**, such as a permanent delete. It
  empties both lists of the history it names, or drops what overlaps the places that the call names. The description
  is what the host shows when the list ends there: `NothingToApply` carries "Nothing to undo after {description}". A
  barrier removes a spanning step from every history it was on.
- **`BarrierDescription` is public and read under the gate.** A host that shows why Undo is disabled needs the text
  that a refused run carries in its message, without running anything. The getter locks like `CanUndo`, and every
  change of it marks the history changed, so `Changed` is the refresh signal and the tracker gets no event of its own.
- **The text names the barrier that bounds an empty undo list, or it is `null`.** A record leaves the text, so
  a barrier that entries sit above shows again after an undo takes them back. An entry that leaves the oldest
  end of the undo list without running clears it, as a step beyond a limit, a spanning step that another
  history dropped, `ClearOwnEntries` and the drop of an obsolete step do, because the list then ends at a loss
  that the barrier did not cause. A step that an undo uses when a barrier drops it leaves at the end of the
  undo, and the history then names that barrier. The oldest end is the last step of `UndoSteps`. A removed
  history has no text. The getter returns `null` while the list holds an entry, so a host reads the value
  without a `CanUndo` guard. The runner's message reads the same field, so "Nothing to undo after" never names
  a barrier that the list has moved past.
- **`Clear()` forgets every entry and any barrier**, as a host does when it closes the folder or replaces the
  level that the history belongs to. It leaves the saved point where it was, unless the document is halfway in
  a change or a save is on its way (section 2.7). An open capture leaves no step then, and ends the history at
  its places like any capture that is covered, because its preview may write into the next document. A call
  that waits for its turn finds no step, because it was made for the document before. `UndoTracker.Clear()`
  does it for every history.
- **A dropped step takes the older steps along that it lies over**, by [rule
  4](UndoAuthorsDesign.md#3-one-list-in-the-order-of-the-changes). An obsolete step and
  those that `ClearOwnEntries` drops leave the ones behind whose entries compare the content.

### 2.9 Depth and what a host reads

Each history keeps at most `MaxDepth` steps of each author and drops the oldest first. A group counts as one.
The default is 100, and a value less than 1 throws, because a history always keeps its newest step.
`UndoHistory.MaxDepth` changes the depth later. A smaller one drops the oldest steps by the same rule as a
record does.

The unit is the step and not the byte, because the step is what the user counts. An entry that holds a large
state estimates its bytes, and a history with `MaxEstimatedBytes` also drops the oldest steps beyond that
budget. The budget counts the done and the undone steps, because both hold memory, and the step with the last change
stays even when it alone is larger. The entries of a dropped step are disposed, and a spanning step leaves every
history (section 2.6).

No limit takes the step that an undo would run next or the one that changed last. Only what comes to the lists
or grows there makes older steps leave, and so does a smaller depth. An undo or a redo moves a step that the
history holds already, so no step leaves for it, not even where the history is above its depth until the next
record. A long group can be the oldest step and one of these, and the history then holds more than
its options say ([section 5 of the undo for several
authors](UndoAuthorsDesign.md#5-what-the-rules-mean-for-the-rest-of-the-package)).

A host that shows a drop-down of steps reads `UndoSteps` and `RedoSteps`, in the order in which repeated calls
take them, and hands each step that the user picked to `UndoAsync(step)`, so a step that comes meanwhile
stays. `NextUndo` and `NextRedo` serve a menu item.

### 2.10 Threads

- **Recording and reading are thread-safe.** A file operation finishes on a pool thread and records there, and
  a history reads from the UI thread.
- **Runs continue on the caller's context.** The history awaits with `ConfigureAwait(true)`, so an entry that
  touches an editor resumes where it started.
- **A change from outside the run takes effect at once.** A record, a barrier, a clear, a save and a removal count from
  their call, so the lists show the order of the changes. The step that the run moves stays until the run ends, because
  its entries are in use, and what the change means for it is done then.
- **A record during a run ends the redo that it contradicts.** An undo that moves a step to the redo list drops that
  step at its end when the record had the same author or overlapped its places, because the step would sit above a state
  that came after it. A redo leaves the redone step below the record.
- **No code of the host runs under the lock,** neither an entry, a comparer or a merge nor a handler, a disposal, the
  reporter of faults or the synchronization context that a wait goes back to. A host can take its own locks in all of
  them.
- **A change that the run makes is no step of its own.** The run marks its async flow with the entry it moves,
  so a group that a recorder creates in that flow, such as the engine group of a replacement, belongs to that
  entry and records no new step.
- **`UndoTracker.RunningEntry` names the entry that a run moves.** A recorder asks it before it records a
  change. A handler of the history finds none there, because it is no part of the entry that made the event
  come.
- **The marker belongs to the run, not to the flow.** A flow that the run forked and that outlives it, and a
  dispatcher thread that the run called, see no running entry once the run ended, so their records are steps
  again.
- **`Changed` is raised on the thread that changed the lists, outside the lock.** A handler that touches the
  UI marshals, and the command set coalesces the notifications it forwards ([section 4 of the integration
  design](UndoHistoryIntegrationDesign.md#4-the-command-bridge)).
