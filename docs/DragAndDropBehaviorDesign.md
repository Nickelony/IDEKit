# Drag and drop - behavior rationale

This page holds sections 6 to 8 of the [drag and drop design note](DragAndDropDesign.md): the attached
behavior of an items control, the built-in policies and the look.

## 6. The attached behavior

`DragAndDropBehavior` is a static class with the same properties in every engine, written once in the shared source.

| Property | Type | Meaning |
| --- | --- | --- |
| `IsDragSource` | `bool` | The element starts a drag from a press of the primary button past the threshold. |
| `IsDropTarget` | `bool` | The element takes drops. WPF sets `AllowDrop` with it, which the descendants inherit. |
| `Hub` | `DragHub?`, inherited | Where drags are held. An element with no hub in its ancestors uses one hub of its own, so a list reorders itself with no setup, and a host sets one hub on its window so that its controls exchange items. |
| `SourcePolicy` | `IDragSourcePolicy?` | What the element drags. An items control with none uses a `ListDragSourcePolicy` over its items. |
| `DropPolicy` | `IDropPolicy?` | What the element accepts. An items control with none uses a `ListDropPolicy` over its items when they are an `IList`. |
| `Options` | `DragOptions?` | The copy and link keys, the hover delay and the minimum distance. The default reads the system metrics. |
| `AutoScroll` | `bool`, default `true` | The nearest scroll viewer scrolls while the pointer is near its edge. |
| `Orientation` | `Orientation?` | Overrides the axis of an items control, which the handler reads from the panel of the control. |
| `PreviewTemplate` | `DataTemplate?` (`IDataTemplate?` in Avalonia) | The content template of the preview, which receives a `DragPreviewModel`. |
| `ShowsPreview` | `bool`, default `true` | Whether the source shows a preview at all. |
| `ReordersWithKeys` | `bool`, default `true` | Alt+Up and Alt+Down move the selected items by one place (section 6.7). |
| `ReportFault` | `Action<Exception>?` | Receives each failure the behavior contained: a policy that threw and a source under another hub. It runs on the UI thread and must not throw. |

The properties bind, so a view model supplies the policies, as gong's handlers do. The sample element below is the
whole setup of a reorderable list:

```xml
<ListBox ItemsSource="{Binding Triggers}" SelectionMode="Extended"
         dd:DragAndDropBehavior.IsDragSource="True" dd:DragAndDropBehavior.IsDropTarget="True" />
```

Controls that exchange items share one hub. A window sets it once, as `dd:DragAndDropBehavior.Hub="{x:Static
local:App.DragHub}"` on the root element. A tree list takes its hub in its constructor instead, and a list box
inherits the property or creates its own. A source under one hub and a target under another therefore see no
session, and the target would refuse everything with no visible cause. A descriptor from this process that the
target's hub does not hold names a session that is alive (a drag is in progress), so the target shows the reason
"The source belongs to another drag hub" in its `DropHint` and reports the mismatch to `ReportFault` once each time
the drag enters the target.
`DragPayload.IsFromOtherHub` tells the two cases apart.

### 6.1 Sources that are not items controls

An element that is no items control has no selection, so its source policy supplies the items.
`DragSourceRequest` holds the element and, as a default, its data context as the one item. A policy returns it, or
its own list. Such an element is a target the same way: its `DropRequest` carries the pointer position and no
target item.

### 6.2 The press

- **A press on a selected row of a multi-selection waits.** The handler marks the press handled in the preview
  (WPF) or tunnel (Avalonia) phase when the row is selected, several rows are selected and Shift is not held,
  because the engines change the selection on the press (section 2). Control waits too: it is the copy key, and an
  extended list toggles the pressed row off at the press, so a Control-drag of a selection would lose the row the
  pointer is on. The release that started no drag then applies the press as the engine would have: a plain press
  selects that row alone, and a Control press toggles it. The threshold starts the drag of all the selected items.
- **A press on an unselected row selects it as usual**, and the drag then carries the selection.
- **The items are in visual order.** A source never uses the order of the selection.
- **The nearest source takes the press.** A source inside another source handles the press and marks it handled.
- **The primary button only.** A drag with the right button is not offered, because that button opens a context menu.

### 6.3 The target of an items control

The handler finds the item under the pointer by walking up from the event source to the first element that the
control reports an index for (`ItemsControl.ContainerFromElement` and the container generator in WPF,
`IndexFromContainer` in Avalonia). Only realized containers can be hit, so a virtualized list is safe.

