# Nickelony.Toolkit.AsyncCoordination

**Coordination of asynchronous work** for any application: it decides which request is the newest, delays work
until the input settles, and marshals work to the UI thread.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.AsyncCoordination.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.AsyncCoordination)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

A type-ahead search, a live preview and a background validator start work faster than it finishes, and an
answer to an older input must never replace the answer to the newest one. This package cancels the requests that a
newer one supersedes, and it contains a failing host callback that a caller runs through `CallbackContainment`, so the
fault does not reach a dispatcher thread. It references nothing, so a host with no editor takes it as it is.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.AsyncCoordination --prerelease
```

```csharp
using Nickelony.Toolkit.AsyncCoordination.Requests;
using Nickelony.Toolkit.AsyncCoordination.Threading;

var gate = new LatestRequestGate();

// Each call supersedes the one before it; only the newest search publishes its matches.
async Task SearchAsync(string text)
{
    RequestOutcome outcome = await gate.RunAsync(
        state: text,
        computeAsync: (query, token) => FindMatchesAsync(query, token),
        canApply: (_, _) => true,
        apply: matches => ShowMatches(matches)
    );

    // Completed when the matches were shown, Superseded when a newer search began first.
}

// A dispatcher over the synchronization context of the creating thread runs the callback once the typing pauses for 200 ms.
var dispatcher = new SynchronizationContextDispatcher();
using var debouncer = new DispatcherDebouncer(TimeSpan.FromMilliseconds(200), dispatcher);

debouncer.Arm(() => _ = SearchAsync(box.Text)); // arming again within 200 ms replaces the pending callback
```

## Remarks

- **A superseded result is discarded even when its computation ignores cancellation.** The gate cancels the
  token of the older request, and it also checks that the request is still the newest before it publishes.
- **The continuation resumes on the captured synchronization context.** A UI host therefore publishes on its
  own thread, and blocking on the returned task can deadlock. Pass `continueOnCapturedContext: false` to
  resume on the thread pool.
- **`KeyedSingleFlightGate` runs the work of a key once.** Callers that ask while it runs share one result, and the work is canceled only when the last of them leaves.
- **`ErrorTracker` counts the repeats of an unhandled error as one entry.** `Report` fits the `reportFault` of `CallbackContainment` and `TaskFaultObserver`.
- **`CallbackContext` runs a callback in the execution context of its owner.** A handler then reads no `AsyncLocal` of
  whoever caused the event, such as the name of a caller, and leaves nothing in that flow.
- **`RequestLifetime` gives one owner a gate and a disposal flag.** A request that starts after disposal
  reports `Canceled` and runs no delegate. `KeyedLatestRequestGate<TKey>` applies the same rule per key.
- **`SynchronizationContextDispatcher` is the `IUiDispatcher` of a thread that has a synchronization
  context.** Create it on a Windows Forms thread, a console thread with a pump, or a test thread, and the
  dispatcher thread is that thread.
- **`SynchronizationContextDispatcher` refuses a thread with no context** or with only the base
  `SynchronizationContext` type, which posts to the thread pool.
- **`DedicatedThreadDispatcher` owns a thread for a host that has none to marshal to.** A console host or a test
  creates it, passes it to the component that wants an `IUiDispatcher`, and disposes it to stop the thread after the
  work queued before the call runs. The work runs in the execution context of the code that queued it.
- **`ImmediateProgress<T>` reports on the calling thread.** `Progress<T>` posts each report, so reports can reorder and
  arrive after the operation ends; this type calls its handler before `Report` returns, in order.
- **`DispatchedProgress<T>` reports on the UI thread.** It posts each report to an `IUiDispatcher`, so the handler runs on the dispatcher thread after `Report` returns, in the order of the reports.
- **`KeyedTurnGate<TKey>` serializes work on one key.** A read-modify-write of one file takes a turn on its path, in the order the callers arrived, while other paths run side by side.
- **`CrossProcessGate` is the turn between processes.** A named mutex, with a name built from a folder path, that a killed holder gives back.
- **A WPF or Avalonia host takes its dispatcher from an adapter package.** It takes `UiDispatcher` from
  `Nickelony.Toolkit.AsyncCoordination.Wpf` or `Nickelony.Toolkit.AsyncCoordination.Avalonia`, and any other host
  implements `IUiDispatcher` over its scheduler. `DispatcherDebouncer` calls `Schedule` and nothing else.
- **A callback that `Post` or `Schedule` runs is not contained.** An exception it throws reaches the unhandled-exception
  path of the dispatcher, and the caller never sees it. The remarks of `IUiDispatcher` describe what a shut-down
  dispatcher does with each call, and those of `UiDispatcherPriority` give the order of queued work.

See the [guide](https://github.com/Nickelony/Toolkit/blob/main/docs/AsyncCoordinationGuide.md) for the request
rules and for stopping, containment and observation, and the [namespaces
page](https://github.com/Nickelony/Toolkit/blob/main/docs/ArchitectureNamespacesGuide.md#one-home-for-a-rule) for why
the package stands alone.

## License

MIT © 2018-2026 Kewin Kupilas.
