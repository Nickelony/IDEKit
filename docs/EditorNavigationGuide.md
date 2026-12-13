# Find, bookmarks and navigation history

This page owns find and replace, the overview ruler and minimap, the wheel zoom, bookmarks and navigation
history; the [editor guide](EditorGuide.md) owns the conventions that apply to them.

## Find and replace

`FindReplaceOperations` runs a `RegexFindQuery` over a string and has no document or UI dependency.
`RegexFindQuery.From` turns the `FindQuery` of a find box into one. The rules that the signatures do not show:

- **An empty pattern is no search text.** The helpers report no match instead of matching at every position,
  and `ReplaceAll` returns the text unchanged.
- **The helpers own the search direction.** A non-empty pattern with `RegexOptions.RightToLeft` throws an
  `ArgumentException`.
- **A finite `MatchTimeout` can throw.** A zero timeout means no timeout. A match attempt that exceeds a
  finite one throws `RegexMatchTimeoutException`, and for `FindAllMatches` the exception surfaces while the
  collection is enumerated.
- **A helper throws `NotSupportedException` when `RegexOptions.NonBacktracking` cannot run the pattern.** The
  record checks nothing, so the helper that builds the expression reports it.
- **`ReplaceAll` reads the replacement as a substitution pattern.** `RegexFindQuery` keeps no literal-replacement
  switch, so a literal find from `RegexFindQuery.From` still reads `$1` or `$$` in the replacement. A caller that
  replaces as a find box does escapes `$` as `$$` for a literal query; `FindController` inserts the replacement of a
  literal query as plain text.
- **`FindPreviousMatch` rescans from the start of the text on every call.** A host that steps through many
  matches enumerates `FindAllMatches` once instead.

### Searching

`FindController` holds the state of a find box over a text, so a host writes no navigation or counter code of
its own:

- **A query matches exactly.** `FindQuery` carries the text and the case, whole-word and regular-expression
  switches. The controller has no fuzzy matcher, because a replacement must change what was matched.
- **A CRLF is one line break.** `^` and `$` match at each line of LF and CRLF text, and `\n` outside a class
  matches a whole CRLF. A match never starts or ends between the CR and the LF of one line break, so a
  replacement never leaves a lone CR or LF: replacing `\n` with a space turns `a\r\nb` into `a b`.
- **`.` and a class such as `\s` can still match a CR.** A match that would end after such a CR gives way.
  `FindPatternBuilder` of `Nickelony.Toolkit.FindPattern` carries the rule for a host that builds its own
  query, and the folder search of `Nickelony.Toolkit.FileSearch` builds its expression with it.
- **A find that cannot run is reported, not thrown.** A malformed or runaway pattern sets `FailureKind` and
  `FailureMessage` and leaves `Matches` empty. A replace that fails, because the result is too large or a match
  attempt timed out, sets them and keeps the matches. The failure stays until the next evaluation.
- **A slow search continues off the UI thread.** A controller made with a dispatcher gives a search a
  `MatchBudget` on the calling thread. A search that runs past the budget continues on a pool thread under the
  cap of `MatchTimeout`. A controller without a dispatcher runs the whole search under the cap.
- **A search in progress shows no matches.** `IsSearching` is `true` and `Matches` is empty until `Changed` is
  raised on the dispatcher. A change of the query, the scope or the text ends the search that runs.
- **The match list is bounded.** `Matches` holds at most `MaxMatches` matches, and `HasMoreMatches` says
  the text holds more. `GetReplaceAllEdits` still covers every match.
- **`MoveToNext` and `MoveToPrevious` wrap around the text.** They take the editor selection and move past the
  current match, so repeated calls walk through the matches. A zero-width match at the caret is skipped once
  it is current.
- **`ScopeRange` limits the matches to a range**, such as the selection, and a match that crosses its end is left
  out. A host that edits the text assigns the moved range and the new text together with `SetText`, which
  evaluates once.
- **`Changed` runs on the calling thread, before the call returns.** A setter, a move or a replace member raises it
  synchronously, and a handler may call the controller again. With a dispatcher, a search that went to the
  background raises it again later on the dispatcher thread, when the search completes.
