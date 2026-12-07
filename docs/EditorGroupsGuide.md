# Editor tabs and groups

This page owns the tabs and editor groups that show the views. An `EditorLayout` holds them, and the [document
views guide](DocumentViewsGuide.md) covers implementing a view. The layout lives in its own package,
`Nickelony.Toolkit.EditorGroups`, which names no document store, so a host that docks its documents and
panels with no store takes it alone, and a host with a store takes it beside `Nickelony.CodeKit.Documents.Views`.

## Tabs and editor groups

`EditorLayout` in the `Nickelony.Toolkit.EditorGroups` namespace holds which documents an editor
area shows and where: the **groups**, which are strips of tabs, the tabs of each group, and how the groups are
arranged. It makes no view and touches no control, so a host draws its tab strips from the layout and keeps
the view of a tab in `EditorTab.Tag`:

```csharp
var layout = new EditorLayout(store.Options.IdentityPolicy);

layout.Changed += (_, _) => RedrawTabStrips(layout);
layout.TabClosed += (_, e) => ((MyDocumentView)e.Tab.Tag!).Dispose();

// The host makes and attaches the view first, so a failed open changes nothing.
var view = new MyDocumentView("main", editor, dispatcher);
await coordinator.OpenWithViewAsync(path, view, DocumentOpenOptions.Default);

EditorTab tab = layout.Open(DocumentUri.FromLocalPath(path), tag: view);
layout.Pin(tab);

// A split shows the same document in a second group, with a view of its own.
var beside = new MyDocumentView("main (2)", otherEditor, dispatcher);
await coordinator.AttachViewAsync(tab.DocumentUri, beside);
layout.Split(tab, EditorSplitDirection.Right, tag: beside);
```

- **A group holds one tab of a document, and a document may have a tab in every group.** `Open` returns the tab a
  group already has and ignores the new tag, so a host calls `FindTab` first and makes a view only for a document
  the group does not show.
- **The pinned tabs stand first.** `Pin` and `Unpin` move a tab to the border between the pinned and the other tabs,
  `Open` and `Move` keep a tab on its side of that border, and the rules that close several tabs spare the pinned ones.
- **A preview tab holds a document that was looked at and not chosen.** `Open` with `isPreview` gives the
  group a preview tab, which replaces the preview tab the group holds, so a group has at most one.
- **`KeepOpen` makes a preview tab stay open.** The next preview leaves that tab alone, and so does pinning it
  or opening its document again without `isPreview`. The layout never sees an edit, so a host calls `KeepOpen`
  on the first edit of a preview tab.
- **`OpenBeside` opens a preview tab into a new group.** It makes a group beside another group and shows the
  document in it, so a lookup that opens beside the code leaves the preview tab of the code group alone.
  The new tab belongs to the new group, which `EditorTab.Group` names. Every call makes a new group, so a host that
  opens a lookup more than once keeps that group and opens the later previews into it through `Open` with its group.

> [!WARNING]
> The layout closes a replaced preview tab without asking, so a preview tab that was edited and not kept open
> is closed by the next preview.

- **Each group keeps its tabs in the order they were shown.** `EditorGroup.RecentTabs` lists the most recent
  first, and a close gives the group to the tab shown most recently before the closed one.
- **`ActivateRecent` steps along that order.** A step of 1 shows the tab shown before the active one, which is
  what Ctrl+Tab does, and a step of -1 shows the tab shown least recently.
- **`Select` shows a tab without making its group active.** It leaves the active group and the order of use of
  the groups alone, as a view does for a pane that has no focus. `Activate` also makes the group active.
- **A split holds any number of groups.** `Split` puts a new group on one of the four sides of a group:
  `EditorSplitDirection.Right`, `Down`, `Left` or `Up`.
- **A split of the same orientation takes the new group as a sibling.** The new group shares the room of the
  group it stands beside, so three columns are one `EditorSplit` of three `Children`. A group in a split of
  the other orientation, or in none, is replaced by a split of the two.
- **`Shares` holds the share of each child.** `SetShares` keeps the shares when the user drags a splitter, so a
  redraw and a restart show them.
- **A group that loses its last tab leaves the layout.** Its share goes to the other children in proportion to
  theirs. The only group of the main area stays, even when it is empty.
