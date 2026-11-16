# Drag and drop - core rationale

This page holds sections 4 and 5 of the [drag and drop design note](DragAndDropDesign.md): the engine-free
core that every control shares, and the flow of one drag through it.

## 4. The core

The core has no static state and names no engine type. Every type below is in `Nickelony.Toolkit.DragAndDrop` unless
section 3 puts it in the adapter namespace. Section 10 shows how the tree list uses them.

### 4.1 The values of one drag

| Type | Role |
| --- | --- |
| `TransferEffects` | The flags `None`, `Move`, `Copy` and `Link`. A decision holds one flag and an allowed set holds any. |
| `InputModifiers` | The modifier keys held during a press or a drag. The tree list controller takes it for selection too, so it has one home, the core, which the tree list references. |
| `DragSession` | One drag: the id, the id of the source, the kind of the items, their type, the items in visual order, the keys, the allowed effects, the label, the file paths and the origin. `Completion` ends when the target's work ended. |
| `DragPayload` | What a drag carries to a target: the session of this hub or the descriptor of a foreign one, the file paths and the text. Files and text are read when asked for (section 9). |
| `SystemDragRequest` | What an adapter needs to start the system drag: the session, the descriptor text, the file paths, the allowed effects and the label. |
| `DragSourceRequest` | What a source policy sees when a drag may begin: the source element as an object and the items the handler found. |
| `DragOptions` | The keys that mean copy and link, the pause before a hovered node expands, and the minimum distance of a press. |
| `DropRequest` | The input of one decision: the payload, the position, the modifiers, the allowed effects, the pointer position, the target item, the list that receives the items, the insertion index and whether the target is the source. |
| `DropTargetRequest` | The input of one pointer event over a target: the fields of a `DropRequest` before the source narrows the allowed effects, and the auto-scroll step. The coordinator turns it into a `DropRequest` when a place is new. |
| `DropPosition` | Where a drop lands relative to its target: the placement, the level, whether the zone moved to the parent, the segment of a compact row and, for a tree, the key of the target. |
| `DropDecision` | `Accept(effect)`, `Reject(reason)` or `Defer(resolve)`, with a hint and `ExpandsTarget`. |
| `TransferResult` | The outcome of the work behind a drop, with the keys that arrived, a message and whether only the system reported the effect. |
| `DropResult` | The effect for the system now and the task of the work behind it. |
| `DropState` | What the pointer is doing over a target, as an adapter draws it: over, accepted, effect, the kind of indicator, its index, whether a line sits below its item, its level and count, the hint and the auto-scroll step. |
| `DropHit` | Where the pointer is over a list, as an adapter measured it: the item index, the fraction along the layout axis, the offset, the segment and the level of the pointer. |
| `DropPlacementKind`, `DropIndicatorKind`, `DropZonePolicy`, `TransferOutcome` | The enums of the placement (`Inside`, `Before`, `After`, `FirstChild`), the indicator (`None`, `Line`, `Item`, `Subtree`, `Target`), the zones of a row (`Reorderable`, `Sorted`) and the end of a transfer. |

The indicator kinds are `Item` and `Target`, and the descriptor is `DropItemDescriptor`, because a list box has items
and no rows and its whole-control highlight names no root.

- **`InputModifiers` makes the tree list depend on the core for its keyboard API.** A host that takes the tree list
  takes the core anyway, because the payload, the effects, and the policies live there. `KeyModifiers` of
  `Nickelony.Toolkit.KeyBindings` names the modifiers of a key chord and belongs to a package that a tree list does
  not reference, so the two enums stay apart.
- **Per-event values are structs.** `DropHit`, `DropPosition` and `DropTargetRequest` are built for every pointer event
  and are `readonly record struct` types passed by `in`. `DropRequest` is a record class, because `DropAsync` is
  asynchronous and an `async` method cannot take an `in` parameter, and the coordinator builds it from the
  `DropTargetRequest` only after the decision key (section 5.2) shows that the position, the modifiers, the allowed
  effects, the session, the list, or the insertion index changed.

### 4.2 The contracts and the services