- **A controller that a host created is disposed when the host is done with it.** `Dispose` ends a search that runs
  in the background, drops its late result, and makes the controller inert: a setter clears the matches, the moves
  and the replace members return their empty default, and nothing raises `Changed`. The controller of a find bar
  belongs to the bar.

### Replacing

- **A replace-all has a size bound.** `GetReplaceAllEdits` refuses a result that would pass
  `MaxReplaceResultCharacters`. It returns no edit and sets `FailureKind` to `ResultTooLarge`, with the reason in
  `FailureMessage`. The refusal leaves the matches, so the current match still replaces, and the next change
  of the query or the text clears it.
- **A replacement is a batch of one edit per match.** `GetReplaceAllEdits` and `GetReplaceCurrentEdit` build
  `TextIncrementalEdit` values. The host applies them as one batch, so the replacement is one undo step, and
  anchors move per match.
- **The replacement text follows the query.** Both methods take the replacement text as an argument. In a
  regular-expression query it is a substitution pattern, and `preserveCase` gives a replacement the case shape
  of its match. `ReplacementCase.Apply` of `Nickelony.Toolkit.FindPattern` holds that rule, and the
  `preserveCase` parameter of `FileSearchOperations.PlanReplacement` applies it to a folder search.

### The find bar

Each binding ships a `FindMatchRenderer`, which paints the matches of the visible lines and marks the current
one below the selection. It also ships a `FindBar` over one shared body. The host places the bar over the
editor. The bar handles Ctrl+F, Ctrl+H, F3 and Shift+F3 itself, unless `HandleEditorKeys` is off for a host
that routes strokes through a key binding service.

The bar is a lookless control, and the renderer reads its fills through the text view. So the keys of
`EditorResourceKeys` color both, and they follow a switch of the theme variant, as the [theming
guide](ThemingGuide.md) says. The bar is a group named `Find and replace`. Each field and button has a name
for what it does, such as `Find`, `Replace` and `Match Case`, because the control shows an icon. The bar shows the
find widget of Visual Studio, in three rows:

- **The first row** holds the chevron that shows the replace row, the query box with a clear button and the recent
  queries, the split button, and the close button. The split button is one frame with a divider between its two
  halves. The main part repeats the last step, and the arrow opens a menu of Find Next, Find Previous and Find All, each
  with an icon.
- **The second row** shows with the replace row. It holds the replace box with the recent replacements, Replace and
  Replace All.
- **The third row** holds the switches for match case, whole word, regular expression and, while the replace row
  shows, preserve case, then the list of scopes and the counter. The grip at the bottom left corner sets the width.

The facts that the layout does not show:

- **The rows are 24 pixels high and 4 pixels apart,** and a hidden replace row takes no room. The chevron is as high
  as the boxes, and a focused box changes the color of its frame and never its thickness, so nothing moves. The find
  box and the replace box end at one edge, because the buttons after them share one column, and Replace All sits under
  Close.
- **The template sets the size and the margin of every part,** the buttons, the switches, the boxes and the list of
  scopes, the padding of the buttons and the boxes, and the focus cue of a box is its frame. A WPF style that a host
  maps to one of the style keys changes the look of a part and never the layout, so a button style with a larger
  height, minimum width or padding leaves the rows, the chevron and the buttons inside the boxes where they are, and
  a focus visual of the style draws nothing over a box.
- **The boxes show a placeholder** while they are empty, `Find` and `Replace`.
- **The counter reads `No results`, `3 of 12` or `?`.** `No results` shows for an empty query too, and it takes the
  problem color only for a query that found nothing. `?` stands for a position that is unknown while a search runs
  or no match is current.
- **A control with nothing to act on is disabled.** The find next button needs a match, or a scope that spans
  documents, and keeps the state of the last count while a search runs in the background, so a button that holds the
  focus does not lose it to a keystroke. The replace buttons need a query and the replace row. The clear button needs
  text in the query box, and the Find All item of the menu needs a query and a host.
- **A read-only editor takes no replace row.** The bar hides the row whichever way it was opened, Ctrl+H opens the find
  row only, and the replace keys and buttons do nothing. The public `ReplaceCurrent`, `ReplaceAll`,
  `ReplaceCurrentAsync` and `ReplaceAllAsync` still write when a host calls them, because the read-only state blocks
  the user's path and a call is the host's own decision, as the document API of the engine behaves.
