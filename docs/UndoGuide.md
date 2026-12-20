# Undo and redo

`Nickelony.Toolkit.Undo` keeps one undo history per context, such as a document, a tree or a level, and joins
the histories so that every user action undoes and redoes as one step, in the order the actions were made. The
package references only `Nickelony.Toolkit.AsyncCoordination` for the dispatcher contract, so an application
with no code editor and no command runner takes it alone.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Undo --prerelease
```

An action opens a group, and every entry recorded while the group is open joins it:

```csharp
using Nickelony.Toolkit.Undo;

UndoTracker tracker = new();
UndoHistory level = tracker.CreateHistory("level");

int volume = 3;

using (tracker.BeginGroup("Mute"))
{
    int before = volume;
    volume = 0;

    level.Record(UndoEntryFactory.Create("Set volume", () => volume = before, () => volume = 0));
}

UndoResult undo = await level.UndoAsync();                          // volume is 3 again
Console.WriteLine($"{undo.Outcome}: {level.NextRedoDescription}");  // Applied: Mute
```

A menu item reads `NextUndoDescription` and `NextRedoDescription`, and a drop-down of steps reads
`UndoDescriptions` and `RedoDescriptions`, newest first.

## Entries

An `IUndoEntry` is one finished change that can be undone and done again. The same object undoes, redoes and
undoes again, and the history disposes an entry that implements `IDisposable` when the entry leaves it without
a further run.

- **A description** names the change, such as "Rename symbol".
- **Undo and redo are asynchronous** and return a `ValueTask`, so an entry that runs a file operation awaits
  it, and an entry that changes memory completes at once. `UndoEntryFactory` builds an entry from two
  delegates, and from one when the change has no way back.
- **A check per direction** returns an `UndoReadiness`, whose `UndoReadinessKind` is `Ready`, `Blocked` or
  `Obsolete`. `Blocked` says the entry cannot run now and may later, as a path that another program occupies
  does, so the history keeps it. `Obsolete` says it can never run, as an item that the trash lost does, so the
  history drops it.
- **`CanRedo` is `false`** for a change that cannot be done again, such as the creation of an object that its
  undo deletes. The undo drops such an entry and empties the redo list, because the entries on it were made
  for a state that the undo changed without a way back.
- **A dispatcher** names the thread that the entry touches. The history runs the check, the undo, the redo and
  the disposal there. An entry that names none uses the dispatcher of its history, and an entry of a history
  without one runs on the caller.
- **`TryMerge`** lets the newest entry absorb the entry recorded next, so a run of typing is one step. Nothing
  merges across an undo, a redo, a barrier or the saved point, and a group never merges.
- **`UndoHistory.TryAmendNewest`** lets a recorder extend the newest entry over a change that continued it, so the
  change adds no step. It returns `false` at the saved point, because a save seals the newest entry.

An entry that finds its precondition missing before it changed anything throws `UndoRefusedException`. The run
ends as a refusal and sets no barrier.

## Groups

`UndoTracker.BeginGroup` opens an `UndoGroup` for the async flow of the caller. A nested call joins the open
group and returns a handle whose disposal does nothing, so a command that calls another command makes one
step, and only the outermost call names it.

- **A group commits when it is disposed**, whatever happened inside, because the changes that were made are
  made.
- **A group with no entry adds nothing**, and a group with one entry is that entry under the name of the
  group.
- **Children undo in reverse order and redo in recorded order**, so a child that needs what an earlier child
  made finds it. A group asks each child for its check before any child runs, and an obsolete answer wins over
  a blocked one.
- **A group that touches several histories** is one entry on the lists of all of them.
- **A closed group collects nothing.** A recorder that arrives after the disposal records an entry of its own.

The ambient value is the open group, which the tracker keeps in an `AsyncLocal` and `UndoHistory.Record` reads when it is
given no group. It reaches the awaits and the pool threads of the flow, and it misses work that was queued
before the group opened, code that suppressed the flow of the execution context, and input that a nested
dispatcher frame handles. A recorder that can be in one of these cases takes the `UndoGroup` that `BeginGroup`
returned from the code that started the work and passes it to `UndoHistory.Record(entry, group)`, or to
`UndoTracker.RecordSpanning(entry, histories, group)` for an entry over several histories.

### Taking a group back

`UndoGroup.RevertAsync` undoes what the group collected, newest first, and closes it without adding a step, so an
action that must apply whole or not at all takes back its first changes when a later one fails. The lists of the
histories do not change, so the user keeps the redo list that a commit and an undo would have cleared.

```csharp
UndoGroup group = tracker.BeginGroup("Raise floors");

