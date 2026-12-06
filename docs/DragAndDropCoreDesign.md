# Drag and drop - core rationale

This page holds sections 4 and 5 of the [drag and drop design note](DragAndDropDesign.md). Section 4 covers
the engine-free core that every control shares, and section 5 covers the flow of one drag through it.

## 4. The core

The core holds no mutable static state, and it names no engine type. Each type below is in
`Nickelony.Toolkit.DragAndDrop` unless section 3 places it in `Nickelony.Toolkit.DragAndDrop.Adapters`.
Section 10 shows how the tree list uses them.

### 4.1 The values of one drag

| Type | Role |
| --- | --- |
| `TransferEffects` | The flags `None`, `Move`, `Copy`, and `Link`. A decision holds one flag, and an allowed set holds any. |
| `InputModifiers` | The modifier keys held during a press or a drag. The tree list controller takes it for selection too, so it has one home, the core, which the tree list references. |
| `DragSession` | One drag: the id, the id of the source, the kind of the items, their type, the items in visual order, the keys, the allowed effects, the label, the file paths, and the origin. `Completion` completes with the result when the target's work ends. |
| `DragPayload` | What a drag carries to a target: the session of this hub or the descriptor of a foreign one, the file paths, and the text. The engine reads the files and the text with each drag event (section 9). |
| `SystemDragRequest` | What an adapter needs to start the system drag: the session, the descriptor text, the file paths, the allowed effects, and the label. |
| `DragSourceRequest` | What a source policy sees when a drag may begin: the source element as an object and the items the handler found. |
| `DragOptions` | The keys that mean copy and link, the pause before a hovered node expands, and the texts that the handler shows. |
| `DropRequest` | The input of one decision: the payload, the position, the modifiers, the allowed effects, the pointer position, the target item, the list that receives the items, the insertion index, and whether the target is the source. |
| `DropTargetRequest` | The input of one pointer event over a target: the fields of a `DropRequest` before the source narrows the allowed effects, and the auto-scroll step. The coordinator turns it into a `DropRequest` when a place is new. |
| `DropPosition` | Where a drop lands relative to its target: the placement, the level, whether the zone moved to the parent, the segment of a compact row and, for a tree, the key of the target. |
| `DropDecision` | `Accept(effect)`, `Reject(reason)`, or `Defer(resolveAsync)`, with a hint and `ExpandTarget`. `Accept` takes exactly one flag. |
| `TransferResult` | The outcome of the work behind a drop, with the keys that arrived, a message, the exception that ended it when one did, and whether only the system reported the effect. |
| `DropResult` | The effect for the system now and the task of the work behind it. |
| `DropState` | What the pointer is doing over a target, as an adapter draws it: over, accepted, effect, the kind of indicator, its index, whether a line sits below its item, its level and count, the hint, and the auto-scroll step. |
| `DropHit` | Where the pointer is over a list, as an adapter measured it: the item index, the fraction along the layout axis, the offset, the segment, and the level of the pointer. |
| `DropPlacementKind`, `DropIndicatorKind`, `DropZonePolicy`, `TransferOutcome` | The enums of the placement (`Inside`, `Before`, `After`, `FirstChild`), the indicator (`None`, `Line`, `Item`, `Subtree`, `Target`), the zones of a row (`Reorderable`, `Sorted`), and the end of a transfer. |

A flat list shows the `Line` indicator between its items and the `Target` indicator on the whole control,
which is the top level. It never shows `Item` or `Subtree`, because each of its items is a leaf that takes no
drop inside. A tree shows `Item` on a node that fills one position and `Subtree` on a node that fills more.
The indicator kind is `Target`, not a root, because the whole-control highlight names no root, and the items
are described by `DropItemDescriptor`, not by a row, because a list box has items and no rows.

- **`InputModifiers` makes the tree list depend on the core for its keyboard API.** A host that takes the tree
  list takes the core anyway, because the payload, the effects, and the policies live there. `KeyModifiers` of
  `Nickelony.Toolkit.KeyBindings` names the modifiers of a key chord, and it belongs to a package that a tree
  list does not reference, so the two enums stay apart.
