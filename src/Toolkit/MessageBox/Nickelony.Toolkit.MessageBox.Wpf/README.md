# Nickelony.Toolkit.MessageBox.Wpf

**The WPF message box window** for [`Nickelony.Toolkit.MessageBox`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/MessageBox/Nickelony.Toolkit.MessageBox/README.md): the system icons, preset or custom buttons, an owner found for the caller, the sound of the icon, and theme styles by key.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.MessageBox.Wpf.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.MessageBox.Wpf)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It depends on `Nickelony.Toolkit.MessageBox` and WPF and targets `net8.0-windows`.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.MessageBox.Wpf --prerelease
```

```csharp
using Nickelony.Toolkit.MessageBox;
using Nickelony.Toolkit.MessageBox.Wpf;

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

- **The window opens as a modal dialog.** The task is complete when the call returns, and a `null` owner means the active window of the application, or its main window.
- **The look is the system look.** The icons are the system icons, scaled down by the common controls, the buttons bar uses the control color, and the size follows the content.
- **A theme restyles the window and the buttons by key.** Define a style under `MessageBoxWindow.WindowStyleKey` or `MessageBoxWindow.ButtonStyleKey` in the resources, or give one button a `StyleKey` of its own.
- **The window plays the sound of its icon** unless `MessageBoxWindowOptions.PlaysSound` is `false`.
- **A text message wraps**, and any other object is shown as the content of the message.

The [message box guide](https://github.com/Nickelony/Toolkit/blob/main/docs/MessageBoxGuide.md) owns the rest.

## License

MIT © 2026 Kewin Kupilas.
