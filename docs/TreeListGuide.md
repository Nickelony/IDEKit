# Tree list guide

`Nickelony.Toolkit.TreeList` models a tree or a list of items of any type: the rows that the expanded items flatten
into, the expand state, the selection, the keyboard, the inline rename, and the decisions of drag and drop between
trees, windows and the operating system, with undo. It draws nothing and references no UI framework, so a window
package shows it and a test drives it. This guide owns the source contract, the controller, the drag-and-drop model
and the undo history.

## Example

```csharp
using Nickelony.Toolkit.TreeList;

Item[] roots = [new("src", [new("main.cs", [])]), new("README.md", [])];

var source = new DelegateTreeListSource<Item, string>(item => item.Name, () => roots, item => item.Children);

using var controller = new TreeListController<Item, string>(
    source,
    new TreeListControllerHooks<Item> { DescribeItem = item => new TreeListItemDescriptor(item.Name) });

await controller.ExpandAsync("src");

foreach (TreeListRow row in controller.GetRows(0, controller.RowCount))
    Console.WriteLine($"{new string(' ', row.Depth * 2)}{row.Descriptor.Label}");

internal sealed record Item(string Name, IReadOnlyList<Item> Children);
```

A flat list is a source whose items have no children, so the same controller serves a file explorer, a list of
objects and a settings tree.

## The source

An `ITreeListSource<TItem, TKey>` supplies the roots, the children of an item and the changes of both. The host owns
the data and the controller never changes it.

- **A key identifies an item.** It is unique in the whole tree and stable across reloads, because the expand state,
  the selection and the focus are kept by key. The source supplies the `KeyComparer`, so a file source compares paths
  by the rules of its volume.
- **Children arrive without waiting or with it.** `TryGetChildren` answers from memory, and `GetChildrenAsync` loads
  what is not at hand while the row shows a loading row. A load that fails shows an error row and reports the
  exception to the `reportFault` callback of the controller, and collapsing and expanding the item tries again.
- **A change names a key.** Its `TreeListChangeKind` says what happened: `Invalidated` reloads the children of one item,
  `Reset` reloads the roots, and `Replaced` gives an item a new key, as a rename does, so its expand state, selection and
  focus follow. A source whose keys below the item change with it, such as paths, passes a key map, so the state of the
  items below follows too. The controller keeps the state of every key that survives a reload and moves a focus whose
  item vanished to the nearest row.
- **A change from another thread is handed over.** A source may raise a change on any thread, such as the pool thread
  that finished a file operation. The controller applies it on the thread of the `IUiDispatcher` it was given, so a
  window passes its dispatcher, and without one the change is applied on the thread that raised it.
- **A late answer is dropped.** A load that a newer reload superseded changes no row.

`DelegateTreeListSource<TItem, TKey>` is a source over delegates for data in memory. The host reports each change of
its data through `RaiseChanged`.

## Rows, selection and keys

`GetRows(start, count)` returns the rows of a viewport, and the controller finds the row at an index, the index of
a key and the effect of an expand on the row count in logarithmic time per level, so a folder with a hundred
thousand children costs one splice and no rebuild.

- **Selection follows the mode of `TreeListControllerOptions`.** A `TreeListSelectionMode` allows no selection, one row, or
  an extended selection that toggles a row with Control and extends from the anchor with Shift, over the visible rows.
  Collapsing an item drops the selection below it.
- **A press on one of several selected rows waits.** `BeginPress` keeps the selection until the release, because the
  press may start a drag of all of them, and Control is the key that turns that drag into a copy. `CompletePress` then
  selects the row alone, or, for a Control press, toggles it. A press with Shift extends the range at once.
- **The keyboard model is a method.** `HandleKey` takes a `TreeListKeyKind` and answers whether the controller used
  it: arrows, page and edge keys move the focus, Shift extends the selection, Control moves the focus alone, left and
  right collapse, expand and walk the levels, Enter and Delete raise `ItemsActivated` and `DeleteRequested`, F2 begins
  the rename, and the cut, copy and paste keys raise `ClipboardRequested`, which a controller with no subscriber leaves
  unused. `HandleTextInput` jumps to the next row whose label starts with the typed text, and a pause ends the text.
- **Delete and drag carry the roots of the selection.** `GetSelectedRoots` leaves out an item whose ancestor is
  selected too.
