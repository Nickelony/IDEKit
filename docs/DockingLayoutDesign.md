# Docking layout - design rationale

Part of the [docking design note](DockingDesign.md), this page decides who owns the editor layout and the
model that it exposes to hosts and views.

## 3. Who owns the layout

### 3.1 The editor layout owns it

`EditorLayout` is the source of truth for the editor area: which documents are open, in which group and
window, in which order, and whether each is pinned. The library is a view of it that the adapter keeps in step
in both directions. No serializer of a library ever stores an editor tab.

- **The rules live once.** The pin border, the one preview tab of a group, the order of use, one tab per
  document per group, and the question before unsaved text exist in the layout and in its tests. Neither
  library has them, so applying them over a library model needs a copy per engine, and the copies drift.
- **One saved format.** The serializers differ per library and per version. AvalonDock 5.x moves its XML
  serializer into a package, and Dock's own serializer failed to read its Avalonia model. Restoring a document
  that is gone is a callback in one library and a manual cleanup in the other. The layout saves one document
  that reads the same in every engine.
- **The view can change.** The samples' tab strips, a library and a docking view of our own can each draw the
  same layout, so a host can move from one to another without touching its tab rules.

### 3.2 A library edit is a proposal

Both libraries change their own layout first, during a drag or a command. The adapter turns each such edit
into operations of the layout, and the layout decides. The adapter does so in four steps.

1. **The adapter learns that the library changed, and waits for the gesture to end.** AvalonDock raises
   `Updated` on `LayoutRoot`, but its drag pumps the dispatcher in a Win32 move loop, so a posted reconcile
   would see a half-floated window. The adapter holds while any `LayoutFloatingWindowControl.IsDragging` is
   true or the left button is pressed, and it reconciles after the drop.
2. **It reads what the library shows**, as a description with no library type in it: the areas with their
   bounds, the groups with the strip order of their tabs and the active tab, and the splits with their shares.
