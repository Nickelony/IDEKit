# Nickelony.Toolkit.TreeList.Avalonia

**Avalonia view for the Nickelony tree list**: a virtualized list of rows with an expander, an inline rename box, selection, keys, and drag and drop within a tree, between trees and windows, and with the system.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.TreeList.Avalonia.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.TreeList.Avalonia)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The view draws the rows of a `Nickelony.Toolkit.TreeList` controller and reports the clicks, keys and drags of the user back to it. It draws only the rows of its viewport, so a list of a million rows costs the same as one of a hundred.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.TreeList.Avalonia --prerelease
```

The view is lookless and draws its drop indicator with the controls of `Nickelony.Toolkit.DragAndDrop.Avalonia`, so the application adds each package's theme to its styles once:

```csharp
foreach (Uri theme in new[] { TreeListResourceKeys.ThemeUri, DragAndDropResourceKeys.ThemeUri })
    Styles.Add(new StyleInclude(theme) { Source = theme });
```

A view over a controller, with a hub that the trees which exchange items share:

```csharp
using Nickelony.Toolkit.DragAndDrop;
using Nickelony.Toolkit.TreeList;
using Nickelony.Toolkit.TreeList.Avalonia;

var hub = new DragHub();
var coordinator = new TreeListDragCoordinator<Item, string>(controller, hub, sourcePolicy, dropPolicy);

var view = new TreeListView(controller, coordinator)
{
    GetIconGlyph = key => key == "folder" ? "\u25A0" : "\u25A1",
};
```

## Remarks

- **The look is a theme.** `TreeListView` and `TreeListRowElement` are lookless controls with a Light, Dark and `HighContrast` entry for each
  key of `TreeListResourceKeys`, and a style or a theme of either restyles the list. A list whose theme is not included logs one warning
  that names the address to include. The drop line, the drop highlight, the pointer hint and the drag preview are controls of
  `Nickelony.Toolkit.DragAndDrop.Avalonia`, keyed by `DragAndDropResourceKeys`, so one look serves any control that takes a drop.
- **A row shows no hover until a host sets its key.** `TreeListRowElementBackgroundHover` is the brush that a row that is not selected paints over its background while the pointer is over it, and it defaults to transparent.
- **The selected text of the rename and filter boxes has a key.** `TreeListViewEditSelectionForeground` is the color of the selected text, and no theme defines it, so the boxes look as they did before the key existed. Avalonia draws the selection under the text, so a host that maps an opaque selection color sets this key to a color that reads on it.
- **A host with a search box of its own sets `IsFilterBoxEnabled` to `false`.** `SetFilterText` keeps the focus where it is and selects
  no text, whether the filter box of the tree shows or not. With the property off, the view shows no box and leaves Control+F to the host,
  while the controller still filters the rows, the matches still draw in bold, and `ClearFilter` still works. Escape in the list clears the
  filter, so the host reads `FilterText` on `StateChanged` to empty its own box. `BeginFilter` is the command that moves the focus into the
  box of the tree, so with the box off a host sends its "Filter the rows" command to its own box.
- **High contrast is a variant that the host selects.** Fluent has none, so the host assigns
  `ThemeVariantResolver.Resolve(requested, PlatformSettings)` of `Nickelony.Toolkit.Theming.Avalonia` to `RequestedThemeVariant`.
- **Icons are text, or what the host creates.** `GetIconGlyph` returns the text for each icon key. `IconFactory` takes the row and returns an
  `IImage`, which the default template draws, or a control, and a row where it returns `null` shows the glyph; the view asks when a row comes into
  view or changes its key, so a host caches the image of each icon.
- **A drag out and a drop in go through the coordinator.** Trees that share one `DragHub` exchange items, and a tree with its own hub stays
  apart.
- **Cut, copy and paste go through `TreeListFileClipboard`.** Control or Command with X, C and V map to clipboard keys of the controller.
  macOS has no cut flag, so a cut there pastes as a copy unless the file service made the cut itself.
- **The list is a tree to assistive technology.** A row's peer nests under the peer of the nearest row above it with a smaller depth, because
  Avalonia has no automation property for the level.
- **The preview follows the pointer over any window and application on Windows, macOS and X11.** The preview, from
  `Nickelony.Toolkit.DragAndDrop.Avalonia`, reads the pointer position on a timer, because the system owns the pointer during a drag. Native
  Wayland tells a client the pointer only over its own windows, so there the preview is a layer in the window of the list, and the drop
  indicator carries the feedback elsewhere.
- **Create and use the view on the UI thread.** Disposing it detaches it from the controller and the coordinator and does not dispose them.

The [tree list guide](https://github.com/Nickelony/Toolkit/blob/main/docs/TreeListGuide.md) owns the keys and the drag and drop, and its
[Windows section](https://github.com/Nickelony/Toolkit/blob/main/docs/TreeListGuide.md#windows) covers the rest of the package.

## License

MIT © 2018-2026 Kewin Kupilas.
