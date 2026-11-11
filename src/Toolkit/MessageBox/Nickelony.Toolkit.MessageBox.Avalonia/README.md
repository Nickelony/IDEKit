# Nickelony.Toolkit.MessageBox.Avalonia

**The Avalonia message box window** for [`Nickelony.Toolkit.MessageBox`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/MessageBox/Nickelony.Toolkit.MessageBox/README.md): vector icons, preset or custom buttons, an owner found for the caller, and theme styles by class.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.MessageBox.Avalonia.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.MessageBox.Avalonia)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It depends on `Nickelony.Toolkit.MessageBox` and Avalonia and targets `net8.0`.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.MessageBox.Avalonia --prerelease
```

```csharp
using Nickelony.Toolkit.MessageBox;
using Nickelony.Toolkit.MessageBox.Avalonia;

MessageBoxOutcome answer = await MessageBoxWindow.ShowAsync(
    owner: this,
    message: "Save the changes to Sample.cs?",
    caption: "Unsaved changes",
    buttons: MessageBoxButtons.YesNoCancel,
    icon: MessageBoxIcon.Question,
    defaultButton: MessageBoxDefaultButton.Button1);

if (answer == MessageBoxOutcome.Yes)
    Save();
```

## Remarks

- **A window with an owner opens as a dialog**, and one without an owner opens beside the others. A `null` owner means the active window of a desktop application, or its main window.
- **The icons are vector glyphs**, because Avalonia has no system icons, and the window plays no sound.
- **A theme restyles the window and the buttons by class.** Style the `MessageBoxWindow.WindowStyleKey` class on the window or the `MessageBoxWindow.ButtonStyleKey` class on the buttons, or give one button a `StyleKey`, which the window adds as a class.
- **A text message wraps**, and any other object is shown as the content of the message.

The [message box guide](https://github.com/Nickelony/Toolkit/blob/main/docs/MessageBoxGuide.md) owns the rest.

## License

MIT © 2026 Kewin Kupilas.
