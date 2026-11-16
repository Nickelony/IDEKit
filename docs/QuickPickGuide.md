# Quick pick guide

A quick pick is one input over one list. The text the user types picks a mode, the mode supplies the items, and
the controller filters them, previews the active one and accepts it. The command palette of VS Code is the `>`
mode of a quick pick, and quick open is another mode of the same widget.

The quick pick is a `Toolkit` package, `Nickelony.Toolkit.QuickPick` with a popup per UI toolkit, and it references no editor, so a host with no editor, such as a
3D view, takes a command palette with `Nickelony.Toolkit.QuickPick.Commands` and nothing from `CodeKit`. This guide covers the mode
contract, the controller, the popup of each toolkit, the command palette, the modes for files, open
editors and lines, and the modes for symbols.

## Show a command palette

`QuickPickController` in `Nickelony.Toolkit.QuickPick` holds the session. A presenter in `Nickelony.Toolkit.QuickPick.Wpf` or
`Nickelony.Toolkit.QuickPick.Avalonia` shows the state of the controller in a popup near the top of a host element. A host
builds both once, beside the window they belong to, and its shortcut handler only opens the session:

```csharp
using Nickelony.Toolkit.QuickPick;
using Nickelony.Toolkit.QuickPick.Wpf;   // or Nickelony.Toolkit.QuickPick.Avalonia

// When the window is created, on the UI thread. A command palette alone is one mode under the empty prefix.
var controller = new QuickPickController(
    [new QuickPickMode(commandProvider, prefix: string.Empty)],
    recentStore,
    options: QuickPickControllerOptions.Default with { EnableHelpMode = false });

var presenter = new QuickPickPresenter(windowContent, controller);

// In the handler of the shortcut:
controller.Open();

// When the window closes:
presenter.Dispose();
controller.Dispose();
```

