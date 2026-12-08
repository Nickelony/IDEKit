# Nickelony.Toolkit.TreeList.Wpf

**WPF view for the Nickelony tree list**: a virtualized list of rows with an expander, an inline rename box, selection, keys, and drag and drop within a tree, between trees and windows, and with the system.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.TreeList.Wpf.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.TreeList.Wpf)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The view draws the rows of a `Nickelony.Toolkit.TreeList` controller and reports the clicks, keys and drags of the user back to it. It draws only the rows of its viewport, so a list of a million rows costs the same as one of a hundred.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.TreeList.Wpf --prerelease
```

The Light theme needs no include. For Dark, merge the dictionary of the list and the one that holds the drop
indicator and the preview into the application resources:

```csharp
Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = TreeListResourceKeys.DarkThemeUri });
Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = DragAndDropResourceKeys.DarkThemeUri });
```

A view over a controller, with a hub that the trees which exchange items share:

```csharp
using Nickelony.Toolkit.DragAndDrop;
using Nickelony.Toolkit.TreeList;
using Nickelony.Toolkit.TreeList.Wpf;

var hub = new DragHub();
var coordinator = new TreeListDragCoordinator<Item, string>(controller, hub, sourcePolicy, dropPolicy);

var view = new TreeListView(controller, coordinator)
{
    GetIconGlyph = key => key == "folder" ? "\u25A0" : "\u25A1",
};
```

## Remarks

- **The look is a theme.** `TreeListView` and `TreeListRowElement` are lookless, and a style or a template of either restyles the list
  through the keys of `TreeListResourceKeys`. The drop line, the drop highlight, the pointer hint and the drag preview are controls of
  `Nickelony.Toolkit.DragAndDrop.Wpf`, keyed by `DragAndDropResourceKeys`, so one look serves any control that takes a drop.
- **A row shows no hover until a host sets its key.** `TreeListRowElementBackgroundHover` is the brush that a row that is not selected paints over its background while the pointer is over it, and it defaults to transparent.
- **The selected text of the rename and filter boxes has a key.** `TreeListViewEditSelectionForeground` is the color of the selected text, and no theme defines it, so the boxes look as they did before the key existed. WPF draws the selection over the text and ignores `SelectionTextBrush` unless the application turns off `Switch.System.Windows.Controls.Text.UseAdornerForTextboxSelectionRendering`, so a WPF selection has to be translucent: `TreeListViewEditSelectionBrush` is the fill and `TreeListViewEditSelectionOpacity` (1 by default) its opacity.
- **A host with a search box of its own sets `IsFilterBoxEnabled` to `false`.** `SetFilterText` keeps the focus where it is and selects
  no text, whether the filter box of the tree shows or not. With the property off, the view shows no box and leaves Control+F to the host,
  while the controller still filters the rows, the matches still draw in bold, and `ClearFilter` still works. Escape in the list clears the
  filter, so the host reads `FilterText` on `StateChanged` to empty its own box. `BeginFilter` is the command that moves the focus into the
  box of the tree, so with the box off a host sends its "Filter the rows" command to its own box.
- **High contrast needs no code.** WPF loads `Themes/Classic.xaml`, which reads every key from `SystemColors`. A merged `Dark.xaml`
  outranks it, so a host merges no variant while `SystemParameters.HighContrast` is set.
- **Icons are text, or what the host creates.** `GetIconGlyph` returns the text for each icon key, such as an emoji or a glyph of an icon font.
  `IconFactory` takes the row and returns an `ImageSource`, which the default template draws, or an element, and a row where it returns `null`
  shows the glyph; the view asks when a row comes into view or changes its key, so a host caches the image of each icon.
- **A drag out and a drop in go through the coordinator.** Trees that share one `DragHub` exchange items across windows and item types,
  and a tree with its own hub stays apart. The view hands the operating system exactly one effect.
- **Cut, copy and paste go through `TreeListFileClipboard`.** Control+X, C and V map to clipboard keys of the controller, and the
  clipboard reads and fills the system's files, with the cut flag of a Windows file manager.
- **The list is a tree to assistive technology.** A row's peer nests under the peer of the nearest row above it with a smaller depth,
  because WPF has no automation property for the level and a screen reader derives it from the nesting.
- **The preview follows the pointer over any window and application.** The preview, from `Nickelony.Toolkit.DragAndDrop.Wpf`, reads the
  cursor position on a timer, because the system owns the pointer during a drag.
- **Create and use the view on the UI thread.** Disposing it detaches it from the controller and the coordinator and does not dispose them.

The [tree list guide](https://github.com/Nickelony/Toolkit/blob/main/docs/TreeListGuide.md) owns the keys and the drag and drop, and its
[Windows section](https://github.com/Nickelony/Toolkit/blob/main/docs/TreeListGuide.md#windows) covers the rest of the package.

## License

MIT © 2018-2026 Kewin Kupilas.
