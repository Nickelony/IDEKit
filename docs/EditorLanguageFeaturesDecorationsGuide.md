# Language-features decorations

This page of the [language-features guide](EditorLanguageFeaturesGuide.md) owns the features that mark text in
place: semantic tokens, diagnostics, document highlights, inlay hints, document colors, and inline values.

## Semantic tokens

`SemanticTokensColorizer` applies the styles that an `ISemanticTokenStyleResolver` gives semantic tokens while
the text view renders. The host adds it to the text view's line transformers and removes it before the view is
torn down, for example when the editor is closed or the view is replaced. The removal needs no unsubscribe,
because the colorizer registers no event handlers.

A host with a color theme of Visual Studio Code needs no resolver of its own: `ThemeSemanticTokenStyleResolver`
resolves each token through the `SemanticTokenStyleSet` of `ColorTheme.SemanticTokenStyles`, converts the result to the
brush and the decorations of the engine, and shares one brush among the tokens that resolve alike. Assign the
`Styles` of the next theme to switch themes, and set `LanguageId` for the rules that name a language. Either
assignment takes effect when the view next draws a line, so the host redraws the text view after it. A token that no
rule styles resolves to a style without formatting, so the TextMate colors show through.

A host that colors the tokens of a source creates the whole wiring with
`SemanticTokensControllerFactory.Create`, which adds a colorizer to the text area's view and subscribes it to
the tokens that an `ISemanticTokensSource` publishes for one document URI. The first delivery carries the
tokens the source already holds, so a second editor of an open document is colored at once. After a theme
change, a host redraws the text view.

Disposing the `SemanticTokensController` clears the tokens, unsubscribes, and removes the colorizer. A text
area that replaces its document retires the controller the same way, so a host creates a new one for the new
document.

`SemanticTokensControllerHooks` holds the callbacks a host opts into, and `SemanticTokensControllerOptions` the values
that tune them. `Changes` of the hooks takes the `ChangeTracker` of the editor's text
(`EditorChangeTracker.ChangeTracker`), so the controller carries a set that was computed for
earlier text through the typing since. `GetChangesVersion` translates the number that a source gives a text
into a version of that tracker. `RequestRangeAsync` asks the source for the lines on show before the source
refreshes the whole document. The factory takes the hooks before the options, and a hook object belongs to one
controller, because its tracker follows one editor.

- **A push redraws only the lines whose tokens changed.** `SetTokens` compares the pushed set with the one
  on show, token by token in paint order.
  - It redraws the lines of each token that only one set has, or that the sets give another type or other
    modifiers.
  - A push that changes nothing redraws nothing, and `SetTokens` returns `false`.
  - A push that differs in more than 256 separate ranges redraws the one span that holds them all.
- **Styles come from the resolver each time a line is drawn.** A resolver that answers from the current theme
  needs no rebuild, and the host only redraws the text view. The resolver runs on the UI thread during the
  render pass, so it must return quickly and must not throw.
- **The tokens on show follow the edits made after a push.** A `SemanticTokenSet` applies the changes of the
  document one at a time.
  - A change before a token moves it, and a change after it leaves it.
  - A deletion inside a token shrinks it, and word characters (letters, digits and underscores) typed inside
    it or at its end extend it.
  - Text typed at its start moves it after the typed text, and other text typed at its end leaves it.
  - A change that crosses a boundary of a token, replaces the token, or splits it with other text drops the
    token until the next push.
  - A document replaced in the view shows no styling until the next push.
