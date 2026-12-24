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

A menu item reads `NextUndo` and `NextRedo`, and a drop-down of steps reads `UndoSteps` and `RedoSteps`, each in the
order in which repeated calls take the steps. An `UndoStep` has the description of the step, its authors and its
places, and it stays the same object as long as the history holds the step.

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
- **The checks of a group all run before its first child does,** so a check sees what the siblings left and
  not what their undo will bring back. An entry that compares an exact position, such as a line that a later
  sibling moved, would answer `Obsolete`, and the step would be undone without it. Compare only what no
  sibling changes, or leave the check out.
- **`CanRedo` is `false`** for a change that cannot be done again, such as the creation of an object that its
  undo deletes. The undo drops such an entry and every undone step that was made over it, because the undo
  changed the state for them without a way back. `UndoStep.CanRedo` tells a host before the undo, which can
  then ask the user.
- **A dispatcher** names the thread that the entry touches. The history runs the check, the undo, the redo and
  the disposal there. An entry that names none uses the dispatcher of its history, and an entry of a history
  without one runs on the caller.
- **`TryMerge`** lets the newest entry absorb the entry recorded next, so a run of typing is one step. Nothing
  merges across an undo or a redo of the author, a barrier or a save, and a group never merges. The step then
  takes the `Description` that the entry has after the merge, so it can say "Move 3 objects".
- **`UndoHistory.TryAmendNewest`** lets a recorder extend the newest entry over a change that continued it, so
  the change adds no step. The recorder passes the action that extends the entry. The history calls it only
  when it agrees, and reads the `Description` and the size of the entry again afterwards. The call returns
  `false` for an entry that the last save holds, because a save seals the newest entry.