- **The two replace controls have two names.** The box is `Replace`, and the buttons are `Replace (Enter)` and
  `Replace All (Ctrl+Alt+Enter)`. The counter is a live region that announces the results of the query, and not an empty
  query or the `?` of a running search.
- **The main part of the split button repeats the last step, and so does Enter in the query box.** After Find Previous
  from the menu, Shift+Enter, Shift+F3 or `FindPrevious`, the button draws `FindBarPreviousIconGeometry`, is named
  `Find Previous`, and the button and Enter step backward. A step forward (Find Next from the menu, F3 or `FindNext`)
  turns both back. Shift+Enter and Shift+F3 always step backward, and F3 always steps forward. The two halves of the
  button share one frame and a divider, a hover fills a half up to them, and the keyboard focus of the main part colors
  the frame. `StepsBackward` reports it, a WPF template triggers on it, and an Avalonia theme selects
  `:steps-backward`. A bar starts forward each time it opens, and a bar that a host opens for a backward search with
  `Open(state, fromEnd: true, ...)` starts backward.
- **Enter acts by the control that holds the focus.** In the query box it steps in the direction of the split button,
  in the replace box it replaces, and on a button it presses the button.
- **Alt+Down and F4 open the list of the control that has the focus.** A box opens its recent texts, the find next
  button opens the menu of the split button, and the list of scopes opens as a combo box does. A choice from the recent
  texts goes into the box as the user's own edit.
- **The placeholder of a box comes from the labels.** The default WPF template binds `Labels.FindBoxPlaceholder` and
  `Labels.ReplaceBoxPlaceholder`, and the bar also sets the same text as the attached property `FindBar.Placeholder` of
  each box, which a host template may bind, and as its help text for assistive technology; an Avalonia template binds
  `Watermark`.
- **Tab walks the controls in the order of the widget:** the query box, the find next button, the close button, the
  replace box, Replace, Replace All, the four switches, the list of scopes, and the chevron. The clear button, the
  recent-text buttons and the arrow of the split button are no stops, because the keys above reach them. A disabled or
  hidden control is skipped, and a step past either end returns the focus to the editor.

### Scopes and the host

The list of scopes offers the block around the caret, the selected lines, the document, the open documents and the
project, in the order of `FindScopeKind`. The selection shows while several lines are selected, and the chosen scope
stays in the list as it was chosen. A bar opens on the document, or on the selection when several lines are selected.
The selection and the block follow edits of the document.

The bar knows only its own document, so the rest comes from `FindBar.Host`, an `IFindHost` that the application
implements:

- **`GetBlock` names the block of the language** that holds an offset, such as a section of a script, and `Supports`
  says whether the application offers the scopes that span documents. Without a host the list holds the selection and
  the document.
- **`TryContinueInOtherDocumentAsync` moves a search past the last match of the document** to the next document that has one. The host opens
  that document and calls `FindBar.Open` on its bar with the `FindBarState` that it was given, so the query, the
  replacement and the scope carry over.
- **`FindAllAsync` and `ReplaceAllAsync` are the host's work** for a scope that spans documents: the host lists the
  matches where it lists results, and asks the user first.

`FindNextAsync`, `FindPreviousAsync`, `FindAllAsync`, `ReplaceCurrentAsync` and `ReplaceAllAsync` are the members that
reach the host. `FindNext`, `FindPrevious`, `ReplaceCurrent` and `ReplaceAll` stay inside the document of the bar, whatever
the scope. `FindNext` and `FindPrevious` show a closed bar, and the four replace members do nothing while the bar is
closed and return `false` or zero, so a host calls `Open` first. The bar runs one call of the host at a time: a
key, a click or a call that would reach the host while one runs does nothing, and a member that returns a result returns
`false` or zero then. A fault of a call that a key or a click started reaches the unhandled-exception path of the
dispatcher; a cancellation does not, so an Esc that cancels a call ends nothing but the call.

