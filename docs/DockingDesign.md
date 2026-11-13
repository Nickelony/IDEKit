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

The facts hold for `Dirkster.AvalonDock` 4.74.1 and 5.0.2 and for `Dock.Avalonia` and `Dock.Model.Avalonia`
12.1.0.13, the versions section 9 pins. The AvalonDock facts were measured in a process that drove its own WPF
window on a real desktop: edits of its layout model, the commands of its layout items, its serializer, and a
real mouse drag that tore a tab out of its strip. The Dock facts were measured in a process that drove its own
Avalonia window through the factory and the manager of the library. The drop behavior of both libraries beyond
that is read from the source of the pinned commit.

| Library | Fact | The rule that rests on it |
| --- | --- | --- |
| AvalonDock | The layout is a tree: `LayoutRoot` holds a `LayoutPanel` of anchorable panes and a `LayoutDocumentPaneGroup`, which holds `LayoutDocumentPane`s of `LayoutDocument`s and nests. A floating window is a `LayoutDocumentFloatingWindow` in `LayoutRoot.FloatingWindows` that holds a pane group of its own, so it can hold several panes. The bounds sit on the contents (`FloatingLeft`, `FloatingTop`, `FloatingWidth`, `FloatingHeight`) and read 0 and 0 for a window that was not moved. | A floating area holds a tree like the main one, and the adapter sets the bounds before it floats (sections 4 and 5.2). |
| AvalonDock | A model edit that equals a drop (a document added to another pane, a pane group built around a pane) raised `ElementRemoved`, `ElementAdded` and `Updated` on `LayoutRoot` and a `Parent` change on the content, and raised nothing on `DockingManager`. `DockingManager.LayoutChanged` is raised only when the whole layout is replaced. | The adapter observes `LayoutRoot` and reads the state it finds (section 3.2). |
| AvalonDock | A real drag of a tab out of its strip raised `ContentFloating` once, which cancels the float, then `LayoutFloatingWindowControlCreated`, and `ContentFloated` after the dispatcher ran. The drop on a pane, a tab strip or an edge runs in the drop targets, which edit the model and raise neither `ContentDocking` nor `ContentDocked`; only the commands of a layout item raise those. | A drop cannot be vetoed, so the adapter repairs a drop that breaks a rule of the layout (section 3.2). |
| AvalonDock | A command float raised `ContentFloating` and `ContentFloated` twice each. `DockAsDocumentCommand` raised `ContentDocking` and `ContentDocked` and put the document into a pane of the main area: the pane it came from was gone, so it joined the pane that remained. A direct `LayoutContent.DockAsDocument()` raised neither in 4.74.1 and raised `ContentDocked` in 5.0.2. | The adapter learns a dock from the layout and never from these events (section 3.2). |
| AvalonDock | Reordering tabs inside a pane calls `MoveChild` and raises only `Updated`. `CanRepositionItems` of the pane blocks it, and `CanMove` of a document blocks the drag of its tab. | A reorder across the border of the pinned tabs is repaired like a drop (section 3.2). |
| AvalonDock | `CloseCommand` of a layout item and `LayoutContent.Close()` both raised `DocumentClosing`, and its `Cancel` kept the document. An accepted close raised the model's `Closing`, `ElementRemoved`, `Closed` and `DocumentClosed` in that order. | The cancel is a synchronous flag, so the adapter cancels and runs the tab closer (section 3.2). |
| AvalonDock | With `DocumentsSource` a `LayoutDocument` got the item as `Content` and an empty `Title` and `ContentId`. Removing the item removed the document, a floating one included. Closing the document left its item in the source. | The adapter creates the documents itself (section 5.2). |
| AvalonDock | `XmlLayoutSerializer` wrote the floating windows with their sizes. Its callback gets each element, with the content of the layout it replaces when one has the same `ContentId`, and `Cancel` closed the element, took the empty panes and the floating window around it with it, and left the rest. | Panels persist through it with every document canceled (section 7). |
| AvalonDock | Setting `IsMaximized` on a floating content left the window in its normal state for the 450 ms the process waited. | The adapter drives the window and reads its state back (section 5.4). |
| AvalonDock | Ctrl+Tab orders every document of the manager, floating ones included, by `LastActivationTimeStamp`. The model has no pinned, preview or modified state. | The gaps of section 8. |
| AvalonDock | 4.74.1 offers `net5.0-windows7.0`, which a `net8.0-windows` project restores. 5.0.0 and 5.0.1 offer `net9.0-windows` and `net10.0-windows` only, and 5.0.2 adds `net8.0-windows`. The 5.x line moves the XML serializer into `Dirkster.AvalonDock.Serializer.Xml`. | The pin of section 9. |
| Dock | The layout is an `IRootDock` that holds `IProportionalDock`s (an orientation, children split by splitters with a `Proportion`), `IDocumentDock`s of `IDocument`s and `IToolDock`s of `ITool`s. A floating window is an `IDockWindow` in `IRootDock.Windows` with a `Layout` root of its own and its `X`, `Y`, `Width`, `Height` and `WindowState`. Floating the only document of a dock moved the dock itself into the window. | A floating area holds a tree, and a group keeps its identity when it floats whole (section 4). |
| Dock | Every edit raises factory events. A move raised `DockableRemoved`, `DockableUndocked`, `DockableAdded`, `DockableMoved` and `DockableDocked` with the `DockOperation` (`Fill`, `Bottom`, `Window` and the like). A float added `WindowAdded` and `WindowOpened`. A move back with `MoveDockable` raised `WindowClosing`, `WindowClosed` and `WindowRemoved`. | The adapter learns every library edit from the factory (section 3.2). |
| Dock | The manager validates a drop with `bExecute` false and then executes with it true. A factory that implements `IDockDropPolicy` vetoes either call with `CanDrop(source, target, operation)`: a veto on hover returned false after one call, and an allowed drop called it four more times. A factory that implements `IDockOperationObserver` got one scope, completed once. `CanFloat`, `CanDrag`, `CanDrop` and `CanClose` of a dockable, `DockableClosing` and `WindowClosing` cancel the rest, and a float of a dockable with `CanFloat` false did nothing. | A rule of the layout can veto before a drop (section 3.2). |
| Dock | `FloatDockable` added the window to the model and opened nothing until `DockControl.InitializeFactory` installed a host window locator. `DockAsDocument` on a document changed nothing, and `SplitToDock` left the dockable in the old dock beside the new one. | The adapter sets `InitializeFactory`, and it undocks before it splits (section 5.3). |
| Dock | `DockSerializer` (System.Text.Json) wrote a layout of `Dock.Model.Avalonia` objects and failed to read it back (`$.Window.Resources`, an `IResourceDictionary`). A layout of `Dock.Model.Inpc` objects round-tripped, floating window and bounds included. | The editor layout never goes through it, and the panel path needs its own check (section 7). |
| Dock | With `ItemsSource` a document got the item as `Context`, a random GUID as `Id` and the title of the item, and closing the document removed the item from the source. | The adapter creates the documents itself and gives each a tab key as `Id` (section 5.3). |
| Dock | Setting `IDockWindow.WindowState` to maximized changed the model and left the host window in its normal state for the 450 ms the process waited. | The adapter drives the window and reads its state back (section 5.4). |
| Dock | Ctrl+Tab opens a selector over every document of the control in order of activation. `IsModified` shows a marker in the tab. Pinning is the auto-hide of a tool, and no member of the document model says pinned to the front or preview. | The gaps of section 8. |
| Dock | `Dock.Avalonia.AvalonDock` offers the AvalonDock namespaces over Dock models, and its own documentation defers full parity and reports that the floating events change on drop and not at the start of the drag. | Rejected in section 10. |