- **`Places` and `Author`** matter to a history with [several authors](#several-authors). An entry that names neither
  changes everything and belongs to the one author that has no name.

An entry that finds its precondition missing before it changed anything throws `UndoRefusedException`. The run
ends as a refusal and sets no barrier. An entry that gives up at a time limit of its own does the same, because an
`OperationCanceledException` counts as a cancellation only when the token of the call was canceled, and as a failure
otherwise.

A check changes nothing, so one that throws loses no step: the exception goes to the `reportFault` of the tracker and
counts as `Blocked` with its message. When the check of a done step throws every time, `UndoHistory.Discard` gives
the step up.

## Groups

`UndoTracker.BeginGroup` opens an `UndoGroup` for the async flow of the caller. A nested call joins the open
group, so a command that calls another command makes one step, and only the outermost call names it.

- **A group commits when it is disposed**, whatever happened inside, because the changes that were made are
  made.
- **A group with no entry adds nothing**, and a group with one entry is that entry under the name of the
  group.
- **Children undo in reverse order and redo in recorded order**, so a child that needs what an earlier child
  made finds it. A group asks each child for its check before any child runs, and a blocked one refuses the
  group.
- **A child that is obsolete is left out, and the others run.** The deletion of a door also cut its link to a
  lever, and the lever is gone for good. The undo then brings the door back without the link. It answers
  `Incomplete` and names the link, and so does each later undo of the step. A step with no other child is
  refused and dropped. A host that wants both or none lets the entry of the door ask for the link too and
  answer `Obsolete` or `Blocked`, or it records the two changes as one entry.
- **A group that touches several histories** is one step on the lists of all of them.
- **A closed group collects nothing.** A recorder that arrives after the disposal records an entry of its own, or into
  the outer group that the closed one had joined, as long as that one is open. When the outer group ends before a nested
  one, what comes later goes to the nested one, as a step of its own.
- **Every handle is disposed,** also a nested one, because each holds what it took until its own end. No other
  call ends a group, so one whose handle is lost refuses each undo and save at its places until
  `RemoveHistory` removes the history. After a `Clear` it still holds the places that it took with
  `TryBeginGroup` or `BeginGroupAsync`.
- **An open group holds what it changed.** An undo or a redo from outside the group that would touch it is refused
  until the group closes. The history is dirty as soon as an open group changed it.

The ambient value is the open group, which the tracker keeps in an `AsyncLocal` and `UndoHistory.Record` reads
when it is given no group. It reaches the awaits and the pool threads of the flow, and it misses work that was
queued before the group opened, code that suppressed the flow of the execution context, and input that a
nested dispatcher frame handles. A recorder that can be in one of these cases takes the `UndoGroup` that
`BeginGroup` returned from the code that started the work and passes it to `UndoHistory.Record(entry, group)`,
or to `UndoTracker.RecordSpanning(entry, histories, group)` for an entry over several histories.
`UndoTracker.CurrentGroup` is that group, for a recorder that notes it when a change is made and records the
change later.

`UndoGroup.Enter` puts the calling flow into a group until its handle is disposed, for code that records without naming
the group. The caller of an `async` method that opens a group and returns it needs this too, because what such a method
sets in its flow does not reach the caller:

```csharp
using UndoGroup group = await OpenImportGroupAsync();

using (group.Enter())
    ImportRooms();
```

The end of the handle takes the flow out of the group, whatever was opened, ended or left open inside. A group
that was opened inside and joined this one is left with it: it stays open until its own disposal, and only a
call that names it records into it. One that is a step of its own, as that of another author is, stays the
group of the flow.

### Taking a group back

`UndoGroup.RevertAsync` undoes what the group collected, newest first, and closes it without adding a step, so an
action that must apply whole or not at all takes back its first changes when a later one fails. The user keeps the
redo list that a commit would have ended, except the steps that were undone while the group was open and that
were made over its changes.

```csharp
using UndoGroup group = tracker.BeginGroup("Raise floors");

if (!TryRaiseEveryFloor())
{
    UndoResult result = await group.RevertAsync();

    // Applied: nothing of the action is left. Any other outcome kept what the group held as its disposal would, set a
    // barrier, or left part of it with no step, and says why.
    if (result.Outcome != UndoOutcome.Applied)
        ShowWarning(result.Message);
}
```

- **The `using` stays,** because a body that throws must end the group as well, which then commits what was changed. The
  group is closed once `RevertAsync` returns, whatever the outcome, so the disposal does nothing after it.
- **A refusal takes nothing back.** These cases run no entry, and the group commits what it holds as its disposal
  would:
  - A check answers blocked, every entry is obsolete, or the token was canceled before any entry ran.
  - The call comes from inside a run that holds a history of the group, or an undo opened the group.
  - Another flow changed a place of the group after the group did, such as an edit of the user. A step in
    another place does not refuse the revert. The message says which step to undo first, who made it and in
    which history, by its `DisplayName`. Without one, it says "in one of its histories" for a group over
    several.
- **A drop before the commit still counts.** A barrier or a clear that lands before the call returns drops entries, and
  the message names it.
- **A save inside the group writes what the group did so far.** The history is clean until the group goes on. The commit
  keeps that saved point, and a revert that ran the entries loses it, because the file holds a state that is gone.
- **A failure sets a barrier.** An entry that throws drops the entries and sets a barrier at their places
  in every history they touch, as a failed undo does.
- **What left the group for good makes the revert `Incomplete`.** No revert takes these changes back:
  - An entry that a barrier, such as a failed undo of another flow, or a clear dropped at its places.
  - An entry under a later step that left the history for good, by `Discard` or beyond a limit.
  - An entry whose place an undo or a redo of another flow wrote over.
  - A change in a capture that could not be recorded.
  - A barrier that the flow of the group recorded itself, such as one for a permanent delete.
  - An entry that answers `Obsolete`.

  The revert then takes back the entries that remain and answers `Incomplete`, never `Applied` or
  `NothingToApply`, and the message says what became of the rest: a run wrote over all of it, a cleared
  history forgot it, or the document still holds some of it. One that is refused or fails answers `Refused` or
  `Failed`.
- **A capture belongs to the group once it ended.** One that is still open makes a step of its own later, so end it
  before the revert.
- **Only the outermost group reverts.** One that joined another (`UndoGroup.IsNested`) throws, because an
  outer call owns the step. That stays so when the outer group closes first and what the inner one records
  then makes a step of its own.

A command that the [command bridge](#the-command-bridge) runs has a group already, so a group that its handler
opens joins that one and cannot revert. The handler reverts the group of its run, which
`UndoTracker.CurrentGroup` names:

```csharp
if (!TryRaiseEveryFloor())
{
    // Inside a batch, or inside the run of another command, the outer call decides what to take back.
    if (tracker.CurrentGroup is { IsNested: false } run)
        await run.RevertAsync(cancellationToken);

    throw new InvalidOperationException("A floor cannot rise any further.");
}
```

The run then ends as failed. A batch takes back all of its runs when one of them fails, so this one needs
nothing more there.

### A group that lost a part

A step leaves a history as a whole, and so does a group that is still open. When one of its changes left for
good for a reason of the list above, an undo of the rest would be half of the action. The group therefore
leaves no step: at its commit, `StepChanged` reports it as recorded and then as dropped, with the reason of
the lost part, and the older steps under it leave too. Until then, `RevertAsync` can still take back the rest.

Two cases keep a step:

- **The group recorded the barrier itself.** An action that moves nine files and deletes one for good says so
  with `RecordBarrier`, and the nine moves stay a step. `UndoStep.PartWithoutUndo` has the text of the
  barrier, which a host shows beside the step, and the undo answers `Incomplete` with a message that names it.
- **The history was cleared.** What the group did before the `Clear` belongs to a document that is gone, and
  what it does afterward is a step of the new one.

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

- **A capture disposed without `Commit` records what the document holds by then.** So a change that threw halfway is a
  step that can be undone. A host that cancels a drag puts the old state back first, and nothing is recorded.
- **`EndUnchanged` is for a host that changed nothing,** such as a text box that got the focus and lost it. It records
  nothing and costs no step, whatever others did meanwhile.
- **`Commit` of a state that equals the state before records nothing,** unless another change was recorded at
  the places meanwhile, or another capture began there and is still open or ends at the same moment. Equal
  states do not show then that the host changed nothing, so the change is recorded, and it becomes one step
  with the other one.
- **`Commit` answers an `UndoCaptureOutcome`.** `NoStep` says that no step takes the change back, which the document can
  hold.
- **`CaptureState` returns a copy.** A function that returns the live object, such as a list that the change
  edits, hands over the same object twice. Both states are then equal, and `Commit` records nothing.
- **The redo state is the state when the undo ran**, because an undo captures the state now before it applies
  the held one.
- **`CheckState` receives the held state**, so the entry refuses a state that does not fit the object now.
- **Equal `MergeKey` values merge** by keeping the older held state, so a drag that records a capture for each
  move is one step that returns to the state before the drag. The places of the older entry have to cover
  those of the newer one, because its state brings back nothing else. A drag whose captures name different
  places makes a step for each of them, so name the places of the whole drag in every request.
- **The capture reads the state on the thread that begins and ends it,** where the host makes the change, and an undo
  and a redo run on the `Dispatcher` of the request. A host whose object belongs to one thread makes the whole capture
  there, the disposal included.
- **`UndoCaptureRequest<TState>` takes a `Comparer`, a `Group` and an `EstimateBytes` function** for a state without an
  equality of its own, such as an array, a flow that the ambient group does not reach and a state that costs memory.
- **An open capture refuses an undo at its `Places`,** which are everything by default, because its old state is
  already taken. A record there is not refused, and it becomes one step with the capture, which can be undone and not
  done again.
- **`TryBeginCapture` is the call for a host with several flows,** as [taking places](#taking-places-before-a-change)
  describes. `BeginCapture` asks nobody. When an undo of another flow changes the places after the capture read them, or
  a barrier ends them, the old state leads nowhere, and the history ends at the places as after a barrier.

An add or a remove is no swap, so it records an entry of its own.

## Several authors

Several authors can change one thing at the same time, such as two people, a script and an AI agent, and each of them
undoes their own steps. A host with one author skips this section: its steps name no author, and nothing below
changes for it.

The history needs two facts for each step, who made it and what it changed:

```csharp
using (tracker.BeginGroup("Raise the floor", "ada"))
{
    level.Record(
        UndoEntryFactory.Create("Raise the floor", LowerFloor, RaiseFloor, UndoPlaces.Of("rooms/3/geometry"))
    );
}

UndoAuthorHistory ada = level.ForAuthor("ada");
UndoResult undone = await ada.UndoAsync();       // the newest step of ada, whatever others did since

if (undone.BlockingStep is { } blocking)         // someone changed the same floor after ada
{
    string names = string.Join(" and ", blocking.Authors.Select(author => author ?? "you"));
    ShowStatus($"Undo '{blocking.Description}' by {names} first.");
}
```

- **An author is an id that the host chooses,** compared as an ordinal string. Two who share a name are one
  author, and one of them can take back the work of the other, so give each a name of their own. The author that has no
  name is `null`, and a call throws for a blank name.
- **A group has the author that opened it,** and a step without a group has `IUndoEntry.Author`. The authors of the
  children of a group are not read.
- **A nested group that names another author is a step of its own.** A command of a person can so start an assistant,
  whose groups name it and stay separate from the step of the command. A nested call without a name works for the author
  of the open group.
- **A host with agents names its user too.** A command of the user that starts inside the open group of an
  agent, as from a handler of an event that the work of the agent raises, is such a nested call. Without a
  name, its change joins the step of the agent, and the undo of the user does not find it.

`UndoHistory.UndoAsync` takes back the newest step of all, and `UndoAuthorHistory.UndoAsync` the newest step of
one author. The history refuses a step while a later step or an open group changed one of its places, and it never
undoes the step in the way on its own. The result names the step to undo first, in whose way nothing lies itself.
`UndoStep.FindBlockingStep` answers the question without a run, and `UndoHistory.UndoAsync(step)` undoes an older step
that the user picked from a list, when nothing lies in its way.

A record ends the undone steps of its own author, and those of others that it overlaps. `MaxDepth` counts for each
author. Two authors who change one place in turn, each with a group open, make one step that names both of them. Only
`UndoHistory.UndoAsync` and `UndoHistory.UndoAsync(step)` run it, so a host whose undo command follows one author offers
a second command that calls one of them, or nobody can take such a step back.

### Choosing places

A place is a path of names, and a path covers everything below it. Two steps depend on each other when their places
overlap:

| Change | Its places | It overlaps |
| --- | --- | --- |
| Raise the floor of room 3 | `rooms/3/geometry` | Other changes of that geometry, and of room 3 as a whole |
| Move object 17 from room 3 to room 4 | `rooms/3/objects/17`, `rooms/4/objects/17` | Other changes of that object, and of either room as a whole |
| Delete object 17, whose undo inserts it at its old index | `rooms/3/objects` | Other changes of the objects of that room |
| Join rooms 3 and 4 with a portal | `rooms/3/portals`, `rooms/4/portals`, `rooms/3/position`, `rooms/4/position` | Other changes of the portals of either room, and each move of either room |
| Create room 3 in slot 0 of the level | `rooms/3`, `slots/0` | Everything in room 3, and each room that had the slot before or gets it later |
| Paint room 3 with the texture `grass` | `rooms/3/geometry`, `textures/grass/used-by/room3` | Other changes of that geometry, and each step that adds, changes or removes the texture |
| Remove the texture `grass`, which no room uses | `textures/grass` | Other changes of the texture, and each step of a room that uses or used it |
| Change the fog of the level | `settings/fog` | Other changes of the fog |
| Resize the grid that all rooms lie on | none, which is `UndoPlaces.Everything` | Every step |

A change that touches two rooms names both, as a portal does. An entry with a class of its own names them there:

```csharp
sealed class AddPortalEntry(Level level, Portal portal, string? author) : IUndoEntry
{
    public string Description => "Add portal";

    public string? Author => author;

    public UndoPlaces Places { get; } = UndoPlaces.Of(
        $"rooms/{portal.From}/portals", $"rooms/{portal.To}/portals",
        $"rooms/{portal.From}/position", $"rooms/{portal.To}/position"
    );

    public ValueTask UndoAsync(CancellationToken cancellationToken)
    {
        level.RemovePortal(portal);
        return ValueTask.CompletedTask;
    }

    public ValueTask RedoAsync(CancellationToken cancellationToken)
    {
        level.AddPortal(portal);
        return ValueTask.CompletedTask;
    }
}
```

- **The places are a promise.** The undo, the redo and the checks of an entry read and write only what its places name,
  because the history lets steps of different places run in either order. An entry that names too little damages the
  document, and one that names too much is refused more often than needed.
- **Name also what the undo writes beside the object.** An index in a list is only right while nobody else
  changes the list, so an entry that inserts at its old index names the whole list. An order that the objects
  carry themselves, such as a sort key, needs only the object. A slot, such as a number that a deleted room
  frees for the next one, is a place beside the id.
- **Name also what the change relies on.** A portal fits only while its rooms touch, so it names their
  positions. Two portals of one room overlap already. Where users of one thing should not overlap, each names
  a place of its own below it, as the paint after this list does.
- **A place names an identity,** such as the id of a room. The slot alone would mix up the rooms that had it
  in turn. A place is a key for the history, so show a person `UndoStep.Description` and not the places.
- **A step without places changes everything,** so it lies in the way of every older step. Name the places in nearly
  all common entries, or the authors keep refusing each other.

A paint does not change the texture, but it needs it. **A change that uses a shared thing names a place of its
own below that thing,** such as below a texture, the target of a link or the object that a trigger starts:

```csharp
// "Add texture 'grass'" names textures/grass, which covers the places of all who use it.
level.Record(
    UndoEntryFactory.Create(
        "Paint room 3",
        undo: () => room.Texture = before,
        redo: () => room.Texture = "grass",
        author: "bob",
        places: UndoPlaces.Of("rooms/3/geometry", "textures/grass/used-by/room3")
    )
);
```

- **The undo of the texture is then refused** while a done step uses it, and `BlockingStep` names the paint to
  undo first.
- **Each user has a place of its own,** so two of them do not overlap. With `textures/grass` for both, the
  paint of room 3 waits for the later paint of someone else in room 4, and a new paint ends the undone paints
  of others.
- **Whoever adds, changes or removes the thing names the thing itself.** The name covers every user, so none
  of them can come back to a thing that is gone. A change that uses the thing and changes it as well does the
  same.
- **A change names what it leaves as well as what it takes.** Its undo puts the old texture back, so a paint
  over `stone` also names `textures/stone/used-by/room3`. The deletion of a room names all that the room used.
- **Without the place, the undo is applied.** The texture is gone, room 3 still refers to it, and nothing says
  so.
- **An answer of the texture's entry does not replace the place.** The checks of a step all run before its
  first entry, so in a batch that adds a texture and paints with it, an entry that answers `Blocked` while the
  texture is used refuses the undo of the batch for good. One that throws from its undo stops the batch
  halfway, which is a failure.
- **A texture that has a history of its own** needs a paint on both histories, which
  `UndoTracker.RecordSpanning` records.

### Taking places before a change

An author who works for a while takes the places first, so nobody undoes under the work and another author hears that
they are taken:

```csharp
if (!level.TryBeginGroup("Light room 3", UndoPlaces.Of("rooms/3"), out UndoGroup? group, out UndoStep? holder, "grace"))
    return $"Room 3 is in use: '{holder.Description}'.";

using (group)
    LightRoom(3);
```

The group holds the places until it closes, also those that it has not changed yet, and also when a group around it
closes first. `TryBeginCapture` does so for a drag. A record of someone else is not refused there, because it says what
already happened.

An author who would rather wait calls `BeginGroupAsync`, which opens the group once the places are free:

```csharp
using UndoGroup group = await level.BeginGroupAsync("Light room 3", UndoPlaces.Of("rooms/3"), "grace", token);

LightRoom(3);
```

- **Those who wait for a place get it in their order,** before one who asks for it once it is free. One who still waits
  for another place as well is passed over.
- **An undo that waits for another undo has no place in that order.** A group that waits for the same place
  can open first, also when it asked later. The undo is then refused, and `UndoResult.BlockingStep` names the
  group.
- **Name all places in one call,** or pass a token with a time limit. Two authors who each hold a place and wait for the
  place of the other wait forever, and so does a command that waits for the work of another author who needs a place
  that the group of the command holds.
- **A method that passes the call on returns its task** and is not `async`, or its caller enters the group with
  `UndoGroup.Enter`.

A host that shows who works where reads the places again after `UndoHistory.Changed`, which is also raised when a holder
ends without a step.

These calls are also what protects a change against a run. A history takes in a plain record at any time, and
while an entry works at the same place, it cannot tell which of the two came first, so it counts the record as
the later one and [loses the saved point](#the-saved-point). What is recorded over a later entry of the same
step, while an earlier one works, is written over and leaves the history together with the step.

### Blocking undo while a window is open

A modeless window reads something, lets the user edit a copy of it, and writes it back, while the main window
still takes the undo key. An undo below the window would change what it shows. `BlockUndo` refuses it until
the window closes:

```csharp
IDisposable block = level.BlockUndo($"Edit trigger {trigger.Id}", UndoPlaces.Of($"triggers/{trigger.Id}"));

var window = new TriggerWindow(trigger);
window.Closed += (_, _) => block.Dispose();
window.Show();
```

- **It only holds back undo, redo and revert,** also those of the window itself. Records, groups, captures and
  saves go on, so the window records each "Apply" as usual, and an agent goes on working in the same place.
  The block makes no step.
- **`CanUndo` is `false` while a block holds the next step,** so the menu item is dimmed, and the commands
  name the block as the reason: "'Edit trigger 7' is still going on." `Changed` tells when that begins and
  ends.
- **Without places, the whole history is blocked.** With them, the undo key takes the next step all the same
  and does not skip to another one, so it is refused while that step is at the place.
- **Several windows block on their own.** A step runs once the last block that holds it ended.
- **An undo that was called before the block still ends as usual,** also one that waits for its turn. A host
  with slow undos reads the document again when `StepChanged` reports one.
- **The window may close on any thread, and twice.** `Clear` leaves the block, and `RemoveHistory` ends it.

A group is the wrong tool here, because it lives in the flow that opened it, takes in every record of that
flow and refuses other authors. An open capture says that the window already changed something, so a save
beside it stays unsaved.

### Following the steps

`UndoHistory.StepChanged` reports what happened to each step as an `UndoStepChangeKind`: it was recorded,
extended by a later entry that merged into it, undone, redone, joined with others or dropped. The
`StepChangedEventArgs` name the author whose undo or redo it was, and an `UndoDropKind` says why a step was
dropped, so a journal or a list of activity needs nothing else. The events come in the order in which
the steps changed. Two threads that change a history raise theirs in any order, so a journal gives its lines a
time of its own, and a view of the steps reads `UndoSteps` and `RedoSteps`. `Changed` says only that the lists
or `IsDirty` changed, or that a place became free.

A handler can call the history itself, such as a validator that undoes a bad step when it is recorded. The
lists change in that call, and it returns before its own events are raised. They come after those of the
change that the handler hears of, so a journal writes "Recorded" before "Undone", whichever handler comes
first.

**A handler shows no dialog.** The thread goes on inside the dialog, and what its calls owe to the host waits
until the handler returns: the events, `RunCompleted` and the disposals. The lists behind the dialog are
right, but a menu that follows `Changed` stays as it was, and an entry that left keeps its file or its memory.
Post the dialog to the dispatcher instead, so the handler returns first.

## Several histories

A rename across `a.lua` and `b.lua` is one group that touches both histories, so one step sits on both lists. It runs
only when nothing lies in its way in any history it spans. Otherwise, the `UndoResult` is `Refused`, and its
`BlockingStep` names the step to undo first and the history it is on, so a host can say "Undo 'Typing' in b.lua first". The
message of the result does so with `UndoHistory.DisplayName`, which the host sets, such as the name of the file. Without
one, it says "in another history". The history never undoes that step on its own.

A step that is refused this way offers three ways out, and the host chooses. The last two take `UndoResult.Step`, which
is the refused step:

- **Undo the step that the result names** on its own history, with `await blocking.History.UndoAsync(blocking)`, and try
  again until the result names no other one. That always ends at the step, unless a change is in progress or an entry
  refuses. The undo key in the other history is no way out, because it takes the newest step there, and a step of this
  history can lie in the way of that one.
- **`UndoHereOnlyAsync(step)`** undoes the part that belongs to this history. It is available for a group in which no
  child ties this history to another history. The rest of the children stay as a step of each other history, at the
  place in the order that the whole had, and a child that touches several histories keeps them together. A group that
  ties this history to another through a child is refused, and so is any other spanning entry, because its change
  cannot be cut. The part is checked before anything is cut, so a part that is blocked is refused and leaves the
  step whole.
- **`Discard(step, description)`** drops the step from every history it spans without running it, and each of them shows
  the description when its list ends there. The older steps that it was made over are dropped with it, and the later
  ones stay.

A step that leaves one list leaves all of them, because a step that part of its histories dropped cannot undo as a
whole: a step beyond a limit, a barrier, a record that ends its redo and the removal of a history each do it.
`UndoTracker.RecordSpanning` records one entry on several histories directly, and as one child of the group that is
open in the flow or of the group that the caller passes, so a step can hold both single-history and spanning
children.

The tracker creates the histories under keys. `CreateHistory` throws for a key in use, `GetOrCreateHistory`
finds or creates, `Rekey` moves a history to a new key as a document does when it is renamed, and
`RemoveHistory` disposes its entries. `UndoTrackerOptions.KeyComparer` makes two spellings of one path one
key. `ActiveHistory` is the history that the focus selects, which the host sets.

**A host that closes one document calls `ClearOwnEntries`,** and `RemoveHistory` once the history holds no
step any more. A step that the document shares with others then stays on their lists, and its undo reaches the
closed document through its entry. `RemoveHistory` alone drops such a step from the others as well. It is
right when the content is gone, as for a document that closes without a save.

The forgotten changes are still in the document, so an undo of the shared step could write over them. **The
history refuses that undo with a message,** unless the entry says that its checks compare the content. An
undone step that was made after a forgotten one leaves with it, because its redo could never run.
`UndoHereOnlyAsync` still undoes the part of another document, and `Discard` drops the step.
`UndoStep.IsPermanentlyRefused` tells the host that only these two
[help](#what-ends-a-step-and-what-holds-it-up).

An entry of `UndoEntryFactory` compares the content when it is given both checks, and an entry class says it
with `ChecksContent`:

```csharp
string before = file.Text;
file.Text = before.Replace("door", "gate");
string after = file.Text;

UndoReadiness Expect(string text) =>
    file.Text == text ? UndoReadiness.Ready : UndoReadiness.Blocked($"{file.Name} changed meanwhile.");

history.Record(
    UndoEntryFactory.Create(
        "Rename door",
        undo: () => file.Text = before,
        redo: () => file.Text = after,
        checkUndo: () => Expect(after),
        checkRedo: () => Expect(before)
    )
);
```

The entries of the text editors, the workspace edits and the file operations do this already. A capture holds
only the state that it puts back, so a capture under a forgotten step is refused. A host that never calls
`ClearOwnEntries` needs none of this.

## The saved point

A save records the state that the file holds, and `IsDirty` tells whether the history is anywhere else. The
saved point is the set of the steps that are done, so an undo back to the saved step reports no unsaved changes, and a
redo past it reports some. A new history starts at its saved point, and `MarkUnsaved` is for a document that has no
file yet.

While an undo, a redo or a revert runs, `IsDirty` is `true` from its first entry to its end, whichever steps
are done before and after, because the document is between two states. A run that is refused or canceled
leaves it as it was.

A barrier loses the point, and so do a record that ends the redo of a saved step, a change that is recorded at
the places of an entry while it works, each undo and redo of such a change, and a
[revert](#taking-a-group-back) of a group that was saved while it was open. `IsDirty` then stays `true` until
the next save. `ClearOwnEntries` keeps the point while the steps that it drops are those the file holds,
because it changes no text. A save seals the newest step of every author, so nothing merges into a step that
the file holds. The step stays sealed when that save failed or its point is lost. A history with a `MaxDepth`
of zero is dirty after a record of its own, and an undo cannot bring it back.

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

- **A save counts as failed unless `Complete` is called,** so an exception of any kind leaves the history dirty. It also
  loses the point, because the file can hold a part of what was written.
- **The save holds the whole history until `EndReading`,** so nothing is halfway in what the host reads. A change in
  progress keeps the save out, except the groups that are open in the flow of the caller, whoever opened them.
- **The saved point is the state at `EndReading`.** Others can work on while the file is written, and what they change
  is unsaved. A change that is recorded before it, while the host reads, loses the point.
- **`IsDirty` is `true` while the save is on its way,** and a second save is kept out until the first one ended.

`MarkSaved` is for a host that hears of a save from someone else, such as a document store that wrote the
file. It says that the file holds the document as it is at the call. While an entry of an undo works, a
capture is open, `TryAmendNewest` extends an entry or a save of `TryBeginSave` is on its way, nobody can say
so, and the call loses the point.

## Barriers and failures

`RecordBarrier` is for an operation that cannot be reverted, such as a permanent delete. It empties both
lists, and the description is what the host shows when the list ends there: `NothingToApply` carries "Nothing
to undo after" and the description. A barrier that names its places drops only the steps that overlap them, with the
older ones that those were made over. One that arrives during a run counts from the call as well, and the step that runs
leaves when the run ends. `Clear` forgets every entry and any barrier, as a host does when it closes the folder.

`UndoHistory.BarrierDescription` is that description for a host that shows why Undo is disabled, such as a tooltip
"Nothing to undo after permanent delete", without running an undo. It names the barrier that bounds an empty undo list,
or `null`, so a host needs no `CanUndo` guard: the value is `null` while the list holds an entry, and on a new history.
`RecordBarrier` sets it, and so does a failed run, which names itself (`the failed undo of "Rename symbol"`) on every
history of the entry, and so does `Discard` when it drops a step, on every history of that step. A capture whose state
could not be read at its end names itself too (`"Move slider", which could not be recorded`). A later barrier replaces
it, and `Clear` and `RemoveHistory` reset it. So does an entry that leaves the oldest end of the undo list without
running, because the list then ends at a loss that the barrier did not cause: a step beyond a limit, a spanning step
that another history dropped, `ClearOwnEntries` and an obsolete entry that was dropped. The runner's "Nothing to undo
after" message follows the same value. A record, an undo, a redo and a save leave it, so a barrier that newer entries
sit above shows again once an undo has taken them back. The read takes the lock of the tracker like `CanUndo`, so any
thread may read it, and every change of it raises `UndoHistory.Changed` after the value is set, which is the event that
a tooltip refreshes on.

An undo or a redo returns an `UndoResult`, and a canceled token never throws:

| `UndoOutcome` | Meaning | The history afterward |
| --- | --- | --- |
| `Applied` | The entry ran in the asked direction. | The entry moved to the opposite list. |
| `NothingToApply` | No entry waited. | Unchanged. |
| `Refused` | A check said blocked, every entry is obsolete, an entry refused before it changed anything, a later step or a change in progress is in the way, one author asked for a step that is the work of several, or the call came from inside a run that holds the history or a history that its next step spans. | The step stays, except one whose entries are all obsolete, which is dropped. A call from inside a run changes nothing. |
| `Failed` | An entry threw, or a child threw after an earlier child changed state. | The step is dropped, and every history it was on gets a barrier at its places. |
| `Canceled` | The token was canceled before any change. | Unchanged. |
| `Incomplete` | The run left a part of the action as it was: an [entry is obsolete](#groups), the group recorded a [barrier itself](#a-group-that-lost-a-part), or a part [left the group](#taking-a-group-back) before its revert. The message names the part. | The other entries ran, and the step moved to the other list. No step takes back that part or does it again. |

A run that changed state is never canceled halfway: once a child of a group has completed, the later children
receive a token that is never canceled. `UndoTracker.RunCompleted` reports the result of every undo and redo
as a `RunCompletedEventArgs`, so a key press that reaches a history without a command run still tells the host
about a refusal. The revert of a group raises none, because its caller has the answer.

### What ends a step and what holds it up

A step that is dropped is gone for good, and a step that is held up runs once nothing is in its way. *Over*
means that the later step changed a place of the earlier one:

| What happens | What it drops | What stays |
| --- | --- | --- |
| A record | The undone steps of the same author, the undone steps of others that it overlaps, and the undone steps over any of these | The undone steps of others in other places |
| A step beyond `MaxDepth`, or the `Discard` of a done one | That step, and the older steps that it lies over | The steps over it, and the undone steps. The `Discard` of an undone step does nothing |
| A step beyond the byte budget, which counts the undone ones too | That step. With a done one go the older steps that it lies over, with an undone one the undone steps over it | The steps over a done one, and the steps under an undone one |
| An undo whose entry has `CanRedo` `false` | That step, and the undone steps over it | Every done step |
| A barrier, a failed run or a capture that could not be recorded | The steps that overlap its places, the older steps that a dropped done step lies over, and the undone steps over a dropped undone one | The steps in other places, and those that came after it |
| `Clear` or `RemoveHistory` | Every step of the history, also one that it shares with others, and the older steps that this one lies over there | The other steps of the other histories |
| An entry that answers `Obsolete` | That entry, and the step when it has no other | The steps over and under it, and the [rest of the step](#groups) |
| `ClearOwnEntries` | Those steps, and the undone steps over an undone one | The steps over and under a done one. Those under it run only when their entries [compare the content](#several-histories), and with such entries an undone step over an undone one stays too |

- **A step leaves as a whole.** A `Discard` of a step that lies over one child of a group drops the group step
  with all of its children, and a spanning step leaves every history that it is on. A group that is still open
  leaves [when it commits](#a-group-that-lost-a-part).
- **A done step lies in the way of an undo,** and so do an open group, a capture, a run and a
  [block](#blocking-undo-while-a-window-is-open) that hold one of the places. A step of several authors is
  held up for the calls of one author, as [several authors](#several-authors) describes. An entry that answers
  `Blocked` holds up its step alone.

A step under a change that no step describes any more can be refused for good. A document closed with
`ClearOwnEntries`, so its typing has no step, and the undo of a rename that it shares with another document
would write over that typing without a word. A host that never calls `ClearOwnEntries` never sees this.

`UndoStep.IsPermanentlyRefused` tells such a step, which stays the next one of the list, and
`UndoResult.IsPermanent` tells it after a call. No later call helps, so the host offers another way:
`UndoHereOnlyAsync` for the part in another document, or `Discard`, which drops the step with the older ones
that it lies over. Only an undo is refused for good.

```csharp
UndoResult result = await level.UndoAsync();

if (result.IsPermanent && (result.BlockingStep ?? result.Step) is { IsPermanentlyRefused: true } step
    && await ConfirmAsync($"{result.Message} Give up its undo?"))
{
    step.History.Discard(step, $"the undo of '{step.Description}' that was given up");
}
```

## Depth and threads

`UndoHistoryOptions.MaxDepth` keeps at most 100 steps of each author by default and drops the oldest first. A group
counts as one, and zero keeps nothing, which turns the history of one context off. `MaxEstimatedBytes` drops the oldest
steps, done and undone, beyond a budget that the entries estimate, and it keeps the newest step, done or undone, even
when that step alone is larger.

**No depth counts all authors together,** so a history that many authors pass through, such as an agent with a
new name for each task, grows with their number. Give an author who returns the same name, or set
`MaxEstimatedBytes`. The budget only counts what the entries tell: `IUndoEntry.EstimatedBytes`,
`EstimateBytes` of a capture, and the `estimatedBytes` of `UndoEntryFactory`. An entry that tells nothing
counts as nothing, so a budget alone bounds no such history:

```csharp
level.Record(UndoEntryFactory.Create("Paint", undo, redo, places, author: task.Name, estimatedBytes:
before.Length));
```

`UndoHistory.MaxDepth` changes the depth of a history in use, as a setting of the user does. A smaller value
drops the oldest steps at once, and a larger one brings none back. A host that offers "undo off" sets zero.

A limit never takes the step that the undo key would take next, nor the one that changed last. The oldest step can be tied
to one of these when an author began a group before it and ended the group after it. The history then holds more than
its limit until a later step lets the oldest one go.

A step over several histories that includes one with a `MaxDepth` of zero shows in the other ones. A later record in the
history without depth cannot be taken back, so it ends such a step where it changed the same place.

- **Recording and reading are thread-safe.** A file operation records on a pool thread, and the UI reads.
- **Runs continue on the context of the caller**, so an entry that touches an editor resumes where it started.
- **A window ends its calls before its thread ends.** A call that began on a UI thread goes on there once it
  has its turn. When that thread is gone by then, the run never goes on, and every later undo of the history
  waits for it forever. Nobody else can tell that the thread is gone. So cancel the token of the calls of the
  window and await them before its dispatcher shuts down.
- **A run waits for the run before it on the same history**, and runs on other histories do not wait. The runs
  of a history keep the order of their calls. One whose step spans several histories waits until all of them
  are free, and later calls on these histories wait behind it.
- **A run never waits for itself.** An entry, a check, or a handler of an event that the entry raised can ask
  for an undo or a redo of a history that the run holds. The history refuses that call at once, whether or not
  the entry waits for it, because the call and the run would wait for each other. A task started under
  `ExecutionContext.SuppressFlow()` is not inside the run and queues behind it, which is how a host asks for
  an undo to follow the current one. An undo that a handler of `Changed` starts is a run of its own. A call
  from inside a run for another history, where another run is in flight, is refused too when the two could
  wait for each other, also when that history belongs to another tracker. Nothing finds a circle through a
  flow that does not carry the run: an entry that awaits such a flow, which undoes in a history that the run
  holds, waits forever. The [design page](UndoHistoryDesign.md#28-running-an-entry) lists the cases with
  several histories.
- **A record from outside takes effect at once,** also while a run is in flight on its history. While the
  entries of a step are checked, a record over the step refuses the run, and `BlockingStep` names it. A record
  over an entry that is still to run ends when that entry writes over it, and the history then ends at the
  undo. A record made in the async flow of the run belongs to the running entry and adds no step, and
  `UndoTracker.RunningEntry` names that entry. Once the run ended, no flow sees it, not even one that the run
  forked.
- **The history calls your code outside its lock,** so an entry, a comparer or a handler can take a lock of the host, or
  call the history again. So can the `Post` of a synchronization context, as in a loop that guards its queue with one.
- **`Changed` is raised on the thread that changed the lists**, outside the lock, so a handler that touches
  the UI marshals. `ActiveHistoryChanged` is raised on the thread that set `ActiveHistory` or removed the history,
  and `RunCompleted` on the thread that finished the run.
- **A handler runs for itself.** The events, the disposals, the questions to `TryMerge` and the `reportFault`
  of the tracker run in the execution context that the tracker was made in. They read no `AsyncLocal` of the
  flow that changed the history, such as the name of its author, they join no group of it, and what they open
  stays out of it. What they record is a step also in the middle of a run, because it is no part of the
  running entry. The checks, the undo and the redo of an entry run in the flow of the call that asked for
  them.
- **An event can come in the middle of a run,** before an entry that writes over a later step or that makes a
  saved history unsaved. A handler that waits there for an undo of the same history waits forever.
- **A handler of `Changed` records nothing.** An undo raises it too, so a handler that records what it derives
  from the document, such as the light of a level, adds a step after each undo. The undo key then takes back
  that step forever, and each record ends the redo. The entry of the change brings what is derived up to date
  itself, or the host does so without a record.
- **A handler that throws is contained.** The events raise each handler on its own, so a handler that throws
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

- **The commands follow the active history.** Their availability reads `CanUndo` and `CanRedo`, and the title
  of a menu item or a palette entry is "Undo Rename symbol", from `WithContextTitle`. The availability only
  dims the surfaces: a run always starts, so one with nothing to undo answers `NothingToApply`.
- **A title never names another step than the run undoes.** While `HasPendingChanges` answers true, the
  preparation is about to record a step that has no name yet, so the title is a plain "Undo". The redo is not
  offered then, because that step ends the redo list.
- **A command run is one step.** `BeginGroup` is the `BeginUndoGroup` of the runner: it opens a group named by the title
  of the command without a trailing ellipsis, and it opens none for the undo and redo commands, so they record nothing. A query opens none either, as the
  runner decides.
- **The commands can follow one author.** `UndoCommandOptions.ResolveAuthor` answers who runs a command. The undo, the
  redo, their titles and their availability then follow the steps of that author, and so does the group of a run. The
  adapters of the text editors and the applier of workspace edits take the same function, so a key, a menu item and an
  edit across files name the same author.
- **The commands answer in data.** An applied, refused or empty undo comes back as an `UndoCommandResult`.
  After a refusal it names what lies in the way, its authors and its places, and `IsBlockingInProgress` tells
  a change that is still going on, for which a caller waits, from a finished step. `IsPermanent` tells an
  agent that the same command is refused again. A canceled run ends as canceled, and a failed run throws, so
  `CommandRunCompleted` reports it.
- **The notifications are coalesced.** A history raises `Changed` for every keystroke, so the set tells the runner once for
  each turn of the dispatcher in `UndoCommandOptions`, and the runner then reads the titles again. A set that no
  `Attach` connected to a runner tells nobody, so the titles and the availability never refresh.
- **A host can prepare the run.** `UndoCommandOptions.PrepareAsync` runs before an undo and a redo, such as
  `DocumentHistoryTracker.PublishAsync`, which has the views of a document publish what they hold back. The
  set chooses the step afterwards. The function is called on the thread that runs the handlers of the runner,
  before the first await of the command.
- **A host tells what waits for the preparation.** Pass `HasPendingChanges` beside `PrepareAsync`, such as
  `DocumentHistoryTracker.HasPendingChanges`, and a menu offers the undo of the first typing in a document
  while an editor still holds it back. Without it the item is dimmed until the typing is published, and a run
  undoes it all the same. The history does not report such typing, so call `RaiseCommandStateChanged` when the
  answer changes, and a toolbar follows as well. The answer knows no author, so with several authors the undo
  can be offered for the typing of somebody else and then answer that there is nothing to undo.
- **A batch is one step.** `BeginBatch` is the `BeginBatchUndo` of the runner: the runs of a batch join its
  group, the runner disposes it to keep the batch and reverts it to take the batch back. It returns `null`
  inside an open group of the same author, so the runner refuses the batch. Inside a group of someone else,
  the batch is a step of its own. An undo or a redo command opts out of the group of its run, so a batch that
  holds one ends before it runs. The [commands guide](CommandsGuide.md#batches-and-previews) owns the batch.
- **A command can return its inverse.** `UndoableCommandFactory.Create` takes a handler that answers an `UndoableAnswer` with
  the result and the entry that takes the change back, records the entry in the group of the run, and answers the caller
  with the result alone.

A person and several agents can run the same commands. The host knows who calls, so it notes the author in the flow of
the call, and `ResolveAuthor` reads it there:

```csharp
var caller = new AsyncLocal<string?>();

using var authorCommands = new UndoCommandSet(
    tracker,
    new UndoCommandOptions { Dispatcher = dispatcher, ResolveAuthor = () => caller.Value }
);

var authorRunner = new CommandRunner(
    new CommandCatalog([.. yourCommands, .. authorCommands.Commands]),
    new CommandRunnerOptions { Dispatcher = dispatcher, BeginUndoGroup = authorCommands.BeginGroup }
);

authorCommands.Attach(authorRunner);

async Task<CommandRunResult> RunForAsync(string author, CommandRunRequest request)
{
    caller.Value = author; // ends with this method, so the caller of it keeps its own
    return await authorRunner.RunAsync(request);
}

await RunForAsync("assistant", new CommandRunRequest(UndoCommandSet.UndoCommandId)); // the newest step of the assistant
```

A menu that the person opens runs outside such a call, so it reads the author that has no name and shows the
steps of the person. So does a menu that the command set or the runner tells about a change, whoever made the
change: make the tracker, the set and the runner as the application starts, and not inside a call for an
author. The dispatchers of WPF and Avalonia and the `DedicatedThreadDispatcher` run a handler in the flow of
its caller. A host with a pump of its own checks that its pump does too, or the handler reads no author. The
[agent bridge](CommandsAgentBridgeGuide.md) runs the commands of its clients itself and names no client to
them, so a host that tells agents from the person gives the bridge a runner and an `UndoCommandSet` of its
own.

A host that finds a refusal can offer the escapes of the [spanning entry](#several-histories) on its own commands, such as
`UndoHereOnlyAsync` and `Discard`, because the choice is the host's.

The [undo history design](UndoHistoryDesign.md) records the decisions behind the model and the reasons for each, and
[undo with several authors](UndoAuthorsDesign.md) the rules that decide which step may run. The
[editor adapters design](UndoHistoryAdaptersDesign.md) and the [integration design](UndoHistoryIntegrationDesign.md)
record the decisions behind the editor adapters and the bridge to the command runner.