Each of the three host members takes a `CancellationToken` as its last parameter, and each of the five bar members takes
one as `CancellationToken cancellationToken = default`. The bar links the token of the caller with a source that it
cancels when it closes, when its `Host` is replaced and when its document changes, and it passes the linked token to the
host. A call that the bar ended itself completes with `false` or zero, and the token of the caller propagates as an
`OperationCanceledException`. A cross-document `ReplaceAllAsync` changes state, so a host observes the token only before
it writes its first document, or ends with the count written so far, because the bar cannot take back a replacement.

### History and width

The `FindHistory` and `ReplaceHistory` properties are `FindHistory` objects, newest first and bounded to a count. A host that keeps
the recent texts between sessions fills one with `Restore`, saves `Items` when `Changed` is raised, and assigns the same
history to every bar, so the bars of all documents share it. A bar listens to a shared history through a weak
reference, so the history does not keep a closed editor alive. A text enters the history when a search or a
replacement uses it.

The bar is `MinBarWidth` wide until the user drags the grip, which sets `RequestedWidth` between `MinBarWidth` and
`MaxBarWidth`, and a drag stops at either bound. The minimum is the key `FindBarMinWidth`, and the maximum is the width
of the editor less the margins of the bar and a gap. A host that remembers the width reads `RequestedWidth` when
`ResizeCompleted` is raised and assigns it to the next bar; a negative value is refused with an
`ArgumentOutOfRangeException`. An editor that shrinks takes the bar along and gives it back the chosen width when it
grows again.

### Labels

A host that translates the bar assigns `FindBar.Labels`, a `FindBarLabels` record that holds the names of the controls, the
tooltips, the counter texts, the texts of the scopes and the two reasons that the `FindController`
reports. The bar adds the key of a control to its tooltip, as in `Match Case (Alt+C)`, through
`TooltipWithKeyFormat` and the `...KeyText` members, so a translation holds the words and the names of the keys. The
counter shows `?` while no match is current and a `+` after a capped count, and `UnknownPosition` and
`MoreMatchesSuffix` word them. The reason of an invalid regular expression is the message of the framework and stays
as it is. A change of `Labels` applies while the bar is shown:

```csharp
bar.Labels = FindBarLabels.Default with
{
    AutomationName = localizer["Find.Bar"],
    FindBoxName = localizer["Find.Input"],
    NoResults = localizer["Find.NoResults"],
    MatchPositionFormat = localizer["Find.Position"],
};
```

## Overview ruler and minimap

`OverviewRuler` is a control that a host places in a column beside an editor, because neither engine has a
margin collection to the right of the text. It shows the whole document in a narrow strip and scrolls the
editor on a click or a drag. The facts that the signatures do not show:

- **A mark sits at the fraction of the document its line has.** The ruler reads the visual top of a line from
  the text view. A folded line takes the top of its fold, and the folded height counts out, while a wrapped
  line needs no rule. `OverviewRulerOperations` holds the mapping.
- **Marks that touch merge into one band.** The ruler draws at most one band for each minimum mark height, so
  ten thousand marks draw no more bands than the ruler fits.
- **The strip has lanes.** Tracks added with `AddTrack` mark the left lane and take any `ILineStatusSource`,
  such as the change and bookmark trackers. A track takes a fixed brush, or the key of a brush resource that the
  ruler resolves like its own brushes, so a switch of the theme variant repaints it and the host recolors nothing.
  The `FindController` property marks the middle lane from a find controller, and
  `SetDiagnostics` marks the right lane by severity. The caret line spans the full width of the strip.
- **A source that raises `Changed` is read again only when it raises the event or the text changes.** The
  ruler keeps the bands of each track, of the find matches and of each severity between renders, so a caret
  move or a scroll step maps no mark again. A source that raises no event is read on every render.
- **The ruler copies the diagnostics and reads their lines when it draws.** A host applies the spans again
  after the text changed enough to move them, as it does for a diagnostics renderer.
- **The minimap is off until `IsMinimapShown` is set.** It paints one block for each character (one
  device-independent pixel wide at the default scale), and its window follows the scroll proportionally, so its cost
  follows the lines of the window and not the document.
- **The minimap paints blocks, or the shape of each character with `MinimapOptions.RenderCharacters`.** A shape is a
  cell of two pixels by four, taken from one table of the printable ASCII characters that is designed for that cell,
  so it depends on no editor font and no theme; the minimap tints it with the color of the token, and a character
  outside ASCII paints as a number sign. The shape is resampled once into the cell of the minimap, with the coverage
  of the area that each pixel spans, so a cell that is a whole multiple of the table cell loses nothing.
