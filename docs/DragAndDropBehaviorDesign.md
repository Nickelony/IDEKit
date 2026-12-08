# Drag and drop - behavior rationale

This page holds sections 6 to 8 of the [drag and drop design note](DragAndDropDesign.md). Section 6 covers the
attached behavior of an items control, section 7 the built-in policies, and section 8 the look.

## 6. The attached behavior

`DragAndDropBehavior` is a static class with the same properties in every engine. Each engine registers them,
and the shared source holds the attacher that they drive.

| Property | Type | Meaning |
| --- | --- | --- |
| `IsDragSource` | `bool` | The element starts a drag from a press of the primary button past the threshold. |
| `IsDropTarget` | `bool` | The element takes drops. WPF sets `AllowDrop` with it, which the descendants inherit. |
| `Hub` | `DragHub?`, inherited | Where drags are held. An element with no hub in its ancestors uses one hub of its own, so a list reorders itself with no setup. A host sets one hub on its window so that its controls exchange items. |
| `SourcePolicy` | `IDragSourcePolicy?` | What the element drags. An items control with none uses a `ListDragSourcePolicy` over its items. |
| `DropPolicy` | `IDropPolicy?` | What the element accepts. An items control with none uses a `ListDropPolicy` over its items when they are an `IList`. |
| `Options` | `DragOptions?` | The copy and link keys, the hover delay, and the texts of a refusal. The default is `DragOptions.Default`, which uses the Option key to copy on macOS. |
| `AutoScroll` | `bool`, default `true` | The nearest scroll viewer scrolls while the pointer is near its edge. |
| `Orientation` | `Orientation?` | Overrides the axis of an items control, which the handler reads from the panel of the control. |
| `PreviewTemplate` | `DataTemplate?` (`IDataTemplate?` in Avalonia) | The content template of the preview, which receives a `DragPreviewModel`. |
| `ShowsPreview` | `bool`, default `true` | Whether the source shows a preview at all. |
| `ReorderWithKeys` | `bool`, default `true` | Alt+Up and Alt+Down move the selected items by one place (section 6.7). |
| `ReportFault` | `Action<Exception>?` | Receives each failure the behavior contained: a policy that threw and a source under another hub. It runs on the UI thread and must not throw. |

The properties bind, so a view model supplies the policies, as gong's handlers do. The sample element below is
the whole setup of a reorderable list:

```xml
<ListBox ItemsSource="{Binding Triggers}" SelectionMode="Extended" dd:DragAndDropBehavior.IsDragSource="True"
dd:DragAndDropBehavior.IsDropTarget="True" />
```

Controls that exchange items share one hub. A window sets it once, as
`dd:DragAndDropBehavior.Hub="{x:Static local:App.DragHub}"` on the root element. A tree list takes its hub in
its constructor instead, and a list box inherits the property or creates its own. A source under one hub and a
target under another see no session, so the target would refuse everything with no visible cause. The target
reports that case in two ways:

