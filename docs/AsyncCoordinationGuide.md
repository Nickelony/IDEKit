# Async coordination guide

`Nickelony.Toolkit.AsyncCoordination` keeps asynchronous work consistent for any application, with no editor and no
other package. This guide covers the rules of the latest-request gates, the single-flight gate, the stop gate, the
containment and the context of host callbacks, the observation of a task nobody awaits and the list of the errors nobody
handled. The debouncer and the members of the UI-dispatcher contract document themselves.

The package adapts no UI toolkit. `Nickelony.Toolkit.AsyncCoordination.Wpf` and `Nickelony.Toolkit.AsyncCoordination.Avalonia`
each hold one `UiDispatcher`, which wraps the `Dispatcher` of its toolkit as an `IUiDispatcher`: `FromCurrent()` for the
UI thread, and `From(dispatcher)` for a given one. The WPF `FromCurrent()` adapts the dispatcher of the calling thread
and throws `InvalidOperationException` on a thread-pool thread that owns none, because nothing would pump a
dispatcher created there. The Avalonia `FromCurrent()` adapts `Dispatcher.UIThread` from any thread. A host with no
code editor passes the adapter to the packages that marshal to its UI thread, such as
`CommandRunnerOptions.Dispatcher`.

A thread with a synchronization context but no such dispatcher, such as a Windows Forms thread, a console thread
with a pump or a test thread, uses `SynchronizationContextDispatcher` from this package. Create it on that thread
with `new SynchronizationContextDispatcher()`: the creating thread is the dispatcher thread, `Post` and
`Schedule` return to it through its context, and a time provider passed to the constructor drives the delay of
`Schedule`.

`Invoke` from another thread posts to the context and waits, so it runs on the dispatcher thread whether or not the
context overrides `Send`. `InvokeAsync` posts to the context and returns a task that completes after the callback ran.

`InvokeAsync` takes a `CancellationToken` as its last parameter, and a callback can return a value:
`InvokeAsync<TResult>` is a default interface member over the void overload, which the WPF and Avalonia adapters override
with the call of their framework. A token that is canceled before the callback runs skips it and cancels the task, so an
`await` ends with `OperationCanceledException`, whether the call ran inline on the dispatcher thread or waited in the
queue. A queued call ends at once, without waiting for a busy thread, and a callback that already started runs to its
end. A host that implements `IUiDispatcher` implements the void overload with the token.

A console host or a test with no thread that pumps takes `DedicatedThreadDispatcher` instead:
`new DedicatedThreadDispatcher()` starts a background thread that runs the queued work one item at a time in
order, and an `await` that resumes there returns to that thread. The work runs in the execution context of the
code that queued it, as on a WPF or an Avalonia dispatcher, so it reads every `AsyncLocal` of that code, and
what it sets ends with it. `Dispose` runs the work queued before the call, ends the thread and waits for it
for up to five seconds; called from a callback on the thread, it ends the thread without waiting for itself.
An `await` that completes after `Dispose` drops its continuation, so the rest of that method never runs. A
`Post` or `Schedule` callback that throws ends the thread and the process, as on a UI thread; an `Invoke`
callback's exception reaches its caller instead.

`SynchronizationContextDispatcher` and `DedicatedThreadDispatcher` follow the shutdown rule of
[`IUiDispatcher`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/AsyncCoordination/Nickelony.Toolkit.AsyncCoordination/Threading/IUiDispatcher.cs).

`ImmediateProgress<T>` is the `IProgress<T>` that calls its handler on the thread that reports, before `Report` returns.
`Progress<T>` posts each report to a synchronization context or the thread pool, so reports can arrive out of order and
after the operation has ended; use `ImmediateProgress<T>` where the order or the timing of the handler matters, and
marshal to the UI thread inside the handler.

`DispatchedProgress<T>(dispatcher, handler)` is the `IProgress<T>` for a handler that touches the UI: it posts each report
to an `IUiDispatcher`, so the handler runs on the dispatcher thread after `Report` returns, and reports keep their order on
the dispatcher queue. A handler that throws reaches the unhandled-exception path of the dispatcher, as a `Post` callback
does. A service that reports from a worker thread takes one, instead of each host writing the same adapter.

## Turns on a key and across processes

`KeyedTurnGate<TKey>` lets one caller at a time work on a key, in the order the callers arrived, so a read-modify-write of
one file never interleaves with another in the same process, and a write to another file does not wait.

```csharp
var turns = new KeyedTurnGate<string>(StringComparer.OrdinalIgnoreCase);

using IDisposable turn = await turns.EnterAsync(projectFilePath, cancellationToken);
// read the file, change it, write it
```

