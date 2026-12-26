# Undo with several authors and documents

One history can hold the steps of several authors who change one thing at the same time, such as two people, a
script and an AI agent, and one step can sit on the histories of several documents. The [undo
guide](UndoGuide.md) for one author and one document comes first: it owns the entry, the group, the capture,
the saved point and the failures.

| To | Read |
| --- | --- |
| Let each author undo their own steps | [Several authors](#several-authors) and [choosing places](#choosing-places) |
| Keep others out of a place while a change or a window works on it | [Taking places](#taking-places-before-a-change) and [blocking undo](#blocking-undo-while-a-window-is-open) |
| Take back an action that failed halfway | [Taking a group back](#taking-a-group-back) |
| Undo a change of several documents as one step | [Several histories](#several-histories) |
| Know why a step left or does not run | [What ends a step](#what-ends-a-step-and-what-holds-it-up) and [the way out of a refusal](#a-step-that-is-refused-each-time) |
| Decide what the checks of an entry compare | [Entries that check the content](#entries-that-check-the-content) |
| Keep a journal of the steps | [Following the steps](#following-the-steps) |

## Several authors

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
  author, and one of them can take back the work of the other, so give each a name of their own. The author
  that has no name is `null`, and a call throws for a blank name.
- **A group has the author that opened it,** and a step without a group has `IUndoEntry.Author`. The authors
  of the children of a group are not read.
- **A nested group that names another author is a step of its own.** A command of a person can so start an
  assistant, whose groups name it and stay separate from the step of the command. A nested call without a name
  works for the author of the open group.
- **A host with agents names its user too.** A command of the user that starts inside the open group of an
  agent, as from a handler of an event that the work of the agent raises, is such a nested call. Without a
  name, its change joins the step of the agent, and the undo of the user does not find it.

`UndoHistory.UndoAsync` takes back the newest step of all, and `UndoAuthorHistory.UndoAsync` the newest step
of one author. The history refuses a step while a later step or an open group changed one of its places, and
it never undoes the step in the way on its own. The result names the step to undo first, in whose way nothing
lies itself. `UndoStep.FindBlockingStep` answers the question without a run, and `UndoHistory.UndoAsync(step)`
undoes an older step that the user picked from a list, when nothing lies in its way. The newest step is the
one whose change came last. A redo brings a step back to its old place in the list, so the next undo can take
a later step than the redone one.

Two authors who change one place in turn, each with a group open, make one step that names both of them. Only
`UndoHistory.UndoAsync` and `UndoHistory.UndoAsync(step)` run it, so a host whose undo command follows one
author offers a second command that calls one of them, or nobody can take such a step back.

## Choosing places

A place is a path of names, and a path covers everything below it. Two steps depend on each other when their
places overlap:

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

A change that touches two rooms names both, as a portal does. An entry with a class of its own names them
there:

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

- **The places are a promise.** The undo, the redo and the checks of an entry read and write only what its
  places name, because the history lets steps of different places run in either order. An entry that names too
  little damages the document, and one that names too much is refused more often than needed.
- **Name also what the undo writes beside the object.** An index in a list is only right while nobody else
  changes the list, so an entry that inserts at its old index names the whole list. An order that the objects
  carry themselves, such as a sort key, needs only the object. A slot, such as a number that a deleted room
  frees for the next one, is a place beside the id.
- **Name also what the change relies on.** A portal fits only while its rooms touch, so it names their
  positions. Two portals of one room overlap already. Where users of one thing should not overlap, each names
  a place of its own below it, as the paint after this list does.
- **A place names an identity,** such as the id of a room. The slot alone would mix up the rooms that had it
  in turn. A place is a key for the history, so show a person `UndoStep.Description` and not the places.
- **A step without places changes everything,** so it lies in the way of every older step. Name the places in
  nearly all common entries, or the authors keep refusing each other.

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
- **The name orders the steps, and it does not say that the thing is there.** A thing can be gone without a
  step, such as a texture whose file was deleted. An entry that [checks the
  content](#entries-that-check-the-content) also checks in both directions that the thing it puts back is
  there, and answers `Blocked` or `Obsolete` otherwise.
- **Without the place, the undo is applied.** The texture is gone, room 3 still refers to it, and nothing says
  so.
- **An answer of the texture's entry does not replace the place.** The checks of a step all run before its
  first entry, so in a batch that adds a texture and paints with it, an entry that answers `Blocked` while the
  texture is used refuses the undo of the batch for good. One that throws from its undo stops the batch
  halfway, which is a failure.
- **A texture that has a history of its own** needs a paint on both histories, which
  `UndoTracker.RecordSpanning` records.

## Taking places before a change

An author who works for a while takes the places first, so nobody undoes under the work and another author
hears that they are taken:

```csharp
if (!level.TryBeginGroup("Light room 3", UndoPlaces.Of("rooms/3"), out UndoGroup? group, out UndoStep? holder,
"grace")) return $"Room 3 is in use: '{holder.Description}'.";

using (group)
    LightRoom(3);
```

The group holds the places until it closes, also those that it has not changed yet, and also when a group
around it closes first. `TryBeginCapture` does so for a drag. When `BeginCapture`, which asks nobody, has read
the old state and an undo of another flow then changes the places, or a barrier ends them, that state leads
nowhere, and the history ends at the places as after a barrier. A record of someone else is not refused there,
because it says what already happened.

An author who would rather wait asks again after `UndoHistory.Changed`, which is also raised when a holder
ends without a step. A host that shows who works where reads the places again then too.

- **Subscribe to `Changed` before the first question,** or the place can become free between the two, and
  nothing tells it any more.
- **Name all places in one call,** and give the wait a time limit. Two authors who each hold a place and wait
  for the place of the other wait forever, and so does a command that waits for the work of another author who
  needs a place that the group of the command holds.

These calls are also what protects a change against a run. A history takes in a plain record at any time, and
while an entry works at the same place, it cannot tell which of the two came first, so it counts the record as
the later one and [loses the saved point](UndoGuide.md#the-saved-point). When the entry wrote last, the
recorded change is gone from the document although its step is listed and the run answers `Applied`.

## Blocking undo while a window is open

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

## Groups in several flows

A group takes in what the async flow that opened it records. Code in another flow, such as a handler of an
event, work that was queued before, or the caller of an `async` method that opened the group and returned it,
names the group in the call:

```csharp
using UndoGroup group = await OpenImportGroupAsync();

level.Record(entry, group);
```

- **`Record`, `RecordSpanning`, `TryAmendNewest` and the request of a capture take a group.** A barrier and a
  nested group take none, because they belong to the flow that makes them. Make them in the flow that opened
  the group, or a barrier takes the changes of the group along, and the nested group is a step of its own.
- **A closed group collects nothing.** A recorder that arrives after the disposal records an entry of its own,
  or into the outer group that the closed one had joined, as long as that one is open. When the outer group
  ends before a nested one, what comes later goes to the nested one, as a step of its own.
- **A nested group holds what it took until its own end.** After a `Clear`, a group still holds the places
  that it took with `TryBeginGroup`.

## Taking a group back

`UndoGroup.RevertAsync` undoes what the group collected, newest first, and closes it without adding a step, so
an action that must apply whole or not at all takes back its first changes when a later one fails. The user
keeps the redo list that a commit would have ended, except two kinds of steps: those made over the changes of
the group and undone while it was open, and those under a change that the revert has to leave in the document,
because their redo would write over it.

```csharp
using UndoGroup group = tracker.BeginGroup("Raise floors");

if (!TryRaiseEveryFloor())
{
    UndoResult result = await group.RevertAsync();

    // Applied: nothing of the action is left. Any other outcome kept what the group held as its disposal
    // would, set a barrier, or left part of it with no step, and says why.
    if (result.Outcome != UndoOutcome.Applied)
        ShowWarning(result.Message);
}
```

- **The `using` stays,** because a body that throws must end the group as well, which then commits what was
  changed. The group is closed once `RevertAsync` returns, whatever the outcome, so the disposal does nothing
  after it.
- **A refusal takes nothing back.** These cases run no entry, and the group commits what it holds as its
  disposal would:
  - A check answers blocked, or the token was canceled before any entry ran.
  - The call comes from inside a run that holds a history of the group, or an undo opened the group.
  - Another flow changed a place of the group after the group did, such as an edit of the user. A step in
    another place does not refuse the revert. The message says which step to undo first, who made it and in
    which history, by its `DisplayName`. Without one, it says "in one of its histories" for a group over
    several.
- **A group whose entries are all obsolete makes no step.** The answer is `Refused` as well, and the changes
  stay in the document. `StepChanged` reports the group as recorded and then as dropped.
- **A drop before the commit still counts.** A barrier or a clear that lands before the call returns drops
  entries, and the message names it.
- **A save inside the group writes what the group did so far.** The history is clean until the group goes on.
  The commit keeps that saved point, and a revert that ran the entries loses it, because the file holds a
  state that is gone.
- **The caller alone has the answer.** `UndoTracker.RunCompleted` reports the undos and the redos, and no
  revert.
- **A failure sets a barrier.** An entry that throws drops the entries and sets a barrier at their places
  in every history they touch, as a failed undo does.
- **What left the group for good makes the revert `Incomplete`.** No revert takes these changes back:
  - An entry that a barrier, such as a failed undo of another flow, or a clear dropped at its places.
  - An entry under a later step that left the history for good, by `Discard` or beyond a limit. Under an
    obsolete step, or one that `ClearOwnEntries` dropped, that is only one that does not [check the
    content](#entries-that-check-the-content).
  - An entry whose place an undo or a redo of another flow wrote over.
  - A change in a capture that could not be recorded.
  - A barrier that the flow of the group recorded itself, such as one for a permanent delete.
  - An entry that answers `Obsolete`.

  The revert then takes back the entries that remain and answers `Incomplete`, never `Applied` or
  `NothingToApply`, and the message says what became of the rest: a run wrote over all of it, a cleared
  history forgot it, or the document still holds some of it. One that is refused or fails answers `Refused` or
  `Failed`.
- **A capture belongs to the group once it ended.** One that is still open makes a step of its own later, so
  end it before the revert.
- **Only the outermost group reverts.** One that joined another (`UndoGroup.IsNested`) throws, because an
  outer call owns the step. That stays so when the outer group closes first and what the inner one records
  then makes a step of its own.

A command that the [command bridge](UndoGuide.md#the-command-bridge) runs has a group already, so a group that
its handler opens joins that one and cannot revert. The handler reverts the group of its run, which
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
leaves no step: at its commit, `StepChanged` of each history that it changed reports it as recorded and then
as dropped, with the reason of the lost part, and the older steps under it leave too. A group that lost all of
its changes is reported in the same way, so whoever made them hears that they have no undo. Until then,
`RevertAsync` can still take back the rest.

Two cases keep a step:

- **The group recorded the barrier itself.** An action that moves nine files and deletes one for good says so
  with `RecordBarrier`, and the nine moves stay a step. `UndoStep.PartWithoutUndo` has the text of the
  barrier, which a host shows beside the step, and the undo answers `Incomplete` with a message that names it.
- **The history was cleared.** What the group did before the `Clear` belongs to a document that is gone, so
  this history reports nothing of it, and what it does afterward is a step of the new one.

## Several histories

A rename across `a.lua` and `b.lua` is one group that touches both histories, so one step sits on both lists.
It runs only when nothing lies in its way in any history it spans. Otherwise, the `UndoResult` is `Refused`,
and its `BlockingStep` names the step to undo first and the history it is on, so a host can say "Undo 'Typing'
in b.lua first". The message of the result does so with `UndoHistory.DisplayName`, which the host sets, such
as the name of the file. Without one, it says "in another history". The history never undoes that step on its
own.

A refused step offers up to three ways out, and the host chooses. The first needs a step that the result
names. A check that refuses, such as the one of a closed file that another program changed, names none, and
the undo key can stay stuck on that step. Offer the last two after any refusal with a `Step`, therefore. They
take that step, which is `null` when it is only [newer than the call](UndoGuide.md#depth-and-threads), and the
[`RefusalCommands`](UndoGuide.md#the-command-bridge) of the command bridge are both of them:

- **Undo the step that the result names** on its own history, with
  `await blocking.History.UndoAsync(blocking)`, and try again until the result names no other one. That always
  ends at the step, unless a change is in progress or an entry refuses. The undo key in the other history is
  no way out, because it takes the newest step there, and a step of this history can lie in the way of that
  one.
- **`UndoHereOnlyAsync(step)`** undoes the part that belongs to this history. It is available for a group in
  which no child ties this history to another history. The rest of the children stay as a step of each other
  history, at the place in the order that the whole had, and a child that touches several histories keeps them
  together. A group that ties this history to another through a child is refused, and so is any other spanning
  entry, because its change cannot be cut. The part is checked before anything is cut, so a part that is
  blocked is refused and leaves the step whole.
- **`Discard(step, description)`** drops the step from every history it spans without running it, and each of
  them shows the description when its list ends there. The older steps that it was made over are dropped with
  it, and the later ones stay.

A step that leaves one list leaves all of them, because a step that part of its histories dropped cannot undo
as a whole. `UndoTracker.RecordSpanning` records one entry on several histories directly, and as one child of
the group that is open in the flow or of the group that the caller passes, so a step can hold both
single-history and spanning children.

The tracker creates the histories under keys. `CreateHistory` throws for a key in use, `GetOrCreateHistory`
finds or creates, `Rekey` moves a history to a new key as a document does when it is renamed, and
`RemoveHistory` disposes its entries. `UndoTrackerOptions.KeyComparer` makes two spellings of one path one
key. `ActiveHistory` is the history that the focus selects, which the host sets.

**A host that closes one document calls `ClearOwnEntries` and then `TryRemoveEmptyHistory`,** which keeps a
history that still holds a step or that an open group has changed. A step that the document shares with others
then stays on their lists, and its undo reaches the closed document through its entry. `RemoveHistory` alone
drops such a step from the others as well. It is right when the content is gone, as for a document that closes
without a save.

The forgotten changes are still in the document, so an undo of the shared step could write over them. The
shared step therefore stays only when its entries [check the content](#entries-that-check-the-content).
`ClearOwnEntries` keeps the saved point while the steps that it drops are those the file holds, because it
changes no text.

### Entries that check the content

A step can leave the history while the document keeps its change and the older steps stay: `ClearOwnEntries`
forgets it, or its entry answers `Obsolete`. An older entry at the same place then would write over a change
that no step describes. **The history keeps the older step only when each entry of it at that place declares
that its checks compare the content.** It drops the step otherwise, from every history that it is on, and
`StepChanged` says `Dropped` with `Cleared` or `Obsolete`. An open group loses such a change in the same way,
and its revert answers `Incomplete`.

So an entry has to declare it when a user would miss its step in one of these cases:

- The host calls `ClearOwnEntries`, and the entry can be a part of a step of several documents. The
  `DocumentHistoryTracker` of the [document views](DocumentViewsHistoryGuide.md#undo-and-redo-of-a-document)
  makes that call itself when the last view of a document closes.
- An entry that can be recorded later at the same place can answer `Obsolete`.

The declaration is a promise. The undo check answers `Blocked` or `Obsolete` when the places do not hold what
the entry left there, and the redo check does so when they do not hold what the entry found there. An entry
that declares it without such a check writes over the later change without a word. The content includes the
things that the entry [uses](#choosing-places): the check of a paint that compares only the name of the
texture lets the room point at a texture that is gone.

A run relies on it in three more cases:

- A change that comes over the entry after its check [refuses the run](#runs-in-flight).
- The entry is asked again when another one at its place, which would have run before it, says only as it runs
  that it is obsolete.
- Its check decides whether an [exception of the entry](UndoGuide.md#entries) left everything as it was.

The declaration does not keep a step that an undo, a redo or a merge is using at that moment. The step leaves,
and a run that has not started its entries yet is refused with a message that says so.

An entry of `UndoEntryFactory` declares it when it is given both checks, and an entry class returns `true`
from `ChecksContent`:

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
only the state that it puts back, so it never declares it. The history reads the value once, at the record.

### A step that is refused each time

A check can refuse the same step every time, as for a file that another program changed, and no answer can
tell that. So a host without the command bridge offers the discard itself after each refusal:

```csharp
UndoResult result = await level.UndoAsync();

if (result is { Outcome: UndoOutcome.Refused, Step: { } step }
    && await ConfirmAsync($"{result.Message} Give up the undo of '{step.Description}'?"))
{
    step.History.Discard(step, $"the undo of '{step.Description}' that was given up");
}
```

## What ends a step and what holds it up

A step that is dropped is gone for good, and a step that is held up runs once nothing is in its way. *Over*
means that the later step changed a place of the earlier one. When no step names an author or a place, each
step lies over all that came before it, and the table says the same as the [short
one](UndoGuide.md#what-ends-a-step):

| What happens | What it drops | What stays |
| --- | --- | --- |
| A record | The undone steps of the same author, the undone steps of others that it overlaps, and the undone steps over any of these | The undone steps of others in other places |
| A step beyond `MaxDepth`, or the `Discard` of a done one | That step, and the older steps that it lies over | The steps over it, and the undone steps. The `Discard` of an undone step does nothing |
| A step beyond the byte budget, which counts the undone ones too | That step. With a done one go the older steps that it lies over, with an undone one the undone steps over it | The steps over a done one, and the steps under an undone one |
| An undo whose entry has `CanRedo` `false` | That step, and the undone steps over it | Every done step |
| A barrier, a failed run or a capture that could not be recorded | The steps that overlap its places, the older steps that a dropped done step lies over, and the undone steps over a dropped undone one | The steps in other places, and those that came after it |
| `Clear` or `RemoveHistory` | Every step of the history, also one that it shares with others, and the older steps that this one lies over there | The other steps of the other histories |
| An entry that answers `Obsolete` | That entry, and the step when it has no other. At an undo also the older steps that it lies over, and at a redo the entries and the undone steps over it, unless they [check the content](#entries-that-check-the-content) | The done steps over it, and the [rest of the step](UndoGuide.md#groups) |
| `ClearOwnEntries` | Those steps, and of the others the older ones that a done one lies over and the undone ones over an undone one, unless they [check the content](#entries-that-check-the-content) | The steps over a done one |

- **A step leaves as a whole.** A `Discard` of a step that lies over one child of a group drops the group step
  with all of its children, and a spanning step leaves every history that it is on. A group that is still open
  leaves [when it commits](#a-group-that-lost-a-part).
- **A done step lies in the way of an undo,** and so do an open group, a capture, a run and a
  [block](#blocking-undo-while-a-window-is-open) that hold one of the places. A step of several authors is
  held up for the calls of one author, as [several authors](#several-authors) describes. An entry that answers
  `Blocked` holds up its step alone. The step stays whole then, also with an entry that answers `Obsolete`.
- **`RecordBarrier` takes the places** of what cannot be reverted, and a call without them covers everything.

## Following the steps

`UndoHistory.StepChanged` reports what happened to each step as an `UndoStepChangeKind`: it was recorded,
extended by a later entry that merged into it, undone, redone, joined with others or dropped. The
`StepChangedEventArgs` name the author whose undo or redo it was, and an `UndoDropKind` says why a step was
dropped, so a journal or a list of activity needs nothing else. The events come in the order in which
the steps changed. Two threads that change a history raise theirs in any order, so a journal gives its lines a
time of its own, and a view of the steps reads `UndoSteps` and `RedoSteps`. `Changed` says only that the lists
or `IsDirty` changed, or that a place became free.

A run that leaves out the only entry that a step has in one of its histories takes the step off that history.
Its `StepChanged` then says `Dropped` with `Obsolete`, and that of the other histories says `Undone` or
`Redone`.

A handler can call the history itself, such as a validator that undoes a bad step when it is recorded. The
lists change in that call, and it returns before its own events are raised. They come after those of the
change that the handler hears of, so a journal writes "Recorded" before "Undone", whichever handler comes
first.

**A handler shows no dialog.** The thread goes on inside the dialog, and what its calls owe to the host waits
until the handler returns: the events, `RunCompleted` and the disposals. The lists behind the dialog are
right, but a menu that follows `Changed` stays as it was, and an entry that left keeps its file or its memory.
Post the dialog to the dispatcher instead, so the handler returns first.

- **A handler runs for itself.** The events, the disposals, the questions to `TryMerge` and the `reportFault`
  of the tracker run in the execution context that the tracker was made in. They read no `AsyncLocal` of the
  flow that changed the history, such as the name of its author, they join no group of it, and what they open
  stays out of it. What they record is a step also in the middle of a run, because it is no part of the
  running entry. The checks, the undo and the redo of an entry run in the flow of the call that asked for
  them.
- **An event can come in the middle of a run,** before an entry that writes over a later step or that makes a
  saved history unsaved. A handler that waits there for an undo of the same history waits forever.

## Runs in flight

- **Runs on other histories do not wait.** One whose step spans several histories waits until all of them are
  free, and later calls on these histories wait behind it.
- **A call from inside a run is refused at once** when the run holds the history, whether or not the entry
  waits for it. The entry, its checks and the handlers of an event that the entry raised are inside. An undo
  that a handler of `Changed` starts is a run of its own.
- **A call from inside a run for another history** where another run is in flight is refused too when the two
  could wait for each other, also when that history belongs to another tracker. The [design
  page](UndoHistoryDesign.md#28-running-an-entry) lists the cases.
- **A task started under `ExecutionContext.SuppressFlow()`** is not inside the run and queues behind it, which
  is how a host asks for an undo to follow the current one. An entry that awaits such a flow, which undoes in
  a history that the run holds, waits forever, because nothing finds that circle.
- **A record from outside takes effect at once,** also while a run is in flight on its history. While the
  entries of a step are checked, a record over the step refuses the run, and `BlockingStep` names it. A record
  over an entry that is still to run stops the run too when that entry [checks the
  content](#entries-that-check-the-content), and so do a barrier and a `Clear` there. The entries that ran
  [run back](UndoGuide.md#entries), and the run fails when they cannot. The record ends otherwise, when the
  entry writes over it, and the history then ends at the undo. A record made in the async flow of the run
  belongs to the running entry and adds no step, and `UndoTracker.RunningEntry` names that entry. Once the run
  ended, no flow sees it, not even one that the run forked.

## Depth with several authors

`MaxDepth` counts for each author, and a step of two authors counts for both. **No depth counts all authors
together,** so a history that many authors pass through, such as an agent with a new name for each task, grows
with their number. Give an author who returns the same name, or set `MaxEstimatedBytes`. The budget only
counts what the entries tell: `IUndoEntry.EstimatedBytes`, `EstimateBytes` of a capture, and the
`estimatedBytes` of `UndoEntryFactory`. An entry that tells nothing counts as nothing, so a budget alone
bounds no such history:

```csharp
level.Record(
    UndoEntryFactory.Create("Paint", undo, redo, places, author: task.Name, estimatedBytes: before.Length)
);
```

The oldest step is the one that repeated undo calls of the author come to last, so it is the end of
`UndoSteps`. A limit never takes the step that the undo key would take next, nor the one with the last change
of the document. The last change is not the last commit, so a group that commits under later steps can leave
at its own commit. A group that began before the other steps and changed something after them is the oldest
step and has the last change. The history then holds more than its limit until a later step lets the group go.
An undo or a redo makes no step leave for a limit, not even the one that it moved. The next record does.

## The commands of several authors

`UndoCommandOptions.ResolveAuthor` answers who runs a command of the [command
bridge](UndoGuide.md#the-command-bridge). The undo, the redo, their titles and their availability then follow
the steps of that author, and so does the group of a run. The adapters of the text editors and the applier of
workspace edits take the same function, so a key, a menu item and an edit across files name the same author.

A person and several agents can run the same commands. The host knows who calls, so it notes the author in the
flow of the call, and `ResolveAuthor` reads it there:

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

// Undoes the newest step of the assistant.
await RunForAsync("assistant", new CommandRunRequest(UndoCommandSet.UndoCommandId));
```

A menu that the person opens runs outside such a call, so it reads the author that has no name and shows the
steps of the person. So does a menu that the command set or the runner tells about a change, whoever made the
change: make the tracker, the set and the runner as the application starts, and not inside a call for an
author. The dispatchers of WPF and Avalonia and the `DedicatedThreadDispatcher` run a handler in the flow of
its caller. A host with a pump of its own checks that its pump does too. Otherwise, the handler reads no
author, and a document history records each edit of a shown document twice, so an undo adds steps. The
[agent bridge](CommandsAgentBridgeGuide.md) runs the commands of its clients itself and names no client to
them, so a host that tells agents from the person gives the bridge a runner and an `UndoCommandSet` of its
own.

- **`HasPendingChanges` knows no author,** so the undo can be offered for the typing of somebody else and then
  answer that there is nothing to undo.
- **A batch inside a group of someone else** is a step of its own.
- **`RefusalCommands` follow the author too,** so they are for a refused step of whoever runs them. The older
  steps that a discarded step lies over leave with it, also the ones of others.

The reasons for these rules are in [undo with several authors](UndoAuthorsDesign.md), and the [undo history
design](UndoHistoryDesign.md) records the decisions behind the model.
