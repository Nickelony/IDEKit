# File watching guide

`Nickelony.Toolkit.FileWatching` watches the files of a root folder, coalesces bursts of changes into batches,
and reconciles the changes missed while a watcher was unavailable. This guide owns the debounce and retry
policy, the supervisor and its recovery, the snapshot tracker, and the seams that substitute the engine.

The package references `Nickelony.Toolkit.LocalPaths` for the local-path comparison,
`Nickelony.Toolkit.AsyncCoordination` for the cancellation of its lifetime token and the observation of its
background tasks, and `Nickelony.Toolkit.AtomicFiles` for the test of a sharing violation. It also uses the
logging abstractions, so a host adopts file watching without an editor or UI-framework dependency.
`Nickelony.Lsp.Provider` and `Nickelony.Toolkit.QuickPick.Files` build their workspace watching and their
quick-open file list on it. The reload coordinator of `Nickelony.CodeKit.Documents` takes paths, and its
`QueueFileChanges` and `StartOrJoinObservedPassAsync` extensions take a `FileChangeBatch`, so a host connects a batch to
it as [Reloading changed files](#reloading-changed-files) shows.

## Example

```csharp
using Nickelony.Toolkit.FileWatching;

FileWatchSpecification[] specifications = [new("*.cs", IncludeSubdirectories: true)];

using var watcher = new FileWatcher(
    rootFolderPath,
    dispatchAsync: (batch, cancellationToken) =>
    {
        foreach (FileChange change in batch.Changes)
            Console.WriteLine($"{change.Kind}: {change.FilePath}");

        return Task.CompletedTask;
    },
    specifications);

FileWatcherStartResult result = watcher.Start();

if (!result.Succeeded)
    Console.WriteLine($"The watcher did not start: {result.Outcome}.");
```

`Succeeded` is `true` for `Started` and `AlreadyRunning` only, so a missing root (`RootUnavailable`) is a start that
did not succeed.

A bare `FileWatcher` stops for good after an engine error unless the host passes `onWatcherFailed` and replaces it.
A host that watches for the life of a window uses a [supervisor](#the-supervisor) instead.

## Specifications

A `FileWatchSpecification` is a file-name filter and a flag that recurses into subdirectories. The filter is
not `null`, empty or whitespace-only, holds no directory separator, and is neither rooted nor `.` or `..`. The
watcher and the tracker validate it and throw `ArgumentException` otherwise.

Matching uses the runtime's simple wildcard grammar, where `*` matches any run of characters and `?` matches
one, and `*.*` reads as `*`, so the watcher and the tracker's wildcard walk select the same files. The casing
rule follows the `LocalPathComparisonPolicy` that the host passes. An empty specification list is rejected, so
a host that wants no watching creates no watcher.

## The watcher

`FileWatcher` queues each event of its `FileSystemWatcher` instances as a `FileChange` with a
`FileChangeKind`. A rename reports a deleted change for the old path and a created change for the new path,
and each endpoint counts only when it still matches a specification. A host that wants a rename as one change
turns on `FileWatcherOptions.ReportRenames`; see [Renames](#renames).

The watcher starts one unfiltered `FileSystemWatcher` per `IncludeSubdirectories` value and forwards an event only
when a specification of that value matches its file name. Each `FileSystemWatcher` holds its own OS handle and buffer,
and before .NET 11 its own inotify instance on Linux, against a default limit of 128 per user.

- Changes within the debounce delay of each other form one batch, and a sustained stream still dispatches
  at least once per maximum dispatch delay. `FileWatcherOptions` sets both delays, the attempt limit
  (`MaxDispatchAttempts`) and the buffer size of each native watcher, and a `FileWatcher` built without
  options uses `FileWatcherOptions.Default`.
- One dispatch runs at a time, and the same path coalesces to one change.
- A delete followed by a create of the same path in one batch is delivered as one `Changed`, because a program
  that saves through a replace shows exactly that pair. A delete and a create in two batches stay two changes.
- A replacement that changes only the casing stays a delete and a create. So does a pair whose path is a
  folder when the batch is delivered, because a folder that was swapped changes what the tree lists.
- A folder that a file replaces still folds into one `Changed` of the file, which says nothing of the files
  the folder held, so a host that tracks those rescans.
- A change can arrive more than once, after a recovery, from both the replacement watcher and the
  reconciliation, so a host applies each change idempotently.
- A failed dispatch retries with bounded exponential backoff that starts at the debounce delay. When the
  attempt limit is reached the batch is dropped, the watchers stop and the owner is told once through the failure
  callback, so it can replace the watcher.
- A positive `FileWatcherOptions.MaxLockedFileWait` holds a created or changed file back until it opens for
  reading, because the program that saves it can still hold it. See [Locked files](#locked-files).
- The dispatch callback has no timeout and observes the cancellation token that disposal cancels, because a timeout
  would abort a callback that is still making progress and drop or duplicate its batch.
- `Start` returns a `FileWatcherStartResult`. A missing root reports `RootUnavailable` and leaves the
  instance startable once the root exists. A failed start disposes the instance, so a retry uses a replacement.
- Disposal is idempotent, may start from any callback, and does not wait for an in-flight dispatch.

### Locked files

A program that saves a file can still hold it open when the debounce ends, so a host that reads the file at once
reads it incomplete or meets a sharing violation. A positive `FileWatcherOptions.MaxLockedFileWait` makes the watcher
probe each created or changed file before it dispatches the change:

- The probe opens the file for reading and allows other readers, writers and deleters, so it fails only while a
  program holds the file without read sharing. Only Windows reports the violation it looks for, so on another
  platform no change is held.
- A file that does not open goes back to the buffer and is probed again after each `DispatchDebounceDelay`, while the other
  files of the batch are dispatched at once. The hold is no failure, so it never counts toward the attempt limit.
- A file that opens is dispatched in `FileChangeBatch.Changes`, as it is without the option.
- A file that stays locked until the wait runs out is dispatched in `FileChangeBatch.Changes` like any other change, and
  `FileChangeBatch.LockedChanges` names it, so a host that wants to say which files were locked reads that list. The
  next change of that file starts a new wait.
- The wait of a file starts at the first probe that finds it locked, and a change that arrives meanwhile does not
  restart it.
- A deletion of a held path supersedes the held change, so the batch carries the deletion alone.
- The gate does not hold a renamed change, because it moves no content and a held rename could be overtaken by a
  change of its old path. It splits a rename it sees with a locked new file, or with an old path that was held, into
  the deletion of the old path and the creation of the new path, and the creation waits as any created file does. A
  narrow race can still hold one: a rename that the gate judged ready is judged again when an earlier deletion of its
  path in the same batch cleared the first judgment, and the file locks between the two probes.
- A missing file, a folder and a file that cannot be read for another reason are not locked, and neither is a file
  that a cloud provider keeps online only, because opening it would download it.

The default is zero, which probes nothing and dispatches a change as soon as its debounce ends. `LockedChanges` is a
subset of `Changes`, so a host that reads only `Changes` still sees the change, and its own read of a file that another
program still holds fails visibly.

### Renames

A rename is a deleted change of the old path and a created change of the new path, and a host that wants to move an
open document guesses which two changes belong together. `FileWatcherOptions.ReportRenames` makes it a fact: the
watcher reports a rename that it saw as one event as one `FileChange` of kind `Renamed`, which carries the new path in
`FilePath` and the old path in `OldFilePath`. The option is off by default, so a host written for three kinds, and
the consumers in this repository that switch over `FileChangeKind`, see no new kind unless they ask.

- **A renamed change is a promise, and its absence is not.** A rename that the watcher could not pair arrives as the
  deleted change and the created change it always was: one lost to a buffer overflow, the delta of a recovery or a
  rescan, which compares snapshots that hold no history, and one that a watcher restart missed. A host that handles
  `Renamed` still handles the pair.
- **Both names must match a specification of one `IncludeSubdirectories` group.** Each native watcher matches only its own
  group, so specifications `("*.lua", true)` and `("*.txt", false)` report a rename of a.lua to a.txt at the root as a
  delete and a create. A rename out of the watched set is a deleted change of the old path, and a rename into it a
  created change of the new path, whatever the option says. A rename that changes only the letter case also stays a
  delete and a create, because the coalescer keeps a case-only replacement observable.
- **Overlapping groups report a name once.** A recursive group also sees the root, and the two native watchers raise
  their events on their own threads, so a name that both groups match could be reported twice, the second report landing
  after a later change. With `ReportRenames` on and both groups present, the root-only watcher leaves every event of a
  name that the recursive group matches to the recursive watcher (a creation, a change, a deletion, and each name of a
  rename), and the recursive watcher starts first. A rename of which the recursive group matches one name is reported
  by it as a deletion or a creation of that name, and the root-only watcher reports the other name as the creation
  or the deletion, so such a rename arrives as a delete and a create. With the option off both watchers report as they
  always did.
- **A move between folders is not a rename on Windows.** Only a rename inside one folder pairs there; File.Move between
  two folders arrives as a deleted change and a created change, with or without the option (measured).
- **What a host that moves a document expects.** The new path can be a file the host already knows, because the rename
  replaced it where the platform reports no deletion of the replaced file, so the host treats it as a replacement of that
  file. The old path can be one the host does not know, such as a file created while the watcher started or one that the
  host filters out, and the host then treats the change as a creation.
- **A renamed change does not say the content is what the host last read.** A host that keeps a document across a
  rename checks the new file against what it loaded (its time stamp and length), or reloads the document when it has
  no edits, because its read of the old path can come after the move, and a save would then overwrite the newer file.
- **The changes of one debounce window coalesce around the rename.** The batch describes what the host finds now,
  in an order the host applies from front to back:

| In one window | The batch holds |
| --- | --- |
| rename A to B | `Renamed` A to B |
| rename A to B, then a write to B | `Renamed` A to B, then `Changed` B, because a rename says nothing of the content |
| write A, then rename A to B | `Renamed` A to B, then `Changed` B |
| rename A to B, then B to C | `Renamed` A to C |
| rename A to B, then B to A | `Changed` A, because the host can have read A while the file was away |
| rename A to B, then delete B | `Deleted` A |
| create A, then rename A to B | `Created` B, because the host knows no A |
| delete B, then rename A to B | `Deleted` A, then `Changed` B, because the rename replaced a file the host knows |
| rename A to B, then C to B | `Deleted` A, then `Renamed` C to B |
| rename A to B, then create A and delete B | `Deleted` A, then `Created` A, which the dispatcher folds into `Changed` A |
| rename A to B, create A, then rename B to C | `Renamed` A to C, then `Created` A |
| rename A to B, C to A, then B to D | `Renamed` A to D, then `Renamed` C to A |
| swap A and B through a temporary name | `Changed` A and `Changed` B, which is what the engine reported without the option |
| the same rename reported twice | one `Renamed`, as when two scopes of different `IncludeSubdirectories` both report it |

- **A state no rule covers is a delete and a create.** The fallback is the behavior without the option, so a
  coalescing window never loses a change that it cannot describe as a rename. It also applies when a chain of renames
  ends on a path that another pending rename vacates (a swap, a rotation, a rename back over a moved name), because no
  order would let a host apply such a chain from front to back, and to a rename that a failed dispatch replays as a rename
  back to the start. A chain whose start path has a pending entry keeps the place of its first rename, so the entry that
  follows the rename in the batch is a change of the path after it moved away.
- **A renamed folder is reported like a renamed file** when its name matches a specification, and the files below it get
  no change from the watcher, as without the option. A host that tracks them rescans.
- **The tracked snapshot follows.** `FileSnapshotTracker.ApplyChanges`, and so `FileWatchSupervisor.ApplyTrackedChanges`,
  drops the old path of a renamed change from the snapshot and reads the new path.
- **A consumer that cannot move a document splits the rename.** The language-server provider forwards a renamed change
  as a delete and a create, because `workspace/didChangeWatchedFiles` has no rename, so the option does no harm
  there. The tree and quick-pick consumers of this repository build their stock watchers with the default options.

## The supervisor

A `FileWatchSupervisor` owns the watcher and the tracked snapshot of one root folder. A failure of that
watcher stays inside the root.

1. `EnsureWatcherStartedAsync` starts the watcher when the owner enables watching, and captures the baseline
   snapshot. The start and the capture run outside the supervisor lock, so disposal and failure handling stay
   responsive.
   - A call that arrives during a start waits for it to settle and then decides again.
   - A failure that the watcher reports before its start settles is recovered after the capture.
   - A failure that it reports while the capture runs replaces the watcher at once, and the reconciliation
     waits for the baseline.
   - Disposal during a start disposes the watcher when that start ends, and reports no failure.
   - A canceled token stops the capture and disposes the watcher it started, so the next call starts over and
     captures the baseline.
   - Disposal stops a capture that walks the root, whether baseline, recovery or rescan, and a stopped
     recovery or rescan dispatches nothing.
2. A failure that a watcher reports replaces that watcher. The supervisor starts a replacement at once, and a
   background reconciliation then clones the tracked snapshot, captures a fresh snapshot and dispatches the
   delta between the two.
   - A failure callback for a watcher that was already replaced is stale and ignored.
   - A replacement that fails before its start settles is replaced in turn, a bounded number of times for one
     failure notice. Then the supervisor releases it and reports `RecoveryFailed`.
3. An unrecoverable failure reaches the owner once through `FileWatchSupervisorHooks.ReportFailure` as a
   `FileWatchFailure` with the code `StartFailed`, `RecoveryFailed`, `ReconciliationFailed` or `RootUnavailable`, until a
   watcher starts again or the failure code changes. A root that does not exist reports `RootUnavailable`, whether or
   not the owner opts in to the [retry of a missing root](#a-missing-root).

The hooks carry the owner's decisions: the enabled and disposed probes, the failure report, the dispatch of
coalesced batches, and the observation of background tasks. The dispatch names the delivering supervisor, so a
nested root's own watcher stays the single forwarder for its subtree. The supervisor never reads the owner's
state, so the host decides when watching is wanted and when the owner is gone.

The supervisor runs `IsEnabled` and `IsDisposed` under its own lock, so they must return without blocking and
never call back into the supervisor. The watcher factory and the start of the watcher run outside the lock.
`DispatchAsync` runs on a thread of the watcher or the thread pool, never under the supervisor's lock.

`ReportFailure` and `ObserveBackgroundTask` can run inside the watcher's failure callback, which holds the
watcher's notification lock, so they must return promptly and leave long work to a background task.

`ObserveBackgroundTask` is optional: without it, the supervisor logs the fault of a background task to its own
logger as a warning. A host that reports the fault elsewhere supplies the hook and passes each task to
`TaskFaultObserver.ObserveAsync` from `Nickelony.Toolkit.AsyncCoordination`, which calls a delegate with the
fault of a task nobody awaits.

The owner also keeps the recovery baseline current:

- **`ApplyTrackedChanges`.** The owner passes the changes of each forwarded batch to it. Without the call, a
  recovery replays every change since the start, because the tracked snapshot never moves.
- **`RescanAsync`.** The owner calls it after it dropped buffered changes of the root, and the supervisor
  dispatches what the tracked snapshot lacks.
  - A rescan does nothing while the root's watcher is not running, because the next recovery or start captures
    the root itself.
  - Its token stops the capture before the capture replaces the tracked snapshot, and a cancellation after
    that point still reaches the dispatch.
  - A rescan that follows a faulted dispatch also delivers the difference that dispatch lost.
- **`IsWatcherActive`.** An owner with nested roots reads it to forward a subtree through the outer watcher while the
  root's own watcher is inactive.

### Start and recovery

The supervisor runs two protocols over one shared state. The start protocol claims the start, runs the watcher
factory and `Start` outside the lock, installs the watcher, and captures the baseline snapshot. The recovery
protocol replaces a failed watcher and schedules a reconciliation. A rescan runs the same reconciliation without
replacing a watcher.

```text
   Idle --- EnsureWatcherStartedAsync ---> Starting --- start failed ---> Idle   (StartFailed, reported once)
                                              |
                                           installed
                                              v
                              Watching, capturing the baseline --- capture canceled ---> Idle   (watcher disposed)
                               |                      |
                    capture published         watcher failure
                               |                      v
                               v           Recovering: the replacement is installed at once,
                           Watching        and its reconciliation waits for the baseline
                               |                      |
                    watcher failure          baseline published
                               v                      v
                          Recovering ------> Reconciling: capture the root, build the delta,
                                             dispatch it, then clear the owner's view
```

- **One fence.** The step that installs the first watcher opens the baseline capture under the same lock, so
  no failure can reach a recovery between the install and the fence.
- **A reconciliation waits for the baseline.** It follows a recovery or a rescan, and it waits for the
  baseline before it reads the tracked snapshot. A failure at startup therefore compares against the baseline
  and does not report every file as created.
- **A baseline that never published.** A capture the token canceled leaves nothing to compare with, so the
  waiting reconciliation captures the root and dispatches nothing. That capture is the baseline of the runs
  after it.
- **The latest reconciliation owns the delta.** An earlier one that finishes its capture after a later one
  began dispatches nothing, because the later one compares against the same view and reports a superset.
- **A hand-off keeps the delta moving.** A later one whose capture does not publish hands the delta to the
  newest earlier one that is still capturing. When none is left, the next recovery or `RescanAsync` dispatches
  it.
- **A faulted dispatch keeps the delta.** The capture has replaced the tracked snapshot by then, so the
  supervisor keeps the snapshot the owner last saw until a dispatch of the delta succeeds.
- **A recovery retries the dispatch.** It uses bounded exponential backoff, because no caller awaits it. A
  retry that finds a newer reconciliation holding the delta sends nothing, so an older delta never follows a
  newer one.
- **Exhausted attempts report a failure.** The fault reaches `ObserveBackgroundTask`, and `ReportFailure`
  receives `ReconciliationFailed`, because the owner's view of the root is stale. The next recovery or
  `RescanAsync` dispatches the delta again.
- **A rescan does not retry.** It reports no failure: its returned task faults, and the caller decides.

### A missing root

A supervisor treats a root that does not exist as unavailable: it starts no watcher and reports `RootUnavailable`
once, so the owner learns of it. By default the watcher starts again only when the owner calls
`EnsureWatcherStartedAsync`. A recovery that found the root missing keeps the snapshot the owner last saw, with or without a
`RootRetryInterval`, so the start that follows reconciles what changed while the root was missing instead of replacing the
snapshot with a new baseline. An owner that wants the supervisor to take care of the start sets `RootRetryInterval` on the
`FileWatchSupervisorRequest`, and `TimeProvider` when a test or a host supplies the clock:

- The first start and a recovery that find the root missing report `RootUnavailable` once, until a watcher starts
  again, whatever the request says. A request with a `RootRetryInterval` also arms a timer for one interval.
- The timer starts the watcher as a first start does and arms itself again while the root is still missing. A start
  that fails for another reason reports `StartFailed` and ends the retries.
- Disabling watching through `IsEnabled`, or disposing the supervisor, ends the retries.

A real watcher on a deleted or renamed root does not raise a watcher error on every platform, and the native
watchers keep reporting changes under paths that are gone. A watcher therefore checks that the root exists
before it dispatches each batch. A missing root drops the batch and counts as a watcher failure, so a
supervisor recovers as it does from any failure, and the retry above takes over.

A root that is removed or renamed while nothing changes below it is noticed at the next change. The
integration test of the deleted root ends inconclusive where the platform raises none.

## How a change travels

A change reaches the owner in four steps under a supervisor:

1. A `FileSystemWatcher` raises an event, and the watcher drops it unless it matches a specification. A rename is
   split into its two endpoints, and each endpoint is matched on its own, unless the options ask for
   [renames](#renames) and both endpoints match, which queues one rename.
2. The debouncer coalesces the change by path with the other pending changes and restarts its timer, which is held to
   the maximum dispatch delay.
3. When the timer fires, the dispatcher drains the pending changes into a `FileChangeBatch`, sets aside the
   files that a [locked-file wait](#locked-files) holds back, and calls the watcher's dispatch callback. A
   failed batch is requeued ahead of newer changes and retried with backoff. When the retries run out, the
   watcher stops and reports through its failure callback.
4. The callback of a watcher that a supervisor made is `FileWatchSupervisorHooks.DispatchAsync`, which receives the
   supervisor and the batch. The owner passes the changes of the batch to `ApplyTrackedChanges` so the tracked snapshot
   follows, and it forwards the batch to its consumer.

A recovery or a rescan skips the first three steps: the delta between two snapshots reaches the same
`DispatchAsync` as a batch of its own, so the owner handles it as it handles any other.

## The snapshot tracker

`FileSnapshotTracker` tracks the last known file set of a root, so that a recovery reports a delta instead of
a full rescan. Two rules govern its entries:

- A capture claims an ordering ticket before the walk, and an apply that claimed a later ticket wins, so a
  recovery capture cannot resurrect a stale entry over a concurrent apply's commit.
- A capture against a briefly-missing root keeps the previous snapshot instead of installing an empty one,
  which would make the next delta report every file as created.

`FileSnapshotWalker` reads the files from the file system, and `FileSnapshotDiffer` turns two snapshots into the
changes that reconcile them. The tracker exposes the delta through `IFileSnapshotTracker`, so a substituted tracker
decides which vanished paths count as deleted and the supervisor reads no file itself.

A walk follows the watch specifications and applies these rules:

- It includes hidden and system files, because the file-system watcher observes them.
- It excludes every link, an entry with a link target such as a symbolic link or a junction, because a link
  can loop or lead out of the root.
- On Windows the reparse-point attribute also marks a cloud-sync placeholder, such as a file that OneDrive
  keeps on demand, and a deduplicated file. Neither has a link target, so the walk includes them in every
  process.
- A process in the expose mode of the placeholder compatibility setting sees every file and folder of a synced
  folder with the attribute, so a test of the attribute alone would list none. The `FileSystemLinkProbe` of
  `Nickelony.Toolkit.LocalPaths` makes the test.
- It never opens a file that the provider keeps online only, because opening it downloads it. Such a file gets an entry
  from its length and last write time with the fingerprint zero, and the reuse of a held fingerprint keeps the entry
  steady when the file is downloaded later.
- It enumerates a wildcard filter with the runtime's simple matching. A literal filter that recurses enumerates
  every file and keeps the names that match, and a literal filter that does not recurse addresses one root-level
  file.
- A file-system fault such as a folder that vanishes mid-walk is logged at debug level and does not fail the
  capture.
- It reads the length and the last write time of each file from the folder enumeration, so a file whose
  fingerprint it reads needs no stat of its own.
- On Windows a reuse candidate is confirmed with one stat, as [Fingerprint reuse](#fingerprint-reuse) says. A
  literal filter that does not recurse reads its one path with a stat.
- A `FileSnapshotEntry` records the last write time, the length, and a content fingerprint.
- A capture reuses the held fingerprint of an unchanged file instead of opening it, as
  [Fingerprint reuse](#fingerprint-reuse) describes.
- A file larger than twice the sample length is fingerprinted from a bounded head and tail sample, so the cost
  stays constant, and a same-length rewrite of only its middle that keeps the same timestamp goes unnoticed.
- The `FileStamp` of `Nickelony.CodeKit.Documents.FileSystem` hashes the whole file instead of a sample, because the
  document store compares stamps before it overwrites a file and a missed change would lose data, whereas a missed
  rewrite here costs one notification and no data.

### Fingerprint reuse

A capture reuses the fingerprint of a file that the tracked snapshot already holds when two conditions hold.
The file's length and last write time equal the held entry's, and that write time is at least two seconds
older than the start of the capture that produced the held entry. Every other file is fingerprinted again.

On Windows the directory index can lag behind a file that a process still holds open for writing, so a capture
confirms a reuse candidate with a stat of the file before it reuses the fingerprint. Every file it
fingerprints records the length and last write time of the handle that the fingerprint opens, so consecutive
captures of such a file agree. On Unix the enumeration reads `lstat`, which is current, so no extra stat runs.

The two-second margin exists because a file system with a coarse clock can give a write that follows a
fingerprint read the same timestamp, so a recent write cannot vouch for the content read earlier. The tracker
keeps one start time per snapshot.

A capture or an applied change fingerprints each entry after that start, except an entry whose fingerprint a
capture reused from the snapshot before it. That entry passed the same age test against the earlier start, so
the margin holds for all of them.

The rule assumes file times from the local clock, so a network share whose clock runs more than two seconds
behind can hide a same-length rewrite.

A rewrite that leaves both the length and the write time unchanged is not detected, such as a same-length
rewrite that restores an older write time or a write through a memory-mapped view. A capture of files that are
unchanged and older than the margin opens none of them.

## Substituting the engine

`IFileWatcher` and `IFileSnapshotTracker` are the two seams. A host that observes a different file view than
the real file system, such as a virtual folder, returns its own implementations from a `FileWatcherFactory`
and a `FileSnapshotTrackerFactory`. The two must agree on the file view, because a tracker that captures from
the real file system produces a delta that does not match the changes of a substituted watcher.

A `FileWatchSupervisorRequest` that leaves both factories `null` selects the stock `FileWatcher` and
`FileSnapshotTracker`, each with the logger of the supervisor and the `LocalPathComparisonPolicy` of the request's
`PathComparison`, or the comparison of the platform when it is `null`. A host that only compares paths by its own
rule sets `PathComparison` and keeps both stock types. The stock watcher takes the `FileWatcherOptions` of the
request's `WatcherOptions`, or the defaults.

A substituted watcher answers `IFileWatcher.Start` with a `FileWatcherStartResult`. Its
`FileWatcherStartOutcome` is `Started` or `AlreadyRunning` for a watcher that runs, and `Disposed`,
`RootUnavailable` or `Failed` for one that does not. `Unknown`, the zero value, is no answer.

A substituted tracker keeps its snapshots as `FileSnapshotEntry` values keyed by normalized path, and
`FileSnapshotDiffer.Compare` turns two such snapshots into the changes that reconcile them.

## Reloading changed files

A host that reloads documents passes a `FileChangeBatch` to `QueueFileChanges` of
`Nickelony.CodeKit.Documents`. It queues the created and the changed files on a
`FileReloadCoordinator<TDecision>` and skips the entries of kind `Deleted`. An entry of kind `Renamed`
counts as created, so its new path is queued and its old path is not. The store does not follow an external rename: the
document stays tracked at the old path, with no reload and no notice, as it does when the option is off, and the store has
no call that re-targets it to the new file. A host that keeps its documents in the store closes the old one and opens the
new one.

The dispatch queues the paths and starts a pass, or joins the running one, without awaiting it, which
`StartOrJoinObservedPassAsync` does while it observes a pass that it started. A conflict prompt would stall the
watcher, and an exception from the pass would count as a failed dispatch, which the watcher retries and then drops with
its batch; the coordinator reports it to its `ReportPassFaultAsync` hook instead.

A host that keeps reloading for the life of a window watches through a `FileWatchSupervisor`, so the reloads
survive an engine error that would stop a [bare watcher](#the-watcher) for good. The supervisor
replaces the failed watcher and dispatches the changes it missed, and `ReportFailure` tells the host when it
cannot. The dispatch passes the changes of the batch to `ApplyTrackedChanges`, so a later recovery replays only what
the reload did not see:

```csharp
var supervisor = new FileWatchSupervisor(
    new FileWatchSupervisorRequest(
        LocalPath.Normalize(folder),
        "Editor",
        specifications),
    new FileWatchSupervisorHooks
    {
        IsEnabled = () => true,
        IsDisposed = () => disposed,
        ReportFailure = failure => ShowStatus($"{failure.Code}: changes on disk are not reloaded."),
        DispatchAsync = (owner, batch, _) =>
        {
            _ = reloads.StartOrJoinObservedPassAsync(batch, lifetime);
            owner.ApplyTrackedChanges(batch.Changes);

            return Task.CompletedTask;
        },
    });

await supervisor.EnsureWatcherStartedAsync(lifetime);
```

A reload that must read each file complete sets `WatcherOptions` to a `FileWatcherOptions` with a positive
`MaxLockedFileWait`, so a file its writer still holds reloads once the writer closes it. `QueueFileChanges`
and `ApplyTrackedChanges` read `Changes`, which holds a file in `LockedChanges` as well, so the file is reloaded and
applied, and the host tells the user from the `LockedChanges` list when its read of that file fails.

## Limitations

- The pattern applies to folders too, because the engine matches it against the name of every item it reports.
- A `*` filter reports the creation, change and deletion of a folder as a `FileChange` that names the folder.
  A renamed folder that matches is a deletion of the old path and a creation of the new one, or one `Renamed` change
  when the options ask for [renames](#renames), with no change for the files below it.
- A filter such as `*.cs` reports nothing for a folder whose name does not match, so the changes to the files
  below a folder that moves in, moves out or is renamed under such a name go unreported until `RescanAsync` or
  a recovery reconciles them.
- Patterns are file-name filters under one root. A host that watches several roots creates one supervisor per root.
- A watcher can lose changes: a dispatch that keeps failing stops it, and disposal drops the changes it has
  not delivered. The supervisor replaces a failed watcher and reconciles the missed changes through the
  tracked snapshot.
- The snapshot fingerprint samples large files, and a capture reuses the fingerprint of an unchanged file, so
  a same-length rewrite of the middle of a large file, or one that restores an older timestamp, is not detected
  during recovery.
