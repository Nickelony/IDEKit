# Editor usage margins and visuals

This page of the [editor usage guide](EditorUsageGuide.md) owns the margins, the gutter, the line height, the
marks and highlighting that an editor draws around and over its text, and the theme keys that color them.

## Bookmarks

`BookmarkTracker` is in-memory only: it tracks bookmarks as document anchors in one document and
raises `Changed` after explicit toggles, clears, and restores. Anchors move with the text, so an edit
before a bookmark keeps it on its line.

Around document swaps, reads for a swapped-in document report no bookmarks, and the bookmarks do not carry
over, because they mark lines of the old document. A tracker built over a `TextArea` releases its anchors,
and with them the old document, as soon as the text area shows another document; it raises no `Changed` for
the release. A tracker built over a document provider cannot see the swap, so it keeps its anchors until the
next mutation. Dispose a tracker that a host drops before its text area, so the text area stops holding it.

`SaveTo` throws while the bookmarks are not bound to the current document, instead of persisting an empty
set that would delete the stored bookmarks.

`IsBoundToCurrentDocument` reports that state, so a host can guard a save without a catch.
`ClearBookmarks` binds the tracker to the current document first, so a cleared set can be persisted
for it.

Persistence is optional. `Nickelony.CodeKit.Editor.Bookmarks` ships `IBookmarkStore` with
`BookmarkWorkspaceStore`, which keeps every document's bookmarks in one state file of a workspace, and
`BookmarkSidecarStore`, which writes a sidecar file next to each document. The [find, bookmarks and navigation
history](EditorNavigationGuide.md#bookmarks) page says which to take.

A host restores bookmarks by passing one-based line numbers to `BookmarkTracker.RestoreBookmarks`, or through
`BookmarkTracker.RestoreFrom`, which leaves the tracker unchanged when the store reports a failed load. A host
saves through `SaveTo`, which persists the numbers `GetMarkedLineNumbers` reports.

While a `BookmarkMargin` is attached to a text view and the source implements `IChangeNotificationSource`, the
margin subscribes to the source's `Changed` event and invalidates itself, so programmatic toggles and restores
need no manual invalidation. The margin takes the `BookmarkTracker` itself, which is both its source and its
toggler; a host that splits the two roles uses the constructor with an `IBookmarkSource` and an `IBookmarkToggler`.

A row without a bookmark previews the flag at `HoverPreviewOpacity` while the pointer rests on it, so the
margin reads as clickable before it is used. An icon margin that previews nothing leaves that value at its
default of zero, as `CodeActionMargin` does.

Edits raise no `Changed`, so a host that saves only on `Changed` keeps the old numbers of a bookmarked line
that an edit moved until the next toggle. Such a host also saves the bookmarks after its own save of the
document succeeds, and after a save as under the new file, once the editor follows it, so the old file keeps
its entry. A guarded save looks like this:

```csharp
void SaveBookmarks()
{
    // A restore raises Changed too, and saving then would write the set that the document
    // truncated back over the stored one, so the save skips it with IsRestoring.
    // While the bookmarks are not bound to the current document (for example after a document
    // swap and before a restore), SaveTo throws instead of deleting the stored bookmarks; guard
    // the save with IsBoundToCurrentDocument (or skip/defer it) in that window.
    if (!bookmarks.IsRestoring && bookmarks.IsBoundToCurrentDocument)
        bookmarks.SaveTo(store, documentUri);
}

bookmarks.Changed += (_, _) => SaveBookmarks();
editor.TextArea.LeftMargins.Add(new BookmarkMargin(bookmarks));

// In the host's save, once the write of the document succeeded:
SaveBookmarks();
```

## Change markers

`ChangeMarkerMargin` is driven by a pluggable `ILineStatusSource` from `Nickelony.CodeKit.Editor.LineStatus`.
The built-in `UnsavedChangesTracker` marks the lines that differ from the saved text: deletion-only
edits mark nothing, and a final line terminator is part of the comparison, so adding one marks the
trailing empty line. Line terminators are normalized before comparison, so CRLF, LF, and lone CR compare
equal.

A host records the saved text after a load or save with `UnsavedChangesTracker.SetSavedText`, or lets the tracker
follow an `ISavedTextSource` with `Follow`: the tracker takes the saved text of the source as its saved text now
and each time the source reports a new one. A document view that derives from `DocumentTextViewBase` is such a
source. It reports the text of each snapshot it synchronizes to that has no unsaved changes, so a save, a
reload from disk and a rename move the saved text without a call from the host. A view opened on a document that
already has unsaved changes has no saved text until the next save, and a closed view has none.

Another `ILineStatusSource` can render other kinds of change markers, such as git diff lines. The tracker
follows the document its provider returns, reattaching when the provider returns a different one.

Because the tracker implements `IChangeNotificationSource`, an attached margin invalidates itself after
`SetSavedText`; a source that does not raise that notification requires the host to invalidate the margin
after it changes.

## Folding margin

`FoldingChevronMargin` replaces the margin an editor folding manager installs with one that shows a
chevron on the first line of each fold while the pointer rests anywhere on the gutter, which is every margin
left of the text:

```csharp
FoldingManager manager = FoldingManager.Install(editor.TextArea);
FoldingMargin installed = editor.TextArea.LeftMargins.OfType<FoldingMargin>().Single();
int index = editor.TextArea.LeftMargins.IndexOf(installed);

editor.TextArea.LeftMargins.RemoveAt(index);
editor.TextArea.LeftMargins.Insert(index, new FoldingChevronMargin { FoldingManager = manager });
```

- A chevron points down for an expanded fold and right for a collapsed one, and a collapsed fold keeps its
  chevron so it can be expanded again.
- `ExpandedChevrons` is a `FoldingChevronMode` that chooses when an expanded fold shows its chevron:
  `OnGutterHover`, the default, fades it in while the pointer rests on the gutter and out when the pointer
  leaves, `Always` shows it at all times, and `Never` hides it.
- `FadeDuration` is how long a full fade takes, 500 ms by default. `TimeSpan.Zero` shows and hides the chevrons
  at once, and so does a system that has animation effects turned off, which `MotionPreference` reports.
- Only a fold that starts on a visible line shows a chevron, so a fold above or below the view draws nothing.
- A left press on a fold's first row toggles the fold, and a press on any other row stays unhandled, so the
  editor keeps the gesture.
- The reserved width follows the editor font size, which is the width the editor's own folding margin took,
  so text does not move.
- A host that folds through the language-features binding gets this margin from
  `FoldingControllerFactory.Create` and does not add it itself.
- Remove the chevron margin from `LeftMargins` before `FoldingManager.Uninstall`, because the manager removes only the
  margin it installed.

## Diagnostics

`DiagnosticsRenderer` is an `IBackgroundRenderer` that underlines the spans `SetSpans` hands it and
redraws its layer. A host that underlines language-feature diagnostics creates the renderer through the
diagnostics controller of its language-features binding, as the [language-features
decorations](EditorLanguageFeaturesDecorationsGuide.md#diagnostics) page describes. A host that draws its own
diagnostics projects them with `DiagnosticSpanConversion.ToSpans`:

```csharp
var renderer = new DiagnosticsRenderer(editor.TextArea.TextView);
editor.TextArea.TextView.BackgroundRenderers.Add(renderer);

// myDiagnostics is the host's IReadOnlyList<Diagnostic>, for example the latest diagnostics
// its language-feature provider published.
renderer.SetSpans(DiagnosticSpanConversion.ToSpans(myDiagnostics));
```

- Each span is anchored to the document the view shows, so an underline follows the edits made after it until
  the next `SetSpans`, and a deletion over a whole span removes its underline.
- `TryFindSpanAt` answers the span at an offset of the edited text, as its index in the applied list, and
  `TryGetSpanRange` answers where the span of an index sits now.
- A document replaced in the view draws nothing until the next `SetSpans`.
- Added to the `BackgroundRenderers` of a view, the renderer draws in the selection layer, below the selection, and an opaque
  selection hides the underlines. `DiagnosticsRenderer.AttachAboveSelection()` draws them in a layer of their own above
  the selection instead, as Visual Studio Code does, and disposing its result returns the drawing to `Layer`.
  `DiagnosticsControllerFactory` attaches that layer, and adds the renderer to `BackgroundRenderers` only when
  `configureRenderer` assigns `Layer`, `Selection` included, which keeps the underlines in that layer. A callback that calls
  `AttachAboveSelection` itself keeps its layer, and the factory attaches no second one.
- The colors are the keys `DiagnosticsRendererErrorBrush`, `DiagnosticsRendererWarningBrush`, `DiagnosticsRendererInformationBrush` and
  `DiagnosticsRendererHintBrush`, so a switch of the theme variant repaints the underlines. A pen that the host assigns outranks its key,
  and assigning `null` returns to it. Assigning a pen redraws the underlines.
- `DiagnosticsRenderer.GeometryOptions` sets the shape of the underline of each severity and the layout of a squiggle:
  `ShapeSelector` maps a severity to `UnderlineShapeKind.Squiggle` or `Straight`, and `SquiggleAmplitude`,
  `SquigglePeriod` (at least `MinSquigglePeriod`), `SquiggleInset` and `StraightInset` size them. The defaults
  draw a squiggle for an error, a warning and an information and a straight line for a hint, and the pens keep
  the colors and the thickness. Assigning options redraws the layer.
- The default squiggle has the period, height and starting phase of the one that Visual Studio Code draws, and the
  pens of the keys are 1 unit thick like that one. A thicker pen needs a larger `SquiggleInset`, because the inset keeps
  the stroke, with the miter tip of each trough, inside the line box. The wave is cut where it meets the right edge
  of the range, so a miter join never draws a spike at its end.

## Theming the visuals

The editor itself, the find bar, the find matches and every drawn surface take their colors from keys of
`EditorResourceKeys`, which the [editor and drawn-surface keys](ThemingEditorKeysGuide.md) page owns.
`EditorSurface.ApplyStyle(editor)` styles an editor, its text area and its text view, and a host that creates
an editor of its own calls it once. The find bar needs no call, because it is a lookless control with a
default theme.

`ApplyStyle` also gives the selection the corner radius `EditorSurfaceSelectionRadius`, and it clears the foreground and
the border that the engine draws on a selection, so the selected text keeps its syntax colors. The line that holds the caret
receives the outline of the keys `EditorSurfaceCurrentLineOutlineBrush` and `EditorSurfaceCurrentLineOutlineThickness`, which
the editor draws while `TextEditorOptions.HighlightCurrentLine` is on, an option that stays the host's. A border that the host
assigns to the text view outranks the keys.

`OverviewRuler`, `BookmarkMargin`, `ChangeMarkerMargin`, `FoldingChevronMargin`, `DiagnosticsRenderer`,
`IndentationGuideRenderer` and `BracketPairColorizer` resolve their keys through the text view or through themselves, so a host
calls nothing: a switch of the theme variant, and a key overridden in the resources of the application or of an ancestor,
repaint them. A host that wants one color changes one key:

```csharp
Application.Current.Resources[EditorResourceKeys.DiagnosticsRendererErrorBrush] = errorBrush;
```

- **A brush or pen property is a local override.** `LineStatusIconMarginBase.IconBrush`, `ChangeMarkerMargin.MarkerBrush`,
  `FoldingChevronMargin.ChevronPen`, the brushes of `OverviewRuler`, the pens of the renderers and `PairBrushes` return what the
  host assigned, or the value of the key. Assigning `null` returns to the key.
- **A renderer redraws when the host assigns a brush or pen.** The assignment invalidates the layer of the
  renderer, or the view of a colorizer, so the host invalidates nothing after it.
- **A margin of a host passes its own key to the constructor of `LineStatusIconMarginBase`,** and takes
  `LineStatusIconMarginIconBrush` when it passes none.
- **`CodeActionMargin` is in the language-features binding.** Its key is `CodeActionMarginIconBrush` of
  `LanguageFeaturesResourceKeys`.

## Gutter

`EditorGutter.Apply(editor)` gives the gutter of an editor the spacing of a code editor, and returns a handle that puts the
margins of the engine back when it is disposed:

```csharp
IDisposable gutter = EditorGutter.Apply(editor, new EditorGutterOptions { TextPadding = 10 });
```

- **The line numbers are padded and the caret line is marked.** The call replaces the line number margin of the engine with
  one that has `LineNumberLeftPadding` and `LineNumberRightPadding` around the numbers and draws the number of the caret line
  in the stronger color of the key `EditorSurfaceLineNumbersForegroundActive`.
- **The line numbers have a name for assistive technology.** `LineNumbersAutomationName` is `Line numbers` by default,
  so a host that translates the editor sets it in the options. The margin is built inside the call, so the host
  cannot name it any other way. The margins that a host creates itself, such as `BookmarkMargin`, take the name
  from `AutomationProperties.Name`, which the host sets after it creates them.
- **The dotted line goes, and a spacer holds the text padding.** The spacer is the last margin of the gutter and is
  `TextPadding` wide; `KeepSeparator` keeps the dotted line, and a `TextPadding` of `0` adds no spacer.
- **The shape survives what the engine and the host do to the list.** A toggle of `ShowLineNumbers` creates a
  new line number margin that the call replaces at the index the engine gave it, so a host that moves its own
  margins to the front of the gutter after each toggle finds them where it put them.
- **A margin that joins later goes before the spacer.** The folding margin is one such margin.
- **The list is reshaped after its change event.** The list refuses a change made inside the event, so the call reshapes it
  on the dispatcher of the editor before the next frame. Call it on the thread of the editor.
- **A second call replaces the first.** `Apply` disposes the earlier handle of the same editor.

## Line height

`EditorSurface.SetLineHeightRatio(editor, 1.35)` makes a line at least 1.35 times the font size tall, which is the height that
Visual Studio Code gives a line on Windows. The engines take the height of a line from the font, so a font with a small line
spacing draws lines that sit close together. A font whose own line is already taller keeps it, and `0` leaves the height to
the engine. The style that `EditorSurface.ApplyStyle` applies sets 1.35, and a value that the host sets on the editor
outranks the style, so a host that wants the height of the engine sets `0`.

- **WPF** adds the height with a composite font family on the text area of the editor, so the editor's own `FontFamily` stays
  what the host set. The line number margin inherits the family of the text area, so its numbers share the height. A family
  that has no name (a composite the host built) or a base address keeps its own height.
- **Avalonia** sets `LineHeightFactor` of the options of the editor while the ratio is set, and puts the factor back that the
  options held when the ratio is cleared.
- **Every engine** follows a later change of the font family or the font size, which a host makes when its settings change.

## Bracket pair colors

`BracketPairColorizer` colors the brackets of a text view by nesting depth, marks the ones without a partner, and
highlights the bracket at the caret together with its partner. Both features start off:

```csharp
var colorizer = new BracketPairColorizer(editor.TextArea)
{
    Comments = luaSyntax,
    IsPairColoringEnabled = true,
    IsMatchHighlightEnabled = true,
};
```

- The colorizer adds itself to the line transformers of the text view, so it runs after the transformers added
  earlier and its foreground wins over theirs. A transformer added later runs after it and wins over it, so a host
  that adds transformers later, as the language features do, calls `MoveToEnd` afterward to put the colorizer
  last again. `Dispose` removes it and clears its colors.
- Set `Comments` to the comment syntax of the language, as the [editor
  guide](EditorGuide.md#comment-and-string-scanning) describes, or a bracket inside a string or a comment takes a
  color.
- `Pairs` names the kinds of bracket, the round, square and curly ones by default, so a host adds `<` and `>` with
  `new BracketPair('<', '>')`.
- `PairBrushes` are used in turn by depth and repeat from the first when the nesting is deeper, `UnmatchedBrush`
  paints a bracket without a partner, and `MatchBackground` paints the bracket pair at the caret. The brushes are
  the keys `BracketPairColorizerDepth1Brush` to `BracketPairColorizerDepth3Brush`, `BracketPairColorizerUnmatchedBrush`
  and `BracketPairColorizerMatchBrush`, and an assigned list or brush outranks them.
- The scan runs once per document version, and an edit that changes no bracket's depth or partnership redraws
  the edited line only. A document longer than `MaxTextCharacters` shows no bracket colors.
- Use the colorizer on the thread of its text view.
- `codeEditor.MoveToMatchingBracket(syntax)` moves the caret to the partner of the bracket it touches, on the same
  side, and returns `false` where the caret touches no bracket with a partner. The samples bind Ctrl+Shift+\.

## Character marks

`CharacterMarkRenderer` draws each bidirectional control, invisible character and no-break space of a text view as a
box that holds its short name, and shows its code point and name in a tooltip while the pointer is over the box:

```csharp
var renderer = new CharacterMarkRenderer(editor.TextArea)
{
    Comments = luaSyntax,
    Options = CharacterMarkOptions.Default with { MarkNoBreakSpaces = false, MarkInStrings = false },
};
```

- The renderer adds itself to the element generators and the background renderers of the text view, so it needs no
  other call. `Dispose` removes it and closes its tooltip.
- A mark replaces the character on the screen only. The text of the document, the caret stops, the selection and the
  clipboard keep the character.
- Each kind of character has an option of its own in `CharacterMarkOptions`, and `MarkInComments` and
  `MarkInStrings` leave out a scope that the comment syntax in `Comments` finds, as the [editor
  guide](EditorGuide.md#comment-and-string-scanning) describes.
- The colors are the keys `CharacterMarkRendererForeground`, `CharacterMarkRendererBackground` and
  `CharacterMarkRendererBorderBrush`, which the text view resolves, so a theme switch repaints the boxes.
- The scan runs once per document version, right after each edit, and a document longer than `MaxTextCharacters` shows no
  marks. An edit that changes which characters are marked redraws the view, so a mark follows a comment that opens
  above it.
- Use the renderer on the thread of its text view.

## Highlighting

`RegexHighlightingDefinition` builds a validated `RegexHighlightingRuleSet` from regex-based rules and
delimiter-based spans (the neutral model lives in `Nickelony.CodeKit.Editor.Highlighting`) and converts it
to the engine's rule set. A definition over live data rebuilds lazily when its cache version changes, and the
editor does not observe a rebuild by itself, so the host refreshes it from `RuleSetChanged`. The event is raised
on the thread that triggered the rebuild, so the handler marshals to the editor's thread:

```csharp
// Created on the editor's thread, so the handler can post back to it.
UiDispatcher ui = UiDispatcher.FromCurrent();

definition.RuleSetChanged += (_, _) => ui.Post(() => editor.SyntaxHighlighting = definition);
```

A style names its foreground as an `ArgbColor`, and `null` keeps the editor's theme color. A host that holds a
color string reads it with `ArgbColor.TryParse`, which accepts `#RGB`, `#ARGB`, `#RRGGBB`, and `#AARRGGBB` and
nothing else.

Its build-time rejections and its scan order follow the engine's highlighter:

- The engine scans each line from left to right and, at each position, applies the earliest match of any
  rule. When two rules match at the same position, the rule returned first by `BuildRules` wins, so order
  the most specific rules first.
- The engine cannot advance past a zero-length match, so a pattern that can match empty text is rejected
  when the rule set is built.
- The check runs a fixed list of probe strings, so a pattern that matches empty only on other text is not
  caught here. It then fails inside the engine during rendering, where no layer above the engine catches
  the exception.
- A pattern that uses `RegexOptions.RightToLeft` is rejected at build time: the engine scans left to
  right, so a right-to-left pattern produces matches behind the scan position.
- A match timeout that fires while the build-time probe runs the pattern surfaces from the rule set
  build; one that fires during rendering surfaces in the colorizer, where no layer above the engine
  catches it.
- A rule match spans only the current line (the engine evaluates each line separately); `BuildSpans`
  provides the delimiter-based spans, such as block comments and long strings, that stay highlighted
  across lines.