The popup opens when the session opens and closes when it ends. `commandProvider` is the provider that
[the command palette](#the-command-palette) builds, and `recentStore` is optional: without one, the controller
keeps the recently used commands for its own life. The thread that creates the controller owns it, and a member that
another thread calls throws, except `Dispose`, which hands its teardown to that thread, as
[Drive the controller](#drive-the-controller) describes.

The controller takes the `SynchronizationContext.Current`
of that thread as its one route back to it, for its timers, the answers of its providers and every `await` of its
own, so a host passes no dispatcher: the controller wraps the context in a `SynchronizationContextDispatcher` of
`Nickelony.Toolkit.AsyncCoordination`. The UI thread of a WPF, Avalonia or Windows Forms host has such a context.
A thread without one, or with only the base `SynchronizationContext` type, which posts to the thread pool, makes the
constructor throw, so a console host installs a pump of its own first.

## Modes

A mode is an `IQuickPickProvider` that a host offers as a `QuickPickMode` under a prefix. A null prefix is the
`Prefix` of the provider, which is the default prefix and no fixed address. The controller picks the mode from the
text of the input:

| Text | Mode |
| --- | --- |
| Starts with the prefix of an offered mode | That mode, and the text after the prefix is its query. The longest prefix wins. |
| Starts with `?`, while the help mode is on | The list of modes, one row per offered mode. Accepting a row types its prefix. |
| Starts with no offered prefix | The mode with an empty prefix, or the list of modes when there is none. |

A prefix may end in a space, such as `edt `, and is compared ordinally. The controller reads the prefix of each
mode once, when it is created. A change of mode clears the rows at once, because they belong to the old mode, and
cancels the preview of the old mode. While the help mode is on, a text that starts with `?` is a mode of its own, so
a host that shows the command mode by default clears the `>` before it types `?`.

### Choose the modes

A host offers the modes it wants, each under the prefix it wants, and `QuickPickControllerOptions.EnableHelpMode`
decides whether `?` lists them:

| Setup | Modes | Help mode |
| --- | --- | --- |
| A command palette alone | Commands under the empty prefix | Off, so `>` and `?` filter as plain text |
| Files and commands | Files under the empty prefix and commands under `>` | On |
| The IDE setup | Every provider under its own prefix | On |

The constructor throws for two modes with one prefix, for one provider in two modes, and for a mode under `?` while
the help mode is on. It also throws when the help mode is off and no mode has the empty prefix, because a text that
starts with no prefix must pick a mode. Separate entry points, such as Ctrl+P for the files and Ctrl+Shift+P for the
commands, call `controller.Open(">")` on one controller or use two controllers, and `Open` takes no mode filter. The
recent items of a mode are kept under the prefix it was offered under.

The list of modes is a mode of the controller, and a host localizes its hint and its empty row with
`HelpModePlaceholder` and `HelpModeEmptyText` of the same options, which state their defaults on the members.

## Implement a provider

A provider names its mode and answers two calls. `GetItemsAsync` returns the candidates for a query, and
`AcceptAsync` acts on the item the user chose:

```csharp
internal sealed class NameQuickPickProvider(IReadOnlyList<string> names, Action<string> choose) : IQuickPickProvider
{
    public string Prefix => string.Empty;
    public string Name => "Names";
    public string Placeholder => "Type a name";

    public Task<IReadOnlyList<QuickPickItem>> GetItemsAsync(QuickPickRequest request, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<QuickPickItem>>([.. names.Select(name => new QuickPickItem(name, name))]);

    public Task AcceptAsync(QuickPickAcceptRequest request, CancellationToken cancellationToken = default)
    {
        choose(request.Item.Key);
        return Task.CompletedTask;
    }
}
```

- **`GetItemsAsync` returns every candidate.** The controller filters them by the query, so a provider that
  filters by itself answers with `QuickPickFilterMode.None` and keeps its own order and highlights.
- **`GetItemsAsync` starts on the dispatcher thread and is reentrant.** The controller asks for a newer query
  before the task of an older one completes, and cancels the token of the older call.
  - The answer of a call that ignores its token is dropped.
  - A provider that cancels its own work, such as a timed-out request, throws with a token of its own, and the
    controller reports that as a failed query.
- **`AcceptAsync` is not reentrant.** A call starts after the task of the earlier call completed, so a slow
  action never runs twice at once.
- **`GetFilterText` splits the query.** The controller ranks the items on the text that `GetFilterText` returns
  for the query, which is the query itself by default. A mode whose query carries more than a filter, such as
  `file.cs:12`, returns the filter part only.
- **`AcceptAsync` receives the whole query.** `QuickPickAcceptRequest.Query` holds the text after the mode's prefix.
- **The members that describe the mode can throw.** The controller reads `Placeholder`, `FilterMode` and
  `RecentGroup` on the dispatcher thread, reports a failure and uses a fallback, so none escapes the controller.
  The list of modes reads `Name` and `Placeholder` of each mode the same way, and a mode whose `Name` throws is
  listed under its prefix, so one failing mode never hides the others.
- **An item identifies itself by its `Key`.** The key stays the same from query to query, so the controller keeps
  the active item through a refresh and records the accepted item as recently used. The `Tag` of an item is the
  provider's own payload, and the controller never reads it. A key that changed between two runs is listed in `FormerKeys`,
  and the ranker counts a recent entry stored under a former key as a use of the item.
- **`TrailingText` is the right edge of the row.** A command mode puts the shortcut of the command there, and the files
  and open editors modes put the unsaved text there. The row draws it dimmed, and a screen reader announces it after
  the description.
- **An item that is not `IsEnabled` is listed dimmed.** It never becomes active and is never accepted.
- **A query that leaves no item shows one row of `EmptyText`.** The row holds the
  [`EmptyText`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/QuickPick/Nickelony.Toolkit.QuickPick/IQuickPickProvider.cs)
  of the provider, whose default the member states, cannot become active, and accepts nothing. An empty query shows no
  such row, and neither does a query whose answer failed.
- **A group puts items under a separator.** Items with one `QuickPickGroup.Id` form a run. Runs are listed by
  `QuickPickGroup.Order`, lowest first, and runs of equal order by the position of their first item. A group
  without a `Label` draws no separator, and `ShowsCount` appends the number of items the run shows.
  A WPF list exposes a separator and a message to automation as text and not as an item that a client can select.
- **`AcceptAsync` runs after the session closed.** The action may open the next session, such as a dialog or
  another quick pick.
- **`Preview` and `CancelPreview` work as a pair.** The controller calls `Preview` when the active item changes.
  When the session ends without an accept, it calls `CancelPreview` once, and the provider restores what the
  preview changed. An accept never calls `CancelPreview`, so the accept keeps the preview.
- **`OnDeactivated` ends a stay in the mode.** The controller calls it once after the session ended, with or without
  an accept, and after the typed text switched to another mode.
- **`OnDeactivated` runs between `CancelPreview` and `AcceptAsync`.** A provider releases what it kept for the stay
  there, such as a request in flight.
- **`QueryDebounceDelay` sets the rest before a query.** A mode that costs a request to a server returns a longer
  delay than the controller's, and `null`, the default, keeps the delay of the controller.
- **`InitialActiveKey` names the item that starts active.** The controller reads it when the first answer of a session
  arrives and starts on that item, or on the first selectable item when no row has the key. Later answers keep the
  active item, as they do without it, and `null`, the default, names none.
- **A host hook runs on the dispatcher thread when it may touch the UI.** A provider calls a hook before its first
  `await`, or after an `await` that resumes on the captured context (`.ConfigureAwait(true)`), and the doc of each hook
  parameter says the thread it runs on ([C18](https://github.com/Nickelony/Toolkit/blob/main/CONVENTIONS.md)).

A provider that keeps recent items returns a `RecentGroup`. The controller then records each accepted key and
lists the recent items first under that group, in the order of use. A host that keeps the keys between runs
passes an `IQuickPickRecentStore`, whose two asynchronous members load and save a document of keys per mode. The
controller owns the order and the capacity (`MaxRecentCount`), so a store only reads and writes, as
`JsonQuickPickRecentStore` of `Nickelony.Toolkit.Settings.QuickPick` does over a [settings file](SettingsGuide.md).
A store that cannot read its document throws `InvalidDataException`, as the key-binding override store does. The
controller reports it to its fault callback, lists without recent items and saves nothing, so the document it could
not read stays as it is; a store that prefers a fresh start returns an empty document instead. A store that throws
from a save is reported the same way and costs the recent items, nothing else.
The first query of a mode with recent items waits until the load ends. An accept never waits for a save, and a save
that is still running when another accept arrives is followed by one save of the newest document, so a slow store
skips the documents in between. Disposing the controller cancels a load in flight and lets a requested save finish,
so the last accept is kept when its command closes the quick pick.

## Filtering and ranking

The `FilterMode` of a provider decides how the controller filters the items and orders them. The enum can grow,
so a host that switches over it keeps a default branch.

| Mode | Filter | Order |
| --- | --- | --- |
| `Fuzzy` | Keeps the items that match as a subsequence. | By kind of match, then by score. |
| `Path` | As `Fuzzy`, and a query without a separator prefers the file name. | By kind of match, then by score. |
| `None` | Keeps every item. | The provider's. |
| `RankOnly` | Keeps every item, for a list that ranks without hiding. | The matches by kind of match, then by score, then the rest in the provider's order. |
| `Words` | Splits the query into words and keeps the items whose label, description or `SearchAliases` each word matches as a prefix, as word starts or as a substring, in any order of the words. | The provider's, with the recent items first. |

`Words` is the filter of the command palette of VS Code. `Fuzzy` and `Path` use the `FuzzyMatcher` of
`Nickelony.Toolkit.FuzzyMatching`, and `Words` uses its `WordMatcher`; the [fuzzy matching guide](FuzzyMatchingGuide.md) owns what matches
and what a score rewards, and a host can score its own lists with the same matcher. An empty query keeps the order
of the provider, except that a provider with a recent group lists its recent items first.

A host that ranks by another matcher sets `QuickPickControllerOptions.CreateMatcher`, which receives the filter text and
the `FuzzyMatchMode` and returns an `IFuzzyMatcher`. The ranker orders the matches by the kind, the score and the rules
below whatever the matcher is, and `Words` and `None` never call it.

- **The kind of the match orders before the score.** For a query of one piece, the kinds rank in this order, and the
  score orders the items of one kind:
  1. In `Path` mode, a query equal to the whole path ranks first.
  2. A label that starts with the query ranks next.
  3. A match in the label ranks after it.
  4. A match that needs the description ranks last.

  A query of several pieces ranks by the summed bands of its pieces, so two pieces that each match inside the label rank
  as a label that starts with the query. The `FuzzyMatchKind` of the
  [fuzzy matching guide](FuzzyMatchingGuide.md#what-a-score-rewards) keeps a long match in a description from
  outranking a match in a label.
- **Equal scores order as the scorer of VS Code orders them.** The first rule that tells two items apart decides:
  1. A recent item wins.
  2. A more compact match wins.
  3. A shorter label wins.
  4. A match in the label wins.
  5. A shorter distance between the first and the last matched character wins.
  6. A shorter text wins.
  7. The label that sorts first alphabetically wins.
  8. The item that comes first in the order of the provider wins.

  Rules 2 to 7 are the order of `FuzzyCandidateComparer<T>` in `Nickelony.Toolkit.FuzzyMatching`, which a host applies to
  a list of its own, with the recency as its tiebreak.
- **`MaxItemCount` bounds the list after the ranking.** The ranker keeps the best `MaxItemCount` candidates of each
  group, sorts those, and builds the highlight ranges of the listed rows only, so a loose query over many items costs
  one score per item. A list of many items is ranked on a pool thread, and a newer query cancels the ranking between
  two candidates.

The highlight ranges of an item are `MatchRange` values of `Nickelony.Toolkit.FuzzyMatching`, so a provider that filters by itself
sets them with the type its own matcher returns.

## Drive the controller

The controller presents nothing, so a host with its own window reads `State` when `Changed` is raised and calls
the members below for the input of the user. Every member in the table runs on the dispatcher thread, which is the
thread that created the controller.

| Member | Effect |
| --- | --- |
| `Open(text)` | Starts a session with the text, replacing an open one. The first query starts at once. |
| `SetText(text)` | Changes the text, as typing does. The query starts after `QueryDebounceDelay`. |
| `MoveActive(delta, wrap)` | Moves the active row over the enabled items, skipping separators. |
| `SetActiveRow(index)` | Makes an enabled row active, as a click does. |
| `AcceptAsync(opensToSide)` | Waits for the answer to the typed text, closes the session, then calls the provider. `opensToSide: true` sets `QuickPickAcceptRequest.OpensToSide` for the provider, as Ctrl+Enter or a Ctrl-click does in the window. |
| `Dismiss()` | Ends the session without an accept and cancels the preview. |
| `Refresh()` | Runs the query again and keeps the item that is active when the answer arrives, unless typed text still waits for its answer. |
| `RequestRefresh()` | Asks for `Refresh()` from any thread, such as the pool thread that raises `FilesChanged`; the dispatcher thread runs it, and a disposed controller ignores it. |

- **A newer text never lets an older answer show.** The controller cancels the query in flight and drops its
  answer, and the list keeps the rows of the last answer until the new one arrives.
- **A session accepts at most once, and only its own accept.** The session is closed before the provider runs, and a
  call that arrives while an earlier one waits for an answer returns `false`.
- **A late accept does nothing.** A call that waited across the end of its session accepts nothing, even in a
  session that opened since.
- **A slow query reports `IsBusy`.** The state turns busy after `BusyDelay`, so a fast provider shows no flicker.
- **A provider can list items before its answer.** `QuickPickRequest.ReportInterimItems` takes all the items known so far,
  from any thread, and the controller ranks and lists them like the answer.
  - Each call replaces the interim list of the earlier calls, and an empty list changes nothing.
  - A call after the answer applied, or for a query that a newer text superseded, is ignored.
  - The first interim list of a session starts on `InitialActiveKey`, and a later one keeps the active item. The
    answer starts on its first item unless the user made a row active while the interim lists were on screen, and
    then it keeps that item. After `Refresh`, the first interim list keeps the item that is active.
  - `AcceptAsync` still waits for the answer, so an accept never takes an item of the interim list.
- **Failures stay inside.** A provider, a store or a handler that throws is passed to the fault callback of the
  constructor, and the controller goes on.
- **`Dispose` may come from any thread.**
  - On the dispatcher thread, it ends the session and raises `Changed` with the closed state before it returns.
  - From another thread, it makes the controller inert at once, so every member returns without effect and the
    query in flight and the accept token are canceled.
  - It then posts the rest to the dispatcher thread: ending the session, the preview and deactivation hooks, and
    the closed state run there when the thread pumps its context.
  - Two disposals tear down once.
  - A dispatcher thread that is gone drops the posted part, and the fault callback hears nothing of it.

## The command palette

`CommandQuickPickProvider` in `Nickelony.Toolkit.QuickPick.Commands` lists the commands of the catalog of a
`CommandRunner` as the command mode, and runs the command the user accepts through that runner, so the palette lists
exactly what the runner runs. The package references the quick pick and the commands, and no key-binding package, so the
title, the category and the shortcut text arrive as hooks:

```csharp
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.QuickPick.Commands;

// commands is the ICommandCatalog of the host, and keyBindings is its KeyBindingService.
var runner = new CommandRunner(commands);

var commandProvider = new CommandQuickPickProvider(
    runner,
    new CommandQuickPickHooks
    {
        GetTitle = descriptor => translations.TitleOf(descriptor),
        GetCategory = descriptor => translations.CategoryOf(descriptor),
        GetShortcutText = descriptor => keyBindings.GetDisplayText(descriptor.Id),
    });
```

Each hook is optional. The palette reads the catalog, every hook and the availability check of each command again on
each listing, so a language switch, a rebound key and a command added to a catalog that changes show the next time the
palette lists. The controller starts a listing on its dispatcher thread, and the provider calls the hooks and the checks
before it returns, so they run on that thread. A host that wants a narrower palette than its keys gives the provider a
second `CommandRunner` over a narrower catalog.

- **Which commands are listed.** A command appears when a request without arguments binds, which
  `CommandDescriptor.RunsWithoutArguments` answers, because a palette cannot ask for an argument. A
  [preset](CommandsSurfacesGuide.md#presets) of a command that needs arguments appears and its target does not.
- **Queries stay out by default.** A command of kind `Query` answers with data that the palette does not show. Set
  `CommandQuickPickOptions.IncludeQueries` for a host that reads the answer from `Ran`. A command of kind `Interactive`
  appears, because the user is present.
- **Items.** The label is the title from `GetTitle`, else the context title of the descriptor (`WithContextTitle`), else its
  `Title`, else the id. The description is the category from `GetCategory`, else the `Category` of the descriptor, and the
  icon key is always the `Category` of the descriptor, so a translation does not change an icon.
- **Search aliases.** The `SearchAliases` of a descriptor reach the item, and the words filter matches a word that neither
  the label nor the description holds against them. An alias highlights nothing and is shown nowhere.
- **Recent commands follow a rename.** The `FormerIds` of a descriptor reach the item as `FormerKeys`, and the ranker counts a
  recent entry stored under a former key as a use of the command, so a renamed command keeps its place in the recent list. The
  next accept records the current id.
- **A busy command is dimmed.** A single-run command (`WithSingleRun`) that is running is listed dimmed, with the reason
  `CommandRunner.GetUnavailableReason` gives, and cannot be accepted.
- **Shortcut, key and tag.** The shortcut is the trailing text, the key is the command id, and the `Tag` is the
  `CommandDescriptor`, so a host reads the command from an item without a lookup by key.
- **Order.** The items come ordered by label in the current UI culture, and the `Words` filter keeps that order, so the
  recently run commands come first and the others follow by title.
- **Availability.** A command whose [availability check](CommandsGuide.md#availability) names a reason is listed dimmed,
  with the reason as the detail line. The controller never accepts a dimmed item.
- **Accepting.** The controller has closed the palette when it calls `AcceptAsync`. The provider starts the command with
  `CommandRunner.Start` and returns a completed task, because a command of kind `Interactive` can wait for the user, and
  the controller accepts nothing until the task completes.
- **Failures.** A command that fails, is unavailable or left the catalog is reported by `CommandRunner.Ran`, which is
  where the host learns of it.
- **Texts.** `CommandQuickPickOptions` holds the name, the placeholder, the empty row and the group labels, so a host
  localizes them or draws no separator with `null`.

A command that opens the palette gets a default binding such as Ctrl+Shift+P and F1, and its handler calls
`controller.Open(">")`, or `controller.Open()` when the commands are the only mode. The sample wires all of this in
[`SampleQuickPick`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/QuickPick/SampleQuickPick.cs).

## Quick open, open editors and go to line

The library ships providers for the navigation modes of VS Code, in the packages that own what they list. The
files mode has no prefix, so it is the default mode of the quick pick, and `controller.Open()` opens it. The open
editors mode answers `edt `, and the go to line mode answers `:`. Offer them beside the command provider, and the
`?` mode lists all of them:

```csharp
using Nickelony.CodeKit.Editor.Wpf.Navigation;   // or the AvaloniaEdit namespace
using Nickelony.CodeKit.Editor.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Navigation;
using Nickelony.Toolkit.QuickPick.Files;
using Nickelony.Toolkit.QuickPick;

var files = new FileQuickPickProvider(
    [rootFolder],
    store.Options.DocumentIdentity.FileDefault,
    (request, cancellationToken) => OpenInTabAsync(request.FilePath, request.Line, request.Column),
    ListTabs,
    new FileQuickPickOptions { ExcludeGlobs = ["bin", "obj", ".git"] },
    reportFault: exception => logger.LogWarning(exception, "The file list contained a failure."));

var controller = new QuickPickController(
    [
        new QuickPickMode(files),
        new QuickPickMode(commandProvider),
        new QuickPickMode(
            new OpenEditorsQuickPickProvider(
                ListTabs,
                tab => Activate(tab),
                store.Options.DocumentIdentity,
                new OpenEditorsQuickPickOptions { RootPaths = [rootFolder] })),
        new QuickPickMode(new GoToLineQuickPickProvider(() => activeEditor?.GetCodeEditor())),
    ],
    recentStore);

files.FilesChanged += (_, _) => controller.RequestRefresh();

IReadOnlyList<OpenTabDescriptor> ListTabs() =>
    [.. tabs.Select(tab => new OpenTabDescriptor(tab.Title, tab.DocumentUri, tab.HasUnsavedChanges) { Tag = tab })];
```

The host opens the files mode with Ctrl+P and the go to line mode with Ctrl+G by calling `controller.Open()` and
`controller.Open(":")`. The samples wire all of this in
[`SampleQuickPick`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/QuickPick/SampleQuickPick.cs).

### Files

`FileQuickPickProvider` in the `Nickelony.Toolkit.QuickPick.Files` package lists the files below the
root folders and opens the one the user accepts through `openFileAsync`, which receives a
`FileOpenRequest`, whose `FilePath` is the local path of the file. The package references no document store. The
`LocalPathComparisonPolicy` argument is the one that the store of the host uses
(`store.Options.DocumentIdentity.FileDefault`), so the list and the documents agree on which paths are one file and on
the casing of a glob.

- **The row.** A file shows by its name, with its folder below its root, written with slashes, as the description.
  Several root folders put the name of the root folder in front of the folder.
- **The match.** The mode matches a query as a path, so `lib/ut` finds `lib/util.lua`, and a query without a
  separator prefers the file name.
- **The groups.** The `recently opened` group holds the files the user accepted before and the open documents
  that `listOpenTabs` returns. The `file results` group holds the other files.
- **The recent group comes first** under every query, even when a file of the other group scores higher.
- **An empty query** lists the recent files in the order of use, then the open documents in the order of the host,
  and then the other files by folder and name; a query ranks the files inside each group.
- **A file that was accepted before** drops out of the group once it is deleted or excluded.
- **A position after the name.** A query that ends in a position after a `:` or a `#`, such as `file.cs:12:5`,
  `file.cs#12,5` or `file.cs:-3`, ranks by the text before the separator, and accepting the file passes the typed
  numbers in the `FileOpenRequest`, read as the go to line mode reads them.
- **The host resolves the position.** The provider does not read the file, so the host resolves a negative line
  with `LineColumnQuery.ResolveLine` and clamps the position to the document it opens.
- **A trailing separator is ignored**, and a text after a separator that is no position stays part of the name.
- **Open documents.** A document with unsaved changes shows `FileQuickPickOptions.UnsavedText` at the
  right edge and carries `OpenTabDescriptor.UnsavedIconKey`, which `ResolveIcon` of the presenter maps to an image.
  A `null` text hides the label and keeps the icon key.
- **A document outside the roots** is listed by its own path.
  - A document matches a listed file by the `LocalPath` of its `DocumentUri`.
  - A document that is no `file` URI, such as an untitled one, is not listed, because the mode opens files only; the
    [open editors mode](#open-editors) lists it.
- **The first query.** It starts one file watcher per root, then walks the roots on a pool thread, so the first
  list can take a moment and shows the busy state meanwhile. The walk lists hidden files, skips the folders and
  files that `ExcludeGlobs` names, and skips every link, an entry with a link target such as a symbolic link or a
  junction. A cloud-sync placeholder, such as a file that OneDrive keeps on demand, has no link target and is listed.
  The glob grammar and the walk are the `PathGlobFilter` and the `FileTreeWalker` of
  `Nickelony.Toolkit.FileEnumeration`, which a host takes for a walk of its own.
- **Kept current.** Afterwards a query never walks. A created, deleted or moved file or folder shows up when the
  watcher reports it, which takes the debounce delay of the [watcher](FileWatchingGuide.md#the-watcher). A report
  that arrives during a walk waits for the walk.
- **The file system has the last word.** The list asks the file system what is at each reported path, so a late or
  reordered report cannot leave a stale file behind, and a rename that changes only the casing of a name takes the
  spelling on disk where paths compare without regard to case.
- **Watcher failures.** A watcher that fails is replaced and the roots are walked again once.
- **A root whose watcher cannot start** keeps its last list, and a later query tries again after a pause, so a
  failing root costs one attempt per pause and reports one fault for the same failure.
- **A root that does not exist** loses its files.
- **The bound.** `FileQuickPickOptions.MaxFileCount` bounds the list across all roots. Each root takes
  what the roots before it left, so an earlier root can fill the list and leave none for a later one. A file
  created while the list is full is ignored.
- **The refresh.** `FilesChanged` is raised on a pool thread, so a host calls `controller.RequestRefresh()` from
  its handler, and the controller refreshes on its dispatcher thread, keeping the active file when the new list
  holds it.
- **Open to the side.** Ctrl+Enter, or a Ctrl-click on a row, in the popup of a presenter accepts with
  `QuickPickAcceptRequest.OpensToSide`, which the provider copies to `FileOpenRequest.OpensToSide`. The Avalonia presenter
  reads Cmd in place of Ctrl on macOS. The host maps the flag to its second group or window.
- **The `.gitignore` files.** With `FileQuickPickOptions.HonorGitIgnore`, the walk and each report of the watcher
  leave out what the `.gitignore` files of the roots and of their subfolders name, and the list is built again when
  one of them changes. The option is off by default, and `ExcludeGlobs` applies as well. The filter leaves out the
  `.git` folder, as Git does, without a glob. The `GitIgnoreFilter` of `Nickelony.Toolkit.FileEnumeration` reads the
  patterns, so a host takes it for a walk of its own.
- **A filter of the host.** `FileQuickPickOptions.EntryFilter` takes a `FileTreeEntryFilter` of
  `Nickelony.Toolkit.FileEnumeration`, which judges each entry by its path, name, kind and attributes after the globs and the
  `.gitignore` files. The list holds the entries that the filter shows at full strength, so a dimmed entry stays out, and a
  hidden or dimmed folder is not entered. The watcher reports and `FileTreeEntryFilter.Invalidate` follow the same rule:
  a call of `Invalidate` walks the roots again and raises `FilesChanged`. A file tree that takes the same filter shows the
  same entries; the [file tree filtering design](FileTreeFilteringDesign.md#6-one-filter-for-the-tree-and-the-file-list)
  gives the reasons.
- **The history of the host.** `FileQuickPickOptions.GetHistoryPaths` returns the files the host opened by other
  means, from the oldest to the newest. The recently opened group lists the accepted files first, then these files
  from the newest to the oldest, then the open documents, and it leaves out a path that no file or open document
  holds.
- **The logger.** The `logger` argument of the `FileQuickPickProvider` constructor receives the diagnostics of the
  file watchers that the provider creates, such as a start, a root that cannot be watched and a replacement after a
  failure.
- **A file system of the host.** `FileQuickPickOptions.FileSystem` takes an `IFileTreeFileSystem` of
  `Nickelony.Toolkit.FileEnumeration` that lists the `FileTreeEntry` values of a folder and reads the attributes and
  the `.gitignore` files, and
  `FileQuickPickOptions.CreateWatcher` takes the `FileWatcherFactory` that watches them. A host with a virtual or
  remote file system implements both over the files of its document store. Without them, the provider reads and
  watches the local disk.
- **The globs.**
  - A glob without a slash, such as `bin` or `*.tmp`, matches the name of a file or a folder at any depth, and a
    trailing slash, as in `bin/`, changes nothing.
  - A glob with a slash before its last name, or at its start, such as `docs/build` or `/bin`, is anchored at the
    root: it matches the path below the root segment by segment, and its `**` segment spans folders, as in
    `src/**/obj` and `**/bin/**`.
  - The grammar is complete: `*`, `?`, `**` and the anchoring. The remarks
    of `FileQuickPickOptions.ExcludeGlobs` give the details.
  - A folder that matches is skipped with everything below it.

Dispose the provider with the quick pick, which stops its watchers. A query that is still running then ends as
canceled. `reportFault` receives each failure the provider contained, such as a watcher that cannot start.

### Open editors

`OpenEditorsQuickPickProvider` in `Nickelony.Toolkit.QuickPick` lists the tabs that `listOpenTabs` returns,
in that order, so a host that orders its tabs by recent use gets the order of VS Code. A row shows the title, the
folder of the document and the unsaved text, and a query matches the title and the folder as a path.

The folder is shown below the root folder that holds the document, with the name of the root folder in front when there
are several root folders, as the files mode shows it: `OpenEditorsQuickPickOptions.RootPaths` names the roots, and a
document outside them shows the folder of its own path. The `DocumentIdentityPolicy` that the provider takes decides, by the
case rule of the volume that holds the folder, whether a root holds it. `UnsavedText` and the icon key work as in the
files mode.

Accepting a row calls `activate` with the `OpenTabDescriptor` of the tab, whose `Tag` the host set to find the tab again.
The descriptor is a type of `Nickelony.Toolkit.QuickPick`, so the files mode takes the same list of tabs.
Two tabs of one document, such as the views of a split, share a `DocumentUri` and get distinct keys. The key of a
tab is the text of its URI, and a document without a file shows no folder.

### Go to line

`GoToLineQuickPickProvider` in `Nickelony.CodeKit.LanguageFeatures.Controllers.Navigation` reads the text after `:` as `line` or
`line:column`, the way `LineColumnQuery.TryParse` of `Nickelony.Toolkit.QuickPick` does, which the files mode uses for the position
after a name. The separator between the line and the column is `:`, `,` or `#`, so `12:5`, `12,5` and `12#5` name one position.

The numbers are one-based, the whitespace around them is ignored, and a column is optional. A negative line counts from
the end of the document, so `-1` is the last line and `-3` the third from the end.

A line past the end of the document clamps to the last line, and a negative line past the start clamps to the first
line. A column past the end of the line clamps to the position after its last character, and a number too large for an
integer counts as the end. `LineColumnQuery.ResolveLine` holds the line rule for a host that reads the typed line
itself.

- **The preview.** The mode lists one row, such as `Go to line 12, column 5`, that is the clamped position, and it
  moves the caret and scrolls the caret into view, vertically and horizontally, while the user types.
- **Esc, a change of mode and text that is no position** put the caret, the selection and the scroll position
  back. Enter keeps the caret where it is.
- **The hint.** Text that is no position lists one dimmed row with the line and column the caret had before the
  preview and the range of lines. A host without an open editor returns `null` from `getTarget`, and the row asks
  for a file.
- **The target.** The mode moves the caret through the `CodeEditor` of `Nickelony.CodeKit.Editor`: the line count,
  the length of a line, the caret, `MoveCaret`, `SelectRange` for a mode that previews a range, and the pair of
  `SaveView` and `RestoreView` around the moves.
- **The implementation.** `TextEditorAdapter` in each base binding gives the contract over a `TextEditor`, and
  `GetCodeEditor` gets it. A move does not take the keyboard focus from the input, and a restore puts back both
  scroll offsets.
- **The lifetime.** Get the editor that is active when the mode asks, and the mode keeps the editor it previewed in
  until the preview ends.

## Symbols

`DocumentSymbolQuickPickProvider` and `WorkspaceSymbolQuickPickProvider` in
`Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols` and `...WorkspaceSymbols` list symbols, because they drive `IDocumentSymbolProvider` and
`IWorkspaceSymbolProvider`. The mode `@` lists the symbols of the active document, `@:` lists them grouped by kind, and
`#` searches the symbols of the workspace. Register them beside the other modes, and the `?` mode lists them too:

```csharp
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Controllers.WorkspaceSymbols;

SymbolDocumentDescriptor? DescribeActiveDocument() =>
    activeTab?.Outline is { } outline
        ? new SymbolDocumentDescriptor(outline, activeTab.Path, activeTab.Editor.Text, activeTab.CodeEditor)
        : null;

var controller = new QuickPickController(
    [
        // The modes of the previous sections, then:
        new QuickPickMode(new DocumentSymbolQuickPickProvider(DescribeActiveDocument, reportFault: LogFailure)),
        new QuickPickMode(new DocumentSymbolQuickPickProvider(DescribeActiveDocument, DocumentSymbolQuickPickOptions.Default with { GroupByKind = true }, LogFailure)),
        new QuickPickMode(
            new WorkspaceSymbolQuickPickProvider(
                () => runningServers,
                (symbol, cancellationToken) => OpenAtAsync(symbol.Location.DocumentUri.LocalPath!, symbol.Location.Range?.Start),
                store.Options.DocumentIdentity,
                new WorkspaceSymbolQuickPickOptions { RootPaths = [rootFolder] },
                LogFailure)),
    ],
    recentStore);
```

The host opens `@` with Ctrl+Shift+O and `#` with Ctrl+T by calling `controller.Open("@")` and `controller.Open("#")`.
The samples wire all of this in
[`SampleQuickPick`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/QuickPick/SampleQuickPick.cs).
Every hook above runs on the dispatcher thread, so it may touch the UI. The only exception is the `reportFault`
callback of the files mode, whose doc names the threads it runs on.

### Symbols of the file

- **The rows.** The mode flattens the outline of `SymbolDocumentDescriptor.Provider` in document order. A row shows the
  name of the symbol, the name of the symbol that contains it as the description, and the kind as the icon key. A
  symbol without a range is listed dimmed, because nothing can reveal it.
- **The first row.** The mode starts on the innermost symbol whose range holds the caret of the document, as VS Code
  does, through `InitialActiveKey`. A caret outside every symbol starts on the first row, and the preview of that row
  moves the caret like any other.
- **The match.** The mode filters and ranks the rows itself, as VS Code does.
  - The first word of the query must match the name and the words after it must match the container, so `one alp`
    finds the member `One` of `Alpha`, and `alp` finds `Alpha` and none of its members.
  - A name that holds the whole query needs no container.
  - The best score comes first, and equal scores keep document order.
- **The kinds.** `ToIconKey` of `DocumentSymbolKindExtensions` spells the icon key, which is the codicon name that VS
  Code uses for the kind, such as `symbol-method`, and a host maps the keys it draws through `ResolveIcon`. `Generic`
  and every custom kind share `symbol-misc`, and `Section` has `symbol-section`, which VS Code does not define.
- **The separators.** The mode `@` lists the symbols under one separator that counts them, such as `symbols (12)`. The
  mode `@:` lists one separator per kind, such as `methods (3)`, ordered alphabetically by the text of the separator,
  as VS Code orders them. A custom kind has no plural name, so its separator shows its identifier.
- **The texts.** `DocumentSymbolQuickPickOptions.GroupLabel` and `SymbolsLabel` set the texts, so a host
  localizes them or hides a separator with `null`.
- **The preview.** The active symbol is selected in the editor by its name, and scrolled into view while the user moves
  through the list. The preview selects the name and not the whole symbol, because the end of a long symbol would
  scroll its start out of view.
- **Esc, and a change of mode,** put the caret, the selection and the scroll position back, and Enter keeps the
  selection.
- **The outline.** The outline is requested once for the same provider, document URI and text, and every query of
  a stay in the mode waits for that one request, so typing sends no further one. A query that a newer one supersedes
  stops waiting and leaves the request running.
- **The request ends with the stay**: the mode cancels and releases it when the session ends or the typed text
  switches to another mode (`IQuickPickProvider.OnDeactivated`).
- **An answer without a symbol or with a failure is not kept**, because the provider cannot tell a document without
  symbols from a failed request, so the next query asks again, and the failure reaches `reportFault` once on the
  dispatcher thread.
- **The descriptor.** `getDocument` runs on the dispatcher thread each time the mode lists. It returns `null` for a
  document without an outline, and the mode then lists one dimmed hint. The descriptor carries the provider of that
  document, its identifier and text, and the `CodeEditor` of its editor.

### Symbols of the workspace

- **The query.** The first word of the typed text goes to every provider that `getProviders` returns, and the controller
  ranks the symbols that come back by that word, without hiding one, because the server filters.
- **The words after the first one** must match the container or the path of the document, as in `util core`.
- **A blank query** sends nothing and lists nothing, because a server may answer it with every symbol of its
  workspace, as LuaLS does.
- **The mode waits after typing** before it asks, as VS Code does, because each query costs a request per server; the
  [`QueryDebounceDelay`](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures.Controllers/WorkspaceSymbols/WorkspaceSymbolQuickPickOptions.cs)
  option states the delay.
- **Several servers.** The mode asks all providers at once and lists their symbols in the order of `getProviders`, each
  provider's symbols in the order it gave them.
- **A symbol that two providers list alike**, or that one server lists twice, as LuaLS does for a global function, is
  listed once: the same document, kind, container, name and start. The first provider keeps it.
- **`getProviders` runs on the dispatcher thread** each time the mode lists, so a host whose language servers start
  and stop answers with the providers that exist now.
- **A stopped server.** A provider of the language-server framework starts its stopped server for the search and
  answers once the server has initialized, bounded by the request timeout of the provider, so the first search after a
  start can list nothing and the next keystroke asks again.
- **A server that is loading.** A provider that also implements `IWorkspaceSymbolReadiness`, as the language-server
  provider does while the server reports work-done progress, tells the mode that it is loading. A search that finds
  nothing then stays pending, which shows as the busy state, until the load ends, and asks again without another
  keystroke. The
  [`LoadingWait`](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures.Controllers/WorkspaceSymbols/WorkspaceSymbolQuickPickOptions.cs)
  option bounds the wait, and a provider without the interface is asked once.
- **A server that streams.** A provider that also implements `IWorkspaceSymbolStreamingProvider`, as the language-server
  provider does, reports the symbols that arrive before the server answers. The mode lists them through
  `QuickPickRequest.ReportInterimItems`, without a duplicate and in arrival order, and the answer replaces the list.
  A server may report one symbol at a time, so the mode lists the newest state once for each
  [`InterimInterval`](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures.Controllers/WorkspaceSymbols/WorkspaceSymbolQuickPickOptions.cs),
  and zero lists each report. A provider that does not stream lists in its answer only.
- **The failures.** A provider that throws costs its own symbols. After all providers answered, the failures of the
  listing reach `reportFault` one after another, in the order of the providers, on the dispatcher thread. A search that
  waits for a load and asks again reports the failures of both asks, those of the first ask first.
- **The cancellation.** Every request carries the token of the query, so a newer query cancels the requests of the
  older one.
- **The rows.** A row shows the name of the symbol, and as the description the name of the symbol that contains it and
  the path of its document below its workspace root, joined by `ContainerSeparator`, and the kind as the icon key.
- **A deprecated symbol** lists an item whose `IsDeprecated` flag is set, and both popups draw its label struck
  through. The language-server provider advertises the deprecated tag, and reads it, or the `deprecated` flag of an older
  server, into `WorkspaceSymbol.IsDeprecated`.
- **`WorkspaceSymbolQuickPickOptions.RootPaths` names the roots**, and a document outside them shows its own path.
- **The `DocumentIdentityPolicy` that the provider takes decides which results name one document**, and which roots
  hold a document. A host gives it the policy of its language-server provider and store, so a case-sensitive volume
  keeps two results that differ only by case apart.
- **The accept.** Accepting a row passes the symbol to `openAsync` on the dispatcher thread. A symbol without a range
  goes through the `IWorkspaceSymbolResolver` of the provider that listed it first, when that provider implements the
  contract.
- **A symbol that has a range** is never resolved, and a resolution that fails opens the symbol as it was.

### Texts

Every text that a library mode shows is an option of its `...QuickPickOptions` type with its default stated on the
member, so a host localizes it. Each of those types carries the `Name` and `Placeholder` of its mode, every one
but `GoToLineQuickPickOptions` its `EmptyText`, because the go to line mode always lists a row, and beside them the
hints, the separators and the joiners that the type documents, as
[`OpenEditorsQuickPickOptions`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/QuickPick/Nickelony.Toolkit.QuickPick/OpenEditorsQuickPickOptions.cs)
shows.

The list of modes takes its hint and its empty row from `QuickPickControllerOptions.HelpModePlaceholder` and
`HelpModeEmptyText`. A text that holds numbers is a composite format string. A `null` separator text hides the
separator.

## The popup

`QuickPickPresenter` of `Nickelony.Toolkit.QuickPick.Wpf` or `Nickelony.Toolkit.QuickPick.Avalonia` shows a `QuickPickBox` in
a popup, placed against a host element, which is a `UIElement` in WPF and a `Control` in Avalonia. The box is a text box over
a virtualized list in a frame. The popup needs no editor, so a host places it against any element of its window. The
presenter takes optional `QuickPickPresenterHooks`, and a host reaches the box through `QuickPickPresenter.Box`:

- **The keys.** Up and Down move the active row and wrap, Page Up and Page Down move it by
  `QuickPickBox.MaxVisibleRows` rows without wrapping, Enter accepts, Ctrl+Enter accepts with
  `QuickPickAcceptRequest.OpensToSide`, and Esc ends the session. A click on a row accepts it, with `OpensToSide` when Ctrl
  is held. On macOS the Avalonia presenter reads Cmd for both.
- **The rows.** The matched characters of the label and of the description are bold. A host that draws its own list
  reads `QuickPickRow.AccessibleName` for the text a screen reader announces and `HighlightSplitter.Split` of
  `Nickelony.Toolkit.FuzzyMatching` for the bold and plain runs of a text. The description, the detail, the trailing text, the separators and the empty row are
  drawn at reduced opacity, and a disabled item is dimmed as a whole.
- **The hooks.** `ResolveIcon` maps the `IconKey` of an item to an image for the default row. A hook that throws
  leaves the row without an icon, and `ReportFault` receives the exception.
- **The placement.** The box hangs from the top of the host at `TopOffset` and is centered on it, and a host
  narrower than the box gets a box that fits.
- **Screen readers.** The name of the input is the placeholder of the active mode, and the name of a row is its
  label, description and trailing text, separated by commas.
- **The end of a session.** The session also ends when the popup loses the keyboard focus, when the window of
  the host deactivates, and when the toolkit closes the popup. The focus then returns to the element that held
  it before the popup opened.
- **A WPF host that no `Window` owns**, such as an `ElementHost`, reports no deactivation, and the loss of the
  keyboard focus ends its session.

Disposing the presenter closes its popup; it does not end the session of the controller.

### The look of the box

`QuickPickBox` is a lookless control: its look is a theme, and the presenter assigns no brush, no size and no template. The
[theming guide](ThemingGuide.md) owns what a host includes, how it selects Light, Dark and high contrast, and how it
overrides a key. The box adds these facts:

| What a host changes | How |
| --- | --- |
| A color | A key of `QuickPickResourceKeys`, such as `QuickPickBoxRowBackgroundSelected`, in the resources of the application or of an ancestor of the host |
| An opacity of the dimmed text, of a disabled row or of the placeholder | `QuickPickBoxRowOpacityDimmed`, `QuickPickBoxRowOpacityDisabled` and `QuickPickBoxPlaceholderOpacity`, which are `double` resources |
| The number of rows, the height of a row, the distance from the top of the host, the width | `MaxVisibleRows`, `RowHeight` and `TopOffset` of `Presenter.Box`, and its standard `Width` |
| The frame | The standard `Background`, `BorderBrush`, `BorderThickness`, `CornerRadius` and `Padding` of `Presenter.Box` |
| The structure | A `Template` in WPF or a `Theme` in Avalonia that names the parts `PART_Input`, `PART_Placeholder`, `PART_BusyBar` and `PART_List` |

A template without a part leaves the behavior of that part off. The box shows the busy bar while the controller waits for a
provider (the state `IsBusy`), the list while there are rows (`HasRows`), and the placeholder while the input is empty
(`HasText`). A WPF template triggers on these properties, and an Avalonia theme selects `:busy`, `:has-rows` and `:has-text`.
Narrowing the host makes the presenter set the `MaxWidth` of the box, so a `Width` that a host sets is a wish that the host
element can reduce.

### The template of a row

The default theme draws the rows with one layout for each `QuickPickRowKind`: an item with its icon, label, description,
detail and trailing text, a separator, and the message of an empty list. The presenter wraps each `QuickPickRow` in a
`QuickPickRowModel` and hands the model to the layout as its data context, and a host sets `QuickPickBox.ItemTemplate` to draw
every row with a template of its own, which reads the model the same way. The model reads as follows:

- **`Text`** is the label of an item, the text of a separator or the message, and `TextRuns` cuts the label at its highlight
  ranges into plain and bold runs.
- **`Description`, `Detail` and `TrailingText`** are `null` when the item has none, so a template hides the element of a text
  that is `null`, and `DescriptionRuns` cuts the description the way `TextRuns` cuts the label.
- **`Icon`** is the image that the `ResolveIcon` hook returns for the item. The hook runs when a template first reads the
  property, and the model keeps the result.
- **`IsDeprecated` and `IsDisabled`** carry the states that strike the label through and dim the row.
- **`Row`** is the `QuickPickRow`, for anything the model does not repeat, such as the `Tag` of the item.

A template draws highlighted text with the `QuickPickBox.HighlightRuns` attached property, which fills a `TextBlock` with the
runs of the model:

```xml
<TextBlock local:QuickPickBox.HighlightRuns="{Binding TextRuns}" />
```
