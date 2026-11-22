# Drag and drop - design rationale

Drag and drop is a service of any element: a list reorders its items, two lists exchange them, a tree list
hands rows to a list, and another application drops files on any of them. This note decides how one
engine-free core and one attached behavior per engine give every control that service in WPF and in Avalonia.

The sections are numbered across the four pages, so a section number means the same section on any of them.
The table shows the page that holds each section.

| Sections | Page |
| --- | --- |
| 1. Why, 2. What the engines do, 3. Packages | This page |
| 4. The core, 5. The flow of one drag | [Core rationale](DragAndDropCoreDesign.md) |
| 6. The attached behavior, 7. The built-in policies, 8. The look | [Behavior rationale](DragAndDropBehaviorDesign.md) |
| 9. Payloads from other applications, 10. The tree list, 11. Gong compared, 12. Tests and samples, 13. Rejected alternatives | [Integration rationale](DragAndDropIntegrationDesign.md) |

## 1. Why

One engine-free core serves every control, because the parts of a drag do not depend on the control that
drags:

- **A plain list needs what a tree needs.** A `ListBox` that reorders its items needs the press threshold, the
  deferred press of a multi-selection, the hit test of an item, the insertion line, the auto-scroll, the
  choice of an effect and a preview, once per engine. The parts therefore belong to a core that needs no
  controller, no key for each item and no canvas. The tree list is one adapter of that core.
- **Two controls of different kinds exchange items.** The hub, the session and the payload name no control. So
  a `ListBox` starts a drag that a tree list accepts, and the other way round, with no package of either in
  the other's way.
- **The look is a key, not a record.** The insertion line, the highlight, the hint and the preview are
  lookless controls that read the keys of one public type. A host restyles them with a theme or a style, as
  the [lookless controls design](LooklessControlsDesign.md) decides for every control.
- **The engines differ in every call.** WPF runs a modal loop and sets the effect on a routed event. Avalonia
  awaits the drag and sets the effect on another one. A host that supports both writes the logic once, in a
  policy that names no engine type, and each engine package keeps only its calls.

The first consumer is the trigger list of Tomb Editor. It is a WinForms `DarkListView` that the editor
rebuilds on each event, shown in the order that the level compilers emit. `TriggerInstance.SortTriggerList` is
a stable `OrderBy` that puts setup triggers first, then non-target, target, and camera triggers last.

A user order therefore survives only within one of those groups, and only if the host writes it to every
sector of the trigger's area through its undo. The port is a WPF `ListBox` in an `ElementHost`, with the two
attached properties and a host `IDropPolicy` that refuses a drop across groups with a reason. Which order wins
when the sectors of an area list the triggers differently is the host's decision, because the library only
carries the drop to its policy.

## 2. What the engines do

These facts hold for the engine versions the repository pins, and each rule below rests on one of them. The
WPF facts were measured in a process that drove its own window on a real desktop. The Avalonia facts were
measured on the headless platform of the pinned version, whose `DragDrop` extension raises the events of the
real drag device. The drag loop and the leave of Avalonia on Windows were measured in a process that drove its
own window with real input.

