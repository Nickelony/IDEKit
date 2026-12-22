# Undo with several authors - design rationale

A history can hold the steps of several authors who change one thing at the same time, and each of them undoes
and redoes their own steps without waiting for the others. An author is whoever makes a change: a person, a
second person, a script or an AI agent. The history does not tell these apart.

The [undo history design](UndoHistoryDesign.md) owns the entry, the group and the run that this page builds on.

## 1. One model, and nothing extra for one author

One author needs no new word:

```csharp
history.Record(entry);
await history.UndoAsync();
```

Several authors need two facts for each step, who made it and what it changed:

```csharp
using (tracker.BeginGroup("Raise the floor", author: "ada"))
    history.Record(raiseFloor);                 // raiseFloor.Places is UndoPlaces.Of("rooms/3/geometry")

UndoAuthorHistory ada = history.ForAuthor("ada");

await ada.UndoAsync();                          // takes back the newest step of ada, whatever others did since
await history.UndoAsync();                      // takes back the newest step of all
```

A history with one author runs by the same rules as one with ten. A step without an author belongs to the one
author that has no name, and a step without places changes everything. With those two defaults, the rules below
give the plain undo list and redo list, and no host chooses a mode.

## 2. The places of a step

`IUndoEntry.Places` names what a step changes. A place is a path of names, such as `rooms/3/geometry`, and a path
covers everything below it:

| Step | Places | It overlaps |
| --- | --- | --- |
| Raise the floor of room 3 | `rooms/3/geometry` | Other changes of that geometry, and of room 3 as a whole |
| Move an object from room 3 to room 4 | `rooms/3/objects/17`, `rooms/4/objects/17` | Other changes of that object, and of either room as a whole |
| Create room 3 | `rooms/3` | Everything in room 3 |
| A step that names nothing | `UndoPlaces.Everything` | Every step |

- **The places are a promise.** The undo, the redo and the checks of an entry read and write only what its places
  name. Two steps whose places do not overlap can then run in either order with the same result, and the rules in
  section 3 rest on that. State that is computed again from the places, such as the light of a room, does not count.
- **The default is `Everything`,** because a forgotten place then refuses an undo, and a place that is missing from
  the promise would damage the document without a word.
- **The history reads the places once, at the record.** An entry that learns only later what it changed belongs in a
  group or a capture that takes its places first.
- **A group changes what its children change, in each history.** A rename that also edits a text file holds the path
  in the history of the file tree and the text in the history of the file.
- **A place names an identity, not a position.** A slot that is freed and used again by another room is another
  place, so the host gives it another name.
- **A place is text.** It holds no reference to an object, so it can be written to a log or sent to another
  process.

One step that changes everything lies in the way of every older step. A host therefore gains from places when nearly
all of its common steps name them, and not entry by entry. `UndoStep.Places` shows a host which step named none.

## 3. One list in the order of the changes

The history keeps one list of steps, and each step is done or undone. The undo list and the redo list are two
readings of it. The order is that of the changes and not that of the commits: a group can close after another author
has recorded, so each entry gets its number at its record.

A step **lies over** another one when, in one history, one of its changes came later than a change of the other and
their places overlap. Six rules run the list:

1. **An undo needs nothing in its way.** A done step can be undone when no done step lies over it.
2. **A redo needs the state it was made for.** An undone step can be redone when it lies over no other undone step
   and no done step lies over it.
3. **A record ends the redo that it contradicts.** The undone steps of the same author leave the list, and so do
   the undone steps of others that the new step overlaps, in the histories it is on.
4. **A step that leaves takes its dependents along.** When a done step leaves the list, it stays done for good, so
   the done steps that it lies over can never be undone and leave with it. When an undone step leaves, the undone
   steps that lie over it leave with it.
5. **Steps that lie over each other become one step.** Two flows that change one place in turn cannot be separated
   afterward. When the last of them enters the list, they join, and the joined step names all of its authors.
6. **A failure ends what it may have damaged.** An entry that throws after it changed something ends every step that
   overlaps it, done and undone, and the saved point.

Rule 4 is the one that is easy to miss. Without it, a step that was dropped for its age or by a new record leaves
others behind that still look ready, and running them gives a state that nobody made. It has two exceptions, a step
whose check answers that it is obsolete and the steps that `ClearOwnEntries` drops. They leave alone, because the
document has changed outside the history there, and only the checks of the remaining entries can tell what still
holds.

The call chooses the step, and the rules only allow or refuse it:

| Call | The step it chooses |
| --- | --- |
| `history.UndoAsync()` | The newest done step, which is one that no done step lies over |
| `history.RedoAsync()` | The step that was undone last |
| `history.ForAuthor(author).UndoAsync()` | The newest done step of the author |
| `history.ForAuthor(author).RedoAsync()` | The step of the author that was undone last |
| `history.UndoAsync(step)`, `history.RedoAsync(step)` | The step that the host hands over |

Within one history, no finished step lies in the way of the two calls without an author. An author can be refused, and
the result names the step in the way and its author, so a host can say "Grace changed the floor of room 3 after
you". The history never undoes that step on its own, and it never skips to an older step of the author, because the
person would not know what the key takes back. A host that shows the list can hand over an older step that is free.

A joined step belongs to several people. The calls without an author run it, and the call of one author is refused
and names the others.

## 4. A change in progress holds its places

A group, a capture and a run take time, and other authors work during it. Each of them holds places until it ends:

