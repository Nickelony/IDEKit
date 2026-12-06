# Nickelony.Toolkit.AsyncCoordination.Avalonia

**The Avalonia adapter for the UI-dispatcher contract** of
[`Nickelony.Toolkit.AsyncCoordination`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/AsyncCoordination/Nickelony.Toolkit.AsyncCoordination/README.md):
it wraps an Avalonia `Dispatcher` as an `IUiDispatcher`, so a package that takes one runs its callbacks on the UI
thread of a host with no code editor.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.AsyncCoordination.Avalonia.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.AsyncCoordination.Avalonia)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It depends on `Nickelony.Toolkit.AsyncCoordination` and `Avalonia` and targets `net8.0`, unlike the Windows-only
`Nickelony.Toolkit.AsyncCoordination.Wpf` sibling.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.AsyncCoordination.Avalonia --prerelease
```

An Avalonia host creates the adapter and hands it to the packages that marshal to the UI thread, such as the command
runner:

```csharp
using Nickelony.Toolkit.AsyncCoordination.Avalonia;
using Nickelony.Toolkit.Commands;

// The catalog is built as in the Nickelony.Toolkit.Commands readme.
var runner = new CommandRunner(catalog, new CommandRunnerOptions { Dispatcher = UiDispatcher.FromCurrent() });
```

## Remarks

- **`FromCurrent` adapts the UI thread of the application**, which Avalonia names `Dispatcher.UIThread`, whichever
  thread calls it. `From` adapts any other Avalonia dispatcher.
- **`Invoke` and `InvokeAsync` run inline when the caller is already on the dispatcher thread** and marshal from any
  other thread. `Post` and `Schedule` never block the caller, and `Schedule` fires once on the dispatcher thread after the delay.
- **`InvokeAsync` takes a token.** One that is canceled before the callback runs skips it and cancels the task, and
  `InvokeAsync<TResult>` returns the value of the callback.
- **`Post` maps the neutral priorities to the Avalonia ones**, so queued callbacks run in the order of their priority.
- **The editor bindings use this adapter.** A host that takes `Nickelony.CodeKit.LanguageFeatures.Avalonia` gets it
  through that package.

See the [guide](https://github.com/Nickelony/Toolkit/blob/main/docs/AsyncCoordinationGuide.md) for the contract.

## License

MIT © 2018-2026 Kewin Kupilas.
