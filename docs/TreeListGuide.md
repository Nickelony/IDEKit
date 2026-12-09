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
  the selection and the current row are kept by key. The source supplies the `KeyComparer`, so a file source compares paths
  by the rules of its volume.
- **Children arrive without waiting or with it.** `TryGetChildren` answers from memory, and `GetChildrenAsync` loads
  what is not at hand while the row shows a loading row. A load runs on a thread that the source chooses, and its
  continuation resumes on the context of the thread that called `ExpandAsync`. A load that fails shows an error row and
  reports the exception to the `reportFault` callback of the controller, and collapsing and expanding the item tries again.
- **The members that load take a token.** `ExpandAsync`, `ExpandSubtreeAsync` (which reads every folder below the item),
  `RevealAsync`, `BeginCreateAsync` and `BeginCreateInRootAsync` end with an `OperationCanceledException` when the token
  is canceled, and the token reaches the source of each load that the call started. The nodes that loaded stay, and an
  item whose load the call canceled collapses, so the next expand loads it again. A call that waited for that load
  expands the item again and ends with its children shown. A call that started a load ends once the source observes
  the token, so a source that ignores it keeps the call waiting. Disposing the controller ends every load.
- **`RevealAsync` has two forms, and `SelectKeys` does not wait.** `RevealAsync(key)` reads the ancestors from a source
  that implements `ITreeListAncestorSource`, expands them, selects the item and ends with the index of its row; it throws
  `InvalidOperationException` for a source that names no ancestors. `RevealAsync(ancestorKeys, key)` takes the ancestors from
  the caller, such as the outline tree of a host that supplies its own. `SelectKeys` starts the same reveal for a key that
  has no row and returns at once, so a caller that needs the end of it awaits `RevealAsync`.
- **A change names a key.** Its `TreeListChangeKind` says what happened: `Invalidated` reloads the children of one item,
  `Reset` reloads the roots, and `Replaced` gives an item a new key, as a rename does, so its expand state, selection and
  current row follow.
- **A key map moves the state below a renamed item.** A source whose keys below the item change with it, such as paths,
  passes a key map, so the state of the items below follows too. The controller keeps the state of every key that survives
  a reload and moves a current row whose item vanished to the nearest row.
- **A change from another thread is handed over.** A source may raise a change on any thread, such as the pool thread
  that finished a file operation. The controller applies it on the thread that owns it: the thread of the
  `IUiDispatcher` it was given, or the creating thread.
- **A host without a UI thread passes a dispatcher.** Without one, the constructor takes the single-threaded synchronization
  context of the creating thread, and throws an `InvalidOperationException` when that thread has none. A console application,
  for example, passes a `DedicatedThreadDispatcher`.
- **A late answer is dropped.** A load that a newer reload superseded changes no row.
- **A change of the source raises `StateChanged` once.** A `Reset` that reloads and expands hundreds of folders whose
  children the source holds in memory reports one change of the rows after the last of them.
- **Folders that load on demand are published together.** The answer of a load that other loads still wait on is
  published when the last of them answers, or after 50 milliseconds, whichever comes first, so a `Reset` of a
  `FileTreeSource` that expands 500 folders raises `StateChanged` a few times and not 500. A lone load is published
  as soon as it answers, and a load whose folder, or a folder above it, was collapsed, or that was reloaded or dropped, no longer holds the others back. A read of the rows between two publishes already sees every answer, so a view acts on the row it drew
  under a pointer, which it finds again through `ITreeListController.FindRowIndex`, and not on the row of the live list at that index. A point
  in the window past the drawn rows is empty space, the actions of a row peer find their row by key, and a press on a
  loading row that moved with its folder follows the folder, and one that left does nothing. A press that waits for its
  release completes on the item it began on.

`DelegateTreeListSource<TItem, TKey>` is a source over delegates for data in memory. The host reports each change of
its data through `RaiseItemsChanged`.

## Rows, selection and keys

`GetRows(start, count)` returns the rows of a viewport, and the controller finds the row at an index, the index of
a key and the effect of an expand on the row count in logarithmic time per level, so a folder with a hundred
thousand children costs one splice and no rebuild.

- **Selection follows the mode of `TreeListControllerOptions`.** A `TreeListSelectionMode` allows no selection, one row, or
  an extended selection that toggles a row with Control and extends from the anchor with Shift, over the visible rows.
  Collapsing an item drops the selection below it.
- **The options hold the texts that a host translates.** They hold the texts of the loading and error rows and the
  screen-reader names of the list and the filter box.
