# Language-features navigation

This page of the [language-features guide](EditorLanguageFeaturesGuide.md) owns the structure of a document
and the moves through it: folding, selection ranges, call and type hierarchies, document links, document
symbols and breadcrumbs, sticky scroll, and definition navigation.

## Folding

`FoldingControllerFactory.Create` folds one document. It installs the editor's own folding manager, replaces
the margin that manager adds with a `FoldingChevronMargin`, asks an `IFoldingRangeProvider` for the foldable
regions once the edits settle, and shows them as folds. Disposing the controller uninstalls the manager and
removes the margin. A language server's provider answers from `textDocument/foldingRange`, and a host without
a server implements the contract over its own parser, as the sample's `MarkdownHeadingFoldingProvider` does
for the headings of a Markdown file.

```csharp
using FoldingController folding = FoldingControllerFactory.Create(
    editor.TextArea,
    documentUri,
    provider: languageServerProvider,
    configureMargin: margin => margin.ChevronPen = themeChevronPen);
```

- The controller asks once on the dispatcher turn after its creation. Every edit restarts
  `FoldingControllerOptions.DebounceDelay` and drops the answer in flight, so typing asks once, after the last
  keystroke.
- A `FoldingRange` names lines, and the controller maps them onto the offsets of the text it sent. A fold
  starts at the end of the first line of the range, so that line stays visible, and ends at the end of its
  last line.
- A range that starts past the last line is dropped, and one that ends past it is clamped to it. A range with
  no line left to hide is dropped.
- The folds come in start order. A range that starts on the line of an earlier one is dropped, and the first
  one in the provider's order stays.
- A range that starts inside another range and ends after it is dropped too, because the margin shows one
  chevron per line and nests folds only fully.
