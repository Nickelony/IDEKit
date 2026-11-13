# Drag and drop - design rationale

Drag and drop is a service of any element: a list reorders its items, two lists exchange them, a tree list
hands rows to a list, and another application drops files on any of them. This note decides how one
engine-free core and one attached behavior per engine give every control that service in WPF and in
Avalonia. It covers the comparison with gong-wpf-dragdrop, what the engines do, the packages and their types, the
flow of one drag, the built-in handler for items controls, the look, the cross-application payloads, the move of
the tree list, and the tests and samples.

## 1. Why

The tree list owns the only drag and drop of the repository, and it is welded to the tree list:

- **A plain list cannot take part.** A `ListBox` that reorders its items needs the press threshold, the deferred
  press of a multi-selection, the hit test of a row, the insertion line, the auto-scroll, the choice of an
  effect and a preview, once per engine. Only the tree list has them, behind a coordinator that needs a
  controller, a key for each item and a canvas that it draws on.
- **Two controls cannot exchange items.** The hub, the session and the payload carry `TreeList` in their names
  and live in the tree list package, so a `ListBox` cannot start a drag that a tree list accepts, or the other
  way round.
- **The look is a record.** `TreeListTheme` holds five brushes, a host builds its own with a `with` expression
  and assigns it to the view, and the drag preview is a window that copies those brushes. That is the shape
  that [the lookless note](LooklessControlsDesign.md) removes everywhere else.
- **The engines differ in every call.** WPF runs a modal loop and sets the effect on a routed event, and Avalonia
  awaits the drag and sets the effect on another one. A host that supports both writes the logic twice.

The first consumer is a host's reorderable list of triggers: an items control over an observable collection,
where the user drags one or several rows to a new place. With this design it is two attached properties.

## 2. What the engines do

These facts hold for the engine versions the repository pins. Each rule below rests on one of them. The WPF
facts were measured in a process that drove its own window on a real desktop, and the Avalonia facts on the
headless platform of the pinned version, whose `DragDrop` extension raises the events of the real drag device.

| Engine | Fact | The rule that rests on it |
| --- | --- | --- |
| WPF | `DragDrop.DoDragDrop` runs a modal loop on the UI thread. With a pressed button the loop pumps the dispatcher: a 50 ms `DispatcherTimer` ticked 26 times in 1.5 s, a task continuation and a background-priority post ran inside the loop, and `DragOver` and `QueryContinueDrag` repeated at about the same rate with the pointer still. | Auto-scroll, hover expansion and the answer of a deferred decision run while the pointer rests, and the answer reaches the system on the next repeated `DragOver` (section 5). |
| WPF | `DoDragDrop` called with no button pressed blocks the thread and pumps nothing: no timer ticked in 8 s. | A drag starts only from a press of the primary button, after the threshold (section 6). |
| WPF | The `Drop` event must set the effect before it returns. Work posted from it at background priority ran after `DoDragDrop` had returned. | A policy's work starts after the drop callback returned, and the effect is decided before the drop (section 5). |
| WPF | `AllowDrop` belongs to the element and is not inherited. With it set on a list only, the drag events reach the list from its rows. Moving from one row to the next raises `DragLeave` and then `DragEnter` on the list, with the row as the original source. | A target treats a leave as final only when the pointer is outside its bounds (section 6.5). |
| WPF | A mouse press on a selected row of a `ListBox` in extended mode selects that row alone at once. A handler of `PreviewMouseLeftButtonDown` that marks the press handled keeps the selection of five rows, and the selection stays five after the release. | The press of a selected row is deferred, and the release selects the row alone (section 6.2). |
| WPF | An `Adorner` in the `AdornerLayer` of the window hosts a templated control, and the control follows a resource swap (the lookless note, section 2). `AdornerLayer.GetAdornerLayer` returns `null` for an element outside an `AdornerDecorator`. | The insertion line is a templated control in an adorner, and a target without a layer shows none (section 8.2). |
| WPF | A `DataObject` is name-keyed and holds objects, and only strings, file lists and serializable values cross a process. | The drag carries a descriptor string, the file list and the text (section 9). |
| Avalonia | `DragDrop.AllowDrop` inherits down the tree: set on a parent it reads `True` on a list and on its rows, and `False` again when the parent resets it. | A target sets it once, and the events still arrive from the rows (section 6.5). |
| Avalonia | `HeadlessWindowExtensions.DragDrop` raises `DragEnter`, `DragOver` and `Drop` through the real drag device. `DragEventArgs.DragEffects` holds the allowed effects on entry, and a handler replaces it with the effect. | An Avalonia test drives the real events with no seam (section 12). |
| Avalonia | Moving from one row to the next raises `DragLeave` and then `DragEnter` on the list, and the leave carries the new position. Moving outside the list raises a leave, and moving back in an enter. | The same leave rule as WPF holds in both engines (section 6.5). |
| Avalonia | A press on a selected row of a `ListBox` with five rows selected leaves one selected at once. A tunnel handler that marks the press handled keeps five. | The same deferred press as WPF (section 6.2). |
| Avalonia | `DragDrop.DoDragDropAsync(pressedEventArgs, data, effects)` releases the pointer capture of the press. In the in-process source the task stays incomplete until pointer events arrive, and then raises enter, over, leave and drop on the targets and completes with the effect. On Windows the source is the modal OLE loop of WPF. | The adapter keeps the press event for the threshold, and the drag is awaited (section 5). |
| Avalonia | A `TemplatedControl` added to the `AdornerLayer` of the window with `SetAdornedElement` gets the layer as its logical parent and its template, is arranged at the bounds of the adorned element, and keeps its template across a theme variant switch. | The insertion line is a templated control in the adorner layer (section 8.2). |
| Avalonia | The drag has no image and no custom cursor. A `DragDropEffects` value is `Copy = 1`, `Move = 2`, `Link = 4`. Data formats are typed (`DataFormat`), an application format reaches other processes, and files are `IStorageItem` values that the `StorageProvider` of the window creates asynchronously. | The preview is a window or a layer of the adapter, and starting a drag awaits (sections 8.4 and 9). |
| Avalonia | Over a still pointer, `DragOver` repeats on Windows only; the other platforms raise it on motion (read from the sources of the pinned version, not measured). | The answer of a deferred decision may wait for the next motion off Windows (section 5). |
| Both | The system, and not the application, applies its modifier rules to an effect set that holds several flags. | The adapters hand back exactly one flag (section 5). |

