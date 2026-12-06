# Operation tracking guide

`Nickelony.Toolkit.OperationTracking` tracks the long operations an application runs, so one surface shows the title, the
progress and the cancel request of each. `IProgress<T>` carries one value and nothing more, so every host would
otherwise build the same state itself. This guide owns the operation states, the handle, the change event and the way
the command runner uses the tracker.

The package references `Nickelony.Toolkit.AsyncCoordination` for the dispatcher contract and no UI framework.

## Example

```csharp
using Nickelony.Toolkit.OperationTracking;

var tracker = new OperationTracker(dispatcher);

tracker.OperationChanged += (_, e) => statusBar.Show(e.Operation);

using OperationHandle import = tracker.Begin("Import the map", isCancelable: true);

foreach (var (room, index) in rooms.Select((room, index) => (room, index)))
{
    import.Token.ThrowIfCancellationRequested();
    import.Report((double)index / rooms.Count, $"Reading {room.Name}");
}

import.Complete();
```

A cancel button calls `tracker.RequestCancel(snapshot.Id)`, which cancels `import.Token`.

## The handle

`OperationTracker.Begin` returns an `OperationHandle` that the code running the operation holds.

- **`Report(fraction, message)` reports progress.** The fraction is clamped to the range from 0 to 1, and `null`, or
  `NaN`, means that the amount of work is unknown.
- **`Complete`, `Fail(message)` and `Cancel` end the operation.** The first end wins, and every later call changes
  nothing.
- **A cancel request only asks.** `RequestCancel` cancels the token of a cancelable operation, and the operation stays
  `Running` until its code observes the token and calls `Cancel`.
- **`Dispose` ends a running operation.** It ends as `Canceled` when a cancel was requested and as `Failed` otherwise,
  so code that throws before it ends the operation never leaves it running.

## States

| `OperationState` | Meaning |
| --- | --- |
| `Running` | The operation began and has not ended. |
| `Completed` | The operation ended and succeeded; its progress is 1. |
| `Failed` | The operation ended with a failure; the message of the snapshot says why. |
| `Canceled` | The operation ended because it was canceled. |

## Reading the operations

`CaptureRunning` returns an immutable `OperationSnapshot` for each running operation, in the order they began.
`OperationChanged` is raised after every begin, report and end with an `OperationChangedEventArgs` that holds the snapshot at that
moment, and a state other than `Running` is the last event of that operation. The tracker coalesces nothing, so a host
that reports at a high rate throttles its reports.

- **The events keep the order of the changes.** A surface that applies them in order stays in step.
- **A dispatcher marshals the event.** With an `IUiDispatcher`, the event is posted to its thread; without one, the
  calling thread raises it outside the lock of the tracker, unless another thread is already raising the queued events,
  and the thread that is raising raises the later ones too. The event is never nested and never raised twice at once,
  so a begin, report or end from inside a subscriber is raised after the event in progress has reached every subscriber.
- **A subscriber that throws changes no operation.** Its exception goes to the fault report of the tracker.

## Commands

`CommandRunnerOptions.OperationTracker` makes the command runner begin a cancelable operation for each run whose command is
found and whose arguments bind. The title is the command title, or its id when it has none. A cancel request of the
tracker cancels the token of the run, and the operation ends with the run: `Completed`, `Canceled`, or `Failed` with
the message of the result. `CommandRunner.CommandRunStarted` is raised before the availability check, the undo step and
the handler, and carries the id of the operation, so a surface can tie the run to its row.
