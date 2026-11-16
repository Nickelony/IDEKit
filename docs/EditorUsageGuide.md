# Editor usage guide

This guide is for a host consuming a `Nickelony.CodeKit` editor binding. The WPF binding is
`Nickelony.CodeKit.Editor.Wpf`; the cross-platform binding is `Nickelony.CodeKit.Editor.Avalonia`. Both
expose the same surface over their engine's editor control, except where the engine forces a difference.

One example is `TextEditorNavigationExtensions.TryMoveCaretToMousePosition`, which reads the ambient mouse position in
WPF and takes the `PointerEventArgs` that carries the position in Avalonia. Both move the caret only for a position
inside the text view, so a pointer over a margin or a scroll bar leaves it. The wiring below reads the same in either.

The sample hosts wire these services to a running editor: see
[`SampleEditingFeatures`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Editing/SampleEditingFeatures.cs) for typing assistance and
[`SampleLineStatus`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Editing/SampleLineStatus.cs) for bookmarks and change markers.

The [editor binding guide](EditorBindingGuide.md) covers the structure of the binding packages and adding a new
binding.

## Imports

Each feature has a namespace in the neutral `Nickelony.CodeKit.Editor` package and one in the binding, so wiring one
feature imports both. A host that wires several features declares the imports once in a `global using` file. This one
serves a WPF host that uses the features of this guide, and an Avalonia host writes `Avalonia` for `Wpf`:

```csharp
global using Nickelony.CodeKit.Editor;
global using Nickelony.CodeKit.Editor.AutoClosing;
global using Nickelony.CodeKit.Editor.Bookmarks;
global using Nickelony.CodeKit.Editor.Brackets;
global using Nickelony.CodeKit.Editor.Editing;
global using Nickelony.CodeKit.Editor.Highlighting;
global using Nickelony.CodeKit.Editor.Indentation;
global using Nickelony.CodeKit.Editor.LineEditing;
global using Nickelony.CodeKit.Editor.LineStatus;
global using Nickelony.CodeKit.Editor.Wpf;
global using Nickelony.CodeKit.Editor.Wpf.AutoClosing;
global using Nickelony.CodeKit.Editor.Wpf.Bookmarks;
global using Nickelony.CodeKit.Editor.Wpf.Brackets;
global using Nickelony.CodeKit.Editor.Wpf.Diagnostics;
global using Nickelony.CodeKit.Editor.Wpf.Highlighting;
global using Nickelony.CodeKit.Editor.Wpf.Indentation;
global using Nickelony.CodeKit.Editor.Wpf.LineStatus;
global using Nickelony.CodeKit.Text.Editing;
```

