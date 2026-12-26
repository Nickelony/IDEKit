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

UndoResult undo = await level.UndoAsync();                            // volume is 3 again
Console.WriteLine($"{undo.Outcome}: {level.NextRedo?.Description}");  // Applied: Mute
```

A menu item reads `NextUndo` and `NextRedo`, and a drop-down of steps reads `UndoSteps` and `RedoSteps`, each
in the order in which repeated calls take the steps. An `UndoStep` has the description of the step, and it
stays the same object as long as the history holds the step.

This page is for one author and one document. A host whose changes come from several people, scripts or
agents, or whose actions change several documents at once, goes on with [several authors and
documents](UndoAuthorsGuide.md).

## Three rules that are easy to miss

- **A handler of `Changed` records nothing.** An undo raises it too, so a handler that records what it derives
  from the document, such as the light of a level, adds a step after each undo. The undo key then takes back
  that step forever, and each record ends the redo. The entry of the change brings what is derived up to date
  itself, or the host does so without a record.
- **The checks of a group all run before its first entry does,** so a check sees what the siblings left and
  not what their undo will bring back. An entry that compares an exact position, such as a line that a later
  sibling moved, would answer `Obsolete`, and the step would be undone without it. Compare only what no
  sibling changes, or leave the check out. An entry that has to compare such a thing finds the siblings that
  run before it in `UndoTracker.EntriesAhead` and judges by what they will leave. For files and documents, a
  [`FileForecast`](LocalPathsGuide.md#what-a-step-will-leave) tells it.
- **`MarkSaved` says that the file holds the document as it is at the call.** A host that writes the file
  while the user goes on working calls `TryBeginSave` instead, or an edit that the file does not hold counts
  as saved. The section on the [saved point](#the-saved-point) shows it.

## Entries

An `IUndoEntry` is one finished change that can be undone and done again. The same object undoes, redoes and
undoes again, and the history disposes an entry that implements `IDisposable` when the entry leaves it without
a further run.

- **A description** names the change, such as "Rename symbol".
- **Undo and redo are asynchronous** and return a `ValueTask`, so an entry that runs a file operation awaits
  it, and an entry that changes memory completes at once. `UndoEntryFactory` builds an entry from two
  delegates, and from one when the change has no way back.
- **A check per direction** returns an `UndoReadiness`. `Ready` lets the entry run. `Blocked` says that it
  cannot run now and may later, as a path that another program occupies does, so the history keeps it.
  `Obsolete` says that it can never run, as an item that the trash lost does, so the history drops it.
- **`ChecksContent` is `true`** for an entry whose two checks compare what they find with what the entry left
  and found there. An entry without it leaves the history when a later step at its place left and kept its
  change in the document. The page on several documents says [when an entry must declare
  it](UndoAuthorsGuide.md#entries-that-check-the-content).
- **`CanRedo` is `false`** for a change that cannot be done again, such as the creation of an object that its
  undo deletes. The undo drops such an entry and every undone step that was made over it, because the undo
  changed the state for them without a way back. `UndoStep.CanRedo` tells a host before the undo, which can
  then ask the user.
- **A dispatcher** names the thread that the entry touches. The history runs the check, the undo, the redo and
  the disposal there. An entry that names none uses the dispatcher of its history, and an entry of a history
  without one runs on the caller.
- **`TryMerge`** lets the newest entry absorb the entry recorded next, so a run of typing is one step. Nothing
  merges across an undo or a redo of a step of the same author, nor across a barrier or a save by anyone, and
  a group never merges. The step then takes the `Description` that the entry has after the merge, so it can
  say "Move 3 objects".
- **`UndoHistory.TryAmendNewest`** lets a recorder extend the newest entry over a change that continued it, so
  the change adds no step. The history calls the action that extends the entry only when it agrees, and reads
  the `Description` and the size of the entry again afterwards. The call returns `false` for an entry that the
  last save holds.

**The check of an entry finds the obstacle,** such as a file that another program holds. An entry can still
find one when it runs, and throws `UndoRefusedException` when it changed nothing yet. The run then ends as a
refusal, sets no barrier and leaves the step where it was.

**The entries of a group that ran before it run back,** the last one first, so the document is as it was too.
An undo does them again and a redo undoes them, each after its check, and no cancellation stops that. The run
ends as `Failed` and the step is lost only when one of them cannot run back:

- It says `CanRedo` is `false`, its check does not answer `Ready`, or it throws.
- Somebody else changed its place since it ran, or a `Clear` ended the history, because running back would
  write over that change or into another document.
- A capture of the group has another entry in its middle, for which only the way of an undo is known.

The message of the failure names the parts that stay as the run left them.

A step can leave the history meanwhile for a reason elsewhere, such as a barrier at another place. What ran
runs back all the same, and the message of the refusal then says that the step is gone.

A group that has an entry without a redo and one that can still be refused records the second one last,
because its undo then runs first.

An exception of another type ends the run as `Failed`, because the entry may have changed a part. Only an entry
that [checks the content](UndoAuthorsGuide.md#entries-that-check-the-content) can tell, so it is asked once
more. One that is still ready changed nothing, so the run is refused as above and `reportFault` receives the
exception.

An entry that gives up at a time limit of its own throws `UndoRefusedException` too, because an
`OperationCanceledException` counts as a cancellation only when the token of the call was canceled, and as any
other exception otherwise.

A check changes nothing, so one that throws loses no step: the exception goes to the `reportFault` that the
host passes to the constructor of the tracker and counts as `Blocked` with its message. A step whose check
answers `Blocked` or throws every time holds up all that it lies over, and `UndoHistory.Discard` gives it up.
The [command bridge](#the-command-bridge) has a command for that.

The factory takes delegates that return nothing, `async` lambdas and methods that return a `Task`, in any
pair, and asynchronous delegates that take the token of the call and return a `ValueTask`. The rest is
optional and the same for all: the [places and the author](UndoAuthorsGuide.md), the two checks and the size:

```csharp
level.Record(
    UndoEntryFactory.Create(
        "Export the level",
        undoAsync: cancellationToken => DeleteExportAsync(path, cancellationToken),
        redoAsync: cancellationToken => ExportAsync(path, cancellationToken),
        checkUndo: () => File.Exists(path) ? UndoReadiness.Ready : UndoReadiness.Blocked("The file is gone.")
    )
);
```

**An entry that is given both checks declares that they [compare the
content](UndoAuthorsGuide.md#entries-that-check-the-content).** The history trusts them from then on to find a
change that no step describes. Two checks that look only for an obstacle, such as a file that is held, need an
entry class of their own, whose `ChecksContent` stays `false`.

The run waits for the task of each of them:

- **A lambda without the token that returns a `ValueTask`**, such as `() => MoveAsync()`, counts as a delegate
  that returns nothing, and nobody waits for it. Write `_ => MoveAsync()` or `async () => await MoveAsync()`.
- **A lambda that starts work and leaves it** has a body in braces, `() => { _work = StartAsync(); }`. Without
  the braces the lambda returns the task, and the run waits for it. When that work waits for the run in
  turn, neither ends.
- **An `async void` method** is refused where the entry is made, and so is an `async` lambda as the
  `ApplyState` of a [capture](#capture).

## Groups

`UndoTracker.BeginGroup` opens an `UndoGroup` for the async flow of the caller. A nested call joins the open
group, so a command that calls another command makes one step, and only the outermost call names it.

- **A group commits when it is disposed**, whatever happened inside, because the changes that were made are
  made. An action that must apply whole or not at all calls `UndoGroup.RevertAsync` when a part of it
  failed, which [takes the group back](UndoAuthorsGuide.md#taking-a-group-back).
- **A group with no entry adds nothing**, and a group with one entry is that entry under the name of the
  group.
- **Children undo in reverse order and redo in recorded order**, so a child that needs what an earlier child
  made finds it. A child that is blocked refuses the whole group.
- **A child that is obsolete is left out, and the others run.** The deletion of a door also cut its link to a
  lever, and the lever is gone for good. The undo then brings the door back without the link. It answers
  `Incomplete` and names the link, and so does each later undo of the step. A step with no other child is
  refused and dropped.
- **The obsolete child takes along the children at its place that would run after it.** At a redo these are
  the ones that were made over it, such as a tint over an import that nothing brings back, because the undo of
  the tint would restore the import. At an undo these are the older ones, because they would write over what
  the obsolete child leaves. Without places, every such child counts. Only a child that [checks the
  content](UndoAuthorsGuide.md#entries-that-check-the-content) is asked itself, and once more when the other
  one says that it is obsolete only as it runs. The redo answers `Incomplete` once. These children have left
  the step then, so the next undo and redo answer `Applied`.
- **A capture with another change in its middle leaves nobody out.** The undo of a group that holds both, such
  as a drag during which the group tinted the same room, runs whole or not at all. One obsolete child refuses
  it and drops the step. When the child says so only as it runs, an undo that ran others before it has failed.
- **A host that wants both or none says so in the entry.** The entry of the door asks for the link too and
  answers `Obsolete` or `Blocked`, or the host records the two changes as one entry.
- **An open group holds what it changed.** An undo or a redo from outside the group that would touch it is
  refused until the group closes. The history is dirty as soon as an open group changed it.
- **Every handle is disposed,** also a nested one. No other call ends a group, so one whose handle is lost
  refuses each undo and save at its places until `RemoveHistory` removes the history.

The open group is an ambient value, which `UndoHistory.Record` reads when it is given no group. It reaches the
awaits and the pool threads of the flow, and it misses work that was queued before the group opened, code that
suppressed the flow of the execution context, and input that a nested dispatcher frame handles. A recorder
that can be in one of these cases takes the `UndoGroup` that `BeginGroup` returned from the code that started
the work and passes it to `UndoHistory.Record(entry, group)`. `UndoTracker.CurrentGroup` is that group, for a
recorder that notes it when a change is made and records the change later. A [method that opens a group and
returns it](UndoAuthorsGuide.md#groups-in-several-flows) needs one more call.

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

- **A capture disposed without `Commit` records what the document holds by then.** So a change that threw
  halfway is a step that can be undone. A host that cancels a drag puts the old state back first, and nothing
  is recorded.
- **`EndUnchanged` is for a host that changed nothing,** such as a text box that got the focus and lost it. It
  records nothing and costs no step, whatever others did meanwhile.
- **`Commit` of a state that equals the state before records nothing,** unless another change was recorded at
  the places meanwhile, or another capture began there and is still open or ends at the same moment. Equal
  states do not show then that the host changed nothing, so the change is recorded, and it becomes one step
  with the other one.
- **`Commit` answers an `UndoCaptureOutcome`.** `NoStep` says that no step takes the change back, which the
  document can hold.
- **`CaptureState` returns a copy.** A function that returns the live object, such as a list that the change
  edits, hands over the same object twice. Both states are then equal, and `Commit` records nothing.
- **The redo state is the state when the undo ran**, because an undo captures the state now before it applies
  the held one.
- **`CheckState` receives the held state**, so the entry refuses a state that does not fit the object now.
- **Equal `MergeKey` values merge** by keeping the older held state, so a drag that records a capture for each
  move is one step that returns to the state before the drag. A key is new for each gesture, such as an
  `object` that the start of the drag creates, because a key that names only the object makes one step of two
  drags. Captures that name [places](UndoAuthorsGuide.md#choosing-places) name those of the whole drag in
  every request, or a drag makes a step for each of them, because the older state brings back nothing else.
- **The capture reads the state on the thread that begins and ends it,** where the host makes the change, and
  an undo and a redo run on the `Dispatcher` of the request. A host whose object belongs to one thread makes
  the whole capture there, the disposal included.
- **`UndoCaptureRequest<TState>` takes a `Comparer`, a `Group` and an `EstimateBytes` function** for a state
  without an equality of its own, such as an array, a flow that the ambient group does not reach and a state
  that costs memory.
- **An open capture refuses an undo at its `Places`,** which are everything by default, because its old state
  is already taken. A record there is not refused, and it becomes one step with the capture, which can be
  undone and not done again.
- **Several flows that change the same places** begin a capture with `TryBeginCapture`, as [taking
  places](UndoAuthorsGuide.md#taking-places-before-a-change) describes. `BeginCapture` asks nobody.

An add or a remove is no swap, so it records an entry of its own.

## The saved point

A save records the state that the file holds, and `IsDirty` tells whether the history is anywhere else. An
open [capture](#capture) is not in the history yet and does not count, because a text box can hold one while
nobody changes anything. A host that asks before it closes a document therefore ends the capture first, with
`Commit` or its disposal, and reads `IsDirty` then. The saved point is the set of the steps that are done, so
an undo back to the saved step reports no unsaved changes, and a redo past it reports some. A new history
starts at its saved point, and `MarkUnsaved` is for a document that has no file yet.

`TryBeginSave` is the call for a host that writes the file itself:

```csharp
if (!level.TryBeginSave("Save", out UndoSaveHandle? save, out UndoStep? holder))
    return $"'{holder.Description}' is still going on.";

