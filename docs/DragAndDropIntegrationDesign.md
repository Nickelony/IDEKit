# Drag and drop - integration rationale

This page holds sections 9 to 13 of the [drag and drop design note](DragAndDropDesign.md). Section 9 covers
payloads from other applications, section 10 the tree list, section 11 the comparison with gong-wpf-dragdrop,
section 12 the tests and samples, and section 13 the rejected alternatives.

## 9. Payloads from other applications

A drag out of this application and a drag into it are two directions of one wire form.

- **A drag out carries a descriptor, files, and text.** The system data holds the descriptor text under the
  format `nickelony-drag`. That is an application format in Avalonia and a custom format name in WPF. It also
  holds the file paths that the source policy supplies as files, which are `FileDrop` in WPF and
  `IStorageItem` values in Avalonia. The adapter gets the Avalonia values from the storage provider, so
  starting a drag awaits. The label, or the paths, goes in as text.
- **A drag in from this process resolves to its session.** The hub resolves the descriptor to the typed
  session, so items keep their type and no serialization is needed.
- **A drag in from elsewhere is foreign.** A descriptor of another process, or of an ended session, leaves
  the files and the text and no session. The payload still names the kind of the foreign items, and it tells
  whether another process sent them.
- **The engine reads the files and the text with every drag event.** The engine puts them in a `DropInput`,
  and the target passes the descriptor text, the files, and the text to `DragHub.ReadPayload`, whose
  `DragPayload` holds the last two as `FilePaths` and `Text`. The payload has no reader and no lazy read. A remote
  source (X11, a browser) makes each read of a file list slow, and the read repeats on every event, not only
  when the policy decides.
- **A host's own target reads a drag through the hub.** A control that these packages do not own, such as a
  WinForms viewport in the editor, finds the descriptor under `DragHub.DescriptorFormatName`. It then passes
  the descriptor text, the file paths, and the text to `DragHub.ReadPayload`, so a row dragged from a list can
  land in it.
- **A file drop on a list is a host policy.** A list rejects files by default. A policy that adds an item per
  dropped path is a few lines over `DragPayload.FilePaths`.

## 10. The tree list

The tree list keeps its control, its controller, its row model, and its drop zones. It builds its drag and
drop on the core and the engine packages.

| What the tree list uses | Home |
| --- | --- |
| The hub, the session, the payload, and the system drag request | `DragHub`, `DragSession`, and `DragPayload` of the core, and `SystemDragRequest` of the adapter namespace, with the descriptor format `nickelony-drag` |
| The effects, the decisions, the indicator, and the zones | `TransferEffects`, `TransferEffectResolver`, `TransferResult`, `InputModifiers`, `DropDecision`, `DropIndicatorKind`, `DropZonePolicy`, and `DropPosition` of the core |
| The pointer over its rows, the state it draws, and the result of a drop | `DropHit` and `DropState` of the adapter namespace, and `DropResult` of the core |
| The rules of a source and a target | `IDragSourcePolicy` and `IDropPolicy` over a `DropRequest` |
| The coordinator of one tree | `TreeListDragCoordinator<TItem, TKey>` in `Nickelony.Toolkit.TreeList`, built from a `DragSourceCoordinator` and a `DropTargetCoordinator`, with the controller, the press, and the zones. It implements `IDropTargetLayout` over the controller (section 4.4). |
| The options of the coordinator | `TreeListDragCoordinatorOptions`: the zone policy, and a `DragOptions` in its `Drag` property for the copy and link keys and the hover delay, which reach the drop policy as `DropRequest.Options` |
| The insertion line, the highlight, the hint, and the preview | `DropLine`, `DropHighlight`, and `DropHint` of the engine package, which the view places on its own canvas, and its `DragPreviewPresenter`, which shows the preview in a window |
| The drag of the system and the reading of a drop | `SystemDrag` of the engine package, which reads each event into a `DropInput` of the adapter namespace |

- **The tree list defers a Control press.** A Control press on a selected row of a multi-selection waits, as
  Explorer's does. The release that started no drag toggles the row (section 6.2).
- **The files package uses the core types.** `FileTreePolicy` is an `IDropPolicy` and an `IDragSourcePolicy`.
  It casts `DropRequest.TargetItem` and keeps its own rules. It maps the effect of a drop to the
  `FileTransferMode` that `FileOperationService` takes, so the file operations reference no drag and drop. A
  host policy for a tree list works on a list box too.
