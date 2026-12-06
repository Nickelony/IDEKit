# Language-features completion popup

This page of the [language-features guide](EditorLanguageFeaturesGuide.md) owns the completion popup: the
rules that show, size, and close it, the requests and late answers that refresh it, and its tooltip.

## The completion popup

The completion list is shown in a `CompletionPopup`, a popup that stays open when the user clicks elsewhere.
The table below lists the rules that close it and the owner that applies each rule. The popup refuses the
keyboard focus, so the text area keeps it, and the mouse wheel over the editor scrolls the list.
`ConfigurePopup` hands the host the popup. Its `CompletionList` carries the font, the item template and the
other list settings, for example `popup.CompletionList.FontSize = editor.FontSize`. A closed popup is never
shown again.

The popup sits below the line that holds the start of the replaced text, with its left edge at that start. It
sits above the line when it does not fit below. It places itself again when the editor scrolls, and it closes
when the line leaves the view. The bindings differ where the engines do:

| | WPF | Avalonia |
| --- | --- | --- |
| Host | A `Popup` window of its own. The popup places itself against the work area of the monitor that holds the line, so a window on a second monitor, at any scaling, is placed against its own monitor. | A `Popup` that Avalonia shows as a window of its own. It flips and slides inside the work area of the screen, so it can leave the editor's window. Where the platform has only overlays, such as a single-view lifetime, the popup sits in the overlay layer of the editor's window and never leaves it. |
| Font | The system message font, so a host that wants the editor's font sets it in `ConfigurePopup`. | The font of the application, which a host sets in `ConfigurePopup` the same way. |
| Window moves | The popup places itself again, and checks its line again when the window resizes. | The popup moves with its window, and checks its line again when the window resizes. |

While the popup is open, the text area offers each preview key press to its list before any command binding
runs:

- Up, Down, Page Up, Page Down, Home and End move the selection, and Enter and Tab insert the selected item.
  A key that arrives before the list selected its best match selects an item first. On Avalonia the engine applies
  its own choice in a queued job that the key never runs, so the popup picks the item the same way: the highest match
  quality of the typed word, then the highest priority, then the earlier item. A list with nothing to insert closes,
  and the key reaches the editor as it does without a popup.
- Esc closes the popup.
- Every other key, typed characters and Backspace included, reaches the editor. The caret that the key moves
  filters the list by the text between the start of the range and the caret.

A click on an item selects it, and a double click inserts it, in every binding. Setting
`CompletionPresentationOptions.AcceptOnSingleClick` makes a single click insert it instead.

The commit characters of the selected item insert it as the character is typed, through the policy that
`CompletionPresentationOptions.AcceptOnCommitCharacters` turns on.

The popup closes by these rules:

| Rule | Owner |
| --- | --- |
| Esc, or the text area popping its stack of input handlers, as it does when the host sets another active input handler | `CompletionPopupInputHandler` |
| The caret leaves the range from the start offset to the end offset | `CompletionPopupSession` |
| A removal ends where the range starts, such as Backspace after the character that opened completion | `CompletionPopupSession` |
| The text area replaces its document; the controller dismisses the presenter for the same event | `CompletionPopupSession` |
| The text area loses the keyboard focus, or its window deactivates or minimizes, checked after the pending input | `CompletionPopupSession` |
| A pointer button goes down in the text area outside the popup, which ends the completion as a click that moves the caret does | `CompletionPopupSession` |
| The text area unloads, or the line scrolls out of view | `CompletionPopupSession` |
| An item is inserted by Enter, Tab, a click or a commit character; the popup closes before the item completes | `CompletionPopup` |
| The filtered list is empty and `DismissWhenEmpty` is on | `CompletionPresenter` |

A close by any rule except the empty list ends the completion session. The presenter invalidates the
controller's requests, so the answer of a request in flight does not reopen the popup.

## Completion popup sizing and tooltips

The completion popup sizes to its items under its own item template, font and chrome. The
`CompletionPopupOptions` of the presentation set the limits. The presenter measures the font that the list
carries, and a host sets that font in `ConfigurePopup`. On WPF the list carries the system message font, not
the font of the editor, so the first open measures the font that the open popup draws:

- The presenter lays the items out in a probe list. The probe copies the item template, the item container
  style, the font, the border and the scroll bar rules of the popup's list, so each of them is part of the
  width.
- `MinWidth` and `MaxWidth` clamp the measured width, both including the popup chrome. The presenter
  constructor rejects a presentation whose `MaxWidth` is smaller than `MinWidth`.
- `MaxHeight` caps the content-driven height, and it decides whether the list needs a scroll bar.
- The probe holds a bounded number of items, the ones with the longest display text, because a list lays out a
  template instance for each item it shows.
- A list at or below that bound is measured whole, so the cost of an open or a refresh does not grow with the
  length of the list.
