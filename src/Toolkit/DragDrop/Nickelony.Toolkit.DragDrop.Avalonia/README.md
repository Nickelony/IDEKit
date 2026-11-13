# Nickelony.Toolkit.DragDrop.Avalonia

**Avalonia calls for the Nickelony drag and drop core**: the drag of the system, the reading of a drop and a preview that follows the pointer, as a window where the platform lets an application place one and as a layer in the window on native Wayland.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.DragDrop.Avalonia.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.DragDrop.Avalonia)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package carries the Avalonia half of drag and drop and shares its one source with the WPF package. `Nickelony.Toolkit.DragDrop` holds the model, and `Nickelony.Toolkit.TreeList.Avalonia` takes this package for the drags of its rows.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.DragDrop.Avalonia --prerelease
```

An element takes drops, and each event arrives as a `DropInput` with the single effect to hand back to the system:

```csharp
using Nickelony.Toolkit.DragDrop;
using Nickelony.Toolkit.DragDrop.Avalonia;

SystemDrag.AttachTarget(
    list,
    over: input => input.Files.Count > 0 ? TransferEffects.Copy : TransferEffects.None,
    leave: () => { },
    drop: input => input.Files.Count > 0 ? TransferEffects.Copy : TransferEffects.None);
```

A source starts the drag of the system from the event of the press that began it, with the request that a `DragSourceCoordinator` built, and shows a preview while it runs:

```csharp
var preview = new DragPreviewPresenter();

preview.Show(list, request.Label, background: Brushes.Black, foreground: Brushes.White);
TransferEffects effect = await SystemDrag.StartAsync(list, pressSource: pressedEventArgs, request);
preview.Close();
```

## Remarks

- **The Avalonia drag starts from the press event and is awaited.** A call with no press event starts no drag and returns `TransferEffects.None`.
- **The preview follows the cursor where the system reports it.** Windows, macOS and X11 report the position for the whole screen. On native Wayland the preview is a layer in the window of the source and follows only what that window sees.
- **A target answers with one effect,** because the system applies its own modifier rules to a set of several.

The [design note](https://github.com/Nickelony/Toolkit/blob/main/docs/DragDropDesign.md) owns the rules of drag and drop.

## License

MIT © 2026 Kewin Kupilas.
