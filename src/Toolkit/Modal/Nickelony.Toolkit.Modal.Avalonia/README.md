# Nickelony.Toolkit.Modal.Avalonia

**The Avalonia host of a modal** for [`Nickelony.Toolkit.Modal`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Modal/Nickelony.Toolkit.Modal/README.md): it shows any content in a window or as a dimmed overlay in the owner window, answers Enter and Escape by the role of a button, keeps the focus inside the overlay and gives it back when the overlay closes, and keeps the window on the screens that exist.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Modal.Avalonia.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Modal.Avalonia)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It depends on `Nickelony.Toolkit.Modal`, `Nickelony.Toolkit.Windowing`, `Nickelony.Toolkit.Windowing.Avalonia`, `Nickelony.Toolkit.Theming.Avalonia` and Avalonia, and targets `net8.0`. The host knows nothing about message boxes or view models: the content is any object, and a [message box](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/MessageBox/Nickelony.Toolkit.MessageBox.Avalonia/README.md) is one content that it shows.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Modal.Avalonia --prerelease
```

Add the theme of the package to the styles of the application once:

```csharp
Uri modalThemeUri = ModalResourceKeys.ThemeUri;
Styles.Add(new StyleInclude(modalThemeUri) { Source = modalThemeUri });
```

```csharp
using Nickelony.Toolkit.Modal;
using Nickelony.Toolkit.Modal.Avalonia;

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

- **The owner may be any top level.** A `Window` owns a dialog, and a top level that is no window, such as the view of a single-view application, shows the modal as an overlay in its overlay layer. A `null` owner means the active window of the application, then its main window when it is shown, or its single view.
- **The overlay lives in the overlay layer of the owner.** It dims the owner with the key `ModalOverlayBackground`, disables the content behind it so automation reaches nothing there, cycles Tab inside the content and reports a dialog named by the caption.
- **Enter and Escape answer by role.** A window answers through the default and cancel buttons of the window, and an overlay clicks the focused button, or the first enabled button with the default role, on Enter and the first enabled button with the cancel role on Escape.
- **The overlay keeps the keys of the modal inside it.** A key that no element used never reaches the owner, except the keys that type text and move the focus.
- **The focus starts where the content says.** A content that implements `IModalContent` starts the focus in a field, and the overlay gives the focus back to the element that had it when it closes.
- **The window keeps its position on a screen that exists.** It sizes itself to its content, and `Nickelony.Toolkit.Windowing` moves it back onto a screen if it opened past an edge.
- **The frame has no corner radius and no shadow.** A theme sets `CornerRadius` of the overlay, or gives it another `ControlTheme`, and styles the class `ModalResourceKeys.ModalWindowStyleClass` of the window.
- **High contrast needs no code.** The theme defines the keys for the `HighContrast` variant that `Nickelony.Toolkit.Theming.Avalonia` selects.

The [modal guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ModalGuide.md) owns the rest, and the [theming guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ThemingGuide.md) owns the keys and the variants.

## License

MIT © 2018-2026 Kewin Kupilas.
