# Nickelony.Toolkit.AsyncCoordination

**Coordination of asynchronous work** for any application: latest-wins request gates, a debouncer, a stop
gate, the containment of host callbacks, the observation of a task nobody awaits, and a UI-dispatcher contract
with an implementation over a synchronization context.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.AsyncCoordination.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.AsyncCoordination)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

A type-ahead search, a live preview and a background validator start work faster than it finishes, and an
answer to an older input must never replace the answer to the newest one. This package decides which request
is the newest, cancels the rest, delays work until the input settles, and contains a failing host callback that a
caller runs through `CallbackContainment`, so the fault does not reach a dispatcher thread. It references nothing, so a
host with no editor takes it as it is.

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
- **`RequestLifetime` gives one owner a gate and a disposal flag.** A request that starts after disposal
  reports `Canceled` and runs no delegate. `KeyedLatestRequestGate<TKey>` applies the same rule per key.
- **`SynchronizationContextDispatcher` is the `IUiDispatcher` of a thread that has a synchronization
  context.** Create it on a Windows Forms thread, a console thread with a pump, or a test thread, and the
  dispatcher thread is that thread.
- **`SynchronizationContextDispatcher` refuses a thread with no context** or with only the base
  `SynchronizationContext` type, which posts to the thread pool.
- **A WPF or Avalonia host takes its dispatcher from an adapter package.** It takes `UiDispatcher` from
  `Nickelony.Toolkit.AsyncCoordination.Wpf` or `Nickelony.Toolkit.AsyncCoordination.Avalonia`, and any other host
  implements `IUiDispatcher` over its scheduler. `DispatcherDebouncer` calls `Schedule` and nothing else.
- **A callback that `Post` or `Schedule` runs is not contained.** An exception it throws reaches the unhandled-exception
  path of the dispatcher, such as `Dispatcher.UnhandledException` in WPF, and the caller never sees it.
- **`UiDispatcherPriority` orders its members from the highest to the lowest priority** as `Normal`, `Render`,
  `Background` and `ContextIdle`, which is not the order of their values. A dispatcher over one queue ignores it.

See the [guide](https://github.com/Nickelony/Toolkit/blob/main/docs/AsyncCoordinationGuide.md) for the request
rules and for stopping, containment and observation, and the [architecture
guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ArchitectureGuide.md#one-home-for-a-rule) for why
the package stands alone.

## License

MIT © 2026 Kewin Kupilas.
