# Nickelony.Toolkit.AsyncCoordination.Wpf

**The WPF adapter for the UI-dispatcher contract** of
[`Nickelony.Toolkit.AsyncCoordination`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/AsyncCoordination/Nickelony.Toolkit.AsyncCoordination/README.md):
it wraps a WPF `Dispatcher` as an `IUiDispatcher`, so a package that takes one runs its callbacks on the UI thread of
a host with no code editor.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.AsyncCoordination.Wpf.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.AsyncCoordination.Wpf)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It depends on `Nickelony.Toolkit.AsyncCoordination` and WPF and targets `net8.0-windows`.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.AsyncCoordination.Wpf --prerelease
```

A WPF host creates the adapter on its UI thread and hands it to the packages that marshal to that thread, such as the
command runner:

```csharp
using Nickelony.Toolkit.AsyncCoordination.Wpf;
using Nickelony.Toolkit.Commands;

// The catalog is built as in the Nickelony.Toolkit.Commands readme.
var runner = new CommandRunner(catalog, new CommandRunnerOptions { Dispatcher = UiDispatcher.FromCurrent() });
```

## Remarks

- **`FromCurrent` adapts the dispatcher of the calling thread.** Call it on the UI thread, or pass the dispatcher of
  that thread to `From` from any thread. On a thread-pool thread that owns no dispatcher it throws
  `InvalidOperationException`, because a dispatcher created there would never be pumped.
- **`Invoke` and `InvokeAsync` run inline when the caller is already on the dispatcher thread** and marshal from any
  other thread. `Post` and `Schedule` never block the caller, and `Schedule` fires once on the dispatcher thread after the delay.
- **`InvokeAsync` takes a token.** One that is canceled before the callback runs skips it and cancels the task, and
  `InvokeAsync<TResult>` returns the value of the callback.
- **`Post` maps the neutral priorities to the WPF ones**, so queued callbacks run in the order of their priority.
- **The editor bindings use this adapter.** A host that takes `Nickelony.CodeKit.LanguageFeatures.Wpf` gets it through
  that package.

See the [guide](https://github.com/Nickelony/Toolkit/blob/main/docs/AsyncCoordinationGuide.md) for the contract.

## License

MIT © 2018-2026 Kewin Kupilas.
