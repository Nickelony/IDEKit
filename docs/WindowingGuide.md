# Windowing guide

`Nickelony.Toolkit.Windowing` decides where a window opens, asks the desktop for the attention of the user and
shows progress on the taskbar button. A window saved on a monitor that is unplugged still opens where the user
can reach it.

A long task that ends in a background window requests attention in the way its platform supports: its taskbar
button flashes on Windows, its Dock icon bounces on macOS, and its window is marked urgent on X11. A running
task shows how far it has got on the taskbar button. This guide owns the fit rules and the platform behavior
of the request for attention and of the progress. `Nickelony.Toolkit.Windowing.Wpf` and
`Nickelony.Toolkit.Windowing.Avalonia` apply them to a `Window`.

The core package references no UI framework and no other package. A UI framework supplies the bounds of a
window, its screens and its native handle, so each adapter is a package of its own, and a host takes the
adapter for its framework.

## Example

```csharp
using Nickelony.Toolkit.Windowing.Wpf;   // or Nickelony.Toolkit.Windowing.Avalonia

window.WindowStartupLocation = WindowStartupLocation.Manual;
WindowFitPlan plan = window.FitToScreens(settings.MainWindowBounds);   // before Show

// when the window closes
settings.MainWindowBounds = window.GetBounds();

// when a long task ends in a window that is in the background
using WindowAttentionHandle attention = window.RequestAttention();

// while a long task runs, after the window is shown
using TaskbarProgressHandle progress = window.CreateTaskbarProgress();

progress.Set(TaskbarProgressState.Normal, 0.4);
```

A host with another toolkit calls `WindowFitPlanner.Plan` with the screens and the bounds it reads itself, and
`WindowAttentionHandle.Request` and `TaskbarProgressHandle.Create` with the native handle.

