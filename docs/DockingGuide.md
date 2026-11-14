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

A change of the layout reaches the library through `Realize` without a reconcile. A library edit that arrives while a reconcile is
pending or held waits for it, because that reconcile reads the library first and repairs it afterward.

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
- **A library that shows no pane is realized, not read.** A reconcile before the first realize shows the layout instead of emptying it.

## Closing a window

A library asks to close a window through one request for each document in it, or for the window, and the question about unsaved text is
asynchronous. The adapter cancels each request and hands it to a `DockingCloseCoalescer`, which closes everything that arrived in one
dispatcher turn through the `EditorTabCloser`: a single window by area, and any other set by tab. The person is asked once for each
unsaved document, and a `Keep` answer stops the rest.