using (save)
{
    byte[] content = SerializeLevel();
    save.EndReading();

    await File.WriteAllBytesAsync(path, content);
    save.Complete();
}
```

- **A save counts as failed unless `Complete` is called,** so an exception of any kind leaves the history
  dirty. It also loses the point, because the file can hold a part of what was written.
- **The save holds the whole history until `EndReading`,** so nothing is halfway in what the host reads. A
  change in progress keeps the save out, except the groups that are open in the flow of the caller, whoever
  opened them. An undo, a redo or a revert keeps it out also when the call comes from an entry of that run, or
  from a flow that the entry started, such as an autosave.
- **The saved point is the state at `EndReading`.** Others can work on while the file is written, and what
  they change is unsaved. A change that is recorded before it, while the host reads, loses the point.
- **`IsDirty` is `true` while the save is on its way,** and a second save is kept out until the first one
  ended.

`MarkSaved` is for a host that hears of a save from someone else, such as a document store that wrote the
file. It says that the file holds the document as it is at the call. While an entry of an undo works, a
capture is open, `TryAmendNewest` extends an entry or a save of `TryBeginSave` is on its way, nobody can say
so, and the call loses the point.

These things move or lose the point:

- **A save ends the merges into what the file holds,** so nothing merges into the newest step of any author
  and no `TryAmendNewest` extends it, also when that save failed or its point is lost later.
- **A run is dirty while it works.** `IsDirty` is `true` from the first entry of an undo, a redo or a revert
  to its end, whichever steps are done before and after, because the document is between two states. A run
  that is refused or canceled leaves it as it was.
- **The point is lost until the next save** by a barrier, by a record that ends the redo of a saved step, by a
  change that is recorded at the places of an entry while it works, and by a
  [revert](UndoAuthorsGuide.md#taking-a-group-back) of a group that was saved while it was open.
- **Older steps can lose it again after a save.** Once an entry was obsolete, `ClearOwnEntries` left changes
  in the document, or a change was recorded at the places of an entry while it worked, each undo and redo of
  that change or of an older step makes the history dirty until the next save. The history does not compare
  places there, so it can ask the user to save a document that equals its file. It never does the opposite.

## Barriers and failures

`RecordBarrier` is for an operation that cannot be reverted, such as a permanent delete. It empties both
lists, and the description is what the host shows when the list ends there: `NothingToApply` carries "Nothing
to undo after" and the description. One that arrives during a run counts from the call as well, and the step
that runs leaves when the run ends. `Clear` forgets every entry and any barrier, as a host does when it closes
the folder. An undo that waited for its turn meanwhile answers `NothingToApply`. The host ends its open
captures before the call, because one that is still open may write into the next document and so ends the
history at its places.

`UndoHistory.BarrierDescription` is that description for a host that shows why Undo is disabled, such as a
tooltip "Nothing to undo after permanent delete", without running an undo:

- **It is `null` while the list holds an entry,** and on a new history, so a host needs no `CanUndo` guard.
  Any thread may read it, and every change of it raises `UndoHistory.Changed` after the value is set.
- **`RecordBarrier` sets it,** and so do a failed run, which names itself
  (`the failed undo of "Rename symbol"`), a `Discard`, and a capture whose state could not be read at its end
  (`"Move slider", which could not be recorded`). Each does so on every history that it ends.
- **A record, an undo, a redo and a save leave it,** so a barrier that newer entries sit above shows again
  once an undo has taken them back.
- **A later barrier replaces it, and `Clear` and `RemoveHistory` reset it.** So does an entry that leaves the
  oldest end of the undo list without running, because the list then ends at a loss that the barrier did not
  cause, such as a step beyond a limit or an obsolete entry.

An undo or a redo returns an `UndoResult`, and a canceled token never throws:

| `UndoOutcome` | Meaning | The history afterward |
| --- | --- | --- |
| `Applied` | The entry ran in the asked direction. | The entry moved to the opposite list. |
| `NothingToApply` | No entry waited. | Unchanged. |
| `Refused` | A check said blocked, every entry is obsolete, an entry refused before it changed anything and what ran before it [ran back](#entries), [something is in the way](UndoAuthorsGuide.md#what-ends-a-step-and-what-holds-it-up), the call came [from inside a run](UndoAuthorsGuide.md#runs-in-flight), or the step is [newer than the call](#depth-and-threads). | The step stays, except one whose entries are all obsolete, which is dropped. |
| `Failed` | An entry threw and [may have changed something](#entries), or a child was refused and an earlier one [could not run back](#entries). | The step is dropped, and every history it was on gets a barrier at its places. |
| `Canceled` | The token was canceled before any change. | Unchanged. |
| `Incomplete` | The run left a part of the action as it was: an [entry is obsolete](#groups), or the group [lost a part](UndoAuthorsGuide.md#a-group-that-lost-a-part). The message names the part. | The other entries ran, and the step moved to the other list. No step takes back that part or does it again. |

A run that changed state is never canceled halfway: once a child of a group has completed, the later children
receive a token that is never canceled. `UndoTracker.RunCompleted` reports the result of every undo and redo
as a `RunCompletedEventArgs`, so a key press that reaches a history without a command run still tells the host
about a refusal.

### What ends a step

A step that leaves the history is gone for good:

| What happens | What leaves |
| --- | --- |
| A record | The redo list |
| A step beyond `MaxDepth` | The oldest done step |
| A step beyond the byte budget | The oldest step, done or undone, and with an undone one the undone steps that were made after it |
| An undo whose entry has `CanRedo` `false` | That step and the redo list |
| A barrier, a failed run or a capture that could not be recorded | Both lists |
| An entry that answers `Obsolete` | That entry, and the step when it has no other. At an undo also the older done steps, and at a redo the redo list over it, unless their entries [check the content](UndoAuthorsGuide.md#entries-that-check-the-content) |
| `Discard` of a done step | That step and the older done ones. The `Discard` of an undone step does nothing |
| `Clear` or `RemoveHistory` | Every step |

Steps that name authors or places, or that sit on several histories, follow the [same rules with a finer
cut](UndoAuthorsGuide.md#what-ends-a-step-and-what-holds-it-up).

## Depth and threads

A history takes its limits when it is created:

```csharp
UndoHistory level = tracker.CreateHistory("level", new UndoHistoryOptions { MaxDepth = 500 });
```

`MaxDepth` keeps at most 100 steps by default and drops the oldest first. A group counts as one, and the
smallest depth is 1. `MaxEstimatedBytes` drops the oldest steps, done and undone, beyond a budget that the
entries estimate, and it keeps the newest step, done or undone, even when that step alone is larger. An entry
that tells no `EstimatedBytes` counts as nothing. An undo or a redo drops no step for a limit, so a history can
stay above it until the next record.

`UndoHistory.MaxDepth` changes the depth of a history in use, as a setting of the user does. A smaller value
drops the oldest steps at once, and a larger one brings none back.

- **Recording and reading are thread-safe.** A file operation records on a pool thread, and the UI reads. The
  history calls your code outside its lock, so an entry, a comparer or a handler can take a lock of the host,
  or call the history again. So can the `Post` of a synchronization context, as in a loop that guards its
  queue with one.
- **Runs continue on the context of the caller**, so an entry that touches an editor resumes where it started.
- **A run waits for the run before it on the same history**, and the runs of a history keep the order of their
  calls. An undo that an entry or a check of the running step asks for is refused at once, because the two
  would wait for each other.
- **An undo that waited never takes back what came after its call.** When the next step came or changed since,
  the answer is `Refused` and nothing changes. The message says so, `Step` is `null`, and the same call works
  when the user asks again.
- **A window ends its calls before its thread ends.** A call that began on a UI thread goes on there once it
  has its turn. When that thread is gone by then, the run never goes on, and every later undo of the history
  waits for it forever. Nobody else can tell that the thread is gone. So cancel the token of the calls of the
  window and await them before its dispatcher shuts down.
- **`Changed` is raised on the thread that changed the lists**, outside the lock, so a handler that touches
  the UI marshals. `ActiveHistoryChanged` is raised on the thread that set `ActiveHistory` or removed the
  history, and `RunCompleted` on the thread that finished the run.
- **A handler that throws is contained.** It reaches the `reportFault` of the tracker and neither the caller
  of the undo, the redo or the record nor the handlers after it.
- **A handler shows no dialog,** and it waits for no undo of the same history, because an event can come in
  the middle of a run. [Following the steps](UndoAuthorsGuide.md#following-the-steps) says why, and tells what
  a handler may call.

## Other contexts of the toolkit

The histories of the other packages live in the same tracker, so one undo order serves all of them:

- **A tree of files.** `FileOperationService` takes an `UndoHistory` and records each operation in it, and the
  [file operations guide](FileOperationsGuide.md#undo) describes what refuses an undo.
- **An editor document.** `DocumentHistoryTracker` keeps one history for each document that a view shows, and
  an `EditorUndoRecorder` mirrors the undo stack of the editor into it. The [undo and redo of a
  document](DocumentViewsHistoryGuide.md#undo-and-redo-of-a-document) section owns the rules, and its
  [workspace edit section](DocumentViewsEditsGuide.md#undoing-an-edit-across-files) shows a rename that undoes
  across files as one step.

## The command bridge

`Nickelony.Toolkit.Undo.Commands` creates `edit.undo` and `edit.redo` over the active history of a tracker,
for the host to add to its catalog. The undo package references no command package, and the command runner
references no undo package.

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

- **The commands follow the active history.** Their availability reads `CanUndo` and `CanRedo`, and the title
  of a menu item or a palette entry is "Undo Rename symbol", from `WithContextTitle`. The availability only
  dims the surfaces: a run always starts, so one with nothing to undo answers `NothingToApply`.
- **A title names the step that the run undoes.** A run that has to wait for another one takes the step that
  is next by then, and refuses one that is newer than its call. While `HasPendingChanges` answers true, the
  preparation is about to record a step that has no name yet, so the title is a plain "Undo". The redo is not
  offered then, because that step ends the redo list.
- **A command run is one step.** `BeginGroup` is the `BeginUndoGroup` of the runner: it opens a group named by
  the title of the command without a trailing ellipsis, and it opens none for the undo and redo commands, so
  they record nothing. A query opens none either, as the runner decides.
- **The commands can follow one author,** with the [`ResolveAuthor`
  option](UndoAuthorsGuide.md#the-commands-of-several-authors).
- **The commands answer in data.** An applied, refused or empty undo comes back as an `UndoCommandResult`.
  After a refusal it names what lies in the way, its authors and its places, and `IsBlockingInProgress` tells
  a change that is still going on, for which a caller waits, from a finished step. `IsPermanent` tells an
  agent that the same command is refused again. A canceled run ends as canceled, and a failed run throws, so
  `CommandRunCompleted` reports it.
- **`RefusalCommands` are the two ways past a refused step.** Add them to the catalog beside `Commands`, and a
  user is never stuck behind a step that is refused each time. `edit.undoHereOnly` calls `UndoHereOnlyAsync`
  and `edit.discardStep` calls `Discard`. Both are available once an undo of the next step was refused in the
  active history, whatever the reason was and whoever asked. The set remembers the last refusal alone, and
  forgets it once another step is the next one or the refused step changes, because the discard asks nothing.
  With `ResolveAuthor` the steps of other authors leave them available. A step of several histories is offered
  where its undo was refused, and in another one after an undo is refused there. A host that asks for a
  confirmation runs the discard from a command of its own.
- **The notifications are coalesced.** A history raises `Changed` for every keystroke, so the set tells the
  runner once for each turn of the dispatcher in `UndoCommandOptions`, and the runner then reads the titles
  again. A set that no `Attach` connected to a runner tells nobody, so the titles and the availability never
  refresh.
- **A host can prepare the run.** `UndoCommandOptions.PrepareAsync` runs before an undo and a redo, such as
  `DocumentHistoryTracker.PublishAsync`, which has the views of a document publish what they hold back. The
  set chooses the step afterwards, so what is recorded until the function ends counts as made before the undo.
  Keep it short, therefore. The function is called on the thread that runs the handlers of the runner, before
  the first await of the command.
- **A host tells what waits for the preparation.** Pass `HasPendingChanges` beside `PrepareAsync`, such as
  `DocumentHistoryTracker.HasPendingChanges`, and a menu offers the undo of the first typing in a document
  while an editor still holds it back. Without it the item is dimmed until the typing is published, and a run
  undoes it all the same. The history does not report such typing, so call `RaiseCommandStateChanged` when the
  answer changes, and a toolbar follows as well.
- **A batch is one step.** `BeginBatch` is the `BeginBatchUndo` of the runner: the runs of a batch join its
  group, the runner disposes it to keep the batch and reverts it to take the batch back. It returns `null`
  inside an open group of the same author, so the runner refuses the batch. An undo or a redo command opts out
  of the group of its run, so a batch that holds one ends before it runs. The [commands
  guide](CommandsGuide.md#batches-and-previews) owns the batch.
- **A command can return its inverse.** `UndoableCommandFactory.Create` takes a handler that answers an
  `UndoableAnswer` with the result and the entry that takes the change back, records the entry in the group of
  the run, and answers the caller with the result alone.

[Several authors and documents](UndoAuthorsGuide.md) goes on where this page ends. The [undo history
design](UndoHistoryDesign.md) records the decisions behind the model and the reasons for each, and [undo with
several authors](UndoAuthorsDesign.md) the rules that decide which step may run. The [editor adapters
design](UndoHistoryAdaptersDesign.md) and the [integration design](UndoHistoryIntegrationDesign.md) record the
decisions behind the editor adapters and the bridge to the command runner.
