# Windowing guide

`Nickelony.Toolkit.Windowing` decides where a window opens and asks the desktop for the attention of the user. A
window saved on a monitor that is unplugged still opens where the user can reach it, and a long task that ends in a
background window flashes its taskbar button, bounces its Dock icon or marks it urgent. This guide owns the fit rules
and the platform behavior of the request for attention. `Nickelony.Toolkit.Windowing.Wpf` and
`Nickelony.Toolkit.Windowing.Avalonia` apply both to a `Window`.

The core package references no UI framework and no other package. A toolkit needs a UI framework to read the bounds
of its window, to list its screens and to give a native handle, so the two adapters are packages of their own and a
host takes the one for its toolkit.

## Example

```csharp
using Nickelony.Toolkit.Windowing.Wpf;   // or Nickelony.Toolkit.Windowing.Avalonia

window.WindowStartupLocation = WindowStartupLocation.Manual;
WindowFitPlan plan = window.FitToScreens(settings.MainWindowBounds);   // before Show

// when the window closes
settings.MainWindowBounds = window.GetBounds();

// when a long task ends in a window that is in the background
using WindowAttentionHandle attention = window.RequestAttention();
```

A host with another toolkit calls `WindowFitPlanner.Plan` with the screens and the bounds it reads itself, and
`WindowAttentionHandle.Request` with the native handle.

The floating areas of the editor layout keep their place as `WindowBounds` too, so a layout that is saved and restored
reopens each window through the same fit (see the [document views guide](DocumentViewsGuide.md#tabs-and-editor-groups)).

## Fitting bounds to the screens

`WindowFitPlanner.Plan` takes a `WindowFitRequest` and answers a `WindowFitPlan`. Every value is a pixel of the
virtual desktop: `WindowBounds` holds the position and size of a window frame, and a `ScreenDescriptor` holds the
working area of a screen, which leaves out the taskbar and the menu bar.

| Step | Rule |
| --- | --- |
| Pick the screen | The screen whose working area the wanted bounds overlap most. Bounds that lie on no screen use the screen under their top-left corner, and then the primary screen, and then the first one. |
| Fit the size | The window shrinks to the working area and never below `MinimumWidth` and `MinimumHeight`, so a minimum larger than the area wins. |
| Fit the position | The frame moves onto the working area. A window larger than the area starts at the top-left corner of the area, so its title bar can be reached. |
| Center over an owner | With `CenterOver` the window centers over those bounds first, and the screen is the one the owner overlaps most. |

- **The plan says whether it changed anything.** `WasAdjusted` is `true` when the bounds differ from the wanted ones, so a
  host can skip a move that is none.
- **The fit does not touch the window state.** A host that saved a maximized window stores the bounds it returns to,
  fits them, and then maximizes the window.
- **A request lists at least one screen.** `Plan` throws `ArgumentException` otherwise, because a desktop with no
  screen has nowhere to fit to.

## The adapters

| | WPF | Avalonia |
| --- | --- | --- |
| `GetBounds` | The rectangle of the window in pixels; the bounds a maximized or minimized window returns to | The position and the frame in pixels, multiplied by the desktop scaling; a window that is not in the normal state returns the bounds the adapter remembers |
| `FitToScreens` | Lists the monitors, fits, and sets the pixels of the window | Lists the screens, fits, and sets the position and the size in device-independent units |
| `GetNativeWindow` | The `HWND`, created without showing the window | The handle the platform gives, in the window system of its descriptor |
| Minimum size | The `MinWidth` and `MinHeight` of the window | The same |

- **A WPF host declares per-monitor DPI awareness.** Its application manifest does, and the pixels then match the
  monitors. Another process reads and writes the scaled coordinates of Windows consistently, so the window still stays
  on a monitor.
- **A fit before `Show` needs a manual start location.** Both adapters set the position and the size without showing
  the window, and a start location other than `Manual` would center the window afterwards.
- **An Avalonia window that is not shown has no frame yet.** The size it gets is the size of the client area, and the
  next `GetBounds` reads the frame.
- **An Avalonia window remembers the bounds it had in the normal state.** Avalonia reports no restore bounds, so
  `GetBounds` keeps what it read while the window was normal and what `FitToScreens` set, and returns that while the
  window is maximized, minimized or full screen. A window that is first read maximized returns its current frame.

## Asking for attention

`WindowAttentionHandle.Request` marks a window as one that wants the attention of the user, each way the desktop has,
until the request is disposed:

| Window system | The mark | It ends |
| --- | --- | --- |
| Windows (`NativeWindowKind.Win32`) | The caption and the taskbar button flash | When the window comes to the front, or on disposal |
| macOS (`Cocoa`) | The Dock icon bounces until the application is active | When the application is active, or on disposal |
| X11 (`X11`) | The window takes the urgency hint | On disposal |

- **Wayland and an unknown window system get no mark.** The desktop lets an application ask for none, so
  `IsInForce` is `false` and disposing the request does nothing.
- **A library or entry point that is missing is not an error.** The request is not in force and the host goes on.
- **The request runs on the UI thread.** AppKit calls only from the main thread, so the host requests and disposes on
  the thread of its user interface.
- **Disposing is safe to repeat.** The request is taken back once.

## Which processes hold a file

A move or a delete that Windows refuses names no process. `FileHolderLocator.Find` in `Nickelony.Toolkit.AtomicFiles`
lists the processes that hold a file or a folder, as the [atomic files guide](AtomicFilesGuide.md#who-holds-a-file)
says, so a host tells the user which program to close.