The measurements leave open some things that the adapters check on a live drive: a real drag and drop in Dock,
the drop of a torn-off window in AvalonDock (the drive of the process stopped when the pointer left its own
windows during the move of the torn-off window, as its guard requires), the mapping of the keys of a host
theme onto the theme of each library, and the serializer of the panel layout in Dock.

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
  same in both engines.
- **The view can change.** The tab strips of the samples, a library and a docking view of our own draw the
  same layout, so a host moves from one to another without touching its tab rules.

### 3.2 A library edit is a proposal

Both libraries change their own layout first, during a drag or a command. The adapter turns each such edit
into operations of the layout, and the layout decides.

1. **The adapter learns that the library changed.** AvalonDock raises `Updated` on `LayoutRoot` and Dock
   raises its factory events. A drag runs inside a loop of the library, so the adapter posts one reconcile to
   the dispatcher and runs it after the gesture ended.
2. **It reads what the library shows**, as a description with no library type in it: the areas, the groups
   with the strip order of their tabs, the active tab and the ratios.
3. **It derives the operations** that turn the layout into that description (`Move`, `MoveToNewGroup`,
   `Float`, `MoveGroup`, `SetRatio`, `Activate`) and calls them. The layout applies its rules: a tab that
   moves into a group that already shows its document merges, a preview tab that arrives where one exists is
   kept, and a pinned tab stays before the unpinned ones.