- **Shapes change neither the width nor the line height of the minimap.** A cell is `Scale` device-independent pixels
  wide and a line is `LineHeight` times `Scale` tall with blocks and with shapes alike, so the minimap is
  `MaxColumns * Scale` wide in both modes. A shape reads as a letter from about scale two, where the cell is the table
  cell itself at the default `LineHeight`, and as a textured block below it.
- **`MinimapOptions.Size` decides how much of its height the minimap uses.** `Proportional` (the default) keeps the
  size of every line, so a long document shows a window that scrolls. `Fill` and `Fit` show a long document whole, by
  painting every n-th line for the smallest n that fits, so the window never scrolls and the slider travels the whole
  height. A document shorter than the minimap keeps its size under `Fit`, and `Fill` spaces its lines out, up to four
  times the height of a line, and never stretches a block or a character.
  A drag of the slider maps its travel to the scroll in every size mode.
- **`MinimapOptions.SliderVisibility` set to `MouseOver` hides the slider of the minimap until the pointer is over it.**
  A drag of the minimap keeps the slider while it runs. The viewport band of the strip is not the slider and always
  shows.
- **`MinimapOptions.Scale` is a number from 0.5 to 3, and any value in that range is valid.** It is the width of a
  cell in device-independent pixels, so the width for a `MaxColumns` and the height of a line grow with it, and a host
  picks its own steps, such as a quarter. A value outside the range, a `NaN` and an infinity throw.
- **The minimap paints at device pixels.** The ruler reads the device scale of its element (the DPI in WPF and the
  render scaling in Avalonia), builds a bitmap of the size in device-independent pixels times that scale, rounded to
  whole pixels, and shows it at its own size with no stretch, so no cell blurs at 125 or 150 percent. The edge of a
  column or of a line is the floor of its index times its size in device pixels, so fractional cells tile with no gap
  and no overlap, and the gap between two lines of blocks stays one device pixel. A cell narrower than a device pixel,
  such as scale 0.5 at 100 percent, takes the pixel it starts in and shares it with the next cell. A change of the DPI
  paints the minimap again, and the resampled shapes are built once for each scale and device scale.
- **The minimap repaints only what changed.** `MinimapSurface` repaints only the lines that a scroll, an edit
  or a recolor touched. `MinimapOptions` bounds it: a document with more lines than `MaxColoredLines`
  paints in one color and never asks for colors.
- **A scroll paints only the lines that come in, at any scale.** The edge of a line is measured from the document, as
  the floor of its line number times the slot height in device pixels, less the same for the first line of the window.
  A line therefore keeps its height in pixel rows wherever the window stands, so a scroll is one copy of the kept rows
  plus the paint of the new lines, a block does not change height while it scrolls, and the height of the surface (the
  slots of the window, rounded up) never depends on the first line. `GetLineIndexAt` maps a point to the line of the
  document under it through the same edges, and the caller clamps the line to the number of lines of the document. A
  device scale below one is valid, and a line is never shorter than one device pixel row.
- **A drag of the minimap slider reaches the whole document.** The slider's travel maps to the scroll
  fraction, and the press keeps the grab offset, so the slider stays under the pointer as the minimap window moves in
  a document whose lines all have the height of one row. With wrapped or folded lines the slider can drift from the
  pointer during the drag, because the scroll counts pixels and the slider counts lines, but the drag still reaches
  both ends. A press outside the slider follows Visual Studio Code: a proportional minimap scrolls to the line under the
  pointer and starts no drag, because its window moves with the scroll and the slider would land away from the pointer,
  and a minimap that fills or fits shows the whole document, so the press starts a drag as if it had hit the center
  of the slider.
- **A narrow editor shrinks the minimap.** The minimap takes at most a quarter of the width that the editor
  and the ruler share, so it paints fewer columns of each line in a narrow editor group, and it hides when too
  few are left. `MinimapOptions.Visibility` set to `Always` keeps it at 24 pixels, or at what the editor can spare, whatever
  the width of the editor. The ruler follows the resize of the editor and of itself, so a host places it in a column
  beside the editor.
