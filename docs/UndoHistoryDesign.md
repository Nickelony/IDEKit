# Undo history - design rationale

A host that edits more than one kind of thing keeps more than one undo model, and no model serves the others.
This note decides one history for all of them: entries that undo and redo, groups that make several changes
one step, scopes that keep a history per context, entries that span scopes, a saved point, a barrier for what
cannot be reverted, adapters that mirror the stack of each editor engine, and a bridge to the command runner.
It covers why, the model, the editor adapters, the bridge, the undo of a deletion in an object graph, where
each existing model goes, the order of the work and the rejected alternatives.

## 1. Why one history

The undo models of today each do something the others cannot, and the first three are public:

| Model | It does | It cannot |
| --- | --- | --- |
| `UndoHistory` of the tree list | Records async entries newest first, keeps a maximum depth, serializes runs, and empties both lists at a barrier. | Group entries, merge them, keep a history per context or mark a saved point. |
| `WorkspaceEditHistory` | Takes back a workspace edit across every file it changed as one step, and refuses once a file changed. | Redo a step, run an async entry, or order a step against the typing that followed it. |
| `CommandRunnerOptions.UndoScopeFactory` | Lets a command open one undo scope of the host. | Record anything: the host writes the scope. |
| The `UndoStack` of an editor engine | Groups the changes of one update, joins a later update to the last group and marks the original file. | Describe a step, undo asynchronously or span documents. |
| `UndoManager` of Tomb Editor | Groups entries, asks each entry whether it is still valid, and builds the redo entry while the undo runs. | Undo asynchronously, keep a history per context, mark a saved point or serve a second thread. |

Tomb Editor keeps one `EditorUndoManager` per editor and a `WadToolUndoManager` for the wad tool, each a
subclass of the manager in `TombLib/Utils/Undo.cs`, and drops all of it when a level is replaced. The manager
holds no lock, so every call comes from one thread. The changes it cannot represent are the cascades.
`DeleteObjectWithoutUpdate` removes the triggers that target a deleted object, and the entry that undoes the
delete puts the object back without them.

The history must therefore do four things that no model does: undo an entry that spans contexts, keep the
typing of an editor in the same order as the commands around it, say when the open document is back at the
state on disk, and make a cascade one step. The undo service of Visual Studio Code draws the same line: an
element belongs to one resource or to a workspace of several, and a workspace element that later changes
cover is not undone silently.

The terms of this note are fixed here:

- **An entry** is one finished change that can be undone and done again.
- **A group** is the entries that one user action recorded, undone and redone as one entry.
- **A scope** is the history of one context, such as a document, a tree or a level: an undo list and a redo
  list.
- **A spanning entry** is one entry that sits on the lists of several scopes.
- **A barrier** ends the history that came before it, because the change after it cannot be reverted.
- **The saved point** is the state that the file on disk holds.
- **The tracker** owns the scopes and opens the groups.

## 2. The model

### 2.1 The entry

An entry carries what a menu item and a refusal need, and what a group needs to run it in either direction:

- **A description** names the change for a menu item, such as "Rename symbol", which the host shows as
  "Undo Rename symbol".
- **Undo and redo are asynchronous** and return a `ValueTask`, so an entry that runs a file operation awaits
  it and an entry that changes memory completes at once. A synchronous entry is made with a factory that takes
  two delegates, and its run never leaves the calling thread.
- **A check per direction** answers `Ready`, `Blocked` or `Obsolete`, the last two with a reason. `Blocked`
  says the entry cannot run now and may later, as a file that another program holds open does: the history
  keeps it. `Obsolete` says it cannot run again, as an item that the trash lost does: the history drops it.
  The tree list drops a refused entry and the workspace history keeps one, so the entry decides.
- **A merge** lets the newest entry absorb the one recorded next, so a slider drag or a run of typing is one
  step (section 2.4).
