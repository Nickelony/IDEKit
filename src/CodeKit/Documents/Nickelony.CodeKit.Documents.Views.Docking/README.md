# Nickelony.CodeKit.Documents.Views.Docking

**The library-neutral core of the docking adapters of the editor layout**: it turns each edit of a docking library into operations of the `EditorLayout`, and it makes the library show the layout again. Floating windows and drop overlays then keep the rules of pinned tabs, the preview tab, and the question before unsaved text goes.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.Documents.Views.Docking.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.Documents.Views.Docking)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package references `Nickelony.CodeKit.Documents.Views.Layout`, `Nickelony.Toolkit.AsyncCoordination` and `Nickelony.Toolkit.Windowing`, and no UI-framework package and no docking library. A host takes an engine package over a library, such as `Nickelony.CodeKit.Documents.Views.Docking.Dock.Avalonia` or `Nickelony.CodeKit.Documents.Views.Docking.AvalonDock.Wpf`, which brings this one. A package for another library implements `IDockingTarget` over it.

## Getting started

```sh
dotnet add package Nickelony.CodeKit.Documents.Views.Docking --prerelease
```

```csharp
using Nickelony.CodeKit.Documents.Views.Docking;

var synchronizer = new DockingSynchronizer(layout, new MyDockingTarget(), dispatcher);

// The library reports an edit, and the layout decides what it means.
myLibrary.LayoutEdited += (_, _) => synchronizer.RequestReconcile();

// Show the layout once the wiring is done.
synchronizer.Realize();
```

## Remarks

- **The layout owns the editor area.** The library is a view of it, and a library edit is a proposal that the layout applies through its own operations, so a drop that breaks a rule is repaired in the library.
- **Objects are matched by reference.** `DockingMap` pairs each library pane, document and window with a group, a tab or a floating area, because the id of an element that a drop creates is the library's.
- **`Hold` delays a reconcile.** A gesture whose move loop pumps the dispatcher holds the reconcile until the drop ran.
- **`DockingLayoutStore` keeps named layouts.** A layout is the `EditorLayoutState` of the editor area and the text that the adapter returned for its panels, so a host saves, switches and deletes layouts by name and lists them in a menu of its own.
- **`DockingCloseCoalescer` makes a window one close.** The cancels of one dispatcher turn become one close of the set or of the area, so the user is asked once for each unsaved document.

The [docking guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DockingGuide.md) owns the flow of an edit and the surface of an engine package, and the [design note](https://github.com/Nickelony/Toolkit/blob/main/docs/DockingDesign.md) owns the reasons.

## License

MIT © 2018-2026 Kewin Kupilas.