- **Per-event values are structs.** `DropHit`, `DropPosition`, and `DropTargetRequest` are built for every
  pointer event. They are `readonly record struct` types, and the coordinators take them by `in`.
  `DropRequest` is a record class, because the policy's `DropAsync` is asynchronous and an `async` method
  cannot take an `in` parameter. The coordinator builds it from the `DropTargetRequest` only after the
  decision key (section 5.2) shows that the position, the modifiers, the allowed effects, the session, the
  list or the insertion index changed.

### 4.2 The contracts and the services

| Type | Role |
| --- | --- |
| `IDragSourcePolicy` | What a source lets the user drag out: the kind of its items, the items, the allowed effects, the label, the paths of files, and `OnDragCompleted`. Its items are objects. |
| `IDropPolicy` | What a target accepts: `Decide(DropRequest)`, which runs once for each new place (section 5.2) and changes nothing, and `DropAsync`, which carries out an accepted drop. |
| `DragHub` | The instance that holds the drag in progress for the targets that share it. Two hubs stay apart. It exposes the format name of the descriptor and a `ReadPayload`, so a target that is no control of these packages, such as a WinForms viewport, reads a drag too. |
| `DragSourceCoordinator` | Turns the items a handler found into a session and a request, and reports how the drag ended to the source policy. |
| `DropTargetCoordinator` | Turns a position and a payload into an effect and a state, and the drop into a result. It chooses the effect, asks the policy once for each place, holds a deferred answer, times the hover, and starts the work after the callback. It asks the target's `IDropTargetLayout` for the facts of the target (section 4.4). |
| `ListDragSourcePolicy`, `ListDropPolicy`, `ListDropPolicy<T>`, `ListDropOptions` | The built-in policies over an `IList`: reorder inside one list, and move or copy between lists. The generic policy accepts the items of any list that are a `T`. The options carry the hooks that change a list (section 7). |
| `TransferEffectResolver`, `AutoScrollCalculator`, `DropIndexOperations`, `DropZoneResolver` | The static functions of the effect choice, the scroll step, the index arithmetic of a reorder, and the zones of a row. |

- **A policy takes objects.** The attached property of a control cannot be generic, so one policy class serves
  a list box and a tree list. A policy reads the items with `DragPayload.TryGetItems<T>` and the target item
  with `DropRequest.TryGetTargetItem<T>`. A typed interface for each tree list would only repeat what the
  casts say. `ListDropPolicy<T>` is the typed convenience over the same interfaces.
- **Two coordinators, not one.** A source and a target are separate roles on one element. A list that only
  accepts drops has no source policy, and a list that only supplies items has no drop policy. Each coordinator
  owns the state of its role and nothing of the other.
- **`DropDecisionGate` and `DropHoverTimer` are internal.** The gate asks a policy once for each place, shows
  the hint of a deferred answer while that answer runs, and drops the answer when the place changes. The timer
  reports that the pointer rested on one target for the delay.
- **The gate keys a decision by its place, the modifier keys, the allowed effects, the session, the list that
  receives the items and the insertion index.** A tree list has a key for each row, and
  `DropPosition.TargetKey` carries it. An items control keys its items by their index, boxed, so its key
  changes when the list changes. Two places that differ in any of these values are two questions to the
  policy.
- **The origin lets a target move items out of their list.** The handler of an items control passes the list
  that holds the pressed item as `DragSession.Origin`, which is the `ItemsSource` of a flat list.
  `ListDropPolicy` reorders when the origin is its own list. Otherwise it inserts into its list and removes
  the items from the origin, so one policy completes a move in this process. A move reported by another
  application removes nothing (section 5.3). `DragSession.OriginIndexes` names where each item sat, so a list
  that holds two equal items moves the one that was dragged, not the first of them.