- **Disposal.** An entry that implements `IDisposable` is disposed when it leaves the history without a
  further run: it is evicted, a barrier clears it, a record clears the redo list that held it, or its scope
  closes. An entry that holds a detached object releases it there (section 5).

An entry is reusable: the same object undoes, redoes and undoes again. Tomb Editor builds a twin entry for the
opposite direction at the moment of the undo, which costs an allocation and splits one change over two types.
Section 2.3 shows why the twin is not needed.

### 2.2 Groups

A group collects the entries of one user action, so a rename that changes four files and renames one is one
step:

- **A group is ambient.** `BeginGroup(description)` opens it for the async flow of the caller, and every entry
  recorded in that flow joins it. A nested `BeginGroup` joins the open group, so a command that calls another
  command makes one step, and only the outermost call names it.
- **A group commits when it is disposed**, whatever happened inside, because the changes that were made are
  made. The command runner disposes the scope it opened once the handler ended, so a handler that failed or
  was canceled still leaves the step that undoes what it changed.
- **A group with no entry adds nothing**, and a group with one entry is that entry under the name of the
  group.
- **A closed group collects nothing.** A recorder that arrives after the group was disposed records an entry
  of its own.
- **Children undo in reverse order and redo in recorded order**, so a child that needs what an earlier child
  made finds it.
- **A group that touches several scopes is a spanning entry** (section 2.5), and a group in one scope is an
  entry of that scope.
- **A run that the ambient value does not reach joins by handle.** The ambient value flows through `await`,
  and a handler that a UI dispatcher runs after a post does not carry it reliably. A recorder on such a
  thread, such as the adapter of a document view that applies a replacement, takes the group from the code
  that started the work and joins with it: `scope.Record(entry, group)`.

### 2.3 Capture and the swap entry

Most changes of an editor have one shape: the state before, the change, the state after. Tomb Editor writes a
class for each, such as `TransformObjectUndoInstance`, that captures the state in its constructor, restores it
in `UndoAction`, and builds a twin that captures the state again in `RedoInstance`. A capture makes that
structural:

```csharp
using UndoCaptureHandle<RoomGeometry> capture = scope.BeginCapture(
    description: "Raise sectors",
    capture: () => room.CaptureGeometry(),
    apply: state => room.ApplyGeometry(state));

room.Raise(selection, 1);

capture.Commit();
```

- **The capture takes the state before the change** when it begins, and `Commit` records one entry. A capture
  disposed without `Commit` records nothing, so a change that failed leaves no entry.
- **The entry swaps.** An undo captures the state now, applies the held state and holds the captured one, and
  a redo does the same, so one entry serves both directions and the redo state is whatever the state was when
  the undo ran.
- **An unchanged state records nothing.** `Commit` compares the captured state with the state now through an
  optional comparer, so a drag that ends where it started leaves no entry.
- **The state is a copy that the entry owns.** A capture of a large state costs its size per step, so a change
  that touches a part captures that part, as `ChangeObjectPropertyUndoInstance` of Tomb Editor captures one
  object.

An add or a remove is no swap: removing an object and adding it again are different operations, so that entry
holds two delegates. Section 5 shows how a removal records the links that it cut.

### 2.4 Merge

`TryMerge(newer)` runs on the newest entry with the entry that was recorded after it, and returns `true` when
the newest absorbed it, in which case nothing is pushed:

- **Only a plain entry merges.** A group is never merged into or from, because its children are one decision.
- **Nothing merges across an undo, a redo, a barrier or the saved point.** An undo or a redo ends the run, and
  a merge into the entry that the file holds would make the saved state unreachable, so a save seals the
  newest entry.
- **A swap entry merges by key.** A capture takes an optional merge key, and entries with equal keys merge by
  keeping the older held state and discarding the newer one. A drag that records a capture for each move is
  one step, because the state to return to is the state before the drag.
- **Merge runs under the lock of the tracker**, so it reads its two arguments and calls nothing else.

The adapter of an editor engine does not merge, because the engine defines its own steps (section 3).

