# Docking guide

`Nickelony.CodeKit.Documents.Views.Docking` keeps the [editor layout](DocumentViewsGuide.md#tabs-and-editor-groups) and the layout
of a docking library in step, so a host gets the floating windows, the drop overlays and the tool panels of the library and keeps the
pinned tabs, the preview tab, the order of use and the question before unsaved text goes. The layout owns the editor area, and the
library is a view of it. The [design note](DockingDesign.md) gives the reasons and what each library does.

The package names no library. An engine package implements one small surface over its library, and the package turns each edit of the
library into operations of the layout and makes the library equal the layout again.

## How an edit travels

1. **The library changes its own arrangement first**, during a drag or a command, and tells its adapter.
2. **The adapter asks for a reconcile** with `DockingSynchronizer.RequestReconcile`, which runs once after the call that raised the event
   has returned. `Hold` delays it while a gesture is half done, such as a window that a person drags.
3. **The synchronizer reads what the library shows** through `IDockingTarget.Describe` as a `DockingSnapshot`: a
   `DockingAreaSnapshot` for each window with its bounds, a tree of `DockingNodeSnapshot`s for the splits with their sizes, the panes
   with the strip order of their documents, and the focused pane.
4. **It applies the snapshot to the layout** with `Move`, `MoveToNewGroup` and one `Arrange`, so the layout applies its rules: a tab that
   moves into a group that already shows its document merges, and a pinned tab stays before the unpinned ones. A pane the library made gets
   a group, and a tab that was alone in its group keeps the group, so a floated group keeps its identity.
5. **It makes the library equal the layout** through `IDockingTarget.Realize` when the two differ, such as a merged tab or a tab put back
   before the pin border.

A change of the layout reaches the library through `Realize` without a reconcile. A library edit that arrives
while a reconcile is pending or held waits for it, because that reconcile reads the library first and repairs
it afterward. A `Realize` that a hold refuses asks for the reconcile that runs when the last hold ends. A group
or a floating area that the layout gained after the library last drew, and a group that the layout moved, keeps
its place in the layout through the reconcile, because the library shows no pane or window for it yet, or the
place it had before.

## The surface of an engine package

```csharp
public sealed class MyDockingTarget : IDockingTarget
{
    public DockingSnapshot Describe() => /* read the panes, splits and windows of the library */;

    public void Realize(DockingSnapshot wanted, DockingMap map)
    {
        // Create the library object of each element whose Key is null and bind it,
        // reuse the objects of the keys that stay, and remove what the snapshot lacks.
        map.Bind(pane.Group!, libraryPane);
    }
}

var synchronizer = new DockingSynchronizer(layout, new MyDockingTarget(), dispatcher);

myLibrary.LayoutEdited += (_, _) => synchronizer.RequestReconcile();

synchronizer.Realize();   // show the layout once the wiring is done
```

- **Panes, documents and windows are matched by object.** `DockingMap` pairs each library object with a group, a tab or a floating
  area by reference, because the id of an element that a drop creates is the library's and not ours.
- **A snapshot of the layout carries both sides.** `DockingPaneSnapshot.Group` and `DockingTabSnapshot.Tab` name the layout element, and
  `Key` names the library object that already stands for it, or is `null` while the library has none.
- **A size that is not a number reads as an equal share.** A snapshot of the library may carry the proportion of a dock that no layout
  pass has measured, and the synchronizer never writes one.
- **The edits that `Realize` makes are not proposals.** A library event that arrives while the synchronizer applies a change is ignored.
- **A library that shows no pane anywhere is realized, not read.** A reconcile before the first realize shows
  the layout instead of emptying it. A main area with no pane beside a window that has one is a change to read,
  and the main area keeps an empty group.
- **A panel that has the focus leaves the active group where it is.** `DockingSnapshot.ActivePaneKey` is `null`
  while a panel has the focus, and `LastActivePaneKey` names the editor pane that last had it. The synchronizer
  compares the active group of the layout with that pane, so a click in a panel leaves the editor area as it is,
  and a host command that activates another group reaches the library. A library that reports neither pane has
  no opinion.
- **A pane that took over the group of another pane stands for it.** A drop or a float of the only tab of a
  group makes a new pane for the group, and the pane that the library keeps empty is dropped from the
  arrangement.
- **A reconcile that fails is logged and the layout is shown over the library.** No exception leaves the posted
  call. A `Realize` that fails is logged and asks for a reconcile, so no exception reaches the host call that
  changed the layout. The synchronizer and the presenter take an optional `ILogger` that receives the fault.

## Closing a window

A library asks to close a window through one request for each document in it, or for the window, and the question about unsaved text is
asynchronous. The adapter cancels each request and hands it to a `DockingCloseCoalescer`, which closes everything that arrived in one
dispatcher turn through the `EditorTabCloser`: a single window by area, and any other set by tab. The person is asked once for each
unsaved document, and a `Keep` answer stops the rest.

## The Dock adapter

`Nickelony.CodeKit.Documents.Views.Docking.Dock.Avalonia` is the engine package over `Dock.Avalonia` and
`Dock.Model.Avalonia`. `EditorDockPresenter` wires the surface above, and its `Root` control goes into the window
of the application, which adds the `DockFluentTheme` of `Dock.Avalonia.Themes.Fluent` to its styles.

```csharp
var dock = new EditorDockPresenter(
    layout,
    closer,
    UiDispatcher.FromCurrent(),
    new EditorDockPresenterHooks { TitleOf = tab => titles[tab], ContentOf = tab => editors[tab] }
);

dock.AddPanel(new DockedPanel { Id = "explorer", Title = "Explorer", Content = explorer, Side = DockedPanelSide.Left });

window.Content = dock.Root;
```

- **The model of the layout.** One proportional dock holds the root node of the main area, and each floating area
  is a window of Dock whose root holds the root node of that area. A group is a document dock, a split is a
  proportional dock with a splitter between its children, and a tab is a document whose `Content` is the control
  that `ContentOf` answers once. The control stays the same while the tab changes group or window, so an editor
  keeps its text and its caret.
- **A document stays in the editor area.** The drop overlays refuse a document dropped on a tool dock or on an edge
  of the whole layout, because the layout owns the editor area.
- **A close goes through the closer.** The presenter cancels each close of a document or a window and runs it
  through the `EditorTabCloser`, so the question about unsaved text comes first. A window that a drop emptied
  closes without closing a tab, and a window that closes together with its owner closes none either. A close
  that faults, such as a hook that throws, is logged and leaves its tabs open.
- **A floating window keeps the bounds a person gives it.** The library raises no event for an edge resize or
  a snap of the window system, so the presenter asks for a reconcile on the `Resized` and `PositionChanged`
  events of the host window, and the layout takes the new bounds before the next change would put the window
  back.
- **The host stops the presenter before its window closes.** `Dispose` ends the following of the layout and
  releases the attachments of the windows that are still open, so the windows that close with the application
  leave the tabs open and the layout saves as it was.
- **Panels belong to the host.** A panel is no tab of the layout. The host gives its side, its share and whether it
  is shown, and the drop overlays let a panel only reorder inside its own tool dock. `CapturePanels` returns
  `DockedPanelState` records in the order of the tabs of each dock and `RestorePanels` puts them back, because
  the serializers of Dock fail to read back a layout of its Avalonia models. A host saves them beside the
  `EditorLayoutState` of `EditorLayout.Capture`.
- **The presenter turns the document selector off.** Ctrl+Tab stays with the key bindings of the host. The
  switch is `DockSettings.SelectorEnabled`, which holds for the whole process, and `Dispose` restores the value
  that the presenter found.