if (TryRaiseEveryFloor())
{
    group.Dispose();
}
else
{
    UndoResult result = await group.RevertAsync();

    // Applied: nothing of the action is left. Any other outcome kept what the group held as its disposal would, set a
    // barrier, or left part of it with no step, and says why.
    if (result.Outcome != UndoOutcome.Applied)
        ShowWarning(result.Message);
}
```

- **The group is closed once the call returns,** whatever the outcome, so a later disposal does nothing.
- **A refusal takes nothing back.** A check that answers blocked or obsolete, a token canceled before any entry ran, a
  call from inside a run that holds a history of the group, and a history that another flow changed after the group
  collected its first entry there, such as an edit of the user, run no entry, and the group commits what it holds as
  its disposal would. A change of the history that still waits for a run on another history refuses the revert too, so
  a revert never undoes over a newer change. The commit waits for the runs on the histories, so a barrier or a clear
  that lands first still drops entries, and the message names a drop that came before the call returned.
- **A save inside the group leaves the history dirty.** The file holds what the entries did, at a state that no revision
  names, so the commit and a revert that ran its entries both forget the saved point of a history that was saved while
  the group held its entries.
- **A failure sets a barrier.** A check or an entry that throws drops the entries and sets a barrier on every history
  they touch, as a failed undo does.
- **A dropped entry makes the revert `Incomplete`.** A barrier, such as a failed undo of another flow, or a clear drops
  the entries that an open group holds for the history it empties, and the document keeps what they did. When it runs the
  entries, the revert takes back those that remain and answers `Incomplete`, never `Applied` or `NothingToApply`, and the
  message says that the document still holds part of the change. A drop followed by a refusal or a failure answers
  `Refused` or `Failed`.
- **Only the outermost handle reverts.** A nested handle (`UndoGroup.IsNested`) throws, because an outer call owns the
  step.

## Capture

Most changes of an editor have one shape: the state before, the change, the state after. A capture reads the
state before the change, and `Commit` records one entry that swaps the states in either direction:

```csharp
using UndoCaptureHandle<int> capture = level.BeginCapture(
    new UndoCaptureRequest<int>
    {
        Description = "Move slider",
        CaptureState = () => slider.Value,
        ApplyState = state => slider.Value = state,
    }
);

slider.Value = 8;
capture.Commit();
```

- **A capture disposed without `Commit` records nothing**, and a state that equals the state before records
  nothing.
- **The redo state is the state when the undo ran**, because an undo captures the state now before it applies
  the held one.
- **`CheckState` receives the held state**, so the entry refuses a state that does not fit the object now.
- **Equal `MergeKey` values merge** by keeping the older held state, so a drag that records a capture for each
  move is one step that returns to the state before the drag.
- **`UndoCaptureRequest<TState>` takes a `Dispatcher`, a `Group` and an `EstimateBytes` function** for a
  thread-affine object, a flow that the ambient group does not reach and a state that costs memory.

An add or a remove is no swap, so it records an entry of its own.

## Authors

An author tells apart the steps of different actors that edit one history, such as the user, a script, an
automation or an AI agent. A host with one actor never meets it: a step has no author unless the host gives one.

```csharp
using (tracker.BeginGroup("Raise sectors", "assistant"))
    level.Record(raiseEntry);

