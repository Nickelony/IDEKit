# Nickelony.Toolkit.Dialogs.Avalonia

**The Avalonia implementation of the dialogs of a view model** for [`Nickelony.Toolkit.Dialogs`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Dialogs/Nickelony.Toolkit.Dialogs/README.md): a service that shows the view of a dialog view model in a window or as an overlay over its owner, a view locator, a lookless dialog frame with accept and cancel buttons, and the open, save and folder pickers over the storage provider.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Dialogs.Avalonia.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Dialogs.Avalonia)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It depends on `Nickelony.Toolkit.Dialogs`, `Nickelony.Toolkit.Modal`, `Nickelony.Toolkit.Modal.Avalonia`, `Nickelony.Toolkit.Theming.Avalonia` and Avalonia, and targets `net8.0`. The [modal host](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Modal/Nickelony.Toolkit.Modal.Avalonia/README.md) shows each dialog.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Dialogs.Avalonia --prerelease
```

Add the theme to the styles of the application once, as the [theming guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ThemingGuide.md) shows. It includes the theme of the modal that hosts the overlay:

```csharp
Styles.Add(new StyleInclude(DialogsResourceKeys.ThemeUri) { Source = DialogsResourceKeys.ThemeUri });
```

```csharp
using Nickelony.Toolkit.Dialogs;
using Nickelony.Toolkit.Dialogs.Avalonia;

// Register the view of each dialog view model once, and give the service to the view models that open dialogs.
var locator = new DialogViewLocator().Register<RenameViewModel, RenameView>();

IDialogService dialogs = new DialogService(locator);

// A view model opens a dialog over its own window and awaits the typed result.
string? name = await dialogs.ShowDialogAsync(owner: this, new RenameViewModel());
```

## Remarks

- **A view is the content of the dialog.** The locator creates a `UserControl` for the view model, the service sets the view model as its data context, and a `DialogFrame` adds the accept and cancel buttons below it. A registration with `framed: false` shows a view that has buttons of its own.
- **A view model with no registration takes the data template of the application.** The service shows the view model as the content, and a type with neither a registration nor a template defined in XAML for its type fails when the dialog opens.
- **The owner is the window that shows the owner view model.** `DialogOwnerResolver` searches the visual tree of each window of a desktop lifetime, or the top level of a single view, for the view model as a data context, and a view model that nothing holds gets the active window. A host whose owner is a window with no view model passes a `DialogWindowOwner` that wraps the window or top level.
- **A window or an overlay is a choice of the call.** `DialogOptions.Presentation` selects it, and a single-view lifetime shows an overlay in every mode, as the modal host does.
- **A tool window leaves the owner usable.** `ShowAsync` shows a window beside the owner, `Activate` brings it forward and `Close` ends it.
- **The pickers use the storage provider.** `PickOpenFilesAsync`, `PickSaveFileAsync` and `PickFolderAsync` return a `PickerResult` of the local paths of the items that have one, and fail with `InvalidOperationException` when the application has no window to show them over.
- **The frame has no corner radius and no shadow.** A theme sets `DialogFrame.CornerRadius`, or retemplates the frame, and overrides the keys of `DialogsResourceKeys`.

The [dialogs guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DialogsGuide.md) owns the rest.

## License

MIT © 2018-2026 Kewin Kupilas.