## 3. Packages

Drag and drop sits in the `Toolkit` family, because an application with no code editor needs it. It is a group
of packages in `src/Toolkit/DragDrop/`, by the pattern of the quick pick and the tree list.

| Package | Holds | References |
| --- | --- | --- |
| `Nickelony.Toolkit.DragDrop` | The engine-free core: the types of the drag and of the drop, the hub, the coordinators and the policies. It references no UI framework and no other package. | Nothing |
| `Nickelony.Toolkit.DragDrop.Wpf` | The attached behavior, the built-in handler for items controls, the lookless controls and their themes, the preview and the calls of the system drag. | The core, `Nickelony.Toolkit.Theming.Wpf` |
| `Nickelony.Toolkit.DragDrop.Avalonia` | The same, from the same shared source. | The core, `Nickelony.Toolkit.Theming.Avalonia` |

- **The engine packages compile one shared source.** `shared/DragDrop/` holds each file under an
  `#if AVALONIADRAGDROP` header, which `Directory.Build.targets` derives from the `<AdapterEngine>` of the
  project. The theme files, the interop for the cursor position and the registration of the properties stay per
  engine.
- **The tree list references the core and the engine packages.** `Nickelony.Toolkit.TreeList` takes the core for
  its payload, effects and policies, and `Nickelony.Toolkit.TreeList.{Engine}` takes the engine package for the
  elements of the indicator, the preview and the calls of the system drag (section 10). The core takes nothing
  from the tree list, so a list box uses it with no tree list package.
- **The namespace is `Nickelony.Toolkit.DragDrop`, and engine code under `Nickelony.Toolkit` aliases the engine
  class.** A file in `Nickelony.Toolkit.DragDrop.Wpf` or `Nickelony.Toolkit.TreeList.Wpf` that writes
  `DragDrop.DoDragDrop` binds `DragDrop` to the namespace of the toolkit and fails with CS0234, because the
  namespaces enclosing a file are searched before its `using` directives. A file that writes
  `using EngineDragDrop = System.Windows.DragDrop;` compiles. Only the calls of the system drag name the engine
  class, so the alias appears in one file for each engine. A host outside `Nickelony.Toolkit` is not affected.

## 4. The core

The core has no static state and names no engine type. Every type below is in `Nickelony.Toolkit.DragDrop`; a
type marked with its former tree-list name moves with its meaning intact.

### 4.1 The values of one drag

| Type | Role |
| --- | --- |
| `TransferEffects` | The flags `None`, `Move`, `Copy` and `Link`. A decision holds one flag and an allowed set holds any. |
| `InputModifiers` | The modifier keys held during a press or a drag. The tree list controller uses it for selection too, so it has one home, which the tree list references. |
| `DragSession` | One drag: the id, the id of the source, the kind of the items, their type, the items in visual order, the keys, the allowed effects, the label, the file paths and the origin. `Completion` ends when the target's work ended. |
| `DragPayload` | What a drag carries to a target: the session of this hub or the descriptor of a foreign one, the file paths and the text. Files and text are read when asked for (section 9). |
| `DragRequest` | What an adapter needs to start the system drag: the session, the descriptor text, the file paths, the allowed effects and the label. |
| `DragStart` | What a source policy sees when a drag may begin: the source element as an object and the items the handler found. |
| `DragOptions` | The keys that mean copy and link, the pause before a hovered node expands, and the minimum distance of a press. |
| `DropRequest` | The input of one decision: the payload, the position, the modifiers, the allowed effects, the pointer position, the target item, the list that receives the items, the insertion index and whether the target is the source. |
| `DropPosition` | Where a drop lands relative to its target: the placement, the level, whether the zone moved to the parent and the segment of a compact row. |
| `DropDecision` | `Accept(effect)`, `Reject(reason)` or `Defer(resolve)`, with a hint and `ExpandsTarget`. |
| `TransferResult` | The outcome of the work behind a drop, with the keys that arrived, a message and whether only the system reported the effect. |
| `DropResult` | The effect for the system now and the task of the work behind it. |
| `DropState` | What the pointer is doing over a target, as an adapter draws it: over, accepted, effect, the kind of indicator, its index, level and count, the hint and the auto-scroll step. |
| `DropHit` | Where the pointer is over a list, as an adapter measured it: the item index, the fraction along the layout axis, the offset, the segment and the level of the pointer. |
| `DropPlacementKind`, `DropIndicatorKind`, `DropZonePolicy`, `TransferOutcome` | The enums of the placement (`Inside`, `Before`, `After`, `FirstChild`), the indicator (`None`, `Line`, `Item`, `Subtree`, `Target`), the zones of a row (`Reorderable`, `Sorted`) and the end of a transfer. |

