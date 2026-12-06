# Nickelony.Toolkit.MessageBox.Avalonia

**The Avalonia message box** for [`Nickelony.Toolkit.MessageBox`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/MessageBox/Nickelony.Toolkit.MessageBox/README.md): a lookless content control with a Light, Dark and HighContrast theme, shown in a window or as an overlay in the owner window, with vector icons, preset or custom buttons and an owner found for the caller.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.MessageBox.Avalonia.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.MessageBox.Avalonia)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It depends on `Nickelony.Toolkit.MessageBox`, `Nickelony.Toolkit.Modal`, `Nickelony.Toolkit.Modal.Avalonia`, `Nickelony.Toolkit.Theming.Avalonia` and Avalonia and targets `net8.0`. The box is one content that [`Nickelony.Toolkit.Modal.Avalonia`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Modal/Nickelony.Toolkit.Modal.Avalonia/README.md) shows.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.MessageBox.Avalonia --prerelease
```

Add the theme once to the styles of the application. It includes the theme of the modal that shows the box as an overlay. Without it a box draws nothing, and the control logs a warning that names this address:

```csharp
Uri theme = MessageBoxResourceKeys.ThemeUri;
Styles.Add(new StyleInclude(theme) { Source = theme });
```

```csharp
using Nickelony.Toolkit.MessageBox;
using Nickelony.Toolkit.MessageBox.Avalonia;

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
- **The box shows in a window or as an overlay**, as the `Modal` option chooses. A window with an owner opens as a dialog, and one without an owner opens beside the others. A `null` owner means the active window of a desktop application, or its main window. The owner may be any `TopLevel`, and one that is no window, such as the view of a single-view application, shows the box as an overlay in its overlay layer. `Automatic` shows an overlay in the main view of an application with a single-view lifetime, such as one on mobile or in a browser, because no window can open there.
- **A token cancels the box.** The preset calls, the prompt and the generic call that takes an input take a `CancellationToken` as their last argument; canceling it closes the box and the task throws `OperationCanceledException`, because the outcome of a box names the choice of the user. A user who answered first keeps the answer.
- **The box can ask for text or hold a form of the host.** `MessageBoxPresenter.PromptAsync` returns the text that the user accepted, with a hint, a start value and a check whose message shows below the field. `MessageBoxInput` shows a control of the host below the message, and its check disables the default button while it refuses. The [message box guide](https://github.com/Nickelony/Toolkit/blob/main/docs/MessageBoxGuide.md) owns both.
- **High contrast is a variant that the host selects.** Fluent has none, so call `ThemeVariantResolver.Follow(application, requested)` of `Nickelony.Toolkit.Theming.Avalonia`: it assigns the `HighContrast` variant to `RequestedThemeVariant` while the platform asks for high contrast, and the requested variant otherwise.
- **The icons are vector glyphs**, because Avalonia has no system icons, and the box plays no sound.
- **The look is a theme.** `MessageBoxResourceKeys` declares the keys, `MessageBoxContent` has the properties for the sizes, spacings and alignments, and a style for the class that `MessageBoxResourceKeys.MessageBoxContentButtonStyleClass` names restyles the buttons of a message box apart from the other buttons.
- **A text message wraps**, and any other object is shown as the content of the message.

The [message box guide](https://github.com/Nickelony/Toolkit/blob/main/docs/MessageBoxGuide.md) owns the rest, and the [theming guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ThemingGuide.md) owns the keys and the variants.

## License

MIT © 2018-2026 Kewin Kupilas.