- **A press on one of several selected rows waits.** `BeginPress` keeps the selection until the release, because the
  press may start a drag of all of them, and the copy key of `DragOptions` turns that drag into a copy. `CompletePress` then
  selects the row alone, or, for a Control press, toggles it. A press with Shift extends the range at once.
- **The keyboard model is a method.** `HandleKey` takes a `TreeListKeyKind` and answers whether the controller used it.
  Arrows, page and edge keys move the current row, Shift extends the selection, and Control moves the current row alone.
- **Other keys act on the rows and the text.** Left and right collapse, expand and walk the levels, Enter and Delete raise
  `ItemsActivated` and `DeleteRequested`, and F2 begins the rename. The cut, copy and paste keys raise `ClipboardRequested`,
  which a controller with no subscriber leaves unused. `HandleTextInput` jumps to the next row whose label starts with the
  typed text, and a pause ends the text.
- **The view scrolls to a current row that moved, not to one that shifted.** A new current row scrolls into view. A current row
  whose index changed because rows came or went above it, as when a folder expands, is the same row, so the view stays.
- **Delete and drag carry the roots of the selection.** `GetSelectedRoots` leaves out an item whose ancestor is
  selected too.
- **A filter keeps the rows that match and the rows above them.** `SetFilterText` keeps the items whose label
  matches the text, and their ancestors, which show expanded. The filter is a view of the rows and reads no expand
  state, so `ClearFilter` shows the tree and the selection as they were. A new item clears the filter, and
  `TreeListKeyKind.Filter` opens the box.
- **A filter moves the current row and skips the rows it hides.** A current row that the filter moved to the first match goes back to
  the row it left, and a current row that the user moved to a row inside a collapsed folder opens the folders above it. Selected
  rows that the filter hides are not counted and not carried by a delete or a drag.
- **A filter looks into the folders that the source holds.** The filter looks into the children that the source holds in
  memory and the folders that were opened. A source that lists on demand and implements `ITreeListFilterSource` reaches
  the rest: the controller asks it for the matches each time the text or the mode changes and loads the folders above each
  one without expanding them, so the rows appear as the loads finish.
- **A longer text reads fewer labels.** A text that extends the one before it in the same mode matches a subset of its rows,
  so the controller reads the labels of those rows only. A fuzzy text narrows only from an earlier text that has a
  piece, meaning a character other than whitespace, `*` and the ellipsis, and holds no quote, because the matcher
  drops those characters and loosens a quoted run when the text continues. Shortening the text, changing the mode,
  closing the filter, changing the tree or a walk that threw walks the tree again. A label that changes without a
  change that the source reports is read again only for the rows that matched.
- **The mode says how a label matches.** `SetFilterMode` takes `TreeListFilterMode.Substring`, the default, which keeps a label
  that holds the text ignoring case, or `Fuzzy`, which keeps a label that holds the characters of the text in order, as the
  quick open of an editor matches a name.
- **One matcher decides every match.** A `TreeListFilterMatcher` is the one rule: the rows use it, and a
  source that ranks its names uses it with a `TreeListFilterQuery`. `TreeListRow.MatchRanges` carries the
  characters that matched, which the tree list draws bold, and a row kept only for a match below it has no
  range.
- **A decoration marks a row without changing the item.** A `TreeListDecoration` gives a row a kind, such as
  `Dimmed`, a short badge and a tooltip, and says whether the folders above show its kind. The descriptor of an item
  can carry one, and an `ITreeListDecorationSource<TKey>` that the controller takes supplies one for a key, so a
  package that knows only paths decorates a file tree. A burst of `DecorationsChanged`, such as one for each item
  whose status changed, raises `StateChanged` once, after the turn that raised it, and a read of the rows sees the new
  decorations at once.