The only rename that changes a meaning is the indicator: `Row` becomes `Item` and `Root` becomes `Target`,
because a list box has items and no rows and its whole-control highlight names no root.

### 4.2 The contracts and the services

| Type | Role |
| --- | --- |
| `IDragSourcePolicy` | What a source lets the user drag out: the kind of its items, the items, the allowed effects, the label, the paths of files, and `HandleDragCompleted`. Its items are objects. |
| `IDropPolicy` | What a target accepts: `Decide(DropRequest)` runs on every pointer move and changes nothing, and `DropAsync` carries out an accepted drop. |
| `DragHub` | The instance that holds the drag in progress for the targets that share it. Two hubs stay apart. |
| `DragSourceCoordinator` | Turns the items a handler found into a session and a request, and reports the end of the system drag to the policy. |
| `DropTargetCoordinator` | Turns a position and a payload into an effect and a state, and the drop into a result: it chooses the effect, asks the policy once for each position, holds a deferred answer, times the hover and starts the work after the callback. |
| `ListDragSourcePolicy`, `ListDropPolicy` | The built-in policies over an `IList`: reorder inside one list, and move or copy between lists. |
| `TransferEffectOperations`, `AutoScrollOperations`, `DropIndexOperations`, `DropZoneCalculator` | The static functions of the effect choice, the scroll step, the index arithmetic of a reorder and the zones of a row. |

- **A policy takes objects.** The attached property of a control cannot be generic, and one policy class then serves
  a list box and a tree list. A policy reads the items with `DragPayload.TryGetItems<T>` and the target with
  `DropRequest.TryGetTargetItem<T>`. A typed interface for each tree list would only repeat what the casts say.
- **Two coordinators, not one.** A source and a target are separate roles on one element: a list that only
  accepts drops has no source policy, and the file explorer of the samples only drags. Each coordinator owns the
  state of its role and nothing of the other.
- **`DropDecisionGate` and `DropHoverTimer` are internal.** The gate asks a policy once for each position, shows
  the hint while a deferred answer runs and supersedes the answer when the position changes. The timer reports
  that the pointer rested on one target for the delay. Both are the parts of the tree list coordinator that the
  target coordinator needs, moved out of it.
- **The origin lets a target move items out of their list.** The handler of an items control passes the
  `ItemsSource` of the source as `DragSession.Origin`. `ListDropPolicy` reorders when the origin is its own list,
  and otherwise inserts into its list and removes from the origin, so one policy completes a move in this process.
  A move reported by another application removes nothing (section 5.3).
- **`SourceKind` scopes who may exchange.** A target reads `DragSession.SourceKind`, as the tree list does, and a
  separate hub keeps two groups of controls apart. No context string is needed.

### 4.3 Names

`CONVENTIONS.md` decides each name, and the same change adds the rows it names.

- **`...Request`** is the complete input of one call: `DropRequest`, `DragRequest` and `DragStart` follow it.
  `...Offer` is not used for a drop, because it is the pairing of a server payload with a connection generation.
- **`...Policy`** is the choice of a rule that is implemented in code: `IDragSourcePolicy`, `IDropPolicy`,
  `ListDropPolicy`. `...Handler` is retired, so the built-in handler of an items control is a policy for the
  decisions and an internal attacher for the events.
- **`...Coordinator`** sequences collaborators it does not own through a flow. Each coordinator takes a row in
  `TypeNameGuardTests` with its job.
- **`...State`, `...Result`, `...Decision`, `...Options`** keep their table meaning. `DropState` replaces
  `TreeListDragState`.
- **`...Behavior`** is a new row of the vocabulary: a static holder of attached properties that gives any element a
  behavior without a subclass. `DragDropBehavior` is its first use.
- **`Drag` and `Drop` as the last word** of `SystemDrag`, `DropLine`, `DropHighlight` and `DropHint` are concept
  nouns, each listed in `VocabularyGuardTests` with its reason; `DragPreview` and `DragPreviewModel` end in
  `Preview` and `Model`, which the table lacks, so they take rows too.
- **`ListDropPolicy`** is named for the collection it works on, as the Microsoft `ListCollectionView` is.

## 5. The flow of one drag

One element is a source when `IsDragSource` is set and a target when `IsDropTarget` is set. The engine package owns
the pointer, the threshold, the hit test and the system calls, and the core owns the meaning.

### 5.1 Starting

1. The press of the primary button on a source records the press, and a press that lands on a control that
   handles pointers itself (a scroll bar, a text box, a slider, a combo box, a button, a menu) starts nothing.
2. A pointer moved past the threshold asks the `DragSourceCoordinator` for a request. The coordinator asks the
   source policy for the items, builds the session, offers it to the hub and returns the `DragRequest`, or
   `null` when the hub already holds a drag or no item can be dragged.
3. The engine writes the descriptor text, the file paths and the text into the system data and starts the
   system drag: WPF calls `DoDragDrop` and waits for the modal loop, and Avalonia awaits `DoDragDropAsync` with the
   kept press event. The preview opens before the call (section 8.4).
4. The result of the system drag goes to `HandleDragFinished(effect)`, which releases the hub for the next drag.
   The work behind the drop may still run.

