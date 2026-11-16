# Docking - design rationale

A host that wants floating editor windows, drop overlays on every pane edge and tool panels takes AvalonDock
in WPF or Dock in Avalonia. This note decides how the editor layout of `Nickelony.CodeKit.Documents.Views`
reaches those libraries. It rests on the source of both libraries and on processes that drove each library in
its own window.

- The [layout page](DockingLayoutDesign.md) says who owns the editor layout and defines the model that the
  layout exposes to hosts and views.
- The [adapters page](DockingAdaptersDesign.md) says how each adapter realizes the layout in its library, and
  it holds the tool windows, the saved state, the gaps of each library, the packages and the rejected
  alternatives.

| Sections | Page |
| --- | --- |
| 1 Why adapters, 2 What the libraries do | This page |
| 3 Who owns the layout, 4 The editor layout model | [DockingLayoutDesign.md](DockingLayoutDesign.md) |
| 5 The adapters, 6 Tool windows, 7 Persistence, 8 The gaps of each library, 9 Packages and verification, 10 Rejected alternatives | [DockingAdaptersDesign.md](DockingAdaptersDesign.md) |

## 1. Why adapters

- **A docking library is a product.** Floating windows that survive a monitor that goes away, drop overlays,
  auto-hide panels, keyboard navigation and themes are long work in each of AvalonDock and Dock, and both keep
  shipping. A host takes them with an adapter instead of waiting for a docking family of ours.
- **The editor layout holds what neither library has.** Pinned tabs, the preview tab, the order of use and the
  question before the last tab of an unsaved document closes live in `EditorLayout`. Neither library has a
  pinned or a preview document (section 8), so a host that docks with a library alone loses those rules.
- **The seam is the cost.** The adapters keep the layout and the library in step in both directions, so a host
  gets the windows of the library and keeps the rules of the layout.

## 2. What the libraries do

The AvalonDock facts hold for `Dirkster.AvalonDock` 5.0.2, and for 4.74.1 wherever a row says nothing else.
The Dock facts hold for `Dock.Avalonia` and `Dock.Model.Avalonia` 12.1.0.13, and a later release exists that
no fact here covers. Section 9 pins the versions.

The **Basis** column says how a fact is known:

- **Measured** means a process drove its own window on a real desktop. The AvalonDock processes edited the
  layout model, ran the commands of the layout items and the serializer, and sent real mouse input that tore a
  tab out of its strip. The Dock processes called the factory and the manager of the library.
- **Source** means the fact is read from the source of the pinned release and no process confirmed it.