The floating areas of the editor layout keep their place as `WindowBounds` too, so a layout that is saved and restored
reopens each window through the same fit (see the [document views tabs
guide](EditorGroupsGuide.md#tabs-and-editor-groups)).

## Fitting bounds to the screens

`WindowFitPlanner.Plan` takes a `WindowFitRequest` and answers a `WindowFitPlan`. Every value is a pixel of the
virtual desktop: `WindowBounds` holds the position and size of a window frame, and a `ScreenDescriptor` holds the
working area of a screen, which leaves out the taskbar and the menu bar.

| Step | Rule |
| --- | --- |
| Pick the screen | The screen whose working area the wanted bounds overlap most. Bounds that lie on no screen use the screen under their top-left corner, and then the primary screen, and then the first one. |
| Fit the size | The window shrinks to the working area and never below `MinWidth` and `MinHeight`, so a minimum larger than the area wins. |
| Fit the position | The frame moves onto the working area. A window larger than the area starts at the top-left corner of the area, so its title bar can be reached. |
| Center over an owner | With `CenterOver` the window centers over those bounds first, and the screen is the one the owner overlaps most. |

- **The plan says whether it changed anything.** `WasAdjusted` is `true` when the bounds differ from the
  wanted ones, so a host that applies the plan itself, as one with another toolkit does, can skip the move when nothing
  changed. `FitToScreens` of an adapter has already moved the window when it returns, and its plan tells what it did.
  `ScreenIndex` counts the screens of the request, so for the Avalonia extension it is the position in
  `window.Screens.All`, and for the WPF extension it is the order in which Windows lists the monitors, which the package
  does not expose, so a WPF host reads `Bounds` and `WasAdjusted`.
- **The fit does not touch the window state.** A host that saved a maximized window stores the bounds it returns to,
  fits them, and then maximizes the window.
- **A request lists at least one screen.** `Plan` throws `ArgumentException` otherwise, because there is no
  screen to fit the window to.

## The adapters

| | WPF | Avalonia |
| --- | --- | --- |
| `GetBounds` | The rectangle of the window in pixels, creating the native handle of a window that has none; the bounds a maximized or minimized window returns to | The position and the frame in pixels, multiplied by the desktop scaling; a window that is not in the normal state returns the bounds the adapter remembers |
| `FitToScreens` | Lists the monitors, fits, and sets the pixels of the window, creating its native handle when it has none | Lists the screens, fits, and sets the position and the size in device-independent units |
| `EnsureNativeWindow` (WPF), `GetNativeWindow` (Avalonia) | The `HWND`, created without showing the window | The handle the platform gives, in the window system of its descriptor, or `null` when the window has none yet |
| `GetOwnerBounds` | The frame that the user sees of a visible, unminimized owner that is a WPF or a native window, without the invisible resize borders of its rectangle | The frame of an owner that is a visible, unminimized `Window` |
| `TryCenterOverOwner` | Fits the frame of the window centered over those bounds, again when Windows resizes it on its way to a monitor of another scale, and returns `false` when there is no usable owner | The same, without the frame and the second pass |
| `TryCenterOnCursorScreen`, `SetOwner`, `GetVisibleOwner` | The work area under the mouse cursor, a native `HWND` as the owner, and the visible owner as a native window | None: Avalonia has no cursor position and no foreign owner |
| `TryCenterOnOwnerScreen` | The work area of the screen of the visible owner, a minimized owner included | None yet: the Avalonia modal window does not center again once it has its size, so nothing calls such a member; it can be added later without a break |
| Minimum size | The `MinWidth` and `MinHeight` of the window, converted from device-independent units to pixels | The same |

- **A WPF host declares per-monitor DPI awareness** in its application manifest, and then the pixels match the
  monitors. A process that is not per-monitor DPI aware gets the scaled coordinates of Windows, which stay
  consistent, so the window still stays on a monitor.
- **`TryCenterOverOwner` centers with the final size of the window.** `CenterOwner` of the start location centers with the
  size the window has before it is shown, and a window that learns its size on screen calls `TryCenterOverOwner` once it
  has it. The frame of a maximized owner is the part of its screen that it fills, not the bounds it returns to, and a
  minimized or hidden owner gives none, so the call returns `false` and the window stays where it is. The work is done in
  pixels of the virtual desktop, so an owner on a monitor of another scale than the window needs no conversion. A WPF call
  reads and moves in physical pixels whatever the DPI awareness of the process, for as long as it runs, and the pass that the
  window needs after Windows resized it on its way to another scale is part of the same call.
- **A fit before `Show` needs a manual start location.** The adapters set the position and the size without showing
  the window, and a start location other than `Manual` would center the window afterwards.
- **An Avalonia window that is not shown has no frame yet.** The size it gets is the size of the client area, and the
  next `GetBounds` reads the frame.
- **An Avalonia window remembers its normal bounds.** Avalonia reports no restore bounds, so the first
  `GetBounds` or `FitToScreens` call starts to follow the position and the size while the window is normal.
- **`GetBounds` returns the followed bounds in the other states.** While the window is maximized, minimized or
  full screen, `GetBounds` returns what it followed, and a window that is first read maximized returns its
  current frame.

## Holding a window open for a question

`WindowCloseGate` lets a window close only after an asynchronous question and an asynchronous stop, such as a review of
unsaved documents followed by the end of the sessions the window hosts. `AttachCloseGate` of each adapter hooks it to the
closing event of a window, as an extension of `WindowCloseGateExtensions`. A `WindowCloseReason` tells the gate a close of the
user from the end of the system session.

```csharp
WindowCloseGate gate = window.AttachCloseGate(
    confirmAsync: ReviewUnsavedWorkAsync,   // false keeps the window open
    stopAsync: StopSessionsAsync,
    isDirty: () => documents.Any(document => document.IsDirty));
```

- **The first close is canceled.** The gate awaits the question without a nested message pump, runs the stop when the
  question was agreed, and closes the window again from a posted action, because a close that starts inside the first
  close is undone by its cancellation.
- **`WindowCloseGateHooks` holds the delegates of one window.** The adapters fill it from the arguments of `AttachCloseGate`; a
  host with another UI framework builds it with its own `Post` and `Close` and calls `WindowCloseGate.Intercept` from its
  closing handler, and cancels the close when `Intercept` returns `true`: the gate intercepted it. `false` means the window
  closes now. The adapters leave a close that an earlier handler already canceled alone. Every hook runs on the UI thread, and
  the gate never runs two questions at once.
- **A refusal ends that close.** The window stays open and the next close asks again; `IsClosing` is `false` again.
- **The end of the system session skips the question when nothing is unsaved.** The system does not wait for an
  asynchronous question, so `isDirty` returning `false` lets the window close at once; with unsaved changes, or
  without an `isDirty`, the gate still asks, and the window stays open until the user answers. A WPF application closes
  its windows at the end of the session whatever their closing handlers say, so the WPF adapter cancels the end of the
  session itself while the question is open, and the user ends the session again afterwards. The WPF
  adapter watches the end of the session only when a WPF `Application` exists when the gate is attached; a window hosted
  without one, for example in a WinForms application, gets no session-end handling from the gate.
- **A session end that skipped the question does not latch the gate.** Another handler can still cancel that session end.
  The closes that the real end of the session raises pass while `isDirty` answers `false`, and a later close of a
  window that turned dirty asks the question. `IsStopped` and `IsClosing` stay `false` until a question or a stop
  really runs.
- **A fault is a refusal or a finished stop.** A question that throws keeps the window open and a stop that throws counts as
  done, an `isDirty` that throws counts as dirty, and all of them go to `reportFault`, as does a failure to post or to
  run the final close.
- **An agreed question leaves the gate busy.** After `ConfirmAsync` answers `true`, the gate cancels every later close
  until `StopAsync` ran, and `IsClosing` stays `true` meanwhile. Only the end of the session with nothing unsaved still
  closes the window at once.
- **A close that the application starts uses the gate directly.** A restart calls `ConfirmAsync`, `StopAsync` and then
  `Finish`, which closes the window without asking again.
- **Call it from the UI thread.** The gate holds no lock.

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
- **`IsInForce` means the request was made.** On Windows the answer of the flash call says nothing about the call itself, so
  `true` does not tell that the desktop took the request.
- **A library or entry point that is missing is not an error.** The request is not in force and the host goes on.
- **The request runs on the UI thread.** AppKit calls only from the main thread, so the host requests and disposes on
  the thread of its user interface.
- **Disposing is safe to repeat.** The request is taken back once.

## Showing progress on the taskbar

`TaskbarProgressHandle.Set` takes a `TaskbarProgressState` and a fraction, and the taskbar button of the window shows
them until the handle is disposed:

| State | The button shows |
| --- | --- |
| `None` | No progress. |
| `Indeterminate` | A bar that runs on while the amount of work is unknown. |
| `Normal` | The fraction done as a bar in the normal color. |
| `Error` | The fraction done in the error color, for work that failed. |
| `Paused` | The fraction done in the paused color, for work that waits. |

- **Windows shows the progress through the taskbar list of the shell.** macOS and the desktops of Linux show nothing
  yet, so `IsShown` is `false` there, and `Set` does nothing.
- **A fraction is clamped to the range from 0 to 1.** A value that is not a number counts as 0, and `None` and
  `Indeterminate` ignore the fraction.
- **Create the handle after the window is shown.** The shell ignores a call made before the taskbar button exists.
- **The handle runs on the UI thread.** The taskbar list of the shell is a single-threaded object.
- **Disposing clears the progress.** A handle that is disposed throws `ObjectDisposedException` from `Set`.

### The operations of a tracker

`Nickelony.Toolkit.Windowing.OperationTracking` mirrors an `OperationTracker` of
[`Nickelony.Toolkit.OperationTracking`](OperationTrackingGuide.md) onto the handle, so a host writes no code for the common case:

```csharp
using var synchronizer = new TaskbarProgressSynchronizer(tracker, progress, dispatcher);
```

| The tracker runs | The button shows |
| --- | --- |
| No operation | No progress. |
| Operations that report no fraction | The indeterminate bar. |
| Operations of which some report a fraction | The mean of those fractions, in the normal color. |

- **A failed or canceled operation leaves no mark.** It is not running, so the button clears when the last running
  operation ends. A host that wants the error color sets it through the handle.
- **Changes that arrive together share one update.** Each change of the tracker queues a refresh on the dispatcher,
  and the refresh reads the operations that run then, so a high rate of reports costs one call per turn of the
  dispatcher.
- **The synchronizer lives on the UI thread.** Disposing it stops the mirroring and clears the progress it showed.
- **The caller owns the handle.** `TaskbarProgressSynchronizer` never disposes the `TaskbarProgressHandle` that it drives, so the
  host disposes the handle after the synchronizer.

## Which processes hold a file

A move or a delete that Windows refuses names no process. `FileHolderLocator.Find` in `Nickelony.Toolkit.AtomicFiles`
lists the processes that hold a file or a folder, as the [atomic files guide](AtomicFilesGuide.md#who-holds-a-file)
says, so a host tells the user which program to close.
