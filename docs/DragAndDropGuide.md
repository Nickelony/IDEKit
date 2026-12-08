# Drag and drop guide

`Nickelony.Toolkit.DragAndDrop` gives any element the two roles of a drag, a source and a target, with a policy that
decides what moves, a hub that connects controls, and a built-in handler that makes a list box reorder its items by
drag. `Nickelony.Toolkit.DragAndDrop.Wpf` and `Nickelony.Toolkit.DragAndDrop.Avalonia` attach it to an element with one
attached property for each role, and the [tree list](TreeListGuide.md) drags on the same core, so a row of a tree
list and an item of a list box exchange. The [design note](DragAndDropDesign.md) owns the reasons.

## Example

Set the two roles on a list box. It reorders its items by drag, with no policy and no code:

```xml
<ListBox ItemsSource="{Binding Steps}" SelectionMode="Extended"
         dd:DragAndDropBehavior.IsDragSource="True" dd:DragAndDropBehavior.IsDropTarget="True" />
```

Two lists exchange items when one hub reaches both. Set the hub once on the window, and give both lists a policy that
shares the options. `CloneItem` supplies the copy that a copy between two lists inserts:

```csharp
DragHub hub = new();
ListDropOptions options = ListDropOptions.Default with { CloneItem = item => item };

DragAndDropBehavior.SetHub(window, hub);

DragAndDropBehavior.SetSourcePolicy(shelf, new ListDragSourcePolicy(sourceKind: "models", options));
DragAndDropBehavior.SetDropPolicy(shelf, new ListDropPolicy(options));
DragAndDropBehavior.SetDropPolicy(spare, new ListDropPolicy(options));
```

A move is the default between lists of one runtime type. The copy modifiers copy when the source policy offers a
copy: `InputModifiers.Primary`, the Control key, or `InputModifiers.Alt`, the Option key, on macOS. The primary modifier
toggles the selection too, and on macOS it is the Command key. A pair of lists of different
types, such as a `List<Step>` and an `ObservableCollection<Step>`, takes `ListDropPolicy<T>`, which accepts every item
that is a `T`.

## The behavior

`DragAndDropBehavior` holds the attached properties. The same names exist in every engine.

| Property | Meaning |
| --- | --- |
| `IsDragSource` | Starts a drag from a press of the primary button once the pointer moves past the drag threshold. |
| `IsDropTarget` | Takes drops. WPF sets `AllowDrop` with it. |
| `Hub` | Holds the drags. Inherited, so a window sets it once. An element with no hub above it uses one of its own. |
| `SourcePolicy`, `DropPolicy` | What the element drags out and what it accepts. An items control with none uses `ListDragSourcePolicy` and `ListDropPolicy`. |
| `Options` | The copy and link keys, the pause before a hovered container expands, and the texts of the refusals and of the preview label of several items. |
| `AutoScroll` | Scrolls the control along its axis while the pointer is near its edge. On by default. |
| `Orientation` | Overrides the axis that the handler reads from the items panel. |
| `PreviewTemplate`, `ShowsPreview` | The content template of the preview, which receives a `DragPreviewModel`, and whether a preview shows at all. |
| `ReorderWithKeys` | Moves the selected items with Alt+Up and Alt+Down. On by default. |
| `ReportFault` | Receives each failure the behavior contained, such as a policy that threw. |

The handler covers `ListBox`, `ListView`, a flat `ItemsControl`, and `TreeView`. An element that is no items control is a source
whose policy supplies the items, and a target whose request carries the pointer position and no item.

### What the handler does

- **A press on a selected item of a selection waits.** The engines change the selection on the press, so the
  handler holds the press until the release. The release then selects that item alone, or toggles it with the Control
  key. A drag started in between carries the whole selection, in the order the control shows it, and a tree carries
  the selected siblings of the pressed node.
- **A press on a scroll bar, a text box, a slider, a combo box, a button, or a menu starts nothing,** and a source
  inside another source leaves the press to the nearer one. Only the primary button drags.
