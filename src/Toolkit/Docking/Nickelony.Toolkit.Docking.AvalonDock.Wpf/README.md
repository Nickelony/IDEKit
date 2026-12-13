# Nickelony.Toolkit.Docking.AvalonDock.Wpf

**The AvalonDock adapter for the editor layout**: it shows the editor groups of an `EditorLayout` as document panes of AvalonDock with floating windows and drop overlays, and hosts the panels of an application as anchorables that AvalonDock saves and restores.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Docking.AvalonDock.Wpf.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Docking.AvalonDock.Wpf)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

A WPF host that keeps its tabs in an `EditorLayout` and wants the floating windows of an IDE takes this package. It references [`Nickelony.Toolkit.Docking`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Docking/Nickelony.Toolkit.Docking/README.md), `Nickelony.Toolkit.EditorGroups`, `Nickelony.Toolkit.AsyncCoordination` and `Nickelony.Toolkit.Windowing.Wpf`, and `Dirkster.AvalonDock` 5.x with its XML serializer, whose types appear in its surface. The `UiDispatcher` of the snippet is in `Nickelony.Toolkit.AsyncCoordination.Wpf`, which the package does not bring, so a host adds that package or passes its own `IUiDispatcher`.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Docking.AvalonDock.Wpf --prerelease
dotnet add package Nickelony.Toolkit.AsyncCoordination.Wpf --prerelease
```

```csharp
using Nickelony.Toolkit.AsyncCoordination.Wpf;
using Nickelony.Toolkit.Docking;
using Nickelony.Toolkit.Docking.AvalonDock.Wpf;

// The host answers what a tab shows.
var dock = new EditorAvalonDockPresenter(
	layout,
	closer,
	UiDispatcher.FromCurrent(),
	new EditorAvalonDockPresenterHooks { GetTitle = tab => titles[tab], GetContent = tab => editors[tab], IsDirty = tab => IsDirty(tab) }
);

dock.AddPanel(new DockedPanel { Id = "explorer", Title = "Explorer", Content = explorer, Side = DockedPanelSide.Left });

window.Content = dock.Root;
```

## Remarks

- **The layout owns the editor area.** A drag, a float, a dock back and a splitter are proposals that become operations of the layout, so the rules of pinned tabs, the preview tab and the order of use keep holding.
- **A close goes through the closer.** A tab closes through the `EditorTabCloser`, which asks before unsaved text goes, and a floating window closes as one operation.
- **A tab may show an icon.** The `GetIcon` hook answers an `ImageSource` for a tab, and the header shows it at 16 pixels before the title; `null` shows none, and `Refresh` reads it again.
- **A tab may show a tooltip.** The `GetTooltip` hook answers what the tooltip of a tab shows, such as the path of its document, and `null` shows none; `Refresh` reads it again, and the tab shows it in every theme that gives the document pane an item container style. Without the hook the presenter leaves the `ToolTip` of a document to the host. The pin and the close button keep their own tooltips.
- **The menu of a panel may show icons.** The `GetPanelMenuIcon` hook answers an `ImageSource` for each `DockedPanelMenuItemKind`, such as `Float` or `Hide`, and `ShowDefaultPanelMenuIcons` in the options gives the items it leaves out the glyphs of the library, which follow the text color of the item and the keys of `EditorAvalonDockResourceKeys`; a host that sets neither sees the menu that the theme of AvalonDock draws.
- **A tab does not change size or move its title.** The tab has one padding and one margin in every state (`EditorAvalonDockPresenterTabPadding`, default `12,0,8,0`, and `EditorAvalonDockPresenterTabMargin`, default `0`; a change reaches the open tabs). The header ends in a slot of 16 by 16 pixels that is always reserved: a dot for unsaved text in every state, which turns into the close button (or the pin of a pinned tab) only while the pointer is over the slot; a tab with no unsaved text shows the close button while the pointer is over it or it is selected, and the pin of a pinned tab always. The header item of a tab is the adapter's own and covers the whole tab, and the close button is the adapter's too (`EditorAvalonDockPresenterOptions.CloseLabel` is its tooltip and accessible name, `EditorAvalonDockPresenterTabCloseGeometry` its glyph, and the two `...TabCloseBackground` keys its hover and pressed backgrounds, which the pin shares), so the theme of AvalonDock changes nothing about the size, the padding or the close glyph of the tabs of the editor area.
- **A pinned tab does not close by accident.** Its header shows the pin in place of the close button, a click on the pin unpins the tab, and the middle click does nothing. The pin has an explicit style, and `EditorAvalonDockPresenterOptions.UnpinLabel` (default "Unpin", `null` for none) is its tooltip and accessible name. A Close command that the host wires, `EditorTabCloser.CloseAsync`, and the close of a window, the close button of its frame included, still close it. The menu of AvalonDock, which shows while `GetContextMenu` answers `null`, disables Close for a pinned tab and spares it in Close All and Close All But This.
- **The tab strip never reorders the model.** The panel of AvalonDock moves the selected tab of an overflowing strip to the front, so the presenter replaces the template of the pane with one whose strip scrolls instead.
- **A panel is no tab of the layout.** AvalonDock owns its side, its size, auto-hide and floating, and `CapturePanels` returns the text that AvalonDock writes for them.
- **The bottom pane can span the whole width.** By default it stands under the editor column only. `new EditorAvalonDockPresenterOptions { SpanBottomFullWidth = true }`, passed to the presenter, runs it under the left and right panels too, and `RestorePanels` keeps the frame of the text it loads.
- **A restore reattaches the panels.** `RestorePanels` reattaches each panel by its id, drops what the application does not offer, adds a panel the saved text lacks, and sets the titles and the minimum sizes again, because the application owns them, whatever the saved text carries. The tabs of the editor area never come from that text. A text AvalonDock cannot read throws `ArgumentException`, and the layout stays as it was.
- **The presenter turns the document navigator off.** Ctrl+Tab stays with the key bindings of the host.
- **A floating window that closes gives the focus back.** The presenter focuses the content of the active tab,
  or the element that `GetFocusTarget` answers, so the keyboard does not stay on the window of the host.
- **A WinForms host enables the keyboard of a floating window.** It does so from `AttachWindow`, and the
  [docking guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DockingGuide.md) says how.
- **The tab strip and the tabs follow theme keys.** `EditorAvalonDockResourceKeys` names them, including the style of the button that lists the tabs of a pane, and a host merges its `DarkThemeUri` dictionary for a dark look. The title bars of the panels, the drop overlays and the floating windows stay with `DockingManager.Theme`.

The [docking guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DockingGuide.md) owns the flow of an edit and the surface of this package, and the [design note](https://github.com/Nickelony/Toolkit/blob/main/docs/DockingDesign.md) owns the reasons.

## License

MIT © 2018-2026 Kewin Kupilas.