- **A color source colors the minimap.** `ILineColorSource` answers the runs of a line.
  `TextMateHighlightingSession` implements it over the tokens of its model, so the minimap shows the colors of
  every line and not only the lines on screen.
- **A line that the tokenizer has not reached paints in the plain color.** It stays plain until
  `LineColorsChanged` repaints it.
- **The ruler has no `Dispose`, so a host unhooks the sources that outlive the editor.** The ruler subscribes to
  its color source, its find controller and the sources of its tracks. Before the host drops the ruler, it sets
  `ColorSource` and `FindController` to `null` and calls `ClearTracks`.

## Wheel zoom

`WheelZoomAccumulator` turns the deltas of a mouse wheel into whole zoom steps, and `WheelZoomOptions` bounds
the font size they move:

- **The accumulator takes the delta of one notch.** A wheel reports a notch as a fixed delta, 120 in WPF and 1
  in Avalonia, and `Add` returns a step for each whole notch. A trackpad reports many small deltas, so the
  rest of an unfinished notch waits for the next event.
- **A reversal acts at once.** A delta in the other direction than the waiting rest drops the rest, and a
  delta that is not a finite number adds nothing.
- **`WheelZoomOptions.Zoom` keeps a size between the bounds.** A size that a host set beyond them is never
  moved further out, and a zoom toward the bounds brings it back by the step.
- **Each size and the step must be finite and greater than zero.** The options throw
  `ArgumentOutOfRangeException` for anything else when it is assigned, because a step of zero or below would
  leave the zoom dead. The pair is not checked: a minimum above the maximum pins a size between them.

## Bookmarks

`IBookmarkStore` persists the one-based line numbers of bookmarks, which a bookmark model otherwise keeps in
memory. The two bundled stores keep the bookmarks of a `file` document by the path of its file, and they
report `false` for a document that has no file. Take the store that fits the host:

- **`BookmarkWorkspaceStore` for a host that opens a project folder.** It keeps the bookmarks of every
  document in one state file of a `WorkspaceStateStore`, so the folders hold no file per document, and the
  host chooses where that file lives. A file that does not parse, or that has an unknown `version`, fails
  every load, save and rename and stays as it is, so a host that cannot read a newer file never overwrites it.
  The [workspace state guide](WorkspaceStateGuide.md) describes the places, keys and concurrent saves.
- **`BookmarkSidecarStore` for a host with no workspace.** It writes the numbers to a sidecar file next to
  each document, one decimal line number per line in ascending order, and a reader skips a line that is not a
  whole number of at least one.

Both follow one contract:

- **`TryLoad` separates failure from empty.** It returns `true` with an empty list when nothing was stored,
  and `false` when the load could not be performed. `TrySave` returns `false` for any save that did not
  persist the numbers, and the reason is not part of the contract.
- **The bundled stores log the reason.** Each constructor takes an optional `ILogger` as its last parameter, and the
  store logs a warning with the outcome and the exception where it turns a failure into `false`, so the host that can
  only say "not saved" has the evidence in its log. A host that passes no logger logs nothing. The package depends on
  `Microsoft.Extensions.Logging.Abstractions` for this.
- **The store holds a set, not a sequence.** The numbers are written sorted and de-duplicated. An empty set
  removes what is stored, the sidecar file or the entry of the document. A non-empty set with no number at or
  above one fails, and it leaves what is stored untouched.
- **`TryRename` leaves the new document holding exactly what the old one held.** It returns `true` when the
  numbers of the old document now sit under the new one and not under the old one. It also returns `true` when
  nothing was stored for the old document and the new document now holds nothing.
- **A rename replaces what the new document held.** Numbers stored for the new document are replaced by the
  old one's, or cleared when the old one had none. `TryRename` returns `false` when the move failed, and then
  the numbers of the old document are whole.
- **A host that deletes a document clears its entry.** `TryRemove` removes the entry (the interface default saves an empty
  set, and both bundled stores declare it). A deleted document that leaves its entry behind hands its bookmarks to a new document of the same name, which
  loads them.