- **A drop lands beside an item.** The upper half of an item is `Before` and the lower half is `After`, along the
  axis of the panel and in the flow direction of the control. A pointer over no item drops after the nearest one, and
  into an empty list.
- **The request names the place in the list that receives the items.** It names the item as `TargetItem` and the place
  as `InsertIndex`, never the index of a container, so a filtered view drops where the user sees. The key of the
  position is the index of the item in the control, boxed, because two items of a list can be equal.
- **A `TreeView` takes a drop before, after or inside a node.** The upper part of a node is before, the middle of a node
  that holds items is inside, and the lower part is after, or the first child of an expanded node.
- **A drop beside a node lands in the list that holds its siblings.** That list is the `ItemsSource` that a hierarchical
  template gives the container of the parent. A drop inside a node lands in the children of the node, so a node whose
  template gave no list takes no drop inside.
- **A pointer left of a node lands beside the nearest ancestor whose last row is that node.** The line shows the level.
  A pointer that rests on a collapsed node expands it after the delay of `Options`, and a drop on a dragged node or
  inside its subtree is refused with the reason.
- **A node moves between a tree view, a list, and a tree list under one hub.**
- **A view that sorts or groups refuses a reorder with the reason.** WPF shows such a list in an order that its source
  does not keep. A host with such a view drops into its source with a policy of its own.
- **A leave is tentative.** The position of a leave is stale, and the leave of one item arrives with the enter of the
  next. The hover ends unless an enter or an over of the same target follows at once. Escape also ends the hover when it
  cancels the drag.
- **The indicator is a templated control.** The insertion line, the highlight and the hint draw in the adorner layer
  above the control, and a control with no such layer takes the drop with no indicator. The look is a key of
  `DragAndDropResourceKeys`, which the [theming guide](ThemingGuide.md) covers.
- **The keys reorder through the policy.** Alt+Up and Alt+Down build the request of a drop beside the neighbor,
  `DropRequest.CreateMove`, and hand it to the drop policy of the control. A policy that refuses a drop refuses the key,
  and one that writes through an undo stack records the key like a drag. A host with a key map of its own turns the
  property off and calls `ListDropPolicy.MoveAsync`. The keys leave a control inside an item that uses them, such as a
  combo box that opens its drop-down with Alt+Down.
- **A target names a drag from another hub.** A drag from this process that the hub of the target does not hold shows
  `DragOptions.OtherHubText` beside the pointer, and it goes to `ReportFault` once each time the drag enters the
  target.
- **A refusal shows a fixed text, never the message of an exception.** A policy whose `Decide` or deferred answer
  throws refuses the drop with `DragOptions.CheckFailedText`, and the exception goes to `ReportFault`. A `DropAsync`
  that throws an exception other than `OperationCanceledException` ends the drop as `TransferOutcome.Failed`, with the
  exception and its message in the result, and goes to `ReportFault` too; an `OperationCanceledException` ends it as
  `TransferOutcome.Canceled` and is not reported. The other texts of a refusal and the label of a drag of several items
  are options of `DragOptions` too, so a host translates them.

## Policies

A policy is the rule of a host, and it names no UI type, so a test runs it without a window.

- **`IDragSourcePolicy` decides what a control lets the user drag out.** It names the items, the effects a target may
  apply, the label of the preview, the paths of the files the items stand for, and learns how the drag ended.
- **`IDropPolicy` decides what a control accepts.** `Decide` answers from a `DropRequest` once for each position and
  changes nothing. `DropAsync` carries out an accepted drop and returns a `TransferResult` whose `NewKeys` name the items to
  select. A result with no keys leaves the selection alone.
- **The items are objects.** The attached property of a control cannot be generic, so one policy class serves a list
  box and a tree list. A policy reads the items with `DragPayload.TryGetItems<T>` and the target with
  `DropRequest.TryGetTargetItem<T>`.
- **The list policies cover the common cases.** `ListDropPolicy` reorders inside one list and exchanges items with a
  list of the same runtime type, and `ListDropPolicy<T>` accepts the items of any list that are a `T`. The hooks of
  `ListDropOptions` insert, remove and move, so a host that wraps an `ObservableCollection<T>` sets `Move` to the
  `Move` of the wrapper, which raises one change, and a host with a model or an undo stack sets each hook to call its commands.