### 2.5 Scopes and spanning entries

A host creates a scope per context and keys it by something it already has, such as a `DocumentUri`, a tree or
a level. The scope holds the two lists, the saved point and its options, and it raises `Changed` when they
change. A rename in the explorer, the typing in `a.lua`, the typing in `b.lua` and a rename across both files
fall in different scopes, and the last one is a spanning entry:

```text
scope a.lua       scope b.lua       scope explorer
  Typing            Typing            Move "notes"
  Rename symbol     Rename symbol
```

The two `Rename symbol` rows are one entry. The rules follow from that:

- **A spanning entry runs only when it is the newest entry of every scope it spans.** Otherwise the call is
  `Refused`, and the result names the scope and the description of the entry that sits above it
  (`BlockingScope` and `BlockingDescription`), such as "Undo Typing in b.lua first". The history never undoes
  the blocking entries on its own, because the user asked for one step. A host may offer to undo them and to
  try again.
- **Redo mirrors undo.** A spanning entry redoes only when it is the newest redo entry of every scope.
- **A record clears the redo list of its scope**, and a spanning entry that leaves one redo list leaves all of
  them, because it cannot be done again as a whole.
- **A spanning entry that leaves one undo list leaves all of them.** An eviction by depth, a barrier and the
  closing of a scope each do it, because an entry that part of its scopes dropped cannot undo as a whole.
- **The host decides which scope the focus selects.** The tracker holds an `ActiveScope` that the host sets
  from the focus, and it raises `ActiveScopeChanged`. The commands of the bridge act on it (section 4).

A scope with a dispatcher runs its entries on that thread. The views of a document may live on their own
dispatcher, and an engine document is thread-affine, so the history hops to the dispatcher of the scope before
it calls an entry.

### 2.6 The saved point

`MarkSaved()` records the current revision as the one the file holds, and `HasUnsavedChanges` tells whether
the scope is anywhere else. Each recorded entry gets a revision from a counter, and the current revision is
that of the newest entry on the undo list, or zero for a scope with no entry. An undo and a redo move the
current revision with the entry, so an undo back to the saved entry reports no unsaved changes.

- **A new scope starts at its saved point**, because the host opens a document in the state it read. A host
  whose document has no file yet calls `MarkUnsaved()`.
- **A barrier or an eviction of the saved entry loses the point.** The state on disk is then unreachable, so
  `HasUnsavedChanges` stays `true` until the next `MarkSaved`.
- **A document scope follows the store.** `IsDirty` of the document store compares content and stays the
  authority for a document, because typed text that equals the saved text is clean whichever steps led there.
  The saved point serves a scope that has no content to compare, such as a level or a tree.

### 2.7 Failures, refusals and the barrier

A call returns an `UndoResult`: an `UndoOutcome`, the description of the entry, and a message.

| Outcome | Meaning | The history afterward |
| --- | --- | --- |
| `Applied` | The entry ran in the asked direction. | The entry moved to the opposite list. |
| `NothingToApply` | No entry waited. | Unchanged. |
| `Refused` | The check said `Blocked` or `Obsolete`, or a spanning entry has an entry above it. | `Blocked` and a covered spanning entry stay. `Obsolete` is dropped. |
| `Failed` | The entry threw, or a child of a group threw after earlier children ran. | The entry is dropped and the scope gets a barrier. |
| `Canceled` | The token was canceled before the entry changed anything. | Unchanged. |

- **A failure sets a barrier.** The entry may have changed part of the state, and the older entries were made
  for the state before, so the scope empties both lists and loses the saved point. A spanning entry that fails
  sets the barrier in every scope it spans. The result carries the message and the exception, and the bridge
  makes the command fail so that a host hears it through the channels it already watches.
- **A cancellation is honored before the first change.** After a child of a group applied, a token that
  cancels the next child leaves the group half applied, which is a failure. An entry that observes the token
  throws `OperationCanceledException` only when it changed nothing.
