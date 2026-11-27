# Nickelony.Toolkit.QuickPick.Avalonia

**The Avalonia popup of a quick pick**: a lookless popup with an input over a virtualized list and a Light, Dark and HighContrast theme, placed against any control of an Avalonia host, for the [`Nickelony.Toolkit.QuickPick`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/QuickPick/Nickelony.Toolkit.QuickPick/README.md) controller.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.QuickPick.Avalonia.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.QuickPick.Avalonia)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It depends on `Nickelony.Toolkit.QuickPick`, `Nickelony.Toolkit.Theming.Avalonia` and Avalonia, targets `net8.0` and needs no editor control.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.QuickPick.Avalonia --prerelease
```

Add the theme once to the styles of the application. Without it the popup draws nothing, and the control logs a warning that names this address:

```csharp
Uri theme = QuickPickResourceKeys.ThemeUri;
Styles.Add(new StyleInclude(theme) { Source = theme });
```

```csharp
using Nickelony.Toolkit.QuickPick;
using Nickelony.Toolkit.QuickPick.Avalonia;

// commandProvider is an IQuickPickProvider, as in the Nickelony.Toolkit.QuickPick readme, and windowContent is the
// control of the host window that the popup is placed against.
// When the window is created, on the UI thread:
var controller = new QuickPickController(
    [new QuickPickMode(commandProvider, prefix: string.Empty)],
    options: QuickPickControllerOptions.Default with { EnableHelpMode = false });

var presenter = new QuickPickPresenter(windowContent, controller);

// In the handler of the shortcut:
controller.Open();

// When the window closes:
presenter.Dispose();
controller.Dispose();
```

## Remarks

- **The row list has a style of its own.** `QuickPickRowList` is a type of the package, so the `ListBox` style of a host theme does not reach it. The rows are as wide as the input, the row under the pointer takes `QuickPickBoxRowBackgroundHover` unless it is selected, and a host that wants another look writes a control theme for `QuickPickRowList`.
- **Only the Avalonia major that the requirements name is supported.** The
  [requirements](https://github.com/Nickelony/Toolkit/blob/main/README.md#requirements) give the range.
- **The popup follows the session.** It opens when the controller opens a session and closes when it ends, and disposing the presenter closes the popup without ending the session.
- **A lost focus ends the session.** The session also ends when the host window deactivates, and the focus returns to the control that held it.
- **The controller needs a synchronization context.** The UI thread of an Avalonia host has one after the application has started, so the host builds the controller after that.
- **The popup holds a lookless `QuickPickBox`.** `presenter.Box` has the properties for the number of rows, the height of a row, the offset from the top and the row template, and `QuickPickResourceKeys` declares the colors and the opacities as keys.
- **High contrast is a variant.** The theme has a `HighContrast` entry beside `Light` and `Dark`. Fluent has none, so the host assigns `ThemeVariantResolver.Resolve(requested, application.PlatformSettings)` of `Nickelony.Toolkit.Theming.Avalonia` to `RequestedThemeVariant`.

The [quick pick guide](https://github.com/Nickelony/Toolkit/blob/main/docs/QuickPickGuide.md#the-popup) owns the keys, the rows and the end of a session, and the [theming guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ThemingGuide.md) owns the keys and the variants.

## License

MIT © 2018-2026 Kewin Kupilas.
