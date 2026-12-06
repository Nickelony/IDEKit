# Nickelony.Toolkit.Windowing.Avalonia

**The Avalonia adapter of the windowing package:** it fits a `Window` to the screens that exist now, reads its bounds in the pixels of the virtual desktop, asks for the attention of the user on Windows, macOS and X11, and shows progress on its taskbar button on Windows.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Windowing.Avalonia.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Windowing.Avalonia)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It depends on [`Nickelony.Toolkit.Windowing`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Windowing/Nickelony.Toolkit.Windowing/README.md) and Avalonia and targets `net8.0`.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Windowing.Avalonia --prerelease
```

```csharp
using Nickelony.Toolkit.Windowing.Avalonia;

window.WindowStartupLocation = WindowStartupLocation.Manual;
window.FitToScreens(settings.MainWindowBounds);     // before Show

// when the window closes
settings.MainWindowBounds = window.GetBounds();

// when a long task ends in a window that is in the background
using var attention = window.RequestAttention();    // bounces, flashes or marks the window until it is in front

// while a long task runs
using var progress = window.CreateTaskbarProgress();
progress.Set(TaskbarProgressState.Normal, 0.4);
```

## Remarks

- **`GetBounds` and `FitToScreens` speak pixels of the virtual desktop.** The adapter multiplies the sizes of Avalonia, which are device-independent, by the desktop scaling of the window.
- **A window without a native handle asks for nothing.** The headless platform and a window that is not shown yet have none, and `RequestAttention` and `CreateTaskbarProgress` then return a handle that is not in force.
- **A window that is maximized or minimized returns the bounds it had in the normal state.** Avalonia reports no restore bounds, so the adapter remembers them; the windowing guide says what it remembers.
- **A dialog centers over its real owner.** `TryCenterOverOwner` uses the frame of the owner as it is on screen, which is that of the screen for a maximized owner, once the size of the dialog is final.
- **`AttachCloseGate` holds a window open for an asynchronous question.** The first close is canceled, the question and the stop are awaited, and the window closes again; the windowing guide has the rules.
- **The state of the window stays with the host.** The host sets `WindowState` after the fit.

See the [windowing guide](https://github.com/Nickelony/Toolkit/blob/main/docs/WindowingGuide.md) for the fit rules.

## License

MIT © 2018-2026 Kewin Kupilas.