- **`RecordBarrier()` is for an operation that cannot be reverted**, such as a permanent delete, and empties
  both lists. Older entries would otherwise act on a state that is gone.
- **Older entries check themselves.** A dropped entry does not drop the ones below it: each carries its own
  check, as the `Valid` function of a Tomb Editor entry does.
- **One run at a time.** An undo or a redo that starts while another runs waits for it, and the runs of every
  scope queue, because a spanning entry would otherwise need several locks in an order that nothing fixes.

### 2.8 Depth

Each scope keeps at most `MaxDepth` entries and drops the oldest first. A group counts
as one. The unit is the entry and not the byte, because the entry is the step the user counts, and a host that
holds large states in entries lowers the depth of that scope. An evicted entry is disposed, and a spanning
entry leaves every scope (section 2.5).

### 2.9 Threads

- **Recording and reading are thread-safe.** A file operation finishes on a pool thread and records there, and
  a scope reads from the UI thread.
- **Runs continue on the caller's context.** The history awaits with `ConfigureAwait(true)`, so an entry that
  touches an editor resumes where it started. A scope with a dispatcher hops there first (section 2.5).
- **A record that arrives during a run ends the redo list.** The entry that the run was moving is then dropped
  instead of moved to the redo list, because it would sit above a state that came after it.
- **Entries recorded by the run itself are ignored.** The run marks its flow, and a recorder that sees the
  mark records nothing, so the playback of an adapter is no new step.
- **`Changed` is raised on the thread that changed the lists, outside the lock.** A handler that touches the
  UI marshals.

## 3. The editor adapters

An editor document keeps its own undo stack, and the history leaves it where it is: the engine records
typing, coalesces joined groups, and restores the caret and the selection. An adapter per engine mirrors the
stack into the scope of its document, so the typing, a replacement from the store and a command sit in one
order, and a rename across files can refuse while the user has typed after it.

### 3.1 What the adapter relies on

AvalonEdit 6.3 shows the following in a probe, and AvaloniaEdit is a port that exposes the same members; the
adapter tests run on both engines, so a difference fails there:

- **A top-level undo group is one outermost document update**, from `UpdateStarted` to `UpdateFinished`, and
  a call of `StartContinuedUndoGroup` before an update joins it to the previous group.
- **`UndoStack.AcceptChanges` is `false` while the engine plays a group back**, in `UpdateStarted` and in each
  `Changed` of the playback, and `true` again in `UpdateFinished`.
- **`TextDocument.Version` advances for every change, playback included**, and `CompareAge` orders the
  versions of one document, so the version names a state.
- **`PropertyChanged` of the stack reports `CanUndo`, `CanRedo` and `IsOriginalFile`**, and `SizeLimit` caps
  the top-level groups.

### 3.2 The mirror

- **One entry per top-level group.** At `UpdateFinished` of an update that changed the text outside a
  playback, the adapter records one entry whose description is the descriptor of the group, or "Edit" when it
  has none. A call site of the repository that continues a group goes through the adapter, so the
  continuation extends the newest entry instead of recording a second one.
- **The entry runs the engine.** Its undo calls `UndoStack.Undo()` once with the adapter marked as the player,
  and its redo calls `Redo()`. The engine restores the caret and the selection, and the view publishes the
  changed text to the store as it does for any change of the editor.
- **The entry holds the version it expects.** It holds the `Version` that the document had after the group,
  and after each run it holds the version the document has now, for the opposite direction. Before a run it
  checks that the document is at that version, and answers `Obsolete` when it is anywhere else. A step that
  the engine took without the adapter, or a continuation that the adapter missed, therefore drops an entry
  instead of undoing another one.
- **The engine's own gesture routes to the scope.** The adapter replaces the undo and redo bindings of the
  editor with calls to the scope, so a key and a menu that use the application command reach the history. A
  playback that the adapter did not start is a divergence: the mirror empties with a barrier, because the
  order that it keeps is gone.