4. **It makes the library equal the layout** when the result differs, such as a merged tab or a tab put back
   before the pin border. A flag keeps the edits of the adapter from being read as new proposals.

- **Dock vetoes before the drop.** The adapter's factory implements `IDockDropPolicy` and asks the layout
  whether the equivalent operation is allowed, so a rule that forbids a drop shows no target.
- **AvalonDock repairs after the drop.** Its drop targets raise nothing to cancel, so only the flags
  `CanFloat`, `CanMove` and `CanClose` and the cancel of `ContentFloating` act early.
- **A close is canceled and rerun.** Both libraries ask through a synchronous flag, and the question for
  unsaved text is asynchronous. The adapter cancels the close, runs `EditorTabCloser`, and when the layout
  raises `TabClosed` it removes the library element with a flag that lets that close through.

### 3.3 What it costs

- **The adapter diffs after every edit.** A person keeps few tabs open, so the diff is cheap, and it replaces
  the fine-grained change events that a layout would otherwise grow.
- **A repaired drop shows for a moment.** The library has already drawn the drop when the adapter moves the
  tab back, and a drop on the pin border of AvalonDock cannot be avoided.
- **Re-entrancy needs care.** The adapter edits the library from a handler of the library, so every edit goes
  through the posted reconcile and never runs inside an event.

## 4. The model change

Each change stands without either library, and a line after it says why. A change that serves one library only
is an adapter detail and sits in section 5. The model package names no library type, and the shape below adds
one reference, to `Nickelony.Toolkit.Windowing`, a leaf with no references of its own.