- **The new group shows the document of the tab by default.** A host that opens something else beside it, such
  as a preview, names that document in `documentUri`.
- **A window of groups is an area.** `MainArea` is the area that the host draws in its window. Each
  `EditorArea` of `FloatingAreas` is a window that holds a group or a split of groups, with its `Bounds` in
  the pixels of the virtual desktop and its `IsMaximized` flag.
- **`Float` moves a tab or a whole group into a floating area.** The tab keeps its pin, its preview state and
  its tag, and a group that floats whole keeps its identity. A floating area that loses its last group leaves
  the layout.
- **`EditorArea.Root` is the arrangement of an area.** `EditorArea.Groups` lists its groups, and
  `EditorLayout.Groups` lists those of every area. `ActiveGroup` may stand in a floating area.
- **A docking library needs an adapter.** A host that draws the areas with a docking library takes an adapter
  from the [docking guide](DockingGuide.md), which keeps the library and the layout in step.
- **A tab moves whole with `MoveToNewGroup`.** It moves the tab itself beside a group on any side, so no tab
  closes and nothing asks about unsaved text.
- **A group moves whole with `MoveGroup`.** It moves the group, with its tabs, its order of use and its id,
  beside another group, which may stand in another area. `MergeGroup` folds its tabs into the strip of the
  target by the rule of `Move`.
- **`Arrange` reshapes the groups, and a tab closes only where a merge meets a group that shows its document
  already.** An `EditorArrangement` holds an
  `EditorAreaArrangement` for each area. Each area is made of `EditorArrangementNode`s that name a group by
  its `EditorGroup.Id`, or that are splits.
- **A group that the arrangement omits merges its tabs into the first group of the main area.** When the
  active group is the one omitted, that first group becomes the active group and shows the tab the omitted
  group showed. A group id that the layout lacks is created empty, and a floating area is matched by its id,
  so it keeps its `Tag`.
- **An arrangement that cannot be read changes nothing.** `Arrange` throws `ArgumentException`, and the layout
  stays as it was.
- **Each operation notifies the host once.** `TabClosed` names each tab that left, and `IsLastTabOfDocument`
  tells the host that no group shows the document any more, so it can release the document. `Changed` follows
  once.
- **A move closes a tab only into a group that shows its document.** A tab that moves to another group closes
  nothing, unless that group already shows its document, in which case the tab closes.
