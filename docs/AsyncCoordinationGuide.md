# Async coordination guide

`Nickelony.Toolkit.AsyncCoordination` keeps asynchronous work consistent for any application, with no editor and
no other package. This guide covers the rules of the latest-request gates. The debouncer, the stop gate, the
callback containment and the UI-dispatcher contract document themselves.

The package adapts no UI toolkit. `Nickelony.Toolkit.AsyncCoordination.Wpf` and `Nickelony.Toolkit.AsyncCoordination.Avalonia`
each hold one `UiDispatcher`, which wraps the `Dispatcher` of its toolkit as an `IUiDispatcher`: `FromCurrent()` for the
UI thread of the caller, and `From(dispatcher)` for a given one. A host with no code editor passes it to the
packages that marshal to its UI thread, such as `CommandRunnerOptions.Dispatcher`.

A thread with a synchronization context but no such dispatcher, such as a Windows Forms thread, a console thread
with a pump or a test thread, uses `SynchronizationContextDispatcher` from this package. Create it on that thread
with `new SynchronizationContextDispatcher()`: the creating thread is the dispatcher thread, `Post` and
`Schedule` return to it through its context, and a time provider passed to the constructor drives the delay of
`Schedule`.

`Invoke` from another thread posts to the context and waits, so it runs on the dispatcher thread whether or not the
context overrides `Send`. `InvokeAsync` posts to the context and returns a task that completes after the callback ran.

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
- `RunIfAsync` takes an admission predicate that runs under the gate's lock, so an owner can refuse a
  run atomically with its own state, such as a disposal flag. A refused run reports `Canceled`, calls no
  delegate, and leaves the outstanding request alone.
- A host that awaits its own work begins a request with `Begin`, then publishes only while `IsCurrent`
  or `CanPublish` accepts the handle; `CanPublish` also rejects a handle whose token a newer request or
  `CancelPendingRequest` canceled.
- Cancellation-source ownership belongs to the gate on both paths. A run's source is canceled
  on supersede and by `CancelPendingRequest`, and it is disposed when the run completes. A host-driven
  request's source is canceled on supersede and by `CancelPendingRequest`, and it is never disposed.
- The host holds only the token of a host-driven request and may still register on it after the request is
  superseded, so disposing its source at supersede time would break those registrations.

`RequestLifetime` is the owner-side wrapper of one gate for a controller. It admits a request only while the owner is
alive, applies the result only while the owner is alive, counts the generations that a controller checks in the step
it dispatches to its thread, and holds the token that disposal cancels.

A request that the owner or a newer request canceled reports `Canceled` or `Superseded`. A request that its compute
delegate canceled by itself while it is still the newest reports `Canceled` too, so a controller tells a cancellation
that it asked for from one that it did not by the state it holds, not by the outcome alone.

`KeyedLatestRequestGate<TKey>` applies the same rule per key. A comparer given to the constructor decides which
keys share a request, and `Begin` returns a lease whose token a newer request for the key, `Cancel` or the caller's
token cancels, so a host awaits its work inside `using` and releases the lease when the request settles.
`CancelAll` closes the gate: a request that begins afterwards gets an already canceled lease. Closing never
waits for a request in flight.
