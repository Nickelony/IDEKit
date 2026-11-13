# Nickelony.Toolkit.DragDrop.Wpf

**WPF calls for the Nickelony drag and drop core**: the drag of the system, the reading of a drop and a preview window that follows the pointer, also over other windows and applications.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.DragDrop.Wpf.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.DragDrop.Wpf)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package carries the WPF half of drag and drop and shares its one source with the Avalonia package. `Nickelony.Toolkit.DragDrop` holds the model, and `Nickelony.Toolkit.TreeList.Wpf` takes this package for the drags of its rows.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.DragDrop.Wpf --prerelease
```

An element takes drops, and each event arrives as a `DropInput` with the single effect to hand back to the system:

```csharp
using Nickelony.Toolkit.DragDrop;
using Nickelony.Toolkit.DragDrop.Wpf;

SystemDrag.AttachTarget(
    list,
    over: input => input.Files.Count > 0 ? TransferEffects.Copy : TransferEffects.None,
    leave: () => { },
    drop: input => input.Files.Count > 0 ? TransferEffects.Copy : TransferEffects.None);
```

A source starts the drag of the system with the request that a `DragSourceCoordinator` built, and shows a preview while it runs:

```csharp
var preview = new DragPreviewPresenter();

preview.Show(list, request.Label, background: Brushes.Black, foreground: Brushes.White);
TransferEffects effect = await SystemDrag.StartAsync(list, pressSource: null, request);
preview.Close();
```

## Remarks

- **The WPF drag is a modal loop.** `StartAsync` returns when the loop ends, and a timer and the dispatcher keep running inside it while a button is held.
- **The preview is a window of its own.** It is transparent, never takes the focus or a pointer event, and follows the cursor position of the system on a 16 ms timer, so it leaves the window of the source.
- **A target answers with one effect,** because the system applies its own modifier rules to a set of several.

The [design note](https://github.com/Nickelony/Toolkit/blob/main/docs/DragDropDesign.md) owns the rules of drag and drop.

## License

MIT © 2026 Kewin Kupilas.