- It shows the reason in `DropHint`, which is `DragOptions.OtherHubText` ("The source belongs to another drag
  hub" by default), beside the pointer.
- It reports the mismatch to `ReportFault` once each time the drag enters the target.

A target sees a drag of its own process only while that drag runs. So a descriptor of this process that the
target's hub does not hold names a source under another hub. `DragPayload.IsFromOtherHub` tells that case
apart from a drag of another process.

### 6.1 Sources that are not items controls

An element that is no items control has no selection, so its source policy supplies the items.
`DragSourceRequest` holds the element and, as a default, its data context as the one item. A policy returns
it, or its own list. Such an element is a target the same way: its `DropRequest` carries the pointer position
and no target item.

### 6.2 The press

- **A press on a selected row of a multi-selection waits.** The handler marks the press handled in the preview
  (WPF) or tunnel (Avalonia) phase when the row is selected, several rows are selected, and Shift is not held,
  because the engines change the selection on the press (section 2). Control waits too, because it is the copy
  key, and an extended list toggles the pressed row off at the press. So a Control-drag of a selection would
  lose the row the pointer is on. The release that started no drag then applies the press as the engine would
  have: a plain press selects that row alone, and a Control press toggles it. The threshold starts the drag of
  all the selected items.
- **A press on an unselected row selects it as usual**, and the drag then carries the selection.
- **The threshold is the engine's, not an option.** WPF uses the system's minimum drag distance, and Avalonia
  uses a fixed value of 4 device-independent pixels.
- **The items are in visual order.** A source never uses the order of the selection.
- **The nearest source takes the press.** An outer source leaves the press to a source nested inside it.
- **Only the primary button starts a drag.** A drag with the right button is not offered, because that button
  opens a context menu.

### 6.3 The target of an items control

The handler finds the item under the pointer by hit-testing the bounds of the realized containers, which it
reads from the items panel of the control. A container is matched to its index by the container generator in
WPF and by `IndexFromContainer` in Avalonia. Only realized containers can be hit, so a virtualized list is
safe.

- **The orientation comes from the panel.** A `StackPanel`, `VirtualizingStackPanel`, or `WrapPanel` reports
  its orientation, and the `Orientation` property overrides it. A horizontal list splits an item at half its
  width and honors the right-to-left flow of the control.
- **The zones come from `DropZoneResolver`.** The resolver with the `Reorderable` policy splits a leaf at
  half its extent, and a node of a tree at a quarter and three quarters. The upper zone is `Before`, the lower
  is `After`, and the middle of a node is `Inside`. An expanded node turns its lower zone into `FirstChild`.
  The `Sorted` policy is the tree list's default, and the handler does not use it.
- **Empty space drops beside the nearest item.** A pointer over the control but over no container is placed by
  the nearest item along the layout axis: before the first item when the pointer is ahead of it, and after an
  item when the pointer is past it. An empty list takes the drop at its end, with the `Target` indicator.
- **The request carries the index to insert at.** It also carries the list that receives the items. The
  handler takes the index of the container, moved by the placement, only while that list holds the target item
  at that index, because a filtered view numbers its containers apart from the list. Otherwise, it uses
  `IndexOf(targetItem)` in that list. `DropIndexOperations` gives the index after the moved items are removed.
  A drop that leaves the list as it is gets a rejection.
- **A filtered view works, and a sorted or grouped one refuses a reorder.** A filter changes which items are
  shown and not where they sit in the source, so a drop beside a shown item lands correctly. A WPF view that
  sorts (`SortDescriptions`) or groups (`GroupDescriptions`) has a visual order that the source does not keep.
  So the handler rejects a reorder there with a reason, and a host with such a view drops into its source with
  a policy of its own. Avalonia has no sorted or grouped view of a plain list, so it has no such rejection.
- **The key of a position is an index.** The key of a position over a list is the zero-based index of the item
  in the control, boxed. `DropRequest.TargetItem` and `InsertIndex` carry the item and the place in the list.
- **A tree lists its nodes as rows.** The rows of a `TreeView` are the nodes it shows, in drawing order. A
  node is the header of its container, because the container also holds its children. The zones are the
  `Reorderable` zones of `DropZoneResolver`, as in the zones bullet above. A leaf splits at half its height,
  and a node that holds items takes the middle half inside, the upper quarter before, and the lower quarter
  after, or it takes the first child when it is expanded. A drop after the last item of a nested node lands at
  the level under the pointer: at the depth of the node, or beside the nearest ancestor that the node closes
  whose depth the pointer reaches.
- **A drop lands in the list that holds its target.** A drop beside a node lands in the list that holds the
  node. That is the `ItemsSource` that the template of its parent gave the parent's container, or the list of
  the control for a top-level node. A drop inside lands at the end of the list of the node, and a drop as its
  first child lands at its start. A node that the template gave no list takes no drop inside, and a tree built
  of `TreeViewItem` objects uses their own `Items`.
- **A move leaves the list that held the node.** The session names the list of the pressed node as its origin,
  and the items of a selection that another parent holds stay out of the drag. A move between two lists of one
  runtime type removes the node from its old list after it arrived in the new one. `ListDropPolicy<T>` serves
  lists of different types.
- **A node cannot go into its own subtree.** The coordinator refuses a drop on a dragged node and on any node
  under one, through the ancestry that the layout reports.
- **A hovered node expands after a delay.** A decision with `ExpandTarget` expands the hovered node after the
  delay of the options, from the frame timer that also scrolls. The list policies set it for every drop inside
  a node, so a collapsed node that holds children opens under a pointer that rests on it.

### 6.4 The insertion line, the highlight, and the scroll

The handler shows the `DropLine` for `Before`, `After`, and `FirstChild`, and the `DropHighlight` for `Inside`
(section 8.2). A frame timer runs while a drag is over the target. On each tick it advances the hover timer
and scrolls the scroll viewer along the layout axis by the step of `AutoScrollCalculator`. That step grows
with the depth of the pointer into the edge band. `DropState` holds that one step, and
`DropState.IsIndicatorBelow` says whether the line sits at the lower edge of its item. The timer stops when
the drag leaves the target.

### 6.5 Leave and enter

The events that reach a target come from its rows, so moving between two rows raises a leave and an enter in
one callback (section 2). A leave is tentative, because its position is stale and nothing else ends the hover
when the source is outside the hub:

1. A leave posts a check at Input priority and changes nothing else.
2. An enter or over of the same target before the check runs cancels it. A row-to-row move ends that way.
3. A check that runs with no such event ends the hover. It stops the timer, cancels a deferred answer, and
   removes the indicator.

The check runs inside the pumped loop while the button is held. It runs after `DoDragDrop` returns when Escape
ends the drag. A drop ends the hover too. The engines follow the same rule. Avalonia on Windows uses the same
OLE target, and it hands over from one row to the next as a leave and an over in one callback. Its leave on
Escape carries the origin of the window. The tree list is one surface that raises one leave when the pointer
leaves it, so its leave ends the hover at once.

### 6.6 After a drop

The handler selects the items of the result's keys, or the inserted items for `ListDropPolicy`, and focuses
the control. A move inside one list removes and inserts, so the handler selects the moved items again by
identity afterwards.

### 6.7 Reordering without a pointer

A reorder that only a pointer can do fails a keyboard user. The move has two routes that share one path:

- **The policy moves by a delta.** `ListDropPolicy.MoveAsync(list, items, delta)` builds the `DropRequest`
  of the neighbor that the delta names, with the placement `Before` or `After`. It then runs the policy's own
  `Decide` and `DropAsync`. A host with its own key map binds its keys to the call.
- **The handler binds Alt+Up and Alt+Down by default.** While `ReorderWithKeys` is on, and the control is a
  drop target whose items are not in a sorted or grouped view, the keys move the selected items of a list by
  one place. In a tree view they move the items among their siblings. The handler builds the same request that
  `DropRequest.CreateMove` gives, for whatever policy the target has. So a host policy that refuses a drop
  across groups refuses the key as well, and one that writes through an undo stack records the key like a
  drag. A host that needs the keys turns the property off.

## 7. The built-in policies

`ListDropPolicy` and `ListDragSourcePolicy` work on an `IList`, and they name no engine type. So they are
testable without a window.

- **Reorder.** For an origin that is the target list, the policy removes the moved items and inserts them at
  the index that `DropIndexOperations` gives, in their visual order.
- **Move between lists.** The policy inserts the items into the target list and removes them from the origin.
  The effect is `Move` unless the copy key is held and the list has a `CloneItem`.
- **Copy between lists.** The policy inserts a clone for each item. `ListDropOptions.CloneItem` supplies the
  clone. Without a `CloneItem`, the list offers no copy.
- **Moves by key.** `MoveAsync` is the reorder of section 6.7.
- **Which items.** `ListDropPolicy` reorders inside one list, and it exchanges items only with a list of the
  same runtime type. So the item type is the same without a look at `IList<T>`. A pair of lists of different
  types, such as a `List<Trigger>` and an `ObservableCollection<Trigger>`, takes `ListDropPolicy<T>`, which
  accepts every item that is a `T`. Neither policy uses reflection, so trim analysis has nothing to report.
- **The hooks that change a list.** `ListDropOptions` carries `Insert`, `Remove`, and `Move`. `Insert` and
  `Remove` default to the calls of `IList`. `Move` defaults to `null`, so the policy removes and inserts
  instead. The policy calls `Move` for the reorder of one item only, because the indexes of several moves
  shift each other. A host that wraps an `ObservableCollection<T>` sets `Move` to its `Move`, which raises one
  change. A host with a model or an undo stack sets each hook to call its commands. A host that needs more
  writes an `IDropPolicy` over `DropRequest.InsertIndex` and `TargetItem`.
- **No external payload by default.** A list accepts nothing from outside this hub until a host supplies a
  policy that reads `DragPayload.FilePaths` or `Text`.

The policies keep no state between two drags, so one instance serves several controls of the same item type.

## 8. The look

The look is the one the lookless note decides: templated controls whose keys belong to a public type.

### 8.1 Controls

| Control | Shows | States |
| --- | --- | --- |
| `DropLine` | The insertion line between two items. | |
| `DropHighlight` | The highlight of the item, subtree, or control that a drop goes inside. | |
| `DropHint` | The text beside the pointer: the hint of the policy or the reason a drop is refused. | `DropEffect`: `None`, `Move`, `Copy`, `Link` |
| `DragPreview` | The preview that follows the pointer. Its content is a `DragPreviewModel`. | |

- **They are templated controls with a default theme per engine.** WPF derives from `Control` and Avalonia
  from `TemplatedControl`. The parity guard of the lookless note compares their keys and states. `DragPreview`
  is a `ContentControl` in WPF. In Avalonia it is a `TemplatedControl` with a `Content` and a
  `ContentTemplate` of its own, because an Avalonia `ContentControl` has a template with no theme at all. The
  check for a missing include would find that template, and the preview would draw the type name of its model.
- **None of the four controls declares a part.** Each default template is a border, with the text block of the
  hint and the content presenter of the preview. Nothing in them is a behavior a host could lose, so none of
  them has a `PART_` name. The seams look up `PART_Header` only in the containers of an items control, which
  are not these controls.
- **`DropHint.DropEffect` replaces gong's template for each effect.** The property is not named `Effect`,
  because `UIElement.Effect` is the bitmap effect of WPF. The default themes draw the same hint for every
  effect. A host that wants a copy hint of its own sets a trigger or a pseudo-class on one control.
- **`DragPreviewModel` holds the items.** It carries the dragged items, their count, and the label of the
  source policy. The default template shows the label with the count. A host's `PreviewTemplate` draws the
  items as it likes, and it replaces gong's preview templates, its multi-item panel, and its count limit.

### 8.2 The indicator host

An items control shows the line, the highlight, and the hint in the `AdornerLayer` of its window, in every
engine. The adorner holds the line, the highlight, and the hint, and it arranges them from the item bounds in
the target. It clips to the bounds of the target, so that an item scrolled half out of view does not show a
line outside the control. It is created when a drag enters the target, removed on leave or drop, and invisible
to hit tests.

- **A target without a layer shows no indicator.** A WPF control that has no `AdornerDecorator` above it gets
  no line, and it still takes the drop. A list in an `ElementHost` has a layer, so a WinForms host shows the
  line. Drag events reach the list through the host.
- **The tree list uses the same controls on its own canvas.** It has no adorner, because its geometry is its
  canvas.
- **A control of an adorner is parented to the layer.** Avalonia gives it its template through the layer as
  its logical parent (section 2).

### 8.3 Keys

One key holder, `DragAndDropResourceKeys`, names every key. It comes from one shared source, and the keys are
typed `ComponentResourceKey` in WPF and `string` in Avalonia. The holder also exposes the addresses of the
theme files, as the lookless note decides.

| Key | Styles |
| --- | --- |
| `DropLineBackground`, `DropLineThickness` | the insertion line |
| `DropHighlightBackground`, `DropHighlightBorderBrush`, `DropHighlightBorderThickness`, `DropHighlightCornerRadius` | the highlight of an item, a subtree, or a control |
| `DropHintBackground`, `DropHintForeground`, `DropHintPadding`, `DropHintCornerRadius` | the text beside the pointer |
| `DragPreviewBackground`, `DragPreviewForeground`, `DragPreviewBorderBrush`, `DragPreviewBorderThickness`, `DragPreviewPadding`, `DragPreviewCornerRadius`, `DragPreviewOpacity` | the preview that follows the pointer |

Each key is defined in Light, Dark, and HighContrast, and the parity guard compares the key sets.

- **A key that is the same in every variant is defined once in the file of its control.** They are the
  thickness of the line, the border thickness of the highlight, the radius of the highlight, the hint, and the
  preview, the padding of the hint and the preview, and the opacity of the preview.
- **High contrast keeps the line and the highlight visible, and the preview apart.** The line and the outline
  of the highlight take the hot-track color. The fill of the highlight is a translucent hot-track color, so
  the rows under it stay readable. The hint takes the selection colors, and the preview takes the window
  colors with a frame. The frame needs a thickness of its own (`DragPreviewBorderThickness`), because the
  Light and Dark preview has no frame. WPF reads these values from `SystemColors` in `Classic.xaml`, and
  Avalonia fixes them in its `HighContrast` entry.

### 8.4 The preview

The system owns the pointer during a drag, so the preview is a window of the adapter that follows the position
of the pointer. `DragPreviewPresenter` owns it in each engine package:

- **WPF.** A transparent, click-through, non-activating, topmost window. The position is read from the system
  cursor on a 16 ms timer, so the preview leaves the window of the source and follows the pointer over other
  windows and applications.
- **Avalonia.** The same window, where the platform lets an application place one. Native Wayland places none,
  and it tells a client the pointer only over its own surfaces. So the preview is a layer in the overlay of
  the window, which follows the drag positions that window sees. The cursor position comes from the platform:
  the system cursor on Windows, Quartz on macOS, and `XQueryPointer` under X11.
- **The window is exactly the size of its content.** The window sizes to its content, and `ShownHeight` is the height of
  that content. Windows keeps a window at least as large as the minimum tracking size of the system (136 by 39 pixels at
  100 percent), however small the label is, and WPF floors a window that sizes to its content at the minimum that it reads
  while the handle is created, in a Per-Monitor-V2 thread as in a system-aware one. So the WPF window is resized once, right
  after its handle exists and its styles are final, and WPF then reads the real minimum. The Avalonia window on Windows
  becomes a pop-up window right after its first show, which has no minimum, and keeps that style when it moves to a monitor
  with another scale. Avalonia reports the larger of the content and the window as `ShownHeight`, so a hint never lies
  under the preview.
- **The preview is created once for each drag.** The pointer moving only moves it. A test counts template
  applications.
- **The owner of the presenter disposes it.** The presenter owns a timer, a subscription and a window while a
  preview is open, so it is `IDisposable`: `Dispose` closes an open preview, and `Show` after `Dispose` throws
  `ObjectDisposedException`. `Close` after `Dispose` does nothing, because a drag that is still running ends after its
  owner went.
- **The preview captures the source's keys at the drag start.** A separate window gets the keys of the theme
  dictionary and the overrides in `Application.Resources`. It does not get an override that an ancestor of the
  source sets. The presenter therefore reads each `DragPreview` key once, on the source element, when the drag
  starts. The read is `FrameworkElement.TryFindResource(key)` in WPF and
  `TryFindResource(key, ActualThemeVariant, out value)` in Avalonia. A drag lasts seconds, and a variant
  switch does not happen inside it. So the one-shot read needs no live subscription, and the presenter has no
  reference to the theming package.
- **The preview takes the font of the source.** A separate window inherits nothing from the source, so it
  would draw the label in the system font. The presenter sets the font family and the font size that the
  source has on the window, and the preview inherits them, so a style of `DragPreview` that sets a font still
  wins. On the overlay layer of native Wayland a frame around the preview carries the font and the preview
  inherits it the same way. No key carries the font, because the source already has the value that a host
  wants.
- **The presenter reports the height of the open preview.** `DragPreviewPresenter.ShownHeight` is a static
  member, because the control that a drag ends over is rarely the one that started it and the system runs one
  drag at a time. It is the height in device-independent pixels, and `0` while none is shown or it has no size
  yet. The tree list and the list indicator place their hint by it: 18 below the pointer plus that height, or
  above the pointer when the hint does not fit below.
- **The values are set on the preview control.** The presenter writes them to the `Resources` of the
  `DragPreview` control, which is the root of the window and, on native Wayland, the child of the frame in the
  overlay layer. The template still refers to the keys, so a host can retemplate, and no brush is assigned to
  an element. `Application.Resources` is not where they go, because `Application.Current` is `null` in an
  `ElementHost`. A theme variant scope above the source is lost in a separate window. So in Avalonia the
  presenter also sets the source's `ActualThemeVariant` as the requested variant of the preview window.
- **A key of the host's own is not copied.** A `PreviewTemplate` that reads a key outside the `DragPreview`
  set finds it in the window through `Application.Resources` and the theme dictionaries. A host without an
  `Application` puts such a key into the `Resources` of the root element of its template.
- **An element outside a tree has no resources to read.** The window then shows the theme's defaults.
