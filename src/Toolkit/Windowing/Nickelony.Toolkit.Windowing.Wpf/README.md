# Nickelony.Toolkit.Windowing.Wpf

**The WPF adapter of the windowing package:** it fits a `Window` to the monitors that exist now, reads its bounds in the pixels of the virtual desktop, flashes its taskbar button to ask for the attention of the user, and shows progress on that button.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Windowing.Wpf.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Windowing.Wpf)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It depends on [`Nickelony.Toolkit.Windowing`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Windowing/Nickelony.Toolkit.Windowing/README.md) and WPF and targets `net8.0-windows`.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Windowing.Wpf --prerelease
```

```csharp
using Nickelony.Toolkit.Windowing.Wpf;

window.WindowStartupLocation = WindowStartupLocation.Manual;
window.FitToScreens(settings.MainWindowBounds);     // before Show

// when the window closes
settings.MainWindowBounds = window.GetBounds();

// when a long task ends in a window that is in the background
using var attention = window.RequestAttention();    // flashes until the window comes to the front

// while a long task runs
using var progress = window.CreateTaskbarProgress();
progress.Set(TaskbarProgressState.Normal, 0.4);
```

## Remarks

- **`GetBounds` and `FitToScreens` speak pixels of the virtual desktop.** A process that is per-monitor DPI aware reads the real pixels of each monitor, and any other process reads the scaled coordinates of Windows consistently.
- **A dialog centers over its real owner.** `TryCenterOverOwner` centers the frame that the user sees of the dialog on the frame of the visible owner on screen, which is the part of its screen that a maximized owner fills, and a native owner such as a WinForms form counts as well as a WPF one, which `SetOwner` names. `TryCenterOnCursorScreen` centers on the working area under the mouse cursor, and `TryCenterOnOwnerScreen` on the working area of the screen of the visible owner, where WPF centers a `CenterScreen` window that has an owner. All three measure in pixels of the virtual desktop and center again when Windows resizes the dialog on its way to a monitor of another scale.
- **`AttachCloseGate` holds a window open for an asynchronous question.** The first close is canceled, the question and the stop are awaited, and the window closes again; the windowing guide has the rules.
- **The state of the window stays with the host.** A maximized or minimized window reports the bounds it returns to, and the host sets `WindowState` after the fit.
- **A fit before `Show` needs a manual start location.** The extensions create the handle of the window without showing it.

See the [windowing guide](https://github.com/Nickelony/Toolkit/blob/main/docs/WindowingGuide.md) for the fit rules.

## License

MIT © 2018-2026 Kewin Kupilas.
