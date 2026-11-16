# Docking - design rationale

A host that wants floating editor windows, drop overlays on every pane edge and tool panels takes AvalonDock
in WPF or Dock in Avalonia. This note decides how the editor layout of `Nickelony.CodeKit.Documents.Views`
reaches those libraries. It covers who owns the layout, the members the layout gains so that either library,
or a view of our own, can draw it, the panels of a host, the saved layout, the gaps each adapter fills, the
packages and the rejected alternatives. It rests on the source of both libraries and on processes that drove
each library in its own window.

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

The measurements leave open some things that the adapters check on a live drive: a real drag and drop in Dock,
how its tab strip behaves when tabs overflow, the drop of a torn-off window in AvalonDock (the drive on 5.0.2
stopped when the foreground window stopped being one of the process's windows, as its guard requires, after
the move loop had run), and the compatible serializer of Dock with `DockState`.

## 3. Who owns the layout

### 3.1 The editor layout owns it

`EditorLayout` is the source of truth for the editor area: which documents are open, in which group and
window, in which order, pinned or not. The library is a view of it that the adapter keeps in step in both
directions, and no serializer of a library ever stores an editor tab.

- **The rules live once.** The pin border, the one preview tab of a group, the order of use, one tab per
  document per group and the question before unsaved text goes exist in the layout and in its tests. Neither
  library has them, so applying them over a library model needs a copy per engine, and the copies drift.
- **One saved format.** The serializers differ per library and per version: AvalonDock 5.x moves its XML
  serializer into a package and Dock's own failed to read its Avalonia model. Restoring a document that is
  gone is a callback in one and a manual cleanup in the other. The layout saves one document that reads the
  same in every engine.
- **The view can change.** The tab strips of the samples, a library and a docking view of our own draw the
  same layout, so a host moves from one to another without touching its tab rules.

### 3.2 A library edit is a proposal

Both libraries change their own layout first, during a drag or a command. The adapter turns each such edit
into operations of the layout, and the layout decides.

1. **The adapter learns that the library changed, and waits for the gesture to end.** AvalonDock raises
   `Updated` on `LayoutRoot`. Its drag runs a Win32 move loop that pumps the dispatcher, so a posted reconcile
   would see a half-floated window: the adapter holds while any `LayoutFloatingWindowControl.IsDragging` is
   true or the left button is pressed, and reconciles after the drop. Dock reports through the events of its
   factory; a drop reconciles when the scope of `IDockOperationObserver` completes, and any other operation
   reconciles in one posted call after its events were raised.
2. **It reads what the library shows**, as a description with no library type in it: the areas with their
   bounds, the groups with the strip order of their tabs and the active tab, and the splits with their sizes.
3. **It derives the operations** that turn the layout into that description, by the algorithm of section 3.3,
   and calls them. The layout applies its rules: a tab that moves into a group that already shows its document
   merges, a preview tab that arrives where one exists is kept, and a pinned tab stays before the unpinned
   ones.
4. **It makes the library equal the layout** when the result differs, such as a merged tab or a tab put back
   before the pin border. A flag keeps the edits of the adapter from being read as new proposals.

- **Dock vetoes before the drop.** The adapter's factory implements `IDockDropPolicy` and refuses a drop that
  would leave the editor area, so such a drop shows no target. The rules of the layout, such as the pin border,
  are not asked. A reorder bypasses the policy, and so does every call of the library that is no drop, so the
  adapter overrides no operation and repairs the library in the reconcile that the events of the operation
  request.
- **AvalonDock repairs after the drop.** Its drop targets raise nothing to cancel, so only the cancel of
  `ContentFloating` and the flags `CanFloat` and `CanClose` act early. `CanMove` blocks the drag of a tab
  altogether, a reorder of pinned tabs included, so the adapter never sets it to keep a pin border and repairs
  a reorder across the border instead.
- **A close is canceled and rerun.** Both libraries ask through a synchronous flag, and the question for
  unsaved text is asynchronous. The adapter cancels the close, runs `EditorTabCloser`, and when the layout
  raises `TabClosed` it removes the library element with a flag that lets that close through.
- **A close of a window is one close.** The close command of an AvalonDock window raises `DocumentClosing`
  once per document in one turn, and `WindowClosing` of Dock cancels the window. The adapter collects the
  cancels of one dispatcher turn into one set of tabs and runs a single `CloseAsync` of that set, or
  `CloseAreaAsync` for a window, so a `Keep` answer stops the rest and the person is asked once per unsaved
  document.

### 3.3 Deriving the operations

The adapter derives the operations from two things: the layout, and the description of step 2, whose panes,
windows and documents carry keys. The adapter keeps a dictionary from each library pane or dock **object** to
a group id, from each library window to an area id, and from each library document to its tab. It never
matches on the `Id` of a library element, which a drop of Dock creates on its own.