### 5.2 Over a target

1. The engine reads the drag events of the target: the position, the modifiers and the allowed effects, and a
   payload that the hub resolves from the descriptor.
2. The built-in handler turns the position into a `DropHit` and a `DropPosition`, and the tree list does the
   same with its own geometry. The `DropTargetCoordinator` receives the payload, the position, the modifiers and
   the effects the system allows.
3. The coordinator refuses a drop on a dragged item or below it and an effect the source does not allow. For the
   rest it asks the policy for a decision, once for each position and modifier set, and chooses the one effect
   from the decision, the allowed effects and the keys with `TransferEffectOperations.Choose`.
4. The coordinator publishes a `DropState`: the engine draws the indicator from it, and scrolls and expands
   from its step and hover.

The adapter returns exactly one effect flag to the system, because the system applies its modifier rules to a set.

### 5.3 The drop and the work behind it

- **The effect is decided before the drop.** The `Drop` callback of both engines returns the effect to the system
  at once. The coordinator returns the effect of the last decision, and starts the policy's `DropAsync` after the
  callback returned, so a policy that raises a dialog does not do it inside the system's loop.
- **A result ends the session.** `DragSession.Completion` completes with the `TransferResult`, possibly seconds
  after the system drag ended, and the source policy hears it first through `HandleDragCompleted`.
- **A target in another application reports only an effect.** `TransferResult.Reported` carries the effect that
  the system returned, and a source deletes nothing because the system reported a move.
- **A canceled or failed drop leaves the selection alone.** Only a result with keys selects.

### 5.4 Deferred answers

A policy that needs time, such as one that reads a file before it accepts, returns `DropDecision.Defer` with the
work that produces the answer. The gate calls it once for the position, refuses the drop and shows the hint
while it runs, and cancels its token when the pointer leaves the position. Because the WPF loop pumps the
dispatcher with the pointer still (section 2), the answer is ready between two repeated `DragOver` events and
reaches the system at the next one. Where Avalonia raises no `DragOver` over a still pointer, the indicator shows
the answer at once and the system learns the effect at the next motion.

### 5.5 Threads

Every member of the coordinators belongs to the UI thread. `DragHub` is safe from any thread, because a session
ends on the thread that completed its work, and its change event says so. A policy's `DropAsync` starts on the UI
thread and may continue elsewhere; `ListDropPolicy` changes its collections on the UI thread only.

## 6. The attached behavior

`DragDropBehavior` is a static class with the same properties in both engines, written once in the shared source.

| Property | Type | Meaning |
| --- | --- | --- |
| `IsDragSource` | `bool` | The element starts a drag from a press of the primary button past the threshold. |
| `IsDropTarget` | `bool` | The element takes drops. WPF sets `AllowDrop` with it. |
| `Hub` | `DragHub?`, inherited | Where drags are held. An element with no hub in its ancestors uses one hub of its own, so a list reorders itself with no setup, and a host sets one hub on its window so that its controls exchange items. |
| `SourcePolicy` | `IDragSourcePolicy?` | What the element drags. An items control with none uses a `ListDragSourcePolicy` over its items. |
| `DropPolicy` | `IDropPolicy?` | What the element accepts. An items control with none uses a `ListDropPolicy` over its items when they are an `IList`. |
| `Options` | `DragOptions?` | The copy and link keys, the hover delay and the minimum distance. The default reads the system metrics. |
| `AutoScroll` | `bool`, default `true` | The nearest scroll viewer scrolls while the pointer is near its edge. |
| `Orientation` | `Orientation?` | Overrides the axis of an items control, which the handler reads from the panel of the control. |
| `PreviewTemplate` | `DataTemplate?` | The content template of the preview, which receives a `DragPreviewModel`. |
| `ShowsPreview` | `bool`, default `true` | Whether the source shows a preview at all. |

The properties bind, so a view model supplies the policies, as gong's handlers do. The sample element below is the
whole setup of a reorderable list:

```xml
<ListBox ItemsSource="{Binding Triggers}" SelectionMode="Extended"
         dd:DragDropBehavior.IsDragSource="True" dd:DragDropBehavior.IsDropTarget="True" />
```

### 6.1 Sources that are not items controls

An element that is no items control has no selection, so its source policy supplies the items. `DragStart` holds the
element and, as a default, its data context as the one item. A policy returns it, or its own list. Such an element
is a target the same way: its `DropRequest` carries the pointer position and no target item.

### 6.2 The press

- **A press on a selected row of a multi-selection waits.** The handler marks the press handled in the preview
  (WPF) or tunnel (Avalonia) phase when the row is selected, several rows are selected, and neither Shift nor
  Control is held, because both engines collapse the selection on the press (section 2). The release without a
  drag selects that row alone, and the threshold starts the drag of all of them.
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
- **Index.** The request carries the list that receives the items and the index to insert at. `DropIndexOperations`
  gives the index after the moved items are removed, and a drop that leaves the list as it is gets a rejection.
- **A tree.** A `TreeView` item reports its depth, whether it can hold items (`HasItems` or a bound
  `ItemsSource`) and whether it is expanded. A drop `Inside` targets the `ItemsSource` of that item, and the policy
  rejects an item with none. A drop on an item's own descendant is refused by the coordinator.
- **Hover expansion.** A decision with `ExpandsTarget` expands the hovered node after the delay of the options,
  from the frame timer that also scrolls.

### 6.4 The insertion line, the highlight and the scroll

