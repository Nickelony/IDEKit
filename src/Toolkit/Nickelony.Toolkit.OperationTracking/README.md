# Nickelony.Toolkit.OperationTracking

**Progress of the operations an application runs** for any application, in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family: a tracker, an operation handle with a progress value and a cancel request, and a change event marshaled to the UI thread.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.OperationTracking.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.OperationTracking)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package has no UI dependency. `CommandRunnerOptions.OperationTracker` of [`Nickelony.Toolkit.Commands`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Commands/Nickelony.Toolkit.Commands/README.md) shows each command run as an operation.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.OperationTracking --prerelease
```

```csharp
using Nickelony.Toolkit.OperationTracking;

var tracker = new OperationTracker(dispatcher);

tracker.OperationChanged += (_, e) => statusBar.Show(e.Operation);

using OperationHandle import = tracker.Begin("Import the map", isCancelable: true);

import.Report(0.5, "Reading rooms");
import.Complete();
```

## Remarks

- **A cancel request only asks.** `tracker.RequestCancel(id)` cancels `handle.Token`, and the operation ends when its code calls `Cancel`.
- **The first end wins.** `Complete`, `Fail`, `Cancel` and `Dispose` end a running operation once.
- **The events keep the order of the changes.** With a dispatcher they are posted to its thread.

The [operation tracking guide](https://github.com/Nickelony/Toolkit/blob/main/docs/OperationTrackingGuide.md) owns the states, the handle and the change event.

## License

MIT © 2018-2026 Kewin Kupilas.