1. **Classify each tab.** A tab *stays* when its pane is its group and its index matches, is *reordered* when
   only the index differs, *moved* when its pane belongs to another known group, *moved into a new pane* when
   the pane has no group yet, *floated* when the pane stands in a window that has no area, and *lost* when the
   library does not show it any more.
2. **Apply the tab operations**, in this order. Reordered and moved tabs go through `Move(tab, group, index)`.
   The tabs of a new pane become one group, whether the pane stands in the main area or in a new window: the
   first goes through `MoveToNewGroup(tab, beside, Right)` with its old group as `beside`, which keeps the
   identity of the group when the tab was alone in it, and the others join it with `Move`. A lost tab is put
   back by step 4.
3. **Arrange.** The adapter builds an `EditorArrangement` from the description, with the id of the group of
   each pane and a fresh id for each new window, and calls `Arrange`. That one call sets the final shape: the
   order of the groups, the splits with any number of parts, their sizes, the floating area of each window and
   its bounds. A pane that took over the group of another pane, as a drop does for a tab that was alone in its
   group, stands for the group, and the empty pane it replaced drops out. A pane whose group the layout
   removed since then stands for nothing, because the layout already moved its tabs. A group or an area that
   the layout gained after the library last drew has no pane or window, so it keeps its place in the layout,
   and so does a group that the layout moved since: the adapter compares the layout with the layout as it
   last showed the library, and the place that differs is the layout's. A drop of a window that inserts a
   subtree of several panes is the same case, because every pane of the subtree is a group of the
   arrangement.
4. **Compare and repair.** The layout may differ from the description, because it merged a tab, kept a pin
   border or removed an emptied group. The adapter makes the library equal the layout and clears its flag.

Both libraries split with any number of children (`LayoutDocumentPaneGroup` and `IProportionalDock`), so the
description nests a split only when the orientation changes, and the layout never holds a split of the same
orientation inside another.

### 3.4 What it costs

- **The adapter diffs after every edit.** A person keeps few tabs open, so the diff is cheap, and it replaces
  the fine-grained change events that a layout would otherwise grow.
- **A repaired drop shows for a moment.** The library has already drawn the drop when the adapter moves the
  tab back, and a drop on the pin border of AvalonDock cannot be avoided.
- **Re-entrancy needs care.** The adapter edits the library from a handler of the library, so every edit goes
  through the held, posted reconcile and never runs inside an event.

## 4. The model change

Each change stands without either library, and a line after it says why. A change that serves one library only
is an adapter detail and sits in section 5. The model package names no library type, and the shape below adds
one reference, to `Nickelony.Toolkit.Windowing`, a leaf with no references of its own.

```csharp
namespace Nickelony.CodeKit.Documents.Views.Layout;

public enum EditorSplitKind { Right = 1, Down = 2, Left = 3, Up = 4 }   // the side the new group takes
public enum EditorSplitOrientation { Columns = 1, Rows = 2 }

public sealed class EditorSplit : EditorLayoutNode
{
    public EditorSplitOrientation Orientation { get; }                  // replaces Kind
    public IReadOnlyList<EditorLayoutNode> Children { get; }            // two or more, in order
    public IReadOnlyList<double> Sizes { get; }                         // one share per child, summing to 1
}

public sealed class EditorGroup : EditorLayoutNode
{
    public string Id { get; }                                           // opaque, unique, kept by Restore
    public EditorArea Area { get; }
}

public sealed class EditorArea
{
    public string Id { get; }                                           // opaque, unique, kept by Restore
    public EditorLayoutNode Root { get; }
    public IReadOnlyList<EditorGroup> Groups { get; }
    public bool IsFloating { get; }
    public WindowBounds? Bounds { get; set; }                           // floating areas only
    public bool IsMaximized { get; set; }                               // floating areas only
    public object? Tag { get; set; }                                    // the host's, never the adapter's
}

public sealed class EditorLayout
{
    public EditorArea MainArea { get; }
    public IReadOnlyList<EditorArea> FloatingAreas { get; }
    public IReadOnlyList<EditorGroup> Groups { get; }                   // main area, then floating areas

    public EditorTab Split(
        EditorTab tab, EditorSplitKind kind, object? tag = null, DocumentUri? documentUri = null);
    public EditorGroup MoveToNewGroup(EditorTab tab, EditorGroup beside, EditorSplitKind kind);
    public EditorArea Float(EditorTab tab, WindowBounds? bounds = null);
    public EditorArea Float(EditorGroup group, WindowBounds? bounds = null);
    public void MoveGroup(EditorGroup group, EditorGroup target, EditorSplitKind? kind);  // null merges
    public void SetSizes(EditorSplit split, IReadOnlyList<double> sizes);
    public void Arrange(EditorArrangement arrangement);
    public void SetTag(EditorTab tab, object? tag);                     // Tag becomes read-only

    public EditorLayoutState Capture();
    public void Restore(EditorLayoutState state, EditorTabRestorer restorer);
}

public sealed record EditorArrangement
{
    public EditorAreaArrangement Main { get; init; } = new();
    public IReadOnlyList<EditorAreaArrangement> Floating { get; init; } = [];
}

public sealed record EditorAreaArrangement
{
    public string? Id { get; init; }                                    // null: the layout assigns one
    public EditorArrangementNode Root { get; init; } = new();
    public WindowBounds? Bounds { get; init; }                          // floating areas only
    public bool IsMaximized { get; init; }                              // floating areas only
}

public sealed record EditorArrangementNode                              // a group, or a split of nodes
{
    public string? GroupId { get; init; }
    public EditorSplitOrientation? Orientation { get; init; }
    public IReadOnlyList<EditorArrangementNode>? Children { get; init; }
    public IReadOnlyList<double>? Sizes { get; init; }                  // null: equal shares
}

public sealed record EditorLayoutState
{
    public int Version { get; init; } = 1;
    public EditorArrangement Arrangement { get; init; } = new();
    public IReadOnlyList<EditorGroupState> Groups { get; init; } = [];
    public string? ActiveGroupId { get; init; }
}

public sealed record EditorGroupState
{
    public string Id { get; init; } = string.Empty;
    public IReadOnlyList<EditorTabState> Tabs { get; init; } = [];      // in strip order
    public string? ActiveDocument { get; init; }
    public IReadOnlyList<string>? RecentDocuments { get; init; }        // most recent first
}

public sealed record EditorTabState
{
    public string Document { get; init; } = string.Empty;
    public bool IsPinned { get; init; }
    public bool IsPreview { get; init; }
}

public delegate EditorTabRestoreDecision EditorTabRestorer(EditorTabState tab, string groupId);

public sealed record EditorTabRestoreDecision                           // a host's answer is a Decision
{
    public bool IsKept { get; }
    public object? Tag { get; }                                         // null: the host sets it later
    public static EditorTabRestoreDecision Keep(object? tag = null);
    public static EditorTabRestoreDecision Drop { get; }
}

public sealed class EditorTabCloser
{
    public Task<EditorTabCloseResult> CloseAsync(
        IReadOnlyList<EditorTab> tabs, CancellationToken cancellationToken = default);
    public Task<EditorTabCloseResult> CloseAreaAsync(
        EditorArea area, bool includePinned = false, CancellationToken cancellationToken = default);
}
```