- **Orientation.** A `StackPanel`, `VirtualizingStackPanel` or `WrapPanel` reports its orientation, and the
  `Orientation` property overrides it. A horizontal list splits an item at half its width and honors the
  right-to-left flow of the control.
- **Zones.** `DropZoneCalculator` with the `Reorderable` policy splits a leaf at half its extent, and a node of a
  tree at a quarter and three quarters. The upper zone is `Before`, the lower is `After` and the middle of a
  node is `Inside`. An expanded node turns its lower zone into `FirstChild`. The `Sorted` policy is the tree list's
  and a handler does not use it.
- **Empty space.** A pointer over the control but over no container drops after the nearest item in the layout
  axis, or at the end of an empty list.
- **Index.** The request carries the list that receives the items and the index to insert at. The handler finds the
  index as `IndexOf(targetItem)` in the list that receives the items, moved by the placement, and never takes the
  index of the container, because in WPF the container index is the order of the view while the policy changes the
  `ItemsSource`. `DropIndexOperations` gives the index after the moved items are removed, and a drop that leaves the
  list as it is gets a rejection.
- **Sorted, filtered, and grouped views.** A filter changes which items are shown and not where they sit in the
  source, so a drop beside a shown item lands correctly. A view that sorts (`SortDescriptions`) or groups
  (`IsGrouping`) has a visual order that the source does not keep, so the handler rejects a reorder there with a
  reason, and a host with such a view drops into its source with a policy of its own.
- **The key of a position is an index.** The key of a position over a list is the zero-based index of the item in
  the control, boxed, and `DropRequest.TargetItem` and `InsertIndex` carry the item and the place in the list.
- **A tree.** The rows of a `TreeView` are the nodes it shows, in drawing order, and a node is the header of its
  container, because the container also holds its children. The zones are the ones of the tree list, from
  `DropZoneCalculator`: a leaf splits at half its height, and a node that holds items takes the middle half inside,
  the upper quarter before and the lower quarter after, or as its first child when it is expanded. A pointer left of the
  node under it lands beside the nearest ancestor that the node ends, at the level of the pointer.
- **The list of a drop.** A drop beside a node lands in the list that holds the node, which is the `ItemsSource` that
  the template of its parent gave the parent's container, or the list of the control for a top-level node. A drop
  inside lands at the end of the list of the node, and a drop as its first child lands at its start. A node that the
  template gave no list takes no drop inside, and a tree built of `TreeViewItem` objects uses their own `Items`.
- **A move leaves the list that held the node.** The session names the list of the pressed node as its origin, and
  the items of a selection that another parent holds stay out of the drag. A move between two lists of one runtime
  type removes the node from its old list after it arrived in the new one, and `ListDropPolicy<T>` serves lists of
  different types.
- **A node cannot go into its own subtree.** The coordinator refuses a drop on a dragged node and on any node under
  one, through the ancestry that the layout reports.
- **Hover expansion.** A decision with `ExpandsTarget` expands the hovered node after the delay of the options, from the
  frame timer that also scrolls. The list policies set it for every drop inside a node, so a collapsed node that holds
  children opens under a pointer that rests on it.

### 6.4 The insertion line, the highlight and the scroll

The handler shows the `DropLine` for `Before`, `After` and `FirstChild`, and the `DropHighlight` for `Inside`
(section 8.2). A frame timer runs while a drag is over the target. On each tick it advances the hover timer and
scrolls the scroll viewer along the layout axis by the step of `AutoScrollCalculator`, which grows with the depth of
the pointer into the edge band. `DropState` holds that one step, and `DropState.IsIndicatorBelow` says whether the
line sits at the lower edge of its item. The timer stops when the drag leaves the target.

### 6.5 Leave and enter

The events that reach a target come from its rows, so moving between two rows raises a leave and an enter in one
callback (section 2). A leave is tentative, because its position is stale and nothing else ends the hover when the
source is outside the hub:

1. A leave posts a check at Input priority and changes nothing else.
2. An enter or over of the same target before the check runs cancels it. A row-to-row move ends that way.
3. A check that runs with no such event ends the hover: it stops the timer, cancels a deferred answer, and removes
   the indicator.

The check runs inside the pumped loop while the button is held, and after `DoDragDrop` returns when Escape ends the
drag. A drop ends the hover too. The engines follow the rule: Avalonia on Windows uses the same OLE target and hands
over from one row to the next as a leave and an over in one callback, and its leave on Escape carries the origin of the window.
The tree list is one surface that raises one leave when the pointer leaves it, so its leave ends the hover at once.

### 6.6 After a drop