- **A rename follows.** `RenameDocument` moves the tabs of a document in every group to the new URI, the
  change that the [document views guide](DocumentViewsGuide.md#identity-changes) calls an identity change.
- **A host stores the layout as plain records.** `Capture` writes an `EditorLayoutState` with an `EditorGroupState` for
  each group and an `EditorTabState` for each tab, which the host serializes with its own context, and `Restore` rebuilds
  the layout from it:

```csharp
EditorLayoutState state = layout.Capture();           // save it as editor-layout.json

// at the next start, after the host made the views of the documents that remain
layout.Restore(
    state,
    (saved, groupId) => store.Exists(saved.DocumentUri)
        ? EditorTabRestoreDecision.Keep(MakeView(saved.DocumentUri))
        : EditorTabRestoreDecision.Drop);
```

`Restore` keeps the ids of the groups and areas, and it drops a document that the restorer drops, together
with the groups and windows that held only it. It replaces the old layout without asking about unsaved text,
so every old tab closes and `TabClosed` reports it. A state that the layout cannot read throws
`ArgumentException` and changes nothing.

`EditorLayoutState.Version` names the version of the format, and `EditorLayoutState.CurrentVersion` is the one that
`Capture` writes and `Restore` and `Arrange` read. A host that keeps the state in a file compares the two before it
trusts the rest.

`Restore` and `Arrange(EditorLayoutState)` read the file URI of a saved tab under `FileUriAuthorityPolicy.LocalOnly`.
A saved tab whose URI names a remote authority (`file://server/share/a.lua`) is dropped: `Restore` does not ask the
restorer about it, and `Arrange` finds no open tab for it. The layout has no option for another policy, so a document on
a network share does not come back.

A host that opens its tabs by other means, such as a workbench that reopens its files through its own tab state,
arranges them instead of restoring: `Arrange(EditorLayoutState)` moves the open tabs into the groups, the order and the
windows of a state, and it recreates no tab. A tab closes only when it merges into a group that shows its document
already, which `TabClosed` reports.

```csharp
layout.Arrange(state);   // the tabs are open already, in whatever groups they stand
```

- **A saved tab takes the first open tab of its document that no earlier place took.** A document that two saved
  groups hold keeps its tab in the first one, and a second open tab of it, such as one made by `Split`, fills the
  second. A saved tab with no open tab leaves its place out.
- **An open tab that the state does not name merges into the first group of the main area.** It does so by the
  rule of `Arrange(EditorArrangement)`. A saved main area that took no tab leaves the main area as it stands, without
  the groups that the windows took.
- **The tabs keep their pin and preview state.** A group has one preview tab, so a second preview tab that lands in
  a group loses its preview state. The strip follows the saved order within the rule that pinned tabs come first.
- **The groups keep the saved ids when no other group has them, and the windows keep ids and bounds.** A floating
  area of the layout that the state names by id keeps its `Tag`. The call raises `Changed` once, and nothing when the
  layout shows the state already.

A host that makes a view lazily answers `Keep()` and calls `SetTag` later, which raises `Changed`. The host
fits a floating window that was saved on a screen that is gone with `WindowFitPlanner` (see the [windowing
guide](WindowingGuide.md)) before the window shows.

`EditorTabCloser` applies the close rules over the layout, asks the host which documents have unsaved text, and asks
it again before the last tab of an unsaved document goes. A host with a coordinator passes `IsDocumentDirty`, the
extension method of `Nickelony.CodeKit.Documents.Views.Coordination`, as the first question:

```csharp
using var closer = new EditorTabCloser(layout, coordinator.IsDocumentDirty, ConfirmCloseAsync, dispatcher);

await closer.CloseOthersAsync(tab);        // the unpinned tabs of its group, but this one
await closer.CloseToTheRightAsync(tab);    // the unpinned tabs after it
await closer.CloseSavedAsync();            // the unpinned tabs whose documents have no unsaved changes
EditorTabCloseResult result = await closer.CloseAllAsync(group);
await closer.CloseAreaAsync(floatingArea);   // the tabs of a window, as one operation

// Saves or drops the changes of tab.DocumentUri, which only the host knows how to do, then answers.
async Task<EditorTabCloseDecision> ConfirmCloseAsync(EditorTab tab, CancellationToken cancellationToken) =>
    await SaveOrAskAsync(tab, cancellationToken) ? EditorTabCloseDecision.Close : EditorTabCloseDecision.Keep;
```

- **Only the last tab of an unsaved document asks.** `IsDocumentDirty` reports that a document has unsaved changes when
  its snapshot is dirty or an attached view holds pending edits, and a host with no coordinator passes a check of its
  own. The closer calls the check on the thread of the dispatcher and expects an answer without a wait. A tab whose
  document another tab still shows closes without a question.
- **`Keep` stops the close at that tab.** The tabs closed before it stay closed, the ones after it stay open,
  and the result is `Declined` with the `DeclinedTab`. `Keep` is the default value of
  `EditorTabCloseDecision`, as its zero value, so an answer that nothing set loses no text.
- **`CloseAsync` closes any tab, pinned or not.** The other rules spare the pinned tabs, and `CloseAllAsync` and
  `CloseAreaAsync` close them only with `includePinned`. A docking adapter shows a pinned tab with no close button
  and ignores the middle click on it, so a host offers a Close command in its context menu that calls `CloseAsync`.
- **A set of tabs and a window close as one operation.** `CloseAsync` with a list of tabs and `CloseAreaAsync`
  ask once for each unsaved document, one at a time. A `Keep` answer stops the rest, so a window never keeps
  closing after the user kept a document.
- **A window that left the layout closes no tab.** `CloseAreaAsync` of an area that docked back, or that belongs to
  another layout, closes nothing, because the tabs of its group stand in another area now.
- **Operations run one after another.** The host is asked on the dispatcher thread, never twice at once, and a token
  that is canceled or a closer that is disposed ends the operation as `Canceled` with the tabs closed so far. A close
  that is canceled after the host answered `Close` leaves that tab open.