- **A canceled wait never holds a turn.** The caller leaves the line, and the next caller in it takes the turn.
- **An idle key keeps no entry.** `ActiveKeyCount` is the number of keys with a holder or a waiter, so a long-lived gate does not
  grow with the paths it has seen.
- **A turn is not reentrant.** A caller that asks again for a key it holds waits for itself.

`CrossProcessGate` is the turn between processes, by a named mutex. `CrossProcessGate.NameForPath` builds a name that is the
same for every spelling of a folder, so two programs that work in one folder take turns. A process that is killed while it
holds the turn gives it back, and the next caller takes it over. The mutex belongs to the thread that took it, so the same
thread disposes the turn; a dispose on another thread throws `InvalidOperationException` and keeps the turn. A section
that awaits uses a `KeyedTurnGate<TKey>` inside the process and takes this gate on one thread for the part that touches
the shared folder.

- **A canceled wait ends at once on Windows, and within 50 milliseconds elsewhere,** because only Windows can wait for a
  named mutex and a token together.
- **The gate has no awaitable form.** A mutex cannot move between threads, so an `EnterAsync` would need a thread of its own.
  Asynchronous code that must wait for another process uses `ExclusiveFileLock.AcquireAsync` of
  `Nickelony.Toolkit.AtomicFiles`, which retries with an asynchronous delay and reports a timeout as a result.
- **`Enter` can throw for an environmental reason.** Besides the cancellation, creating the mutex throws
  `WaitHandleCannotBeOpenedException` when the name belongs to an object of another kind, `UnauthorizedAccessException`
  when the mutex exists and the caller may not use it, and `IOException` when the system cannot create or open it. None
  leaves a turn held, and no result carries them.

## Request coordination

`LatestRequestGate` publishes a result only while its request is still the newest and no `Invalidate`
call has discarded it:

- A superseded result is discarded even when its compute delegate ignored cancellation.
- A run (`RunAsync`) and a host-driven request (`Begin`) share one request lifetime, so only the newest
  request stays current. The continuation runs on the caller's captured synchronization context by default,
  and blocking on the returned task can deadlock.
- The publication window is atomic only when admission and publication run on one thread. A request admitted on
  another thread between the completion checks and `apply` does not retract the result being published, and
  `continueOnCapturedContext: false` moves publication off the captured thread, so the same applies.
- The gate knows nothing about the work it guards: the host supplies the operation state and a `canApply`
  predicate that runs separately from `apply`, so it can reject a result without side effects.
- `RequestLifetime` admits a run through a predicate that runs under the gate's lock, so an owner can refuse a
  run atomically with its own disposal flag. A refused run reports `Canceled`, calls no delegate, and leaves
  the outstanding request alone.
- A host that awaits its own work begins a request with `Begin`, then publishes only while `IsCurrent`
  or `CanPublish` accepts the handle; `CanPublish` also rejects a handle whose token a newer request or
  `CancelInFlightRequest` canceled.
- Cancellation-source ownership belongs to the gate on both paths. A run's source is canceled
  on supersede and by `CancelInFlightRequest`, and it is disposed when the run completes. A host-driven
  request's source is canceled on supersede and by `CancelInFlightRequest`, and it is never disposed.
- The host holds only the token of a host-driven request and may still register on it after the request is
  superseded, so disposing its source at supersede time would break those registrations.

`RequestLifetime` is the owner-side wrapper of one gate for a controller. It admits a request only while the owner is
alive, applies the result only while the owner is alive, counts the generations that a controller checks in the step
it dispatches to its thread, and holds the token that disposal cancels.

A request that the owner or a newer request canceled reports `Canceled` or `Superseded`. A request that its compute
delegate canceled by itself while it is still the newest reports `Canceled` too, so a controller tells a cancellation
that it asked for from one that it did not by the state it holds, not by the outcome alone.

`KeyedLatestRequestGate<TKey>` applies the same rule per key. The three keyed gates take one optional comparer in their
constructor, and `null` means the default comparer of the key. The comparer decides which keys share a request, and
`Begin` returns a lease whose token a newer request for the key, `Cancel` or the caller's token cancels, so a host awaits
its work inside `using` and releases the lease when the request settles. `Begin` and `Cancel` throw
`ArgumentNullException` for a `null` key, also after the gate closed. `Close` closes the gate: a request that begins
afterwards gets an already canceled lease. Closing never waits for a request in flight.

`LatestRequestGate`, `RequestLifetime`, `KeyedLatestRequestGate<TKey>` and `KeyedSingleFlightGate<TKey, TResult>` take
an optional `reportFault` as their last constructor parameter. It receives the exception of a cancellation callback that
threw while the gate canceled a request; without it the exception is dropped, because it belongs to the request whose
token the callback watches.