The handler selects the items of the result's keys, or the inserted items for `ListDropPolicy`, and focuses the
control. A move inside one list removes and inserts, so the handler selects the moved items again by identity
afterwards.

### 6.7 Reordering without a pointer

A reorder that only a pointer can do fails a keyboard user. The move has two routes that share one path:

- **The policy moves by an offset.** `ListDropPolicy.MoveAsync(list, items, offset)` builds the `DropRequest` of the
  neighbor that the offset names, with the placement `Before` or `After`, and runs the policy's own `Decide` and
  `DropAsync`. A host with its own key map binds its keys to the call.
- **The handler binds Alt+Up and Alt+Down by default.** While `ReordersWithKeys` is on, the keys move the selected
  items of a list by one place, and of a tree view among their siblings. The handler builds the same request, which `DropRequest.CreateMove` gives, for
  whatever policy the target has, so a host policy that refuses a drop across groups refuses the key as well, and
  one that writes through an undo stack records the key like a drag. A host that needs the keys turns the property
  off.

## 7. The built-in policies

`ListDropPolicy` and `ListDragSourcePolicy` work on an `IList` and name no engine type, so they are testable
without a window.

- **Reorder.** For an origin that is the target list, it removes the moved items and inserts them at the index that
  `DropIndexOperations` gives, in their visual order.
- **Move between lists.** It inserts the items into the target list and removes them from the origin. The effect
  is `Move` unless the copy key is held.
- **Copy between lists.** It inserts a clone for each item. `ListDropOptions.CloneItem` supplies the clone, and a
  list whose items are not cloneable offers no copy.
- **Moves by key.** `MoveAsync` is the reorder of section 6.7.
- **Which items.** `ListDropPolicy` reorders inside one list and exchanges items only with a list of the same
  runtime type, so the item type is the same without a look at `IList<T>`. A pair of lists of different types, such
  as a `List<Trigger>` and an `ObservableCollection<Trigger>`, takes `ListDropPolicy<T>`, which accepts every item
  that is a `T`. Neither policy uses reflection, so trim analysis has nothing to report.
- **The hooks that change a list.** `ListDropOptions` carries `Insert`, `Remove` and `Move`, each defaulting to the
  `IList` call, and `Move` to a removal and an insertion. A policy calls `Move` for the reorder of one item only, because
  the indexes of several moves shift each other. A host that wraps an `ObservableCollection<T>` sets `Move` to its `Move`, which raises one change,
  and a host with a model or an undo stack sets each hook to call its commands. A host that needs more writes an
  `IDropPolicy` over `DropRequest.InsertIndex` and `TargetItem`.
- **No external payload by default.** A list accepts nothing from outside this hub until a host supplies a policy
  that reads `DragPayload.Files` or `Text`.

The policies keep no state between two drags, so one instance serves several controls of the same item type.

## 8. The look

The look is the one the lookless note decides: templated controls whose keys belong to a public type.

### 8.1 Controls

| Control | Shows | States |
| --- | --- | --- |
| `DropLine` | The insertion line between two items. | |
| `DropHighlight` | The highlight of the item, subtree or control that a drop goes inside. | |
| `DropHint` | The text beside the pointer: the hint of the policy or the reason a drop is refused. | `DropEffect`: `None`, `Move`, `Copy`, `Link` |
| `DragPreview` | The preview that follows the pointer. Its content is a `DragPreviewModel`. | |

- **They are composite controls with a default theme per engine.** WPF derives from `Control` and Avalonia from
  `TemplatedControl`, with the part names, states, and the parity guard of the lookless note. `DragPreview` is a
  `ContentControl` in WPF. In Avalonia it is a `TemplatedControl` with a `Content` and a `ContentTemplate` of its own,
  because an Avalonia `ContentControl` has a template with no theme at all, so the check for a missing include would
  find one and the preview would draw the type name of its model.
- **No control has a part.** Each default template is a border, with the text block of the hint and the content
  presenter of the preview, and nothing in them is a behavior a host could lose, so no `PART_` name exists.
- **`DropHint.DropEffect` replaces gong's template for each effect.** The property is not named `Effect`, because
  `UIElement.Effect` is the bitmap effect of WPF. A host that wants a copy hint of its own sets a
  trigger or a pseudo-class on one control.
- **`DragPreviewModel` holds the items.** It carries the dragged items, their count, the label of the source
  policy and the effect, and the default template shows the label with the count. A host's `PreviewTemplate`
  draws the items as it likes and replaces gong's preview templates, its multi-item panel, and its count limit.

### 8.2 The indicator host