- **A late set is carried through the typing since.** The controller moves the set through the changes
  recorded since the text it describes, with the rules above, so the colors land on the right text while the
  user types against a slow server.
  - A source states the number that names the text the set describes, or none for a text without a number.
  - The number is the `ChangeTracker.Version` of the text, unless `GetChangesVersion` maps it. A source of the
    host's own, such as the sample's in-process tokenizer, is handed that version with the text it tokenizes.
  - A language-server provider states the `documentVersion` that the host gave `OpenDocument`,
    `UpdateDocument` or `RenameDocument` with the text the server computed the set for, also when the host has
    published newer text since.
  - A document store numbers the texts it publishes, and an edit that the server answers states that number
    for the applier to compare, so the number cannot be the tracker version.
  - The host records the tracker version beside each number it hands the provider, while the editor still
    shows that text, and gives `GetChangesVersion` the lookup. A number the lookup does not know drops the set.
  - A set without a version, or sent to a controller without `Changes`, applies as the text is when it
    arrives. A text the host stated no version for, and a version below zero, state none.
  - A set whose version the tracker does not hold, or that more than `MaxMappedChanges` of the options outdate, is
    dropped, and the tokens on show stay until a fresh set arrives.
  - The tracker keeps every change until the host discards it with `DiscardBefore`.
- **The lines on show are asked for first.** Once the text and the viewport stay unchanged for
  `RangeDebounceDelay` of the options, and once after the controller is created, `RequestRangeAsync` of the hooks receives
  the range of the lines on show.
  - A redraw that shows the same lines of the same text, such as the one a pushed set causes, asks for
    nothing.
  - The answer reaches the controller through the source, as the answer for the whole document does, so the
    whole document replaces what the range colored.
  - A request that the next one supersedes is canceled, and a request that fails is logged and keeps the
    tokens on show.
- **A token is drawn on every line it spans.** Each line draws only the part of the token that lies on it.
- **Tokens on one line are applied in paint order.** That order is ascending start offset, then length, then
  position in the pushed set, so where two tokens overlap, the later one is applied over the earlier one.
- **`SetTokens` copies the collection.** The offsets of the pushed set address the text as it is when the
  call runs. `SetTokens` and `ClearTokens` verify the caller's access and throw `InvalidOperationException`
  off the UI thread.

## Diagnostics