### Sharing one run of the work

`KeyedSingleFlightGate<TKey, TResult>` is the opposite rule: callers that ask for one key while its work runs
share that one run instead of superseding each other, so a download that three views start at once downloads once.

```csharp
var downloads = new KeyedSingleFlightGate<string, byte[]>(StringComparer.Ordinal);

byte[] bytes = await downloads.RunAsync(url, token => DownloadAsync(url, token), cancellationToken);
```

- **The first caller starts the work and the others join its flight.** All of them await the same task, and the work
  runs on the thread of the first caller up to its first `await`. The gate keeps no result, so a caller that asks after
  the work ended starts it again.
- **A caller that cancels leaves the flight and the work goes on.** The work receives a token of its own and never a token
  of a caller. It is canceled only when the last caller has left, and the next caller then starts the work afresh.
- **A fault reaches every caller of the flight.** The next call starts the work again.
- **A token that is canceled before the call starts nothing.**

## Stopping, containment and observation

These types let an owner stop its work, keep a host's exception from escaping into a thread it does not own, and
keep a fault from going unseen. `CallbackContainment` and `TaskFaultObserver` take the call that reports a fault
from the caller, so the package needs no logger and every host keeps its own log text.

### The stop gate

`StopGate<TOperation>` tracks the operations of an owner that are in flight until the owner stops. It holds the
state every such owner needs, and the owner keeps its teardown: what it awaits, releases and disposes once the
operations completed.

```csharp
private readonly object _sync = new();
private readonly StopGate<Operation> _gate;

// In the constructor: _gate = new StopGate<Operation>(_sync, owner: this);

Task StopAsync()
{
    lock (_sync)
    {
        _gate.TryStop(
            operations => Task.WhenAll(operations.Select(operation => operation.Completion)),
            out Task stop);

        return stop;
    }
}
```

- **The gate has no lock of its own.** The owner passes the lock that orders its other state, and every member
  except `Carry` throws `InvalidOperationException` unless the caller holds it, so admitting an operation,
  changing other state and checking for a stop are one atomic step.
- **`Admit` refuses an operation once the stop began.** It throws `ObjectDisposedException` that names the owner of
  the gate, as `ThrowIfStopping` does, so a caller that already acquired a resource for the operation checks earlier in the same critical
  section. `Complete` stops tracking an operation that finished.
- **`TryStop` begins the stop once and memoizes its task.** It returns `true` for the call that began the stop and
  `false` with the memoized task for every later call. The builder receives the operations in flight and runs at
  most once under the owner's lock, and no operation can be admitted after the stop began, so the list is the
  complete set to wait for.
- **A builder that returns `null` or requests a stop itself throws `InvalidOperationException`.** An exception of the
  builder reaches the caller, the gate keeps refusing operations, and a later `TryStop` returns a task that faults
  with the same exception, so a failed stop never starts a second time.

A stop waits for every operation in flight, so a stop requested from inside one of them could never complete.
`Admit` marks the asynchronous flow of the operation, and `TryStop` throws `InvalidOperationException` for a caller
whose flow carries the mark of an operation still in flight. A repeated stop throws too, because the memoized task
waits for that operation.

- **The mark follows the flow of the operation.** It reaches everything the operation starts, `Task.Run`
  included, and stays in the flow that continues the caller's asynchronous method without reaching the caller of
  that method.
- **A stop requested after the operation completed is allowed.**
- **`Carry` wraps an action for a dispatcher that does not flow the execution context.** A dispatcher that queues
  the action to a thread of its own would drop the mark, so the wrapper restores it around the action. It returns
  the action itself when the calling flow is inside no operation.

### Callback containment

`CallbackContainment` runs a host callback so that its exception goes to the `reportFault` delegate of the caller and
never escapes into the dispatcher, timer or event-handler frame that invoked it.

```csharp
bool completed = CallbackContainment.TryRun(
    () => handler(args),
    exception => logger.LogError(exception, "Handler failed."));
```

- **Every exception is contained, `OperationCanceledException` included.** A host callback is synchronous code
  with no cancellation contract. An exception of `reportFault` itself propagates.
- **`TryRun` returns whether the callback completed**, and the overload with a result returns the result through
  an `out` parameter. `RunOrDefault` returns a fallback value when the callback throws.
- **`TryCancel` cancels a `CancellationTokenSource` the same way.** Every callback registered on its token runs
  even when an earlier one throws, and `reportFault` receives the `AggregateException` that holds their exceptions.
  It returns `false` only for a disposed source, and `true` for a source that was already canceled, which runs
  nothing again.