- **A clear of the engine stack clears the mirror.** The diff and merge editors call `ClearAll` when they load
  a text, and `CanUndo` going `false` with no playback tells the adapter.
- **The engine's size limit follows the scope's depth.** An entry that the history evicts leaves its group in
  the engine until the engine's own limit drops it, which costs memory and changes no behavior.

### 3.3 A change that the store makes

A replacement from the store, such as a reload or an outside write, enters the engine as an ordinary batch
and the adapter mirrors it like typing. A workspace edit goes the same way: the applier opens a group, each
view that it changes records its mirror entry in that group, and the files that no view shows record an entry
of the applier that restores their text through the store. The group is one step across all of them.

### 3.4 Where the code lives

The adapter is one file under `shared/Editor/` that both bindings compile, with one `#if AVALONIA` block for
the engine namespaces, so `Nickelony.CodeKit.Editor.Wpf` and `Nickelony.CodeKit.Editor.Avalonia` reference
`Nickelony.Toolkit.UndoHistory`. The scope of a document is created by an engine-free type of
`Nickelony.CodeKit.Documents.Views`, which names the scope by the document identity, renames it with the
document, calls `MarkSaved` on a new persisted version, and closes it when the store releases the document.

## 4. The command bridge

`Nickelony.Toolkit.UndoHistory.Commands` references the history and `Nickelony.Toolkit.Commands`, and the
history references no command package, so an application without the command runner uses it as the tree list
does:

- **It registers `edit.undo` and `edit.redo`** over the active scope. Their availability reads `CanUndo` and
  `CanRedo`, and the reason is "Nothing to undo". The titles come from `WithContextTitle`, such as
  "Undo Rename symbol", and the bridge calls `NotifyStateChanged` when the scope or the active scope changes.
- **It supplies the undo scope of a run.** The bridge writes the `UndoScopeFactory` that a host wrote by hand:
  it opens a group named by the title of the command, and opts the two undo commands out so they record
  nothing. A `Query` command opens no scope, as the runner already decides.
- **A command that returns its inverse records it.** The helper `UndoableCommand.Create` takes a handler that
  returns its answer with an entry, unwraps the answer for the caller, and records the entry in the group of
  the run, so an agent that runs the command sees only the typed answer.
- **The commands answer in data.** `Applied`, `Refused` and `NothingToApply` come back as the answer of the
  command, and `Failed` throws, so the run ends as `Failed` and `Ran` reports it.

`UndoScopeFactory` stays on `CommandRunnerOptions` as the seam: `Nickelony.Toolkit.Commands` takes no
reference to the history, and what the host wrote by hand is what the bridge replaces.

## 5. Undoing a deletion in an object graph

A deletion in a graph does two things: it removes the object, and it cuts every link that pointed at it.
`DeleteObjectWithoutUpdate` of Tomb Editor does both, and its entry restores only the first, so the undo of a
delete leaves the triggers that targeted the object behind.

- **The deleted object stays alive and detached.** The entry holds the object. The deletion removes it from
  the collection that owned it and leaves its own fields alone, so the entry can put it back with the
  identity it had, and a reference elsewhere stays valid.
- **Every cut link is an entry of the deletion's group.** The code that cuts a link records it at that
  moment: the owner, the link and its index in the owner's collection. The group then holds the removal of
  the object and one entry for each trigger, portal or parent link that went with it.
- **The undo restores in reverse order.** The links return after the object, each at its index, and the redo
  cuts them again in the order they were cut, so a cascade is exact in both directions.
- **A cut link that is derived is recorded where it is cut.** A deletion that computes the links first and
  cuts them later records the entries from the list it computed, so no link is missed by a second query that
  finds fewer of them.
- **An entry reports `Obsolete` when its owner is gone.** A link whose owner left the graph cannot return, and
  the check says so, which drops that entry.
- **Disposal waits for the entry.** The code that releases what the object holds, such as a buffer on the GPU,
  runs when the entry is disposed, which is when the history lets go of the group, and not when the delete
  runs.