- **A folder has its own members.** `TryRenameFolder` and `TryRemoveFolder` act on every document below a folder. The
  workspace store moves or removes the entries below the prefix in one read and one write of its state file, where a
  host that loops over the files pays one for each. The sidecar store has nothing to do, because the sidecar files sit
  beside the documents and a folder takes them along, so it returns `true` for a `file` folder. A store that does not
  override the pair returns `false`, and the host then calls `TryRename` or `TryRemove` for each document it knows.
- **A restore can land on a different line.** The bookmark model matches the numbers against the document when
  it restores them, so edits between a save and a restore can move a bookmark.
- **`RestoreFromAsync` yields to the user and to a pending save.** It waits for the tracker's latest `SaveToAsync`
  before it loads, so the load reads what that save wrote. It applies the numbers only when the editor still shows
  the document it started with and no `ToggleBookmark`, `ClearBookmarks` or `RestoreBookmarks` ran while the load was
  pending; otherwise it returns `false` and changes nothing, so a toggle made during the load is not overwritten.
  `BookmarkTracker.IsRestoring` is `true` while a restore raises `Changed`, so a handler that saves on every change
  skips the echo of the restore, which would write the set that the document truncated back to the store.
- **The I/O is synchronous, and the async members move it off the caller.** Keep the store off per-change handlers.
  `TrySaveAsync`, `LoadAsync` and `TryRenameAsync` are declared on both bundled stores: the workspace store awaits
  the state file without capturing the caller's context, and the sidecar store runs its synchronous I/O on the pool. A
  canceled token cancels the workspace store's read or write that is pending with `OperationCanceledException`, and the
  sidecar store's call before it starts. The [editor guide](EditorGuide.md#deliberate-trade-offs) describes what a save
  guarantees.

To replace the sidecar store with the workspace store, import once. Load from the workspace store, and when it
holds nothing, load from the sidecar store. When the sidecar holds numbers, save them into the workspace
store, and then delete the sidecar through the sidecar store:

```csharp
if (workspace.TryLoad(documentUri, out var numbers) && numbers.Count == 0 && sidecars.TryLoad(documentUri, out var old) && old.Count > 0)
{
    if (workspace.TrySave(documentUri, old))
        sidecars.TryRemove(documentUri);

    numbers = old;
}
```

## Navigation history

`NavigationHistory` in `Editor.Navigation` keeps the places a user left, so a host can go back, go forward and
go to the last edit. A place is a caret and a selection in a document, held as offsets that the edits of the
document move. The history has no editor: the host reports what it sees, and it carries out each navigation
through a `NavigationStep`.

```csharp
var history = new NavigationHistory();
history.AvailabilityChanged += (_, _) => RefreshBackAndForwardItems();

// For each move of the caret that the user makes, and each edit, with the text of the document.
history.Observe(location, snapshot);
history.HandleTextChanged(documentUri, textChange);
history.RecordEdit(caretLocationAfterTheEdit, snapshot);

// Back changes the lists only when the host calls Complete, after it showed the place.
using NavigationStep? step = history.BeginBack(currentLocation);

if (step is { Target: { } target } && await ShowAsync(target))
    step.Complete();

// Or let the history run that loop, which also forgets the document of a place that cannot be shown and tries the next one.
bool went = await history.NavigateAsync(history.BeginBack, CaptureCurrentLocation, (place, token) => TryShowAsync(place, token));
```

### Recording places

- **A place is recorded when the caret leaves it.** A move of less than `MergeLineDistance` lines (10 by
  default) from the place the caret is at takes that place along and records nothing. Any other move, to a
  line far away or to another document, puts the place it left on the back list and empties the forward list.
  The distance counts lines, never characters, so a long line and a short one weigh alike.
- **A jump is recorded on purpose.** A reference, a search result or a diagnostic of the host calls
  `BeginJump` with the place it leaves, before it opens the other document, and calls `Complete` once the
  target is shown. The go to entry points of the language features begin their own jumps in the history that
  is attached to the editor.
- **A pending step takes the next caret as the starting point.** While a step is pending, `Observe` takes the
  place as the new starting point and records nothing, so the caret of a document that opens leaves no place
  behind.
