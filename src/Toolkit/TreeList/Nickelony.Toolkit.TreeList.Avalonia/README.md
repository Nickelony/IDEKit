# Nickelony.Toolkit.TreeList.Avalonia

**Avalonia view for the Nickelony tree list**: a virtualized list of rows with an expander, an inline rename box, selection, keys, and drag and drop within a tree, between trees and windows, and with the system.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.TreeList.Avalonia.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.TreeList.Avalonia)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The view draws the rows of a `Nickelony.Toolkit.TreeList` controller and reports the clicks, keys and drags of the user back to it. It draws only the rows of its viewport, so a list of a million rows costs the same as one of a hundred, and the Avalonia package shares its one source with the other toolkit.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.TreeList.Avalonia --prerelease
```

The view is a lookless control, and it draws its drop indicator with the controls of `Nickelony.Toolkit.DragAndDrop.Avalonia`, so the application adds the theme of each package to its styles once:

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
    IconGlyphs = key => key == "folder" ? "\u25A0" : "\u25A1",
};
```

## Remarks

- **The look is a theme.** `TreeListView` and `TreeListRowElement` are lookless controls with a Light, Dark and `HighContrast` entry for each key of `TreeListResourceKeys`, and a style or a theme of either type restyles the list. A list whose theme is not included logs one warning that names the address to include. The drop line, the drop highlight, the text beside the pointer and the drag preview are the controls of `Nickelony.Toolkit.DragAndDrop.Avalonia`, whose keys are `DragAndDropResourceKeys` and whose theme is included the same way, so one look serves a tree list and any other control that takes a drop.
- **High contrast is a variant that the host selects.** Fluent has none, so the host assigns `ThemeVariantResolver.Resolve(requested, PlatformSettings)` of `Nickelony.Toolkit.Theming.Avalonia` to `RequestedThemeVariant`.
- **Rows are drawn by the view, with text.** An icon is a string that `IconGlyphs` returns for the icon key of a row, such as an emoji or a glyph of an icon font; a host that wants images draws its own rows.
- **A drag out and a drop in go through the coordinator.** Trees that share one `DragHub` exchange items across windows and item types, and a tree with its own hub stays apart. The view hands the operating system exactly one effect.
- **Cut, copy and paste go through `TreeListFileClipboard`.** The view turns Control or Command with X, C and V into clipboard keys of the controller, and the clipboard reads and fills the files of the system clipboard, with the cut flag of a Windows file manager and of GNOME and KDE file managers; macOS has no cut flag, so a cut there pastes as a copy unless the file service made the cut itself.
- **The list is a tree to assistive technology.** Its rows on screen are tree items with a name, a selection and an expand state, and the peer of a row nests under the peer of the nearest row above it with a smaller depth, because Avalonia has no automation property for the level and a screen reader derives it from the nesting. The list keeps the focus on itself, because Avalonia lets no peer be the focused element, so a screen reader hears of a row through its selection.
- **The preview follows the pointer over any window and application on Windows, macOS and X11.** The preview, from `Nickelony.Toolkit.DragAndDrop.Avalonia`, reads the position of the pointer on a timer, because the system owns the pointer during a drag. Native Wayland tells a client the pointer only over its own windows, so there the preview is a layer in the window of the list, and the drop indicator carries the feedback elsewhere.
- **Create and use the view on the UI thread.** Disposing it detaches it from the controller and the coordinator and does not dispose them.

The [tree list guide](https://github.com/Nickelony/Toolkit/blob/main/docs/TreeListGuide.md) owns the keys and the drag and drop.

## License

MIT © 2018-2026 Kewin Kupilas.