The same rule holds for any change that cascades: a rename that updates references, a move that retargets
portals, and a delete that detaches children each record what they touched as entries of their group.

## 6. Where each public model goes

| Model | After the change |
| --- | --- |
| `UndoHistory`, `IUndoEntry`, `UndoOutcome` and `UndoResult` of `Nickelony.Toolkit.TreeList` | `UndoHistory` becomes `UndoScope` of the new package, and the entry, the outcome and the result move there with the shape of section 2. `TreeList` drops "undo" from its description. |
| `FileOperationService.History` and its `history` argument | Replaced by a scope argument and a `Scope` property. A service built without one records into a private tracker. |
| `FileOperationUndoEntry` | Implements the entry contract, and reports `Obsolete` where it dropped before. A permanent delete records a barrier. |
| `WorkspaceEditHistory`, `WorkspaceEditHistoryOptions`, `WorkspaceEditUndoResult` and its outcome | Deleted. The applier opens a group and records the changes it made, and the undo and the redo are the entries of the group. |
| The refusal check of the undo runner | Becomes the check of the store entries: a file that another program changed is `Blocked`. A file that the edit deleted or overwrote records a barrier, because no entry can bring it back. |
| `CommandRunnerOptions.UndoScopeFactory` | Stays as the seam of `Nickelony.Toolkit.Commands`, and the bridge supplies it. |
| The `UndoStack` of an engine | Stays the executor of text undo, mirrored by the adapter of section 3. |

The history is a leaf. It references `Nickelony.Toolkit.AsyncCoordination` for the dispatcher of a scope and
nothing else, so `TreeList.Files`, `Documents.Views` and the two editor bindings reference it, and the bridge
references it and the command runner.

Two names follow the vocabulary of the conventions. A type never takes the name of its namespace, so the root
type is `UndoTracker` and not `UndoHistory`, which would hide itself inside `Nickelony.Toolkit.UndoHistory`.
A word that the vocabulary table lacks, such as `Scope` or `Group`, gets its row in the change that adds the
type, and `Capture` is retired as the last word of a type name, so the handle of a capture is
`UndoCaptureHandle`.

### 6.1 The API

The sketch shows the shape and not the final signatures:

```csharp
public sealed class UndoTracker
{
    public UndoScope CreateScope(object key, UndoScopeOptions? options = null);
    public bool TryGetScope(object key, [NotNullWhen(true)] out UndoScope? scope);

    public UndoScope? ActiveScope { get; set; }
    public event EventHandler? ActiveScopeChanged;

    public UndoGroup BeginGroup(string description);
}

public sealed class UndoScope : IDisposable
{
    public object Key { get; }
    public string? NextUndoDescription { get; }
    public string? NextRedoDescription { get; }
    public bool CanUndo { get; }
    public bool CanRedo { get; }
    public bool HasUnsavedChanges { get; }
    public event EventHandler? Changed;

    public void Record(IUndoEntry entry, UndoGroup? group = null);
    public UndoCaptureHandle<TState> BeginCapture<TState>(string description, Func<TState> capture, Action<TState> apply);

    public void RecordBarrier();
    public void MarkSaved();
    public void MarkUnsaved();

    public ValueTask<UndoResult> UndoAsync(CancellationToken cancellationToken = default);
    public ValueTask<UndoResult> RedoAsync(CancellationToken cancellationToken = default);
}

public interface IUndoEntry
{
    string Description { get; }
    UndoReadiness CheckUndo() => UndoReadiness.Ready;
    UndoReadiness CheckRedo() => UndoReadiness.Ready;
    ValueTask UndoAsync(CancellationToken cancellationToken);
    ValueTask RedoAsync(CancellationToken cancellationToken);
    bool TryMerge(IUndoEntry newer) => false;
}

public sealed record UndoScopeOptions
{
    public int MaxDepth { get; init; }
    public IUiDispatcher? Dispatcher { get; init; }
    public static UndoScopeOptions Default { get; } = new();
}

public enum UndoOutcome { Unknown = 0, Applied = 1, NothingToApply = 2, Refused = 3, Failed = 4, Canceled = 5 }

public sealed record UndoResult(UndoOutcome Outcome, string? Description, string? Message)
{
    public UndoScope? BlockingScope { get; init; }
    public string? BlockingDescription { get; init; }
    public Exception? Exception { get; init; }
}
```