### 4.1 Floating areas

An area is a root arrangement with a place of its own. `MainArea` is the one the host draws in its window, and
each floating area is a window that holds a group or a split of groups, so a person can split inside a
floating window as well.

- **`Float` takes a tab or a group out of the arrangement.** The tab keeps its pin, its preview state and its
  tag. Floating the only tab of a group floats the group, identity included.
- **Both areas keep the rules.** A floating area that loses its last tab leaves the layout, and `MainArea`
  always holds a group, so floating its only group leaves a new empty one behind.
- **`Bounds` and `IsMaximized` belong to floating areas.** The main area is the host's window, which the host
  places itself, so its `Bounds` stays `null` and setting it throws. Setting a value that differs raises `Changed`,
  so a host that saves the layout on `Changed` sees a window that moved.
- **`Groups` lists every group**, because find, rename and close all walk it and must see a floated tab. A
  host that draws the main area from `Groups` draws `MainArea.Groups` instead.
- **`ActiveGroup` may stand in a floating area**, and the window of that area has the focus then.

Why the model needs it without AvalonDock or Dock: floating documents are a goal in their own right. A person
puts a document in its own window, and every operation that walks the layout (find a tab, rename a document,
close all, save) must see that tab. Without the concept each host keeps a second list of tabs that the layout
cannot reason about.

### 4.2 Four edges and an orientation

`EditorSplitKind` gains `Left` and `Up`, and `EditorSplit.Kind` becomes `Orientation`.

Why the model needs it without AvalonDock or Dock: a drop on any edge of a group and a split command in any
direction are basic to a tab-strip user interface, and Visual Studio Code offers split left and split up.
`Kind` names the side of the new group and the orientation at once, so a split whose new group comes first has
no honest value.

### 4.3 Splits with any number of parts

`EditorSplit` holds `Children` and `Sizes` in place of a first part, a second part and a ratio.

- **A split never holds a split of the same orientation, and never holds fewer than two children.** `Split` of
  a group inside a split of its own orientation inserts a sibling after it and shares its size, and a split of
  the other orientation nests. A group that closes leaves its sizes to its neighbors, and a split left with
  one child is replaced by that child.
- **`SetSizes` takes one positive, finite share per child** and normalizes them to sum to 1. A change under a
  millionth of a share changes nothing and raises nothing, so a splitter that reports every pixel does not
  flood `Changed`.

Why the model needs it without AvalonDock or Dock: three columns of editors are one split of three parts, and
a layout of binary splits can only say them as a nest of two that no person arranged, which the sizes of a
splitter drag then distort. A person who drags a splitter changes a size that must survive a redraw and a
restart, and the grids of the samples lose it when the arrangement changes because the layout has nowhere to
keep it.

### 4.4 Move a tab or a group

