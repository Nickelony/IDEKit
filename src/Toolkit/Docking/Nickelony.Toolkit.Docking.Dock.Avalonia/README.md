# Nickelony.Toolkit.Docking.Dock.Avalonia

**The Dock adapter for the editor layout**: it shows the editor groups of an `EditorLayout` as document docks of Dock.Avalonia with floating windows and drop overlays, and hosts the panels of an application as tool docks beside them.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.Docking.Dock.Avalonia.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.Docking.Dock.Avalonia)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

A host that keeps its tabs in an `EditorLayout` and wants the layouts of an IDE takes this package. It references [`Nickelony.Toolkit.Docking`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Docking/Nickelony.Toolkit.Docking/README.md), `Nickelony.Toolkit.EditorGroups`, `Nickelony.Toolkit.AsyncCoordination` and `Nickelony.Toolkit.Windowing.Avalonia`, and `Dock.Avalonia` and `Dock.Model.Avalonia`, whose types appear in its surface. The `UiDispatcher` of the snippet is in `Nickelony.Toolkit.AsyncCoordination.Avalonia`, which the package does not bring, so a host adds that package or passes its own `IUiDispatcher`.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.Docking.Dock.Avalonia --prerelease
dotnet add package Nickelony.Toolkit.AsyncCoordination.Avalonia --prerelease
dotnet add package Dock.Avalonia.Themes.Fluent
```

```csharp
using Nickelony.Toolkit.AsyncCoordination.Avalonia;
using Nickelony.Toolkit.Docking;
using Nickelony.Toolkit.Docking.Dock.Avalonia;

// The application adds DockFluentTheme to its styles. The host answers what a tab shows.
var dock = new EditorDockPresenter(
	layout,
	closer,
	UiDispatcher.FromCurrent(),
	new EditorDockPresenterHooks { GetTitle = tab => titles[tab], GetContent = tab => editors[tab], IsDirty = tab => IsDirty(tab) }
);

dock.AddPanel(new DockedPanel { Id = "explorer", Title = "Explorer", Content = explorer, Side = DockedPanelSide.Left });

window.Content = dock.Root;
```

## Remarks

- **The layout owns the editor area.** A drag, a float, a dock back and a splitter are proposals that become operations of the layout, so the rules of pinned tabs, the preview tab and the order of use keep holding.
- **A close goes through the closer.** A tab closes through the `EditorTabCloser`, which asks before unsaved text goes, and a floating window closes as one operation.
- **A pinned tab does not close by accident.** Its document cannot close by a gesture of the library, so its tab has no close button and no middle click. The adapter draws no pin, so a host shows one through its title hook and offers Unpin and Close in its context menu. `EditorTabCloser.CloseAsync` and the close of a window still close it.
- **A tab shows no tooltip of the host.** Dock.Avalonia has no tooltip on the model of a document and none in its theme, so `EditorDockPresenterHooks` has no tooltip hook, as it has no icon hook. A `ToolTip.Tip` style on `DocumentTabStripItem` would need no template, but it must reach every floating window without touching the styles of the application and needs Avalonia tests, so it waits for a host that asks. Until then a host styles the tab items of its own application and binds `ToolTip.Tip` through the content it gave in `GetContent`.
- **A document stays in the editor area.** The drop overlays refuse a document dropped outside a document dock, and a panel only reorders inside its own tool dock.
- **Panels are the host's.** A panel is no tab of the layout: the host sets its side, its share and whether it is shown, and saves the text that `CapturePanels` returns beside the `EditorLayoutState` of the editor area, because the serializers of Dock fail to read back its Avalonia models. `RestorePanels` throws `ArgumentException` for a text it cannot read.
- **The presenter turns the document selector off.** Ctrl+Tab stays with the key bindings of the host.

The [docking guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DockingGuide.md) owns the flow of an edit and the surface of this package, and the [design note](https://github.com/Nickelony/Toolkit/blob/main/docs/DockingDesign.md) owns the reasons.

## License

MIT © 2018-2026 Kewin Kupilas.