| Type | Role |
| --- | --- |
| `IDragSourcePolicy` | What a source lets the user drag out: the kind of its items, the items, the allowed effects, the label, the paths of files, and `HandleDragCompleted`. Its items are objects. |
| `IDropPolicy` | What a target accepts: `Decide(DropRequest)` runs on every pointer move and changes nothing, and `DropAsync` carries out an accepted drop. |
| `DragHub` | The instance that holds the drag in progress for the targets that share it. Two hubs stay apart. It exposes the format name of the descriptor and a `ReadPayload`, so a target that is no control of these packages, such as a WinForms viewport, reads a drag too. |
| `DragSourceCoordinator` | Turns the items a handler found into a session and a request, and reports the end of the system drag to the policy. |
| `DropTargetCoordinator` | Turns a position and a payload into an effect and a state, and the drop into a result: it chooses the effect, asks the policy once for each position, holds a deferred answer, times the hover and starts the work after the callback. It asks the target's `IDropTargetLayout` for the facts of the target (section 4.4). |
| `ListDragSourcePolicy`, `ListDropPolicy`, `ListDropPolicy<T>`, `ListDropOptions` | The built-in policies over an `IList`: reorder inside one list, and move or copy between lists. The generic policy accepts the items of any list that are a `T`. The options carry the hooks that change a list (section 7). |
| `TransferEffectResolver`, `AutoScrollCalculator`, `DropIndexOperations`, `DropZoneCalculator` | The static functions of the effect choice, the scroll step, the index arithmetic of a reorder and the zones of a row. |

- **A policy takes objects.** The attached property of a control cannot be generic, and one policy class then serves
  a list box and a tree list. A policy reads the items with `DragPayload.TryGetItems<T>` and the target with
  `DropRequest.TryGetTargetItem<T>`. A typed interface for each tree list would only repeat what the casts say.
  `ListDropPolicy<T>` is the typed convenience over the same interfaces.
- **Two coordinators, not one.** A source and a target are separate roles on one element: a list that only
  accepts drops has no source policy, and the file explorer of the samples only drags. Each coordinator owns the
  state of its role and nothing of the other.
- **`DropDecisionGate` and `DropHoverTimer` are internal.** The gate asks a policy once for each position, shows
  the hint while a deferred answer runs and supersedes the answer when the position changes. The timer reports
  that the pointer rested on one target for the delay. Both are the parts of the tree list coordinator that the
  target coordinator needs, moved out of it.
- **The gate keys a decision by place, modifiers, and session.** A tree list has a key for each row, and
  `DropPosition.TargetKey` carries it. An items control has none, so its place is the list, the insertion index, the
  placement and the level. Two positions that differ in any of them are two questions to the policy.
- **The origin lets a target move items out of their list.** The handler of an items control passes the
  `ItemsSource` of the source as `DragSession.Origin`. `ListDropPolicy` reorders when the origin is its own list,
  and otherwise inserts into its list and removes from the origin, so one policy completes a move in this process.
  A move reported by another application removes nothing (section 5.3).
  `DragSession.SourceIndexes` names where each item sat, so a list that holds two equal items moves the one that was
  dragged and not the first of them.
- **`SourceKind` scopes who may exchange.** A target reads `DragSession.SourceKind`, as the tree list does, and a
  separate hub keeps two groups of controls apart. No context string is needed.

### 4.3 Names

`CONVENTIONS.md` decides each name, and the same change adds the rows it names.

- **`...Request`** is the complete input of one call: `DropRequest`, `SystemDragRequest`, and `DragSourceRequest`
  follow it. `...Offer` is not used for a drop, because it is the pairing of a server payload with a connection
  generation. `Start` has no row in the vocabulary and `Starter` is retired, so no type is named for starting.
- **`...Policy`** is the choice of a rule that is implemented in code: `IDragSourcePolicy`, `IDropPolicy`,
  `ListDropPolicy`. `...Handler` is retired, so the built-in handler of an items control is a policy for the
  decisions and an internal attacher for the events.
- **`...Coordinator`** sequences collaborators it does not own through a flow. Each coordinator takes a row in
  `TypeNameGuardTests` with its job.
- **`...State`, `...Result`, `...Decision`, `...Options`** keep their table meaning. `DropState` is what a target
  publishes about a drag over it.
- **`...Behavior`** is a new row of the vocabulary: a static holder of attached properties that gives any element a
  behavior without a subclass. `DragAndDropBehavior` is its first use.
- **`Drag` and `Drop` as the last word** of `SystemDrag`, `DropLine`, `DropHighlight` and `DropHint` are concept
  nouns, each listed in `VocabularyGuardTests` with its reason; `DragPreview` and `DragPreviewModel` end in
  `Preview` and `Model`, which the table lacks, so they take rows too.
- **`ListDropPolicy`** is named for the collection it works on, as the Microsoft `ListCollectionView` is.

### 4.4 The seam to the layout of a target

The target coordinator refuses a drop on a dragged item or inside one, indicates a subtree, and expands a hovered
node. Each needs the layout of the target: a list box knows its items by index, a tree view by its containers and a
tree list by its controller. `IDropTargetLayout`, in the adapter namespace, is the one public contract for those
facts, and the control that owns the geometry implements it:

