# Nickelony.Toolkit.Modal.Wpf

**The WPF host of a modal** for [`Nickelony.Toolkit.Modal`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Modal/Nickelony.Toolkit.Modal/README.md): it shows any content in a window or as a dimmed overlay in the owner window, answers Enter and Escape by the role of a button, keeps the focus inside the overlay and gives it back when the overlay closes, and keeps the window on the monitors that exist.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Modal.Wpf.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Modal.Wpf)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It depends on `Nickelony.Toolkit.Modal`, `Nickelony.Toolkit.Windowing` and `Nickelony.Toolkit.Windowing.Wpf` and WPF, and targets `net8.0-windows`. The host knows nothing about message boxes or view models: the content is any object, and a [message box](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/MessageBox/Nickelony.Toolkit.MessageBox.Wpf/README.md) is one content that it shows.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Modal.Wpf --prerelease
```

The Light theme needs no include. For Dark, merge the dictionary into the resources of the application:

```csharp
Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = ModalResourceKeys.DarkThemeUri });
```

```csharp
using Nickelony.Toolkit.Modal;
using Nickelony.Toolkit.Modal.Wpf;

// The content answers through the session, and the buttons carry the keys they answer.
var session = new ModalSession<bool>(dismissedResult: false);

var accept = new Button { Content = "Delete" };
var cancel = new Button { Content = "Cancel" };

ModalButtonBehavior.SetRoles(accept, ModalButtonRoles.Default);
ModalButtonBehavior.SetRoles(cancel, ModalButtonRoles.Cancel);

accept.Click += (_, _) => session.TryComplete(true);
cancel.Click += (_, _) => session.TryComplete(false);

bool confirmed = await ModalPresenter.ShowAsync(
    owner: this,
    content: new StackPanel { Children = { new TextBlock { Text = "Delete the file?" }, accept, cancel } },
    session,
    caption: "Delete",
    options: ModalOptions.Default with { Presentation = ModalPresentationMode.Overlay });
```

## Remarks

- **`ShowAsync` never blocks.** It returns at once with a task that completes when the session ends. A window opens as a modal dialog from the dispatcher after the call returns, and `ModalOptions.IsModal` set to `false` shows a window beside the owner instead. `ModalPresenter.Show` blocks until the dialog closes and returns the answer.
- **A `null` owner means the active window of the application, or its main window when it is shown.** `ModalOptions.NativeOwner` names the window of a WinForms or Win32 host instead, as a `NativeWindow`, and a WPF owner wins over it.
- **The overlay lives in the adorner layer of the owner.** It dims the owner with the key `ModalResourceKeys.ModalOverlayBackground`, disables the content behind it so automation reaches nothing there, cycles Tab inside the content and reports a dialog named by the caption.
- **Enter and Escape answer by role.** A window answers through the default and cancel buttons of the window, and an overlay clicks the focused button, or the first enabled button with the default role, on Enter and the first enabled button with the cancel role on Escape.
- **The overlay keeps the keys of the modal inside it.** A key that no element used never reaches the owner, except the keys that type text and move the focus.
- **The focus starts where the content says.** A content that implements `IModalContent` starts the focus in a field, and the overlay gives the focus back to the element that had it when it closes.
- **The window stays on the monitors that exist.** The window sizes itself to its content, and then `Nickelony.Toolkit.Windowing` moves it back onto a monitor if it grew past an edge, and centers it over the frame of its owner, whether that is a WPF window, a native window or a maximized one, or on the monitor of its owner when that is minimized, and on the monitor under the mouse cursor when there is no visible owner. CenterScreen centers on the monitor of the visible owner, as WPF does.
- **A window can open without taking the focus.** `ModalOptions.ShowActivated` set to `false`, with `IsModal` set to `false`, leaves the active window active and its keyboard focus where it was, and the window takes its initial focus when the user activates it. A modal dialog that opens inactive disables its owner, so Windows takes the keyboard focus away and keys go nowhere until the user activates the dialog.
- **The frame has no corner radius and no shadow.** A theme sets `ModalOverlay.CornerRadius`, or retemplates the overlay, and styles the window under the key `ModalResourceKeys.ModalWindowStyle`.

The [modal guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ModalGuide.md) owns the rest, and the [theming guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ThemingGuide.md) owns the keys and the variants.

## License

MIT © 2018-2026 Kewin Kupilas.
