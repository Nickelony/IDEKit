# Nickelony.Toolkit.MessageBox.Wpf

**The WPF message box window** for [`Nickelony.Toolkit.MessageBox`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/MessageBox/Nickelony.Toolkit.MessageBox/README.md): the system icons, preset or custom buttons, an owner found for the caller, the sound of the icon, theme styles by key, and one options record for the look.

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

A host sets its look once at startup, and changes one setting for one box with a `with` expression:

```csharp
MessageBoxWindow.DefaultOptions = MessageBoxWindow.DefaultOptions with { MinButtonWidth = 110, UsePathIcons = true };

await MessageBoxWindow.ShowAsync(
    owner: this,
    message: "Delete the file?",
    buttons: MessageBoxButtons.YesNo,
    options: MessageBoxWindow.DefaultOptions with { HorizontalButtonsPanelAlignment = HorizontalAlignment.Left });
```

## Remarks

- **The window opens as a modal dialog.** The task is complete when the call returns, and a `null` owner means the active window of the application, or its main window. Code that is not asynchronous calls `MessageBoxWindow.Show`, which takes the same arguments and returns the outcome itself.
- **A native window can own the box.** A WinForms or Win32 host passes `null` as the owner and sets `MessageBoxWindowOptions.OwnerHandle` to the handle of its window; the box centers on that window, and a WPF owner wins over the handle.
- **The default look is the system look.** The icons are the system icons, scaled down by the common controls, the buttons bar uses the control color, and the size follows the content. The modern icons need an application manifest that depends on `Microsoft.Windows.Common-Controls` version 6; without it the window shows the classic icons.
- **`MessageBoxWindowOptions` sets everything else**: the texts, the icons and their glyphs, the layout, the sizes, the window and the sound. A box reads `MessageBoxWindow.DefaultOptions` once when it is created.
- **A theme restyles the window and the buttons by key.** Define a style under `MessageBoxWindow.WindowStyleKey` or `MessageBoxWindow.ButtonStyleKey` in the resources, or give one button a `StyleKey` of its own.
- **The window plays the sound of its icon** unless `MessageBoxWindowOptions.PlaysSound` is `false`.
- **A text message wraps**, and any other object is shown as the content of the message.

The [message box guide](https://github.com/Nickelony/Toolkit/blob/main/docs/MessageBoxGuide.md) owns the rest.

## License

MIT © 2026 Kewin Kupilas.
