# Tree list guide

`Nickelony.Toolkit.TreeList` models a tree or a list of items of any type: the rows that the expanded items flatten
into, the expand state, the selection, the keyboard, the inline rename, and the decisions of drag and drop between
trees, windows and the operating system. It draws nothing and references no UI framework, so a window package shows
it and a test drives it. This guide owns the source contract, the controller, the drag-and-drop model and how the file
operations undo.

## Example

```csharp
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.TreeList;

Item[] roots = [new("src", [new("main.cs", [])]), new("README.md", [])];

var source = new DelegateTreeListSource<Item, string>(item => item.Name, () => roots, item => item.Children);

// A console application has no UI thread, so it passes a dispatcher; a window omits it.
using var dispatcher = new DedicatedThreadDispatcher();

using var controller = new TreeListController<Item, string>(
    source,
    new TreeListControllerHooks<Item> { DescribeItem = item => new TreeListItemDescriptor(item.Name) },
    dispatcher: dispatcher);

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
  that finished a file operation. The controller applies it on the thread that owns it: the thread of the
  `IUiDispatcher` it was given, or, without one, the creating thread, whose single-threaded synchronization context the
  constructor takes and whose lack of one it reports with an `InvalidOperationException`. A host without a UI thread,
  such as a console application, passes a `DedicatedThreadDispatcher`.
- **A late answer is dropped.** A load that a newer reload superseded changes no row.

`DelegateTreeListSource<TItem, TKey>` is a source over delegates for data in memory. The host reports each change of
its data through `RaiseItemsChanged`.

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
  matches the text, and their ancestors, which show expanded. The filter is a view of the rows and
  reads no expand state, so `ClearFilter` shows the tree and the selection as they were. A focus that the filter
  moved to the first match goes back to the row it left, and a focus that the user moved to a row inside a collapsed
  folder opens the folders above it. Selected rows that the filter hides are not counted and not carried by a delete
  or a drag. The filter looks into the children that the
  source holds in memory and the folders that were opened. A source that lists on demand and implements
  `ITreeListFilterSource` reaches the rest: the controller asks it for the matches each time the text or the mode
  changes and loads the folders above each one without expanding them, so the rows appear as the loads finish. A new
  item clears the filter, and `TreeListKeyKind.Filter` opens the box.
- **The mode says how a label matches.** `SetFilterMode` takes `TreeListFilterMode.Substring`, the default, which keeps
  a label that holds the text ignoring case, or `Fuzzy`, which keeps a label that holds the characters of the text in
  order, as the quick open of an editor matches a name. A `TreeListFilterMatcher` is the one rule: the rows use it, a
  source that ranks its names uses it with a `TreeListFilterQuery`, and `TreeListRow.MatchRanges` carries the characters
  that matched, which a window draws bold. A row kept only for a match below it has no range.
- **A decoration marks a row without changing the item.** A `TreeListDecoration` gives a row a kind, such as
  `Dimmed`, a short badge and a tooltip, and says whether the folders above show its kind. The descriptor of an item
  can carry one, and an `ITreeListDecorationSource<TKey>` that the controller takes supplies one for a key, so a
  package that knows only paths decorates a file tree. The decoration of the source replaces the one of the item, and a
  change of the source repaints the rows and reloads no folder. The
  [file tree filtering design](FileTreeFilteringDesign.md#4-the-row-decoration) says how a version control source
  plugs in.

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

The policy, the hub, the effects and the coordinators that a tree list drags with belong to `Nickelony.Toolkit.DragAndDrop`,
and the [drag and drop guide](DragAndDropGuide.md) owns them: a tree list and a list box exchange items when one hub
reaches both. A `TreeListDragCoordinator<TItem, TKey>` builds the coordinators for one tree over its controller and its
zones, and the window package of a toolkit feeds it with the pointer. The tree list keeps what only a tree has.

- **The zones are values, not flags.** The coordinator turns the pointer position over a row into a `DropPosition`
  with a `DropPlacementKind`. A reorderable tree splits a leaf at half its height and a container at a quarter and three
  quarters, and an expanded container turns its lower band into a first-child drop. A sorted tree, such as a file
  tree, accepts only a drop inside a container, and a drop on a leaf goes to its parent.
- **A reorderable tree takes the level of a drop from the pointer.** The view reports the indent column the pointer
  is in as `DropHit.PointerLevel`. A drop below the last child of a nested container lands after that container,
  beside it, when the pointer is that far left, and after the child when it is not. The pointer reaches no further
  out than the outermost container the row ends, and `DropPosition.Level` carries the result.
- **The tree refuses a drop on a dragged row or below one** before it asks the policy, because it knows the ancestry of
  its rows through the controller.
- **Hovering expands.** A decision with `ExpandsTarget` expands the hovered container after
  `AutoExpandDelay`; the view calls `Tick` from the frame timer that also scrolls the list, with the step that
  `State.AutoScrollStep` carries.
- **A press on a selected row of a selection waits for the release,** with the Control key as with none, so a drag of
  the selection keeps every row.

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
  tree drops it, and a tree that never filters never reads it. A search returns the best matches, at most
  `FileTreeSourceOptions.MaxFilterMatches` of them because the controller loads the folders above each match: the names
  that start with the text first in the substring mode, and the highest scores first in the fuzzy mode. The path filter
  and the ignore rules apply to the index as they do to the rows, and a match that is a nested file comes with its parent
  file.
- **A filter of the host decides what shows.** `FileTreeSourceOptions.EntryFilter` takes a `FileTreeEntryFilter`, which shows,
  dims or hides each entry by its path, name, kind and attributes after the globs and the ignore rules. A hidden folder is
  not entered, and a dimmed entry, with everything below a dimmed folder, is a row with the `Dimmed` decoration. A call of
  `Invalidate` reads the top level again and invalidates each folder that was listed, so the controller reloads the open
  folders in place and keeps their expand state, selection and focus; a folder that was hidden expands again when it
  shows again. The [file tree filtering design](FileTreeFilteringDesign.md) gives the reasons.
- **The watcher is optional and its echo is ignored.** `StartWatching` reloads the folders that changed outside the
  tree. The tree's own operations reload their folders at once through `Follow` and are remembered for a moment, one
  creation or deletion each, so the watcher's first report of the same change reloads nothing and a later change of the
  same path does. A moved or renamed item keeps its expanded and selected items below it, because `Follow` reports the
  move as a `Replaced` change with a key map before it reloads. A watcher that fails while it runs is replaced after a short pause, the whole tree reloads because
  the failed watcher dropped its changes, and `FileWatchFailed` is raised.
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
  into the trash as an entry of its `UndoHistory`. A permanent delete and a move that overwrites record a barrier
  instead, because an undo of an older entry would act on a state that is gone. The undo of a copy deletes the copy, so
  the entry blocks it once a file of the copy was edited or a file was added to it. The undo of a trashed delete is
  blocked while the name or the folder above it is taken or gone, and obsolete, so the history drops the entry, once the
  trash lost the item.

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
  pointer. Their keys are `DragAndDropResourceKeys`, so a host overrides them as the [theming guide](ThemingGuide.md) says,
  and the same look serves any other control that takes a drop. An Avalonia host includes the theme of
  `Nickelony.Toolkit.DragAndDrop.Avalonia` beside the one of the list.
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
- **The filter box takes a band above the rows.** The band sits at the right and exists only while the box is open, so
  no row hides behind it however narrow the list is. Control+F (Command+F on macOS in Avalonia) opens the box, typing
  filters the rows, Enter hands the focus back to the list, and Escape closes it. The arrow and page keys still move
  through the rows it keeps.
- **A row shows its decoration and its matched characters.** The matched characters of the label are bold, in the
  substring and in the fuzzy mode, and a compact row shows the part of the range that lies over each segment. The kind of
  the decoration of a row is a state of `TreeListRowElement`, the property `DecorationKind` in WPF and a pseudo-class such
  as `:dimmed` in Avalonia, and its text color is a key of its own, `TreeListRowElementForegroundDimmed` for a dimmed
  row. The badge shows in the part `PART_Badge` at the right edge, a template that lacks the part shows none, and the
  tooltip of the decoration follows the tooltip of the item on a line of its own.
- **An input method composition is left alone.** While an input method editor composes text in the box, the view
  validates nothing and passes Enter, Escape and F2 on to the editor, so the unfinished text neither commits nor
  cancels the rename. The name is validated once the composition ends.
- **The clipboard is a class beside the view.** The view maps Control+X, C and V to the clipboard keys of the
  controller (Command on macOS in Avalonia), and `TreeListFileClipboard` reads and fills the clipboard of the system for
  files, with the cut flag in the format that a Windows file manager writes, and on Linux in the formats that GNOME and
  KDE file managers write.
- **The view hands the drag to the engine package.** It asks the coordinator for the drag request, starts the drag of the
  system and reads each drop with `SystemDrag`, shows the preview with `DragPreviewPresenter`, and calls `Tick` from a
  frame timer while a drag is over it, which expands a hovered folder and scrolls near the edges. The
  [drag and drop guide](DragAndDropGuide.md#the-system-drag-and-the-preview) owns the calls and the preview.

The WPF and Avalonia [samples](https://github.com/Nickelony/Toolkit/blob/main/samples/README.md) show the explorer
over a real folder, with nested creation, inline rename, undo and a conflict question, and two lists of different item
types that copy items between them.

## Undo

`FileOperationService.History` is an `UndoHistory` of [`Nickelony.Toolkit.Undo`](UndoGuide.md), the one history type
of the toolkit. A host passes the history of its tracker to the service, so the operations of the tree undo in the
order of the typing and the commands around them, and a service built without one creates its own. The service
records each operation in the group that is open in the calling flow, so an operation that a command runs is a part
of the step of that command.

An undo or a redo of an operation ends in one of three ways that the [undo guide](UndoGuide.md#barriers-and-failures)
describes: a run that was canceled before its first step is `Canceled`, one whose first step was refused or failed is
`Refused` and keeps the entry, and one that stopped after a step is `Failed` and sets a barrier, because the disk was
changed halfway. The [undo history design](UndoHistoryDesign.md) records the reasons.