| Engine | Fact | The rule that rests on it |
| --- | --- | --- |
| WPF | `DragDrop.DoDragDrop` runs a modal loop on the UI thread. With a pressed button the loop pumps the dispatcher: a 50 ms `DispatcherTimer` ticked 26 times in 1.5 s, a task continuation and a background-priority post ran inside the loop, and `DragOver` and `QueryContinueDrag` repeated at about the same rate with the pointer still. | Auto-scroll, hover expansion and the answer of a deferred decision run while the pointer rests, and the answer reaches the system on the next repeated `DragOver` (section 5). |
| WPF | `DoDragDrop` called with no button pressed blocks the thread and pumps nothing: no timer ticked in 8 s. | A drag starts only from a press of the primary button, after the threshold (section 6). |
| WPF | The `Drop` event must set the effect before it returns. A `Task.Yield` continuation and a Normal-priority post from it ran after `DoDragDrop` had returned. | A policy's work starts after the drop callback returned, and the effect is decided before the drop (section 5). |
| WPF | `AllowDrop` belongs to the element and is inherited (`Inherits` is `True` in its metadata). With it set on a list, the drag events reach the list from its rows. Moving from one row to the next raises `DragLeave` and `DragEnter` in one callback, with the row as the original source. | A target reads the events of its rows (section 6.5). |
| WPF | The position of a `DragLeave` is stale. Leaving a row for another panel logged a leave position inside the list, and so did Escape over a row, before `DoDragDrop` returned `None`. For a source outside the hub, nothing else ends the hover. | A leave is tentative: the hover ends unless an enter or over of the same target follows at once (section 6.5). |
| WPF | A mouse press on a selected row of a `ListBox` in extended mode selects that row alone at once. A handler of `PreviewMouseLeftButtonDown` that marks the press handled keeps the selection of five rows, and the selection stays five after the release. | The press of a selected row is deferred, and the release selects the row alone (section 6.2). |
| WPF | An `Adorner` in the `AdornerLayer` of the window hosts a templated control, and the control follows a resource swap (the lookless note, section 2). `AdornerLayer.GetAdornerLayer` returns `null` for an element outside an `AdornerDecorator`. A list in an `ElementHost` finds a layer, with or without a decorator of its own, and `Application.Current` is `null` there. | The insertion line is a templated control in an adorner, a target without a layer shows none, and nothing reads `Application.Current` (sections 8.2 and 8.4). |
| WPF | A `DataObject` is name-keyed and holds objects, and only strings, file lists and serializable values cross a process. | The drag carries a descriptor string, the file list and the text (section 9). |
| Avalonia | `DragDrop.AllowDrop` inherits down the tree: set on a parent it reads `True` on a list and on its rows, and `False` again when the parent resets it. | A target sets it once, and the events still arrive from the rows (section 6.5). |
| Avalonia | `HeadlessWindowExtensions.DragDrop` raises `DragEnter`, `DragOver` and `Drop` through the real drag device. `DragEventArgs.DragEffects` holds the allowed effects on entry, and a handler replaces it with the effect. | An Avalonia test drives the real events with no seam (section 12). |
| Avalonia | Moving from one row to the next raises `DragLeave` and then `DragEnter` on the list, and on the headless platform the leave carries the new position. Moving outside the list raises a leave, and moving back in an enter. On Windows the target is an OLE drop target (`OleDropTarget` of `Avalonia.Win32`), the mechanism that gives WPF its stale leave position. The measurements below were taken there. | The leave rule of WPF holds in every engine, because a hand-over arrives as a leave and an over in one callback, and Escape gives a leave at no meaningful position, so a leave position decides nothing (section 6.5). |
| Avalonia | A press on a selected row of a `ListBox` with five rows selected leaves one selected at once. A tunnel handler that marks the press handled keeps five. | The same deferred press as WPF (section 6.2). |
| Avalonia | `DragDrop.DoDragDropAsync(pressedEventArgs, data, effects)` releases the pointer capture of the press. In the in-process source the task stays incomplete until pointer events arrive. Then it raises enter, over, leave and drop on the targets, and it completes with the effect. On Windows the source is `OleDragSource` of `Avalonia.Win32` over the OLE `DoDragDrop`, and its loop pumps the dispatcher (measured below). | The adapter keeps the press event for the threshold, and the drag is awaited (section 5). Auto-scroll, hover expansion and the answer of a deferred decision run in the loop of Avalonia on Windows as in WPF (section 5.4). |
| Avalonia | A `TemplatedControl` added to the `AdornerLayer` of the window with `SetAdornedElement` gets the layer as its logical parent and its template, is arranged at the bounds of the adorned element, and keeps its template across a theme variant switch. | The insertion line is a templated control in the adorner layer (section 8.2). |
| Avalonia | The drag has no image and no custom cursor. A `DragDropEffects` value is `Copy = 1`, `Move = 2`, `Link = 4`. Data formats are typed (`DataFormat`), an application format reaches other processes, and files are `IStorageItem` values that the `StorageProvider` of the window creates asynchronously. | The preview is a window or a layer of the adapter, and starting a drag awaits (sections 8.4 and 9). |
| Avalonia | Over a still pointer, `DragOver` repeats on Windows, where it was raised 25 times in 1.5 s, about every 63 ms. The other platforms raise it on motion, which is read from the sources of the pinned version and not measured. | The answer of a deferred decision may wait for the next motion off Windows (section 5). |
| Both | The system, and not the application, applies its modifier rules to an effect set that holds several flags. | The adapters hand back exactly one flag (section 5). |