UndoResult undone = await level.UndoIfAuthorAsync("assistant"); // NotByAuthor when the newest step is not its own
```

- **The author is an id that the host chooses**, such as `"user"` or `"assistant"` (examples), not a person's name,
  and the history compares two authors as ordinal strings.
- **A plain step takes `IUndoEntry.Author`**, which `UndoCaptureRequest<TState>.Author` sets for a capture. A group
  step takes the author of `BeginGroup`, and the authors of its children are not read.
- **The history shows the authors** beside the descriptions: `NextUndoAuthor`, `NextRedoAuthor`, `UndoAuthors` and
  `RedoAuthors`. `UndoResult.Author` names the author of the step that a run concerned.
- **Two entries of different authors never merge.**
- **`UndoIfAuthorAsync` and `RedoIfAuthorAsync` never run a step of another actor.** They check the author of the
  newest step under the lock that every record takes, and answer `NotByAuthor` and change nothing when the step has
  another author or none, so an actor undoes its own steps by calling until the outcome is no longer `Applied`.
- **`CountNewestUndoStepsBy` reads one moment**, such as for a prompt that says how many steps are an actor's own,
  and a record from another flow can land before the undos run.

## Several histories

A rename across `a.lua` and `b.lua` is one group that touches both histories, so one entry sits on both lists.
The entry runs only when it is the newest entry of every history it spans, in the undo list for an undo and in
the redo list for a redo. Otherwise, the `UndoResult` is `Refused` and names the first history with an entry
above it (`BlockingHistory`), the description of its newest entry (`BlockingDescription`) and the number of
entries above the spanning entry in it (`BlockingEntryCount`), so a host can say "Undo 3 steps in b.lua
first". The history never undoes the blocking entries on its own.

A blocked spanning entry offers three ways out, and the host chooses:

- **Undo the blocking entries** as many times as `BlockingEntryCount` says, and try again.
- **`UndoHereOnlyAsync`** undoes the part that belongs to this history. It is available for a group in which no
  child ties this history to another history. The rest of the children stay as an entry of each other history,
  below the entries that blocked them, and a child that touches several histories keeps them together. A group that
  ties this history to another through a child is refused, and so is any other spanning entry, because its change
  cannot be cut. The part is checked before anything is cut, so a part that is blocked is refused and leaves the
  step whole.
- **`DiscardNewest`** drops the newest entry from every history it spans without running it, and records a
  described barrier in each of them. The entries older than it are cleared, and the entries above it stay.

A record clears the redo list of its history, and an entry that leaves one list leaves all of them: an
eviction, a barrier and the removal of a history each do it, because an entry that part of its histories
dropped cannot undo as a whole. `UndoTracker.RecordSpanning` records one entry on several histories directly, and
as one child of the group that is open in the flow or of the group that the caller passes, so a step can hold both
single-history and spanning children.

The tracker creates the histories under keys. `CreateHistory` throws for a key in use, `GetOrCreateHistory`
finds or creates, `Rekey` moves a history to a new key as a document does when it is renamed, and
`RemoveHistory` disposes its entries. `UndoTrackerOptions.KeyComparer` makes two spellings of one path one
key. `ActiveHistory` is the history that the focus selects, which the host sets.

## The saved point

`MarkSaved` records the state that the file holds, and `IsDirty` tells whether the history is
anywhere else. An undo back to the saved entry reports no unsaved changes, and a redo past it reports some. A
new history starts at its saved point, and `MarkUnsaved` is for a document that has no file yet. A barrier
loses the point, and so do a record that clears the redo list that holds the saved state and a
[group](#taking-a-group-back) that was saved while it held entries of the history, so `IsDirty` then stays
`true` until the next `MarkSaved`. `ClearOwnEntries` keeps the point while the
history is at it, because it changes no text. A save seals the newest entry, so nothing merges into the entry
that the file holds.

## Barriers and failures

`RecordBarrier` is for an operation that cannot be reverted, such as a permanent delete. It empties both
lists, and the description is what the host shows when the list ends there: `NothingToApply` carries "Nothing
to undo after" and the description. `Clear` forgets every entry and any barrier, as a host does when it closes
the folder.

`UndoHistory.BarrierDescription` is that description for a host that shows why Undo is disabled, such as a tooltip
"Nothing to undo after permanent delete", without running an undo. It names the barrier that bounds an empty undo list,
or `null`, so a host needs no `CanUndo` guard: the value is `null` while the list holds an entry, and on a new history.
`RecordBarrier` sets it, and so does a failed run, which names itself (`the failed undo of "Rename symbol"`) on every
history of the entry, and so does `DiscardNewest` when it drops an entry, on every history of that entry. A later
barrier replaces it, and `Clear` and `RemoveHistory` reset it. So does an entry that leaves the oldest end of the undo
list without running, because the list then ends at a loss that the barrier did not cause: an eviction, a spanning
entry that another history dropped, `ClearOwnEntries` and an obsolete entry that was dropped. The runner's "Nothing to
undo after" message follows the same value. A record, an undo, a redo and a save leave it, so a barrier that newer
entries sit above shows again once an undo has taken them back. The read takes the lock of the tracker like `CanUndo`,
so any thread may read it, and every change of it raises `UndoHistory.Changed` after the value is set, which is the
event that a tooltip refreshes on. A barrier that waits for a run shows after the run ends.

An undo or a redo returns an `UndoResult`, and a canceled token never throws:

| `UndoOutcome` | Meaning | The history afterward |
| --- | --- | --- |
| `Applied` | The entry ran in the asked direction. | The entry moved to the opposite list. |
| `NothingToApply` | No entry waited. | Unchanged. |
| `Refused` | A check said blocked or obsolete, an entry refused before it changed anything, a spanning entry has an entry above it, or the call came from inside a run that holds the history or a history that its next entry spans. | A blocked or covered entry stays, and an obsolete one is dropped. A call from inside a run changes nothing. |
| `Failed` | An entry threw, a check threw, or a child threw after an earlier child changed state. | The entry is dropped and every history it was on gets a barrier. |
| `Canceled` | The token was canceled before any change. | Unchanged. |
| `NotByAuthor` | `UndoIfAuthorAsync` or `RedoIfAuthorAsync` found a newest entry of another author or of none. | Unchanged. |
| `Incomplete` | Only a group revert answers it: a barrier or a clear dropped some or all of the entries of the group, and the revert ran the rest. | The entries that remained are undone, and the document keeps what the dropped ones did. |

A run that changed state is never canceled halfway: once a child of a group has completed, the later children
receive a token that is never canceled. `UndoTracker.RunCompleted` reports every result as a
`RunCompletedEventArgs`, so a key press that reaches a history without a command run still tells the host
about a refusal.

## Depth and threads

`UndoHistoryOptions.MaxDepth` keeps at most 100 entries by default and drops the oldest first. A group counts
as one, and zero keeps nothing, which turns the history of one context off. `MaxEstimatedBytes` evicts the
oldest entries beyond a budget that the entries estimate, and it keeps the newest entry even when that entry
alone is larger.

- **Recording and reading are thread-safe.** A file operation records on a pool thread, and the UI reads.
- **Runs continue on the context of the caller**, so an entry that touches an editor resumes where it started.
- **A run waits for the run before it on the same history**, and runs on other histories do not wait. A
  spanning entry takes the lanes of its histories in the order of their creation.
- **A run never waits for itself.** An entry, a check, or a handler of an event that the entry raised can call
  `UndoAsync`, `RedoAsync` or `UndoHereOnlyAsync` of a history that the run holds, such as the history the entry sits
  on or any history of a spanning entry, and wait for the answer. The call would wait for the lane that the run holds,
  and the run for the call, so the history refuses it at once: the result is `Refused`, no entry runs, and the run
  goes on. So is a call of another history whose next entry spans a history that the run holds, because that entry
  needs the lane of the run too. The refusal comes before the token is looked at, so a canceled token still answers
  `Refused`. The run marks its async flow, so what an entry starts inherits the mark, whether or not the entry waits
  for it, and so does a run that the entry starts on another history, which refuses a call of the history of the
  first run in turn. A call of a history that no run of the flow holds, and whose next entry spans none that a run
  holds, is no re-entry and runs. A flow that does not carry the execution context, such as a task started under
  `ExecutionContext.SuppressFlow()`, is not inside the run and queues behind it, which is how a host asks for an
  undo to follow the current one. A flow that outlives the run is not inside it either. A flow that an inner run, one
  that an entry started on another history, left behind is still refused after the inner run ended, as long as the
  outer run lasts; it is no longer inside a run for a record or for `RunningEntry`. `Changed` of the history
  that the run moved is raised after the lanes were released, so an undo that its handler starts is a run of its own.
- **A record from outside is held while a run is in flight on its history** and applies when the run ends. A record
  made in the async flow of the run belongs to the running entry and adds no step, and
  `UndoTracker.RunningEntry` names that entry. Once the run ended, no flow sees it, not even one that the run forked.
- **`Changed` is raised on the thread that changed the lists**, outside the lock, so a handler that touches
  the UI marshals. `ActiveHistoryChanged` is raised on the thread that set `ActiveHistory` or removed the history,
  and `RunCompleted` on the thread that finished the run.
- **A handler that throws is contained.** The three events raise each handler on its own, so a handler that throws
  reaches the `reportFault` of the tracker and neither the caller of the undo, the redo or the record nor the
  handlers after it.

## Other contexts of the toolkit

The histories of the other packages live in the same tracker, so one undo order serves all of them:

- **A tree of files.** `FileOperationService` takes an `UndoHistory` and records each operation in it, and the
  [file operations guide](FileOperationsGuide.md#undo) describes what refuses an undo.
- **An editor document.** `DocumentHistoryTracker` keeps one history for each document that a view shows, and an
  `EditorUndoRecorder` mirrors the undo stack of the editor into it. The
  [undo and redo of a document](DocumentViewsHistoryGuide.md#undo-and-redo-of-a-document) section owns the rules, and its
  [workspace edit section](DocumentViewsEditsGuide.md#undoing-an-edit-across-files) shows a rename that undoes across files as
  one step.

## The command bridge

`Nickelony.Toolkit.Undo.Commands` creates `edit.undo` and `edit.redo` over the active history of a tracker, for the host to
add to its catalog. The undo package references no command package, and the command runner references no undo package.

```csharp
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.Undo.Commands;