- **A decoration of the source replaces the one of the item.** A change of the source repaints the rows and reloads no
  folder. The [file tree filtering design](FileTreeFilteringDesign.md#4-the-row-decoration) says how a version control
  source plugs in.

## Editing

An `ITreeListEditPolicy<TItem, TKey>` makes a tree editable. `BeginRename` opens the box on the current row, and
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
- **The hover ends with the drag, and not on a leave between rows.** The system tells the view a leave for
  each child of the tree that the pointer passes, and the enter of the next child follows it, so the view ends
  the hover (the indicator, the hint and the timers) only when no over or drop reached it by the time the
  pending input is in. A drag that ends in a release that the tree refuses, such as a file dropped in the
  folder it is in, delivers no leave and no drop, so the view also ends the hover when a drag that it started
  ends, and when it is disposed. A custom `ITreeListDragCoordinator` therefore gets `HandleDragLeave` later
  than the system's leave, never between two children of the tree, at the end of every drag that the view
  started even if the pointer never entered the tree, and once more after a drop on the tree, so it makes the
  call idempotent.
- **Hovering expands.** A decision with `ExpandTarget` expands the hovered container after
  `AutoExpandDelay`; the view calls `Tick` from the frame timer that also scrolls the list, with the step that
  `State.AutoScrollStep` carries.

## Files

`Nickelony.Toolkit.TreeList.Files` is the file explorer built from these parts. A `FileTreeSource` lists a root folder on
demand and a `FileTreePolicy` supplies the rules, so a controller over both is a working explorer.

- **The source reads a folder on a pool thread when it expands.** A large or slow folder shows a loading row meanwhile. The
  root listing is read on the thread that asks for the roots, unless `ShowRoot` is set.
- **The source orders and keys its items.** Folders come before files, both ordered by name, and the key of an item is its
  path, compared by the rules of the platform. `FileTreeSourceOptions` filters entries with `ExcludeGlobs` and, with
  `HonorGitIgnore`, the `.gitignore` files of the root, and can show the root as one item. The source builds the
  `PathGlobFilter` and the `GitIgnoreFilter` from its own root folder, file system and `PathComparison`.
- **The ignore rules are read again on refresh.** The source builds a new `GitIgnoreFilter` on `Refresh` and when a
  watcher batch names a `.gitignore` file, because a filter caches the rules it read.
- **Compact folders fold a chain.** A folder that holds exactly one folder shows with it as one row, `src/main/java`,
  keyed by the deepest folder. A drop on one segment of the row goes to the folder of that segment, a rename edits the
  name of the deepest folder, and a new sibling splits the row on the next reload.
- **Nesting puts a generated file under its source.** `FileTreeSourceOptions.Nesting` takes a `FileNestingPolicy`,
  whose [rules](FileOperationsGuide.md#nested-files) say that `Counter.razor.cs` goes under `Counter.razor`. The nested
  files are the child rows of the file item and come with the listing of its folder, so they need no read of their own.
  `GetAncestorKeys` ends with the file that a nested file goes under, which takes a read of its folder.
- **A nested file moves with its source.** Pass the same policy to the `FileOperationService`, and a rename of the parent
  renames the nested files with it. A move, a copy and a delete act on the rows selected, so a host that wants the nested
  files along selects them too.
- **The filter reaches the whole folder.** `FileTreeSource` implements `ITreeListFilterSource`, so a filter text finds a
  name in a folder that no row opened. The first search reads every folder below the root into an index, on a pool
  thread, and the reloads of folders, the tree's own and the watcher's, keep the index current. `Refresh` of the whole tree
  drops it, and a tree that never filters never reads it.
- **A search returns the best matches only.** A search returns at most `FileTreeSourceOptions.MaxFilterMatches` matches,
  because the controller loads the folders above each match. The names that start with the text come first in the substring
  mode, and the highest scores come first in the fuzzy mode. The path filter and the ignore rules apply to the index as they do
  to the rows, and a match that is a nested file comes with its parent file.
- **A filter of the host decides what shows.** `FileTreeSourceOptions.EntryFilter` takes a `FileTreeEntryFilter`, which shows,
  dims or hides each entry by its path, name, kind and attributes after the globs and the ignore rules. A hidden folder is
  not entered, and a dimmed entry, with everything below a dimmed folder, is a row with the `Dimmed` decoration. The same
  filter can serve the file list of `Nickelony.Toolkit.QuickPick.Files`.
- **A call of `Invalidate` reloads the open folders in place.** It reads the top level again and invalidates each folder that
  was listed, so the controller reloads the open folders in place and keeps their expand state, selection and current row; a folder
  that was hidden expands again when it shows again. The [file tree filtering design](FileTreeFilteringDesign.md) gives the
  reasons.
- **The watcher is optional and its echo is ignored.** `StartWatching` reloads the folders that changed outside the
  tree. The tree's own operations reload their folders at once through `Follow` and are remembered for a moment, one
  creation or deletion each, so the watcher's first report of the same change reloads nothing and a later change of the
  same path does.
- **A move keeps the state below the moved item.** A moved or renamed item keeps its expanded and selected items below it,
  because `Follow` reports the move as a `Replaced` change with a key map before it reloads. A host that reports its own
  operations through `HandleFoldersChanged` gives the source no moves, so a moved item reloads as a deletion and a creation
  and loses its expand state and selection.
- **A failed watcher is replaced, within a budget.** A watcher that fails while it runs is replaced after a short pause,
  at most three times within a minute. The whole tree reloads, because the failed watcher dropped its changes, and
  `FileWatchFailed` is raised with a `FileWatchFailedEventArgs` that carries the `RestartOutcome` of the replacement,
  which is `null` when the budget ran out. The event is raised only after `StartWatching`. A host that gets anything but
  `Started` or `AlreadyRunning` finds the tree without live updates until it calls `StartWatching` again.
- **The operations are the `FileOperationService` of [`Nickelony.Toolkit.FileOperations`](FileOperationsGuide.md).** A
  creation, a rename, a move, a copy and a delete are planned before they run, checked by the naming rules of a file
  system, settled once for the conflicts and recorded for undo.
- **The policy maps a plan to the edit box and a drop.** `FileTreePolicy` maps a refusal of the plan to the `TreeListEditIssue`
  of the edit box, and the effect of a drop to a `FileTransferMode`. The check of a name typed in the box runs on every key, so
  the policy reads each folder once for a few seconds, and the operation plans again against the disk.
- **A move can ask first.** `FileTreePolicy.ConfirmMoveAsync` receives the items and the folder of a drag that would move
  them, once for each drop and before the conflict question, and an answer of `false` cancels the drop and changes
  nothing. A copy never asks, and neither does a move from another application, because that application deletes its
  originals once the drop reports a move. A host that offers "do not ask again" keeps the choice in its settings and
  answers `true` without showing the question.
- **A paste of cut files can ask too.** `FileClipboardService.ConfirmMoveAsync` has the type of the question above and is
  asked once before a paste that moves, for a cut of this tree and of another application alike, on the thread that called
  `PasteAsync`. An answer of `false` ends the paste with a canceled `FileOperationResult`, changes nothing and leaves the cut
  on the clipboard. A copy never asks. A host that asks for both sets the same delegate on the policy and on the service.
- **A rename can ask first.** `FileTreePolicy.ConfirmRenameAsync` receives a `FileRenameRequest` with the `FilePath` and the
  typed `NewName` of a rename, once for each commit, after the name passed the check and before the rename runs. An answer
  of `false` rejects the commit with the `OperationCanceled` message of the service, so the edit box stays open and nothing
  changes. A creation never asks.
- **Cut, copy and paste go through the clipboard of the system.** `FileClipboardService` puts the paths on the
  `IFileClipboard` of the window package, marked to move for a cut. A paste moves or copies them into the folder of the
  current item through the same `FileOperationService` call as a drop, so the conflict question, the participants and
  the undo apply. A paste of cut files empties the clipboard once they moved.
- **Files from a file manager paste as a copy, or as a move when it cut them.** The cut flag travels in the format of the
  system, and a system with none, such as macOS, hands a cut back as a copy, so the service remembers its own cut.
- **A document store joins through a participant.** `Nickelony.CodeKit.Documents.Views.FileOperations` keeps the open
  documents in step with a rename or a move in the explorer, closes them after a delete, and refuses a delete that
  would lose unsaved text; the [file operations guide](FileOperationsGuide.md#participants) describes the participant.
- **A delete goes to the trash when the service has one, and undo reverts what ran.** The
  [file operations guide](FileOperationsGuide.md#the-trash) owns the trash, and its
  [undo section](FileOperationsGuide.md#undo) owns what an undo refuses. A folder for the trash should lie outside the
  folder the tree shows.

A drop on the tree follows the zones of a sorted tree: a folder takes the items, a file passes them to its folder, and
empty space means the root. A drag inside the tree moves, files from the system copy, and Control turns a move into a copy.

## Windows

`Nickelony.Toolkit.TreeList.Wpf` and `Nickelony.Toolkit.TreeList.Avalonia` show a controller as a `TreeListView` from one
shared source, so both answer the same way. The view is a lookless control that a host places like any element.

- **The view draws only its viewport.** A few row elements are reused for whichever rows are on screen, every row has the
  same height, and a list of a million rows realizes as many elements as a list of a hundred.
- **Icons are text, or what the host creates.** `GetIconGlyph` maps the icon key of a row to the string that the view
  draws, such as an emoji or a glyph of an icon font. `IconFactory` takes the whole `TreeListRow` and returns the
  content of the icon: an `ImageSource` (WPF) or an `IImage` (Avalonia), which the default template draws at its own
  size up to the width of the icon column, or an element. A row where the factory returns `null` shows
  `GetIconGlyph`. The view asks when a row comes into view and when a row on screen changes its key, kind, expansion or
  icon key, so scrolling asks only for the rows that arrive. A host caches one frozen image for each icon key, and it may
  cache an element for each row key (`TreeListRow.Key`), never for each icon key, because two visible folders share an
  icon key and an element has one place. The view takes an element out of a place before another place shows it.
  Setting `IconFactory` or `GetIconGlyph` asks again for every visible row.
- **The look is a theme.** `TreeListView` and `TreeListRowElement` are lookless controls, and the package
  ships their Light, Dark and high-contrast themes. The [theming guide](ThemingGuide.md) says what a host
  includes, how it selects a variant and how it overrides a key of `TreeListResourceKeys`. `RowHeight` and
  `IndentWidth` are properties of the view, and a host restyles the rows with a style or a template of
  `TreeListRowElement`. `TreeListRowElementExpanderFontSize` sizes the place of the chevron that expands a
  row, which always takes the font size of the list, as the rows do, until a host sets the key, so a style
  that sets the font of `TreeListRowElement` alone does not change the place. The list resolves the size when
  it refreshes, and it refreshes when the key or its `FontSize` changes, whether the key comes from the list,
  an ancestor or the application, and whether the size is its own or inherited. The place of 16 grows to that
  size so that a larger chevron is not clipped (the hit area, the drop line and the rename box move with it),
  and a host that marks rows read-only without wanting them slanted sets `TreeListRowElementReadOnlyFontStyle`
  to normal.
- **The expander is one stroked chevron.** `TreeListRowElementExpanderGeometry` is the geometry of the
  chevron, a `Geometry` drawn in a box of 8 by 8: it points right (`M 2,1 L 6,4 L 2,7` in the default theme, a
  `StreamGeometry` in Avalonia and a `PathGeometry` in WPF) and is stroked 1.4 wide with round caps and joins
  in the muted foreground of the row (`TreeListRowElementMutedForeground`, or the selected foreground while
  the selection is active). The row centers the box in its place `PART_Expander` and turns it a quarter around
  its center (4,4) while the row is expanded, so a geometry that is centered at 4,4 stays centered in both
  states. A host that maps the key to its own chevron in the same box, as the DarkUI themes map it to their
  `ChevronRight`, gets the same colors and the same turn; a geometry that does not fit the box needs a
  retemplated row, and one that is wider than the place needs `TreeListRowElementExpanderFontSize`. A row that
  cannot expand shows no chevron and keeps its place, and an older template whose `PART_Expander` is a text
  block keeps the place and shows no chevron.
- **A row shows no hover until a host sets its key.** `TreeListRowElementBackgroundHover` is a brush that the row paints
  over its background while the pointer is over it and it is not selected. It defaults to transparent, so the list looks as
  it did before the key existed, and a host that wants the hover sets a translucent brush in either engine.
- **The selection of the rename box and the filter box has keys.** `TreeListViewEditSelectionForeground` is
  the color of the selected text (`SelectionForegroundBrush` in Avalonia) and no theme defines it, so the
  boxes look as they did before the key existed. Avalonia draws the selection under the text, so a host that
  maps an opaque selection color sets this key to a color that reads on it. WPF draws the selection over the
  text and ignores `SelectionTextBrush` unless the application turns off
  `Switch.System.Windows.Controls.Text.UseAdornerForTextboxSelectionRendering`, so a WPF selection has to be
  translucent: `TreeListViewEditSelectionBrush` is the fill, and `TreeListViewEditSelectionOpacity` (WPF only,
  1 by default because the default themes put the translucency in the brush) is its opacity. A WPF host that
  maps an opaque color sets the opacity to about 0.4.
- **The drop indicator and the drag preview are the controls of the drag and drop package.** The view places a
  `DropLine`, a `DropHighlight` and a `DropHint` on its canvas, and `DragPreviewPresenter` shows a
  `DragPreview` that follows the pointer. Their keys are `DragAndDropResourceKeys`, so a host overrides them
  as the [theming guide](ThemingGuide.md) says, and the same look serves any other control that takes a drop.
  An Avalonia host includes the theme of `Nickelony.Toolkit.DragAndDrop.Avalonia` beside the one of the list.
  The hint sits 16 to the right of the pointer and 18 below it. While a drag shows a preview, whichever
  control started it, the hint sits 18 below the pointer plus the height of the preview
  (`DragPreviewPresenter.ShownHeight`), directly under the preview, and a hint that does not fit below the
  pointer there goes above the pointer, where no preview stands.
- **The rename box sits over the label.** F2, a menu command or `BeginRename` opens it with the stem selected, Enter commits,
  Escape cancels, and losing the focus commits or cancels. An issue shows below the box in the color of its severity.
  The same box names a new item, which opens over the row of the new item. The text of the box starts where the label
  text of a row starts, as in the explorer of VS Code: a row leaves 4 between its icon and its label, the box reads the
  distance from its own left edge to its first character (its border, its padding and any inset of the template of
  the host), and starts that far left of the label, never further left than the 4 before the label. A host keeps the
  inset of its box at most 4 to get exact alignment: the library boxes do (`PART_RenameInput` has an inset of 4 in
  WPF and 3 in Avalonia), and a box whose inset is larger stops at the icon slot, so its text starts right of the
  label text by the excess. The list reads that inset again each time it places the box, so a restyle of the box
  takes effect at the next refresh. The message frame under the box starts where the box starts. The row sets the
  left margin of `PART_Label` to the 4, so a template of a host leaves that margin to the row.
- **Assistive technology reads the list as a tree.** The rows on screen are tree items with their name, selection and
  expand state, and with the actions to select, expand and collapse them. The list offers the selection pattern, and a row
  that is no item or that the list does not show is no part of what a client reads.
- **The peers nest as the rows do.** Neither toolkit has a UI Automation property for the level of a tree item. The peer of a
  row is therefore a child of the peer of the nearest row on screen above it with a smaller depth, and a screen reader derives
  the level from that nesting. A row whose parent has scrolled out of view stays directly under the list.
- **The WPF peer reports its position in the set.** It reports its position and the size of its set from
  `TreeListRow.PositionInSet` and `TreeListRow.SizeOfSet`, which count the item rows under its parent that the list shows, so a
  scrolled list reads "6 of 12" for the sixth of twelve siblings.
- **The list keeps the focus.** The WPF list tells assistive technology that the current row has the focus while the list has
  it. Avalonia names the control that holds the input focus as the focused element and lets no peer take that place, so its list
  keeps the focus and announces the change of selection of a row.
- **The filter box takes a band above the rows.** The band sits at the right and exists only while the box is open, so
  no row hides behind it however narrow the list is. Control+F (Command+F on macOS in Avalonia) opens the box, typing
  filters the rows, Enter hands the focus back to the list, and Escape closes it. The arrow and page keys still move
  through the rows it keeps.
- **A filter that a host sets never moves the focus.** `SetFilterText` shows the box with the text and selects none of it,
  so the keys that the user types into a search box of the host stay there. Only a request for a text moves the focus
  into the box and selects the text in it: Control+F and `BeginFilter`, which raise `FilterInputRequested` for the view.
- **A host with a search box of its own turns the box of the tree off.** Set `IsFilterBoxEnabled` of the view to
  `false` (it is `true` by default), and call `SetFilterText` with each change of the search box of the host and
  `ClearFilter` when the host clears it. The controller still filters the rows and a row still draws its match in bold,
  but the view shows no box and leaves Control+F to the host. Typing a letter in the list still jumps to the next row that
  starts with it, and the arrow keys still move. Escape in the list clears the filter, so the host reads `FilterText` on
  `StateChanged` and empties its own box when it is `null`. `BeginFilter`, such as a menu command "Filter the rows", opens
  an empty filter that nothing shows and that the next Escape in the list consumes, so the host sends that command to its
  own box instead. A box that holds the focus when the host turns the option off hands the focus to the list.
- **A row shows its matched characters.** The matched characters of the label are bold, in the substring and
  in the fuzzy mode, and a compact row shows the part of the range that lies over each segment.
- **A row shows its decoration.** The kind of the decoration of a row is a state of `TreeListRowElement`, the
  property `DecorationKind` in WPF and a pseudo-class such as `:dimmed` in Avalonia, and its text color is a
  key of its own, `TreeListRowElementForegroundDimmed` for a dimmed row. The badge shows in the part
  `PART_Badge` at the right edge, a template that lacks the part shows none, and the tooltip of the decoration
  follows the tooltip of the item on a line of its own.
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