`MoveToNewGroup` moves the tab itself to a new group beside another, and `MoveGroup` moves a whole group
beside another group, into another area, or, with a `null` kind, into the strip of the target. A group that
was the whole of a floating area closes the area.

Why the model needs it without AvalonDock or Dock: dragging a tab to the edge of a group moves that tab, and
`Split` makes a second tab for the document and leaves the first. Done with `Split` and a close, a move loses
the pin and the tag and asks the closer about unsaved text. Moving a group keeps its tabs, order of use and
identity, which dock back and a menu command "move group right" need in any view. A group that holds only the tab it is
moved beside stays where it is, and a group moved beside itself changes nothing. `Select` shows a tab in its group
without making the group active, which a view needs for a pane that has no focus.

### 4.5 Arrange

`Arrange` reshapes the existing groups to a target arrangement and keeps every tab.

- **A group named by the target keeps its tabs** and takes the place the target gives it, in any area. Areas
  match by id, and a floating area that the layout lacks is created.
- **A group the target omits merges its tabs** into the first group of the main area, by the usual merge rule,
  and leaves. When the omitted group was the active one, the first group becomes the active group and shows the
  tab the omitted group showed. A group id the layout lacks is created empty. An arrangement may hold empty
  groups, which stay until a tab arrives or the next arrangement drops them.
- **The result is normalized** as section 4.3 says, and `MainArea` keeps a group. The call raises `Changed`
  once, and `TabClosed` only for a tab that merged into a group that already showed its document.
- **A target the layout cannot read changes nothing.** A node that is both a group and a split or neither, a
  split with fewer than two children or with sizes that do not match them, a group named twice, and an area id
  named twice throw `ArgumentException`.

Why the model needs it without AvalonDock or Dock: layout presets ("two columns", "editor above output") and
"reset the layout" reshape the groups a person already has without losing a tab, and a view of any kind needs
the same operation to apply an arrangement that it read from a window system or a settings file. `Restore`
builds on it, and so does the derive step of the adapters.

### 4.6 Identities

`EditorGroup.Id` and `EditorArea.Id` name a group and an area within a layout and are kept by `Restore`. An
arrangement may leave an area id `null`, and the layout assigns one.

Why the model needs it without AvalonDock or Dock: a saved layout names the active group and the tabs of each
group, and a host that keeps something per group or per window, such as a command that focuses a group or the
window that shows an area, needs the same group and area after a restore. Object identity ends with the
process.

### 4.7 Capture and restore

`Capture` writes the layout as plain records that the host serializes with its own context, and `Restore`
rebuilds the layout from them.

- **`Restore` runs in four steps.** It creates the groups of `Groups` with their ids, asks the restorer for
  each tab, removes the groups that ended empty, prunes the arrangement of the removed ids, and arranges. The
  restorer answers `EditorTabRestoreDecision.Drop` for a document that is gone and `Keep(tag)` for one that remains.
- **A null tag is valid.** A host that makes a view lazily answers `Keep()` and later calls `SetTag`, which
  stores the tag and raises `Changed`. `EditorTab.Tag` becomes read-only, so every change of a tag reaches a
  view that draws the layout.
- **The host makes the views first.** The restore is synchronous so that no handler sees a half-built layout,
  and it replaces the old layout without asking about unsaved text: every old tab closes and raises
  `TabClosed`, and `Changed` follows once. A host calls it at start or after its own close of every tab.
- **A state the layout cannot read changes nothing.** `Restore` throws `ArgumentException` for a version it
  does not know, the unreadable arrangements of section 4.5, a group state whose id the arrangement lacks, and
  a duplicate group id, and the host opens its defaults. It repairs what it can: missing sizes become equal
  shares, sizes that do not sum to 1 are normalized, pinned tabs move first, a group keeps its first preview
  tab, and a document text that is no URI or a second tab of one document in a group is dropped without asking
  the restorer.
- **`Bounds` reuses `WindowBounds`**, the pixel rectangle that `WindowFitPlanner` already fits to the monitors
  that exist, so a floating group saved on a monitor that is gone reopens on one that exists. The adapters
  convert between that rectangle and the numbers of a library through the windowing adapters (section 5.4).

Why the model needs it without AvalonDock or Dock: the tabs a person had open, where they stood, which were
pinned and in which window are state worth restoring in any host, and the samples keep only a flat list of
keys today. A restore that drops missing documents belongs with the rules that collapse an empty group, so it
is an operation of the layout and not code of each host.

### 4.8 Closing a set of tabs or a window

`EditorTabCloser` gains `CloseAsync` for a set of tabs and `CloseAreaAsync` for the tabs of an area. Both run
as one operation: the host is asked once per unsaved document, one at a time, and a `Keep` answer stops the
rest. A separate name keeps `CloseAllAsync(null)` unambiguous.

Why the model needs it without AvalonDock or Dock: a window is a unit of closing in any view that has windows,
and a host that closes the tabs of a window with one `CloseAsync` per tab asks in an order nobody chose and
keeps closing after a person kept a document.

