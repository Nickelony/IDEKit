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
    history.Record(raiseFloor);                 // raiseFloor.Scope is UndoScope.Of("rooms/3/geometry")

UndoAuthorHistory ada = history.ForAuthor("ada");

await ada.UndoAsync();                          // takes back the newest step of ada, whatever others did since
await history.UndoAsync();                      // takes back the newest step of all
```

A history with one author runs by the same rules as one with ten. A step without an author belongs to the one
author that has no name, and a step without a scope changes everything. With those two defaults, the rules below
give the plain undo list and redo list, and no host chooses a mode.

## 2. The scope of a step

`IUndoEntry.Scope` names the places that a step changes. A place is a path of names, such as `rooms/3/geometry`,
and a path covers everything below it:

| Step | Scope | It overlaps |
| --- | --- | --- |
| Raise the floor of room 3 | `rooms/3/geometry` | Other changes of that geometry, and of room 3 as a whole |
| Move an object from room 3 to room 4 | `rooms/3/objects/17`, `rooms/4/objects/17` | Other changes of that object, and of either room as a whole |
| Create room 3 | `rooms/3` | Everything in room 3 |
| A step that names nothing | `UndoScope.Everything` | Every step |

- **A scope is a promise.** The undo, the redo and the checks of an entry read and write only what its scope
  names. Two steps whose scopes do not overlap can then run in either order with the same result, and the rules
  in section 3 rest on that.
- **The default is `Everything`,** because a forgotten scope then refuses an undo, and a scope that is too small
  would damage the document without a word.
- **A group changes what its children change.** Its scope is the union of theirs.
- **A place names an identity, not a position.** A slot that is freed and used again by another room is another
  place, so the host gives it another name.
- **A place is text.** It holds no reference to an object, so it can be written to a log or sent to another
  process.

## 3. One list in the order of the changes

The history keeps one list of steps in the order they were made, and each step is done or undone. The undo list
and the redo list are two readings of it. Four rules run it:

1. **An undo needs no later step in its way.** A done step can be undone unless a later done step overlaps it.
2. **A redo needs the state it was made for.** An undone step can be redone unless an earlier undone step or a
   later done step overlaps it.
3. **A record ends the redo that it contradicts.** The undone steps of the same author leave the list, and so do
   the undone steps of others that the new step overlaps.
4. **A step that leaves takes its dependents along.** When a done step leaves the list, it stays done for good, so
   the earlier done steps that it overlaps can never be undone and leave with it. When an undone step leaves, the
   later undone steps that it overlaps leave with it.

The call chooses the step, and the rules only allow or refuse it:

| Call | The step it chooses |
| --- | --- |
| `history.UndoAsync()` | The newest done step |
| `history.RedoAsync()` | The step that was undone last |
| `history.ForAuthor(author).UndoAsync()` | The newest done step of the author |
| `history.ForAuthor(author).RedoAsync()` | The step of the author that was undone last |

Within one history, the rules never refuse the two calls without an author, because nothing lies in the way of the
step they choose. An author can be refused, and the result names the step in the way and its author, so a host can say
"Grace changed the floor of room 3 after you". The history never undoes that step on its own.

Rule 4 is the one that is easy to miss. Without it, a step that was dropped for its age or by a new record leaves
others behind that still look ready, and running them gives a state that nobody made.

## 4. What the rules mean for the rest of the package

- **The depth counts for each author.** `MaxDepth` drops the oldest step of the author who has too many, so a busy
  author does not push out the steps of a quiet one. Rule 4 still applies.
- **The byte budget counts the whole history,** because memory has one owner. It drops the oldest step of all.
- **The saved point is a set of done steps.** Independent steps can be undone in any order, so a history is at its
  saved point when the same steps are done as when it was saved. The point is lost when a step leaves the list in
  another state than the one that was saved.
- **A failure ends what it may have damaged.** An entry that throws after it changed something ends the steps that
  its scope overlaps, by rule 4. The steps of others in other places stay. A failed step that changes everything
  ends the history, as a barrier does.
- **A spanning step follows the rules in each history it is on.** It runs when nothing overlaps it in any of them.
  Its histories hold it as one step, so it leaves all of them together.
- **A merge reaches past the steps of others.** A drag records many entries, and another author can record between
  two of them. The entry merges into the newest step of its own author when no later step overlaps it, so the drag
  stays one step.
- **One run at a time for each history.** An undo of one author waits for the undo of another to end, as two
  calls of one author do, and a record from outside waits for the run.
- **An open group is a change in progress.** An undo is refused while a group of another author is open and one of
  its children overlaps the step, because the state between two of its children is nobody's.

Two groups that are open at the same time and change the same place in turn cannot be separated afterward, so
the history refuses to undo either alone, and `DiscardNewest` is the way past them. A host prevents it: it asks `FindOverlap(scope, author)` before it
starts a command, and waits or refuses while the place is taken.

## 5. The public surface

- **`UndoHistory`** keeps `Record`, `UndoAsync`, `RedoAsync`, `CanUndo` and `CanRedo`. `NextUndo`, `NextRedo`,
  `UndoSteps` and `RedoSteps` give `UndoStep` values, which hold the description, the author and the scope. They
  stand for the parallel lists of descriptions and authors.
- **`UndoAuthorHistory`** reads and runs the steps of one author and has the same members, except the record. A
  menu that shows "my steps" binds to it in place of the history.
- **`UndoStepChanged`** reports each step that was recorded, undone, redone or dropped, and which author asked for
  it. A journal, a list of activity and a program that shares the document all follow it.
- **`UndoResult.BlockingStep`** names the step in the way.
- **The calls that name an author are gone.** `UndoIfAuthorAsync`, `RedoIfAuthorAsync`, `CountNewestUndoStepsBy`
  and the outcome `NotByAuthor` answered whether the newest step belongs to an author. The history of an author
  answers the same, and does not need the step to be the newest.
- **The command set takes an author.** Undo and redo of `UndoCommandSet` act on the whole history or, with an
  author in the options, on the steps of whoever runs the command.

## 6. How it is tested

The rules are checked against a replay. A test makes random sessions of several authors who record, undo, redo,
save and overflow the depth, over scopes that nest, overlap or name everything. After each call, the document must
equal the one that results from making only the done steps, in order, from the start. The same sessions with one
author must give the lists of a plain undo and redo list.

## 7. Editing one document from several computers

This page is the part of shared editing that decides whose change an undo takes back. It leaves out how a change
reaches another computer, and keeps three doors open for it:

- An author, a scope and a description are text, so a message can carry them.
- An undo is reported as a change like any other, so the program can send its result on.
- A conflict is refused with a reason, and never merged silently, so every computer can reach the same answer.

A program that shares a document adds the rest: one computer that puts the changes in order, a form of each change
that can be sent, a way to join and to catch up, and what the others see of each person. An entry cannot be sent,
because it holds code and objects of its own process. What can be sent is the new state of the places in its scope.

## 8. Rejected alternatives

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
