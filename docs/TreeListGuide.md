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
- **A change names a key.** `Invalidated` reloads the children of one item, `Reset` reloads the roots, and `Replaced`
  gives an item a new key, as a rename does, so its expand state, selection and focus follow. The controller keeps
  the state of every key that survives a reload and moves a focus whose item vanished to the nearest row.
- **A late answer is dropped.** A load that a newer reload superseded changes no row.

`DelegateTreeListSource<TItem, TKey>` is a source over delegates for data in memory. The host reports each change of
its data through `RaiseChanged`.

## Rows, selection and keys

`GetRows(start, count)` returns the rows of a viewport, and the controller finds the row at an index, the index of
a key and the effect of an expand on the row count in logarithmic time per level, so a folder with a hundred
thousand children costs one splice and no rebuild.

- **Selection follows the mode of `TreeListControllerOptions`.** Extended selection toggles a row with Control and
  extends from the anchor with Shift, and the range spans the visible rows. Collapsing an item drops the selection
  below it.
- **A press on one of several selected rows waits.** `BeginPress` keeps the selection until the release, because the
  press may start a drag of all of them, and `CompletePress` then selects the row alone.
- **The keyboard model is a method.** `HandleKey` takes a `TreeListKeyKind` and answers whether the controller used
  it: arrows, page and edge keys move the focus, Shift extends the selection, Control moves the focus alone, left and
  right collapse, expand and walk the levels, and Enter, Delete and F2 raise `Activated` and `DeleteRequested` or begin the
  rename. `HandleTextInput` jumps to the next row whose label starts with the typed text, and a pause ends the text.
- **Delete and drag carry the roots of the selection.** `GetSelectedRoots` leaves out an item whose ancestor is
  selected too.

## Editing

An `ITreeListEditPolicy<TItem, TKey>` makes a tree editable. `BeginRename` opens the box on the focused row, and
`BeginCreateAsync` expands a parent and opens it on a placeholder row as its first child.

- **The box selects the stem.** `NameSelectionOperations.GetRange` selects the name without its extension, and the
  whole name of a container, and `CycleEditSelection` moves on to the whole name and to the extension.
- **The policy validates while the user types.** An error issue keeps the box open and commits nothing, and a warning
  shows the message and still commits.
- **A commit answers with a result.** `TreeListEditResult.Committed` carries the key that the controller selects, and
  a rejection or a failure keeps the box open with the issue. A create with no text cancels, and so does a rename to
  the same name.

## Drag and drop

Drag and drop has three parts: the **zones** of a row, the **policy** of a tree, and the **hub** that connects
trees. A `TreeListDragCoordinator<TItem, TKey>` sequences them for one tree, and the window package of a toolkit
feeds it with the pointer.

- **The zones are values, not flags.** `DropZoneCalculator.Resolve` turns the pointer position over a row into a
  `DropPosition`. A reorderable tree splits a leaf at half its height and a container at a quarter and three
  quarters, and an expanded container turns its lower band into a first-child drop. A sorted tree, such as a file
  tree, accepts only a drop inside a container, and a drop on a leaf goes to its parent.
- **The policy decides and works.** `ITreeListDropPolicy.Decide` answers from an offer on every pointer move, and
  `DropAsync` carries out an accepted drop and returns a `TransferResult` with the keys to select. The coordinator
  refuses a drop on a dragged item or below it before it asks, and refuses an effect that the source does not allow.
- **A drop has one effect.** `TransferEffects` is a set for what the source and the system allow and one flag for a
  decision, because the operating system applies its own modifier rules to a set. `TransferEffectOperations.Choose`
  picks the effect from the allowed set and the keys held down, with the copy key of the platform in the options.
- **Trees of different item types exchange items.** A target policy reads the payload with `TryGetItems<T>`, and
  does its own copy, including any remapping of ids. The source names the kind of its items in `SourceKind` and
  offers a copy only when it is read-only.
- **The hub holds the drag.** `TreeListDragHub` is an instance a host shares among the trees, windows and tests that
  exchange items; two trees with two hubs stay apart. Data in the operating system carries a `TreeListDragDescriptor`
  of a few fields, and the hub resolves it to the typed session of the same process. A descriptor of another process
  or of an ended session leaves files and text only.
- **The source learns the result.** `HandleDragCompleted` runs when the work behind a drop ends, possibly seconds
  after the operating system ended the drag. For a target in another application only the effect that the system
  reported is known, and a source deletes nothing because the system reported a move.
- **Hovering expands.** A decision with `ExpandsTarget` expands the hovered container after
  `AutoExpandDelay`; the adapter calls `Tick` from the frame timer that also scrolls the list, with the step that
  `State.AutoScrollStep` carries.

The coordinator starts the work of a drop after the drop callback of the operating system returned, so a policy that
raises a dialog does not do it inside the callback.

## Undo

`UndoHistory` keeps the operations that the user can undo and redo, newest first. An operation is an `IUndoEntry`
with a label, a check whether it can be undone now, and the two directions. Recording clears the redo list, and the
history drops its oldest entries beyond `MaxDepth`. An operation that cannot be reverted calls `RecordBarrier`, which
empties both lists, because an undo of an older entry would act on a state that is gone.