- **A host policy wraps a list policy.** The build steps of the sample refuse a drop beside a step of another phase
  with a reason, and leave the rest to the list policy:

  ```csharp
  public DropDecision Decide(DropRequest request)
  {
      if (request.Payload.TryGetItems(out IReadOnlyList<Step> dragged)
          && request.TryGetTargetItem(out Step? target)
          && dragged.Any(step => step.Phase != target.Phase))
      {
          return DropDecision.Reject($"A step stays in its phase, {target.Phase}.");
      }

      return lists.Decide(request);
  }
  ```

- **A drop has one effect.** `TransferEffects` is a set for what the source and the system allow and one flag for a
  decision, because the operating system applies its own modifier rules to a set. `TransferEffectResolver.Resolve`
  picks the effect from the allowed set and the keys held down.
- **A reorder computes its index with `DropIndexOperations`.** `GetInsertionIndex` gives the index to insert at, once
  the moved items are removed, and `IsNoOp` recognizes a drop that leaves the list as it is.
- **A slow policy answers later.** `DropDecision.Defer` takes the work that produces the answer, such as reading a
  file. The target calls it once for a position, refuses the drop and shows the hint while it runs, and shows the
  answer only while the pointer is still there. The work runs inside the drag loop of the system, so it reads and
  answers, and it never opens a window. A step that needs the user belongs in `DropAsync`, which starts after the drop
  callback returned.
- **The source learns the result.** `OnDragCompleted` runs when the work behind a drop ends, possibly seconds after
  the operating system ended the drag. For a target in another application, the outcome is `TransferOutcome.Reported`.
  Only the effect that the system reported is known, and a source deletes nothing because the system reported a move.
- **`Canceled` is every transfer that did not happen and failed nowhere.** The caller or the user canceled it, the target
  refused it, or it had nothing to move, as a `MoveAsync` of items that stand at the end already. A host that tells
  these apart reads what it knows itself, such as its own token, because no member names the difference; `Failed` is
  the only outcome that says something went wrong.

## The hub

`DragHub` holds the drag in progress for the controls that share it. Two controls under one hub see each other's
drags, and two hubs stay apart, so a test and a second window share nothing by accident. Data in the operating system
carries a small descriptor under `DragHub.DescriptorFormatName`, and the hub resolves it to the typed session of the
same process, so items keep their type with no serialization.

- **A list box inherits the hub or creates its own.** A tree list takes its hub in its constructor, so a host passes
  the hub of the window to both, and the two kinds of control exchange items. `ListDropPolicy<T>` reads the session of
  a tree list with `TryGetItems<T>`, and a tree list policy reads the session of a list. The `SourceKind` of the session
  and the item type decide who accepts.
- **The next drag may begin as soon as the drag of the system ended.** The work behind the earlier drop still runs.
- **Watching for any drag uses `Changed` and `Active`.** A window that highlights its drop zones while any drag of
  the hub runs reads `DragHub.Active` in a `DragHub.Changed` handler, because `Active` is the session in progress,
  or `null` when none runs, and it turns `null` when the drag of the system ends. The event is raised on the UI thread when
  a drag begins and when the drag of the system ends, and again when the session ends, on the UI thread when the work behind
  the drop had already finished and on a pool thread when that work outlasted the drag, so the handler marshals to the UI
  thread before it touches a control.

## Payloads from other applications

- **A file or text from the file manager has no session.** It reaches a policy as `DragPayload.FilePaths` and
  `Text`, and a list rejects them by default. A policy that reads `FilePaths` adds an item per path, as the shelf
  of the sample does.
- **A drag out carries the file paths.** `IDragSourcePolicy.GetFilePaths` names them, so another application
  receives the files.
- **A descriptor of another process or of an ended session** leaves files and text, and the payload still names the
  kind of items in `ForeignSourceKind`. `IsFromOtherProcess` tells whether another process sent it.
- **A host's own target, such as a WinForms viewport,** finds the descriptor under
  `DragHub.DescriptorFormatName` and turns the system data into a payload with `DragHub.ReadPayload`.

