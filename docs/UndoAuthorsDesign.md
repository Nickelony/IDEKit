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

`IUndoEntry.Places` names what a step changes. A place is a path of names, such as `rooms/3/geometry`, and a
path covers everything below it. The [guide for several authors](UndoAuthorsGuide.md#choosing-places) shows
how a host chooses the places of its changes, and these are the reasons behind them:

- **The places are a promise.** The undo, the redo and the checks of an entry read and write only what its places
  name. Two steps whose places do not overlap can then run in either order with the same result, and the rules in
  section 3 rest on that. State that is computed again from the places, such as the light of a room, does not count.
- **The default is `Everything`,** because a forgotten place then refuses an undo, and a place that is missing from
  the promise would damage the document without a word.
- **The history reads the places once, at the record.** An entry that learns only later what it changed belongs in a
  group or a capture that takes its places first.
- **A capture names its places before the change.** Its default is `Everything` as well, so a capture without places
  holds the whole history while it is open.
- **A group changes what its children change, in each history.** A rename that also edits a text file holds the path
  in the history of the file tree and the text in the history of the file.
- **A place names an identity, not a position.** Two rooms that have one slot in turn are two places. An entry
  that writes the slot too, as the undo of a deletion does, names it as a place beside the room, so it waits
  for the room that has the slot now.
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
2. **A redo needs the state it was made for.** An undone step can be redone when it lies over no other undone
   step.
3. **A record ends the redo that it contradicts.** The undone steps of the same author leave the list, and so do
   the undone steps of others that the new step overlaps, in the histories it is on. When an entry of a step takes in a
   later change, only the places of that entry count.
4. **A step that leaves takes its dependents along.** When a done step leaves the list, it stays done for
   good, so the steps that it lies over can never run again and leave with it, and so does what an open group
   changed below it. An open group that lost a change this way is no whole step any more, so the rest leaves
   by this rule once it commits. The undone steps that were made over it stay, because the document still
   holds what they were made on. When an undone step leaves, the undone steps that lie over it leave with it.
5. **Steps that lie over each other become one step.** Two flows that change one place in turn cannot be separated
   afterward. When the last of them enters the list, they join, and the joined step names all of its authors. This
   goes over any number of steps: three that lie over each other in a circle join as well.
6. **A failure ends what it may have damaged.** An entry that throws after it changed something ends every step that
   overlaps it, done and undone, and the saved point.

No list holds a done step over an undone one, because the record of that step ended the undone one. So only
another undone step, or a change in progress, lies in the way of a redo.

Rule 4 is the one that is easy to miss. Without it, a step that was dropped for its age or by a new record leaves
others behind that still look ready, and running them gives a state that nobody made. Two kinds of steps leave
alone:

- **What is gone.** An entry that answers `Obsolete` can never run, such as one whose trash was emptied. Its
  change leaves its step, the other entries run, and the answer names it ([section 2.3 of the history
  design](UndoHistoryDesign.md#23-groups)). A step with nothing else leaves.
- **What `ClearOwnEntries` drops,** or a document that closes would take the undo of a shared rename from the
  other documents.

**A step that leaves alone takes only the entries along that do not look.** Nobody knows what the document
holds next to it. The change of a done one can still be there, and an older entry would write over it. When a
redo finds an entry gone, the document never holds its change again, and the undo of what was made over it
would write the lost change. An entry whose checks compare the content (`IUndoEntry.ChecksContent`) finds that
out itself, so its step stays. Any other one leaves as rule 4 says, from every history of its step and out of
an open group, and what it leaves behind counts in the same way. Such a step could only be refused each time,
and it would hold up the undo or redo key. The default is that an entry does not look, because one that says
so by mistake would write over the text without a word.

The rest of a step whose run finds an entry gone is not next to it in this sense. An undo takes the rest back
in the same run, and a redo leaves out what was made over the entry.

The call chooses the step, and the rules only allow or refuse it:

| Call | The step it chooses |
| --- | --- |
| `history.UndoAsync()` | The newest done step, which is one that no done step lies over |
| `history.RedoAsync()` | The step that was undone last |
| `history.ForAuthor(author).UndoAsync()` | The newest done step of the author, the first one of the author in `UndoSteps` |
| `history.ForAuthor(author).RedoAsync()` | The step of the author that was undone last |
| `history.UndoAsync(step)`, `history.RedoAsync(step)` | The step that the host hands over |

A call that waited for another run chooses when its turn comes, and [refuses a step that is newer than the
call](UndoHistoryDesign.md#28-running-an-entry).

`UndoSteps` has the order in which repeated calls of `history.UndoAsync()` take the steps, and the list of an author is
that list without the steps of the others. A step can wait for another one of the same author by way of a step of
somebody else, so the order comes first and the author second. The call of an author is therefore never refused for a
free step of the same author.

Within one history, no finished step lies in the way of the two calls without an author. An author can be refused, and
the result names the step to undo first and its author, so a host can say "Grace changed the floor of room 3 after
you". The history never undoes that step on its own, and it never skips to an older step of the author, because the
person would not know what the key takes back. A host that shows the list can hand over an older step that is free.

A step in the way can wait for another one itself, also in another history, so a refusal goes on to the end of that way.
It names a step that nothing keeps from running, or a change in progress. A host that hands over whatever the refusals
name therefore always comes to the step that it asked for. The undo key alone does not have to: it takes the newest step
of its history, and each of two histories can have a newest step that waits for the other one.

A joined step belongs to several people. It is in the lists of each of them, and it counts for the depth of each. The
calls without an author run it, and the call of one author is refused and names the others.

## 4. A change in progress holds its places

A group, a capture and a run take time, and other authors work during it. Each of them holds places until it ends:

| In progress | It holds |
| --- | --- |
| An open group | What its children have changed, and the places it was opened with |
| An open capture | The places it was opened with, because its old state is already taken |
| An undo or a redo that runs | The places of its step |
| A group that is taken back | What the group held, until the revert ends |
| A `BlockUndo` of the host | The places it was made with, against an undo, a redo and a revert alone |

- **An undo, a redo and a revert are refused** while a change in progress holds one of their places. The author does
  not matter, because one author can have two flows.
- **Calls from inside a group are free where the group holds a place.** They are refused only where the group itself
  changed the place after the step, because that change would lie under the undo. An open capture refuses its own flow
  too, because a change under its old state would be lost.
- **A block of the host holds nobody but a run.** A window that stays open works on what it read, so nothing
  may be undone below it, but it has changed nothing, so others record there, save and begin groups of their
  own. It refuses the calls of every flow, also of its own, because it has none: it begins and ends in the
  events of a window. A call that was made before it ends as if it were not there. A refusal would come for an
  undo that the user asked for before the window opened, and halfway through a step whose entry undoes in
  another history.
- **`UndoHistory.TryBeginGroup` and `TryBeginCapture` take their places at the start,** or answer who holds
  them. One call takes a place, so two authors cannot both hear that it is free. A host that starts a command
  for an author opens its group this way, and refuses while the place is taken. `Changed` is raised when a
  holder lets go of its places without a step too, so a host that waits for a place asks again then, and one
  that shows who works where reads it again.
- **What was taken stays taken until the end of the one who took it,** whatever happens to a group around it. Section 6
  has the rule for groups inside groups.
- **A record and a barrier are never refused,** because the change has already happened. A barrier drops what an open
  group changed at its places, and a revert of that group then answers `Incomplete`. So does the revert of a group in
  which the barrier was recorded, because "reverted" says that nothing of the action is left.
- **Nothing waits for the end of a run.** A record, a barrier and a save count from their call, also while a run changes
  their history. Section 6 says what that means for the step that runs.
- **A capture over which something ended adds no step.** A barrier, a `Clear`, a step that is dropped or an undo of
  another flow can change a place of an open capture for good. The old state of the capture is older than that change,
  so an undo to it would take the change back. The history ends at the places of the capture instead, and
  `UndoCaptureOutcome.NoStep` says so.
- **A record inside an open capture joins it.** When another author records at a place of the capture, the two are one
  step by rule 5. The undo ends at the state in which the capture began. It has no redo, because the capture
  knows the states at its two ends only and the entry between them knows neither.
- **A capture that ends without a commit counts as one,** as a group does. An exception in the middle of a change leaves
  a step that takes the change back, and not a changed document that nobody can tell from the saved one.
- **Equal states say that nothing changed only when nothing came over the places.** The host can have put back
  a value on which a change of another author was built, and an undo of that change alone would bring a half
  of the capture back. So the capture is recorded with equal states then, and the two are one step. Another
  capture that began inside and is still open counts as well, because its old state can hold that half, and so
  does one that reads the state of its end on another thread at this moment. An inner capture that ended
  without a step does not count.
- **A host that changed nothing says so with `EndUnchanged`,** and then nothing is recorded, whatever others did
  meanwhile.
- **A history with a change in progress is dirty** when a child of a group changed it after the save. A capture says
  what it changed only when it ends, so an open one does not count yet.
- **A history is dirty while the entries of a run work in it.** From the first entry on, the document holds
  neither the state before the run nor the one after, so a window that closes then asks about it. `Changed`
  tells it before the first entry when the history was clean, because an entry can take long. The other
  histories of a step that is undone here only stay as they are.
- **The events come before the next entry of a run.** What the start of an entry changes on the lists, such as
  a step that it writes over or a part that is cut off, is told before the entry is called. The lists and the
  events so agree while the entry works, however long that takes. When `ClearOwnEntries` forgets a step that
  an entry of the run will still write over, that step ends as written over at once, because the change is
  lost in any case.
- **A save in the middle of a change saves nothing for sure.** The file can hold a half of it while an entry
  of a run works, a capture is open or a recorder extends an entry with `TryAmendNewest`, so `MarkSaved` then
  loses the saved point, and the history stays dirty until the next save. `TryBeginSave` holds everything
  while the host reads the document, and answers who keeps it out.
- **A revert of a group needs nothing of others in its way.** Records in other places do not refuse it, and a refused
  revert keeps the step of the group in the order of its changes, below the later steps of others. A revert ends the
  undone steps that were made over the group, by rule 4.

## 5. What the rules mean for the rest of the package

- **The depth counts for each author.** `MaxDepth` drops the oldest step of the author who has too many, which
  is the last one in the order of the undo calls. By its last change, a step that a long group lies under
  would be the oldest one and would take the group along. The steps of others stay unless the dropped step
  lies over them. A joined step can put all of its authors above the limit at once. The newest of their oldest
  steps then leaves first, because it can be the joined one, and the others are back at the limit without it.
- **A limit never takes a newest step,** which is the one that an undo takes next or the one that changed
  last. They are two steps where a group began before a step and ended after it: the group changed last, and
  it waits for the step over it. The oldest step stays while it is one of the newest, as such a group is when
  it lies under all others. It also stays while it would take one of them along by rule 4, which can go
  through a step of another author or a group that is still open. The history then stays above the limit until
  a later step lets the oldest one go. The depth keeps the newest steps of the history and those of the
  author, and the budget keeps those of the history. For the budget, an undone step can be the one that
  changed last. A step of several histories leaves all of them by the limit of one, which asks for its own
  newest steps only, because a history that nobody works in would hold up the others for good.
- **The byte budget counts the whole history, done and undone,** because memory has one owner. It drops the oldest
  step of all, and a newest step stays even when that one alone is larger. While a run uses a step, all steps stay, and
  the end of the run brings the budget back when something was recorded meanwhile.
- **An undo or a redo makes no step leave for a limit,** because it adds nothing to the history. The step that
  it moved can be the oldest one by its last change, as one under a long group is, and its redo would be gone
  at once. A history above its limit stays there until the next record.
- **The saved point is a set of done changes.** Independent steps can be undone in any order, so a history is at its
  saved point when the same changes are done as when it was saved. The point is lost when a change leaves the list in
  another state than the one that was saved, as an unsaved step does that is dropped as obsolete. A group that was saved
  while it was open is clean until it goes on, and its later undo makes the history dirty.
- **A spanning step follows the rules in each history it is on.** It runs when nothing lies over it in any of them.
  Its histories hold it as one step, so it leaves all of them together, and rule 4 goes on in each.
- **An undo in one history only cuts the step.** `UndoHereOnlyAsync` runs the changes of a group in one
  history, and the rest stays a step of the other histories at its place in the order. The host hands the step
  over, as it does to `Discard`, because the refused step of an author need not be the newest one of the
  history. The step is cut when the first entry starts, and the parts are one step again when no entry changed
  anything and nobody touched one of them meanwhile. Another flow can have used the rest, and
  `ClearOwnEntries` can have dropped the part alone, which leaves the rest to the other histories. Every part
  names all authors of the whole.
- **A merge reaches past the steps of others.** A drag records many entries, and another author can record
  between two of them. The entry merges into the newest step of its own author when no later step overlaps the
  old or the new entry, so the drag stays one step, whose places are those of both. Nothing merges into a step
  that the last save holds, whatever became of the saved point, or that was there before a barrier, wherever
  it is. A run ends the merges into its step and into every step of its authors in its histories, and the
  steps of others go on. A capture never merges into an entry that was recorded while it was open, because the
  older state is its own, and an entry that the host recorded over a set of histories stays a step of its own.
- **One run at a time for each history,** in the order of the calls. An undo of one author waits for the undo
  of another to end, as two calls of one author do. Two runs never wait for each other: a call holds nothing
  while it waits, and a call from inside a run waits only for a history that was created after every history
  that the runs around it hold. Any other one that is busy refuses that call.
- **A barrier can name places.** It ends the steps that overlap it, and without places it ends the history. A failure
  is a barrier at the places of the failed step, in each of its histories.
- **A file operation names its paths.** The steps of a tree overlap where their paths do, compared as the file system
  of the tree compares them. A permanent delete then ends the steps of what it deleted, and not those of other
  folders. A copy names its source too, because its redo reads it.

## 6. How the engine keeps the order

Hosts call from any thread, their entries take time, and their code can call the history again. These rules hold at
every moment, and each answer of the package follows from them. A change of the engine keeps them, or changes this
section.

**One order in time.**

- Whatever a history is told takes effect in the call, under the one lock of the tracker. No list of waiting
  records exists, so nothing arrives late, and whoever asks sees all that was told before.
- A change gets its number in the same moment in which the lists take it in. What the rules need from the host, such
  as the places, the author and the size of an entry, is read before the lock, so no code of the host can come between
  the number and the effect.
- What takes time is an interval and no point. A capture lasts from the moment in which its state was read to its
  end, and the *turn* of an entry from its call to its end. When the order inside an interval is not known, the
  answer is the one that cannot damage the document or claim a save: one step less, or a mark "changed" too much.

**No code of the host under a lock.** The members of an entry, `TryMerge`, the comparer and the text of a key, the
reporter of faults, the events and the disposals run outside it. So does the synchronization context of the host, to
which an `await` posts when it goes on: whoever waits for a place or behind a run first leaves the lock under which the
wait ended.

**The code of the host runs for itself.** Handlers, `TryMerge` and what is read after it, disposals and the
reporter of faults run in the execution context that the tracker was made in, also when a dispatcher runs them
later. In the flow of the author who caused them, a menu would show the steps of that author to somebody else,
a record of a handler would join the group of that author, and a group that a handler opens would collect what
the author does next. The context of whoever subscribed is no better one, because an author can open the view
that subscribes. Only the mark of the run goes along, so a handler that asks for an undo that would wait for
itself is refused. The mark says as well that the call is no part of the running entry, so a record, a group
and a capture of a handler make steps in the middle of a run too. What the caller asked for by the call runs
in its own flow: the members that a record reads, and the checks, the undo and the redo of an entry.

**A group ends with its own handle.** Every call that opens a group holds the places that it took until its own handle
is disposed or reverted, so nobody loses a place in the middle of the work.

- A nested call joins the group of its flow unless it names another author. What the nested group records goes to the
  outermost group that is still open of those that it joined. Once they have ended, the nested one goes on as a group of
  its own.
- A call that names another author opens a group of that author. Work that a command of one author starts for another
  one runs in the flow of the command, so the flow does not say whose work it is, and the name does. The flow is back in
  the outer group when the inner one ends.
- The places that the flow holds with groups of the same author are free to a nested call, also when a group
  of another author lies between them and when the call names one of the groups. Those of a group of another
  author are not free, and neither are those of a nested group in a flow beside this one. A save changes
  nothing and the flow stands still around it, so no group of the flow keeps it out, whoever opened the group.
  A revert takes back only what its own group did, so a group around it keeps it out only where that one
  changed the place since.
- A call from inside an undo, a redo or a revert asks and holds like any other. Free to it are the places of
  the runs that it comes from, those of a group that such a run takes back, and what was free to the call that
  started the run, because that call waits for the entry. This holds on whichever thread the entry goes on.
  What its group records while the run lasts belongs to the running entry.
- A single record joins the group of its flow whoever its entry names, because a step has the author of its group. An
  author whose work starts inside the group of another one therefore opens a group.
- A group that waits gets its places in the moment in which the last of them becomes free, under the lock. Whoever asks
  a moment later finds them taken, so one who takes the same place again and again does not pass the one who waits.
- One call can hand a place from one holder to the next, as the end of a capture hands it to the group that takes the
  change. The place is free for nobody in between, so the waiting groups are looked at once, at the end of the call.

**What is in use stays.** A run and a question to `TryMerge` use the entries of a step outside the lock, so
they pin it. A pinned step does not leave, join, merge or grow, and no limit drops a step of its histories.
What the rules decide about it meanwhile is noted in the pin and done when the use ends. Where a later barrier
ended the history since, the history keeps the name of that one. The rules then count again for the step and
for what the run cut off it: each joins the steps that lie over it and under it by now, and its histories keep
their limits. Until then the lists of a history leave out two steps that lie over each other, because none of
them can be undone alone.

**A run gets its place in time when its first entry starts,** and not at its call.

- The rules and the token are asked right before that entry, on its own thread and in one step with the start. A step
  that came to lie over the run while its entries were checked refuses it, and so does a capture that began there.
- An entry that answers "obsolete" is dropped alone only when the rules still allow the run. When a step came over it
  meanwhile, the run is refused and names that step, because the answer may be about the new state.
- A change that is recorded at the places of an entry in its turn counts as made after the turn. No history
  can tell which of the two came first, so a host whose flows work at the same time takes the places before it
  changes them. For the same reason the history loses its saved point, and each undo and redo of that change
  or of an older one loses it again: the change can have been made on what the entry had not taken back yet,
  so its undo leads to a state that no list describes. A save in between holds such a state, and the older
  steps at the place do not return to it either.
- A step can have several entries, and what other flows recorded over a later one while the first ones worked is written
  over by it. That change leaves for good, and the step with it, so no step is left that would take the change back
  wrongly.
- An `UndoHereOnlyAsync` cuts its step at this moment, so a refusal before it leaves the step whole.

**What a loss covers.**

- A capture is covered when a change that is newer than its old state left for good, or when the turn of a run changed
  its places. A `Clear` covers every capture of the history, because the document can be another one from then on.
- A covered capture ends the history at its places, and so does one whose state cannot be read at its end,
  because the document can hold a change that no step knows. The steps that leave there report `Barrier`, and
  the history names what ended over the capture last, or else the capture. A run ends there when its entry
  does. It ends what a barrier at its places ends, so a redo of its author at another place stays. One whose
  host changed nothing ends without a loss.
- A capture reads its old state while others go on. What came to its places meanwhile, a capture that was put back
  included, can be half in that state, so the capture is covered then.
- A step that leaves for good ends the use of the steps that it lay over: a run that goes on there finds no
  step to move when it ends, and a merge that was asked there keeps nothing. That holds for an undo and a redo
  alike, because a redo would write over the change that stays. Only a step that the host discards during its
  own undo can still be done again, because the undo took its change back.
- A step that is dropped alone stays in the document. The entries under it can cover no more, neither by a
  merge nor by an amend, because their undo would take the change over them back. The undo and the redo of
  every older change lose the saved point from then on, because their redo does not bring back the change that
  stayed. One number for each history says which changes are older. It knows no places, so a history can have
  unsaved changes although its document equals the file, which asks once too often and loses nothing.
- A limit drops the oldest step with what it lies over, and drops nothing while a newest step is among them. The history
  asks again with the next step that is recorded, extended or run there.
- A step that left holds nothing. `UndoStep`, `StepChanged` and an execution context that a flow kept reach no entry of
  it.

**The saved point is exact or lost.** A save before the first entry of a run starts holds exactly the steps
that are done. From that moment to the end of the run, while a capture is open in the history or while an
entry there is extended, it loses the point at once. The run itself does not touch the point, so one that is
refused or canceled by its first entry leaves a clean history clean, and `Changed` says so.

- A save that the host has begun is a failed one until the host says that the file was written. Whatever else ends it
  loses the point, because the file can hold a part of it. A host that forgets a call, or an exception that it did not
  think of, so makes a history dirty and never clean.
- The state of the save is the one at the end of the reading. A record that comes while the document is read can be in
  the file or not, so the save has no point then. The same holds for a capture that was put back meanwhile, because the
  file can hold a half of it. What comes later is an ordinary change after it.
- A `Clear` leaves the point where it was, for a host that closes a document. It loses the point where
  `MarkSaved` would: from the first entry of a run to its end, while a capture is open, while an entry is
  extended and while a save is on its way. An open group is none of these, because its changes are whole.
- A history is dirty while a save is on its way, and one save at a time is on its way, because two writes can reach the
  file in any order.

In the code, `UndoTimeline` says what each event means, `UndoLedger` puts steps on the lists and takes them off, and
`UndoActivity` knows the open changes, the runs and the pins.

## 7. The public surface

- **`UndoHistory`** keeps `Record`, `UndoAsync`, `RedoAsync`, `CanUndo` and `CanRedo`. `NextUndo`, `NextRedo`,
  `UndoSteps` and `RedoSteps` give `UndoStep` objects, which hold the description, the authors and the places. They
  stand for the parallel lists of descriptions and authors.
- **`UndoStep` is one object in each history of the step,** and stays the same as long as the step lives. A host can
  keep it, show it as selected and hand it over later. A step that has left the list is answered with `NothingToApply`.
- **`UndoAuthorHistory`** has the undo, the redo, their questions, the next steps and the two lists for one author. A
  menu that shows "my steps" reads it in place of the history. It is a view that holds nothing and has no event of its
  own, because any change of the history can come in the way of a step here. `ForAuthor(null)` is the author that has no
  name.
- **`TryBeginSave` gives an `UndoSaveHandle`,** which the host completes once the file is written. `MarkSaved` and
  `MarkUnsaved` stay for a history that follows a document store, which saves and tells the result.
- **An author is optional in every call that takes one,** and `null` is the author that has no name. A blank name is a
  mistake of the caller, so a call throws for it. A record is never refused, so there it counts as none.
- **A message names a history by `UndoHistory.DisplayName`,** which the host sets. An undo and a redo name
  only another history than that of the call. A revert is called in none, so it always names the history.
  Without a `DisplayName` the message says "in another history", and for the revert of a group over several
  histories "in one of its histories". The key is often an object that says nothing to a person. The document
  history uses the name of the file.
- **`CanUndo` says that a step exists and that no block holds it.** Whether something else lies in its way can
  change from one moment to the next, so `UndoStep.FindBlockingStep` answers it, and a menu can stay enabled
  and explain the refusal. A block lasts as long as a window is open, so a menu that stayed enabled would
  offer all that time what is refused.
- **`StepChanged`** reports each step that was recorded, extended, undone, redone, joined or dropped, who asked for it
  when the call names an author, and why a step was dropped. A journal, a list of activity and a program that shares the
  document all follow it. A merge extends a step and records none, so a drag is one line of a journal.
  `UndoTracker.RunCompleted` stays beside it, because it reports a call and its answer, also when no step moved.
- **`UndoResult.Step`** is the step that the call concerned, and `UndoResult.BlockingStep` the one to run first, or the
  change in progress to wait for. The message says the same without the word "place", which a host with one
  author never meets.
- **`UndoResult.IsPermanent` tells a refusal that never ends** from one that passes: one author asked for a
  step of several, or one history for its part of a change that cannot be cut. An agent that could not tell
  would try the same call again and again.
- **The command set takes an author.** Undo and redo of `UndoCommandSet` act on the whole history or, with
  `UndoCommandOptions.ResolveAuthor`, which names whoever runs the command, on the steps of that author. The titles, the
  availability and the group of a command follow the same function, and it is the only one, so a title never names
  another step than the command undoes.

Two who share a name are one author, and one of them can take back the work of the other, so a host gives each a name of
their own.

## 8. How it is tested

The rules are checked against a replay. A test makes random sessions of several authors who record, undo, redo,
save, group, capture, revert, merge, fail and overflow the depth, over places that nest, overlap or name everything.
After each call, the document must equal the one that results from making only the done steps, in order, from the
start.

A document can be right while an undo is refused without need, so a second test plays sessions beside the rules of
this page. A model keeps every change with the time at which it was made. From all of them it works out what the lists
show and in which order, what a refusal may name, who gets a place and when, where a list says that it ends, and
whether anything is unsaved. The history must say the same after each call. The sessions have two authors and few
places, so the calls meet each other all the time. The model leaves out merges, amends, bytes, changes outside the
history and calls during a run. Who changes a rule changes the model with it.

A third test plays sessions of one author without places beside a model of two plain lists. The model runs only the
newest step, empties the redo list at each record, and drops the steps that no call can reach once a spanning step has
left. The history must answer as the model does.

The normal run takes some thousand sessions from fixed seeds. `NICKELONY_UNDO_SESSIONS` sets another number, and a
session that fails is shortened to the calls that matter before the test prints it.

More tests play every session of a few calls: two authors at nested places, changes in progress, groups inside
groups, a save on its way, two histories, and calls that other flows make at each moment of a run. The rules
answer for each of these sessions that they know. The sessions also check that nobody gets a place that a
group or a capture still holds. The normal run takes all sessions of four calls, and
`NICKELONY_UNDO_SESSION_LENGTH` sets another length.

A table covers what a session reaches too seldom: the ways in which a place goes from one holder to the next
while a host waits for it with `Changed`. Another test ends the wait of an undo beside a host that guards the
queue of its UI thread with a lock, because a post under the lock of the package would stop both.

The sessions play in one thread. A stress test runs several threads on several histories, with nested runs, spanning
steps, saves, barriers and clears, whose authors wait for places and start each other's work. It checks that no call
hangs, that every entry is disposed once, that the events and the lists agree, and that everything can be undone and
redone in the end. `NICKELONY_UNDO_STRESS_MINUTES` lets it run for longer than its fixed seeds.

## 9. Editing one document from several computers

This page is the part of shared editing that decides whose change an undo takes back. It leaves out how a change
reaches another computer, and keeps three doors open for it:

- An author, the places and a description are text, so a message can carry them.
- An undo is reported as a change like any other, so the program can send its result on.
- A conflict is refused with a reason, and never merged silently, so every computer can reach the same answer.

A program that shares a document adds the rest: one computer that puts the changes in order, a form of each change
that can be sent, a way to join and to catch up, and what the others see of each person. An entry cannot be sent,
because it holds code and objects of its own process. What can be sent is the new state of its places.

## 10. Rejected alternatives

- **A history for each author.** Two lists do not say which of two changes of one place came first, and that is
  the one thing an undo must know.
- **A history for each place, such as a room.** It exists already as a history for each context, and it answers
  "undo here" and not "undo mine". A person expects undo to follow time.
- **Undo without a conflict check.** It restores an old state over the newer change of another author.
- **Transforming the older step over the newer one,** as text editors for several people do. It needs a rule for
  each pair of kinds of change. Text has two kinds, and a level editor has hundreds.
- **Undoing the steps in the way as well.** It takes back work that the author did not make.
- **An undo that runs only while the newest step belongs to the author.** It needs no places, and it refuses as soon
  as another author records anything anywhere.
- **A list of records that wait for the end of a run.** Two orders then exist, the one of the calls and the one in which
  the lists hear of them, and a rule that asks only one of them is wrong. A step in use that is pinned needs one order.
- **A mode for several authors.** Two sets of rules would have to agree, and a host with one author is already the
  simple case of the one set.
- **Places that are read as well as changed.** The case is a paint that uses a texture: the texture has to
  stay while a done step uses it, and two paints with it must not wait for each other. The tree of the places
  says both already. Each user names a place of its own below the thing, such as
  `textures/grass/used-by/room3`, and whoever changes or removes the thing names `textures/grass`, which
  covers them all. A second kind of place would be a second promise from every entry for the same answer.
- **Refusing steps that lie over each other for good.** Nobody could undo below them, and dropping them would take
  every older step along that they lie over.
- **Separate undo inside one text file.** The offsets of an edit move with every edit before it, so a text edit
  changes its whole document. Two authors of one file undo in the order of time.