The handler shows the `DropLine` for `Before`, `After` and `FirstChild` and the `DropHighlight` for `Inside`
(section 8.2). A frame timer runs while a drag is over the target. On each tick it advances the hover timer and
scrolls the scroll viewer on each axis by the step of `AutoScrollOperations`, which grows with the depth of the
pointer into the edge band. The timer stops when the drag leaves the target.

### 6.5 Leave and enter

The events that reach a target come from its rows, so moving between two rows raises a leave and an enter
(section 2). The handler ignores a leave while the pointer is inside its bounds, and ends the hover only for a
leave outside them or for the end of the drag. It also ends the hover when a drop completes.

### 6.6 After a drop

The handler selects the items of the result's keys, or the inserted items for `ListDropPolicy`, and focuses the
control. A move inside one list removes and inserts, so the handler selects the moved items again by identity
afterwards.

## 7. The built-in policies

`ListDropPolicy` and `ListDragSourcePolicy` work on an `IList` and name no engine type, so they are testable
without a window.

- **Reorder.** For an origin that is the target list, it removes the moved items and inserts them at the index that
  `DropIndexOperations` gives, in their visual order.
- **Move between lists.** It inserts the items into the target list and removes them from the origin. The effect
  is `Move` unless the copy key is held.
- **Copy between lists.** It inserts a clone for each item. `ListDropOptions.Clone` supplies the clone, and a
  list whose items are not cloneable offers no copy.
- **Which items.** A list accepts the items of a foreign list when their type fits the item type of the target
  list, which it reads once for each list type from `IList<T>`. This is the one reflection call of the package.
  `ListDropOptions.AcceptedItemType` replaces it for a list that is not generic.
- **No `Move` call by reflection.** A list moves an item by removing and inserting it. `ListDropOptions.MoveItem`
  lets a host call `ObservableCollection<T>.Move` instead, which raises one change.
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
| `DropHint` | The text beside the pointer: the hint of the policy or the reason a drop is refused. | `Effect`: `None`, `Move`, `Copy`, `Link` |
| `DragPreview` | The preview that follows the pointer. Its content is a `DragPreviewModel`. | |

- **They are composite controls with a default theme per engine.** WPF derives from `Control` and Avalonia from
  `TemplatedControl`, with the part names, states and the parity guard of the lookless note.
- **`DropHint.Effect` replaces gong's template for each effect.** A host that wants a copy hint of its own sets a
  trigger or a pseudo-class on one control.
- **`DragPreviewModel` holds the items.** It carries the dragged items, their count, the label of the source
  policy and the effect, and the default template shows the label with the count. A host's `PreviewTemplate`
  draws the items as it likes and replaces gong's preview templates, its multi-item panel and its count limit.

### 8.2 The indicator host

An items control shows the line, the highlight and the hint in the `AdornerLayer` of its window, in both engines.
The adorner holds the line, the highlight and the hint and arranges them from the item bounds in the target,
and it clips to the bounds of the target so that an item scrolled half out of view does not show a line outside
the control. It is created when a drag enters the target, removed on leave or drop, and invisible to hit tests.

- **A target without a layer shows no indicator.** A WPF control that has no `AdornerDecorator` above it gets no
  line and still takes the drop.
- **The tree list uses the same controls on its own canvas.** It has no adorner, because its geometry is its canvas.
- **A control of an adorner is parented to the layer.** Avalonia gives it its template through the layer as its
  logical parent (section 2).

### 8.3 Keys

One key holder, `DragDropResourceKeys`, names every key, from one shared source, typed `ComponentResourceKey` in
WPF and `string` in Avalonia, and exposes the addresses of the theme files, as the lookless note decides.

| Key | Replaces |
| --- | --- |
| `DropLineBackground`, `DropLineThickness` | `TreeListTheme.DropLine` |
| `DropHighlightBackground`, `DropHighlightBorderBrush`, `DropHighlightBorderThickness`, `DropHighlightCornerRadius` | `TreeListTheme.DropHighlightBackground`, `TreeListTheme.DropHighlightBorder` |
| `DropHintBackground`, `DropHintForeground`, `DropHintPadding`, `DropHintCornerRadius` | `TreeListTheme.PreviewBackground` and `PreviewForeground` for the text beside the pointer |
| `DragPreviewBackground`, `DragPreviewForeground`, `DragPreviewBorderBrush`, `DragPreviewPadding`, `DragPreviewCornerRadius`, `DragPreviewOpacity` | `TreeListTheme.PreviewBackground` and `PreviewForeground` for the preview |

Each key is defined in Light, Dark and HighContrast, and the parity guard compares the key sets. The Light and
Dark values are the ones of `TreeListTheme.Light` and `Dark`, so a tree list looks as it did.

### 8.4 The preview

The system owns the pointer during a drag, so the preview is a window of the adapter that follows the position of
the pointer. `DragPreviewPresenter` in the engine packages owns it:

- **WPF.** A transparent, click-through, non-activating, topmost window. The position is read from the system
  cursor on a 16 ms timer, so the preview leaves the window of the source and follows the pointer over other
  windows and applications.
- **Avalonia.** The same window where the platform lets an application place one. Native Wayland places none and
  tells a client the pointer only over its own surfaces, so the preview is a layer in the overlay of the window
  that follows the drag positions that window sees. The cursor position comes from the platform: the system
  cursor on Windows, Quartz on macOS and `XQueryPointer` under X11.
