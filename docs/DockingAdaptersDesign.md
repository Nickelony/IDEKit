# Docking adapters - design rationale

Part of the [docking design note](DockingDesign.md), this page owns the AvalonDock and Dock adapters, from how
each realizes the layout to the packages and the rejected alternatives.

## 5. The adapters

### 5.1 The seam

A neutral package holds the part that names no library: the description of a library's state, the reconcile of
sections 3.2 and 3.3 and a fake library for tests, so the logic of an edit is tested with no window. Each
engine package implements one surface over its library: it realizes the layout in the library, describes what
the library shows and reports that it changed. The packages are in section 9.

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
  and floats, which the measurements did without an exception; a live drive with an editor kept the caret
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
- **The user who resizes or moves a window raises no event of the library.** An edge resize, a snap and a move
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
  `RestorePanels`, and the user only reorders panels inside a tool dock.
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

## 9. Packages and verification

The adapters belong to the `CodeKit` family because they need `EditorLayout`. The id of an adapter names the
library and then the engine, because the guard that tells the engine of a library reads the last word of its
name, and because the neutral package takes the plain name `Docking` and leaves the names `Docking.Wpf` and
`Docking.Avalonia` free for a docking view of our own.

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

The neutral package is tested with no window, by headless tests that replay the sequences measured here: a drop
that merges, a subtree dropped from a window, a reorder across the pin border, a canceled close of a window, a
float, a dock back and a restore with missing documents. Each adapter is driven live with real input:

- **AvalonDock** is driven through the drop overlays, the move loop and the hold of the reconcile, a restored
  floating window through `LayoutRoot.FloatingWindows`, the tab panel, the header template, the key bindings of
  a floating window and the theme keys.
- **Dock** is driven through a real drag and drop on the drop compass, a float and a dock back, the drop policy,
  the panel records, the theme variant and the selector turned off.
- **The samples** dock their editor groups and panels in the library of their engine, and save and restore the
  layout through the workspace state.

## 10. Rejected alternatives

- **The library owns the layout and our rules apply over it.** Rejected: pinned tabs, the preview tab, the
  order of use and the closer would be written against two models that have none of them, and the saved format
  would follow each library and version.
- **A split: the library owns geometry and the layout owns membership.** Rejected: a group would exist in two
  places with two identities, the saved state would be two files that must stay in step, and the layout would
  learn a group from the library as it learns a tab, so the observation cost of the chosen design remains with
  none of its benefit.
- **Binary splits with a ratio.** Rejected: both libraries split with any number of parts, so a third pane
  would become a nest that nobody arranged, and the adapter would rotate that nest on every drop.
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