- **`SourceKind` names the kind of the items.** A target's policy reads `DragSession.SourceKind` to decide
  which sources it accepts. The built-in list policies do not read it. A separate hub keeps two groups of
  controls apart, so no context string is needed. The asset bins of the samples read `SourceKind` for this
  purpose.

### 4.3 Names

`CONVENTIONS.md` decides each name.

- **`...Request`** is the complete input of one call. `DropRequest`, `SystemDragRequest` and
  `DragSourceRequest` follow it. `...Offer` is not used for a drop, because it names the pairing of a server
  payload with a connection generation. `Start` has no row in the vocabulary, and `Starter` is retired, so no
  type is named for starting.
- **`...Policy`** names a rule that is implemented in code: `IDragSourcePolicy`, `IDropPolicy` and
  `ListDropPolicy`. `...Handler` is retired, so the built-in handler of an items control is a policy for the
  decisions and an internal attacher for the events.
- **`...Coordinator`** sequences collaborators that it does not own through a flow. Each coordinator has a row
  in `TypeNameGuardTests` with its job.
- **`...State`, `...Result`, `...Decision` and `...Options`** keep their meaning in the vocabulary table.
  `DropState` is what a target publishes about a drag over it.
- **`...Behavior`** has a row in the vocabulary: a static holder of attached properties that gives any element
  a behavior without a subclass. `DragAndDropBehavior` is its first use.
- **`SystemDrag`, `DropLine`, `DropHighlight`, `DropHint`, `DragPreview`, and `DragPreviewModel` end in a
  concept noun.** The nouns are `Drag`, `Line`, `Highlight`, `Hint`, `Preview`, and `Model`, and
  `VocabularyGuardTests` lists each of them as a concept noun with its reason.
- **`ListDropPolicy`** is named for the collection it works on, as the Microsoft `ListCollectionView` is.

### 4.4 The seam to the layout of a target

The target coordinator refuses a drop on a dragged item or inside one, indicates a subtree, and expands a
hovered node. Each needs the layout of the target. A list box knows its items by index, a tree view knows them
by their containers, and a tree list knows them through its controller. `IDropTargetLayout`, in the adapter
namespace, is the one public contract for those facts, and the control that owns the geometry implements it:

| Member | Answers |
| --- | --- |
| Index of a target key | The position of an item in the layout, or -1 when the item is unknown or not shown. |
| Subtree count | How many layout positions an item and its descendants fill, which a `Subtree` indicator highlights. |
| Inside the dragged items | Whether a target is one of the dragged keys or a descendant of one. |
| Descriptor of an item | A `DropItemDescriptor`: the key, the depth, whether it holds items, whether it shows an expander, whether it is expanded, the parent, and the ending ancestors that a drop after it can land beside. |
| Expand | Expands an item and completes when its children exist. |

- **The tree list implements it over its controller.** `TreeListDragCoordinator` stays in the tree list
  package with the controller. It builds the core coordinators and passes itself as the layout, so no
  controller type crosses into the core.
- **The items handler implements it over containers.** A flat list reports a subtree count of one and no
  descendants, and no item inside the dragged ones, because the move of two items that are not adjacent is a
  real move, and the policy judges a drop beside a dragged item.
- **The key of an item is its index in the control, boxed.** The index is the key because two items of a list
  can be equal, so the index tells them apart while the item does not.
- **A tree view walks the containers of the nodes that are shown.** It reports the rows under a node as its
  subtree, the ancestry of a row for the refusal of a drop into a dragged node, the ancestors that a row ends
  for the level of a drop, and the expansion of a node. Its key is the index of the row.
- **`DropItemDescriptor`, `DropZoneResolver`, `AutoScrollCalculator`, and `DropInput` are public in the adapter
  namespace.** The engine packages need them too, and an internal helper of the tree list package is out of
  their reach. The [architecture guide](ArchitectureGuide.md) forbids internal access across packages.
- **The public surface that the engine packages give the tree list packages** is `DragPreviewPresenter`,
  `SystemDrag`, `DragAndDropResourceKeys`, and the controls of section 8.1.

## 5. The flow of one drag

