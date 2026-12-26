# Undo history - integration design

This page owns the bridge to the command runner, the undo of a deletion in an object graph, the files and
workspace edits, the API sketch and the rejected alternatives. The [undo history design](UndoHistoryDesign.md)
owns the model that all of them use.

## 4. The command bridge

`UndoCommandSet` of `Nickelony.Toolkit.Undo.Commands` references `Nickelony.Toolkit.Undo` and
`Nickelony.Toolkit.Commands`. The undo package references no command package, so an application without the
command runner can use the undo package alone:

- **It creates `edit.undo` and `edit.redo`** over the active history, and binds no key. An editor routes its
  own gesture through the recorder ([section 3.3 of the editor
  adapters](UndoHistoryAdaptersDesign.md#33-routing-the-engines-own-gesture)), and a tree list keeps its own
  key handler.
- **Their availability reads `CanUndo` and `CanRedo`.** The reason is "Nothing to undo." or "Nothing to
  redo.", or names the block of the host that holds the step, and the titles come from `WithContextTitle`,
  such as "Undo Rename symbol". The availability is for the surfaces alone. A run starts whatever it says
  (`WithAnswerWhenUnavailable`), because `PrepareAsync` can bring the step to undo, and an agent that runs the
  command reads `NothingToApply` in place of a refusal of the runner.
- **It forwards changes in a coalesced form.** A history raises `Changed` for every keystroke, and
  `RaiseCommandStateChanged` of the runner would then run for every key. The set posts one notification per turn of
  the dispatcher of its options, and that notification raises the state change for both commands. Coalescing
  is safe because the titles and the availability are read again from the history when the notification runs.
  Without a dispatcher in the options, the set raises the notification at once.
- **It supplies the undo group of a run.** `CommandRunnerOptions.BeginUndoGroup` is the seam, and
  `UndoCommandSet.BeginGroup` is the function that a host would otherwise write. It opens a group named by
  the title of the command, without a trailing ellipsis, and it opts the two undo commands out so they record
  nothing.
- **A `Query` command opens no group, and a run that is `Unavailable` opens none either**, as the runner
  already decides.
- **A command that returns its inverse records it.** `UndoableCommandFactory.Create` takes a handler that
  returns an `UndoableAnswer` with the entry, unwraps the answer for the caller, and records the entry in the
  group of the run, so an agent that runs the command sees only the typed answer.
- **It can follow one author.** `UndoCommandOptions.ResolveAuthor` names whoever runs a command, and the undo, the
  redo, their titles and the group of a run then belong to that author.
- **The commands answer in data.** `Applied`, `Refused` and `NothingToApply` come back as the
  `UndoCommandResult` of the command. It names what blocks a refused step, with its authors and places, and
  says whether that is still in progress, so an agent knows whether to wait, and whether the refusal is
  permanent. `Canceled` ends the run as `Canceled`, and `Failed` throws, so the run ends as `Failed` and
  `CommandRunCompleted` reports it.
- **A host can prepare the run, and the set chooses the step.** `UndoCommandOptions.PrepareAsync` runs before
  an undo or a redo, such as `DocumentHistoryTracker.PublishAsync`, which has the views of a document publish
  the typing they hold back. A function that replaced the whole run could undo another step than the title of
  the command names. The history knows nothing of what is held back, so `HasPendingChanges` lets the
  availability count it. The undo then has no name in its title and the redo is not offered, because the
  typing becomes the newest step before the set chooses. The history raises no event for it either, so the
  host calls `RaiseCommandStateChanged` when the answer changes.
- **The set makes the escapes of a refusal, and the host decides whether to offer them.** A step that its own
  check refuses each time leaves the undo key stuck, and no answer can tell that it will. So the condition is
  the refusal and not its reason: `RefusalCommands` cut or discard the next step to undo once its undo was
  refused. They are a list of their own, because a discard gives up steps for good. A host that wants a dialog
  calls `UndoHereOnlyAsync` and `Discard` from commands of its own.
- **The set remembers the refusal, and the history does not.** Only these commands need it, and
  `UndoTracker.RunCompleted` tells of each one. It keeps the last refused step until another one is the next,
  because a discard without a question must not meet a step that nobody has asked for since. So another
  history of the step offers nothing before an undo is refused there too, and neither does a refusal that names
  no step, as the one of a step that is newer than the call.

`Nickelony.Toolkit.Commands` keeps the seam and takes no reference to the undo package. The seam opens a
group, so it is named for the undo group, because a history is the list of one context and no word of the
command runner means that.

## 5. Undoing a deletion in an object graph

A deletion in a graph does two things: it removes the object, and it cuts every link that pointed at it.
`DeleteObjectWithoutUpdate` of Tomb Editor does both, and its entry restores only the first, so the undo of a
delete leaves the triggers that targeted the object behind. A portal is the same case: removing one removes
the opposite portal of the neighboring room.

- **The deleted object stays alive and detached.** The entry holds the object. The deletion removes it from
  the collection that owned it and leaves its own fields alone, so the entry can put it back with the identity
  it had, and a reference elsewhere stays valid.
- **Every cut link is an entry of the deletion's group, recorded before the removal.** The code that cuts a
  link records it at that moment: the owner, the link and its index in the owner's collection.
- **A port orders its cuts differently.** Tomb Editor removes the object and then cuts the triggers. A port
  cuts the links first and removes the object last, so its group holds one entry for each trigger, portal or
  parent link, and then the removal of the object.
- **The undo restores in reverse order, so the object returns before its links.** Each link returns at its
  index, and a trigger returns through `Room.AddObject`, which needs its target in place. The redo cuts the
  links again in the order they were cut, so a cascade is exact in both directions.
- **A cut link that is derived is recorded where it is cut.** A deletion that computes the links first and
  cuts them later records the entries from the list it computed, so no link is missed by a second query that
  finds fewer of them.
- **An entry reports `Obsolete` when its owner is gone.** A link whose owner left the graph cannot return, and
  the check says so, which drops that entry. The object then comes back without that link, and the result of
  the undo names the link. A host that wants both or none lets the entry of the object ask for its links too.
- **Disposal waits for the entry.** The code that releases what the object holds, such as a buffer on the GPU,
  runs when the entry is disposed, which is when the history lets go of the group, and not when the delete
  runs.

The same rule holds for any change that cascades: a rename that updates references, a move that retargets
portals, and a delete that detaches children each record what they touched as entries of their group.

A port of Tomb Editor meets two differences in how a group runs. The base manager runs the children of an
entry in list order for the undo, and it builds the redo entries of all children before it runs any of them.
This package runs the children in reverse, and a swap entry captures the redo state when it runs. A port
therefore records the children of a group in the order the changes were made, and a group whose list order was
chosen to make the undo work is recorded in the reverse of that list.

## 6. Files and workspace edits

### 6.1 File operations

The entry of a file operation maps the outcome of the operation to the rules of [section 2.8 of the undo
history design](UndoHistoryDesign.md#28-running-an-entry): a run that was canceled before a step is a
cancellation, one whose first step was refused or failed is a refusal that changed nothing, and one that
stopped after a step is a failure that sets a barrier.

An operation on several items records a group with one entry for each item. One entry for all of them could only
answer for all of them, so one item that another program deleted would end the undo of the others. As parts of
a group, the others run and the result names the missing one.

The barrier stays for what cannot be reverted: a permanent delete, and a move or a copy that replaces an item.
A tree with a trash deletes into it, and that delete undoes.

The barrier lands in the history of the tree only, described by the label of the operation. It names the paths
that the operation touched, so the steps of other files stay. An entry names its paths too, as the file system
of the tree compares them. A document that the operation deleted or overwrote drops its own entries through
the history tracker when its view closes ([section 3.6 of the editor
adapters](UndoHistoryAdaptersDesign.md#36-the-history-of-a-document-and-the-store)).

### 6.2 Workspace edits

`WorkspaceEditApplier` records what an edit changed in the group that is open for its flow when its options
carry a `DocumentHistoryTracker`, and it opens a group of its own named by `UndoDescription` when none is
open. The records are:

- **A mirror entry for each document that a recording view shows.** Its text change is recorded by the
  recorder of that document ([section 3.5 of the editor
  adapters](UndoHistoryAdaptersDesign.md#35-a-change-that-the-store-makes)), as the replacement refreshes the
  view.
- **One store entry for the file changes that no recording view carries:** the text of files that are not open
  or whose view records nothing, created files, renamed files or folders, and deleted text files.
- **Each change of a text tells whether a recorder took it.** A tab can open or close between two changes of
  an edit, so who shows a document at the end says nothing about who recorded it. The store entry is made at
  the end of the edit. It is made at once for the changes so far when one of their documents has a view or a
  document opens, because typing and saves have to find the change in the history. The later changes make
  another store entry of the same group.
- **The apply takes its documents first.** It holds the places of their histories until it recorded, and it
  refuses an edit when one of them is held. Without that, an edit and an undo could each change a part of the
  same files, and neither would find the text that it expects.
- **The check of that store entry follows each path through later renames,** because the checks of a group run
  before any child does ([section 2.3 of the undo history design](UndoHistoryDesign.md#23-groups)).
- **A path names a file only while the edit runs.** Another file can have the path later, so the store entry keeps the
  history of each document and changes a text under the name that the document has now ([section 3.6 of the editor
  adapters](UndoHistoryAdaptersDesign.md#36-the-history-of-a-document-and-the-store)). A file that the edit created or
  renamed is deleted or moved back only while it has the name that the edit gave it.
- **The check compares each text with the store.** It compares each text with the document as the store holds
  it after the views published. A file whose text changed since is `Blocked`, and a redo checks the files as
  they were before the edit, in the order of the changes.
- **The store entry spans the histories of the files it changes.** It is recorded with `RecordSpanning` while
  the group of the apply is open, so the group sits on each of those histories.
- **Typing after the edit blocks its undo.** Typing in any of those files after the edit lands above the
  group, so the undo of the edit refuses until that typing is undone. The files are one change, so "undo in
  this file only" is refused for any of them, and it still cuts the view of a document out of the step.
- **The content of a deleted text file is kept** under `MaxKeptContentBytes` of the options of the applier,
  which is 1 MB for each file by default. The undo writes the file again through the store.
- **A folder that the edit made is a change of the entry too.** A create and a rename make the missing folders above
  their target. The undo deletes them when they are empty, because a folder that stays can hold a name that an earlier
  change of the edit needs back. It never deletes a folder with something in it and refuses nothing for one.
- **A deleted folder and a deleted file above the cap are barriers.** The group records the barrier when the
  apply makes the change, and it ends the histories of the files that the change deleted. A file that a rename
  replaced is a deleted one, and a file that an overwriting create emptied is a text change, so their content
  comes back.
- **The changes of one step are played one after the other in the check.** Each change knows its file before
  and after it, so the check follows a [`FileForecast`](LocalPathsGuide.md#what-a-step-will-leave) and compares
  only what a change finds on the disk with what the edit left. File operations and text entries tell the same
  forecast what they do, so they can stand in one group with an edit. The undo runs the inverse changes from the
  last to the first with the same code as the redo.
- **The entry closes the documents its run opened.** The check and the run open a file that the store did
  not track so that they can read and replace it. The entry closes the file again when it did not leave it
  dirty or attached to a view, so no result carries a list of opened documents.
- **A cancellation counts before the first change only.** The store entry checks the token once, before it
  changes a file, and runs every change after that with a token that is never canceled, because files that a
  canceled run left half changed match no step. A cancellation that arrives later is ignored, and the run ends
  as `Applied`.

The group of a workspace edit is the unit the user sees: one `Rename symbol` that changes four files and
renames one undoes and redoes as one step, and it refuses while typing sits above it in any file it changed.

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

    public UndoGroup BeginGroup(string description, string? author = null);

    public void RecordSpanning(IUndoEntry entry, IReadOnlyList<UndoHistory> histories);
    public void RecordSpanning(IUndoEntry entry, IReadOnlyList<UndoHistory> histories, UndoGroup group);
}

public sealed class UndoGroup : IDisposable
{
    public string Description { get; }
    public string? Author { get; }
    public bool IsClosed { get; }
    public bool IsNested { get; }
    public ValueTask<UndoResult> RevertAsync(CancellationToken cancellationToken = default);
}

public sealed class UndoHistory
{
    public object Key { get; }
    public string? DisplayName { get; set; }
    public UndoStep? NextUndo { get; }
    public UndoStep? NextRedo { get; }
    public IReadOnlyList<UndoStep> UndoSteps { get; }
    public IReadOnlyList<UndoStep> RedoSteps { get; }
    public int MaxDepth { get; set; }                // starts as the options say
    public bool CanUndo { get; }
    public bool CanRedo { get; }
    public bool IsDirty { get; }
    public string? BarrierDescription { get; }
    public event EventHandler? Changed;
    public event EventHandler<StepChangedEventArgs>? StepChanged;

    public UndoAuthorHistory ForAuthor(string? author);

    public void Record(IUndoEntry entry, UndoGroup? group = null);
    public UndoCaptureHandle<TState> BeginCapture<TState>(UndoCaptureRequest<TState> request);

    // Each answers a group or a capture, or the step that holds one of the places.
    public bool TryBeginGroup(string description, UndoPlaces places, out UndoGroup? group, out UndoStep? holder, string? author = null);
    public bool TryBeginCapture<TState>(UndoCaptureRequest<TState> request, out UndoCaptureHandle<TState>? capture, out UndoStep? holder);

    // Refuses every undo, redo and revert at the places until the disposal.
    public IDisposable BlockUndo(string description, UndoPlaces? places = null);

    public void RecordBarrier(string description);
    public void RecordBarrier(string description, UndoPlaces places);
    public void Clear();
    public void ClearOwnEntries();
    public bool TryBeginSave(string description, out UndoSaveHandle? save, out UndoStep? holder, string? author = null);
    public void MarkSaved();
    public void MarkUnsaved();

    public ValueTask<UndoResult> UndoAsync(CancellationToken cancellationToken = default);
    public ValueTask<UndoResult> UndoAsync(UndoStep step, CancellationToken cancellationToken = default);
    public ValueTask<UndoResult> RedoAsync(CancellationToken cancellationToken = default);
    public ValueTask<UndoResult> RedoAsync(UndoStep step, CancellationToken cancellationToken = default);
    public ValueTask<UndoResult> UndoHereOnlyAsync(UndoStep step, CancellationToken cancellationToken = default);
    public void Discard(UndoStep step, string description);
    public bool TryAmendNewest(IUndoEntry entry, Action extend, UndoGroup? group = null);
}

// Counts as failed unless it is completed.
public sealed class UndoSaveHandle : IDisposable
{
    public void EndReading();
    public void Complete();
}

public sealed class UndoAuthorHistory
{
    public UndoHistory History { get; }
    public string? Author { get; }
    public UndoStep? NextUndo { get; }
    public UndoStep? NextRedo { get; }
    public IReadOnlyList<UndoStep> UndoSteps { get; }
    public IReadOnlyList<UndoStep> RedoSteps { get; }
    public bool CanUndo { get; }
    public bool CanRedo { get; }

    public ValueTask<UndoResult> UndoAsync(CancellationToken cancellationToken = default);
    public ValueTask<UndoResult> RedoAsync(CancellationToken cancellationToken = default);
}

public sealed class UndoStep
{
    public UndoHistory History { get; }
    public string Description { get; }
    public IReadOnlyList<string?> Authors { get; }
    public UndoPlaces Places { get; }
    public bool CanRedo { get; }                     // false when its undo would leave no redo
    public string? PartWithoutUndo { get; }          // the barriers that its group recorded itself
    public bool IsInProgress { get; }
    public UndoStep? FindBlockingStep();
}

public sealed class UndoPlaces
{
    public static UndoPlaces Everything { get; }
    public static UndoPlaces Of(params string[] paths);
    public bool IsEverything { get; }
    public IReadOnlyList<string> Paths { get; }
}

public interface IUndoEntry
{
    string Description { get; }
    string? Author => null;
    UndoPlaces Places => UndoPlaces.Everything;
    IUiDispatcher? Dispatcher => null;
    bool CanRedo => true;
    bool ChecksContent => false;                     // whether it stays next to a change that lost its step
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
    public static IUndoEntry Create(
        string description,
        Action undo,
        Action redo,
        UndoPlaces? places = null,
        string? author = null,
        Func<UndoReadiness>? checkUndo = null,
        Func<UndoReadiness>? checkRedo = null,
        long estimatedBytes = 0
    );

    public static IUndoEntry CreateWithoutRedo(
        string description,
        Action undo,
        UndoPlaces? places = null,
        string? author = null,
        Func<UndoReadiness>? checkUndo = null,
        long estimatedBytes = 0
    );

    // Each has an overload whose delegates are Func<CancellationToken, ValueTask>, and overloads with
    // Func<Task> in the place of each Action, which C# prefers for an async lambda.
}

public sealed record UndoCaptureRequest<TState>
{
    public required string Description { get; init; }
    public string? Author { get; init; }
    public UndoPlaces Places { get; init; }          // everything by default
    public required Func<TState> CaptureState { get; init; }
    public required Action<TState> ApplyState { get; init; }
    public Func<TState, UndoReadiness>? CheckState { get; init; }
    public object? MergeKey { get; init; }
    public IEqualityComparer<TState>? Comparer { get; init; }
    public UndoGroup? Group { get; init; }
    public IUiDispatcher? Dispatcher { get; init; }
    public Func<TState, long>? EstimateBytes { get; init; }
}

public sealed class UndoCaptureHandle<TState> : IDisposable
{
    public UndoCaptureOutcome Commit();
    public void EndUnchanged();
}

public enum UndoCaptureOutcome { Unknown = 0, Unchanged = 1, Recorded = 2, NoStep = 3 }

public sealed record UndoTrackerOptions
{
    public IEqualityComparer<object>? KeyComparer { get; init; }
    public static UndoTrackerOptions Default { get; } = new();
}

public sealed record UndoHistoryOptions
{
    public int MaxDepth { get; init; }               // 100 for each author by default
    public long? MaxEstimatedBytes { get; init; }    // no budget by default
    public IUiDispatcher? Dispatcher { get; init; }
    public static UndoHistoryOptions Default { get; } = new();
}

public enum UndoOutcome { Unknown = 0, Applied = 1, NothingToApply = 2, Refused = 3, Failed = 4, Canceled = 5, Incomplete = 6 }

public sealed record UndoResult(UndoOutcome Outcome, string? Description, string? Message)
{
    public UndoStep? Step { get; init; }
    public UndoStep? BlockingStep { get; init; }
    public bool IsPermanent { get; init; }           // the same call is refused again
    public Exception? Exception { get; init; }
}

public sealed class RunCompletedEventArgs : EventArgs
{
    public UndoHistory History { get; }
    public bool IsRedo { get; }
    public UndoResult Result { get; }
    public bool IsOutdated { get; }                  // a step changed after the run ended
}

public sealed class StepChangedEventArgs : EventArgs
{
    public UndoStep Step { get; }
    public UndoStepChangeKind Kind { get; }
    public UndoDropKind? DropKind { get; init; }
    public string? RequestedBy { get; init; }
}

public enum UndoStepChangeKind { Recorded = 0, Extended = 1, Undone = 2, Redone = 3, Joined = 4, Dropped = 5 }

public enum UndoDropKind { LimitReached = 0, RedoEnded = 1, Obsolete = 2, Failed = 3, Barrier = 4, Discarded = 5, Cleared = 6 }
```

An `UndoCaptureHandle<TState>` is the value the caller holds while a capture is open: `Commit()` records the entry and
answers with an `UndoCaptureOutcome` whether a step holds the change, `EndUnchanged()` says that the host changed
nothing, and disposal without either ends it as a commit does. A spanning entry is recorded by a group that touches
several histories, or directly with `UndoTracker.RecordSpanning`, which joins the group that is open in the flow, or the
group that the caller passes.

Names follow the vocabulary of the conventions, and four need a row where they first appear:

- **`UndoHistory` is the history of one context**, and no type is named for the namespace `Undo`, so the
  tracker is `UndoTracker`. `VocabularyGuardTests` lists `History` among the concept nouns, for the list pair
  of one context.
- **`UndoReadiness` is a record struct, not an enum**, because an enum must end in a word that the naming rule
  for enums lists. The enum is `UndoReadinessKind`, and `VocabularyGuardTests` lists `Readiness` among the
  concept nouns, for the answer of a check.
- **`UndoPlaces` is a plural,** because a step has a set of them and no call takes one alone. `VocabularyGuardTests`
  lists `Places` among the concept nouns.
- **`Capture` is retired as the last word of a type name**, so the request is `UndoCaptureRequest` and the
  value held while a capture is open is `UndoCaptureHandle`, which the `Handle` row describes. The helper that
  makes a command record its inverse is `UndoableCommandFactory`, so its last word is a row of the table.

## 8. Rejected alternatives

- **A snapshot of the whole state per step.** It records and restores without a class per change, but it costs
  the size of the state for each step. An undo of an old snapshot also overwrites changes that a later entry
  made to other parts. A capture of the part that changed keeps the idea at the size of the change.
- **Inverse-only commands.** A command that returns its inverse is the cheapest to write, and it has no redo,
  no check against the state at undo time, and no merge. `UndoableCommandFactory` keeps it as a way to record
  an entry, and the entry stays two-directional.
- **One undo stack per document and no spanning entry.** It is the engine's model, and a rename across files
  is then as many steps as files, with nothing that orders them against the typing around them.
- **One linear stack for the application.** An undo in one editor would take back a change made in another
  that the user has not looked at, and a focus change would change what an undo does.
- **Replace the stack of the engine.** The history would record each change as an offset and two texts and
  play them back. That loses the caret and selection restoration of the engine, the groups that the editing
  code of the repository builds with `StartContinuedUndoGroup`, and every feature that relies on the engine's
  stack staying its own.
- **The mirror keeps the order instead.** It gives the same order at the cost of one recorder per engine. The
  snapshot text entry keeps the idea as the fallback where the engine cannot play a group.
- **Route the engine's undo by a version check alone.** Playback advances the version, so an entry that
  expects the version after its group answers `Obsolete` after the first undo, and a call site that continues
  a group makes two entries for one engine step. The marker in the group names the entry without a guess.
- **A thread-static ambient group.** It would lose the group at each `await` that resumes on another thread,
  and the command runner awaits its handler.
- **The history undoes the blockers.** An undo of a spanning entry that is covered would undo the covering
  entries to reach it. The user asked for one step, and the host offers the rest.
- **A twin entry built at undo time.** It is the way of Tomb Editor, and the swap entry reaches the same redo
  state with one object and no factory.
- **Keep the three models and add an interface.** A published model replaced after publication breaks a
  compiled host, so the models move onto the history before the first release.
