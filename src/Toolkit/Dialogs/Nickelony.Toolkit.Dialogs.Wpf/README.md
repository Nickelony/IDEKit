# Nickelony.Toolkit.Dialogs.Wpf

**The WPF implementation of the dialogs of a view model** for [`Nickelony.Toolkit.Dialogs`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Dialogs/Nickelony.Toolkit.Dialogs/README.md): a service that shows the view of a dialog view model in a window or as an overlay over its owner, a view locator, a lookless dialog frame with accept and cancel buttons, and the open, save and folder pickers of Windows.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Dialogs.Wpf.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Dialogs.Wpf)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It depends on `Nickelony.Toolkit.Dialogs`, `Nickelony.Toolkit.Modal`, `Nickelony.Toolkit.Modal.Wpf` and `Nickelony.Toolkit.Theming.Wpf` and WPF, and targets `net8.0-windows`. It references no Windows Forms: the folder picker is `OpenFolderDialog` of WPF. The [modal host](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Modal/Nickelony.Toolkit.Modal.Wpf/README.md) shows each dialog.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Dialogs.Wpf --prerelease
```

The Light theme needs no include. For Dark, merge the dictionary of this package into the resources of the application, and the one of `Nickelony.Toolkit.Modal.Wpf` for the overlay:

```csharp
Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = DialogsResourceKeys.DarkThemeUri });
```

```csharp
using Nickelony.Toolkit.Dialogs;
using Nickelony.Toolkit.Dialogs.Wpf;

// Register the view of each dialog view model once, and give the service to the view models that open dialogs.
var locator = new DialogViewLocator().Register<RenameViewModel, RenameView>();

IDialogService dialogs = new DialogService(locator);

// A view model opens a dialog over its own window and awaits the typed result.
string? name = await dialogs.ShowDialogAsync(owner: this, new RenameViewModel());
```

## Remarks

- **A view is the content of the dialog.** The locator creates a `UserControl` for the view model, the service sets the view model as its data context, and a `DialogFrame` adds the accept and cancel buttons below it. A registration with `framed: false` shows a view that has buttons of its own.
- **A view model with no registration takes the data template of the application.** The service shows the view model as the content, and a type with neither a registration nor a template fails when the dialog opens.
- **The owner is the window that shows the owner view model.** `DialogOwnerResolver` searches the visual tree of each window for the view model as a data context, and a view model that no window holds gets the active window. A host whose owner is a window with no view model passes a `DialogWindowOwner` that wraps the window.
- **A window or an overlay is a choice of the call.** `DialogOptions.Presentation` selects it, and the settings of the window that every dialog shares are the `Modal` options of `DialogServiceOptions`.
- **A tool window leaves the owner usable.** `ShowAsync` shows a window beside the owner, `Activate` brings it forward and `Close` ends it.
- **A call site that cannot await blocks with `ShowDialog`.** It is a WPF-only method of `DialogService`, not of `IDialogService`: it shows the dialog in a window, runs a nested message loop until the dialog ends, and throws for the overlay. Prefer `ShowDialogAsync`.
- **The pickers use the dialogs of Windows.** `PickOpenFilesAsync`, `PickSaveFileAsync` and `PickFolderAsync` run the dialog on the thread of the caller and return a `PickerResult` of local paths.
- **The frame has no corner radius and no shadow.** A theme sets `DialogFrame.CornerRadius`, or retemplates the frame, and overrides the keys of `DialogsResourceKeys`.

The [dialogs guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DialogsGuide.md) owns the rest, and the [theming guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ThemingGuide.md) owns the keys and the variants.

## License

MIT © 2018-2026 Kewin Kupilas.
