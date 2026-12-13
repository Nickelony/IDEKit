# Quick pick guide

A quick pick is one input over one list. The text the user types picks a mode, the mode supplies the items, and
the controller filters them, previews the active one and accepts it. The command palette of VS Code is the `>`
mode of a quick pick, and quick open is another mode of the same widget.

The quick pick is a `Toolkit` package, `Nickelony.Toolkit.QuickPick` with a popup per UI toolkit, and it
references no editor, so a host with no editor, such as a 3D view, takes a command palette with
`Nickelony.Toolkit.QuickPick.Commands` and nothing from `CodeKit`.

Two pages hold the library modes:

- [Command palette and quick open](QuickPickPaletteGuide.md) owns the command palette and the modes for files,
  open editors and go to line.
- [Symbol and text pickers](QuickPickSymbolsGuide.md) owns the modes that list the symbols of the file and of
  the workspace, and the texts that every library mode shows.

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

The popup opens and closes with the session. `commandProvider` is the provider that [the command
palette](QuickPickPaletteGuide.md#the-command-palette) builds, and `recentStore` is optional: without one, the
controller keeps the recently used commands for its own life. The thread that creates the controller owns it,
and the members that [Drive the controller](#drive-the-controller) describes throw on any other thread, except
`RequestRefresh` and `Dispose`.

The controller takes the `SynchronizationContext.Current`
of that thread as its route back to it, for the answers of its providers and every `await` of its own. A window
passes no dispatcher: the controller wraps the context in a `SynchronizationContextDispatcher` of
`Nickelony.Toolkit.AsyncCoordination`, which runs its timers. The UI thread of a WPF, Avalonia or Windows Forms host
has such a context. A thread without one, or with only the base `SynchronizationContext` type, which posts to the
thread pool, makes the constructor throw, so a console host passes a dispatcher or installs a pump of its own first.
A host that owns an `IUiDispatcher` passes it as `dispatcher`, as it does to the tree list controller, and the thread
of that dispatcher owns the controller. The debounce and the busy delay then run through its `Schedule`, so the
`timeProvider` argument, which only feeds the dispatcher that the controller creates itself, is ignored. The awaits
of the controller still resume through the `SynchronizationContext.Current` of the thread that starts them.

## Modes

A mode is an `IQuickPickProvider` that a host offers as a `QuickPickMode` under a prefix. A `null` prefix uses
the default `Prefix` of the provider, and a host overrides it by giving its own prefix. The controller picks the
mode from the text of the input:

| Text | Mode |
| --- | --- |
| Starts with the prefix of an offered mode | That mode, and the text after the prefix is its query. The longest prefix wins. |
| Starts with `?`, while the help mode is on | The list of modes, one row per offered mode. Accepting a row types its prefix. |
| Starts with no offered prefix | The mode with an empty prefix, or the list of modes when there is none. |

A prefix may end in a space, such as `edt `, and is compared ordinally. The controller reads the prefix of
each mode once, when the mode set is given, which is the constructor or `SetModes`. A change of mode clears the rows
at once, because they belong to the old mode, and cancels its preview. While the help mode is on, a text that starts
with `?` is a mode of its own, so a host that shows the command mode by default clears the `>` before it types `?`.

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

The list of modes is a mode of the controller, and a host localizes its name, its hint and its empty row with
`HelpModeName`, `HelpModePlaceholder` and `HelpModeEmptyText` of `QuickPickControllerOptions`, which state their
defaults on the members.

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
  - A provider that cancels its own work, such as a timed-out request, throws `OperationCanceledException` for
    a token of its own, and the controller reports that as a failed query, because the user did not cancel it.
- **`AcceptAsync` is not reentrant.** A call starts after the task of the earlier call completed, so a slow
  action never runs twice at once.
- **`GetFilterText` splits the query.** The controller ranks the items on the text that `GetFilterText` returns
  for the query, which is the query itself by default. A mode whose query carries more than a filter, such as
  `file.cs:12`, returns the filter part only.
- **`AcceptAsync` receives the whole query.** `QuickPickAcceptRequest.Query` holds the text after the mode's prefix.
- **The members that describe the mode can throw.** The controller reads `Placeholder`, `FilterMode` and
  `RecentGroup` on the dispatcher thread, reports a failure and uses a fallback, so none escapes the
  controller. The list of modes reads `Name` and `Placeholder` of each mode the same way, and a mode whose
  `Name` throws is listed under its prefix, so one failing mode never hides the others.
- **An item identifies itself by its `Key`.** The key stays the same from query to query, so the controller
  keeps the active item through a refresh and records the accepted item as recently used. The `Tag` is the
  provider's own payload, and the controller never reads it.
- **A former key keeps the recent use.** A key that changed between two runs is listed in `FormerKeys`, and
  the ranker counts a recent entry stored under a former key as a use of the item.
- **`TrailingText` is the right edge of the row.** A command mode puts the shortcut of the command there, and the files
  and open editors modes put the unsaved text there. The row draws it dimmed, and a screen reader announces it after
  the description.
- **An item that is not `IsEnabled` is listed dimmed.** It never becomes active and is never accepted.
- **A query that leaves no item shows one row of `EmptyText`.** The row holds the
  [`EmptyText`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/QuickPick/Nickelony.Toolkit.QuickPick/IQuickPickProvider.cs)
  of the provider, whose default the member states, cannot become active, and accepts nothing. An empty query shows no
  such row, and neither does a query whose answer failed.
- **A group puts items under a separator.** Items with one `QuickPickGroup.Id` form a run. Runs are listed by
  `QuickPickGroup.Order`, lowest first, and runs of equal order by the position of their first item.
- **A group without a `Label` draws no separator.** `ShowCount` appends the number of items the run shows. A
  WPF list exposes separators and messages to automation as text, not as an item that a client can select.
- **`AcceptAsync` runs after the session closed.** The action may open the next session, such as a dialog or
  another quick pick.
- **`Preview` and `CancelPreview` work as a pair.** The controller calls `Preview` when the active item changes.
  When the session ends without an accept, it calls `CancelPreview` once, and the provider restores what the
  preview changed. An accept never calls `CancelPreview`, so the accept keeps the preview.
- **`OnDeactivated` ends a stay in the mode.** The controller calls it once after the session ended, with or without
  an accept, and after the typed text switched to another mode.
- **`OnDeactivated` follows `CancelPreview` and precedes `AcceptAsync`.** When the session ends without an accept,
  or typed text leaves the mode, `CancelPreview` runs first and `OnDeactivated` second. An accept never calls
  `CancelPreview`, so `OnDeactivated` runs before `AcceptAsync`. A provider releases what it kept for the stay in it,
  such as a request in flight.
- **`QueryDebounceDelay` sets how long typed text rests before a query.** A mode that costs a request to a
  server returns a longer delay than the controller's, and `null`, the default, keeps the delay of the
  controller.
- **`ItemsChanged` asks the controller for a new list.** A provider whose candidates change by themselves, such as
  `FileQuickPickProvider` after a file was created, raises it on any thread. The controller listens while the
  provider is the mode of the open session and maps each raise to `RequestRefresh`; the default event is never
  raised, so a provider that does not implement it needs no change.
- **`InitialActiveKey` names the item that starts active.** The controller reads it when the first answer of a
  session arrives and starts on that item, or on the first selectable item when no row has the key. Later
  answers keep the active item, and `null`, the default, names none.
- **A host hook that may touch the UI runs on the dispatcher thread.** The library calls it before its first
  `await`, or after an `await` that resumes on the captured context (`.ConfigureAwait(true)`), and the doc of
  each hook parameter names its thread ([C18](https://github.com/Nickelony/Toolkit/blob/main/CONVENTIONS.md)).

A provider that keeps recent items returns a `RecentGroup`. The controller then records each accepted key and
lists the recent items first under that group, in the order of use. A host that keeps the keys between runs
passes an `IQuickPickRecentStore`, whose two asynchronous members load and save a document of keys per mode. The
controller owns the order and the capacity (`MaxRecentItems`), so a store only reads and writes, as
`JsonQuickPickRecentStore` of `Nickelony.Toolkit.Settings.QuickPick` does over a [settings file](SettingsGuide.md).
`InMemoryQuickPickRecentStore` keeps the keys for the life of the process, and any thread may call it. A controller
loads its store once, when it is created, so a controller created later with the same instance starts with what the
earlier ones saved; two controllers that live at the same time each keep their own list, and the later save replaces the
earlier one. A controller created without a store keeps its own.

A store that cannot read its document throws `InvalidDataException`, as the key-binding override store does, and one
that cannot open it now throws the `IOException` or the `UnauthorizedAccessException` of the open. The controller
reports it to its fault callback, lists without recent items and saves nothing, so the document it could not read
stays as it is. A store that prefers a fresh start returns an empty document instead. A save that throws, and a save
that returns `false`, are reported the same way. The keys stay in memory for the session, so the next accept saves the
whole document again. `SaveAsync` takes a token, as `LoadAsync` does: the controller passes `CancellationToken.None`,
because a requested save runs to its end. Members added to `IQuickPickRecentStore` after 1.0 arrive as default
interface members, so a store that the host wrote keeps compiling.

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
- **`MaxItems` bounds the list after the ranking.** The ranker keeps the best `MaxItems` candidates of
  each group, sorts those, and builds the highlight ranges of the listed rows only, so a loose query over many
  items costs one score per item. A list of many items is ranked on a pool thread, and a newer query cancels
  the ranking between two candidates.

The highlight ranges of an item are `MatchRange` values of `Nickelony.Toolkit.FuzzyMatching`, so a provider that filters by itself
sets them with the type its own matcher returns.

## Drive the controller

The controller presents nothing, so a host with its own window reads `State` when `Changed` is raised and
calls the members below for the input of the user. Every member in the table runs on the dispatcher thread,
which is the thread that created the controller, except `RequestRefresh`.

| Member | Effect |
| --- | --- |
| `Open(text)` | Starts a session with the text, replacing an open one. The first query starts at once. |
| `SetModes(modes)` | Replaces the set of modes, checked as the constructor checks it, from the next `Open`. An open session keeps the modes it started with, and the recent items stay, because they are kept by prefix. |
| `SetText(text)` | Changes the text, as typing does. The query starts after the `QueryDebounceDelay` of the mode, or of the controller when the mode sets none. |
| `MoveActiveRow(delta, wrap)` | Moves the active row over the enabled items, skipping separators. |
| `SetActiveRow(index)` | Makes an enabled row active, as a click does. |
| `AcceptAsync(openToSide)` | Waits for the answer to the typed text, closes the session, then calls the provider. `openToSide: true` sets `QuickPickAcceptRequest.OpenToSide` for the provider, as Ctrl+Enter or a Ctrl-click does in the window. |
| `Dismiss()` | Ends the session without an accept and cancels the preview. |
| `Refresh()` | Runs the query again and keeps the item that is active when the answer arrives, unless typed text still waits for its answer. |
| `RequestRefresh()` | Asks for `Refresh()` from any thread, such as the pool thread that raises `ItemsChanged`, which the controller already maps for the open mode; the dispatcher thread runs it, and a disposed controller ignores it. |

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
  - The first interim list of a session starts on `InitialActiveKey`, and a later one keeps the active item.
    After `Refresh`, the first interim list keeps the item that is active.
  - The answer starts on its first item unless the user made a row active while the interim lists were on
    screen, and then it keeps that item.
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
- **The controller disposes neither its providers nor the recent store.** A host disposes a provider that
  implements `IDisposable`, such as `FileQuickPickProvider`, after it disposes the controller, and it disposes the
  presenter before the controller.

## The popup

`QuickPickPresenter` of `Nickelony.Toolkit.QuickPick.Wpf` or `Nickelony.Toolkit.QuickPick.Avalonia` shows a
`QuickPickBox` in a popup, placed against a host element, which is a `UIElement` in WPF and a `Control` in
Avalonia. The box is a text box over a virtualized list in a frame. The presenter takes optional
`QuickPickPresenterHooks`, and a host reaches the box through `QuickPickPresenter.Box`:

- **The keys.** Up and Down move the active row and wrap, Page Up and Page Down move it by
  `QuickPickBox.MaxVisibleRows` rows without wrapping, Enter accepts, Ctrl+Enter accepts with
  `QuickPickAcceptRequest.OpenToSide`, and Esc ends the session.
- **The clicks.** A click on a row accepts it, with `OpenToSide` when Ctrl is held. On macOS the Avalonia
  presenter reads Cmd for both.
- **The rows.** The matched characters of the label and of the description are bold. A host that draws its own
  list reads `HighlightSplitter.Split` of `Nickelony.Toolkit.FuzzyMatching` for the `HighlightRun` values, highlighted
  and plain, of a text.
- **The dimmed parts.** The description, the detail, the trailing text, the separators and the empty row are
  drawn at reduced opacity, and a disabled item is dimmed as a whole.
- **The hooks.** `ResolveIcon` maps the `IconKey` of an item to an image for the default row. A hook that
  throws leaves the row without an icon, and `ReportFault` receives the exception.
- **The placement.** The box hangs from the top of the host at `TopOffset` and is centered on it, and a host
  narrower than the box gets a box that fits.
- **Screen readers.** The name of the input is the placeholder of the active mode, and the name of a row is
  its label, description and trailing text, separated by commas. A host that draws its own list reads
  `QuickPickRow.AccessibleName` for that text.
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
| The row under the pointer | `QuickPickBoxRowBackgroundHover`, which is not drawn over the selected row and which a heading, a message and a disabled item do not take |
| The look of the rows and of their list | A style in WPF or a control theme in Avalonia for `QuickPickRowList`, the list of the default template, which has a style of its own so the `ListBox` style of a host does not reach it and pad or frame the rows |
| An opacity of the dimmed text, of a disabled row or of the placeholder | `QuickPickBoxRowOpacityDimmed`, `QuickPickBoxRowOpacityDisabled` and `QuickPickBoxPlaceholderOpacity`, which are `double` resources |
| The number of rows, the height of a row, the distance from the top of the host, the width | `MaxVisibleRows`, `MinRowHeight` and `TopOffset` of `Presenter.Box`, and its standard `Width` |
| The frame | The standard `Background`, `BorderBrush`, `BorderThickness`, `CornerRadius` and `Padding` of `Presenter.Box`; the radius defaults to `0` |
| The input | The keys `QuickPickBoxInputBackground`, `QuickPickBoxInputBorderBrush` and `QuickPickBoxInputForeground`, which no theme defines, or the properties `InputBackground`, `InputBorderBrush` and `InputForeground` that the default style sets from them; `InputPadding` for the space around the text, and `PlaceholderMargin` for the placeholder |
| The shadow | In WPF, the `Effect` that the default style sets on the box, which a local value or a style of the host replaces or clears. The Avalonia box has none |
| The structure | A `Template` in WPF or a `Theme` in Avalonia that names the parts `PART_Input`, `PART_Placeholder`, `PART_BusyBar` and `PART_List` |

The input takes the `Background`, `BorderBrush` and `Foreground` of the box until a host sets a color for the input, so a
host that maps only the keys of the box colors the whole control. A host that sets a key or a property of the input colors the
input apart from the box, and clearing the property gives the input the color of the box again. A host that wants a rounded
frame with a shadow sets `CornerRadius` to `6` and, in WPF, `Effect` to a `DropShadowEffect`.

A template without a part leaves the behavior of that part off. The box shows the busy bar while the controller waits for a
provider (the state `IsBusy`), the list while there are rows (`HasRows`), and the placeholder while the input is empty
(`HasText`). A WPF template triggers on these properties, and an Avalonia theme selects `:busy`, `:has-rows` and `:has-text`.
Narrowing the host makes the presenter set the `MaxWidth` of the box, so a `Width` that a host sets is a wish that the host
element can reduce.

### The template of a row

The default theme draws the rows with one layout for each `QuickPickRowKind`: an item with its icon, label,
description, detail and trailing text, a separator, and the message of an empty list. The presenter wraps each
`QuickPickRow` in a `QuickPickRowModel` and hands the model to the layout as its data context, and a host sets
`QuickPickBox.ItemTemplate` to draw every row with a template of its own. The model reads as follows:

- **`Text`** is the label of an item, the text of a separator or the message, and `TextRuns` cuts the label at its highlight
  ranges into plain and highlighted `HighlightRun` values.
- **`Description`, `Detail` and `TrailingText`** are `null` when the item has none, so a template hides the element of a text
  that is `null`, and `DescriptionRuns` cuts the description the way `TextRuns` cuts the label.
- **`Icon`** is the image that the `ResolveIcon` hook returns for the item. The hook runs when a template first reads the
  property, and the model keeps the result.
- **`IsDeprecated` and `IsDisabled`** carry the states that strike the label through and dim the row.
- **`Row`** is the `QuickPickRow`, for anything the model does not repeat, such as the `Tag` of the item.

A host that shows a box without a presenter, such as a preview or a test, creates the models itself and sets
`QuickPickBox.Rows`. The optional second argument of the constructor resolves the icons, as the `ResolveIcon` hook does:

```csharp
var box = new QuickPickBox { Rows = [new QuickPickRowModel(QuickPickRow.ForItem(new QuickPickItem("save", "Save File")))] };
```

A template draws highlighted text with the `QuickPickBox.HighlightRuns` attached property, which fills a `TextBlock` with the
runs of the model and draws each highlighted run bold:

```xml
<TextBlock local:QuickPickBox.HighlightRuns="{Binding TextRuns}" />
```