| Member | Answers |
| --- | --- |
| Index of a target key | The position of an item in the layout, or none. |
| Subtree count | How many layout positions an item and its descendants fill, which a `Subtree` indicator highlights. |
| Inside the dragged items | Whether a target is one of the dragged keys or a descendant of one. |
| Descriptor of an item | A `DropItemDescriptor`: the key, the depth, whether it holds items, whether it shows an expander, whether it is expanded, the parent and the closed ancestors that a drop after it can land beside. |
| Expand | Expands an item and completes when its children exist. |

- **The tree list implements it over its controller.** `TreeListDragCoordinator` stays in the tree list package with
  the controller, builds the core coordinators and hands them itself as the layout, so no controller type crosses
  into the core.
- **The items handler implements it over containers.** A flat list reports a subtree count of one and no
  descendants, and no item inside the dragged ones, because the move of two items that are not adjacent is a real
  one and the policy judges a drop beside a dragged item. The key of an item is its index in the control, boxed,
  because two items of a list can be equal. A tree view walks the containers of the nodes that are shown, and reports
  the rows under a node as its subtree, the ancestry of a row for the refusal of a drop into a dragged node, the
  ancestors that a row ends for the level of a drop, and the expansion of a node. Its key is the index of the row.
- **`DropItemDescriptor`, `DropZoneCalculator` and `AutoScrollCalculator` are public in the adapter namespace.**
  Internal helpers of the tree list package would be out of reach of the engine packages, and the architecture
  guide forbids internal access across packages.
- **The public surface the engine packages give the tree list packages** is `DragPreviewPresenter`, `SystemDrag`,
  `DropInput`, `DragAndDropResourceKeys`, and the controls of section 8.1.

## 5. The flow of one drag

One element is a source when `IsDragSource` is set and a target when `IsDropTarget` is set. The engine package owns
the pointer, the threshold, the hit test and the system calls, and the core owns the meaning.

### 5.1 Starting

1. The press of the primary button on a source records the press, and a press that lands on a control that
   handles pointers itself (a scroll bar, a text box, a slider, a combo box, a button, a menu) starts nothing.
2. A pointer moved past the threshold asks the `DragSourceCoordinator` for a request. The coordinator asks the
   source policy for the items, builds the session, offers it to the hub and returns the `SystemDragRequest`, or
   `null` when the hub already holds a drag or no item can be dragged.
3. The engine writes the descriptor text, the file paths, and the text into the system data and starts the
   system drag: WPF calls `DoDragDrop` and waits for the modal loop, and Avalonia awaits `DoDragDropAsync` with the
   kept press event. The preview opens before the call (section 8.4).
4. The result of the system drag goes to `HandleDragFinished(effect)`, which releases the hub for the next drag.
   The work behind the drop may still run.

### 5.2 Over a target

1. The engine reads the drag events of the target: the position, the modifiers, and the allowed effects, and a
   payload that the hub resolves from the descriptor.
2. The built-in handler turns the position into a `DropHit` and a `DropPosition`, and the tree list does the
   same with its own geometry. The `DropTargetCoordinator` receives the payload, the position, the modifiers and
   the effects the system allows.
3. The coordinator refuses a drop on a dragged item or inside one, which it asks the target's layout
   (section 4.4), and an effect the source does not allow. For the rest it asks the policy for a decision, once for
   each decision key (section 4.2). The decision holds the one effect, which a policy picks from the allowed effects and
   the keys held down with `TransferEffectResolver.Resolve`.
4. The coordinator publishes a `DropState`: the engine draws the indicator from it, and scrolls and expands
   from its step and hover.

The adapter returns exactly one effect flag to the system, because the system applies its modifier rules to a set.

### 5.3 The drop and the work behind it

- **The effect is decided before the drop.** The `Drop` callback of every engine returns the effect to the system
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
while it runs, and cancels its token when the pointer leaves the position. Because the WPF loop and the Avalonia loop on Windows
pump the dispatcher with the pointer still (section 2), the answer is ready between two repeated `DragOver` events and
reaches the system at the next one. Where a platform raises no `DragOver` over a still pointer, the indicator shows
the answer at once and the system learns the effect at the next motion.

A resolver, and every continuation of it, runs inside the system's drag loop. It reads and answers and never opens a
window or a dialog. A step that needs the user, such as a conflict dialog, belongs in `DropAsync`, which starts after
the callback returned.

### 5.5 Threads

Every member of the coordinators belongs to the UI thread. `DragHub` is safe from any thread, because a session
ends on the thread that completed its work, and its change event says so. A policy's `DropAsync` starts on the UI
thread and may continue elsewhere; `ListDropPolicy` changes its collections on the UI thread only.