- **A filter keeps the rows that match and the rows above them.** `SetFilterText` keeps the items whose label
  contains the text, ignoring case, and their ancestors, which show expanded. The filter is a view of the rows and
  reads no expand state, so `ClearFilter` shows the tree and the selection as they were. A focus that the filter
  moved to the first match goes back to the row it left, and a focus that the user moved to a row inside a collapsed
  folder opens the folders above it. Selected rows that the filter hides are not counted and not carried by a delete
  or a drag. The filter looks into the children that the
  source holds in memory and the folders that were opened. A source that lists on demand and implements
  `ITreeListFilterSource` reaches the rest: the controller asks it for the matches each time the text changes and loads
  the folders above each one without expanding them, so the rows appear as the loads finish. A new item clears the
  filter, and `TreeListKeyKind.Filter` opens the box.

## Editing

An `ITreeListEditPolicy<TItem, TKey>` makes a tree editable. `BeginRename` opens the box on the focused row, and
`BeginCreateAsync` expands a parent and opens it on a placeholder row as its first child.

- **The box selects the stem.** The box opens with the name without its extension selected, and the whole name of a
  container, and `CycleEditSelection` moves on to the whole name and to the extension. It starts from the `Label` of
  the row, or from `EditText` when the label shows more than the name.
- **The policy validates while the user types.** An error issue keeps the box open and commits nothing, and a warning
  shows the message and still commits.
- **A commit answers with a result.** `TreeListEditResult.Committed` carries the key that the controller selects, and
  a rejection or a failure keeps the box open with the issue. A create with no text cancels, and so does a rename to
  the same name.

## Drag and drop

Drag and drop has three parts: the **zones** of a row, the **policy** of a tree, and the **hub** that connects
trees. The policy, the hub, the effects and the coordinators belong to `Nickelony.Toolkit.DragDrop`, which any control
can use, and the [design note](DragDropDesign.md) owns them. A `TreeListDragCoordinator<TItem, TKey>` builds the
coordinators for one tree over its controller and its zones, and the window package of a toolkit feeds it with the
pointer.

- **The zones are values, not flags.** The coordinator turns the pointer position over a row into a `DropPosition`
  with a `DropPlacementKind`. A reorderable tree splits a leaf at half its height and a container at a quarter and three
  quarters, and an expanded container turns its lower band into a first-child drop. A sorted tree, such as a file
  tree, accepts only a drop inside a container, and a drop on a leaf goes to its parent.
- **A reorderable tree takes the level of a drop from the pointer.** The view reports the indent column the pointer
  is in as `DropHit.PointerLevel`. A drop below the last child of a nested container lands after that container,
  beside it, when the pointer is that far left, and after the child when it is not. The pointer reaches no further
  out than the outermost container the row ends, and `DropPosition.Level` carries the result.
- **A reorder inside one list does its index arithmetic with `DropIndexOperations`.** `GetInsertionIndex` gives the
  index to insert at once the moved items are removed, and `IsNoOp` recognizes a drop that leaves the list as it is.
- **The policy decides and works.** `IDropPolicy.Decide` answers from a `DropRequest` once for each position, and
  `DropAsync` carries out an accepted drop and returns a `TransferResult` with the keys to select; a result with no
  keys leaves the selection alone. The request holds the dragged items as objects, and a policy reads the target with
  `TryGetTargetItem<T>`. The coordinator refuses a drop on a dragged item or below it before it asks, and refuses an
  effect that the source does not allow.
- **A slow policy answers later.** `DropDecision.Defer` takes the work that produces the answer, such as reading a
  file. The coordinator calls it once for a position, refuses the drop and shows the hint while it runs, and shows the
  answer only if the pointer is still there. A pointer that moved on or left cancels the work with its token, so a late
  answer never draws a stale indicator. The system learns the effect at the first pointer move after the answer.
- **A drop has one effect.** `TransferEffects` is a set for what the source and the system allow and one flag for a
  decision, because the operating system applies its own modifier rules to a set. `TransferEffectOperations.Choose`
  picks the effect from the allowed set and the keys held down, with the copy key of the platform in the options.
- **Trees of different item types exchange items.** A target policy reads the payload with `TryGetItems<T>`, and
  does its own copy, including any remapping of ids. The source names the kind of its items in `SourceKind` and
  offers a copy only when it is read-only.
- **The hub holds the drag.** `DragHub` is an instance a host shares among the trees, windows and tests that
  exchange items; two trees with two hubs stay apart. Data in the operating system carries a small descriptor text under
  `DragHub.DescriptorFormatName`, and the hub resolves it to the typed session of the same process. A descriptor
  of another process or of an ended session leaves files and text only, and the payload still names the kind of items in
  `ForeignSourceKind` and tells with `IsFromOtherProcess` whether another process sent it. The next drag may begin as
  soon as the drag of the operating system ended, while the work behind the earlier drop still runs.
