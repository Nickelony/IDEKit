# Nickelony.Toolkit.MessageBox.Wpf

**The WPF message box** for [`Nickelony.Toolkit.MessageBox`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/MessageBox/Nickelony.Toolkit.MessageBox/README.md): a lookless content control with a Light, Dark and high-contrast theme, shown in a window or as an overlay in the owner window, with the system icons, preset or custom buttons, an owner found for the caller and the sound of the icon.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.MessageBox.Wpf.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.MessageBox.Wpf)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It depends on `Nickelony.Toolkit.MessageBox`, `Nickelony.Toolkit.Modal`, `Nickelony.Toolkit.Modal.Wpf`, `Nickelony.Toolkit.SpacedPanels.Wpf` and WPF and targets `net8.0-windows`. The box is one content that [`Nickelony.Toolkit.Modal.Wpf`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Modal/Nickelony.Toolkit.Modal.Wpf/README.md) shows.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.MessageBox.Wpf --prerelease
```

The Light theme needs no include. For Dark, merge the dictionary into the resources of the application:

```csharp
Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = MessageBoxResourceKeys.DarkThemeUri });
```

```csharp
using Nickelony.Toolkit.MessageBox;
using Nickelony.Toolkit.MessageBox.Wpf;

MessageBoxOutcome answer = await MessageBoxPresenter.ShowAsync(
    owner: this,
    message: "Save the changes to Sample.cs?",
    caption: "Unsaved changes",
    buttons: MessageBoxButtons.YesNoCancel,
    icon: MessageBoxIcon.Question);

if (answer == MessageBoxOutcome.Yes)
    Save();
```

A host sets what a box says and does once at startup, and changes one setting for one box with a `with` expression. The look of one box is a property of its content:

```csharp
await MessageBoxPresenter.ShowAsync(
    owner: this,
    message: "Delete the file?",
    buttons: MessageBoxButtons.YesNo,
    options: MessageBoxPresenter.DefaultOptions with
    {
        Modal = ModalOptions.Default with { Presentation = ModalPresentationMode.Overlay },
        ConfigureContent = content => content.HorizontalButtonsPanelAlignment = HorizontalAlignment.Left,
    });
```

## Remarks

- **A view model asks through `IMessageBoxService`.** `MessageBoxService` implements it over `MessageBoxPresenter`, names no owner in a call, and asks an optional `IMessageBoxOwnerResolver<TOwner>` for the window of each box; the static presenter stays for a host that has the window at hand.
- **The box shows in a window or as an overlay.** A window opens as a modal dialog from the dispatcher after `ShowAsync` returns its pending task, and a `null` owner means the active window of the application, or its main window. `ModalPresentationMode.Overlay`, set in the `Modal` option, shows the box in the adorner layer of the owner window. Code that is not asynchronous calls `MessageBoxPresenter.Show`, which takes the same arguments for a window and returns the outcome itself.
- **A token cancels the box.** The preset calls, the prompt and the generic call that takes an input take a `CancellationToken` as their last argument; canceling it closes the box and the task throws `OperationCanceledException`, because the outcome of a box names the choice of the user. A user who answered first keeps the answer.
- **The box can ask for text or hold a form of the host.** `MessageBoxPresenter.PromptAsync` returns the text that the user accepted, with a hint, a start value and a check whose message shows below the field. `MessageBoxInput` shows a control of the host below the message, and its check disables the default button while it refuses. The [message box guide](https://github.com/Nickelony/Toolkit/blob/main/docs/MessageBoxGuide.md) owns both.
- **A native window can own the box.** A WinForms or Win32 host passes `null` as the owner and sets `NativeOwner` in the `Modal` option to its window as a `NativeWindow`; the box centers on that window, and a WPF owner wins over it.
- **The default look is the system look.** The icons are the system icons, scaled down by the common controls, the buttons bar uses the control color, and the size follows the content. The modern icons need an application manifest that depends on `Microsoft.Windows.Common-Controls` version 6; without it the box shows the classic icons.
- **High contrast needs no code.** WPF loads `Themes/Classic.xaml`, which reads every key from `SystemColors`. A merged `Dark.xaml` outranks it, so a host merges no variant while `SystemParameters.HighContrast` is set.
- **The look is a theme.** `MessageBoxResourceKeys` declares the keys, `MessageBoxContent` has the properties for the sizes, spacings and alignments, and a style under `MessageBoxResourceKeys.MessageBoxContentButtonStyle` restyles the buttons of a message box apart from the other buttons.
- **The box plays the sound of its icon** unless `MessageBoxPresentationOptions.PlaySound` is `false`.
- **A text message wraps**, and any other object is shown as the content of the message.

The [message box guide](https://github.com/Nickelony/Toolkit/blob/main/docs/MessageBoxGuide.md) owns the rest, and the [theming guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ThemingGuide.md) owns the keys and the variants.

## License

MIT © 2018-2026 Kewin Kupilas.