- **`NavigateAsync` runs the whole loop.** It begins a step from the place that `captureHere` returns, shows the
  target through `tryShowAsync`, and completes the step when that returns `true`. When it returns `false`, it
  calls `HandleDocumentDeleted` for the document of the target and begins again, and it returns `false` when no place is
  left. A canceled token throws `OperationCanceledException`, undoes the pending step, and forgets nothing for a show that gave
  up because of the cancel; documents that earlier turns forgot stay forgotten. It runs on the thread
  of the caller and resumes there after each await, because the history is not thread-safe; call it on the UI thread.
- **A step that does not complete changes nothing.** A host that cannot open the target disposes the step, and
  both lists are as they were. The host then calls `HandleDocumentDeleted` for a document that is gone or
  cannot be opened, so the next `BeginBack` reaches the next place instead of the same one.
- **Places move with the text.** `HandleTextChanged` takes each change of a document in order. A place before
  the replaced text stays, a place after it moves by the difference in length, and a place inside it or at
  either end lands after the inserted text.
- **A host that replaces a whole text reports only the change that differs, because one change that replaces
  everything carries every place to the end of the text.**
- **Documents are keyed by `DocumentUri`.** An untitled document has places like a file. The
  `DocumentIdentityPolicy` of `NavigationHistoryOptions` decides which spellings name one document, so a
  case-sensitive volume keeps `File.lua` and `file.lua` apart.
- **A document's places follow its renames and deletes.** `HandleDocumentRenamed` covers a rename, a move and
  a save as of an untitled document. `HandleFolderRenamed` moves the places below a folder, and
  `HandleDocumentDeleted` and `HandleFolderDeleted` drop only the places of what is gone.
- **Each list is bounded.** The back list, the forward list and the list of edit places keep `MaxPlaces`
  places (50 by default) each, and the oldest place leaves first.

### Edit places

- **The last edit location has a list of its own.** `RecordEdit` takes the caret after an edit. An edit within
  the merge distance of the last edit place replaces that place.
- **`BeginPreviousEdit` and `BeginNextEdit` step through the edit places.** `BeginPreviousEdit` goes to the latest
  edit place away from the caret, and then to older ones. `BeginNextEdit` goes back toward the latest, and a
  new edit starts the walk again from the latest. Going to an edit place puts the place the user left on the
  back list.
- **`AvailabilityChanged` tells a command surface** when `CanGoBack`, `CanGoForward`, `CanGoToPreviousEdit` or
  `CanGoToNextEdit` changes, on the thread that made the call.

### Differences from VS Code

The history follows the back and forward rules of VS Code: the same bound of 50 places, the same distance of
ten lines, the places of a moved file kept with their selections, and the places of a deleted file or folder
dropped. It differs in three ways:

- It keeps two lists and an explicit starting point, where VS Code keeps one list with an index. The result is
  the same.
- It always records the place a jump leaves, where VS Code lets a similar place win.
- It steps through the edit places in both directions and passes over the ones near the caret, where VS Code
  goes to the last one only.

### Observing an editor

A host with an AvalonEdit or AvaloniaEdit control writes none of that reporting. `NavigationHistoryObserver`
of the binding reports the caret moves, the focus, the document changes and the edit places of one
`TextEditor`, and `CaptureLocation` reads the place the user is at for a step.

A caret move counts as a place the user went to only while the text area holds the keyboard focus, because the
caret of a background editor moves when an edit shifts it. A host calls `HandleActivated` when the user
switches to an editor without giving it the focus, such as a click on its tab.

Several editors of one document set `ReportTextChanges` to `false` on all but one observer, so a change moves
the places once.

The observer also attaches its history to the editor, so the go to calls take no history argument. Each entry
point of `CodeEditorDefinitionExtensions` and the Ctrl+click of `AttachGoToDefinitionOnClick` begins a jump from
the caret before it shows its target, and completes the jump once the target is shown. A request that finds no
location, a stale or canceled request, and a cross-file callback that reports `false` leave the history as it
was.

A host with a `CodeEditor` of its own and no observer calls `CodeEditor.AttachNavigationHistory` once, and
disposes the attachment to detach. `CodeEditor.BeginJump(documentUri)` begins the same step for a navigation
of the host.

The history is not thread-safe; it belongs to the thread of the editors it observes.