- **The source learns the result.** `HandleDragCompleted` runs when the work behind a drop ends, possibly seconds
  after the operating system ended the drag. For a target in another application `TransferResult.IsReported` is true,
  only the effect that the system reported is known, and a source deletes nothing because the system reported a move.
- **Hovering expands.** A decision with `ExpandsTarget` expands the hovered container after
  `AutoExpandDelay`; the adapter calls `Tick` from the frame timer that also scrolls the list, with the step that
  `State.AutoScrollStep` carries.

The coordinator starts the work of a drop after the drop callback of the operating system returned, so a policy that
raises a dialog does not do it inside the callback.

## Files

`Nickelony.Toolkit.TreeList.Files` is the file explorer built from these parts. A `FileTreeSource` lists a root folder on
demand and a `FileTreePolicy` supplies the rules, so a controller over both is a working explorer.

- **The source lists on a pool thread.** Folders come before files, both ordered by name, and the key of an item is its
  path, compared by the rules of the platform. `FileTreeSourceOptions` filters entries with a `PathGlobFilter` or a
  `GitIgnoreFilter`, and can show the root as one item.
- **Compact folders fold a chain.** A folder that holds exactly one folder shows with it as one row, `src/main/java`,
  keyed by the deepest folder. A drop on one segment of the row goes to the folder of that segment, a rename edits the
  name of the deepest folder, and a new sibling splits the row on the next reload.
- **Nesting puts a generated file under its source.** `FileTreeSourceOptions.Nesting` takes a `FileNestingPolicy`, a
  list of `FileNestingRule` values that each give a parent name and the names that nest under it: `*.razor` with
  `${capture}.razor.cs` puts `Counter.razor.cs` under `Counter.razor`, where the `*` matches at least one character and
  `${capture}` repeats it. A parent without a `*`, such as `appsettings.json`, names one file, and a child may use `*`
  for any text, as in `appsettings.*.json`. `FileNestingPolicy.Default` covers .NET markup and designer files, T4
  templates, the outputs of TypeScript, JavaScript and the style preprocessors, the environment files of
  `appsettings.json` and the lock files of `package.json`, and a host adds rules to `FileNestingPolicy.DefaultRules`.
  Nesting is one level: a file whose parent is nested goes under that parent's parent, a file with two parents goes under
  the one of the earlier rule, and files whose parents go round in a circle nest under none. The nested files are the
  child rows of the file item and come with the listing of its folder, so they need no read of their own.
- **A rename carries the nested files.** With the same policy given to `FileOperationService`, renaming `Counter.razor`
  to `Clicker.razor` also renames `Counter.razor.cs` and the files nested under that, as one undoable operation. A nested
  file whose new name is taken or invalid keeps its name and the plan warns, and a file that a rule names without a
  capture, such as `package-lock.json`, stays. A move, a copy and a delete act on the rows selected, so a host that wants
  the nested files along selects them too. `GetAncestorKeys` ends with the file that a nested file goes under, which takes a
  read of its folder.
- **The filter reaches the whole folder.** `FileTreeSource` implements `ITreeListFilterSource`, so a filter text finds a
  name in a folder that no row opened. The first search reads every folder below the root into an index, on a pool
  thread, and the reloads of folders, the tree's own and the watcher's, keep the index current; `Refresh` of the whole
  tree drops it, and a tree that never filters never reads it. A search returns the matches whose name starts with the
  text first and at most `FileTreeSourceOptions.MaxFilterMatches` of them, because the controller loads the folders above
  each match. The path filter and the ignore rules apply to the index as they do to the rows, and a match that is a nested
  file comes with its parent file.
- **The watcher is optional and its echo is ignored.** `StartWatching` reloads the folders that changed outside the
  tree. The tree's own operations reload their folders at once through `Follow` and are remembered for a moment, one
  creation or deletion each, so the watcher's first report of the same change reloads nothing and a later change of the
  same path does. A moved or renamed item keeps its expanded and selected items below it, because `Follow` reports the
  move as a `Replaced` change with a key map before it reloads. A watcher that fails while it runs is replaced after a short pause, the whole tree reloads because
  the failed watcher dropped its changes, and `WatcherFailed` is raised.
- **A creation follows the syntax of code editors.** `a/b/c.txt` creates the folders that are missing and the file, both
  slashes separate on every system, a trailing slash makes the last segment a folder, and a leading slash, a segment
  of dots and a segment that is a file in the middle are refused. A name is never trimmed.
