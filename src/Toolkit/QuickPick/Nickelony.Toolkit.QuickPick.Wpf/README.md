# Nickelony.Toolkit.QuickPick.Wpf

**The WPF popup of a quick pick**: a lookless popup with an input over a virtualized list and a Light, Dark and high-contrast theme, placed against any element of a WPF host, for the [`Nickelony.Toolkit.QuickPick`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/QuickPick/Nickelony.Toolkit.QuickPick/README.md) controller.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.QuickPick.Wpf.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.QuickPick.Wpf)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It targets `net8.0-windows` and needs no editor control.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.QuickPick.Wpf --prerelease
```

The Light theme needs no include. For Dark, merge the dictionary into the resources of the application:

```csharp
Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = QuickPickResourceKeys.DarkThemeUri });
```

```csharp
using Nickelony.Toolkit.QuickPick;
using Nickelony.Toolkit.QuickPick.Wpf;

// commandProvider is an IQuickPickProvider, as in the Nickelony.Toolkit.QuickPick readme, and windowContent is the
// element of the host window that the popup is placed against.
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

- **The row list has a style of its own.** `QuickPickRowList` is a type of the package, so the `ListBox` style of a host theme does not reach it. The rows are as wide as the input, the row under the pointer takes `QuickPickBoxRowBackgroundHover` unless it is selected, and a host that wants another look writes a style for `QuickPickRowList`.
- **The popup follows the session.** It opens when the controller opens a session and closes when it ends, and disposing the presenter closes the popup without ending the session.
- **A lost focus ends the session.** The session also ends when the host window deactivates, and the focus returns to the element that held it.
- **The controller needs the dispatcher context.** A WPF thread has it once its dispatcher runs, so a host that builds the controller earlier first installs `new DispatcherSynchronizationContext()` with `SynchronizationContext.SetSynchronizationContext`.
- **A host that no `Window` owns reports no deactivation.** Such a host, for example an `ElementHost`, ends the session by the loss of the keyboard focus alone.
- **The popup holds a lookless `QuickPickBox`.** `presenter.Box` has the properties for the number of rows, the height of a row, the offset from the top and the row template, and `QuickPickResourceKeys` declares the colors and the opacities as keys.
- **High contrast needs no code.** WPF loads `Themes/Classic.xaml`, which reads every color from `SystemColors`. A merged `Dark.xaml` outranks it, so a host merges no variant while `SystemParameters.HighContrast` is set.

The [quick pick guide](https://github.com/Nickelony/Toolkit/blob/main/docs/QuickPickGuide.md#the-popup) owns the keys, the rows and the end of a session, and the [theming guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ThemingGuide.md) owns the keys and the variants.

## License

MIT © 2018-2026 Kewin Kupilas.