### 4.9 Evolution and what stays out

The shape follows the [evolution rules](ArchitectureGuide.md#evolution-after-publication):

- **The new types and members are additive**, and so is a new optional `init` property of a state record. The
  records have no positional parameter and no `required` member, so they grow by an optional property.
- **The changed members are breaking**, which is why they land before the first release: `EditorSplitKind`
  stays a closed set of four edges, `EditorSplitOrientation` a closed set of two, `EditorSplit` trades `Kind`,
  `First`, `Second` and a ratio for `Orientation`, `Children` and `Sizes`, and `EditorTab.Tag` loses its
  setter.
- **The saved format is persisted state.** A release that raises `Version` reads the older one too, as the
  persisted-format rule asks.

The model gains no panel or tool concept, no event per kind of change, no id of a library and no window
object. The panels of a host are not tabs (section 6), and a docking view reads `Changed` and diffs.

## 5. The adapters

### 5.1 The seam

A neutral package holds the part that names no library: the description of a library's state, the reconcile of
sections 3.2 and 3.3 and a fake library for tests, so the logic of an edit is tested with no window. Each
engine package implements one surface over its library: it realizes the layout in the library, describes what
the library shows and reports that it changed. The packages and their order are in section 9.

### 5.2 AvalonDock

| Layout | AvalonDock |
| --- | --- |
| Main area | The `LayoutDocumentPaneGroup` in the center of `LayoutRoot.RootPanel`, with the panels around it |
| Split | A nested `LayoutDocumentPaneGroup`, `Horizontal` for columns and `Vertical` for rows, with the sizes as the star `DockWidth` or `DockHeight` of its children |
| Group | A `LayoutDocumentPane`, kept in a dictionary from the pane object to `EditorGroup.Id` |
| Tab | A `LayoutDocument` that the adapter creates, with the view of the tab as `Content`, a tab key as `ContentId`, and the title, tool tip, `CanClose` and `CanFloat` from the tab |
| Floating area | A `LayoutDocumentFloatingWindow` in `LayoutRoot.FloatingWindows`, and its bounds set on every content in it before it shows |
| Active tab and group | `IsSelected` of the document and `ActiveContent` of the manager |

- **The adapter creates the documents and does not use `DocumentsSource`.** The source needs a style to bind
  the title, and a closed document stays in it, while a tab already has the view and the state the adapter
  needs.
- **The adapter's template replaces the tab panel.** The default panel moves an overflowing selected tab to
  the front (section 2), which fights the strip order of the layout. The replacement scrolls or wraps and
  never reorders; a drop of a tab on a strip still inserts at the index the pointer names.
- **The adapter's templates read theme keys, and the theme of the library stays the host's.** The pane
  template, the tab template and the header carry the look of the strip and the tabs, so they follow the
  Light, Dark and Classic dictionaries of the package. A mapping of those keys onto the brushes of each theme
  package would copy values that move with the release of the package, so the adapter ships none, and
  `DockingManager.Theme` themes the chrome of the library.
- **A view stays alive across moves.** The `Content` object never changes while a document moves between panes
  and floats, which the measurements did without an exception; a live drive with an editor confirms the caret
  and the text.
- **The adapter reads `LayoutRoot`.** `ElementAdded`, `ElementRemoved` and `Updated` start the held reconcile, and so
  does a change of the children of each document pane, which a reorder needs. `DocumentClosing` is the place that
  cancels. A mixed split needs `AllowMixedOrientation`, which the adapter turns on.
- **The adapter edits the groups of the library in place.** A floating window follows its root group, so the adapter
  changes the children of that group and never replaces it, and it makes a window from the first document of its area
  through `DockingManager.CreateFloatingWindow` and shows it itself (section 2).

### 5.3 Dock

| Layout | Dock |
| --- | --- |
| Main area | One `IProportionalDock` in the root dock, with the panels as `IToolDock`s beside it |
| Split | A nested `IProportionalDock` with an orientation, with the sizes as the `Proportion` of its children |
| Group | An `IDocumentDock` with `CanCreateDocument` false, because new documents are commands of the host |
| Tab | A `Dock.Model.Avalonia` `Document` with the view as `Content`, and `Title`, `IsModified` and `CanClose` from the tab |
| Floating area | An `IDockWindow` in `IRootDock.Windows` with a `Layout` root, and its bounds as `X`, `Y`, `Width` and `Height` |
| Active tab and group | `ActiveDockable` of the dock and the focused dockable of the factory |

- **The model is `Dock.Model.Avalonia`.** A document holds its view control as `Content` and detaches it from
  the control that showed it when the document moves. `Dock.Model.Inpc` reads back its own serialization, but
  it draws a document from a `Context` through a template, so a view held in a tab would need a recycling
  template. Only the panel serializer of section 7 pays for that choice.
- **The factory is a subclass** of `Dock.Model.Avalonia.Factory` that implements `IDockDropPolicy`,
  `IDockOperationObserver` and `IDockWindowClosePolicy` and overrides no operation (section 3.2), and the control
  sets `InitializeFactory`.
- **The drop policy keeps a document in the editor area.** A document may drop on a document dock or on a
  document, a panel may only reorder inside its own tool dock, and every target at the edge of the whole layout is
  refused. The reconcile waits while the observer reports one drop, because the first call of a drop leaves the
  document in a dock that no layout holds yet.
- **No operation of the library is overridden.** Every edit raises the same events, so the adapter
  follows `DockableMoved`, `DockableDocked`, `WindowAdded` and the others, cancels `DockableClosing` and
  `WindowClosing`, and lets a window that a drop emptied close without a question.
- **Docks match by object.** The adapter keeps a dictionary from each `IDocumentDock` object to a group id and
  from each `IDockWindow` object to an area id, because the `Id` of a dock that a drop creates is the
  library's and not ours.
- **The docks the adapter holds never collapse.** The library replaces a dock that is collapsable and left with one
  child by that child, as it removes the empty dock that a drop made, so the editor area, the center and the frame
  set `IsCollapsable` to false. Otherwise the adapter would read a dock that has left the tree and show a
  tab as lost.
- **A tab keeps its document for its life.** The adapter makes the document of a tab once and asks the host for the
  content once, even when a reconcile read the library at a moment that showed the document in no dock. The
  next realize drops the document of a tab that closed, so a host that keeps its closed tabs, such as a list to
  reopen, does not keep their controls alive.
- **The library builds a split from a drop on an edge** by creating an empty `IDocumentDock`, moving the document
  into it with `MoveDockable`, and calling `SplitToDock` with that dock and the `DockOperation`. When the parent
  holds the same orientation, it inserts the new dock as a sibling instead of nesting it, so the adapter reads a
  container with several children as a split, and it builds the trees it shows itself.
- **A proportion that is NaN reads as an equal share**, and the adapter writes finite numbers only.
- **The adapter reads the factory events** (section 2) and cancels with `DockableClosing`, `WindowClosing` and
  the drop policy.

### 5.4 Floating windows and focus

- **A window opens through the library and the adapter hooks it.** AvalonDock raises
  `LayoutFloatingWindowControlCreated` for a WPF window and Dock raises `WindowOpened` for an Avalonia host
  window. The adapter hands that window to the host, which attaches its key binding dispatcher and its command
  bindings, and it ends the attachment when the window closes, because a floating window is a window of its own
  with its own input. The Dock adapter does this through `EditorDockPresenterHooks.AttachWindow`.
- **The adapter drives the window state.** Writing the maximized flag of either library left the window
  unchanged in the measurements, so the adapter maximizes the window and reads `WindowState` back into
  `EditorArea.IsMaximized`.
- **Bounds of an open window go through the windowing adapters.** `WindowBounds` holds the pixels of the virtual
  desktop, and the libraries keep device-independent units that depend on the monitor. The adapter reads the
  bounds of a window that is open with `GetBounds` and fits wanted bounds with `FitToScreens` of
  `Nickelony.Toolkit.Windowing.Wpf` or `.Avalonia`, so a restored window opens on a monitor that exists. A
  maximized window reads as the bounds it returns to, so a layout saved meanwhile reopens it at those bounds. A
  window that has no host window yet has only the numbers of the model, which the Dock adapter reads and writes
  as the same pixels and corrects through the host window once it opens.
- **A person who resizes or moves a window raises no event of the library.** An edge resize, a snap and a move
  by the window system change the host window only, so the Dock adapter asks for a reconcile on the `Resized`
  and `PositionChanged` events of the host window, and the layout takes the new bounds before its next change
  would put the window back.
- **`EditorArea.Tag` is the host's.** The adapter keeps its own map from an area to its window.
- **Focus follows the library.** The active content of AvalonDock and the focused dockable of Dock become
  `EditorLayout.Activate`, so `ActiveGroup` is the group of the window that has the focus. A panel that has the
  focus is no focused pane: the snapshot reports none and names the pane that last had the focus, the layout keeps
  its active group, and a realize leaves the focus of the panel alone while that pane is the active group and the
  editor area shows the document it showed when the panel took the focus. A host command that activates another
  group is not a click in a panel, so the realize moves the focus to that group. A dock with no document is no
  focused pane either, because no tab can make its group active, and the focus that the library keeps on the empty
  dock of the main area while the active group stands in a window would otherwise differ from the layout after
  every realize.
- **A realize runs the layout pass before it sets the focus.** The control of a rebuilt dock writes the active
  document of its dock to the model when the pass makes it, and the library focuses the document that the last
  write named. The Dock adapter runs the pass inside the realize, where it ignores those events, so the focus that
  it sets afterward stays, and a pane that the library focused on its own does not undo a change of the active
  group.

## 6. Tool windows

The panels of a host (the explorer, the problems list, the output) are not tabs of the layout. The adapter
registers them by id with a title, the content and a default side. AvalonDock owns their sides, sizes,
auto-hide and floating, and persists them, and the Dock adapter keeps their sides, shares and visibility itself.

- **AvalonDock holds a panel as a `LayoutAnchorable`**, and Dock as a `Tool` in a `ToolDock`.
- **A panel never lands among the editor tabs.** An AvalonDock panel sets `CanDockAsTabbedDocument` to false,
  and the drop policy of the Dock adapter refuses a tool on a document dock (section 5.3).
- **The adapter manages the registration and nothing else.** It shows, hides and activates a panel by id, and
  it never reads a panel's geometry, so the host keeps its own panel classes.
- **Dock panels are the host's to place.** A `DockedPanel` names its side, its share and whether it shows, the
  panel stands in a tool dock on that edge, and it neither floats nor pins. The host changes the side by
  `RestorePanels`, and a person only reorders panels inside a tool dock.
- **A page that wants to be a tab is a document.** A settings page or a diff opens as a view in the layout
  like an editor does and follows the rules of a tab.

## 7. Persistence

The layout of the editor area is saved in the state folder of the workspace and the library saves only what
the library owns.

- **`EditorLayoutState` is a state file.** The host serializes it with a source-generated context into a file
  such as `editor-layout.json` through `WorkspaceStateStore`, as the
  [workspace state guide](WorkspaceStateGuide.md) shows. The model package takes no serializer, and a guard
  lets only the commands package reference `System.Text.Json`.
- **AvalonDock saves its panels with the library serializer.** The file holds the document panes of the library too,
  and every document is canceled when the file loads, so no tab comes from it. AvalonDock's callback closes a
  canceled element and its empty panes, which the measurements confirmed.
- **Dock saves its panels as records of the adapter.** Its serializers failed to read the Avalonia model
  (section 2), so `CapturePanels` returns an id, a side, a share and a visible flag for each panel, and
  `RestorePanels` puts them back. The host writes them beside the `EditorLayoutState` in the same state file.
- **A restore runs in order.** The host reads the state, finds which documents still exist and makes a view
  for each tab that remains. For AvalonDock the host loads the panel file first, because the deserializer
  assigns a new `LayoutRoot` to the manager and the adapter realizes the layout into it when the manager
  raises `LayoutChanged`. Then the host calls `Restore` with a restorer that drops the others, and the adapter
  fits each floating window to the monitors. The adapter shows the editor layout again in the new root, so a host
  may also call `RestorePanels` after `Restore`.
- **A host that reopens its tabs by other means arranges them.** The Avalonia sample opens each remembered file
  through its own tab state, moves those tabs into the saved groups with `Move` and `MoveToNewGroup`, and hands
  the saved shape to `Arrange`. `Restore` fits a host that opens its tabs from the layout state alone.
- **Named layouts are records beside the state file.** `DockingLayoutStore` of the neutral package keeps a layout for each
  name as an `EditorLayoutState` and the text that the adapter of the library returned for its panels, never an
  object of the library, so a layout saved with one version of a library restores with the next. A switch is a restore
  of that pair, and a restore that meets an id of a panel that the application does not offer, or lacks one that it
  offers, ends as the bullets above say. The default layout is the state the host last saved while no named layout
  was in force.
- **A document that is gone is dropped by the restorer.** A group left with no tab collapses by the usual
  rule, a floating area left with no tab is not created, and the active group falls back to the first group
  that holds a tab.

## 8. The gaps of each library

| Gap | AvalonDock | Dock | The adapter |
| --- | --- | --- | --- |
| Pinned tabs | None in the model | None for documents | Shows a pin glyph from the tab and keeps the border by the repair of section 3.2; the Dock adapter leaves the glyph to the title hook of the host |
| Preview tab | None | None | Sets a property that the header template reads for the italic header; the Dock adapter leaves a note in the title to the title hook of the host, because the document header has no italic style |
| Ctrl+Tab | A manager-wide navigator, `ShowNavigator` | A selector of the control, `DockSettings.SelectorEnabled` | Turns both off and routes Ctrl+Tab through the key bindings to `EditorLayout.ActivateRecent`, the order of use of the active group |
| Dirty marker | None in the model | `IsModified` draws it | Sets `IsModified` and the header text from the state of the document store |
| Context menus | The commands act on the library model | Built-in menus | Fills the menu of the document header with the items that the host answers for the tab (AvalonDock); keeps the menus of Dock, because each of its commands raises the events that the closer and the reconcile already take |
| Tab strip overflow | The default panel reorders | Not measured | Replaces the panel (AvalonDock); checks the strip on a live drive (Dock) |
| Theme | A `Theme` of its own, per variant | `DockFluentTheme` and its tokens | Applies `GenericTheme`, which a host replaces with a theme package of its own (AvalonDock), and draws the tab strip and the tabs from keys of its own; the theme of Dock follows the theme variant of the application, which a live drive confirmed with Light and Dark |
| Floating-window focus | A WPF window per float, with its own input | An Avalonia host window per float | Hooks each window as it opens (section 5.4) |
| Maximize | The window state | The window state | Drives the window and reads it back |

## 9. Packages and build order

The adapters belong to the `CodeKit` family because they need `EditorLayout`. The id of an adapter names the
library and then the engine, because the guard that tells the engine of a library reads the last word of its
name, and because the neutral package takes the plain name `Docking` and leaves the names `Docking.Wpf` and
`Docking.Avalonia` free for a docking view of our own. No adapter of a third-party UI library exists in the
repository to copy, so this pattern is the first.

| Package | Holds | References |
| --- | --- | --- |
| `Nickelony.CodeKit.Documents.Views.Docking` | The description, the reconcile and the fake library | `Nickelony.CodeKit.Documents.Views` |
| `Nickelony.CodeKit.Documents.Views.Docking.AvalonDock.Wpf` | The surface over `Dirkster.AvalonDock` | The neutral package and the library |
| `Nickelony.CodeKit.Documents.Views.Docking.Dock.Avalonia` | The surface over `Dock.Avalonia` and `Dock.Model.Avalonia` | The neutral package and the libraries |

- **The versions are bounded ranges** in `Directory.Packages.props`, because the types of a library appear in
  the public surface of its adapter. The range starts at the version the adapter is built and tested against
  and stops below the next major.
- **AvalonDock's floor is 5.0.2.** It is the first release of the 5.x line with `net8.0-windows`, and the
  measurements behave the same on it and on 4.74.1 apart from the rows above. A host on the 4.x line moves
  with the adapter: the XML serializer lives in `Dirkster.AvalonDock.Serializer.Xml`, and the themes in
  packages of their own.
- **Dock's floor is 12.1.0.13.** It needs Avalonia 12.1.4, so the floor of the Avalonia range of the repository is
  12.1.4, because a project that resolved a lower release fails to compile against Dock. A later release of Dock
  exists and is not measured, so the floor moves only with a rerun of the checks.

The build runs in this order:

1. **The model change** in `Documents.Views`, with its tests, the reference to the windowing package, the
   dependency diagram and its guard table, the strips of the samples moved onto `Orientation` and `Children`,
   and the document views guide.
2. **The neutral package**, with headless tests that replay the sequences measured here: a drop that merges, a
   subtree dropped from a window, a reorder across the pin border, a canceled close of a window, a float, a
   dock back and a restore with missing documents.
3. **The AvalonDock adapter**, driven live with real input: the drop overlays, the move loop and the hold of
   the reconcile, a restored floating window through `LayoutRoot.FloatingWindows`, the tab panel, the header
   template, the key bindings of a floating window and the theme keys.
4. **The Dock adapter**, driven live the same way: a real drag and drop on the drop compass, a float and a dock
   back, the drop policy, the panel records, the theme variant and the selector turned off.
5. **The samples** dock their editor groups and panels in the library of their engine, and save and restore
   the layout through the workspace state.

## 10. Rejected alternatives

- **The library owns the layout and our rules apply over it.** Rejected: pinned tabs, the preview tab, the
  order of use and the closer would be written against two models that have none of them, and the saved format
  would follow each library and version.
- **A split: the library owns geometry and the layout owns membership.** Rejected: a group would exist in two
  places with two identities, the saved state would be two files that must stay in step, and the layout would
  learn a group from the library as it learns a tab, so the observation cost of the chosen design remains with
  none of its benefit.
- **Binary splits with a ratio.** Rejected: both libraries split with any number of parts, so a third pane
  would become a nest that no person arranged, and the adapter would rotate that nest on every drop.
- **A wrapper that maps the keys of the host onto the brushes of the theme of the library.** Rejected: the
  brushes of a theme package are built from its own palette and renamed between releases, so the wrapper would
  copy values that it cannot read from a stable contract. A host picks a theme package for the chrome of the
  library, and the adapter's keys carry the parts it ships.
- **A docking family of our own.** Rejected: floating windows, drop overlays, auto-hide and themes are long
  work that both libraries already do and maintain. The layout above is the part a view of our own needs
  anyway, so such a view would be one more adapter over the same layout.
- **One adapter over the AvalonDock API for every engine**, through `Dock.Avalonia.AvalonDock`. Rejected: it
  saves the Dock adapter but ties Avalonia to a compatibility layer whose documentation defers full parity and
  whose floating events differ from the original, adds a dependency, and gives a host two docking namespaces
  on Avalonia.
- **The library serializer as the saved state.** Rejected in section 3.1: it differs per library and version,
  and one failed to read its own model.
- **Window bounds as host data only.** Rejected: the host would keep a second persisted file keyed by group
  id, and a restored layout could not place its windows. `Tag` stays for the host's window object.
- **Panels as tabs of the layout.** Rejected: the layout would become a docking model with sides, auto-hide
  and tool state, which is the docking family above.
- **Fine-grained change events on the layout.** Rejected: they grow the surface of the layout for a host that
  can diff a list of tabs.