- **A name is checked per file system.** `FileNamePolicy` has a preset for each `FileNameStyle`, Windows, Linux, macOS and a
  portable one: it refuses the reserved device names and a trailing dot on Windows, counts bytes on Linux, warns about the
  colon on macOS, and compares names by the case and normalization rules of the system. The check of a name typed in the
  box runs on every key, so the policy reads each folder once for a few seconds, and the operation plans again against the
  disk.
- **A plan comes first.** `FileOperationPlanner` returns a `FileOperationPlan`, the steps of an operation or the reason it
  is refused, reading the disk and changing nothing. `FileOperationService` carries the steps out one at a time and stops at
  the first that fails, is refused or is canceled.
- **The folders that changed are reported.** `FoldersChanged` carries a `FoldersChangedEventArgs` with the folders an
  operation touched, on the thread that ran it, so a second view of a folder reloads it.
- **A move or copy settles conflicts once.** `FileOperationService` collects the items that land on existing ones and
  asks the `IFileConflictResolver` a single time; the answer, given per item, is to keep both under the next free name,
  skip, overwrite or cancel. Two items of one name never overwrite each other: the second keeps both, whatever its answer.
  A folder is never moved or copied into itself, and a move into the folder the item is in changes nothing.
- **A move can ask first.** `FileTreePolicy.ConfirmMove` receives the items and the folder of a drag that would move
  them, once for each drop and before the conflict question, and an answer of `false` cancels the drop and changes
  nothing. A copy never asks, and neither does a move from another application, because that application deletes its
  originals once the drop reports a move. A host that offers "do not ask again" keeps the choice in its settings and
  answers `true` without showing the question.
- **Cut, copy and paste go through the clipboard of the system.** `FileClipboardService` puts the paths on the
  `IFileClipboard` of the window package, marked to move for a cut. A paste moves or copies them into the folder of the
  focused item through the same `FileOperationService` call as a drop, so the conflict question, the participants and
  the undo apply, and a paste of cut files empties the clipboard once they moved. Files that a file manager put there
  paste as a copy, or as a move when it cut them. The cut flag travels in the format of the system, and a system with
  none, such as macOS, hands a cut back as a copy, so the service remembers its own cut.
- **A document store joins through a participant.** `IFileOperationParticipant` sees each step before and after it
  runs and can refuse it, so an editor host keeps open documents in step with a rename and keeps unsaved ones from a delete,
  without this package knowing the store. The package `Nickelony.CodeKit.Documents.Views.TreeList` does that for a host with
  a document store: `DocumentWritableFileTreeFileSystem` moves and deletes the file of an open document through the view
  coordinator, so the document is re-keyed and its views follow or close, and `DocumentFileOperationParticipant` refuses
  a delete that would lose unsaved text, edits that a view has not published included. A host reacts to a create, a move
  and a delete through the `DocumentFileOperationHooks` it gives the participant.
- **A delete goes to the trash when the service has one.** `DeleteAsync` hands each item to the `IFileTrash` that the
  service was given, and `DeletePermanentlyAsync` deletes for good. `FolderFileTrash` keeps the items in a folder, one
  subfolder for each delete, which should lie outside the folder the tree shows. The recycle bin of a system needs native
  code for each system to restore an item, so the package leaves it to a host that implements `IFileTrash` over it. A
  participant sees a trashed delete as a `Delete` step with `ToTrash` set, and its undo as a `Restore` step.
- **Undo reverts what ran.** The service records the inverse steps of a creation, a rename, a move, a copy and a delete
  into the trash. A permanent delete and a move that overwrites empty the history instead, because an undo of an older
  entry would act on a state that is gone. The undo of a copy deletes the copy, so the service refuses it, and drops the
  entry, once a file of the copy was edited or a file was added to it. The undo of a trashed delete is refused, and the
  entry dropped, once the trash lost the item or the name or the folder above it is taken or gone.

A drop on the tree follows the zones of a sorted tree: a folder takes the items, a file passes them to its folder, and
empty space means the root. A drag inside the tree moves, files from the system copy, and Control turns a move into a copy.

## Windows

`Nickelony.Toolkit.TreeList.Wpf` and `Nickelony.Toolkit.TreeList.Avalonia` show a controller as a `TreeListView` from one
shared source, so both answer the same way. The view is a lookless control that a host places like any element.

- **The view draws only its viewport.** A few row elements are reused for whichever rows are on screen, every row has the
  same height, and a list of a million rows realizes as many elements as a list of a hundred.
- **Icons are text.** `IconGlyphs` maps the icon key of a row to the string that the view draws, such as an emoji or a
  glyph of an icon font.