- The display text of an item is its displayed content. A host whose template shows more, such as a detail
  beside the label, supplies `GetDisplayInfo` so that those items are among the measured ones.

All numeric options are validated. The popup frame takes its colors and border from the
`LanguageFeaturesResourceKeys` keys that start with `CompletionPresenterPopup`. A switch of the theme variant
therefore restyles an open popup, and a host overrides a key to change the frame. The row under the pointer takes
`CompletionPresenterRowBackgroundHover` unless it is selected. In WPF the key is transparent by default, so a host
that wants a hover that the platform theme does not draw gives it a color. In Avalonia the theme gives the key no
value, and the hover of the platform theme shows until a host defines the key; the popup reads it when it opens, when
its theme variant changes and when its resources change, and the key then wins over that hover.

`ConfigurePopup` runs before the presenter sizes the popup, on every open and on every in-place refresh. An
item template, a font or a border that the hook sets therefore reaches the width. A host that needs an exact
width sets `MinWidth` and `MaxWidth` to that width. On Avalonia the probe sits in the overlay layer of the
editor's visual root for the duration of the measurement, because a list lays out its items only while it is
attached.

The presenter owns the tooltip of the popup, which [the completion tooltip](#the-completion-tooltip)
describes. Its resolve debouncer is created at construction, and each selection change arms it, so
`ResolveDescriptionAsync` descriptions work even when nothing schedules a request. A selection change shows
the description of the selected item at once, without waiting for the debounce. String descriptions render in
a wrapping `TextBlock`, and `null` descriptions keep the tooltip hidden.

Without a `ResolveDescriptionAsync` hook, the tooltip resolves the selected item of the default
`CompletionItemAdapter` itself. The documentation that a language server sends with `completionItem/resolve`
therefore reaches the tooltip with no host code:

- The resolve runs once the debounce settles. It covers the selected item only, and it calls the item's own
  resolve callback. An item without a callback, and an item of a host's own completion data, resolve nothing.
- Each item resolves at most once per list. Its commit shares the result, so reselecting it shows the kept
  result and sends no second request. A failed or canceled resolve is not kept, so the next selection asks
  again.
- The resolved item's `Documentation` replaces the shown description, rendered by its kind. A resolved item
  without documentation leaves the shown description in place.
- A failed resolve leaves the shown description in place, and it is logged as the tooltip's other failures
  are. A resolve that a newer selection canceled is not.
- When `ResolveDescriptionAsync` is set, it wins, and the item's callback never runs.

A Markdown documentation renders through the host's Markdown renderer, as a hover does, because the binding
references no renderer:

```csharp
// markdownTheme and MarkdownRenderer are host code, because the binding references no Markdown renderer.
var hooks = new CompletionPresenterHooks
{
    BuildMarkdownContent = markdown => MarkdownRenderer.CreateContent(markdown, markdownTheme)
};
```

- The default adapter's `Description` stays the Markdown text. The tooltip reads the documentation with its
  kind beside it. The returned element replaces the text in the same selection change, so the raw Markdown is
  never drawn.
- A documentation of the plain-text kind, an item that is not a `CompletionItemAdapter`, and a tooltip without
  the hook show their text in the wrapping `TextBlock`. So does a Markdown documentation whose builder returns
  `null` or throws, and the failure is logged.
- A resolved documentation follows the same rule by its kind. That holds whether the item resolved itself or a
  `ResolveDescriptionAsync` result is a `MarkupContent`, so a host resolver returns the resolved item's
  `Documentation`.
- The element is built once per documentation. The selection change builds it, and the debounced pass and the
  resolved result reuse it while the documentation stays the same, until the popup closes.
- `CurrentPresentation.TooltipContent` reports what the tooltip was given: the `MarkupContent` of a Markdown
  documentation while the hook is set, a `MarkupContent` that a host resolver returned, and otherwise the
  item's text.

The tooltip is placed by `CompletionPresentationOptions.TooltipPlacement` and `TooltipHorizontalOffset`. They
always apply to the item list that the tooltip is anchored to. The colors, border and padding of the tooltip
are the `LanguageFeaturesResourceKeys` keys that start with `CompletionPresenterTooltip`.

The rendered Markdown of the tooltip reads those keys, not the ones that the hover gives the renderer, so the text of
the documentation pairs with the background of the tooltip whatever theme colors the hover has. When the tooltip shows
the element that `BuildMarkdownContent` returned, it gives the keys of the Markdown renderer the values of
`CompletionPresenterTooltipForeground`, `...LinkForeground`, `...MarkdownBorderBrush`, `...CodeBackground` and
`...MutedForeground` through `EditorThemeColorApplier.AliasKeys`. The values are copies that the tooltip takes each time it
shows a documentation, so a theme change reaches the tooltip at the next selection. A host that sets one of the
renderer keys on the tooltip itself, in `ConfigureTooltip`, has the value replaced.

`ConfigureTooltip` runs after the placement, so a host can make a final change to the tooltip. It runs only
when a popup opens, not when an open popup refreshes in place.

After a popup opens, the best-matching item is selected. A preselected item (LSP's `preselect`) that survived
filtering wins and is scrolled into view, because the engine's selected-item setter does not scroll. The flag
is read through `ICompletionPreselection`, which the default adapter implements.

`PopupClosed` on the presenter's `PopupPresenter` is raised exactly once per shown popup. That holds whether
the popup closes through `Close`, through `Dispose`, or by being replaced with a popup for a new range.

## Completion requests and directives

Create the presenter and then the controller on the editor thread, and let the `using` declarations dispose
them in reverse order at the end of the scope. A directive that the host computes outside a request is applied
with `CompletionPresenter.ApplyDirective`.

```csharp
// Also import the binding's Completion namespace.
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;

using var completion = new CompletionPresenter(editor.TextArea, CompletionPresentationOptions.Default);

using CompletionController controller = CompletionControllerFactory.Create(
    editor.TextArea,
    documentUri: DocumentUri.FromLocalPath("C:/scripts/main.lua"),
    provider,
    completion);

// RequestAsync asks the provider at the caret, applies the directive, and reports whether a popup opened.
bool applied = await controller.RequestAsync();
```

`RequestAsync` starts the request as the latest one, with a snapshot of the document and the caret. The kernel
then computes the `CompletionSessionDirective` from the provider's items and the word before the caret. A
superseded or canceled result is discarded, and so is a result that arrives after the `GetContextVersion`
value changed. A result that arrives after typing follows the [late-answer
rule](#answers-that-arrive-after-typing).

`RequestAsync` applies the directive on the editor thread through the dispatcher, even when the continuation
already runs there.

A request that a newer request, `CancelInFlightRequest` or the disposal canceled, and a provider or callback
failure, are contained, and they report `false` rather than throwing. A failure is also logged. The cancellation
of the `CancellationToken` that the caller passes to `RequestAsync` is the exception: it ends the task as canceled.

A host that runs its own request steps, such as extra provider round trips or several sources, puts them in
its `ICompletionProvider`, which receives the request's token. A host can instead pass a kernel with its own
`CompletionWordLocator`, which returns the `CompletionWordSpan` of the word at the caret, and its own
`CompletionItemFilter`.

A failed request leaves an open popup as it is. An answer without items closes the popup, because a popup that
keeps the items of an earlier position commits the wrong text. Set
`CompletionControllerOptions.CloseOnEmptyAnswer` to `false` to keep the popup.

An answer whose items the word filtered out leaves the popup as it is under either setting, unless the
presenter does not filter its list (`FilterList` is `false`). That list would keep items that no longer match
the word, so the answer closes it then.

A close that `CompletionPresenter` performs while it applies an answer, such as opening, replacing or emptying
the popup, keeps a request that newer typing scheduled. A server that truncates its list is therefore asked
again for the word typed since. A close by the user, and `CompletionPresenter.Dismiss`, cancel that request.

`ApplyDirective` maps the directive's items through the `CompletionDataFactory` hook when it is set, and
through the built-in `CompletionItemAdapter` otherwise. Plain label, description and insert-text items
therefore need no host mapper. A host that already holds shared `CompletionItem` instances wraps them with
`CompletionSessionDirective.Open(items, replacementRange)` and calls `ApplyDirective`.

`ApplyDirective` throws `InvalidOperationException` when the factory returns `null` for an item. A host
therefore maps only shapes that it can present.

An empty item list reports `false` without mapping anything. A `NoMatches` directive, whose
`AllItemsFilteredOut` is `true`, also reports `false`. The current word filtered every candidate out, and the
user is still typing, so the popup stays as it is. The popup stays as it is, unless the presenter does not
filter its list (`FilterList` is `false`). In that case the directive closes the popup.

The directive's item set is the shared session kernel's answer for the typed word. The engine's list re-filters
and ranks the same collection for display. The default adapter exposes the item's `FilterText` as the engine's
filter key, so both matchers read the same text.

The split is deliberate. The kernel owns the session directives, and the engine owns the list presentation.
That is why both filters must agree on the same key.

## Answers that arrive after typing

A provider can answer after the user has typed on. A trigger character requests at once, and the letters typed
right after it arrive before the server answers. `RequestAsync` therefore compares the answer's word with the
word at the caret when the answer arrives. It uses the kernel's `CompletionWordLocator`, as VS Code does:

- **The answer stays valid** while the word at the caret starts where the answer's word started, reaches
  at least as far as it did, still begins with its text, and follows the same text on its line.
- **It then opens on the word as it stands now.** The popup spans the text typed since the request, and the
  kernel filters the answer's items by that word again, with its configured filter. The list then holds the
  items that match the word, whichever filter the engine applies.
  - An answer that no item matches any more is a `NoMatches` directive.
  - For example, an answer for `string.` with `re` typed after it opens the items that match `re`. With the
    caret moved back between `r` and `e`, it opens those that match `r`.
- **Any other change discards the answer.** A space or a line terminator after the word fails the test, and so
  does a move to another word.
  - A move back into the word the answer was computed for fails it too, and so does an edit before the word.
  - An edit before the word on its line fails it even when it keeps the length of the text, so `a.fo` replaced
    by `b.fo` discards the answer for `a.fo`.
  - `RequestAsync` reports `false` and leaves an open popup alone.
- **A commit replaces the typed text too.** When an item's range ends before the caret, the commit replaces
  from the range start up to the caret. It never reaches past the live completion segment's end, so `string.`
  plus `re` and the item `rep` commit `string.rep`.
- **The insert range of an `InsertReplaceEdit` keeps the text after the caret** when the segment spans the
  whole word. A range that reaches the caret or passes it is used as is.

`ApplyDirective` applies the directive it is given and checks none of this. A host that applies its own
directives therefore discards a stale one itself.

### Carrying edits through the typing

`FormattingService.FormatDocumentAsync` reports a document that changed while the provider worked as `Stale`.
A host that passes an `EditorChangeTracker` of the editor lets the answer's edits move through the typing
instead:

```csharp
using var changeTracker = new EditorChangeTracker(editor.GetCodeEditor());

FormattingOutcome outcome = await formatting.FormatDocumentAsync(editor.GetCodeEditor(), provider, documentUri, options, editorTracker: changeTracker);
```

The tracker records each change of the document in an engine-free `ChangeTracker` of `Nickelony.CodeKit.Text`.
`ChangeTracker.TryMap` moves a prepared batch from the version that a request captured to the text now:

- **An edit moves** with a change before it, so a formatting answer for line 10 still lands on line 10's text
  after a line is typed above.
- **Text typed at either end of an edit stays outside it**, so the edit keeps replacing the same text. Text
  typed at the offset of an empty edit moves the edit after the typed text.
- **A change that overlaps the replaced text refuses the whole batch**, and the outcome is `Stale`, as it is
  without a tracker.
- **A document the editor swaps resets the tracker**, so every earlier version is refused.

A mapped edit replaces the same text, but its surroundings changed. An answer that depends on them, such as a
rename, therefore keeps the refusal. The service maps an edit only where a host opts in. It refuses a moved
edit whose replaced text differs from the text that it replaced in the request.

The check compares text only. Formatting edits mostly replace whitespace that recurs everywhere, so a tracker
that missed a change can still move an edit onto other whitespace. A long-lived tracker grows with every
change until `ChangeTracker.DiscardBefore` forgets the versions that no request can still ask for.

## Refreshing an open popup

`OpenOrRefresh(items, replacementRange)` takes the range that the chosen item replaces. The shared
`CompletionSessionDirective` type carries the same range on every directive that has items, so `ApplyDirective`
never receives a partially populated directive.

When a popup is open and the requested range starts where the open popup starts, the popup is refreshed in
place. Its end offset and item list are updated, and the list is re-filtered for the new query. That holds
even when the query did not change, including the empty query. The initial selection is re-established, with
no close and reopen flash and no second `PopupClosed` report.

Offsets beyond the document end are clamped.

A refreshed popup whose filtered list is empty closes itself when the popup option `DismissWhenEmpty` is on.
The call still reports `true`, because the refresh was applied.

A different start offset starts a new session. The old popup closes, reporting the closure, and a new one
opens for the new range.

- A `null` entry in the item collection is dropped, because a `null` item would throw inside the list's
  filtering and rendering.
- An empty collection reports `false` without opening or refreshing a popup. So does a text area without a
  document, because the replacement range cannot be anchored.
- After an open, the initial selection is established on the dispatcher at `ContextIdle` priority. A refresh
  re-selects synchronously as part of its re-filtering.
- A preselected item that survived the filtering wins over the best match and is scrolled into view.

## The completion tooltip

The `CompletionPopup` creates the tooltip that shows the documentation of the selected item, and it exposes
the tooltip as `Tooltip`. The popup styles the tooltip by key on WPF and by a style class on Avalonia. The
presenter is the only writer of the tooltip. It places the tooltip, shows a description when the selection
changes, and replaces the description with the resolved documentation when the debounce settles. The tooltip
closes with the popup.

On Avalonia the tooltip is a `ToolTip` control in a popup of its own, placed against the list. That popup is a
window of its own, nested in the popup window of the list, or an overlay popup where the list sits in the
overlay layer. When there is no room on that side of the list, the engine places the tooltip on the other
side.