- **The preview is created once for each drag**, and the pointer moving only moves it. A test counts template
  applications.
- **The preview captures the source's keys at the drag start.** A separate window gets the keys of the theme
  dictionary and the overrides of `Application.Resources`, and loses an override on an ancestor of the source
  only. The presenter therefore reads the current value of every `DragPreview` key through the theming leaf
  (`Nickelony.Toolkit.Theming.{Engine}`), bound to the source element, and sets it in the `Resources` of the
  preview window. The template still refers to the keys, so a host can retemplate, and no brush is assigned to
  an element. A content template that reads a key set on an ancestor of the source only does not see it in the
  window; such a key belongs in `Application.Resources`.
- **Where the leaf cannot be used.** An element outside a tree has no resources to read, and the window then shows
  the theme's defaults.

## 9. Payloads from other applications

A drag out of this application and a drag into it are two directions of one wire form.

- **Out.** The system data holds the descriptor text under the format `nickelony-drag` (an application format in
  Avalonia, a custom format name in WPF), the file paths the source policy supplies as files (`FileDrop` in WPF,
  `IStorageItem` values in Avalonia, which the adapter obtains from the storage provider, so starting a drag
  awaits), and the label or the paths as text.
- **In from this process.** The hub resolves the descriptor to the typed session, so items keep their type and no
  serialization is needed.
- **In from elsewhere.** A descriptor of another process or of an ended session leaves only the files and the
  text. The payload still names the kind of the foreign items and tells whether another process sent them.
- **Files and text are read when asked for.** The payload holds readers, and `HasFiles` and `HasText` are cheap
  presence tests. `Decide` runs on every pointer move, and a remote source (X11, a browser) makes the read of a
  file list slow, so a policy that needs the paths reads them at the drop, or defers.
- **A file drop on a list is a host policy.** A list rejects files by default, and a policy that adds an item per
  dropped path is a few lines over `DragPayload.Files`.

## 10. The tree list

The tree list keeps its control, its controller, its row model and its drop zones, and builds its drag and drop on
the core and the engine packages. The table maps each member of its drag and drop to its home.

| Member of the tree list packages | Home |
| --- | --- |
| `TreeListDragHub`, `TreeListDragSession`, `TreeListDragPayload`, `TreeListDragRequest` | `DragHub`, `DragSession`, `DragPayload`, `DragRequest` of the core |
| `TreeListDragDescriptor`, the format name `nickelony-treelist` | an internal `DragDescriptor`, the format name `nickelony-drag` |
| `TransferEffects`, `TransferEffectOperations`, `TransferResult`, `TransferOutcome`, `InputModifiers`, `DropDecision` | the same types in the core |
| `DropPlacementKind`, `DropIndicatorKind`, `DropZonePolicy`, `DropPosition`, `DropIndexOperations` | the same types in the core, with the indicator rename of section 4.1 |
| `AutoScrollOperations`, `DropZoneCalculator`, `DropRowDescriptor` | public in the core, because the engine packages call them |
| `TreeListHit`, `TreeListDragState`, `TreeListDropResult` | `DropHit`, `DropState`, `DropResult` |
| `ITreeListDragSourcePolicy<TItem, TKey>`, `ITreeListDropPolicy<TItem, TKey>`, `DropOffer<TItem, TKey>` | deleted for `IDragSourcePolicy`, `IDropPolicy` and `DropRequest` |
| `TreeListDragCoordinatorOptions` | keeps `ZonePolicy` and holds a `DragOptions` for the copy and link keys and the hover delay |
| `TreeListDragCoordinator<TItem, TKey>`, `ITreeListDragCoordinator` | stay in `Nickelony.Toolkit.TreeList`, built from a `DragSourceCoordinator` and a `DropTargetCoordinator`, and keep the controller, the press and the zones |
| `TreeListTheme`, `TreeListView.ViewTheme` | deleted; the keys of section 8.3 |
| The drop overlay, the drag preview, the preview window, the cursor and the pointer-position interop of the tree list packages | move into the engine packages; the view uses `DropLine`, `DropHighlight`, `DropHint` and `DragPreviewPresenter` |
| `TreeListSeam.StartDragAsync` and the drop reading | public `SystemDrag` and `DropInput` of the engine packages |

- **A member moves or goes in one change**, with no forwarding alias, and the baselines of the tree list packages
  and the core list the removals and the additions.
- **`FileTreePolicy` becomes an `IDropPolicy` and an `IDragSourcePolicy`.** It casts `DropRequest.TargetItem` and
  keeps its rules. A host policy for a tree list now works on a list box too.
- **A drag between a tree list and a list box works.** Both are under one hub, so a row dragged from the tree list
  is a session that a `ListDropPolicy` reads with `TryGetItems<T>`, and a list item dropped on a tree list is the
  session of a `ListDragSourcePolicy`. The tree list's `SourceKind` and the list's decide who accepts.
- **The tree list keeps its zones.** It computes `DropHit` from its rows, so a drop between rows and the level of a
  nested drop behave as the tree list guide describes, and `DropZoneCalculator` is the one function that both the
  tree list and the items handler call.
- **`TreeListResourceKeys` gains no drag key.** The drag keys belong to `DragDropResourceKeys`.

## 11. Gong compared