One element is a source when `IsDragSource` is set, and a target when `IsDropTarget` is set. The engine
package owns the pointer, the threshold, the hit test, and the system calls. The core owns the meaning.

### 5.1 Starting

1. The press of the primary button on a source records the press. A press that lands on a control that handles
   pointers itself, such as a scroll bar, a text box, a slider, a combo box, a button, or a menu, starts
   nothing.
2. A pointer moved past the threshold asks the `DragSourceCoordinator` for a request. The coordinator asks the
   source policy for the items, builds the session, and offers it to the hub. It returns the
   `SystemDragRequest`, or `null` when the source has no policy, no item can be dragged, no effect is allowed,
   or the hub already holds a drag.
3. The engine writes the descriptor text, the file paths, and the label or the paths as text into the system
   data, and starts the system drag. WPF calls `DoDragDrop` and waits for the modal loop. Avalonia awaits
   `DoDragDropAsync` with the kept press event. The preview opens before the call (section 8.4).
4. The result of the system drag goes to `HandleDragFinished(effect)`, which releases the hub for the next
   drag. The work behind the drop may still run.

### 5.2 Over a target

1. The engine reads the drag events of the target: the position, the modifiers, the allowed effects, and the
   data (the descriptor text, the file paths, and the text). The hub resolves the data to a payload.
2. The built-in handler turns the position into a `DropHit` and a `DropPosition`. The tree list does the same
   with its own geometry. The `DropTargetCoordinator` receives the payload, the position, the modifiers and
   the effects the system allows.
3. The coordinator refuses a drop on a dragged item or inside one, and it asks the target's layout for that
   (section 4.4). It also refuses an accepted effect that the source or the system does not allow. For the
   rest, it asks the policy for a decision, once for each place (section 4.2). The decision holds the one
   effect, which a policy picks with `TransferEffectResolver.Resolve` from the allowed effects and the keys
   held down.
4. The coordinator publishes a `DropState`. The engine draws the indicator from it, and it scrolls and expands
   from the step and the hover of that state.

The adapter returns exactly one effect flag to the system, because the system applies its modifier rules to a
set.

### 5.3 The drop and the work behind it

- **The effect is decided before the work starts.** The `Drop` callback of every engine returns the effect to
  the system at once. The coordinator returns the effect of the decision for the drop position. It starts the
  policy's `DropAsync` after the callback returned, so a policy that raises a dialog does not do it inside the
  system's loop.
- **A result ends the session.** `DragSession.Completion` completes with the `TransferResult`, possibly
  seconds after the system drag ended. The source policy hears the result first, through
  `OnDragCompleted`.
- **A target in another application reports only an effect.** `TransferResult.Reported` carries the effect
  that the system returned with the outcome `TransferOutcome.Reported`, and a source deletes nothing because the system
  reported a move.
- **A canceled or failed drop leaves the selection alone.** Only a result with keys selects.

### 5.4 Deferred answers

A policy that needs time, such as one that reads a file before it accepts, returns `DropDecision.Defer` with
the work that produces the answer. The gate calls that work once for the place. While the work runs, the drop
is refused and the hint shows. The gate cancels the token when the pointer leaves the place.

Because the WPF loop and the Avalonia loop on Windows pump the dispatcher while the pointer rests (section 2),
the answer is ready between two repeated `DragOver` events, and it reaches the system at the next one. Where a
platform raises no `DragOver` over a still pointer, the indicator shows the answer at once, and the system
learns the effect at the next motion.

The resolve function of a deferred decision, and every continuation of it, runs inside the system's drag loop.
It reads and answers, and it never opens a window or a dialog. A step that needs the user, such as a conflict
dialog, belongs in `DropAsync`, which starts after the callback returned.

### 5.5 Threads

Every member of the coordinators belongs to the UI thread. `DragHub` is safe from any thread, because its
members lock the state they read, and its `Changed` event is raised on the thread that made the change. The
policy's `DropAsync` starts on the UI thread and may continue elsewhere. `ListDropPolicy` changes its
collections on the UI thread only.
