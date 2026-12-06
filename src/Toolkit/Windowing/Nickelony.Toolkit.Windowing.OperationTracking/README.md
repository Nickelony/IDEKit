# Nickelony.Toolkit.Windowing.OperationTracking

**The progress of the running operations on the taskbar button of a window**, in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family: it mirrors an operation tracker onto the progress that `Nickelony.Toolkit.Windowing` shows.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Windowing.OperationTracking.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Windowing.OperationTracking)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package references no UI framework. It takes [`Nickelony.Toolkit.OperationTracking`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Nickelony.Toolkit.OperationTracking/README.md) for the tracker and [`Nickelony.Toolkit.Windowing`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Windowing/Nickelony.Toolkit.Windowing/README.md) for the taskbar button.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Windowing.OperationTracking --prerelease
```

```csharp
using Nickelony.Toolkit.Windowing.OperationTracking;
using Nickelony.Toolkit.Windowing.Wpf;   // or Nickelony.Toolkit.Windowing.Avalonia

// after the window is shown
using TaskbarProgressHandle taskbar = window.CreateTaskbarProgress();
using var synchronizer = new TaskbarProgressSynchronizer(tracker, taskbar, dispatcher);

using OperationHandle import = tracker.Begin("Import the map");

import.Report(0.5);     // the button shows half a bar
import.Complete();      // and then no progress
```

## Remarks

- **The button shows the mean of the known fractions.** Operations that report no fraction do not count, and the button shows the indeterminate bar while operations run and none reports one.
- **A failed or canceled operation leaves no mark.** The button clears when the last running operation ends, whatever the outcome.
- **The caller owns the taskbar handle.** Dispose it after the synchronizer; disposing the synchronizer clears the progress and never disposes the handle.
- **Changes that arrive together share one update.** Create and dispose the synchronizer on the UI thread, with the dispatcher of that thread.

The [windowing guide](https://github.com/Nickelony/Toolkit/blob/main/docs/WindowingGuide.md#showing-progress-on-the-taskbar) owns the states and the rule for several operations.

## License

MIT © 2018-2026 Kewin Kupilas.