[gong-wpf-dragdrop](https://github.com/punker76/gong-wpf-dragdrop) is the reference for what a drag and drop
library for items controls is asked to do. This design takes its capabilities and not its shape: gong keeps its
state in statics, reflects into private members of WPF, mutates the host's collection in place with no failure
path, and has no Avalonia, async or cross-process story.

| Gong feature | Here | Why |
| --- | --- | --- |
| `IsDragSource`, `IsDropTarget` | Taken, same names. | They read as the feature. |
| `DragHandler`, `DropHandler` (`IDragSource`, `IDropTarget`) | Changed to `SourcePolicy` and `DropPolicy`. | `...Handler` is retired, and a policy is engine-free. |
| `DefaultDragHandler`, `DefaultDropHandler` | Changed to `ListDragSourcePolicy` and `ListDropPolicy`. | The same job without reflection, and testable without a window. |
| `DropInfo` | Dropped; a `DropRequest` and a `DropDecision` replace it (table below). | A policy needs the payload, the place and the effect; the rest was visual-tree access. |
| `DragInfo`, `DragInfoBuilder`, `DropInfoBuilder` | Dropped. | `DragStart` and `DropRequest` are built by the engine; a host that wants other items overrides `GetItems`. |
| Multi-select drag with the deferred press | Taken. | Both engines collapse the selection on the press (section 2). |
| The ignore list of controls and the nested sources | Taken as a rule, not a property. | A press on a scroll bar, text box, button and the like starts nothing; the nearest source takes the press. |
| Threshold properties per control | Taken as `DragOptions`. | The default is the system metric. |
| Right-button drag | Dropped. | That button opens the context menu. |
| Touch drag | Dropped. | The drag of the system differs per platform; the press and threshold gesture lives in the core coordinator and touch can feed it later. |
| Before and After by half of the item, the middle band of a tree item, first child of an expanded node | Taken in `DropZoneCalculator`. | The tree list already uses these zones. |
| Right-to-left and horizontal lists | Taken. | The layout axis and the flow direction decide the split. |
| Descendant and self drop guards | Taken in the coordinator. | A drop on a dragged item or below it is refused before a policy is asked. |
| Index fix-up when the source precedes the target | Taken as `DropIndexOperations`. | One tested function for every host. |
| Grouped lists (`TargetGroup`) and filtered views (`UnfilteredInsertIndex`) | Dropped. | They read `CollectionView` internals; a host with a view drops into the source collection with a policy. |
| `NewItemPlaceholder` shift | Dropped. | It serves an editable `DataGrid` only. |
| TreeView, ListBox, ListView, any `ItemsControl` | Taken. | Section 6.3. |
| DataGrid | Not in the built-in handler. | Cell, header and placeholder rules differ; a grid is a plain element with a policy. |
| Auto-scroll by `DropScrollingMode` and `DropTargetScrollViewer` | Changed to `AutoScroll` and the step of `AutoScrollOperations` on a frame timer. | A step that grows with the depth into the edge band scrolls with a still pointer too, and the scroll viewer is found from the tree. |
| Auto-expand on hover | Added. | Gong has none; the tree list has it. |
| The drop adorners and their templates (`DropAdornerTemplate` and the multi-item variants, the items panel) | Changed to `DropLine` and `DropHighlight` as templated controls. | One template for each look, and a theme or a style changes it. |
| `DropTargetAdornerBrush`, `DropTargetHighlightBrush`, `DropTargetAdornerPen`, `ShowAlwaysDropTargetAdorner` | Changed to the keys of section 8.3. | A brush is a key; "always show" is dropped with its debugging use. |
| Drop hint (`UseDropTargetHint`, `DropHintDataTemplate`, hint states) | Changed to `DropHint`. | The reason of a refusal and the hint of a policy are its text. |
| Drag adorner (`DragAdornerTemplate`, the multi-item template and selectors, the items panel, `DragPreviewMaxItemsCount`, `DragPreviewItemsSorter`, opacity, translation, anchor, `UseVisualSourceItemSize`) | Changed to `DragPreview`, `DragPreviewModel`, `PreviewTemplate` and the preview keys. | A template that gets the items and their count draws as many as it likes; the opacity is a key; the offset is a style value. |
| Effect adorners (the templates for the effects none, copy, move, link, all and scroll) | Changed to the `Effect` state of `DropHint`. | One control with a state for each effect replaces a template for each effect. |
| Popup preview that a 1-tick timer moves by `GetCursorPos` | Changed to the click-through window with a 16 ms timer, and a layer on native Wayland. | The window leaves the application; gong's preview stays after a drop outside it. |
| `DragDropContext` string | Changed to `DragHub` and `SourceKind`. | A hub is an instance a host owns; no static decides who may talk. |
| `DragDropCopyKeyState` | Taken as `DragOptions.CopyModifier`. | The default follows the platform. |
| Link treated as copy | Changed to a real `Link` effect. | The system has the effect. |
| `SelectDroppedItems` | Taken as a rule. | The result's keys are selected. |
| Event routing (`DropEventType`, the leave deferral with `BeginInvoke`) | Dropped; the leave rule of section 6.5 replaces it. | The pointer position decides. |
| `RootElementFinder` | Dropped. | The adorner layer is found from the tree. |
| `DragCancelled`, the exception hook | Changed to `HandleDragCompleted` with a canceled outcome and a `reportFault` hook. | Every ending reaches the source, and a policy fault reaches the host. |
| Statics for the drag in progress | Dropped. | `DragHub` is an instance. |
| Reflection into private WPF members | Dropped. | Nothing in the design reads one. |
| WPF only | Both engines from one shared source. | Avalonia has an equal need and no maintained library. |
| Async and cross-process payloads | Added. | `Defer`, `DropAsync`, the descriptor and the foreign payload. |

How the members of `DropInfo` map:

| `DropInfo` | Here |
| --- | --- |
| `Data` | `DropRequest.Payload` with `TryGetItems<T>` |
| `DragInfo` | `DropRequest.Payload.Session` |
| `DropPosition` | `DropRequest.PointerX` and `PointerY` |
| `DropTargetAdorner`, `DropTargetHintAdorner`, `DropTargetHintState`, `DropHintText`, `DestinationText`, `EffectText` | `DropDecision.Hint` and `Reason`, drawn by `DropHint` |
| `Effects` | `DropDecision.Effect`, one flag |
| `InsertIndex`, `UnfilteredInsertIndex` | `DropRequest.InsertIndex` |
| `InsertPosition` | `DropRequest.Position.Placement` |
| `TargetCollection` | `DropRequest.TargetList` |
| `TargetItem` | `DropRequest.TargetItem` |
| `TargetGroup` | Dropped |
| `TargetScrollViewer`, `TargetScrollingMode` | `DragDropBehavior.AutoScroll` |
| `VisualTarget`, `VisualTargetItem`, `VisualTargetOrientation`, `VisualTargetFlowDirection` | Not in the request; the handler reads them |
| `KeyStates` | `DropRequest.Modifiers` |
| `NotHandled`, `EventType` | Dropped |
| `IsSameDragDropContextAsSource` | `DropRequest.IsSameTarget` and `SourceKind` |
| `AcceptChildItem` | `Position.Placement` of `Inside` |

## 12. Tests and samples

### 12.1 The core

- **The tree list's coordinator, hub and effect tests move with their types** and keep passing against the core,
  because no rule changes.
- **The target coordinator is tested with a scripted policy** and a fake clock: the effect choice by modifier, the
  refusal of a drop on a dragged item, a deferred answer that arrives, one that is superseded and one that is
  canceled by a leave, the hover delay, and the work starting after the callback.
- **`ListDropPolicy` is tested on plain lists**: a reorder with one and with several items, the no-op, a move and a
  copy between lists, the clone, a foreign type, the origin that is not a list, and the `Move` option.

### 12.2 The engine packages

- **Realize, default, override and template count for each lookless control, in each engine.** The realize test
  finds the parts, the default test reads a Light and a Dark value, the override test sets one key and sees the
  part change, and the count test asserts that moving the pointer applies no template after the first.
- **Avalonia drives the real events.** The headless `DragDrop` extension raises enter, over, leave and drop on a
  list, and a full in-process drag starts from a press, moves and releases. The tests assert the effect, the
  selection, the collection and the indicator, and the leave rule between two rows.
- **WPF cannot construct a drag event**, so the shared behavior reads the drop through an internal seam that takes a
  `DropInput`, as the tree list view does, and a test passes inputs to it. The modal loop and the preview window
  are checked by hand in the sample on a desktop.
- **The parity guard lists the new controls**, their parts, states and keys, and the project, vocabulary, naming
  and public-surface guards take their rows in the same change.
- **A preview test** asserts that the preview window holds the values of the keys the source resolves, with a key
  overridden on an ancestor of the source.

### 12.3 The samples

- **A reorderable list in each sample.** A `ListBox` over an observable collection reorders by drag with the two
  attached properties and no code, accepts files dropped from the file manager through a small policy, and
  exchanges items with a second list by move and by copy with the copy key.
- **The list and the tree list share one hub.** Dragging a row of the tree list onto the list and back is
  shown, so the exchange of section 10 is exercised.
- **The sample maps its theme picker to the keys** of section 8.3, so it exercises the override path a host uses.
- **The sample tests cover the policies and the state.** The live drag is driven through the agent bridge on a
  desktop, in Light, Dark and HighContrast, and the high-contrast switch is looked at by hand.

## 13. Rejected alternatives

- **Gong's shape in a new library.** Rejected: statics, reflection and in-place mutation are what the repository
  rejects, and `DropInfo` hands a policy the visual tree.
- **One shared drop policy interface with a type parameter for the item.** Rejected: an attached property cannot be
  generic, and the typed form would need an untyped twin for it.
- **A typed key for every target.** Rejected: an items control has no key, and the tree list's key is its own
  concern. The target item and the index carry the place.
- **The built-in handler as a subclass of `ListBox`.** Rejected: a host has its own list, tree and grid
  classes, and an attached behavior reaches them all.
- **The indicator as a drawn surface.** Rejected: the line needs a source and an engine-specific render pass, and a
  templated control follows a variant and a host's template (the lookless note, section 9).
- **The preview as an adorner.** Rejected: an adorner stays inside the window, and the drag leaves it.
- **A static default hub.** Rejected: two windows and the tests of one process would share it. The hub is set on
  the window, and an element with none is a hub of its own.
- **One coordinator for both roles.** Rejected in section 4.2.
- **The name `Nickelony.Toolkit.DragAndDrop`, to avoid the alias.** Rejected: the alias costs one file for each
  engine (section 3), and `DragDrop` is the word that both engines and gong use for the feature.
- **Reordering by `ObservableCollection<T>.Move` found by reflection.** Rejected for the removal and insertion of
  the interface, with the `MoveItem` option for a host that wants one change event.
- **Touch and right-button drags, grouped and filtered views, the grid.** Not in the first version, with the reasons
  of the comparison table.