using var commands = new UndoCommandSet(tracker, new UndoCommandOptions { Dispatcher = dispatcher });

var runner = new CommandRunner(
    new CommandCatalog([.. yourCommands, .. commands.Commands]),
    new CommandRunnerOptions { Dispatcher = dispatcher, BeginUndoGroup = commands.BeginGroup }
);

commands.Attach(runner);

tracker.ActiveHistory = history; // the host sets it as the focus moves
```

- **The commands follow the active history.** Their availability reads `CanUndo` and `CanRedo`, and the title of a menu item
  or a palette entry is "Undo Rename symbol", from `WithContextTitle`.
- **A command run is one step.** `BeginGroup` is the `BeginUndoGroup` of the runner: it opens a group named by the title
  of the command without a trailing ellipsis, and it opens none for the undo and redo commands, so they record nothing. A query opens none either, as the
  runner decides.
- **A command run can have an author.** A host whose commands run for several actors passes
  `descriptor => commands.BeginGroup(descriptor, author)` as the `BeginUndoGroup`, and `UndoCommandResult.Author` names
  the author of the step that an undo or a redo concerned. `UndoCommandOptions.UndoAsync` set to a call of
  `UndoIfAuthorAsync` limits the undo command to the steps of one actor, and it then answers `NotByAuthor` as data.
- **The commands answer in data.** An applied, refused or empty undo comes back as an `UndoCommandResult`, which names the
  blocking step of a refusal. A canceled run ends as canceled, and a failed run throws, so `CommandRunCompleted` reports it.
- **The notifications are coalesced.** A history raises `Changed` for every keystroke, so the set tells the runner once for
  each turn of the dispatcher in `UndoCommandOptions`, and the runner then reads the titles again. A set that no
  `Attach` connected to a runner tells nobody, so the titles and the availability never refresh.
- **A host can prepare the run.** `UndoCommandOptions.UndoAsync` and `RedoAsync` replace the call of the history, such as one
  that first has the views of a document publish what they hold back. They are called on the thread that runs the
  handlers of the runner, before the first await of the command.
- **A batch is one step.** `BeginBatch` is the `BeginBatchUndo` of the runner: the runs of a batch join its group, the
  runner disposes it to keep the batch and reverts it to take the batch back, and it returns `null` inside a group that is
  open already, so the runner refuses the batch. An undo or a redo command opts out of the group of its run, so a batch
  that holds one ends before it runs. The [commands guide](CommandsGuide.md#batches-and-previews) owns the batch.
- **A command can return its inverse.** `UndoableCommandFactory.Create` takes a handler that answers an `UndoableAnswer` with
  the result and the entry that takes the change back, records the entry in the group of the run, and answers the caller
  with the result alone.

A host that finds a refusal can offer the escapes of the [spanning entry](#several-histories) on its own commands, such as
`UndoHereOnlyAsync` and `DiscardNewest`, because the choice is the host's.

The [undo history design](UndoHistoryDesign.md) records the decisions behind the model and the reasons for
each; its sibling pages, the [editor adapters design](UndoHistoryAdaptersDesign.md) and the
[integration design](UndoHistoryIntegrationDesign.md), record those behind the editor adapters and the bridge
to the command runner.