- **A callback registered on the token can run inline on the calling thread**, so a caller that holds a lock a
  callback may need cancels after it releases the lock.

### The context of a callback

An event runs its handlers in the flow of the call that raised it. A handler then reads every `AsyncLocal` of
that call, such as the name of a caller, and what the handler sets stays in the flow after it returned. A post
to a WPF or an Avalonia dispatcher or to a `DedicatedThreadDispatcher` takes the same values to the UI thread.
`CallbackContext` runs a callback in the execution context that its owner was made in:

```csharp
private readonly CallbackContext _context = CallbackContext.Capture();

private void RaiseChanged() => _context.Run(() => Changed?.Invoke(this, EventArgs.Empty));
```

- **The owner captures the context once,** as a field of a component that lives as long as the host does. A context that
  a handler brings along would be the one of whoever opened the view that subscribed, which can be a script.
- **The callback runs at once, on the calling thread.** It keeps the synchronization context and the cultures of that
  thread. Its exception reaches the caller, so an owner that must not fail puts the call into
  `CallbackContainment.TryRun`.
- **A `ReentryMark` goes along.** It is an `AsyncLocal` for one purpose: it says which operation a call stands in, so
  the owner of the operation refuses a call that would wait for itself. The caller waits for the callback, so the mark
  of the caller holds in it. The stop gate and the runs of the undo history keep their marks this way.

### Observing a task

`TaskFaultObserver.ObserveAsync` reports the fault of a task nobody awaits to a delegate, so a fire-and-forget call
does not surface as an unobserved task exception.

```csharp
_ = TaskFaultObserver.ObserveAsync(
    RefreshAsync(),
    exception => logger.LogError(exception, "Refresh failed."));
```

- **The delegate receives the only exception of the task**, or the flattened `AggregateException` when it has
  several. `GetFault` returns the same exception, without the cancellation filter, for a caller that observes a
  task itself.
- **A task that ends by cancellation is never reported.** That covers a canceled task and one that faulted with an
  `OperationCanceledException`.
- **The delegate runs on the thread that completed the task**, or on the calling thread when the task is already
  complete. An exception of the delegate is contained, because nothing is left to receive it there.
- **The returned task completes after the delegate returned and never faults.**

### Listing the errors nobody handled

`ErrorTracker` lists the exceptions that ended without a handler and counts the repeats of one error as one entry, so a
loop that fails a hundred times a second fills one entry and not the list.

```csharp
var errors = new ErrorTracker(dispatcher: uiDispatcher);

errors.ErrorReported += (_, e) => statusBar.Show($"{e.Entry.Message} ({e.Entry.Count})");

TaskScheduler.UnobservedTaskException += (_, e) => errors.Report(e.Exception);
_ = errors.ObserveAsync(RefreshAsync());
CallbackContainment.TryRun(() => hostCallback(), errors.Report);
```

- **Two reports are one error when the whole text of their exceptions is.** The text includes the stack trace, so the
  same failure from the same line is one `ErrorEntry`, which keeps the first and the last time it came and its count.
- **The same exception instance reported twice counts once.** An exception that a dispatcher caught and that then
  faults its task reaches the tracker from two places. `Clear` forgets the instances too, so a cleared tracker lists
  an instance again.
- **The list holds a bounded number of different errors.** `ErrorTracker.DefaultMaxEntries` is the default, and an error
  past the bound counts in `UnlistedCount` and reports with `IsListed` set to `false`, and its `Entry.Count` stays 1;
  a host that logs every report keeps the rest in its log.
- **`Report` is an `Action<Exception>`.** It fits the `reportFault` parameter of `CallbackContainment` and
  `TaskFaultObserver`, and `ObserveAsync` reports the fault of a task and never a cancellation.
- **`ErrorReported` is raised outside the lock of the tracker.** It runs inline on the reporting thread, or on the
  dispatcher the tracker was given, for a first report and for each repeat. Its `ErrorReportedEventArgs` carry the entry
  and whether the list holds it.
- **A handler of `ErrorReported` that throws is contained.** Each handler runs on its own, so the fault reaches neither
  the code that reported nor the dispatcher, and the handlers after it still run. The fault is dropped and not
  reported, because `Report` is the receiver that the host wires to every place an exception ends, and the fault of a
  handler would raise the event again.

### Subscriptions

`ActionSubscription` turns an unsubscribe action into a single-shot `IDisposable`. The first `Dispose` runs the
action, from any thread, and later calls do nothing. An exception of the action propagates to that first call, and
the action does not run again.