- **The look is a theme.** `TreeListView` and `TreeListRowElement` are lookless controls, and the package ships their
  Light, Dark and high-contrast themes. The [theming guide](ThemingGuide.md) says what a host includes, how it selects a
  variant and how it overrides a key of `TreeListResourceKeys`. `RowHeight` and `IndentWidth` are properties of the view,
  and a host restyles the rows with a style or a template of `TreeListRowElement`.
- **The drop indicator and the drag preview are the controls of the drag and drop package.** The view places a `DropLine`,
  a `DropHighlight` and a `DropHint` on its canvas, and `DragPreviewPresenter` shows a `DragPreview` that follows the
  pointer. Their keys are `DragDropResourceKeys`, so a host overrides them as the [theming guide](ThemingGuide.md) says,
  and the same look serves any other control that takes a drop. An Avalonia host includes the theme of
  `Nickelony.Toolkit.DragDrop.Avalonia` beside the one of the list.
- **The rename box sits over the label.** F2, a menu command or `BeginRename` opens it with the stem selected, Enter commits,
  Escape cancels, and losing the focus commits or cancels. An issue shows below the box in the color of its severity.
- **Assistive technology reads the list as a tree.** The rows on screen are tree items with their name, selection and
  expand state, and with the actions to select, expand and collapse them; the list offers the selection pattern, and
  a row that is no item or that the list does not show is no part of what a client reads. Neither toolkit has a UI
  Automation property for the level of a tree item, so the peers nest as the rows do: the peer of a row is a child of
  the peer of the nearest row on screen above it with a smaller depth, and a screen reader derives the level from
  that nesting. A row whose parent has scrolled out of view stays directly under the list. The WPF list tells
  assistive technology that the focused row has the focus while the list has it. Avalonia names the control that holds
  the input focus as the focused element and lets no peer take that place, so its list keeps the focus and announces
  the change of selection of a row.
- **The filter box sits in the top right corner.** Control+F (Command+F on macOS in Avalonia) opens it, typing
  filters the rows, Enter hands the focus back to the list, and Escape closes it. The arrow and page keys still move
  through the rows it keeps.
- **An input method composition is left alone.** While an input method editor composes text in the box, the view
  validates nothing and passes Enter, Escape and F2 on to the editor, so the unfinished text neither commits nor
  cancels the rename. The name is validated once the composition ends.
- **The clipboard is a class beside the view.** The view maps Control+X, C and V to the clipboard keys of the
  controller (Command on macOS in Avalonia), and `TreeListFileClipboard` reads and fills the clipboard of the system for
  files, with the cut flag in the format that a Windows file manager writes, and on Linux in the formats that GNOME and
  KDE file managers write.
- **A drag starts past the system threshold.** The view asks the coordinator for the drag request, starts the drag of the
  system with `SystemDrag` of the drag and drop package of its engine, with the descriptor, the file paths and the text,
  and reports the effect the system returned. WPF runs the drag as a modal call, Avalonia awaits it.
- **A drop is read from the data of the system.** `SystemDrag` reads the descriptor, the files and the text into a
  `DropInput`, the view lets the coordinator decide, and hands back one effect. A frame timer calls `Tick` while a drag is over the view, which expands a hovered
  folder and scrolls near the edges.
- **The preview follows the pointer where the system tells where it is.** The system owns the pointer during a drag, so
  the `DragPreviewPresenter` of the drag and drop package of the engine reads the position of the pointer on a timer: the cursor position on Windows, the Quartz event location on
  macOS, and `XQueryPointer` under X11. The preview is a small window of its own there, so it leaves the window of the list
  and follows the pointer over any other window of the application and over other applications. Under XWayland the
  X server knows the pointer only over a window of X11, so the preview stops at the edge of those windows.
- **Native Wayland tells a client the pointer only over its own windows.** It lets an application place no window, so
  the Avalonia view draws the preview as a layer inside the window of the list, which follows the pointer there and
  nowhere else, and the drop indicator and its text carry the feedback over another window and another application.

The WPF and Avalonia [samples](https://github.com/Nickelony/Toolkit/blob/main/samples/README.md) show the explorer
over a real folder, with nested creation, inline rename, undo and a conflict question, and two lists of different item
types that copy items between them.

## Undo

`UndoHistory` keeps the operations that the user can undo and redo, newest first. An operation is an `IUndoEntry`
with a label, a check whether it can be undone now, and the two directions. Recording clears the redo list, and the
history drops its oldest entries beyond `MaxDepth`. An operation that cannot be reverted calls `RecordBarrier`, which
empties both lists, because an undo of an older entry would act on a state that is gone.