The [import map](ConsumerIntegrationImportMap.md#packages-and-imports-by-feature) lists the namespaces of every other feature.

## The editor contract

An editor feature that needs only the text, the caret, the selection or the view of an editor takes a `CodeEditor` of
`Nickelony.CodeKit.Editor`, and not the control of an engine. The binding gives the contract over its control, and
`GetCodeEditor` returns the same adapter for the same control every time:

```csharp
TextEditorAdapter codeEditor = editor.GetCodeEditor();   // a CodeEditor; editor is the TextEditor of the engine
TextEditor control = codeEditor.Engine;                   // the control again, for a renderer or a margin
```

- **The adapter holds the control and the engine types.** `TextEditorAdapter.Engine` is the control, so a renderer, a
  margin, a colorizer or an element generator still reaches the engine. Those extension points, and the constructors
  of the controls, are bound to the engine and take its types.
- **The editing extensions and services work on the contract.** The programmatic edits, the indentation and line commands,
  the comment and formatting services, the navigation locations and the context document take a `CodeEditor`, so the
  examples below call them on `codeEditor`. What reads the engine's input or layout keeps the engine types: mapping a
  point of the screen to an offset, the auto-closing service, and the renderers, margins and colorizers.
- **A navigation location is planned, then applied.** `ApplyLocation` plans the selection, the caret and the line to
  reveal with `NavigationLocationPlanner`, which returns a `NavigationLocationPlan`, and applies the plan through the
  members of the contract.
- **The members are the ones the features read.** They cover the dispatcher, the text and its snapshot, the edit
  target, the caret, the selection, the lines, the view, the indentation options, and the events that follow a
  replaced document, an edit, the caret, the selection and the scroll position. Every member runs on the thread of
  the dispatcher, and every event is raised there.
- **The adapter subscribes only while an event has a handler,** so an adapter nobody listens to adds no handler to the
  control or its document.
- **A host with another control derives from `CodeEditor`** and implements every abstract member. A member added after
  the first release is virtual with a default, so a derived class keeps compiling.
- **A seam that also serves something that is no editor stays an interface.** `ITextEditTarget` and
  `ITextEditVersionSource` belong to the text model, and a view of a document that shows no editor implements them
  when it takes part in the edit-target contract below. `IChangeNotificationSource` is implemented by the trackers and
  the controllers that feed a margin. `IEditorContextDocument` describes a document that an editor shows or a store
  holds.

## Thread affinity

The editor-facing helpers, services, margins, and renderers are called on the UI thread that owns the
editor, like all engine document access. The documented cross-thread exceptions are the members whose
own documentation states the rule: a `TextDocumentSnapshot` may be read from any thread after it is
captured, and `UnsavedChangesTracker.SetBaseline` may be called from any thread.

`UnsavedChangesTracker.Changed` is raised on the thread that caused the change. For an edit it arrives
inside the document's own change notification, so a subscriber must not edit the document synchronously
(the engine rejects a change inside another change).

Shared controller code marshals across the boundary through the engine-neutral
`Nickelony.Toolkit.AsyncCoordination.Threading.IUiDispatcher` interface. `Nickelony.Toolkit.AsyncCoordination.Wpf` and
`Nickelony.Toolkit.AsyncCoordination.Avalonia` adapt it: `UiDispatcher.From(dispatcher)` wraps a specific dispatcher,
and `UiDispatcher.FromCurrent()` wraps the calling thread's dispatcher on WPF and `Dispatcher.UIThread` on Avalonia.

## Lifecycle

- A margin detaches when it is removed from the editor's margins: the source-notification subscription
  ends with the text-view connection.
- `UnsavedChangesTracker` and `DocumentLineStateCache<TState>` dispose optionally. Both keep working
  without disposal, and a disposed instance degrades to reporting no marked lines or `default` states
  instead of throwing from a render pass. A write to a disposed instance still fails:
  `UnsavedChangesTracker.SetBaseline` raises `ObjectDisposedException`.
- Without a document, the editing helpers throw `InvalidOperationException` ("The editor has no document
  assigned."), the auto-closing handlers report no action, and the read-only members report the absence:
  `GetMarkedLineNumbers` returns an empty list, `TryGetOffsetFromPoint` returns `false`, and the bookmark
  tracker reports no bookmarks.

## Programmatic edits and the edit-target contract

The editing operations apply through an optional `ITextEditTarget` (the Text interface for targets that own
document store), so the generic helpers stay reusable while a host wires the target where it needs
it. With no target, edits apply directly to the editor's document through the built-in
target of `CodeEditor.EditTarget`; with a target, the edit goes through it.

A host-supplied target must satisfy the contract:

- It holds the same content as the editor's document when the call is made.
- It applies synchronously; the document is updated before the call returns.
- The whole batch is a single undo step, or the target documents its own granularity; the built-in target
  applies one undo step.
- A target that is not the built-in one is free to raise its notifications per operation, while the built-in
  target replaces the span the batch covers in one document change, so a `Changed` handler of the document runs
  once per batch and the engine's anchors still move per operation.

The requested caret and selection offsets are clamped to the editor's current document length, not to the
target's content. A target that does not update the editor's document leaves that length stale, so the
host sets the view state after it publishes the change.

The built-in target of `CodeEditor.EditTarget` derives its change stamp from the editor's current document, so a
document swap, including clearing the document, invalidates a batch prepared against the previous
document once `CaptureVersion` observes it. It holds no event subscriptions. `Text` and `Version` never
throw: an editor without a document reports empty text, and `Version` changes only when `CaptureVersion`
or an apply observes a change.

`Apply` throws `InvalidOperationException` and `TryApply` reports `false` for an editor without a
document, unless the batch is entirely no-ops, which changes neither the document nor the undo stack and
needs no document.

The same optional target is exposed by the other editing surfaces:

- `LineCommentService.ApplyEdit`, `BlockCommentService.ApplyEdit` and `DocumentFormatterService.FormatDocument` route comment
  transformations and whole-document formatting through it; the formatter receives the editor's text, and
  `FormatDocument` throws `InvalidOperationException` before it runs the formatter when the target's content
  differs from the editor's document.
- `CodeEditorEditingExtensions` exposes it on its replacement operations; its selection and caret helpers
  act on the editor directly, so a host that owns its documents must observe those calls and keep
  its own content in sync.
- `AutoClosingService.ApplyTextEntering` and `TryDeletePair` apply the typed pair (or the pair
  deletion) through it as one batch, so a single undo removes or restores the whole pair.
- `TryDeletePair` belongs in a tunneling key-down handler (`PreviewKeyDown` on WPF, a tunneling `KeyDown` handler on
  Avalonia), because the text area marks Backspace handled in its own bubbling handling and the method then does
  nothing.

`AutoClosingService.ApplyTextEntering` ignores an input event that is already handled and an editor without a
document. The rest of its behavior:

- **An insert action** applies the typed text and the closing text as one edit, keeps the caret between them, and
  marks the event handled. A refused insertion at the caret, which the editor's read-only section provider
  decides, leaves the event unhandled.
- **A non-empty selection is wrapped** and stays selected, unless `AutoClosingOptions.SurroundMode` or the
  `WrapSelection` of the pair keeps its kind from wrapping. A whitespace-only selection, a selection that only
  repeats the typed quote text, and a selection the provider will not replace wholesale fall through to normal
  text input. A column selection wraps each of its non-empty parts in the same edit and stays a column selection
  over the enclosed text, and the same cases fall through when taken over its parts.
- **A skip action** moves the caret past the existing closing text and marks the event handled without changing
  text or involving a target. It is ignored when a selection is active.
- **A handled event raises no `TextEntered`**, so a host that reacts to typed characters, such as a completion
  or signature-help trigger, also reacts to a result whose action is not `None`.

`TryDeletePair` removes the pair as one edit when the opening token ends at the caret and its closing text
starts there, and `AutoClosingOptions.PairDeletionTracking` decides whether the pair qualifies. It does nothing
when the event is already handled, the key is not Backspace, a Ctrl or Alt modifier is held, the editor has no
document or has an active selection, or the editor's read-only section provider refuses the deletion.

`FormattingService` in `Nickelony.CodeKit.LanguageFeatures.Controllers` is the formatting service for a provider: it asks an
`IFormattingProvider` to format the document, converts the answer's line and character edits to offsets, validates
them as one batch, and hands the batch to `IDocumentFormatterService.ApplyEdits`. It reports the result as a
`FormattingOutcome` instead of throwing, and an edit the user makes while the provider works makes the
outcome `Stale`, so the answer never overwrites it. A token canceled before the edits are applied makes it `Canceled`.

The same service formats a part of the document. `FormatRangeAsync` asks an `IRangeFormattingProvider` to format a
`TextRange`, and `FormatOnTypeAsync` asks an `IOnTypeFormattingProvider` to format around the caret after a character
was typed. Both apply the answer with the rules above, so the answer to an earlier keystroke is dropped as `Stale`
once the document moved on.

`AttachOnTypeFormatting`, an extension of `FormattingService` in the engine package of the language features, requests the
on-type formatting for a text editor until the returned subscription is disposed:

- The characters come from a provider that implements `IOnTypeFormattingTriggerCharacters`, and a provider without it
  triggers on nothing. `LanguageServerFeatureProvider` implements it from the negotiated `documentOnTypeFormattingProvider`
  capability, which is the first trigger character followed by the further ones.
- A later trigger cancels the request of the earlier one, and disposal cancels the one in flight.
- A fault of the provider goes to the optional `reportFault` callback, because no caller awaits a request that a
  keystroke started.

A line number passed to `SelectLine` or `ReplaceLine` is one-based and must name a line of the document, or the call
throws `ArgumentOutOfRangeException` before it changes anything.

`AutoClosingService`, `LineCommentService`, and `BlockCommentService` are sealed classes that a host composes once per
editor, and `IDocumentFormatterService` is the interface that a host implements to format with a formatter of its own.
Fixed behavior is a static helper class; behavior a host may substitute per editor is an instance service
behind an interface.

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
`BookmarkSidecarStore`, which writes a sidecar file next to each document; the
[editor guide](EditorGuide.md#bookmarks) says which to take. A host restores bookmarks by passing one-based line
numbers to `BookmarkTracker.RestoreBookmarks`, or through `BookmarkTracker.RestoreFrom`, which leaves
the tracker unchanged when the store reports a failed load. A host saves through `SaveTo`, which
persists the numbers `GetMarkedLineNumbers` reports.

While a `BookmarkMargin` is attached to a text view and the source implements
`IChangeNotificationSource`, the margin subscribes to the source's `Changed` event and invalidates
itself, so programmatic toggles and restores need no manual invalidation. A row without a bookmark
previews the flag at `HoverPreviewOpacity` while the pointer rests on it, so the margin reads as
clickable before it is used; an icon margin that previews nothing leaves that value at its default of
zero, as `CodeActionMargin` does. A guarded save reads:

```csharp
bookmarks.Changed += (_, _) =>
{
    // While the bookmarks are not bound to the current document (for example after a document
    // swap and before a restore), SaveTo throws instead of deleting the stored bookmarks; guard
    // the save with IsBoundToCurrentDocument (or skip/defer it) in that window.
    if (bookmarks.IsBoundToCurrentDocument)
        bookmarks.SaveTo(store, documentUri);
};
editor.TextArea.LeftMargins.Add(new BookmarkMargin(bookmarks, bookmarks));
```

## Change markers

`ChangeMarkerMargin` is driven by a pluggable `ILineStatusSource` from `Nickelony.CodeKit.Editor.LineStatus`.
The built-in `UnsavedChangesTracker` marks the lines that differ from a recorded baseline: deletion-only
edits mark nothing, and a final line terminator is part of the comparison, so adding one marks the
trailing empty line. Line terminators are normalized before comparison, so CRLF, LF, and lone CR compare
equal.

A host records the baseline after a load or save with `UnsavedChangesTracker.SetBaseline`, or lets the tracker
follow an `ISavedTextSource` with `Follow`: the tracker takes the saved text of the source as the baseline now and each
time the source reports a new one. A document view that derives from `DocumentTextViewBase` is such a source. It reports
the text of each snapshot it synchronizes to that has no unsaved changes, so a save, a reload from disk and a rename move
the baseline without a call from the host; a view opened on a document that already has unsaved changes has no saved
text until the next save, and a closed view has none. A different source can render other kinds of change markers, such as git diff lines; the tracker follows the document
its provider returns, reattaching when the provider returns a different one.

Because the tracker implements `IChangeNotificationSource`, an attached margin invalidates itself after
`SetBaseline`; a source that does not raise that notification requires the host to invalidate the margin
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

`DiagnosticsRenderer` is an `IBackgroundRenderer` that underlines the segments `ApplySegments` hands it and
redraws its layer. A host that underlines language-feature diagnostics creates the renderer through the
[diagnostics controller](EditorLanguageFeaturesDecorationsGuide.md#diagnostics) of its LanguageFeatures binding, and a host
that draws its own diagnostics projects them with `DiagnosticSegmentConversion.Project`:

```csharp
var renderer = new DiagnosticsRenderer(editor.TextArea.TextView);
editor.TextArea.TextView.BackgroundRenderers.Add(renderer);

// myDiagnostics is the host's IReadOnlyList<Diagnostic>, for example the latest diagnostics
// its language-feature provider published.
renderer.ApplySegments(DiagnosticSegmentConversion.Project(myDiagnostics));
```

- Each segment is anchored to the document the view shows, so an underline follows the edits made after it until
  the next `ApplySegments`, and a deletion over a whole segment removes its underline.
- `TryFindSegmentAt` answers the segment at an offset of the edited text, as its index in the applied list, and
  `TryGetSegmentRange` answers where the segment of an index sits now.
- A document replaced in the view draws nothing until the next `ApplySegments`.
- The renderer draws in the selection layer by default; assign `DiagnosticsRenderer.Layer` before attaching it
  when another layer is needed.
- The colors are the keys `DiagnosticsRendererErrorBrush`, `DiagnosticsRendererWarningBrush`, `DiagnosticsRendererInformationBrush` and
  `DiagnosticsRendererHintBrush`, so a switch of the theme variant repaints the underlines. A pen that the host assigns outranks its key,
  and assigning `null` returns to it. Assigning a pen does not redraw, so invalidate the view after it, for example with `TextView.Redraw()`.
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
`EditorResourceKeys`, which the [theming guide](ThemingGuide.md) explains: `EditorSurface.ApplyStyle(editor)` styles an
editor, its text area and its text view, and a host that creates an editor of its own calls it once. The find bar needs no
call, because it is a lookless control with a default theme.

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
- **A renderer does not redraw when a brush or pen that the host assigned changes.** The host invalidates the view as above.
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
- **The dotted line goes, and a spacer holds the text padding.** The spacer is the last margin of the gutter and is
  `TextPadding` wide; `KeepSeparator` keeps the dotted line, and a `TextPadding` of `0` adds no spacer.
- **The shape survives what the engine and the host do to the list.** A toggle of `ShowLineNumbers` creates a new line number
  margin that the call replaces at the index the engine gave it, so a host that moves its own margins to the front of the
  gutter after each toggle finds them where it put them, and a margin that joins later, such as the folding margin, is placed
  before the spacer.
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

## Indentation

`PolicyIndentationStrategy` bridges an `IIndentationPolicy` of `Editor` onto the engine's indentation strategy:

```csharp
editor.TextArea.IndentationStrategy = new PolicyIndentationStrategy(editor.Options, myPolicy);
```

The policy answers each new line with an `EnterAction`, which is relative to the line above:

```csharp
public EnterAction GetEnterAction(in IndentationRequest request) =>
	request.PreviousLineText.TrimEnd().EndsWith('{') ? EnterAction.Indent : EnterAction.None;
```

`DetectIndentation` guesses what the document indents with and sets the options of the editor to it, and the
conversions change the text and the options together:

```csharp
IndentationDetection detection = codeEditor.DetectIndentation(defaultInsertSpaces: true, defaultSize: 4);

codeEditor.ConvertIndentationToTabs();
```

- `ConvertIndentationToSpaces` and `ConvertIndentationToTabs` read the tab size from `CodeEditor.IndentationSize`, and
  `ResizeIndentation` takes the current and the new size. Each one sets `InsertSpaces` to match the text,
  even when no line changes, and `ResizeIndentation` also sets `IndentationSize` to the new size.
- A conversion replaces only the leading whitespace of the lines that change, as one batch in one undo step, so
  the scroll position stays and the engine's anchors keep the caret and the selection, a rectangle included, on
  their text.
- A caret or a selection end inside a replaced indentation lands at an end of the new indentation, where the
  engine's anchors put it. Pass `IndentationCaretMode.VisualColumn` to `ConvertIndentationToSpaces` or
  `ConvertIndentationToTabs` to keep its visual column instead, clamped to the new width:
  `codeEditor.ConvertIndentationToTabs(IndentationCaretMode.VisualColumn, editTarget: null)`. A column that falls inside
  a tab puts the position before that tab, and a rectangular selection stays as the anchors leave it.
- The options are not part of the undo step, so an undo restores the text and keeps the options.
- A conversion that changes nothing leaves the document, the undo stack and the selection untouched, and returns
  `false`.
- `DetectIndentation` copies the lines that the detector reads and no more, and returns what the text showed, so a
  host can show a detected value differently from a default.
- An optional `ITextEditTarget` routes the batch through a host-owned target that holds the same content as the
  editor.

The text inside a multi-line string must keep its tabs and spaces. Pass the lines to leave alone, which the grammar of
a TextMate session names, and read the plan to see what the conversion did:

```csharp
IReadOnlySet<int>? lines = session.GetLinesInsideStrings();

IndentationConversionPlan plan = codeEditor.ConvertIndentationToTabs(
	new IndentationConversionOptions { LiteralLineNumbers = lines ?? new HashSet<int>() },
	IndentationCaretMode.Anchored);
```

- `GetLinesInsideStrings` returns `null` until the tokenizer has read every line, so a host converts later or after the
  user waits. The numbers are one-based, and the lines are those that begin inside a string.
- The plan's `KeptLineCount` tells how many lines kept their whitespace, for a status message.
- A language whose blocks are its indentation sets `BlockWords` to the words that open a block. A conversion that could
  change a block then changes nothing, not even the options of the editor, and the plan's `BlockAtRiskLineNumber` names
  the line.
- The overloads with options take the caret mode and no edit target. A host that routes edits through an
  `ITextEditTarget` plans with `IndentationPlanner` and applies the edits itself.

`IndentationGuideRenderer` draws a dim vertical line at each indentation level of the visible lines:

```csharp
var guides = new IndentationGuideRenderer(editor.TextArea);
editor.TextArea.TextView.BackgroundRenderers.Add(guides);
```

- The text view shows no guides until the host adds the renderer to its background renderers.
- A guide sits at each indentation level that a line's leading whitespace reaches, so a tab advances to the
  next level. `Options.IndentationSize` sets the columns of one level.
- A renderer made with a text area marks the guide of the caret's scope with `ActivePen`: the block that the caret
  line opens when the next line goes deeper, or else the block the line sits in. The mark spans the lines around the
  caret that stay deeper than that guide, and the view redraws when the caret changes line. A renderer made without
  a text area marks nothing. `Dispose` stops the redraws; remove the renderer from the background renderers as well.
- A whitespace-only line takes its guides from the content lines nearest to it. When those lines reach the
  same level, it takes that level's guides. When they differ, it takes one guide for each whole level that the
  shallower line reaches, plus one for the level beneath them. A long run of blank lines can leave its middle
  lines without guides, because the search for content lines is bounded.
- The pens are the keys `IndentationGuideRendererBrush` and `IndentationGuideRendererThickness`, and the keys that end in
  `Active` for the active guide. A pen assigned to `Pen` or `ActivePen` outranks them, and the host invalidates the view
  afterwards, for example with `TextView.InvalidateLayer(KnownLayer.Background)`, because a new pen does not redraw by itself.
- The guides draw in the background layer, so the text and the selection cover them.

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
  earlier and its foreground wins over theirs. A transformer added later wins over it; remove and add the
  colorizer again to run it last. `Dispose` removes it and clears its colors.
- Set `Comments` to the [comment syntax](EditorGuide.md#brackets) of the language, or a bracket inside a string or a
  comment takes a color.
- `Pairs` names the kinds of bracket, the round, square and curly ones by default, so a host adds `<` and `>` with
  `new BracketPair('<', '>')`.
- `PairBrushes` are used in turn by depth and repeat from the first when the nesting is deeper, `UnmatchedBrush`
  paints a bracket without a partner, and `MatchBackground` paints the bracket pair at the caret. The brushes are
  the keys `BracketPairColorizerDepth1Brush` to `BracketPairColorizerDepth3Brush`, `BracketPairColorizerUnmatchedBrush`
  and `BracketPairColorizerMatchBrush`, and an assigned list or brush outranks them.
- The scan runs once per document version, and an edit that changes no bracket's depth or partnership redraws
  the edited line only. A document longer than `MaxTextLength` shows no bracket colors.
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
- Each kind of character has an option of its own in `CharacterMarkOptions`, and `MarkInComments` and `MarkInStrings`
  leave out a scope that the [comment syntax](EditorGuide.md#character-marks) in `Comments` finds.
- The colors are the keys `CharacterMarkRendererForeground`, `CharacterMarkRendererBackground` and
  `CharacterMarkRendererBorderBrush`, which the text view resolves, so a theme switch repaints the boxes.
- The scan runs once per document version, right after each edit, and a document longer than `MaxTextLength` shows no
  marks. An edit that changes which characters are marked redraws the view, so a mark follows a comment that opens
  above it.
- Use the renderer on the thread of its text view.

## Line commands

`ApplyLineEdit` duplicates, moves, joins, deletes, starts, sorts, reverses, deduplicates or trims the lines of the editor's
selection, deletes to the end of a line, converts case, or swaps characters and words:

```csharp
codeEditor.ApplyLineEdit(LineEditKind.MoveDown);
```

- The command is one undo step, and it returns `false`, with the document and the undo stack untouched, when it
  changes nothing, for example a move above the first line.
- A collapsed fold of the editor's `FoldingManager` counts as one line, so a move steps over it and a delete takes
  it whole.
- The caret and the selection come back as the [planner](EditorGuide.md#line-commands) placed them, and the view
  scrolls to the caret. Bind the commands to keys through the host's key bindings; the samples use Alt+Up and
  Alt+Down to move, Shift+Alt+Up and Shift+Alt+Down to duplicate, Ctrl+J to join and Ctrl+Shift+K to delete.
- An optional `ITextEditTarget` routes the edit through a host-owned target that holds the same content as the editor
  and applies the edit before it returns.
- `InsertLineBelow` and `InsertLineAbove` start a line and put the caret on it. They take the indentation from the
  `IIndentationPolicy` passed as `indentationPolicy`, with the editor's indentation settings as the unit, and
  without a policy the new line copies the indentation of the line beside it. The samples bind Ctrl+Enter and
  Ctrl+Shift+Enter.
- `DeleteToLineEnd` removes the text from the caret to the end of the line, or the line break at the end of a line,
  and `ToggleCase` turns the selected text, or the word at the caret, into upper case, or into lower case when it is
  upper case already. The samples bind Ctrl+Shift+Delete and Ctrl+Shift+U, and cut the text to the clipboard first.
- The transforms run the same way. `SortLinesAscending`, `SortLinesDescending`, `ReverseLines`, `RemoveDuplicateLines`
  and `TrimTrailingWhitespace` act on the lines the selection touches. `ConvertToTitleCase`, `ConvertToCamelCase`,
  `ConvertToSnakeCase` and `ConvertToKebabCase` act on the selected text, or on the word at the caret. `SwapCharacters`
  and `SwapWords` act from the caret. The samples list them in the Transform menu.
- `LineEditKind` can grow, so a host `switch` over it keeps a default branch, and a new command arrives as a new
  member:

```csharp
string Describe(LineEditKind kind) => kind switch
{
    LineEditKind.DuplicateUp or LineEditKind.DuplicateDown => "Duplicate",
    LineEditKind.MoveUp or LineEditKind.MoveDown => "Move",
    LineEditKind.Join => "Join",
    LineEditKind.Delete => "Delete",
    _ => kind.ToString(),
};
```

## Line terminators

`ConvertLineTerminators` gives every line terminator of the document one style:

```csharp
codeEditor.ConvertLineTerminators(LineTerminatorStyle.Lf);
```

- It replaces only the terminators, as one batch in one undo step, so the scroll position stays and the engine's
  anchors keep the caret and the selection, a rectangle included, on their text.
- A caret at the end of a line stays there, and a caret at the start of the next line stays on it.
- A conversion that changes nothing leaves the document, the undo stack and the selection untouched, and returns
  `false`. `Mixed` and `None` name no single terminator, so they throw an `ArgumentException`.
- The engine inserts the terminator of the caret's line when the user presses Enter, or of the line before it on the
  last line, so a converted document gets the new style for its new lines.
- A document without any line terminator has nothing to convert, so the engine inserts `Environment.NewLine` for its
  first new line, whichever style the host recorded for it. `UseLineTerminator` chooses that style instead:

  ```csharp
  using IDisposable choice = codeEditor.UseLineTerminator(LineTerminatorStyle.Lf);
  ```

  The Enter key and a paste that bring line breaks into a text with no terminator then insert the chosen style, and
  the replacement runs inside the undo step of the input. The choice lasts as long as the editor, until the handle is
  disposed or another call for the editor replaces it, and it leaves a text that has a terminator alone.
- The conversion changes the text only. A host with a [document view](DocumentViewsGuide.md#an-editor-view) needs
  no other call, because the view publishes the style of the text it holds; `GetDisplayName` of
  `LineTerminatorStyle` gives the label for a status bar.
- An optional `ITextEditTarget` routes the batch through a host-owned target that holds the same content as the
  editor.

## Pasted blocks

`PasteReindentSubscription` moves a block of lines that is pasted into an editor to the indentation of the place it was
pasted at. Create it with the policy that the editor's indentation strategy uses:

```csharp
using var reindent = new PasteReindentSubscription(editor, policy);
```

- The re-indentation runs right after the paste of the engine, inside its undo step, so one undo takes back both. The
  [editor guide](EditorGuide.md#indentation) states the rules of the target indentation.
- The engines raise no event with the range that a paste inserted. The handler therefore re-indents only when the
  last change of the document inserted the text of the paste, and leaves a paste that the engine turned into other
  text as it is.
- `IsEnabled` turns the re-indentation off and on, and `IndentationPolicy` takes the policy of another language. A
  policy that answers `Keep` for the line keeps the paste.
- A host with its own paste command inserts the text and then calls `codeEditor.ReindentPastedText(range, policy)`,
  which takes the range that the paste inserted and is one edit batch.

## Wheel zoom

`WheelZoomSubscription`, in the `Zoom` namespace of each editor binding, changes the font size of an editor with the
mouse wheel while Ctrl is held, and the editor does not scroll:

```csharp
using var zoom = new WheelZoomSubscription(editor, new WheelZoomOptions { MaxFontSize = 40.0 });

zoom.FontSizeChanged += (_, _) => settings.FontSize = editor.FontSize;
```

- One notch changes the size by `FontSizeStep` within the bounds of the options, and a trackpad adds its small steps
  up to whole notches.
- The handler listens before the editor does, and a host that keeps several editors at one size follows
  `FontSizeChanged`. `ZoomBy` applies a wheel delta that a host with its own gesture produced.
- The samples also bind Ctrl+=, Ctrl+- and Ctrl+0 to zoom in, zoom out and reset.

## Save pass

`ApplySavePass` brings the document to the form a save should write, as one undo step. Call it right before the
host reads the text to save:

```csharp
EditorConfigSettings settings = EditorConfigReader.Read(path);

codeEditor.ApplySavePass(
    new SavePassOptions
    {
        InsertFinalNewline = settings.InsertFinalNewline ?? false,
        TrimTrailingWhitespace = settings.TrimTrailingWhitespace ?? hostTrimSetting,
        LineTerminator = settings.EndOfLine,
    }
);
```

- The options mirror the `.editorconfig` settings of `Nickelony.Toolkit.TextFiles`, and both use its
  `LineTerminatorStyle`, so `settings.EndOfLine` goes in as it is. A host without `.editorconfig` fills the options
  from its own settings.
- The call returns `false`, with the document and the undo stack untouched, when the text already has the form.
- The caret and the selection stay on their text, also when the final newline lands behind the caret, and a line
  that holds the caret or an end of the selection keeps its trailing whitespace.
- The [editor guide](EditorGuide.md#save-pass) states the rules of the three changes.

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

Its build-time rejections and its scan order follow the engine's highlight engine:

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

## Host-owned defaults and engine-neutral contracts

"Host-owned" describes a type or authority the consuming host supplies and the package never creates
itself. Where the package needs a starting point, it ships a documented default the host overrides: the
margin geometry and metrics, and the default auto-closing pairs. The colors are theme keys, which the
[theming guide](ThemingGuide.md) explains.

- `BookmarkSidecarStore` requires the sidecar extension to be supplied by the host (for example
  `.bookmarks`) and uses it for every sidecar it reads or writes.
- `NavigationLocation` equality compares the document by `DocumentUri` equality, which is ordinal over the
  normalized text; `IsEquivalentTo(other, identity)` compares documents under the `DocumentIdentityPolicy` of the
  host.
- The `AutoClosingOptions` of `Editor` default to the language-neutral pairs (parentheses, braces,
  brackets, double quotes, and single quotes); language-specific tokens such as angle brackets and
  backticks are opt-in through `AutoClosingPair` presets, and quote-like pairs are configured
  explicitly with `AutoClosingPair.Kind`.
  - Auto-closing applies when the character after the caret is the end of the text, whitespace, or
    belongs to the pair kind's default auto-close-before preset
    (`AutoClosingOptions.DefaultBracketAutoCloseBefore` or `...DefaultQuoteAutoCloseBefore`).
  - `AutoCloseBefore` replaces that preset rather than narrowing it, so an empty set admits only
    whitespace and the end of the text.
  - Skipping existing closing text and Backspace pair deletion default to
    `AutoClosingTrackingMode.TrackedOnly`. Under that mode, both apply only to closing text the service
    inserted and tracked itself. A host that applies resolutions through its own edit path selects
    `Always` or `Never` instead.
- The engine-independent contracts live in the engine-neutral `Nickelony.CodeKit.Editor` package:
  `IIndentationPolicy`/`IndentationRequest`, `BookmarkSidecarStore`, and `LineCommentPlanner`.

## Provided by the engine

Some editor features need no bridge. Engine-provided features such as search, folding, and current-line
highlighting are installed directly on the editor, not wrapped by this package.
