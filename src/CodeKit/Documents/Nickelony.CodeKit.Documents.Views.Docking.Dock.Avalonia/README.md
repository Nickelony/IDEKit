# Nickelony.CodeKit.Documents.Views.Docking.Dock.Avalonia

**The Dock adapter for the editor layout**, in the [`Nickelony.CodeKit`](https://github.com/Nickelony/Toolkit) family: it shows the editor groups of an `EditorLayout` as document docks of Dock.Avalonia with floating windows and drop overlays, and hosts the panels of an application as tool docks beside them.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.Documents.Views.Docking.Dock.Avalonia.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.Documents.Views.Docking.Dock.Avalonia)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

A host that keeps its tabs in an `EditorLayout` and wants the layouts of an IDE takes this package. It references [`Nickelony.CodeKit.Documents.Views.Docking`](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/Documents/Nickelony.CodeKit.Documents.Views.Docking/README.md), `Nickelony.CodeKit.Documents.Views.Layout`, `Nickelony.Toolkit.AsyncCoordination` and `Nickelony.Toolkit.Windowing.Avalonia`, and `Dock.Avalonia` and `Dock.Model.Avalonia`, whose types appear in its surface.

## Getting started

```sh
dotnet add package Nickelony.CodeKit.Documents.Views.Docking.Dock.Avalonia --prerelease
dotnet add package Dock.Avalonia.Themes.Fluent
```

```csharp
using Nickelony.CodeKit.Documents.Views.Docking;
using Nickelony.CodeKit.Documents.Views.Docking.Dock.Avalonia;

// The application adds DockFluentTheme to its styles. The host answers what a tab shows.
var dock = new EditorDockPresenter(
	layout,
	closer,
	UiDispatcher.FromCurrent(),
	new EditorDockPresenterHooks { TitleOf = tab => titles[tab], ContentOf = tab => editors[tab], IsModifiedOf = tab => IsDirty(tab) }
);

dock.AddPanel(new DockedPanel { Id = "explorer", Title = "Explorer", Content = explorer, Side = DockedPanelSide.Left });

window.Content = dock.Root;
```

## Remarks

- **The layout owns the editor area.** A drag, a float, a dock back and a splitter are proposals that become operations of the layout, so the rules of pinned tabs, the preview tab and the order of use keep holding.
- **A close goes through the closer.** A tab closes through the `EditorTabCloser`, which asks before unsaved text goes, and a floating window closes as one operation.
- **A document stays in the editor area.** The drop overlays refuse a document dropped outside a document dock, and a panel only reorders inside its own tool dock.
- **Panels are the host's.** A panel is no tab of the layout: the host sets its side, its share and whether it is shown, and saves them as `DockedPanelState` records beside the `EditorLayoutState` of the editor area, because the serializers of Dock fail to read back its Avalonia models.
- **The presenter turns the document selector off.** Ctrl+Tab stays with the key bindings of the host.

The [docking guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DockingGuide.md) owns the flow of an edit and the surface of this package, and the [design note](https://github.com/Nickelony/Toolkit/blob/main/docs/DockingDesign.md) owns the reasons.

## License

MIT © 2018-2026 Kewin Kupilas.
