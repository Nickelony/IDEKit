# Nickelony.Toolkit.Windowing

**Where a window opens, how it asks for attention and the progress its taskbar button shows** for any desktop application, in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family: a plan that fits saved window bounds to the screens that exist now, a request for the attention of the user and the progress of the taskbar button.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Windowing.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Windowing)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package references no UI framework and no other package; [`Nickelony.Toolkit.Windowing.OperationTracking`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Windowing/Nickelony.Toolkit.Windowing.OperationTracking/README.md) shows the progress of an operation tracker on the button. [`Nickelony.Toolkit.Windowing.Wpf`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Windowing/Nickelony.Toolkit.Windowing.Wpf/README.md) and [`Nickelony.Toolkit.Windowing.Avalonia`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Windowing/Nickelony.Toolkit.Windowing.Avalonia/README.md) apply the plan to a `Window` and hand over its native handle.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Windowing --prerelease
```

```csharp
using Nickelony.Toolkit.Windowing;

// The bounds saved at the last close lie on a monitor that is unplugged now.
WindowFitPlan plan = WindowFitPlanner.Plan(new WindowFitRequest
{
    Bounds = saved,
    Screens = screens,            // the working area of each screen, in pixels
    MinWidth = 640,
    MinHeight = 480,
});

Apply(plan.Bounds);

using WindowAttentionHandle attention = WindowAttentionHandle.Request(new NativeWindow(hwnd, NativeWindowKind.Win32));

using TaskbarProgressHandle taskbar = TaskbarProgressHandle.Create(new NativeWindow(hwnd, NativeWindowKind.Win32));

taskbar.Set(TaskbarProgressState.Normal, 0.4);
```

## Remarks

- **The fit keeps the window reachable.** It picks the screen the bounds overlap most, or the primary screen when they lie on none, shrinks the window to the working area, never below the minimum, and moves it onto the area.
- **A request for attention is the desktop's own mark.** The taskbar button flashes on Windows, the Dock icon bounces on macOS and the window takes the urgency hint on X11, each until the request is disposed; Wayland lets an application ask for none, so the request is not in force there.
- **Progress shows on the taskbar button of Windows.** `Set` takes a state and a fraction, and `IsShown` is `false` on macOS and Linux, which show nothing yet. Create the handle after the window is shown and use it on the UI thread.
- **Every value is a pixel of the virtual desktop.** The adapter of a toolkit converts its units first.

The [windowing guide](https://github.com/Nickelony/Toolkit/blob/main/docs/WindowingGuide.md) owns the fit rules and the platform behavior.

## License

MIT © 2018-2026 Kewin Kupilas.
