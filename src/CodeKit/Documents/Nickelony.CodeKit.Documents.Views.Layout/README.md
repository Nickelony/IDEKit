# Nickelony.CodeKit.Documents.Views.Layout

**The layout model of the editor area of an application**: the groups of tabs, the splits that arrange them, the floating areas, the close rules and the saved state, with no document store and no editor control.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.Documents.Views.Layout.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.Documents.Views.Layout)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package references `Nickelony.Toolkit.LocalPaths`, `Nickelony.Toolkit.AsyncCoordination` and `Nickelony.Toolkit.Windowing`, and no UI-framework package. A host that docks its documents and panels in a docking library takes it through the [docking adapters](https://github.com/Nickelony/Toolkit/blob/main/docs/DockingGuide.md) without the document stack, and a host that also keeps its documents in a store takes `Nickelony.CodeKit.Documents.Views` beside it.

## Getting started

```sh
dotnet add package Nickelony.CodeKit.Documents.Views.Layout --prerelease
```

```csharp
using Nickelony.CodeKit.Documents.Views.Layout;
using Nickelony.Toolkit.LocalPaths;

var layout = new EditorLayout();

layout.Changed += (_, _) => RedrawTabStrips(layout);
layout.TabClosed += (_, e) => ((MyView)e.Tab.Tag!).Dispose();

EditorTab tab = layout.Open(DocumentUri.FromLocalPath(path), tag: view);
layout.Pin(tab);

// A split shows the same document in a second group, with a view of its own.
layout.Split(tab, EditorSplitKind.Right, tag: otherView);

// The closer asks the host before the last tab of an unsaved document goes. The first argument after
// the layout says which documents are unsaved: a host with a document store passes
// coordinator.HasUnsavedChanges of Nickelony.CodeKit.Documents.Views.Coordination.
using var closer = new EditorTabCloser(layout, documentUri => unsaved.Contains(documentUri), ConfirmCloseAsync, dispatcher);

await closer.CloseOthersAsync(tab);
```

## Remarks

- **The layout names a document by its `DocumentUri` and keeps the view in `EditorTab.Tag`.** It makes no view and touches no control, so a host draws its tab strips from the layout.
- **The closer takes the unsaved check as a hook.** The package knows no document store, so the host says which documents have unsaved text, and the closer calls the hook on the thread of its dispatcher.
- **A floating area keeps its place as `WindowBounds`.** The host fits the bounds to the screens that exist with `WindowFitPlanner` of `Nickelony.Toolkit.Windowing` before the window shows.
- **The saved state is a record.** `Capture` returns an `EditorLayoutState` of the groups, the tabs and the floating areas, and `Restore` rebuilds them, asking the restorer of the host for each saved tab.

The [tabs and editor groups guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsTabsGuide.md) owns the layout, its operations, the close rules and the saved state, and the [docking guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DockingGuide.md) owns the adapters that show the layout in a docking library.

## License

MIT © 2018-2026 Kewin Kupilas.