`DiagnosticsControllerFactory.Create` underlines the diagnostics of one document. It installs a
`DiagnosticsRenderer` and a `DiagnosticTagColorizer` in the text view, asks an `IDiagnosticsProvider` once the
edits settle, and shows what an `IDiagnosticsSource` pushes, such as the diagnostics of a language server. Its
`identity` is the host's `DocumentIdentityPolicy`, which decides whether a pushed set names the document.
Disposing the controller removes both installed parts. The renderer draws in a layer above the selection, so a selection does
not hide the underlines, and it is not in `TextView.BackgroundRenderers`: a host that finds or removes the renderer there holds
the one it configured instead. `configureRenderer` can assign `Layer` to draw in a background layer as the renderer did before.
The colors of the renderer are theme keys, which the
[editor usage visuals guide](EditorUsageVisualsGuide.md#theming-the-visuals) describes.

```csharp
using DiagnosticsController diagnostics = DiagnosticsControllerFactory.Create(
    editor.TextArea,
    documentUri,
    identityPolicy: identityPolicy,
    provider: null,
    source: languageServerProvider);

// The diagnostic under the pointer, found where its text is now.
Diagnostic? diagnostic = diagnostics.FindAt(offset);
```

- The underlines follow the edits made after a set arrived: a line typed above an error moves its underline at
  once, and a deletion over the faulty word removes it before the producer answers.
- The newest delivery wins. A pushed set replaces the shown one, and so does the answer of a pull, unless an
  edit or a push came after the pull started.
- A pushed set is shown at the offsets it carries, in the text as it is now: the controller does not map it
  through the edits made since its producer read the text.
- A source therefore delivers only a set for the text that the host last reported, as the
  [`IDiagnosticsSource`
  contract](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures/Diagnostics/IDiagnosticsSource.cs)
  says.
  - `ProjectDiagnosticsSource` drops the result of an analysis that a later change superseded.
  - The language-server provider drops a payload that names another document version than the one it tracks.
- `CurrentVersion` names the version of the text that `Current` was computed for, which is the number the host
  gave that text and not the version of its store at the delivery. A host that tells an agent which text its
  diagnostics describe reports that number.
- The language-server provider states its version. `ProjectDiagnosticsSource` and the answer of a pull state
  none, and the controller then answers `null`.
- A set reaches the controller one dispatcher turn after its source raised it, so an edit handled in between
  shows the set at offsets that the edit has already moved, until the next set replaces it.
- Every edit restarts `DiagnosticsControllerOptions.DebounceDelay` and cancels the pull in flight, so typing
  pulls once, after the last keystroke.
- `Current` holds the ranges the producer reported, while `FindAt` and `TryGetShownRange` answer where each
  diagnostic is shown now.
- `FindAt` serves the diagnostic of a `HoverDecision`, so the hover anchors at the moved text. A problems list
  reads each row's range through `TryGetShownRange` when `Changed` is raised or the text changes.
- A controller needs a provider, a source, or both.
- A diagnostic tagged `Unnecessary` fades its text, and one tagged `Deprecated` strikes it through. The
  `DiagnosticTagColorizer` draws both.
  - The fade scales the opacity of the foreground that the text already has by the
    `EditorResourceKeys.DiagnosticTagColorizerUnnecessaryOpacity` resource, which defaults to `0.5`.
  - The strike takes the `EditorResourceKeys.DiagnosticTagColorizerDeprecatedStrikeBrush` resource, or the
    color of the text when no resource defines it.
  - A host overrides a key in the resources of the editor or of an ancestor.
- The colorizer moves itself behind the other line transformers of the view each time it gets a set, because a
  transformer that runs later sets the foreground again. Text that two diagnostics tag alike fades once.
- Build the hover of a diagnostic with `DiagnosticHoverOperations.BuildMarkdown`. It writes the severity and
  the message, then the source and the code, where the code is a link when `Diagnostic.CodeLink` is set, and
  then one link for each related place.
- Add `DiagnosticHoverOperations.RelatedInformationScheme` to the `SupportedLinkSchemes` of the Markdown
  render options. The `TryOpenLink` callback of those options then receives each click on a related place.
- The callback reads the link with `TryGetRelatedInformation` and calls
  `CodeEditor.NavigateToRelatedInformation`. That method selects a place in the document of the editor, and it
  passes a place in another document to its `tryNavigateToOtherDocument` callback, which the host opens.

## Document highlights

`DocumentHighlightControllerFactory.Create` marks the occurrences of the symbol at the caret. It asks an
`IDocumentHighlightProvider` once the caret rests and draws the answer as background rectangles behind the
text. A language server's provider answers from `textDocument/documentHighlight`. Disposing the controller
removes the renderer.

```csharp
using DocumentHighlightController highlights = DocumentHighlightControllerFactory.Create(
    editor.TextArea,
    documentUri,
    provider: languageServerProvider,
    configureRenderer: renderer => renderer.WriteBrush = themeWriteBrush);
```

- The controller asks once on the dispatcher turn after its creation. Every caret move and every edit restarts
  `DocumentHighlightControllerOptions.DebounceDelay` and drops the answer in flight, so a caret that travels
  asks once, where it stops.
- A caret move keeps the shown marks while the caret stays inside one of them, and removes them at once when
  it leaves every one. An edit removes them at once, because their ranges address text that is gone.
- An answer that arrives after a move or an edit is dropped. A request that throws keeps the shown marks and
  logs the failure, and an empty answer removes them.
- A `DocumentHighlight` carries a `TextRange` of the text of the request. An empty range, and one outside the
  text, is left out of the shown marks.
- `DocumentHighlightRenderer` fills a `Read` occurrence with `ReadBrush`, a `Write` occurrence with
  `WriteBrush`, and any other occurrence with `TextBrush`.
- Each brush is the translucent fill of a key that starts with `DocumentHighlightRenderer`. A host assigns its
  own brush to override the key.
- The renderer draws in the background layer, so the selection and the text stay above the marks.
- When the text area replaces its document, the controller removes the marks and asks and shows nothing more,
  so a host recreates it, as the [language-features
  guide](EditorLanguageFeaturesGuide.md#one-controller-per-document) says.
- A host with its own editor drives `DocumentHighlightController` directly: it supplies the text, the caret
  and the display through `DocumentHighlightControllerHooks`, and reports each move and each edit.

## Inlay hints

`InlayHintControllerFactory.Create` draws the inlay hints of a text editor between its characters. It asks an
`IInlayHintProvider` for the lines the editor shows, widened by a margin, once the lines are laid out and
after each edit or scroll settles. A language server's provider answers from `textDocument/inlayHint`.

```csharp
InlayHintGenerator? generator = null;

using InlayHintController hints = InlayHintControllerFactory.Create(
    editor.TextArea,
    documentUri,
    languageServerProvider,
    configureGenerator: created => generator = created
);

// A command shows or hides the hints without losing the controller.
hints.IsEnabled = !hints.IsEnabled;
```

- A hint takes horizontal space in front of the character at its offset and owns no offset of its own, so the
  document, the undo stack, the selection and a copy of the text never see it.
- The caret crosses a hint in the same key press that moves it over the next character. A hint at the start or
  the end of a line leaves that line start or end a caret stop of its own.
- The controller asks for the visible range only, widened by `overscanLines` on each side.
- A scroll to lines that an answer for the current text covers, or that a request in flight asks about, asks
  nothing.
- An answer replaces the hints inside the range it asked about and keeps the others.
- The generator anchors each hint to the document, so an edit moves the hint with the text until the answer to
  the new text replaces it.
- An answer that arrives after an edit is dropped. An answer of `null` keeps the hints on show, and an empty
  answer removes the hints of its range.
- A provider that implements `IFeatureRefreshSource` makes the controller ask again at once when the server
  asks for new hints.
- `ResolveAsync` completes the tooltip of a hint the user pointed at, when the provider implements
  `IInlayHintResolver`. The generator does not draw a tooltip itself: a host shows it from
  `InlayHintGenerator.Hints`.
- `InlayHintGenerator.Style` draws the hints. The default is italic text in the color of the key
  `InlayHintGeneratorForeground`.
- When the editor replaces its document, the controller removes the hints and asks nothing more, so a host
  recreates it, as the [language-features guide](EditorLanguageFeaturesGuide.md#one-controller-per-document)
  says.
- A host with its own editor drives `InlayHintController` directly: it supplies the text, the visible range
  and the display through `InlayHintControllerHooks`, and reports each edit and scroll.

## Document colors

`DocumentColorControllerFactory.Create` draws a small swatch in front of each piece of text of a text editor
that stands for a color, and writes a presentation of a color into the document on request. It asks an
`IDocumentColorProvider` for the colors of the document once the document opens and after each edit settles. A
language server's provider answers from `textDocument/documentColor`, and from
`textDocument/colorPresentation` for the presentations.

```csharp
DocumentColorGenerator? generator = null;

using DocumentColorController colors = DocumentColorControllerFactory.Create(
    editor,
    documentUri,
    languageServerProvider,
    configureGenerator: created => generator = created
);

// A click on a swatch lists the ways to write its color; the host shows the list and applies the choice.
generator!.ColorActivated += async (_, e) =>
{
    IReadOnlyList<ColorPresentation> presentations = await colors.GetPresentationsAsync(e.Color);

    if (presentations.Count > 0)
        colors.TryApplyPresentation(ChooseFrom(presentations));
};
```

- The border of a swatch is the brush of the key `DocumentColorGeneratorSwatchBorderBrush`.
- A swatch takes horizontal space in front of the first character of its color, and owns no offset of its own,
  so the document, the undo stack and the selection never see it.
- The caret crosses a swatch in the same key press that moves it over the next character.
- The generator anchors each color to the document, so an edit moves the swatch with the text until the answer
  to the new text replaces it.
- An answer that arrives after an edit is dropped, an answer of `null` keeps the colors on show, and an empty
  answer removes them. `IsEnabled` turns the swatches off and on without losing the controller.
- `GetPresentationsAsync` asks for the presentations of a listed color, or of the color a host's picker chose
  when it passes `replacement`. It answers an empty list when the document changed since the colors on show
  were listed. The token it takes reaches the presenter, linked with the lifetime of the controller: the
  cancellation of the caller's token ends the task as canceled, and disposing the controller cancels the presenter
  and answers an empty list. A replacement of the document while the presenter runs answers an empty list too.
- The presenter is the `PresentationProvider` of `DocumentColorControllerOptions` when the host sets it, and the
  color provider otherwise, when that one implements `IColorPresentationProvider`. A host that keeps the colors
  and the presentations in separate providers sets the option, and it wins over the color provider.
- `TryApplyPresentation` writes the edit of a presentation, and its additional edits, as one undo step. It
  applies only a presentation of the latest `GetPresentationsAsync` call, and only while the text is the one
  the call asked about. It answers `false` otherwise, and when the edits overlap.
- The list of presentations is the host's to show, because a picker, a menu, and a quick pick all fit. The
  sample shows it in a quick pick, `ColorPresentationQuickPickProvider`.
- When the editor replaces its document, the controller removes the swatches and asks nothing more, so a host
  recreates it, as the [language-features guide](EditorLanguageFeaturesGuide.md#one-controller-per-document)
  says.
- A host with its own editor drives `DocumentColorController` directly: it supplies the text, the display and
  the write through `DocumentColorControllerHooks`, and reports each edit.

## Inline values

`InlineValueControllerFactory.Create` draws the values that a stopped debugger holds at the end of the lines
of a text area, as `x = 3` after the line that sets `x`. It asks an `IInlineValueProvider` for the lines the
text area shows while the host says a debugger is stopped, and a language server's provider answers from
`textDocument/inlineValue`.

```csharp
InlineValueGenerator? generator = null;

using InlineValueController values = InlineValueControllerFactory.Create(
    editor.TextArea,
    documentUri,
    provider,
    // Asks the debugger for a variable or an expression; null leaves the value out.
    evaluateAsync: (value, cancellationToken) => debugger.EvaluateAsync(value.Text, cancellationToken),
    configureGenerator: created => generator = created
);

// The debugger stopped: the values appear. Clear the context when it resumes.
values.Context = new InlineValueContext(frameId, new TextRange(stoppedOffset, 0));
values.Context = null;
```

- The values take the italic text of the key `InlineValueGeneratorForeground`, and a `Style` assigned to the
  generator outranks it.
- The controller asks nothing until `Context` is set. Setting a context asks at once, and clearing it removes
  the values.
- The stopped location is clipped to the text, so a stale location never fails a request.
- A value of kind `Text` is drawn as the provider listed it.
- For a `VariableLookup` or an `EvaluatableExpression`, the controller calls `evaluateAsync` on the dispatcher
  thread, one value at a time, and draws `name = result`.
- A value whose result is `null`, or whose evaluation fails, is left out and the others stay. Without the
  hook, only `Text` values are drawn.
- The values of one line share one run of text after the last character of the line, so a line with several
  values draws them in the order of their source.
- The run owns no offset of its own, so the document, the undo stack and the selection never see it.
- A caret at the end of a line's text crosses the run in one key press, as if the run were not there. A step
  back never rests on the run.
- An answer that arrives after an edit is dropped, and the generator anchors each value to its source, so an
  edit moves the value with the text until the answer to the new text replaces it.
- A scroll to lines that the answer covers, or that a request in flight asks about, asks nothing. A server's
  `workspace/inlineValue/refresh` makes the controller ask again.
- When the editor replaces its document, the controller removes the values and asks nothing more, so a host
  recreates it, as the [language-features guide](EditorLanguageFeaturesGuide.md#one-controller-per-document)
  says.
- A host with its own editor drives `InlineValueController` directly: it supplies the text, the visible range
  and the display through `InlineValueControllerHooks`, and reports each edit and each scroll.