## The system drag and the preview

The engine packages call the operating system for a control that the built-in handler does not cover, such as the tree
list.

- **A drag starts past the system threshold.** `SystemDrag.StartAsync` starts the drag of the system with the
  descriptor, the file paths, and the text, and returns the effect the system reported. WPF runs the drag as a modal
  call and Avalonia awaits it from the pressed event of the pointer, which the caller keeps for the threshold.
- **A drop is read from the data of the system.** `SystemDrag.AttachTarget` reads the descriptor, the files, and the text
  into a `DropInput`, and the caller answers with one effect. It returns the subscription that takes the handlers off.
- **The preview follows the pointer where the system tells where it is.** The system owns the pointer during a drag, so
  `DragPreviewPresenter` reads the position of the pointer on a timer: the cursor position on Windows, the Quartz event
  location on macOS, and `XQueryPointer` under X11. The preview is a small window of its own there, so it leaves the
  window of the source and follows the pointer over any other window of the application and over other applications.
  Under XWayland the X server knows the pointer only over a window of X11, so the preview stops at the edge of those
  windows.
- **Native Wayland tells a client the pointer only over its own windows.** It lets an application place no window, so
  the presenter draws the preview as a layer inside the window of the source, which follows the pointer there and
  nowhere else. The drop indicator and its text carry the feedback over another window.
- **The preview takes its look from the source once.** The presenter reads each key of `DragPreview` on the
  element that starts the drag, so an override on an ancestor of the source reaches the preview window, which
  does not inherit from it. The window also takes the font family and the font size of that element, so a
  label draws in the font of the list it was dragged from and not in the system font; a style of `DragPreview`
  that sets a font wins over the inherited one.
- **A control that draws text beside the pointer asks how tall the preview is.**
  `DragPreviewPresenter.ShownHeight` is the height of the preview that is open on the calling UI thread (`0`
  while none is shown, and for a preview of another UI thread), whichever control of the thread started the
  drag, and the preview stands 16 below the pointer. A list moves its hint down by that height, so the hint
  lies below the preview and not under it, and a hint that does not fit below goes above the pointer. The window of the
  preview is exactly as large as its content on Windows in WPF and Avalonia, in a system-aware and a Per-Monitor-V2 process,
  so that height is the height of the label and its padding.
- **The owner disposes the presenter.** `DragPreviewPresenter` owns a timer, a subscription and a window while a preview
  is open, so it is `IDisposable`. `Dispose` closes an open preview, and `Show` after `Dispose` throws
  `ObjectDisposedException`. A host that shows one preview for each drag closes it in a `finally` or a `using`.

## Threads

Every member of the coordinators belongs to the UI thread. `DragHub` takes a lock, so it is safe from any thread, and
`DragHub.Changed` is raised on the UI thread when a drag begins and when the drag of the system ends. The coordinator
completes a session on the UI thread, where the source hears the result in `OnDragCompleted`, and the hub ends the session
on the UI thread when the work behind the drop had already finished and on a pool thread when that work outlasted the
drag, so the raise at the end of the session can come from there. A policy's `DropAsync` starts on the UI thread and may
continue elsewhere, and the coordinator observes its result on the UI thread. Every other member of `IDropPolicy` and
`IDragSourcePolicy` runs on the UI thread. The `DropAsync` of an earlier drag can still be awaiting while `Decide` runs
for the next drag of the same hub.

## Limits

- **A data grid, touch, and right-button drags are not covered.** The right button opens a context menu, and a grid has
  cell and header rules of its own.
- **A reorder inside a sorted or grouped view is refused** with the reason, and a host with such a view drops into its
  source.

## Tests

The policies run without a window. A test of the behavior builds a window with a list box, feeds the attacher a press
and a move, and reads the state, because a test cannot enter the drag loop of the system. The headless platform of
Avalonia raises the real drag events, so its tests drive a whole drag from a press to the drop. The
[sample hosts](https://github.com/Nickelony/Toolkit/blob/main/samples/README.md) show the lists that the live drives
use.