- The margin fades in a chevron on the first line of each fold while the pointer rests anywhere on the gutter.
- A collapsed fold keeps its chevron so it can be expanded, and a fold that starts above or below the view
  draws no chevron. The [editor usage visuals guide](EditorUsageVisualsGuide.md#folding-margin) describes how
  to change the fade.
- The shown folds follow the edits made after an answer arrived, because the manager anchors them to the
  document.
- A fold that the user collapsed stays collapsed when the next answer holds a fold that starts at the same
  offset. A fold that the next answer omits is removed, and an empty answer removes every fold.
- An answer that arrives after an edit is dropped, so the shown folds stay until the answer to the newest text
  arrives.
- A provider that has no answer returns `null`, and the shown folds stay.
- The language-server provider returns `null` when its request times out, is rejected or is cut off by a
  restart, when the server lacks folding support, or when the server answers `null`.
- A request that throws keeps the shown folds too, and logs the failure.
- The controller asks again only after an edit. It does not watch the server, so after a restart the shown
  folds stay until the next edit refreshes them, and a host that wants them refreshed sooner calls
  `HandleTextChanged`.
- `CollapsedText` becomes the title of the fold, and a range without one shows the editor's own placeholder.
  The margin treats every `FoldingRangeKind` alike; a host with a surface of its own reads `FoldPlan.Kind`
  through `FoldingControllerHooks.ShowFolds`.
- Fold all and unfold all belong to the editor's folding manager: read it with
  `textArea.GetService(typeof(FoldingManager))` and set `IsFolded` on each of its `AllFoldings`.
- A host with its own editor drives `FoldingController` directly: it supplies the text and the folds' display
  through `FoldingControllerHooks` and reports each edit through `HandleTextChanged`.

> [!WARNING]
> A text area holds one folding manager, so `Create` throws `InvalidOperationException` if it already has one.

## Selection ranges

`SelectionRangeControllerFactory.Create` grows and shrinks the selection of a text editor one syntactic step
at a time. `ExpandAsync` asks an `ISelectionRangeProvider` for the ranges that enclose the selection and
selects the smallest one that is larger, and `Shrink` restores the selection before each expansion. A language
server's provider answers from `textDocument/selectionRange`.

```csharp
using SelectionRangeController selection = SelectionRangeControllerFactory.Create(editor.GetCodeEditor(), documentUri, languageServerProvider);

// Shift+Alt+Right grows the selection, and Shift+Alt+Left shrinks it back.
await selection.ExpandAsync();
selection.Shrink();
```

- The controller keeps the chain of the first expansion, so the expansions that follow step along it without
  another request. The chain asks about the start of the selection, and the provider answers the ranges from
  the innermost outward, each holding the one before it.
- `Shrink` restores the selections in the reverse order of the expansions, and the first selection is the one
  the user made.
- A selection that the user changed ends the steps, because the kept chain describes a selection that is gone.
  `CanShrink` tells whether a shrink would restore a selection.
- An edit ends the steps too, and the factory learns of it from the text change of the document. An answer
  that arrives after the text or the selection changed selects nothing and reports `false`.
- `ExpandAsync` reports `false` and changes nothing when the provider has no range that holds the selection,
  and when the selection is the outermost range. A fault of the provider reaches the caller of `ExpandAsync`.
- `ExpandAsync` resumes on the editor's thread, because it selects after the provider answered. When the
  editor replaces its document, the controller selects nothing more, so a host recreates it, as the
  [language-features guide](EditorLanguageFeaturesGuide.md#one-controller-per-document) says.
- A host with its own editor drives `SelectionRangeController` directly: it supplies the text, the selection
  and the step that sets the selection through `SelectionRangeControllerHooks`.

## Call and type hierarchy

`HierarchyTree` is the engine-free model that a view of a call hierarchy or a type hierarchy binds to. The
package draws no tree: a host shows `VisibleNodes` in its own tree, list or panel.

```csharp
HierarchyTree tree = await HierarchyTree.OpenCallsAsync(
    provider,
    new HierarchyRequest(documentUri, editor.Text, editor.CaretOffset),
    HierarchyDirection.IncomingCalls
);

tree.Changed += (_, _) => ShowRows(tree.VisibleNodes);

// Each expansion asks the provider for one level.
await tree.ExpandAsync(tree.Roots[0]);
await tree.ExpandAsync(tree.Roots[0].Children![0]);
```

- The roots are the items the provider prepared at the symbol. A node holds no children until the first
  expansion, so a recursive call chain stays finite, and collapsing and expanding a node again sends no
  request.
- `ExpandAsync` answers `false` when the provider had no answer. The node stays collapsed, and the next call
  asks again. A node that is loading joins the request in flight instead of sending another.
- `HierarchyNode.CallRanges` hold the places where the call between a node and its parent is made. They lie in
  the document of the caller, which is the node itself for incoming calls and its parent for outgoing calls,
  so a host opens the first range to show the call.
- A tree belongs to one thread, such as the UI thread. `Changed` is raised on it after the roots, the loading
  state or the expansion of a node changed.
- The sample lists the rows in its **Hierarchy** tab, an indented row for each visible node, and a double
  click or an arrow key opens or closes a row.

## Document links

`DocumentLinkControllerFactory.Create` underlines the links of a text editor and opens one on a modifier
click. It asks an `IDocumentLinkProvider` for the ranges of the document that link to a file or a URL, once
the document opens and after each edit settles. A language server's provider answers from
`textDocument/documentLink`. What opening a target means is the host's, so the factory takes a callback for
it.

```csharp
DocumentLinkColorizer? colorizer = null;

using DocumentLinkController links = DocumentLinkControllerFactory.Create(
    editor.TextArea,
    documentUri,
    languageServerProvider,
    tryOpenAsync: (target, cancellationToken) => OpenInATabAsync(target, cancellationToken),
    configureColorizer: created => colorizer = created
);

// A command opens the link that holds the caret.
if (colorizer!.FindAt(editor.CaretOffset) is { } link)
    await links.OpenAsync(link);
```

- The callback receives the target of the link and reports whether the host opened it. A host opens a `file`
  target in a tab and a web address in a browser, and answers `false` for a scheme it does not serve.
- The token that `OpenAsync` takes reaches the resolver and the callback, linked with the lifetime of the
  controller. The cancellation of the caller's token ends the task as canceled. Disposing the controller cancels
  a running resolve or callback and answers `false`, unless the callback finishes anyway and reports that it
  opened the target.
- A click that holds the modifiers (Control, or Meta on macOS for Avalonia) over a link opens the link, and
  the editor never sees that press.
- The definition navigation of `AttachGoToDefinitionOnClick` leaves such a click to the link, whichever of the two
  attached first. So a Ctrl+click on a link opens the link, while a Ctrl+click elsewhere goes to the
  definition.
- A link that the provider listed without a target is resolved first, when the provider implements
  `IDocumentLinkResolver`. The language-server provider then sends `documentLink/resolve`, and a link it did
  not list on the active connection stays without a target.
- The colorizer anchors each link to the document, so an edit moves the underline with the text until the
  answer to the new text replaces the links.
- An answer that arrives after an edit is dropped. An answer of `null` keeps the links on show, and an empty
  answer removes them.
- `DocumentLinkColorizer.Style` draws the links. The default is an underline in the color of the key
  `DocumentLinkColorizerForeground`, which also colors the text.
- When the editor replaces its document, the controller removes the links and asks nothing more, so a host
  recreates it, as the [language-features guide](EditorLanguageFeaturesGuide.md#one-controller-per-document)
  says.
- A host with its own editor drives `DocumentLinkController` directly: it supplies the text, the display and
  the opening through `DocumentLinkControllerHooks` and reports each edit.

## Document symbols and breadcrumbs

`DocumentSymbolControllerFactory.Create` keeps the symbols of one document current. It asks an
`IDocumentSymbolProvider` once on the dispatcher turn after its creation and again after each edit settles,
and it publishes the last answer as `DocumentSymbolController.Snapshot`, a `DocumentSymbolSnapshot` that holds
the symbols with the line map of the text they describe, and raises `Changed`. A provider that has no answer returns
`null`, and the snapshot keeps the symbols on show. The features that read the
symbols of a document share one controller and so one request.

A panel that wants fresh symbols awaits `RefreshAsync`, which cancels the scheduled request, asks now, and completes
when the answer was published or dropped, and then reads `Snapshot` instead of asking the provider a second time.
`IsSnapshotCurrent` says whether the snapshot answers the text the editor holds now. It is `false` until the first
answer arrives (a provider that answers `null` leaves it `false`), and from each edit until the answer to it.
Retiring the controller with `HandleDocumentReplaced` clears the snapshot and makes it `true`. A feature that moves
the caret to an offset of the snapshot checks it first, as the breadcrumbs do, because the offsets of an older answer
address text that is gone.

`BreadcrumbsControllerFactory.Create` shows the symbol path of the caret in a `BreadcrumbBar`. It takes the
controller of the symbols, so the bar adds no request of its own.

```csharp
using DocumentSymbolController symbols = DocumentSymbolControllerFactory.Create(editor.GetCodeEditor(), documentUri, provider);
using BreadcrumbsController breadcrumbs = BreadcrumbsControllerFactory.Create(editor.GetCodeEditor(), symbols, bar);
```

- `DocumentSymbolPath.Find` builds the path: the chain of nested symbols whose `Range` contains the offset,
  from the outermost to the innermost, with the symbols of each level as the segment's siblings.
- A range contains both of its ends, so a caret right behind a symbol is still inside it. A symbol without a
  range contains nothing and hides its children.
- The controller recomputes the path after each caret move that the host reports and after each new answer,
  and it shows the path only when the chain of symbols changed, so a caret that moves within one symbol
  redraws nothing.
- Each segment opens a list of its siblings, with the symbol of the segment in bold.
- Picking one selects the name of that symbol (`SelectionRange`, or `Range` without one) and focuses the
  editor. A symbol without a range cannot be picked.
- A host that runs its own navigation handles `BreadcrumbBar.SymbolActivated` and reads
  `SymbolActivatedEventArgs.Symbol`.
- The offsets of an answer address the text it was asked about, so between an edit and the answer to it, the
  path is that of the older text, and a pick moves nothing.
- An answer that arrives after an edit is dropped. A failing request keeps the symbols on show and logs the
  failure, and a provider that answers `null` keeps them without a log entry.
- A provider whose `Range` covers only the declaration line shows a path only while the caret is on that line.
  A language server answers the whole symbol, and the sample's Markdown provider answers the whole section.
- The bar keeps its height while the path is empty, so a caret that leaves every symbol shows an empty row as
  high as a row of segments, and the text view under the bar does not move. Only the host hides the bar, by
  its visibility.
- A host that sets `BreadcrumbBar.FileName` gets the name of the document as the first segment, which picks
  nothing. An empty path then shows the name alone, and a path shows the name, a separator and the symbols.
- The bar is a lookless control. A segment takes the foreground, the font and the font size of the bar, so a
  host sets them on the bar.
- A separator shows the `Separator` text, and changing it builds the segments again.
- A host that sets `BreadcrumbBar.FileIcon` shows an icon, an element or an image, before the name. The icon belongs
  to the name, so the bar shows it only with a `FileName`, and `null` shows none. An element has one parent, so a host
  assigns another element for another icon.
- A host that sets `BreadcrumbBar.IconFactory` shows an icon before the name of each segment and of each entry of a
  list. The function returns an element or an image for a symbol, or `null` for a symbol without one. The bar calls
  it for each segment on every `SetSegments`, and for each sibling of a segment on every opening of its list, with no
  virtualization, so a file of 500 top-level functions asks for 500 icons at each opening, and a host caches one image
  for each kind. A function that throws is not caught: the exception leaves `SetSegments` or the opening of the list,
  as it does for the `IconFactory` of the tree list, so a symbol that cannot be drawn returns `null`.
- The colors come from the keys of `LanguageFeaturesResourceKeys` that start with `BreadcrumbBar`, so a switch
  of the theme variant restyles the bar with no call.
- The segments take no keyboard focus, but the list of a segment is a context menu, which takes it while the
  list is open.
- The controller serves one document, like the others: when the text area replaces its document the symbols
  clear, and a host creates the controllers again.
- `DocumentSymbolControllerOptions.DebounceDelay` sets how long the text stays unchanged before the controller
  asks.
- A host with its own editor drives `DocumentSymbolController` directly: it supplies the text and the detach
  step through `DocumentSymbolControllerHooks` and reports each edit and each document replacement.

## Sticky scroll

`StickyScrollControllerFactory.Create` pins the header lines of the scopes that the view is inside to the top
of the text view, so a long function or section keeps its heading in sight. It reads the symbols that a
`DocumentSymbolController` keeps, adds a `StickyScrollStrip` to the text view as a layer above the text, and
follows the scrolling. The library pins nothing until a host calls `Create`, so sticky scroll is off unless
the host turns it on.

```csharp
using StickyScrollController sticky = StickyScrollControllerFactory.Create(
    editor.TextArea,
    symbols,
    new StickyScrollStrip(),
    StickyScrollControllerOptions.Default with { MaxLines = 3 });
```

- The controller chooses the headers. A scope is the `Range` of a symbol, and its header is the line the range
  starts on.
- A line is inside a scope when the scope starts on an earlier line and extends past the start of that line. A
  scope that ends at the start of the next line does not pin its header over that line.
- The pinned headers cover the first lines of the view, so the planner looks at the first line that stays
  visible below them. It pins the smallest number of headers that equals the number of scopes of that line.
- Where no such number exists, because pinning one more header moves that line out of a scope, the planner
  pins the most headers that any such line asks for.
- A scope whose header is the first visible line stays pinned while an outer header covers the first visible
  line.
- `StickyScrollControllerOptions.MaxLines` caps the headers at 5 by default, and the outermost scopes win. Two
  scopes that start on one line pin that line once.
- A click on a row scrolls the view so that the header sits right below the headers of the scopes around it. A
  host that handles `StickyScrollStrip.HeaderActivated` itself reads `HeaderActivatedEventArgs.Header`.
- A row is as high as a text line, and it shows the text of its header line in the editor's font, with tabs as
  spaces.
- The strip is a lookless control. Its opaque background and text color are the keys that start with
  `StickyScrollStrip`, because the text it covers must not show through, so a switch of the theme variant
  recolors it with no call.
- A host whose editor draws with colors of its own assigns the same colors to the `Background` and
  `Foreground` of the strip.
- The strip reads the line height and the font again when they change, so a zoom restyles the rows without a
  host call.
- A caret that moves onto a line under the rows, as Arrow-Up does inside a long function, scrolls the view up
  until the caret line is the first line below the rows. A caret above the view stays where it is, because the
  user scrolled away from it.
- The lines of an answer address the text it was asked about, so between an edit and the answer to it the
  headers are those of the older text. A provider whose `Range` covers only the declaration line pins nothing.

## Definition navigation

`CodeEditorDefinitionExtensions` navigates an editor to a definition, and `AttachGoToDefinitionOnClick` of
`TextAreaNavigationExtensions` binds the Ctrl+click gesture to a text area. A host with an
`IDefinitionProvider`, a language-server provider included, calls `GoToDefinitionAsync` from its F12 command
and attaches the gesture once:

```csharp
// F12: the definition of the symbol at the caret.
await editor.GetCodeEditor().GoToDefinitionAsync(documentUri, provider, editor.CaretOffset, OpenOtherDocumentAsync);

// Ctrl+click, or Command+click on macOS in the Avalonia binding, until the subscription is disposed.
using IDisposable goToDefinitionOnClick = editor.TextArea.AttachGoToDefinitionOnClick(documentUri, provider, OpenOtherDocumentAsync);
```

- The gesture claims a single left press that holds exactly its modifiers over the text of a line, so the
  press neither moves the caret nor starts a selection.
- A press without the modifiers, a double press, and a press on a margin or past the end of a line stay plain
  clicks.
- A click that resolves no definition places the caret at the click, where a plain click puts it.
- A later navigating click cancels the one in flight, and only the later one navigates.
- A definition in another document goes to the cross-file callback, which opens that document and moves its
  caret.
- `GoToDefinitionByHoverAsync` serves a provider whose hover names the symbol, and
  `GoToDefinitionBySymbolAsync` serves a name catalog that resolves without a position. Neither navigates
  against a language server, because its hover names no symbol and it resolves by position only.
- `GoToTypeDefinitionAsync` and `GoToDeclarationAsync` take an `ITypeDefinitionProvider` and an
  `IDeclarationProvider`, and they navigate the way `GoToDefinitionAsync` does, because the three requests
  carry one parameter set and answer with locations of one shape.
- `GoToImplementationAsync` takes an `IImplementationProvider` and answers an `ImplementationNavigationResult`: the list of
  locations and `Navigated`. It navigates only when the list holds exactly one location, and `Navigated` says whether that
  navigation worked. A host shows the list itself when `Navigated` is `false` and the list is not empty, because the provider
  answered several locations or the one location could not be reached, as the sample does in its references panel.

Every entry point shares these rules:

- A resolved in-document position moves the caret to the start of the location's selection range, or of its
  target range when no selection range is present, without selecting text.
- `DefinitionLocation.NavigationStart` applies that rule, and a column past the end of its line is clamped to
  the line end.
- A location that names another document goes to the cross-file callback, or is reported as not navigated when
  the callback is omitted, because opening the target document stays host-owned. A text area whose document
  was cleared or never assigned reports not navigated.
- Every entry point awaits resolver delegates, so a provider that performs I/O or blocking work fits.
- The entry points run on the thread that owns the text area and fail fast with the dispatcher's threading
  error otherwise. They marshal the resolver calls and the applied navigation back to that thread.
- A within-document target is applied only while the document still carries the captured snapshot, so a
  document that changed or was replaced while a resolver was running reports `false`. A cross-file location
  still goes to the callback, because its coordinates address the other document.
- A token canceled before the target is applied applies nothing and cancels the call.
- A navigation that shows its target is a jump of the navigation history, which the [editor navigation
  guide](EditorNavigationGuide.md#navigation-history) describes, attached to the editor.
- The entry point and the pointer gesture begin the step from the caret before the target is shown, and
  complete it afterward, so the Back command returns to the place they left.
- A host attaches the history to the editor once and passes it to no call. A request that finds no location, a
  stale or canceled one, and a cross-file callback that returns `false` leave the history as it was.