A spanning entry is recorded by a group that touches several scopes, or directly with
`UndoTracker.RecordSpanning(entry, scopes)`.

## 7. Build order

The change lands in commits that each build and pass, in this order:

1. **The history package** with its entry, group, capture, scope, tracker, saved point and barrier, its tests,
   its README, its `PublicAPI` baseline, and every guard row that a new package needs: the layout, the
   reference table, the dependency diagram, the catalog, the import map and the vocabulary rows.
2. **The tree list** onto the scope, with `FileOperationUndoEntry` on the entry contract, the old models
   deleted, and the explorer of both samples undoing through the scope.
3. **The command bridge**, with the titles and the availability of the two commands in both samples.
4. **The editor adapters** for both engines, with the document scope of `Documents.Views`.
5. **The workspace edits** on groups, `WorkspaceEditHistory` deleted, and a rename across files that undoes
   and redoes as one step in both sample heads.
6. **The guides**, which absorb this note into a guide of the package and link it.

## 8. What the tests pin

- **Groups:** nesting, the order of a run, a group that spans scopes, and a flow that the ambient value does
  not reach.
- **Merge:** a run of typing, a drag by key, and no merge across the saved point or an undo.
- **Scopes:** a spanning entry that refuses behind a newer entry, redoes only at the top, and leaves every
  scope at an eviction.
- **Barrier and failure:** a failed child, a canceled child, and the loss of the saved point.
- **The saved point:** the return to it by undo and by redo, and the loss at an eviction.
- **Concurrent entries:** two runs that queue, a record during a run, and an entry that awaits on a pool
  thread.
- **The adapters:** typing, a continued group, a playback that the adapter did not start, a clear of the
  engine stack, and a document that was changed outside the mirror.
- **The bridge:** the titles and the availability of the two commands, and the group that a run opens.

## 9. Rejected alternatives

- **A snapshot of the whole state per step.** It records and restores without a class per change, but it costs
  the size of the state for each step, and an undo of an old snapshot overwrites changes that a later entry
  made to other parts. A capture of the part that changed keeps the idea at the size of the change.
- **Inverse-only commands.** A command that returns its inverse is the cheapest to write, and it has no redo,
  no check against the state at undo time, and no merge. The bridge keeps it as a way to record an entry, and
  the entry stays two-directional.
- **One undo stack per document and no spanning entry.** It is the engine's model, and a rename across files
  is then as many steps as files, with nothing that orders them against the typing around them.
- **One linear stack for the application.** An undo in one editor would take back a change made in another
  that the user has not looked at, and a focus change would change what an undo does.
- **Replace the stack of the engine.** The history would record each change as an offset and two texts and
  play them back. It loses the caret and selection restoration of the engine, the groups that the editing
  code of the repository builds with `StartContinuedUndoGroup`, and every feature that relies on the stack of
  the engine staying its own, and the mirror gives the same order at the cost of one adapter per engine.
- **A thread-static ambient group.** It would lose the group at each `await` that resumes on another thread,
  and the command runner awaits its handler.
- **The history undoes the blockers.** An undo of a spanning entry that is covered would undo the covering
  entries to reach it. The user asked for one step, and the host can offer the rest.
- **A twin entry built at undo time.** It is the way of Tomb Editor, and the swap entry reaches the same redo
  state with one object and no factory.
- **Keep the three models and add an interface.** A published model replaced after publication breaks a
  compiled host, so the models move onto the history before the first release.