| Library | Basis | Fact | The rule that rests on it |
| --- | --- | --- | --- |
| AvalonDock | Measured | The layout is a tree: `LayoutRoot` holds a `LayoutPanel` of anchorable panes and a `LayoutDocumentPaneGroup`, which holds `LayoutDocumentPane`s of `LayoutDocument`s and nests with any number of children. A floating window is a `LayoutDocumentFloatingWindow` in `LayoutRoot.FloatingWindows` that holds a pane group of its own, so it can hold several panes. The bounds sit on the contents (`FloatingLeft`, `FloatingTop`, `FloatingWidth`, `FloatingHeight`) and read 0 and 0 for a window that was not moved. | A split has any number of children, a floating area holds a tree like the main one, and the adapter sets the bounds before it floats (sections 4 and 5.2). |
| AvalonDock | Measured | A model edit that equals a drop (a document added to another pane, a pane group built around a pane) raised `ElementRemoved`, `ElementAdded` and `Updated` on `LayoutRoot` and a `Parent` change on the content, and raised nothing on `DockingManager`. `DockingManager.LayoutChanged` is raised only when the whole layout is replaced. | The adapter observes `LayoutRoot` and reads the state it finds (section 3.2). |
| AvalonDock | Measured | A real drag of a tab out of its strip raised `ContentFloating` once, which cancels the float, then `LayoutFloatingWindowControlCreated`. `ContentFloated` was raised only after the move of the window ended, 2.2 s after the tear-off in the drive on 5.0.2, and the dispatcher ran during that time. | The adapter holds its reconcile while a window is being dragged (section 3.2). |
| AvalonDock | Source | A drag of a floating window starts the Win32 move loop (`WM_NCLBUTTONDOWN` with `HTCAPTION`), and the drop runs when the loop ends (`WM_EXITSIZEMOVE`, then `DragService.Drop`). `LayoutFloatingWindowControl.IsDragging` is public and is true until the drop ran. The drop targets edit the model and raise neither `ContentDocking` nor `ContentDocked`, and a window of documents that drops on an edge inserts the whole subtree of its panes. | A drop cannot be vetoed, so the adapter repairs a drop that breaks a rule of the layout, and the derive step handles a subtree (section 3.3). |
| AvalonDock | Measured | A command float raised `ContentFloating` and `ContentFloated` twice each. `DockAsDocumentCommand` raised `ContentDocking` and `ContentDocked` and put the document into a pane of the main area: the pane it came from was gone, so it joined the pane that remained. A direct `LayoutContent.DockAsDocument()` raised neither in 4.74.1 and raised `ContentDocked` in 5.0.2. | The adapter learns a dock from the layout and never from these events (section 3.2). |
| AvalonDock | Measured | Reordering tabs inside a pane calls `MoveChild`, which raises `CollectionChanged` of the children of the pane and no event of `LayoutRoot`, because `Updated` is raised only when an element changes its parent. `CanRepositionItems` of the pane blocks it, and `CanMove` of a document blocks the drag of its tab, a reorder of pinned tabs included. | The adapter follows the children of each document pane, and a reorder across the border of the pinned tabs is repaired and never blocked (section 3.2). |
| AvalonDock | Measured | `DocumentPaneTabPanel.ArrangeOverride` moves the selected tab of an overflowing strip to index 0 with `MoveChild`, and arranges again. The strip of a new floating window has no width on its first arrange, so the move happened at once for a tab that was not the first. With pinned tabs before it that move loops against the layout. | The adapter's template replaces the tab panel with one that scrolls and never reorders (section 5.2). |
| AvalonDock | Measured | `CloseCommand` of a layout item and `LayoutContent.Close()` both raised `DocumentClosing`, and its `Cancel` kept the document. An accepted close raised the model's `Closing`, `ElementRemoved`, `Closed` and `DocumentClosed` in that order. | The cancel is a synchronous flag, so the adapter cancels and runs the tab closer (section 3.2). |
| AvalonDock | Source | The close command of a floating window executes the close command of each of its documents in turn, so a window of several documents raises `DocumentClosing` once per document in one turn. | The adapter batches the cancels of a turn into one close of the area (section 3.2). |
| AvalonDock | Measured | With `DocumentsSource` a `LayoutDocument` got the item as `Content` and an empty `Title` and `ContentId`. Removing the item removed the document, a floating one included. Closing the document left its item in the source. | The adapter creates the documents itself (section 5.2). |
| AvalonDock | Measured | `XmlLayoutSerializer` wrote the floating windows with their sizes. Its callback gets each element, with the content of the layout it replaces when one has the same `ContentId`, and `Cancel` closed the element, took the empty panes and the floating window around it with it, and left the rest. | Panels persist through it with every document canceled (section 7). |
| AvalonDock | Source | `XmlLayoutSerializer.Deserialize` assigns a new `LayoutRoot` to `DockingManager.Layout`, and the manager raises `LayoutChanged`. | The adapter loads the panel file first and realizes the editor layout into the new root (section 7). |
| AvalonDock | Measured | Setting `IsMaximized` on a floating content left the window in its normal state for the 400 ms the process waited. | The adapter drives the window and reads its state back (section 5.4). |
| AvalonDock | Source | A drop area that holds a document pane is offered for a window of tools unless one of its anchorables sets `CanDockAsTabbedDocument` to false. | A panel sets it to false, so a panel never lands among the editor tabs (section 6). |
| AvalonDock | Source | Ctrl+Tab orders every document of the manager, floating ones included, by `LastActivationTimeStamp`. The model has no pinned, preview or modified state. | The gaps of section 8. |
| AvalonDock | Source | 4.74.1 offers `net5.0-windows7.0`, which a `net8.0-windows` project restores. 5.0.0 and 5.0.1 offer `net9.0-windows` and `net10.0-windows` only, and 5.0.2 adds `net8.0-windows`. The 5.x line moves the XML serializer into `Dirkster.AvalonDock.Serializer.Xml` and the themes into packages of their own. | The pin of section 9. |
| AvalonDock | Measured | `LayoutDocumentFloatingWindowControl` makes its content from the root group of its model when it initializes and follows only the children of that group. Adding a `LayoutDocumentFloatingWindow` to `LayoutRoot.FloatingWindows` after the manager loaded made no window, and `LayoutContent.Float` and `DockingManager.CreateFloatingWindow` did. | The adapter edits the root group in place and makes a window by floating the first document of an area (section 5.2). |
| AvalonDock | Measured | With `Application.ThemeMode` set to a Fluent theme of WPF, `OverlayWindow` found no template, and the first drag threw from `OnApplyTemplate` inside a window procedure, which ended the process with `0xC000041D`. Setting `DockingManager.Theme` to `GenericTheme` merged the generic dictionary into the resources of the overlay, and the drag worked. | The adapter applies `GenericTheme` (section 8). |
| AvalonDock | Measured | The serializer of 5.0.2 wrote `DockMinWidth` and `DockMinHeight` of a pane. A deserialized layout is a new `LayoutRoot` whose objects share nothing with the old one, a callback that canceled a document closed it, and the main area kept one empty pane. | A restore sets the minimums from the panels, clears the map of the objects of the old root, and shows the editor layout in the new root (section 7). |
| AvalonDock | Measured | `LayoutContent.Float` queues the show of the new window with `BeginInvoke` at `Send` priority. A window that the layout closed before that ran made the queued `Show` throw `InvalidOperationException` from the dispatcher, which ended the process. | The adapter makes the window with `DockingManager.CreateFloatingWindow` and shows it itself (section 5.2). |
| Dock | Measured | The layout is an `IRootDock` that holds `IProportionalDock`s (an orientation and any number of children split by splitters, each with a `Proportion`), `IDocumentDock`s of `IDocument`s and `IToolDock`s of `ITool`s. A floating window is an `IDockWindow` in `IRootDock.Windows` with a `Layout` root of its own and its `X`, `Y`, `Width`, `Height` and `WindowState`. Floating the only document of a dock moved the dock itself into the window. | A split has any number of children, and a group keeps its identity when it floats whole (section 4). |
| Dock | Measured | Every edit raises factory events. A move raised `DockableRemoved`, `DockableUndocked`, `DockableAdded`, `DockableMoved` and `DockableDocked` with the `DockOperation` (`Fill`, `Bottom`, `Window` and the like). A float added `WindowAdded` and `WindowOpened`. A move back with `MoveDockable` raised `WindowClosing`, `WindowClosed` and `WindowRemoved`. | The adapter learns every library edit from the factory (section 3.2). |
| Dock | Measured | The manager validates a drop with `bExecute` false and then executes with it true. A factory that implements `IDockDropPolicy` vetoes either call with `CanDrop(source, target, operation)`: a veto on hover returned false after one call, and an allowed drop called it four more times. A factory that implements `IDockOperationObserver` got one scope for the execution, completed once. `CanFloat` of a dockable set to false made a float do nothing, and `DockableClosing` and `WindowClosing` carry a cancel. | A rule of the layout can veto before a drop, and the reconcile of a drop runs when the scope completes (section 3.2). |
| Dock | Source | A drag that reorders tabs calls `factory.MoveDockable` directly and passes neither the drop policy nor the observer. The factory operations (`MoveDockable`, `SwapDockable`, `FloatDockable`, `CloseDockable`, `SplitToDock`, `RemoveDockable` and the others) are `virtual`. | The adapter overrides none of them: it follows their events, and a reorder that the drop policy never saw is repaired by the reconcile (sections 3.2 and 5.3). |
| Dock | Measured | A drop on an edge is made of three calls: an empty `IDocumentDock` is created, `MoveDockable(owner, newDock, dockable, null)` moves the document into it, and `SplitToDock(dock, newDock, operation)` splits. The result was a nested vertical `IProportionalDock` holding the two docks. | The adapter builds a split the same way (section 5.3). |
| Dock | Measured | `FloatDockable` added the window to the model and opened nothing until `DockControl.InitializeFactory` installed a host window locator. `DockAsDocument` turns a tool into a document, so it changed nothing on a document. | The adapter sets `InitializeFactory` (section 5.3). |
| Dock | Measured | `Dock.Serializer.SystemTextJson.DockSerializer` and the compatible `Dock.Serializer.DockSerializer`, each with the default list type and with `AvaloniaList<>`, wrote a layout of `Dock.Model.Avalonia` objects and failed to read it back (`$.Window.Resources`, an `IResourceDictionary`). A layout of `Dock.Model.Inpc` objects round-tripped, floating window and bounds included. `DockState` was not tried. | The editor layout never goes through it, and the panel path needs its own check (section 7). |
| Dock | Measured | With `ItemsSource` a document got the item as `Context`, a random GUID as `Id` and the title of the item, and closing the document removed the item from the source. | The adapter creates the documents itself, and matches docks by object and never by `Id` (section 5.3). |
| Dock | Measured | Setting `IDockWindow.WindowState` to maximized changed the model and left the host window in its normal state for the 450 ms the process waited. | The adapter drives the window and reads its state back (section 5.4). |
| Dock | Source | Ctrl+Tab opens a selector over every document of the control in order of activation. `IsModified` shows a marker in the tab. Pinning is the auto-hide of a tool, and no member of the document model says pinned to the front or preview. A dock's `Proportion` can be NaN before the first layout pass. | The gaps of section 8, and a NaN proportion reads as an equal share (section 5.3). |
| Dock | Source and code | The library models a tool as a document too (`Tool` implements `IDocument`), so a test for a document alone lets a tool through. | The drop policy of the factory tests the tool first (section 5.3). |
| Dock | Source | `Dock.Avalonia.AvalonDock` offers the AvalonDock namespaces over Dock models, and its own documentation defers full parity and reports that the floating events change on drop and not at the start of the drag. | Rejected in section 10. |

The measurements leave open some things that a live drive of the adapters checks: a real drag and drop in Dock,
how its tab strip behaves when tabs overflow, the drop of a torn-off window in AvalonDock (the drive on 5.0.2
stopped when the foreground window stopped being one of the process's windows, as its guard requires, after
the move loop had run), and the compatible serializer of Dock with `DockState`.