- **A drag between a tree list and a list box works.** Both are under one hub. A row dragged from the tree
  list is a session that a `ListDropPolicy<T>` reads with `TryGetItems<T>`, and a list item dropped on the
  tree list is the session of a `ListDragSourcePolicy`. A host policy decides who accepts, and it can read
  `SourceKind` to tell the sources apart (section 4.2).
- **The tree list keeps its zones.** It computes `DropHit` from its rows, so a drop between rows and the level
  of a nested drop behave as the [tree list guide](TreeListGuide.md) describes. `DropZoneResolver` is the
  one function that both the tree list and the items handler call.
- **`TreeListResourceKeys` has no drag key.** The drag keys belong to `DragAndDropResourceKeys`.

## 11. Gong compared

[gong-wpf-dragdrop](https://github.com/punker76/gong-wpf-dragdrop) is the reference for what a drag and drop
library for items controls is asked to do. This design takes its capabilities and not its shape. Gong keeps
its state in statics, reflects into private members of WPF, and mutates the host's collection in place with no
failure path. It also has no Avalonia, async, or cross-process story.

| Gong feature | Here | Why |
| --- | --- | --- |
| `IsDragSource`, `IsDropTarget` | Taken, same names. | They read as the feature. |
| `DragHandler`, `DropHandler` (`IDragSource`, `IDropTarget`) | Changed to `SourcePolicy` and `DropPolicy`. | `...Handler` is retired, and a policy is engine-free. |
| `DefaultDragHandler`, `DefaultDropHandler` | Changed to `ListDragSourcePolicy` and `ListDropPolicy`. | The same job without reflection, and testable without a window. |
| `DropInfo` | Dropped; a `DropRequest` and a `DropDecision` replace it (table below). | A policy needs the payload, the place, and the effect; the rest was visual-tree access. |
| `DragInfo`, `DragInfoBuilder`, `DropInfoBuilder` | Dropped. | The library builds `DragSourceRequest` and `DropRequest`. A host that wants other items implements `IDragSourcePolicy.GetItems`. |
| Multi-select drag with the deferred press | Taken, including the Control press. | The engines change the selection on the press (section 2), and Control is the copy key. |
| The ignore list of controls and the nested sources | Taken as a rule, not a property. | A press on a scroll bar, text box, button, and the like starts nothing; the nearest source takes the press. |
| Threshold properties per control | Not taken as a property. | The engine reads the system's minimum drag distance (WPF) or a fixed value (Avalonia), so no control has a threshold property. |
| Right-button drag | Dropped. | That button opens the context menu. |
| Touch drag | Dropped. | The drag of the system differs per platform. The press and threshold gesture lives in the engine packages, so touch can feed it later. |
| Before and After by half of the item, the middle band of a tree item, first child of an expanded node | Taken in `DropZoneResolver`. | The tree list already uses these zones. |
| Right-to-left and horizontal lists | Taken. | The layout axis and the flow direction decide the split. |
| Descendant and self drop guards | Taken in the coordinator. | A drop on a dragged item or below it is refused before a policy is asked. |
| Index fix-up when the source precedes the target | Taken as `DropIndexOperations`. | One tested function for every host. |
| Filtered views (`UnfilteredInsertIndex`) | Taken by placing at the index of the target item in the source list. | The index does not depend on the view's order or filter (section 6.3). |
| Grouped lists (`TargetGroup`) and sorted views | Refused for a reorder in WPF, with a reason. | They read `CollectionView` internals; a host with such a view drops into the source collection with a policy. |
| Keyboard reorder | Added. | A reorder that only a pointer can do fails a keyboard user (section 6.7). |
| `NewItemPlaceholder` shift | Dropped. | It serves an editable `DataGrid` only. |
| TreeView, ListBox, ListView, any `ItemsControl` | Taken. | Section 6.3. |
| DataGrid | Not in the built-in handler. | Cell, header, and placeholder rules differ; a grid is a plain element with a policy. |
| Auto-scroll by `DropScrollingMode` and `DropTargetScrollViewer` | Changed to `AutoScroll` and the step of `AutoScrollCalculator` on a frame timer. | A step that grows with the depth into the edge band scrolls with a still pointer too, and the scroll viewer is found from the tree. |
| Auto-expand on hover | Added. | Gong has none; the tree list has it. |
| The drop adorners and their templates (`DropAdornerTemplate` and the multi-item variants, the items panel) | Changed to `DropLine` and `DropHighlight` as templated controls. | One template for each look, and a theme or a style changes it. |
| `DropTargetAdornerBrush`, `DropTargetHighlightBrush`, `DropTargetAdornerPen`, `ShowAlwaysDropTargetAdorner` | Changed to the keys of section 8.3. | A brush is a key; "always show" is dropped with its debugging use. |
| Drop hint (`UseDropTargetHint`, `DropHintDataTemplate`, hint states) | Changed to `DropHint`. | The reason of a refusal and the hint of a policy are its text. |
| Drag adorner (`DragAdornerTemplate`, the multi-item template and selectors, the items panel, `DragPreviewMaxItemsCount`, `DragPreviewItemsSorter`, opacity, translation, anchor, `UseVisualSourceItemSize`) | Changed to `DragPreview`, `DragPreviewModel`, `PreviewTemplate`, and the preview keys. | A template that gets the items and their count draws as many as it likes; the opacity is a key; the offset is a style value. |
| Effect adorners (the templates for the effects none, copy, move, link, all, and scroll) | Changed to the `DropEffect` state of `DropHint`. | One control with a state for each effect replaces a template for each effect. |
| Popup preview that a 1-tick timer moves by `GetCursorPos` | Changed to the click-through window with a 16 ms timer, and a layer on native Wayland. | The window leaves the application; gong's preview stays after a drop outside it. |
| `DragDropContext` string | Changed to `DragHub` and `SourceKind`. | A hub is an instance a host owns; no static decides who may talk. |
| `DragDropCopyKeyState` | Taken as `DragOptions.CopyModifiers`. | The default follows the platform. |
| Link treated as copy | Changed to a real `Link` effect. | The system has the effect. |
| `SelectDroppedItems` | Taken as a rule. | The result's keys are selected. |
| Event routing (`DropEventType`) and the leave deferral with `BeginInvoke` | The leave deferral is taken as the tentative leave of section 6.5; the event routing is dropped. | The position of a WPF leave is stale, so only a later enter or over tells whether the pointer left. |
| `RootElementFinder` | Dropped. | The adorner layer is found from the tree. |
| `DragCancelled`, the exception hook | Changed to `OnDragCompleted` with a canceled outcome and a `reportFault` hook. | Every ending reaches the source, and a policy fault reaches the host. |
| Statics for the drag in progress | Dropped. | `DragHub` is an instance. |
| Reflection into private WPF members | Dropped. | Nothing in the design reads one. |
| WPF only | Every engine from one shared source. | Avalonia has an equal need and no maintained library. |
| Async and cross-process payloads | Added. | `Defer`, `DropAsync`, the descriptor, and the foreign payload. |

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
| `TargetScrollViewer`, `TargetScrollingMode` | `DragAndDropBehavior.AutoScroll` |
| `VisualTarget`, `VisualTargetItem`, `VisualTargetOrientation`, `VisualTargetFlowDirection` | Not in the request; the handler reads them |
| `KeyStates` | `DropRequest.Modifiers` |
| `NotHandled`, `EventType` | Dropped |
| `IsSameDragDropContextAsSource` | `DropRequest.IsFromTarget` and `SourceKind` |
| `AcceptChildItem` | `Position.Placement` of `Inside` |

## 12. Tests and samples

### 12.1 The core

- **The core tests cover the hub and the source coordinator.** `DragHubTests` and `DragSourceCoordinatorTests`
  are the tests of those two types.
- **The target coordinator is tested with a scripted policy and a fake clock.** The tests cover the effect
  choice by modifier, the refusal of a drop on a dragged item, a deferred answer that arrives, one that is
  superseded and one that is canceled by a leave, the hover delay, and the work starting after the callback.
- **`ListDropPolicy` is tested on plain lists.** The tests cover a reorder with one and with several items,
  the no-op, a move, and a copy between lists with the clone. They also cover a list of another runtime type,
  `ListDropPolicy<T>`, a source that names no list, the three hooks, and `MoveAsync` at both ends of the list.
- **A recording layout tests the seam of section 4.4.** A drop inside a dragged subtree is refused, and a
  subtree count and an expand reach the state and the hover.

### 12.2 The engine packages

- **Each lookless control has a realize, default, override, and count test, in each engine.** The realize test
  applies the default template once. The default test reads a Light and a Dark value. The override test lets a
  host key win over the theme without touching the template. The count test asserts that moving the pointer
  applies no template after the first.
- **Avalonia drives the real events.** The headless `DragDrop` extension raises enter, over, leave, and drop
  on a list, and a full in-process drag starts from a press, moves, and releases. The tests assert the effect,
  the selection, the collection, and the indicator. They also assert the leave rule between two rows.
- **WPF cannot construct a drag event.** So the shared behavior reads the drop through an internal seam that
  takes a `DropInput`, as the tree list view does, and the WPF tests pass inputs to that seam. The WPF package
  has no test of the tentative leave of section 6.5. The Avalonia tests cover that rule. The modal loop and
  the preview window are checked by hand in the sample on a desktop.
- **The parity guard matches each `ResourceKeys` reference by pattern.** The vocabulary guard lists the
  concept nouns of the package (section 4.3).
- **A preview test asserts that a host key wins over the theme in the preview window.** The override does not
  touch the template.

### 12.3 The samples

- **A reorderable list in each sample.** A `ListBox` over an observable collection reorders by drag with the
  two attached properties and no code. It accepts files dropped from the file manager through a small policy,
  and it exchanges items with a second list by move and by copy with the copy key.
- **The list and the tree list share one hub.** Dragging a row of the tree list onto the list and back is
  shown, so the exchange of section 10 is exercised.
- **The sample maps its theme picker to the keys** of section 8.3, so it exercises the override path a host
  uses.
- **The sample shows a list that a host policy guards.** A step list refuses a drop across phases with a
  reason that names the phase, as the trigger list of section 1 refuses a drop across groups. It also reorders
  by Alt+Up and Alt+Down, which the list keeps by default (section 6.7).
- **The sample tests cover the policies and the state.** The live drag is driven through the agent bridge on a
  desktop, in Light, Dark, and HighContrast, and the high-contrast switch is looked at by hand. The drives
  include Escape in the middle of a drag, a Control-drag of a multi-selection, a drag from a tree list to a
  list in another window, and a drag out to the file manager.

## 13. Rejected alternatives

- **Gong's shape in a new library.** Rejected. Statics, reflection, and in-place mutation are what the
  repository rejects, and `DropInfo` hands a policy the visual tree.
- **One shared drop policy interface with a type parameter for the item.** Rejected. An attached property
  cannot be generic, and the typed form would need an untyped twin for it.
- **A typed key for every target.** Rejected. An items control has no key of its own type. Its key is the
  index, boxed (section 6.3), and the tree list's key is its own concern. The target item and the index carry
  the place.
- **The built-in handler as a subclass of `ListBox`.** Rejected. A host has its own list, tree, and grid
  classes, and an attached behavior reaches them all.
- **The indicator as a drawn surface.** Rejected. The line needs a source and an engine-specific render pass,
  and a templated control follows a variant and a host's template (the [lookless themes
  note](LooklessControlsThemesDesign.md), section 9).
- **The preview as an adorner.** Rejected. An adorner stays inside the window, and the drag leaves it.
- **A static default hub.** Rejected. Two windows and the tests of one process would share it. The hub is set
  on the window, and an element with none is a hub of its own.
- **One coordinator for both roles.** Rejected in section 4.2.
- **The name `Nickelony.Toolkit.DragDrop`.** Rejected. The namespace hides the `DragDrop` class of each engine
  in every file under `Nickelony.Toolkit`, which would force an alias in each file that names it (section 3).
- **Reordering through `ObservableCollection<T>.Move`, found by reflection.** Rejected. The policy removes and
  inserts through `IList`, and a host that wants one change event sets the `Move` hook (section 7).
- **Exchanging items by a reflected item type.** Rejected. The read raises trim warnings. Lists of one runtime
  type exchange by default, and `ListDropPolicy<T>` covers the rest.
- **Reading the preview keys through the live theming source.** Rejected. That source keeps a drawn surface
  current, and a drag is too short for a variant to change. A one-shot read at the drag start needs no
  subscription, and the presenter holds no reference to the theming package.
- **Touch and right-button drags, the grid, and a reorder inside a sorted or grouped view.** Not built, for
  the reasons of the comparison table in section 11.