| In progress | It holds |
| --- | --- |
| An open group | What its children have changed, and the places it was opened with |
| An open capture | The places it was opened with, because its old state is already taken |
| An undo or a redo that runs | The places of its step |

- **An undo, a redo, a revert and a barrier are refused** while a change in progress holds one of their places. The
  author does not matter, because one author can have two flows. Calls from inside the group are free to go on.
- **`BeginGroup` and `BeginCapture` can take their places at the start** and answer who holds them. One call takes a
  place, so two authors cannot both hear that it is free. A host that starts a command for an author opens its group
  this way, and waits or refuses while the place is taken.
- **A record is never refused,** because the change has already happened.
- **A history with a change in progress is dirty** when a child changed it after the save.
- **A revert of a group needs nothing of others in its way.** Records in other places do not refuse it.

## 5. What the rules mean for the rest of the package

- **The depth counts for each author.** `MaxDepth` drops the oldest step of the author who has too many. The steps
  of others stay unless the dropped step lies over them.
- **The byte budget counts the whole history, done and undone,** because memory has one owner. It drops the oldest
  step of all.
- **The saved point is a set of done steps.** Independent steps can be undone in any order, so a history is at its
  saved point when the same steps are done as when it was saved. The point is lost when a step leaves the list in
  another state than the one that was saved.
- **A spanning step follows the rules in each history it is on.** It runs when nothing lies over it in any of them.
  Its histories hold it as one step, so it leaves all of them together, and rule 4 goes on in each.
- **A merge reaches past the steps of others.** A drag records many entries, and another author can record between
  two of them. The entry merges into the newest step of its own author when no later step overlaps the old or the
  new entry, so the drag stays one step. A save seals the newest step of every author.
- **One run at a time for each history.** An undo of one author waits for the undo of another to end, as two
  calls of one author do, and a record from outside waits for the run.
- **A barrier can name places.** It ends the steps that overlap it, and without places it ends the history.

## 6. The public surface

- **`UndoHistory`** keeps `Record`, `UndoAsync`, `RedoAsync`, `CanUndo` and `CanRedo`. `NextUndo`, `NextRedo`,
  `UndoSteps` and `RedoSteps` give `UndoStep` values, which hold the description, the authors and the places. They
  stand for the parallel lists of descriptions and authors.
- **`UndoAuthorHistory`** has the undo, the redo, their questions, the next steps and the two lists for one author,
  and a `Changed` event. A menu that shows "my steps" binds to it in place of the history.
- **`CanUndo` says that a step exists.** Whether something lies in its way can change from one moment to the next,
  so a separate question answers it, and a menu can stay enabled and explain the refusal.
- **`StepChanged`** reports each step that was recorded, undone, redone, joined or dropped, who asked for it when the
  call names an author, and why a step was dropped. A journal, a list of activity and a program that shares the
  document all follow it.
- **`UndoResult.BlockingStep`** names the step in the way.
- **The calls that name an author are gone.** `UndoIfAuthorAsync`, `RedoIfAuthorAsync`, `CountNewestUndoStepsBy`
  and the outcome `NotByAuthor` answered whether the newest step belongs to an author. The history of an author
  answers the same, and does not need the step to be the newest.
- **The command set takes an author.** Undo and redo of `UndoCommandSet` act on the whole history or, with a function
  in the options that names whoever runs the command, on the steps of that author.

A host names each person and each agent on its own. Two agents with one name are one author, and one of them can take
back the work of the other.

## 7. How it is tested

The rules are checked against a replay. A test makes random sessions of several authors who record, undo, redo,
save, group, merge, fail and overflow the depth, over places that nest, overlap or name everything. After each call,
the document must equal the one that results from making only the done steps, in order, from the start. The same
sessions with one author must give the lists of a plain undo and redo list, except where rule 4 reaches another
history through a spanning step.

## 8. Editing one document from several computers

This page is the part of shared editing that decides whose change an undo takes back. It leaves out how a change
reaches another computer, and keeps three doors open for it:

- An author, the places and a description are text, so a message can carry them.
- An undo is reported as a change like any other, so the program can send its result on.
- A conflict is refused with a reason, and never merged silently, so every computer can reach the same answer.

A program that shares a document adds the rest: one computer that puts the changes in order, a form of each change
that can be sent, a way to join and to catch up, and what the others see of each person. An entry cannot be sent,
because it holds code and objects of its own process. What can be sent is the new state of its places.

## 9. Rejected alternatives

- **A history for each author.** Two lists do not say which of two changes of one place came first, and that is
  the one thing an undo must know.
- **A history for each place, such as a room.** It exists already as a history for each context, and it answers
  "undo here" and not "undo mine". A person expects undo to follow time.
- **Undo without a conflict check.** It restores an old state over the newer change of another author.
- **Transforming the older step over the newer one,** as text editors for several people do. It needs a rule for
  each pair of kinds of change. Text has two kinds, and a level editor has hundreds.
- **Undoing the steps in the way as well.** It takes back work that the author did not make.
- **A mode for several authors.** Two sets of rules would have to agree, and a host with one author is already the
  simple case of the one set.
- **Places that are read as well as changed.** Two steps that only refer to the same object would no longer overlap.
  It allows more, needs a second promise from every entry, and can be added later without a break.
- **Refusing steps that lie over each other for good.** Nobody could undo below them, and dropping them would take
  every older step along that they lie over.
- **Separate undo inside one text file.** The offsets of an edit move with every edit before it, so a text edit
  changes its whole document. Two authors of one file undo in the order of time.