```csharp
namespace Nickelony.CodeKit.Documents.Views.Tabs;

public enum EditorSplitKind { Right = 1, Down = 2, Left = 3, Up = 4 }   // the side the new group takes
public enum EditorSplitOrientation { Columns = 1, Rows = 2 }

public sealed class EditorSplit : EditorLayoutNode
{
    public EditorSplitOrientation Orientation { get; }                  // replaces Kind
    public EditorLayoutNode First { get; }
    public EditorLayoutNode Second { get; }
    public double Ratio { get; }                                        // share of First, 0 to 1 exclusive
}

public sealed class EditorGroup : EditorLayoutNode
{
    public string Id { get; }                                           // opaque, unique, kept by Restore
    public EditorArea Area { get; }
}

public sealed class EditorArea
{
    public EditorLayoutNode Root { get; }
    public IReadOnlyList<EditorGroup> Groups { get; }
    public bool IsFloating { get; }
    public WindowBounds? Bounds { get; set; }                           // stored and saved, never interpreted
    public bool IsMaximized { get; set; }
    public object? Tag { get; set; }                                    // the host's window
}

public sealed class EditorLayout
{
    public EditorArea MainArea { get; }
    public IReadOnlyList<EditorArea> FloatingAreas { get; }
    public EditorLayoutNode Root { get; }                               // the root of MainArea
    public IReadOnlyList<EditorGroup> Groups { get; }                   // main area, then floating areas

    public EditorTab Split(
        EditorTab tab, EditorSplitKind kind, object? tag = null, DocumentUri? documentUri = null);
    public EditorGroup MoveToNewGroup(EditorTab tab, EditorGroup beside, EditorSplitKind kind);
    public EditorArea Float(EditorTab tab, WindowBounds? bounds = null);
    public EditorArea Float(EditorGroup group, WindowBounds? bounds = null);
    public void MoveGroup(EditorGroup group, EditorGroup target, EditorSplitKind? kind);  // null merges
    public void SetRatio(EditorSplit split, double ratio);

    public EditorLayoutState Capture();
    public void Restore(EditorLayoutState state, EditorTabRestorer restorer);
}

public delegate bool EditorTabRestorer(
    EditorTabState tab, string groupId, out object? tag);               // false drops the tab

public sealed record EditorLayoutState
{
    public int Version { get; init; } = 1;
    public EditorAreaState Main { get; init; } = new();
    public IReadOnlyList<EditorAreaState> Floating { get; init; } = [];
    public string? ActiveGroupId { get; init; }
}

public sealed record EditorAreaState
{
    public EditorNodeState Root { get; init; } = new();
    public WindowBounds? Bounds { get; init; }
    public bool IsMaximized { get; init; }
}

public sealed record EditorNodeState                                    // a group, or a split of two nodes
{
    public string? GroupId { get; init; }
    public IReadOnlyList<EditorTabState>? Tabs { get; init; }           // in strip order
    public string? ActiveDocument { get; init; }
    public IReadOnlyList<string>? RecentDocuments { get; init; }        // most recent first
    public EditorSplitOrientation? Orientation { get; init; }
    public double Ratio { get; init; } = 0.5;
    public EditorNodeState? First { get; init; }
    public EditorNodeState? Second { get; init; }
}

public sealed record EditorTabState
{
    public string Document { get; init; } = string.Empty;
    public bool IsPinned { get; init; }
    public bool IsPreview { get; init; }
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
- **`Groups` lists every group**, because find, rename and close all walk it and must see a floated tab. A
  host that draws the main area from `Groups` draws `MainArea.Groups` instead.
- **`ActiveGroup` may stand in a floating area**, and the window of that area has the focus then.

Why the model needs it without AvalonDock or Dock: floating documents are a goal in their own right. A person
puts a document in its own window, and every operation that walks the layout (find a tab, rename a document,
close all, save) must see that tab. Without the concept each host keeps a second list of tabs that the layout
cannot reason about.

### 4.2 Four edges and an orientation

`EditorSplitKind` gains `Left` and `Up`, and `EditorSplit.Kind` becomes `Orientation`. A new group that stands
left or above becomes the `First` part of its split.

Why the model needs it without AvalonDock or Dock: a drop on any edge of a group and a split command in any
direction are basic to a tab-strip user interface, and Visual Studio Code offers split left and split up.
`Kind` names the side of the new group and the orientation at once, so a split whose new group comes first has
no honest value.

### 4.3 Move a tab or a group

`MoveToNewGroup` moves the tab itself to a new group beside another, and `MoveGroup` moves a whole group
beside another group, into another area, or, with a `null` kind, into the strip of the target. A group that
was the whole of a floating area closes the area.

Why the model needs it without AvalonDock or Dock: dragging a tab to the edge of a group moves that tab, and
`Split` makes a second tab for the document and leaves the first. Done with `Split` and a close, a move loses
the pin and the tag and asks the closer about unsaved text. Moving a group keeps its tabs, order of use and
identity, which dock back and rearranging need in any view.

### 4.4 A split ratio

`SetRatio` records the share of the first part, which `Capture` saves and `Restore` applies.

Why the model needs it without AvalonDock or Dock: a person who drags a splitter changes a size that has to
survive a redraw of the arrangement and a restart. The grids of the samples lose it when the arrangement
changes, because the layout has nowhere to keep it.

### 4.5 A group identity

`EditorGroup.Id` names a group within a layout and is kept by `Restore`.

Why the model needs it without AvalonDock or Dock: a saved layout names the active group and the tabs of each
group, and a host that keeps something per group, such as a command that focuses a group or a note an agent
reads, needs the group to be the same group after a restore. Object identity ends with the process.

### 4.6 Capture and restore

`Capture` writes the layout as plain records that the host serializes with its own context, and `Restore`
rebuilds the layout from them. The restorer is called for each tab, so the host drops a tab whose document is
gone or supplies the view of one that remains. The host makes the views before the call, because the restore
is synchronous so that no handler sees a half-built layout.

- **A restored layout replaces the old one.** Every tab of the old arrangement closes and raises `TabClosed`,
  and `Changed` follows once.
- **A group that loses all its tabs to the restorer collapses** by the usual rule, and a floating area with no
  tab is not created.
- **`Bounds` reuses `WindowBounds`**, which `WindowFitPlanner` already fits to the monitors that exist, so a
  floating group saved on a monitor that is gone reopens on one that exists.

Why the model needs it without AvalonDock or Dock: the tabs a person had open, where they stood, which were
pinned and in which window are state worth restoring in any host, and the samples keep only a flat list of
keys today. A restore that drops missing documents belongs with the rules that collapse an empty group, so it
is an operation of the layout and not code of each host.

### 4.7 Evolution and what stays out

The shape follows the [evolution rules](ArchitectureGuide.md#evolution-after-publication):

- **The new types and members are additive**, and so is a new optional `init` property of a state record. The
  records have no positional parameter and no `required` member, so they grow by an optional property.
- **The enum members and `Orientation` are breaking**, which is why they land before the first release:
  `EditorSplitKind` stays a closed set of four edges and `EditorSplitOrientation` a closed set of two.
- **The saved format is persisted state.** A release that raises `Version` reads the older one too, as the
  persisted-format rule asks.

The model gains no panel or tool concept, no event per kind of change, no id of a library and no window
object. The panels of a host are not tabs (section 6), and a docking view reads `Changed` and diffs.

## 5. The adapters

### 5.1 The seam

A neutral package holds the part that names no library: the description of a library's state, the reconcile of
section 3.2 and a fake library for tests, so the logic of an edit is tested with no window. Each engine
package implements one surface over its library: it realizes the layout in the library, describes what the
library shows and reports that it changed. The packages and their order are in section 9.

### 5.2 AvalonDock

| Layout | AvalonDock |
| --- | --- |
| Main area | The `LayoutDocumentPaneGroup` in the center of `LayoutRoot.RootPanel`, with the panels around it |
| Split | A nested `LayoutDocumentPaneGroup`, `Horizontal` for columns and `Vertical` for rows, and the ratio as the star `DockWidth` or `DockHeight` of the parts |
| Group | A `LayoutDocumentPane`, kept in a dictionary from `EditorGroup.Id` |
| Tab | A `LayoutDocument` that the adapter creates, with the view of the tab as `Content`, a tab key as `ContentId`, and the title, tool tip, `CanClose` and `CanMove` from the tab |
| Floating area | A `LayoutDocumentFloatingWindow` in `LayoutRoot.FloatingWindows`, and its bounds set on every content in it before it shows |
| Active tab and group | `IsSelected` of the document and `ActiveContent` of the manager |

- **The adapter creates the documents and does not use `DocumentsSource`.** The source needs a style to bind
  the title, and a closed document stays in it, while a tab already has the view and the state the adapter
  needs.
- **A view stays alive across moves.** The `Content` object never changes while a document moves between panes
  and floats, which the measurements did without an exception; a live drive with an editor confirms the caret
  and the text.
- **The adapter reads `LayoutRoot`.** `ElementAdded`, `ElementRemoved` and `Updated` start the posted
  reconcile, and `ContentFloating` and `DocumentClosing` are the places that cancel.

### 5.3 Dock

| Layout | Dock |
| --- | --- |
| Main area | One `IProportionalDock` in the root dock, with the panels as `IToolDock`s beside it |
| Split | A nested `IProportionalDock` with an orientation, and the ratio as the `Proportion` of its children |
| Group | An `IDocumentDock` with `CanCreateDocument` false, because new documents are commands of the host |
| Tab | A `Dock.Model.Avalonia` `Document` with the view as `Content`, a tab key as `Id`, and `IsModified` and `CanClose` from the tab |
| Floating area | An `IDockWindow` in `IRootDock.Windows` with a `Layout` root, and its bounds as `X`, `Y`, `Width` and `Height` |
| Active tab and group | `ActiveDockable` of the dock and the focused dockable of the factory |

- **The model is `Dock.Model.Avalonia`.** A document holds its view control as `Content` and detaches it from
  the control that showed it when the document moves. `Dock.Model.Inpc` reads back its own serialization, but
  it draws a document from a `Context` through a template, so a view held in a tab would need a recycling
  template. Only the panel serializer of section 7 pays for that choice.
- **The factory is a subclass** of `Dock.Model.Avalonia.Factory` that implements `IDockDropPolicy` and
  `IDockOperationObserver`, and the control sets `InitializeFactory`.
- **The adapter undocks before it splits**, because `SplitToDock` leaves the dockable in the old dock.
- **The adapter reads the factory events** (section 2) and cancels with `DockableClosing`, `WindowClosing` and
  the drop policy.

### 5.4 Floating windows and focus

- **A window opens through the library and the adapter hooks it.** AvalonDock raises
  `LayoutFloatingWindowControlCreated` for a WPF window and Dock raises `WindowOpened` for an Avalonia host
  window. The adapter attaches the key binding dispatcher and the command bindings of the host to that window
  and detaches them when it closes, because a floating window is a window of its own with its own input.
- **The adapter drives the window state.** Writing the maximized flag of either library left the window
  unchanged in the measurements, so the adapter maximizes the window and reads `WindowState` back into
  `EditorArea.IsMaximized`.
- **Placement uses the windowing package.** The adapter fits `EditorArea.Bounds` to the monitors with
  `WindowFitPlanner` before a restored window shows and writes the bounds back when a window moves or resizes.
- **Focus follows the library.** The active content of AvalonDock and the focused dockable of Dock become
  `EditorLayout.Activate`, so `ActiveGroup` is the group of the window that has the focus.

## 6. Tool windows

The panels of a host (the explorer, the problems list, the output) are not tabs of the layout. The adapter
registers them by id with a title, the content and a default side, and the library owns their sides, sizes,
auto-hide and floating, and persists them.

- **AvalonDock holds a panel as a `LayoutAnchorable`**, and Dock as a `Tool` in a `ToolDock`.
- **The adapter manages the registration and nothing else.** It shows, hides and activates a panel by id, and
  it never reads a panel's geometry, so the host keeps its own panel classes.
- **A page that wants to be a tab is a document.** A settings page or a diff opens as a view in the layout
  like an editor does and follows the rules of a tab.

## 7. Persistence

The layout of the editor area is saved in the state folder of the workspace and the library saves only what
the library owns.

- **`EditorLayoutState` is a state file.** The host serializes it with a source-generated context into a file
  such as `editor-layout.json` through `WorkspaceStateStore`, as the
  [workspace state guide](WorkspaceStateGuide.md) shows. The model package takes no serializer, and a guard
  lets only the commands package reference `System.Text.Json`.
- **The panels are saved by the library serializer.** The file holds the document panes of the library too,
  and every document is canceled when the file loads, so no tab comes from it. AvalonDock's callback closes a
  canceled element and its empty panes, which the measurements confirmed. For Dock the panel path needs a
  check, because the serializer failed to read the Avalonia model.
- **A restore runs in order.** The host reads the state, finds which documents still exist and makes a view
  for each tab that remains, calls `Restore` with a restorer that drops the others, then loads the panel file,
  and the adapter fits each floating window to the monitors.
- **A document that is gone is dropped by the restorer.** A group left with no tab collapses by the usual
  rule, a floating area left with no tab is not created, and the active group falls back to the first group
  that holds a tab.

## 8. The gaps of each library

| Gap | AvalonDock | Dock | The adapter |
| --- | --- | --- | --- |
| Pinned tabs | None in the model | None for documents | Shows a pin glyph from the tab and keeps the border by the repair of section 3.2 |
| Preview tab | None | None | Sets a property that the header template reads for the italic header; the template route is confirmed per library on a live drive |
| Ctrl+Tab | A manager-wide navigator, `ShowNavigator` | A selector of the control, `DockSettings.SelectorEnabled` | Turns both off and routes Ctrl+Tab through the key bindings to `EditorLayout.ActivateRecent`, the order of use of the active group |
| Dirty marker | None in the model | `IsModified` draws it | Sets `IsModified` and the header text from the state of the document store |
| Context menus | The commands act on the library model | Built-in menus | Replaces them with commands of the layout and the closer, so every close and split reaches the rules |
| Theme | A `Theme` of its own, per variant | `DockFluentTheme` and its tokens | Maps the keys of the host theme onto the keys of the library, which a live drive confirms |
| Floating-window focus | A WPF window per float, with its own input | An Avalonia host window per float | Hooks each window as it opens (section 5.4) |
| Maximize | The window state | The window state | Drives the window and reads it back |

## 9. Packages and build order

The adapters belong to the `CodeKit` family because they need `EditorLayout`. Their ids name what they do and
the engine, and not the library, because the guard that tells the engine of a library reads the last word of
its name, and because a binding to an editor engine already follows that pattern: AvalonEdit is bound by a
package named for the engine. No adapter of a third-party UI library exists in the repository to copy, so this
pattern is the first.

| Package | Holds | References |
| --- | --- | --- |
| `Nickelony.CodeKit.Documents.Views.Docking` | The description, the reconcile and the fake library | `Nickelony.CodeKit.Documents.Views` |
| `Nickelony.CodeKit.Documents.Views.Docking.Wpf` | The surface over `Dirkster.AvalonDock` | The neutral package and the library |
| `Nickelony.CodeKit.Documents.Views.Docking.Avalonia` | The surface over `Dock.Avalonia` and `Dock.Model.Avalonia` | The neutral package and the libraries |

- **The versions are bounded ranges** in `Directory.Packages.props`, because the types of a library appear in
  the public surface of its adapter. The range starts at the version the adapter is built and tested against
  and stops below the next major.
- **AvalonDock's floor is 5.0.2.** It is the first release of the 5.x line with `net8.0-windows`, and the
  measurements behave the same on it and on 4.74.1 apart from the rows above. 4.74.1 is the fallback for a
  host that stays on the 4.x line.
- **Dock's floor is 12.1.0.13.** It needs Avalonia 12.1.4, which lies inside the range the repository states
  for Avalonia.

The build runs in this order:

1. **The model change** in `Documents.Views`, with its tests, the reference to the windowing package, the
   dependency diagram and its guard table, the strips of the samples moved onto `Orientation`, and the
   document views guide.
2. **The neutral package**, with headless tests that replay the sequences measured here: a drop that merges, a
   reorder across the pin border, a canceled close, a float, a dock back and a restore with missing documents.
3. **The AvalonDock adapter**, driven live with real input: the drop overlays, a restored floating window
   through `LayoutRoot.FloatingWindows`, the header template, the key bindings of a floating window and the
   theme keys.
4. **The Dock adapter**, driven live the same way: a real drag and drop, the panel serializer, the theme
   tokens and the selector turned off.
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
- **A docking family of our own.** Rejected: floating windows, drop overlays, auto-hide and themes are long
  work that both libraries already do and maintain. The layout above is the part a view of our own needs
  anyway, so such a view would be a third adapter over the same layout.
- **One adapter over the AvalonDock API for both engines**, through `Dock.Avalonia.AvalonDock`. Rejected: it
  saves the Dock adapter but ties Avalonia to a compatibility layer whose documentation defers full parity and
  whose floating events differ from the original, adds a dependency, and gives a host two docking namespaces
  on Avalonia.
- **The library serializer as the saved state.** Rejected in section 3.1: it differs per library and version,
  and one failed to read its own model.
- **Window bounds as host data only.** Rejected: the host would keep a second persisted file keyed by group
  id, and a restored layout could not place its windows. `Tag` stays for the host's window object.
- **Panels as tabs of the layout.** Rejected: the layout would become a docking model with sides, auto-hide
  and tool state, which is the docking family above.
- **Library-named package ids.** Rejected: the engine guard reads the last word of a package name, and a
  second library for one engine could take an id of its own then.
- **Fine-grained change events on the layout.** Rejected: they grow the surface of the layout for a host that
  can diff a list of tabs.