An items control shows the line, the highlight and the hint in the `AdornerLayer` of its window, in every engine.
The adorner holds the line, the highlight and the hint and arranges them from the item bounds in the target,
and it clips to the bounds of the target so that an item scrolled half out of view does not show a line outside
the control. It is created when a drag enters the target, removed on leave or drop, and invisible to hit tests.

- **A target without a layer shows no indicator.** A WPF control that has no `AdornerDecorator` above it gets no
  line and still takes the drop. A list in an `ElementHost` has a layer, so a WinForms host shows the line; drag events reach the list through the
  host.
- **The tree list uses the same controls on its own canvas.** It has no adorner, because its geometry is its canvas.
- **A control of an adorner is parented to the layer.** Avalonia gives it its template through the layer as its
  logical parent (section 2).

### 8.3 Keys

One key holder, `DragAndDropResourceKeys`, names every key, from one shared source, typed `ComponentResourceKey` in
WPF and `string` in Avalonia, and exposes the addresses of the theme files, as the lookless note decides.

| Key | Styles |
| --- | --- |
| `DropLineBackground`, `DropLineThickness` | the insertion line |
| `DropHighlightBackground`, `DropHighlightBorderBrush`, `DropHighlightBorderThickness`, `DropHighlightCornerRadius` | the highlight of an item, a subtree or a control |
| `DropHintBackground`, `DropHintForeground`, `DropHintPadding`, `DropHintCornerRadius` | the text beside the pointer |
| `DragPreviewBackground`, `DragPreviewForeground`, `DragPreviewBorderBrush`, `DragPreviewBorderThickness`, `DragPreviewPadding`, `DragPreviewCornerRadius`, `DragPreviewOpacity` | the preview that follows the pointer |

Each key is defined in Light, Dark and HighContrast, and the parity guard compares the key sets.

- **A key that is the same in every variant is defined once in the file of its control.** They are the thickness of
  the line, the border thickness, the radius, and the padding of the highlight, the hint and the preview, and the
  opacity of the preview.
- **High contrast keeps the line and the highlight visible and the preview apart.** The line and the outline of the
  highlight take the hot-track color, the fill of the highlight is a translucent hot-track color so the rows under it
  stay readable, the hint takes the selection colors, and the preview takes the window colors with a frame, which is
  the one key that needs a thickness of its own (`DragPreviewBorderThickness`), because the Light and Dark preview has
  no frame. WPF reads them from `SystemColors` in `Classic.xaml`, and Avalonia fixes them in its `HighContrast` entry.

### 8.4 The preview

The system owns the pointer during a drag, so the preview is a window of the adapter that follows the position of
the pointer. `DragPreviewPresenter` in the engine packages owns it:

- **WPF.** A transparent, click-through, non-activating, topmost window. The position is read from the system
  cursor on a 16 ms timer, so the preview leaves the window of the source and follows the pointer over other
  windows and applications.
- **Avalonia.** The same window where the platform lets an application place one. Native Wayland places none and
  tells a client the pointer only over its own surfaces, so the preview is a layer in the overlay of the window
  that follows the drag positions that window sees. The cursor position comes from the platform: the system
  cursor on Windows, Quartz on macOS, and `XQueryPointer` under X11.
- **The preview is created once for each drag**, and the pointer moving only moves it. A test counts template
  applications.
- **The preview captures the source's keys at the drag start.** A separate window gets the keys of the theme
  dictionary and the overrides of `Application.Resources`, and loses an override on an ancestor of the source
  only. The presenter therefore reads each `DragPreview` key once, on the source element, when the drag starts:
  `FrameworkElement.TryFindResource(key)` in WPF and `TryFindResource(key, ActualThemeVariant, out value)` in
  Avalonia. A drag lasts seconds and a variant switch does not happen inside it, so the one-shot read needs no live
  subscription and the package takes no reference to the theming leaf.
- **The values are set on the preview control.** The presenter writes them to the `Resources` of the `DragPreview`
  control, which is the root of the window and, on native Wayland, of the overlay layer. The template still refers
  to the keys, so a host can retemplate, and no brush is assigned to an element. `Application.Resources` is not
  where they go, because `Application.Current` is `null` in an `ElementHost`. A theme variant scope above the source
  is lost in a separate window, so in Avalonia the presenter also copies the `ActualThemeVariant` of the source to
  the root of the preview.
- **A key of the host's own is not copied.** A `PreviewTemplate` that reads a key outside the `DragPreview` set finds
  it in the window through `Application.Resources` and the theme dictionaries. A host without an `Application` puts
  such a key into the `Resources` of the root element of its template.
- **An element outside a tree has no resources to read**, and the window then shows the theme's defaults.
