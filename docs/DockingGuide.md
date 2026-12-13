# Docking guide

`Nickelony.Toolkit.Docking` keeps the [editor layout](EditorGroupsGuide.md#tabs-and-editor-groups) of
`Nickelony.Toolkit.EditorGroups` and the layout of a docking library in step. A host gets the floating
windows, the drop overlays, and the tool panels of the library, and the layout keeps the pinned tabs, the
preview tab, the order of use, and the question before unsaved text goes. The layout owns the editor area, and
the library is a view of it. The [design note](DockingDesign.md) gives the reasons and what each library does.

The package names no library. An engine package implements one small surface over its library. The package
turns each edit of the library into operations of the layout, and it makes the library equal the layout again.

## How an edit travels

1. **The library changes its own arrangement first**, during a drag or a command, and tells its adapter.
2. **The adapter asks for a reconcile** with `DockingSynchronizer.RequestReconcile`. The reconcile runs once,
   after the call that raised the event has returned. `DeferReconcile` delays it while a gesture is half done, such as a
   window that the user drags.
3. **The synchronizer reads what the library shows** through `IDockingTarget.Capture` as a `DockingSnapshot`:
   a `DockingAreaSnapshot` for each window with its bounds, a tree of `DockingNodeSnapshot`s for the splits
   with their shares, the panes with the strip order of their documents, and the focused pane.
4. **It applies the snapshot to the layout** with `Move`, `MoveToNewGroup`, and one `Arrange`, so the layout
   applies its rules. A tab that moves into a group that already shows its document merges, and a pinned tab
   stays before the unpinned ones. A pane that the library made gets a group, and a tab that was alone in its
   group keeps the group, so a floated group keeps its identity.
5. **It makes the library equal the layout** through `IDockingTarget.Apply` when the two differ, such as a
   merged tab or a tab put back before the pin border.

A change of the layout reaches the library through `Apply` without a reconcile. A library edit that arrives
while a reconcile is pending or held waits for that reconcile, because the reconcile reads the library first
and repairs it afterward.

A library that shows what the synchronizer last made it show has proposed nothing. A reconcile that finds the
library in that state applies no proposal, so a change that the host made to the layout meanwhile reaches the
library instead of being undone. An `Apply` that a deferral refuses asks for the reconcile that runs when the
last deferral ends. A group or a floating area that the layout gained after the library last drew keeps its place in the layout
through the reconcile, because the library shows no pane or window for it yet. A group that the layout moved keeps
its place too, because the library still shows the group where it was before.

## The surface of an engine package

```csharp
public sealed class MyDockingTarget : IDockingTarget
{
    public DockingSnapshot Capture() => /* read the panes, splits and windows of the library */;

    public void Apply(DockingSnapshot wanted, DockingMap map)
    {
        // Create the library object of each element whose Key is null and bind it,
        // reuse the objects of the keys that stay, and remove what the snapshot lacks.
        map.Bind(pane.Group!, libraryPane);
    }
}

var synchronizer = new DockingSynchronizer(layout, new MyDockingTarget(), dispatcher);

myLibrary.LayoutEdited += (_, _) => synchronizer.RequestReconcile();

synchronizer.ApplyLayout();   // show the layout once the wiring is done
```

- **Panes, documents, and windows are matched by object.** `DockingMap` pairs each library object with a
  group, a tab, or a floating area by reference, because the id of an element that a drop creates is the
  library's, not the layout's.
- **A library that replaces its whole arrangement clears the map.** `DockingMap.Clear` drops every pair, so
  the next reconcile finds each group and floating area without a library object. It keeps each one at its
  place in the layout instead of reading the missing object as a close.
- **A snapshot of the layout carries both sides.** `DockingPaneSnapshot.Group` and `DockingTabSnapshot.Tab`
  name the layout element, and `Key` names the library object that already stands for it, or is `null` while
  the library has none.
- **A split whose shares cannot be read gets equal shares.** The shares are equal when they are missing,
  do not match the children, or are not positive and finite. A library may report the not-a-number proportion
  of a dock that no layout pass has measured, and the synchronizer never writes one.
- **The edits that `Apply` makes are not proposals.** A library event that arrives while the synchronizer
  applies a change is ignored.
- **A library that shows no pane anywhere is applied, not read.** A reconcile before the first apply shows
  the layout instead of emptying it. A main area with no pane beside a window that has one is a change to
  read, and the main area then keeps the groups that no window shows, or an empty group when there are none.
- **A panel that has the focus leaves the active group where it is.** `DockingSnapshot.ActivePaneKey` is
  `null` while a panel has the focus, and `LastActivePaneKey` names the editor pane that last had it. The
  synchronizer compares the active group of the layout with that pane, so a click in a panel leaves the editor
  area as it is, and a host command that activates another group reaches the library. A library that reports
  neither pane has no opinion.
- **A pane that took over the group of another pane stands for it.** A drop or a float of the only tab of a
  group makes a new pane for the group, and the pane that the library keeps empty is dropped from the
  arrangement.
- **A reconcile that fails is logged, and the layout is shown over the library.** No exception leaves the
  posted call. An `Apply` that fails is logged and asks for a reconcile, so no exception reaches the host
  call that changed the layout. The synchronizer and the presenter take an optional `ILogger` that receives
  the fault.

## Closing a window

A library asks to close a window with one request for each document in it, or with one request for the window.
The question about unsaved text is asynchronous. The adapter cancels each request and hands it to a
`DockingCloseCoalescer`. The coalescer closes everything that arrived in one dispatcher turn through the
`EditorTabCloser`: a single window by area, and any other set by tab. The user is asked once for each unsaved
document, and a `Keep` answer stops the rest. A window that holds a pinned tab closes whole, the pinned tab
included, because a pinned tab spares only the close of one tab.

## A host that docks panes and keeps no documents

A host with no text documents, such as a 3D map editor, docks its panes with the packages of this page and
takes no `CodeKit` package. The closer asks the host which documents are unsaved, so a host with none answers
`false`, and the question before a close never runs. The host adds `Nickelony.Toolkit.AsyncCoordination.Wpf`
for the `UiDispatcher` below, or passes an `IUiDispatcher` of its own, because the engine package does not
bring a dispatcher. This is the whole of the WPF wiring:

```csharp
using Nickelony.Toolkit.AsyncCoordination.Wpf;
using Nickelony.Toolkit.Docking;
using Nickelony.Toolkit.Docking.AvalonDock.Wpf;
using Nickelony.Toolkit.EditorGroups;

var dispatcher = UiDispatcher.FromCurrent();
var layout = new EditorLayout();

using var closer = new EditorTabCloser(
    layout,
    static _ => false,
    static (_, _) => Task.FromResult(EditorTabCloseDecision.Close),
    dispatcher
);

using var dock = new EditorAvalonDockPresenter(
    layout,
    closer,
    dispatcher,
    new EditorAvalonDockPresenterHooks { GetTitle = tab => Title(tab), GetContent = tab => Content(tab) }
);

dock.AddPanel(new DockedPanel { Id = "rooms", Title = "Rooms", Content = roomsPanel, Side = DockedPanelSide.Left });

window.Content = dock.Root;
```

The Avalonia host takes `Nickelony.Toolkit.Docking.Dock.Avalonia` and
`Nickelony.Toolkit.AsyncCoordination.Avalonia` and writes `EditorDockPresenter` with
`EditorDockPresenterHooks` in the same shape. A host that also keeps documents in a store passes
`coordinator.IsDocumentDirty` of `Nickelony.CodeKit.Documents.Views.Coordination` as the second argument
instead.

## The Dock adapter

`Nickelony.Toolkit.Docking.Dock.Avalonia` is the engine package over `Dock.Avalonia` and
`Dock.Model.Avalonia`. `EditorDockPresenter` wires the surface above, and its `Root` control goes into the
window of the application. The host adds the `DockFluentTheme` of `Dock.Avalonia.Themes.Fluent` to its styles.

```csharp
var dock = new EditorDockPresenter(
    layout,
    closer,
    UiDispatcher.FromCurrent(),
    new EditorDockPresenterHooks { GetTitle = tab => titles[tab], GetContent = tab => editors[tab] }
);

dock.AddPanel(new DockedPanel { Id = "explorer", Title = "Explorer", Content = explorer, Side = DockedPanelSide.Left });

window.Content = dock.Root;
```

- **The model of the layout.** One proportional dock holds the root node of the main area. Each floating area
  is a window of Dock whose root holds the root node of that area. A group is a document dock. A split is a
  proportional dock with a splitter between its children. A tab is a document whose `Content` is the control
  that `GetContent` answers once. The control stays the same while the tab changes group or window, so an
  editor keeps its text and its caret.
- **A document stays in the editor area.** The drop overlays refuse a document dropped on a tool dock or on an
  edge of the whole layout, because the layout owns the editor area.
- **A pinned tab does not close by accident.** The document of a pinned tab cannot close by a gesture of the
  library, so its tab has no close button and no middle click. The adapter draws no pin, so the host marks a pinned
  tab through its title hook and offers Unpin and Close in its menu. `EditorTabCloser.CloseAsync` still closes the
  tab, and so does the close of its window, which closes the whole area.
- **A close goes through the closer.** The presenter cancels each close of a document or a window and runs it
  through the `EditorTabCloser`, so the question about unsaved text comes first. A window that a drop emptied
  closes without closing a tab. A window that closes together with its owner closes none of its tabs either. A
  close that faults, such as a hook that throws, is logged and leaves its tabs open.
- **A floating window keeps the bounds the user gives it.** The library raises no event for an edge resize or
  a snap of the window system. The presenter therefore asks for a reconcile on the `Resized` and
  `PositionChanged` events of the host window, and the layout takes the new bounds before the next change
  would put the window back.
- **The host stops the presenter before its window closes.** `Dispose` stops following the layout and releases
  the attachments of the windows that are still open. The windows that close with the application then leave
  their tabs open, and the layout saves as it was.
- **Panels belong to the host.** A panel is no tab of the layout. The host gives each panel its side, the
  share of the dock of its side (the first panel of a side sets it until the user drags the splitter), and whether it is
  shown, and the drop overlays let a panel reorder only inside its own tool dock.
  `CapturePanels` returns a text that holds a record for each panel in the order of the tabs of each dock, and
  `RestorePanels` puts them back, because the serializers of Dock fail to read back a layout of its Avalonia
  models. A host saves the text beside the `EditorLayoutState` of `EditorLayout.Capture`, as it saves the text of
  the AvalonDock adapter. A text that `RestorePanels` cannot read throws `ArgumentException`, and the panels stay
  as they were.
- **The presenter turns the document selector off.** Ctrl+Tab stays with the key bindings of the host. The
  switch is `DockSettings.SelectorEnabled`, which holds for the whole process: the first live presenter
  remembers the value it found, and the last one to dispose restores it.

## The AvalonDock adapter

`Nickelony.Toolkit.Docking.AvalonDock.Wpf` is the engine package over `Dirkster.AvalonDock`
5.x. `EditorAvalonDockPresenter` wires the surface above, and its `Root`, the `DockingManager`, goes into the
window of the application.

```csharp
var dock = new EditorAvalonDockPresenter(
    layout,
    closer,
    UiDispatcher.FromCurrent(),
    new EditorAvalonDockPresenterHooks { GetTitle = tab => titles[tab], GetContent = tab => editors[tab], AttachWindow = AttachKeys }
);

dock.AddPanel(new DockedPanel { Id = "explorer", Title = "Explorer", Content = explorer, Side = DockedPanelSide.Left });

window.Content = dock.Root;
```

- **The model of the layout.** One `LayoutDocumentPaneGroup` in the center of the root panel holds the root
  node of the main area. Each floating area is a `LayoutDocumentFloatingWindow` whose root group holds the
  root node of that area. A group is a `LayoutDocumentPane`. A split is a nested group of the split's
  orientation. A tab is a `LayoutDocument` that the presenter makes once, and its `Content` is the element
  that `GetContent` answers. The element stays the same while the tab changes group or window.
- **The groups of the library are edited in place.** A floating window follows its root group, so the
  presenter changes the children of that group and never replaces it. The presenter makes a window from the
  first document of its area through `DockingManager.CreateFloatingWindow`, shaped to the arrangement of the
  area. It shows the window itself, because `LayoutContent.Float` queues the show, and a window that the
  layout closes in the same turn would be shown after it closed.
- **A reorder and a drop are proposals.** The root of AvalonDock raises `Updated` only when an element changes
  its parent. The presenter therefore also follows the children of each document pane, so a reorder, a drop, a
  float, and a dock back all reach the reconcile.
- **The tab strip never reorders the model.** The panel of AvalonDock moves the selected tab of an overflowing
  strip to the front. That fights the strip order of the layout and loops against the pin border. The
  presenter gives the pane a template with a strip that scrolls instead, and it keeps the theme's style for
  everything else.
- **The time of a new tab grows with the open tabs, inside AvalonDock.** Opening a tab at thirty open tabs takes
  about three times as long to lay out as at five. Replacing the tab template with a bare content presenter, the strip
  with the panel of AvalonDock, or the header with the one of AvalonDock changes nothing measurable, so the adapter
  keeps its templates small (a tab holds about twenty elements) and invalidates the measure of the two tabs a new tab
  changes and no other.
- **A tab header shows what the library lacks.** The title of a preview tab in italics, a dot for a tab with
  unsaved text, and a pin for a pinned tab show state that AvalonDock does not hold. The layout supplies the
  pinned and preview state, and `IsDirty` supplies the unsaved state. Each tab item uses the title as its
  automation name.
- **A tab does not change size or move its title.** The tab has one padding and one margin in every state, which
  `EditorAvalonDockPresenterTabPadding` (default `12,0,8,0`) and `EditorAvalonDockPresenterTabMargin` (default
  `0`) set and a change of which reaches the open tabs. The header ends in a slot of 16 by 16 device-independent
  pixels that is always reserved, so the tab is as wide unsaved or pinned as it was. A tab with unsaved text shows
  the dot in every state, selected or not and with the pointer anywhere on the tab, so the active document shows
  that it is unsaved. The dot turns into the close button, or into the pin of a pinned tab, only while the pointer
  is over the slot itself. A tab with no unsaved text shows the close button while the pointer is over the tab or
  the tab is selected, and the pin of a pinned tab always. Keyboard focus never changes the slot, and the buttons
  take no focus. A button that does not show keeps its place in the tree with no opacity and no hit area, so UI
  Automation can still invoke the close button or the pin of a tab that shows the dot. The dot is drawn in the
  foreground of the state of the tab, so it has the contrast of the title against the background of that state. The
  header item of a tab is the adapter's own, so the theme of the library pads, sizes and moves nothing in it, and the
  title stays at one pixel in every theme. The item covers the whole tab, its padding included, so the middle click, the
  menu and the drag work over all of it. The close button is the adapter's, with an explicit style like the pin: it runs
  the close command of the library, which goes through the closer, its tooltip and accessible name are
  `EditorAvalonDockPresenterOptions.CloseLabel` (default the "Close" that AvalonDock localizes, `null` for none),
  and its glyph is the geometry of `EditorAvalonDockPresenterTabCloseGeometry`, an X by default. The close button
  and the pin take their hover and pressed backgrounds from `EditorAvalonDockPresenterTabCloseBackgroundHover`
  and `...Pressed`. The theme of the library gives the tabs of the editor area no close button, glyph or hover
  color. The accent stripe of the selected tab overlays
  the tab and moves nothing.
- **A tab may show an icon.** The `GetIcon` hook gives an `ImageSource` for a tab, or `null` for none. The
  presenter sets it as the `IconSource` of the document each time it applies the layout to the tab and on
  `Refresh`, and the header shows it at 16 by 16 device-independent pixels before the title. A tab with no icon
  shows nothing in its place, so a file icon that changes with the state of the tab needs a `Refresh` after the
  change. The Dock adapter has no header of its own and no icon hook.
- **A tab may show a tooltip.** The `GetTooltip` hook gives what the tooltip of a tab shows, a string, a `ToolTip` or
  any content that the `ToolTip` property of an element takes, or `null` for none. A host with documents of the
  same name in different folders answers the path of the document, so the user can tell the tabs apart. The presenter
  sets it as the `ToolTip` of the document each time it applies the layout to the tab and on `Refresh`, and the tab
  item binds it, in every theme that gives the document pane an item container style: a theme that binds the
  tooltip of its tabs and one that does not show the same. A host that gives no hook keeps the `ToolTip` it sets on
  a document itself, and the presenter adds no binding. The pin and the close button of the header keep their own
  tooltips, `UnpinLabel` and `CloseLabel`, while the pointer is over them. Dock.Avalonia 12.1 has no tooltip on the
  model of a document and none in its theme. A `ToolTip.Tip` style on its `DocumentTabStripItem` would replace no
  template, but it must reach every floating window without touching the styles of the application, and it needs
  Avalonia tests, so the Dock adapter has no tooltip hook until an Avalonia host asks for one.
- **The menu of a panel may show icons.** The menu that AvalonDock shows for a panel comes from the theme of
  the manager and draws no icons. The `GetPanelMenuIcon` hook gives an `ImageSource` for each
  `DockedPanelMenuItemKind` (`Float`, `DetachToWindow`, `Dock`, `DockAsDocument`, `AutoHide`, `Close` and
  `Hide`), or `null` for none, and the presenter shows it before the item at 16 by 16 device-independent
  pixels. The theme decides which of the items its menu shows. The presenter names an item by the command that
  it binds, such as `FloatCommand`, so the menu keeps its items, their order and their commands, an item that
  already has an icon keeps it, and an item that binds another command is left alone. The presenter asks on
  the UI thread when the manager gives it a menu, which happens when the manager loads and when its theme
  changes, and on `Refresh`, so a host that draws its icons for the theme calls `Refresh` after a switch. A
  host that gives nothing sees the menu that its theme draws.
- **The default glyphs of the menu are opt-in.** A host that sets `ShowDefaultPanelMenuIcons` in the options
  of the presenter gets a line glyph of the library before each item whose icon the hook leaves out, and the
  icon of the hook always wins. The glyph is stroked in the color of the text of its item, so it follows the
  theme and dims with a disabled item. Each glyph is a geometry that a host maps through a key of
  `EditorAvalonDockResourceKeys`, which the [editor and drawn-surface keys
  guide](ThemingEditorKeysGuide.md#the-keys-of-the-avalondock-tabs) lists.
- **A pinned tab does not close by accident.** The pin stands in place of the close button in the slot, and a
  click on the pin unpins the tab through `EditorLayout.Unpin`. The pin has an explicit style, so the button
  style of the host does not resize it, and its tooltip and accessible name are
  `EditorAvalonDockPresenterOptions.UnpinLabel`. The document of a pinned tab has `CanClose` set to `false`,
  so the close command of the library is disabled for it, the slot shows the pin and not the close button, and
  its middle click does nothing. The `Pin` and `Unpin` of the layout reach the document at once, with no call
  of `Refresh`. A close that the host asks for still closes the tab: `EditorTabCloser.CloseAsync` closes any
  tab, pinned or not, so a Close command in the context menu of the host works for a pinned tab. Close All,
  Close Others and Close to the Right spare it. The menu of AvalonDock, which shows while `GetContextMenu`
  answers `null`, follows the flag: its Close is disabled for a pinned tab, and its Close All and Close All
  But This spare it. AvalonDock disables the close button of the frame of a floating window while a document
  of the window cannot close, so the presenter gives that button its own command, which closes the whole area
  of the window, pinned tabs included, and the close of the window by the system or by Alt+F4 does the same.
  The keys, such as Ctrl+W, stay with the host.
- **A close goes through the closer.** The presenter cancels each close of a document and runs it through the
  `EditorTabCloser`. The close command of a floating window closes its documents one at a time in one turn, so
  a `DockingCloseCoalescer` makes them one close, and the user is asked once for each unsaved document.
  The button of a floating window makes AvalonDock cancel the close of the window and keep a flag that turns its
  later close of that window into a no-op, so the presenter closes the emptied window itself once its tabs are
  closed. No window without a document stays open.
- **A reconcile waits while a window is dragged or a mouse button is held.** The move loop of the window
  system pumps the dispatcher, and a reconcile there would read a half-floated window.
- **A floating window is the host's to attach.** `AttachWindow` hands each window to the host as it opens, so
  the host can attach its key bindings, and a window that a restored layout brings back is handed over too.
  The handle that it returns is disposed when the window closes. A
  window that the user moves, resizes, or maximizes asks for a reconcile through its own events, and its
  bounds go through `Nickelony.Toolkit.Windowing.Wpf`.
- **A WinForms host enables the keyboard of the window in `AttachWindow`.** A floating window is a modeless
  WPF window, and the message loop of WinForms does not pump its keyboard, so it gets no typed text. The package
  takes no WinForms dependency, so the host calls `ElementHost.EnableModelessKeyboardInterop(window)` of
  `System.Windows.Forms.Integration` for each window it is handed, and returns the handle of its other attachments,
  or `null`.
- **A floating window that closes gives the focus back.** The content of a floating window stands in a source of
  its own, so the focus is lost when the active window closes or docks back, and it lands on the window of the host.
  Once the layout has settled, the presenter gives the focus to the content of the active tab, or to the element that
  `GetFocusTarget` answers for it. It leaves the focus where it stands when it is in the editor area, or in a
  window of another source.
- **The presenter applies `GenericTheme`.** With `Application.ThemeMode` set, the overlay window of AvalonDock
  found no template, and the first drag ended the process. The presenter therefore sets `GenericTheme` on the
  manager, so the manager merges the generic dictionary of the library into its own resources and into those
  of each window it opens. A host replaces `Root.Theme` with a theme of its own, and the presenter applies its
  pane and tab templates to the style that the new theme gives.
- **The tab strip and the tabs read the keys of the adapter.** The pane template, the tab template, and the
  header of a tab take their colors from `EditorAvalonDockResourceKeys`, so the Light, Dark, and Classic
  dictionaries of the package and a host's override reach them. The button that lists the tabs of a pane takes its style
  from `EditorAvalonDockPresenterMenuButtonStyle`, which is the style of the toggle button of a tool bar until a host
  defines the key. The [editor and drawn-surface keys
  guide](ThemingEditorKeysGuide.md#the-keys-of-the-avalondock-tabs) lists the keys.
- **The presenter turns the document navigator off.** Ctrl+Tab stays with the key bindings of the host.
- **Panels are anchorables of the library.** A panel stands on its side until the user moves it, and
  AvalonDock owns its size, auto-hide, and floating. `CapturePanels` returns the text that the serializer of
  AvalonDock writes, and that text holds the document panes as well. `RestorePanels` loads it, so the host
  saves the text beside the `EditorLayoutState` of `EditorLayout.Capture`.
- **The bottom pane stands under the editor column, or under the whole frame.** By default the frame is a row of the
  left panes, a column of the editor area above the bottom pane, and the right panes. A host that wants the frame of
  most IDEs passes `new EditorAvalonDockPresenterOptions { SpanBottomFullWidth = true }`, which makes the frame a
  column of the row of the left panes, the editor area and the right panes, above the bottom pane. The presenter makes
  the frame when the first bottom panel is added, and `RestorePanels` keeps the frame of the text it loads, so a host
  never rewrites that text to change the frame.
- **A panel stands beside another panel by `AnchorId` and `Relation`.** A `DockedPanelRelationKind` of `Below` or
  `Above` puts it in the column of the anchor, `Left` or `Right` in its row, and `TabbedWith` makes it a tab of
  the pane of the anchor. A column or row that runs the other way gets a group that holds the anchor pane and the new
  one, which share the room equally. The anchor is added first. A panel whose anchor is absent stands on its `Side`,
  and so does a panel whose anchor floats, because only `TabbedWith` joins a floating pane. A hidden anchor counts
  while the pane that it left is in the layout. An auto-hidden anchor makes the panel auto-hide on the same edge,
  as a tab of the group of the anchor or as a group beside it. An anchor that the user docked beside another pane
  sits in a pane group of AvalonDock, and the panel stands in that group in every relation. A panel without an
  anchor joins the pane of another panel on its `Side` only when that panel has no anchor either.
- **A restore reattaches the panels.** `RestorePanels` reattaches each panel to its content by its id. It
  drops a saved panel that the application does not offer, and it adds a panel that the saved text lacks on
  its own side, or beside its anchor. The application owns the titles and the minimum sizes, so each panel
  keeps its `Title` and each pane gets its minimum size from the panels it holds, and the restore ignores every
  document of the text.
- **A restore that fails leaves the layout as it was.** It throws `ArgumentException`, with the failure of the
  serializer as the inner exception, for text that AvalonDock cannot read.
- **A restore shows the editor area again.** The editor area is shown again in the new root of the library
  through a cleared map, so a floating window of the layout opens again.
- **Named layouts stay with the host.** `DockingLayoutStore` keeps a `DockingNamedLayout` for each name, and
  each one holds the `EditorLayoutState` of the editor area and the text of the panels. A name is unique
  ignoring case. The store captures to plain records that the host saves, and the menu that lists the names is
  the host's.
- **A host checks the version of a file it read.** `DockingLayoutStoreState.Version` is the version of the form, and
  `DockingLayoutStoreState.CurrentVersion` is the one that `Capture` writes. The `DockingLayoutStore` constructor reads
  no version, so a host compares the two before it hands the state over. The editor area of each layout has its own
  `EditorLayoutState.Version`, which `EditorLayout.Restore` and `Arrange` compare with `EditorLayoutState.CurrentVersion`.
- **`Save` makes a layout the one in force.** It adds or replaces the layout under its name.
- **`SaveActive` keeps what the user arranged.** It saves the layout in force before the host switches, so the
  arrangement made after the last switch is kept.
- **`TrySwitch` returns a layout for the host to apply.** The host applies it with `EditorLayout.Restore`, or with
  `EditorLayout.Arrange` when its tabs are open already, and with `RestorePanels`. `SwitchToDefault` makes the
  default layout the one in force and returns what was last saved for it, or `null` when the host saved none.
- **`Delete` removes a layout.** It marks the default layout in force when the deleted layout was in force, and
  changes nothing on screen: the host applies `DefaultLayout`, or the layout `SwitchToDefault` returns.

### The theme of the manager

The adapter themes the parts that it ships. It leaves the rest of AvalonDock to `DockingManager.Theme`: the
title bars and tab strips of the panels, the drop overlays, the frames of the floating windows, the menus (the
presenter only adds icons before the items of the menu of a panel), and the glyph of a tab's close button. A host
that runs dark sets the theme of the manager together with its own variant, so the chrome of the library follows:

```csharp
// Vs2013DarkTheme is in the package Dirkster.AvalonDock.Themes.VS2013 5.x.
dock.Root.Theme = isDark ? new Vs2013DarkTheme() : new Vs2013LightTheme();

// The tab strip and the tabs follow the keys of the adapter: merge the Dark dictionary for a dark look.
Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = EditorAvalonDockResourceKeys.DarkThemeUri });
```

- **The close glyph of a tab follows the theme, so it must contrast with the tab keys.** `GenericTheme` draws
  a dark glyph, which a dark tab hides, so a dark host sets a dark theme. `Vs2013LightTheme` draws a light
  glyph that is faint on the white selected tab of the Light keys, so a host that sets it checks the glyph
  against the tab colors that it keeps.
- **A theme that a host sets later reaches the panes.** The presenter replaces the pane style it patched, so
  the new theme's panels and the adapter's tabs agree without a reload.
- **The package maps no key onto a theme.** The brushes of a theme package are its own, and they change with
  its release. A wrapper that copied the keys of the adapter into them would have to follow every release. A
  host that wants the chrome to match its variant picks the theme package, and a host that wants other tab
  colors overrides the keys.