The Avalonia measurements on Windows, taken with real input, are these:

- A move from one row to the next raised a leave and an over in the same millisecond, and the leave carried
  the new position inside the list.
- A move out of the list raised a leave at the position outside it.
- Escape raised a leave at the origin of the window, 45 ms before the drag call completed with `None`.
- With the pointer still for 1.5 s, a 50 ms `DispatcherTimer` ticked 24 times, a Normal-priority post from a
  worker thread ran 25 times, and a Normal-priority `InvokeAsync` completed 24 times.

## 3. Packages

Drag and drop sits in the `Toolkit` family, because an application with no code editor needs it. It is a group
of packages in `src/Toolkit/DragAndDrop/`, by the pattern of the quick pick and the tree list.

| Package | Holds | References |
| --- | --- | --- |
| `Nickelony.Toolkit.DragAndDrop` | The engine-free core: the types of the drag and of the drop, the hub, the coordinators and the policies. It references no UI framework, and of the packages only `Nickelony.Toolkit.Localization`. | `Nickelony.Toolkit.Localization` |
| `Nickelony.Toolkit.DragAndDrop.Wpf` | The attached behavior, the built-in handler for items controls, the lookless controls and their themes, the preview and the calls of the system drag. | The core |
| `Nickelony.Toolkit.DragAndDrop.Avalonia` | The same, from the same shared source. | The core and `Nickelony.Toolkit.Theming.Avalonia` |

- **The engine packages compile one shared source.** `shared/DragAndDrop/` holds each file under an
  `#if AVALONIA` header, which `Directory.Build.targets` derives from the `<AdapterEngine>` of the project.
  The theme files, the interop for the cursor position and the registration of the properties stay per engine.
- **The tree list references the core and the engine packages.** `Nickelony.Toolkit.TreeList` takes the core
  for its payload, effects and policies. `Nickelony.Toolkit.TreeList.{Engine}` takes the engine package for
  the elements of the indicator, the preview and the calls of the system drag (section 10). The core takes
  nothing from the tree list, so a list box uses it with no tree list package.
- **The core has a second namespace for the authors of an engine adapter.** A namespace holds a bounded number
  of public types (`PublicTypeBoundGuardTests`). The core outgrows one namespace once the policies, the seam
  of section 4.4 and the generic list policy are counted, so the names split in two. A host names the values,
  the policies, the hub, the options and `TransferEffectResolver`, which a policy calls to pick an effect.
- **The adapter namespace holds what only an adapter names.** Only the code that adapts an engine or a control
  names the coordinators, `DropTargetRequest`, `SystemDragRequest`, `DropState`, `DropHit`,
  `DropItemDescriptor`, `DropZoneCalculator`, `AutoScrollCalculator` and `IDropTargetLayout`. Those types sit
  in `Nickelony.Toolkit.DragAndDrop.Adapters`.
- **`PublicTypeBoundGuardTests` keeps both namespaces under the bound.**
- **The namespace is `Nickelony.Toolkit.DragAndDrop`, so it hides no engine type.** WPF and Avalonia each have
  a `DragDrop` class. A namespace of that name would bind the simple name in every file under
  `Nickelony.Toolkit` (CS0234 on `DragDrop.DoDragDrop`), because the namespaces enclosing a file are searched
  before its `using` directives.
- **Each engine keeps the calls of its `DragDrop` class in one seam file.** WPF names the class for the system
  drag call only. Avalonia keeps its drag events, `AllowDrop` and the drag call as members of the one class.
  So the seam is the one place that registers a target, tracks the preview or starts a drag.
