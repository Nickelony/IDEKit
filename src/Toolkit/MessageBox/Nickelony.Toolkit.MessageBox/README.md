# Nickelony.Toolkit.MessageBox

**The model of a message box** in the [`Nickelony.Toolkit`](https://github.com/Nickelony/Toolkit) family: the preset button sets, icons and outcomes of the Windows message box, the host's own buttons with the keys they answer, and the factory that maps a preset set to its buttons.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.MessageBox.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.MessageBox)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package has no UI dependency and takes the button roles from `Nickelony.Toolkit.Modal`. [`Nickelony.Toolkit.MessageBox.Wpf`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/MessageBox/Nickelony.Toolkit.MessageBox.Wpf/README.md) and [`Nickelony.Toolkit.MessageBox.Avalonia`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/MessageBox/Nickelony.Toolkit.MessageBox.Avalonia/README.md) show the box, in a window or as an overlay.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.MessageBox --prerelease
```

```csharp
using Nickelony.Toolkit.MessageBox;

// The buttons of a preset set, with the key each one answers: Enter for the default button, Escape for the cancel button.
IReadOnlyList<MessageBoxButton<MessageBoxOutcome>> buttons = MessageBoxButtonFactory.Create(MessageBoxButtons.YesNoCancel, MessageBoxDefaultButton.Button1);

foreach (MessageBoxButton<MessageBoxOutcome> button in buttons)
    Console.WriteLine($"{button.Content} -> {button.Outcome} {button.Roles}");

// Yes -> Yes Default
// No -> No None
// Cancel -> Cancel Cancel

// A host translates the texts, and marks an access key with an underscore.
var labels = MessageBoxLabels.Default with { Yes = "_Ja", No = "_Nein" };

buttons = MessageBoxButtonFactory.Create(MessageBoxButtons.YesNo, labels: labels);
```

## Remarks

- **Escape and the close button answer the cancel button.** A set of a single OK button answers `OK`, a set with a Cancel button answers `Cancel`, and Yes/No and Abort/Retry/Ignore have none, so closing the window answers `MessageBoxOutcome.None`.
- **A host's own buttons answer the host's own outcome type.** `MessageBoxButton<TOutcome>` takes any struct, usually an enum, and a closed window answers the outcome of the button with the cancel role, or `default` when no button has that role.
- **The names are those of the Windows message box.** `MessageBoxButtons`, `MessageBoxIcon` and `MessageBoxDefaultButton` follow its names, and the answer is a `MessageBoxOutcome`.
- **The core describes a text prompt.** `MessageBoxPromptOptions` holds the start value, the hint and the check of the text, and `MessageBoxPromptResult` carries the outcome of the button and the accepted text.
- **A view model asks through `IMessageBoxService`.** The interface has the preset call, the call with the buttons of the host and the text prompt, each with a `CancellationToken` and none with an owner; `IMessageBoxOwnerResolver<TOwner>` names the window of the next box for the service of an engine.
- **The look of a box is not here.** `MessageBoxContent` and `MessageBoxPresentationOptions` live in the WPF and Avalonia packages, because its brushes, sizes and alignments are types of those toolkits. The keys a button answers and where a box shows come from [`Nickelony.Toolkit.Modal`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Modal/Nickelony.Toolkit.Modal/README.md): `ModalButtonRoles` and `ModalPresentationMode`.

The [message box guide](https://github.com/Nickelony/Toolkit/blob/main/docs/MessageBoxGuide.md) owns the rest.

## License

MIT © 2018-2026 Kewin Kupilas.