3. **It derives the operations** that turn the layout into that description, by the algorithm of [section
   3.3](#33-deriving-the-operations), and calls them. The layout applies its rules: a tab that moves into a
   group that already shows its document merges, a preview tab that arrives where one exists is kept, and a
   pinned tab stays before the unpinned ones.
4. **It makes the library equal the layout** when the result differs, such as a merged tab or a tab put back
   before the pin border. A flag keeps the edits of the adapter from being read as new proposals.

The trigger differs for Dock. It reports through the events of its factory, so a drop reconciles when the
scope of `IDockOperationObserver` completes, and any other operation reconciles in one posted call after its
events were raised.

- **Dock vetoes before the drop.** The adapter's factory implements `IDockDropPolicy` and refuses a drop that
  would leave the editor area, so such a drop shows no target. The rules of the layout, such as the pin
  border, are not asked. A reorder bypasses the policy, and so does every call of the library that is not a
  drop. The adapter therefore overrides no operation and repairs the library in the reconcile that the events
  of the operation request.
- **AvalonDock repairs after the drop.** Its drop targets raise nothing to cancel, so only the cancel of
  `ContentFloating` and the flags `CanFloat` and `CanClose` act early. `CanMove` blocks the drag of a tab
  altogether, a reorder of pinned tabs included. The adapter never sets it, so it repairs a reorder across the
  pin border instead.
- **A close is canceled and rerun.** Both libraries ask through a synchronous flag, and the question for
  unsaved text is asynchronous. The adapter cancels the close, runs `EditorTabCloser`, and when the layout
  raises `TabClosed`, it removes the library element with a flag that lets that close through.
- **A close of a window is one close.** The close command of an AvalonDock window raises `DocumentClosing`
  once per document in one turn, and `WindowClosing` of Dock cancels the window. The adapter collects the
  cancels of one dispatcher turn into one set of tabs and runs a single `CloseAsync` of that set, or
  `CloseAreaAsync` for a window. A `Keep` answer then stops the rest, so the user is asked once per unsaved
  document.

### 3.3 Deriving the operations

The adapter derives the operations from two inputs: the layout, and the description of step 2 above, whose
panes, windows and documents carry keys. The adapter keeps a dictionary from each library pane or dock
**object** to a group id, from each library window to an area id, and from each library document to its tab.
It never matches on the `Id` of a library element, which a drop of Dock creates on its own.

1. **Classify each tab.** A tab *stays* when its pane is its group and its index matches. It is *reordered*
   when only the index differs, and *moved* when its pane belongs to another known group. It is *moved into a
   new pane* when the pane has no group yet, *floated* when the pane stands in a window that has no area, and
   *lost* when the library no longer shows it.
2. **Apply the tab operations** in this order. Reordered and moved tabs go through
   `Move(tab, group, index)`. The tabs of a new pane become one group, whether the pane stands in
   the main area or in a new window. The first tab goes through `MoveToNewGroup(tab, beside, Right)`
   with its old group as `beside`, which keeps the identity of the group when the tab was alone in it. The
   others join it with `Move`. A lost tab is put back by step 4.
3. **Arrange.** The adapter builds an `EditorArrangement` from the description, with the id of the group of
   each pane and a fresh id for each new window, and calls `Arrange` once. That call sets the final shape: the
   order of the groups, the splits with their shares, and the floating area and bounds of each window. Four
   cases need care:
   - A pane that took over the group of another pane, as a drop does for a tab that was alone in its group,
     stands for the group. The empty pane it replaced drops out.
   - A pane whose group the layout removed since then stands for nothing, because the layout already moved its
     tabs.
   - A group or an area that the layout gained after the library last drew has no pane or window, so it keeps
     its place in the layout. So does a group that the layout moved since: the adapter compares the layout
     with the layout as it last showed the library, and the place that differs is the layout's.
   - A drop of a window that inserts a subtree of several panes is the same case, because every pane of the
     subtree is a group of the arrangement.
4. **Compare and repair.** The layout may differ from the description, because it merged a tab, kept a pin
   border or removed an emptied group. The adapter makes the library equal the layout and clears its flag.

Both libraries split with any number of children (`LayoutDocumentPaneGroup` and `IProportionalDock`). So the
description nests a split only when the orientation changes, and the layout never holds a split of the same
orientation inside another.

### 3.4 What it costs

- **The adapter diffs after every edit.** The user keeps few tabs open, so the diff is cheap. It replaces the
  fine-grained change events that a layout would otherwise grow.
- **A repaired drop shows for a moment.** The library has already drawn the drop when the adapter moves the
  tab back, and a drop on the pin border of AvalonDock cannot be avoided.
- **Re-entrancy needs care.** The adapter edits the library from a handler of the library, so every edit goes
  through the held, posted reconcile and never runs inside an event.

## 4. The editor layout model

Each member stands without either library, and a paragraph after it says why the model needs it. What serves
one library only is an adapter detail and sits in [adapters page, section
5](DockingAdaptersDesign.md#5-the-adapters). The model package, `Nickelony.Toolkit.EditorGroups`, names no
library type and no document store. It takes `WindowBounds` from `Nickelony.Toolkit.Windowing`, a leaf with no
references of its own.

```csharp
namespace Nickelony.Toolkit.EditorGroups;

public enum EditorSplitDirection { Right = 1, Down = 2, Left = 3, Up = 4 }   // the side the new group takes
public enum EditorSplitOrientation { Columns = 1, Rows = 2 }

public sealed class EditorSplit : EditorLayoutNode
{
    public EditorSplitOrientation Orientation { get; }
    public IReadOnlyList<EditorLayoutNode> Children { get; }            // two or more, in order
    public IReadOnlyList<double> Shares { get; }                        // one share per child, summing to 1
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
        EditorTab tab, EditorSplitDirection direction, object? tag = null, DocumentUri? documentUri = null);
    public EditorGroup MoveToNewGroup(EditorTab tab, EditorGroup beside, EditorSplitDirection direction);
    public EditorTab OpenBeside(
        DocumentUri documentUri, EditorGroup beside, EditorSplitDirection direction,
        object? tag = null, bool activate = true, bool isPreview = false);
    public EditorArea Float(EditorTab tab, WindowBounds? bounds = null);
    public EditorArea Float(EditorGroup group, WindowBounds? bounds = null);
    public void MoveGroup(EditorGroup group, EditorGroup target, EditorSplitDirection direction);
    public void MergeGroup(EditorGroup group, EditorGroup target);
    public void SetShares(EditorSplit split, IReadOnlyList<double> shares);
    public void Arrange(EditorArrangement arrangement);
    public void SetTag(EditorTab tab, object? tag);                     // EditorTab.Tag is read-only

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
    public IReadOnlyList<double>? Shares { get; init; }                 // null: equal shares
}

public sealed record EditorLayoutState
{
    public static int CurrentVersion => 1;
    public int Version { get; init; } = CurrentVersion;
    public EditorArrangement Arrangement { get; init; } = new();
    public IReadOnlyList<EditorGroupState> Groups { get; init; } = [];
    public string? ActiveGroupId { get; init; }
}

public sealed record EditorGroupState
{
    public string Id { get; init; } = string.Empty;
    public IReadOnlyList<EditorTabState> Tabs { get; init; } = [];      // in strip order
    public string? ActiveDocumentUri { get; init; }
    public IReadOnlyList<string>? RecentDocumentUris { get; init; }       // most recent first
}

public sealed record EditorTabState
{
    public string DocumentUri { get; init; } = string.Empty;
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

An area is a root arrangement with a place of its own. `MainArea` is the one that the host draws in its
window. Each floating area is a window that holds a group or a split of groups, so the user can split inside a
floating window as well.

- **`Float` takes a tab or a group out of the arrangement.** The tab keeps its pin, its preview state and its
  tag. Floating the only tab of a group floats the group, identity included.
- **Both areas keep the rules.** A floating area that loses its last tab leaves the layout. `MainArea` always
  holds a group, so floating its only group leaves a new empty one behind.
- **`Bounds` and `IsMaximized` belong to floating areas.** The main area is the host's window, which the host
  places itself. Its `Bounds` stays `null`, and setting it, or `IsMaximized`, throws. Setting a value that
  differs raises `Changed`, so a host that saves the layout on `Changed` sees a window that moved.
- **`Groups` lists every group**, because find, rename and close all walk it and must see a floated tab. A
  host that draws the main area from `Groups` draws `MainArea.Groups` instead.
- **`ActiveGroup` may stand in a floating area**, and the window of that area has the focus then.

Why the model needs it without AvalonDock or Dock: floating documents are a goal in their own right. The user
puts a document in its own window, and every operation that walks the layout (find a tab, rename a document,
close all, save) must see that tab. Without the concept, each host keeps a second list of tabs that the layout
cannot reason about.

### 4.2 Four edges and an orientation

`EditorSplitDirection` names the four edges (`Right`, `Down`, `Left` and `Up`), and `EditorSplit.Orientation` says
whether a split lays its children out as columns or as rows.

Why the model needs it without AvalonDock or Dock: a drop on any edge of a group and a split command in any
direction are basic to a tab-strip user interface, and Visual Studio Code offers split left and split up. A
single kind on the split would name the side of the new group and the orientation at once, so a split whose
new group comes first would have no honest value.

### 4.3 Splits with any number of parts

`EditorSplit` holds its `Children` in order, and one share of the space for each of them in `Shares`.

- **A split never holds a split of the same orientation, and never holds fewer than two children.** A `Split`
  of a group inside a split of its own orientation inserts a sibling after it and shares its size. A split of
  the other orientation nests. A group that closes leaves its shares to its neighbors, and a split left with
  one child is replaced by that child.
- **`SetShares` takes one positive, finite share per child** and normalizes them to sum to 1. A change under a
  millionth of a share changes nothing and raises nothing, so a splitter that reports every pixel does not
  flood `Changed`.

Why the model needs it without AvalonDock or Dock: three columns of editors are one split of three parts. A
layout of binary splits can only say them as a nest of two that nobody arranged, which the sizes of a splitter
drag then distort. The user who drags a splitter changes a size that must survive a redraw and a restart, so
the layout keeps it.

### 4.4 Move a tab or a group

`MoveToNewGroup` moves the tab itself to a new group beside another. `MoveGroup` moves a whole group beside
another group, which may stand in another area, and `MergeGroup` folds the tabs of a group into the strip of
another. A group that was the whole of a floating area closes the area.

Why the model needs it without AvalonDock or Dock: dragging a tab to the edge of a group moves that tab, and
`Split` makes a second tab for the document and leaves the first. Done with `Split` and a close, a move loses
the pin and the tag, and it asks the closer about unsaved text.

Moving a group keeps its tabs, order of use and identity, which dock back and a menu command "move group
right" need in any view. A group that holds only the tab it is moved beside stays where it is, and a group
moved beside itself changes nothing. `Select` shows a tab in its group without making the group active, which
a view needs for a pane that has no focus.

### 4.5 Arrange

`Arrange` reshapes the existing groups to a target arrangement. A tab leaves only where a merge meets a group that
shows its document already.

- **A group named by the target keeps its tabs** and takes the place the target gives it, in any area. Areas
  match by id, and a floating area that the layout lacks is created.
- **A group the target omits merges its tabs** into the first group of the main area, by the usual merge rule,
  and leaves.
- **The active group falls back.** When the omitted group was the active one, the first group becomes the
  active group and shows the tab that the omitted group showed.
- **An arrangement may hold empty groups.** A group id that the layout lacks is created empty. An empty group
  stays until a tab arrives or the next arrangement drops it.
- **The result is normalized** as section 4.3 says, and `MainArea` keeps a group. The call raises `Changed`
  once, and `TabClosed` only for a tab that merged into a group that already showed its document.
- **A target the layout cannot read changes nothing.** `Arrange` throws `ArgumentException` in each of these cases:
  - The arrangement holds no main area or no list of floating areas, or the list holds a null area.
  - A node is null, is both a group and a split, or is neither.
  - A split has fewer than two children, an orientation that no member names, or shares that do not match its
    children or are not positive and finite.
  - A group id or an area id is named twice, or an id is empty.
  - The main area has bounds or is maximized.

Why the model needs it without AvalonDock or Dock: layout presets ("two columns", "editor above output") and
"reset the layout" reshape the groups the user already has without losing a tab. A view of any kind needs the
same operation to apply an arrangement that it read from a window system or a settings file. `Restore` builds
on it, and so does the derive step of the adapters.

### 4.6 Identities

`EditorGroup.Id` and `EditorArea.Id` name a group and an area within a layout, and `Restore` keeps them. An
arrangement may leave an area id `null`, and the layout assigns one.

Why the model needs it without AvalonDock or Dock: a saved layout names the active group and the tabs of each
group. A host that keeps something per group or per window, such as a command that focuses a group or the
window that shows an area, needs the same group and area after a restore. Object identity ends with the
process.

### 4.7 Capture and restore

`Capture` writes the layout as plain records that the host serializes with its own context, and `Restore`
rebuilds the layout from them.

`Restore` runs in four steps:

1. It creates the groups of `Groups` with their ids.
2. It asks the restorer for each tab. The restorer answers `EditorTabRestoreDecision.Drop` for a document that
   is gone and `Keep(tag)` for one that remains.
3. It removes the groups that ended empty, and it prunes the arrangement of the removed ids.
4. It arranges the groups.

- **A null tag is valid.** A host that makes a view lazily answers `Keep()` and later calls `SetTag`, which
  stores the tag and raises `Changed`. `EditorTab.Tag` becomes read-only, so every change of a tag reaches a
  view that draws the layout.
- **The host makes the views first.** The restore is synchronous so that no handler sees a half-built
  layout. It replaces the old layout without asking about unsaved text: every old tab closes and raises
  `TabClosed`, and `Changed` follows once. A host calls it at start, or after its own close of every tab.
- **A state the layout cannot read changes nothing.** `Restore` throws `ArgumentException` in each of these cases,
  and the host then opens its defaults:
  - The version is one that the layout does not know.
  - The state holds no arrangement or no list of groups.
  - Section 4.5 finds the arrangement unreadable.
  - A group state names an id that the arrangement lacks.
  - A group state holds a null tab.
  - Two group states name one id.
- **`Restore` repairs what it can.**
  - Missing shares become equal shares, and shares that do not sum to 1 are normalized.
  - Pinned tabs move first, and a group keeps its first preview tab.
  - A document text that is no URI, or a second tab of one document in a group, is dropped without asking the
    restorer.
- **`Bounds` reuses `WindowBounds`**, the pixel rectangle that `WindowFitPlanner` fits to the monitors that
  exist. A floating area saved on a monitor that is gone therefore reopens on one that exists. The adapters
  convert between that rectangle and the numbers of a library through the windowing adapters ([adapters page,
  section 5.4](DockingAdaptersDesign.md#54-floating-windows-and-focus)).

Why the model needs it without AvalonDock or Dock: the tabs the user had open, where they stood, which were
pinned and in which window are state worth restoring in any host. A restore that drops missing documents
belongs with the rules that collapse an empty group, so it is an operation of the layout and not code of each
host.

### 4.8 Closing a set of tabs or a window

`EditorTabCloser` closes a set of tabs with `CloseAsync` and the tabs of an area with `CloseAreaAsync`. Both
run as one operation. The host is asked once per unsaved document, one at a time, and a `Keep` answer stops
the rest. `CloseAllAsync(null)` has a name of its own, because a `null` argument to `CloseAsync` would fit
both its tab overload and its list overload.

Why the model needs it without AvalonDock or Dock: a window is a unit of closing in any view that has windows.
A host that closes the tabs of a window with one `CloseAsync` per tab asks in an order nobody chose, and it
keeps closing after the user kept a document.

### 4.9 Evolution and what stays out

The shape follows the [architecture evolution
guide](ArchitectureEvolutionGuide.md#evolution-after-publication):

- **A new type or member is additive**, and so is a new optional `init` property of a state record. The
  records have no positional parameter and no `required` member, so they grow by an optional property.
- **A changed member is breaking.** `EditorSplitDirection` is a closed set of four edges, and
  `EditorSplitOrientation` a closed set of two. A fifth edge or a third orientation therefore needs a major
  release. `EditorSplit` exposes `Orientation`, `Children` and `Shares`, and nothing of a binary split.
  `EditorTab.Tag` has no public setter, so every change of a tag goes through `SetTag`.
- **The saved format is persisted state.** A release that raises `Version` reads the older versions too, as
  the persisted-format rule asks. Until then, `Restore` accepts only the version that
  `EditorLayoutState.CurrentVersion` names.

The model holds no panel or tool concept, no event per kind of change, no id of a library and no window
object. The panels of a host are not tabs ([adapters page, section
6](DockingAdaptersDesign.md#6-tool-windows)), and a docking view reads `Changed` and diffs.
