# Per-feature notes

This page of the [language features guide](LanguageFeaturesGuide.md) owns the feature notes for the language
features that the [completion and editing payloads page](LanguageFeaturesCompletionGuide.md) does not cover,
from diagnostics to semantic tokens.

## Feature notes

### Diagnostics

- `Diagnostic.ContainsOffset` treats an empty range as containing exactly its offset, so a zero-length
  diagnostic stays reachable through exact-offset selection.
- A host that looks for the diagnostics near a range calls `TextRange.IntersectsWith` on `Diagnostic.Range`, where
  touching ranges intersect. `OverlapsWith` asks for a shared character, and `Touches(offset)` is the closed rule of
  a caret, where `Diagnostic.ContainsOffset` is the half-open rule with the empty-range exception above.
- `Diagnostic.Tags` marks text that an editor draws differently. `Unnecessary` marks unused text, which an
  editor fades, and `Deprecated` marks obsolete text, which an editor strikes through.
- A diagnostic can carry both tags, whatever its severity, and `DiagnosticSpanConversion.ToSpans` carries
  the tags to the renderer.
- `Diagnostic.RelatedInformation` lists the places that explain a diagnostic, such as the first declaration of
  a duplicate name. The list is empty when the producer gave none.
- Each `DiagnosticRelatedInformation` holds a document and a line and character range instead of offsets,
  because the place can lie in a document that the provider has not opened.
- `Diagnostic.CodeLink` is the absolute link to the documentation of `Code`, or `null`. Assigning a relative
  `Uri` throws.
- `Diagnostic` and `WorkspaceDiagnostic` compare every member by value, and the related information element by
  element in order, so a host diffs two sets with the default comparer.
- `Diagnostic.WithRange` copies a diagnostic that an edit moved, and it keeps every other member.
- `DiagnosticSpanConversion.ToSpans` throws for a `null` list or a `null` entry, so a host finds a bad list
  where it projects it.
- `DiagnosticRangeConversion.FromLineAndCharacter` turns the zero-based line, the zero-based character and the
  optional length of a host analysis into a `TextRange` against a `TextLineMap`. The caller builds the line
  map once per text. A `null` length covers the rest of the line, so character 0 with a `null` length is the
  whole line.
- The conversion clamps a coordinate instead of throwing, so one bad coordinate cannot fail the diagnostics of
  a whole project:
  - A negative value counts as zero.
  - A line past the end gives an empty range at the end of the text.
  - A character past the end of its line gives an empty range at the end of that line.
- A line past the end differs from `TextLineMap.GetOffset`, which clamps to the last line, because an empty
  range at the end keeps a compiler's end-of-file diagnostic visible.

### Hover

- `HoverInformation.DefinitionDiscriminator` is the single typed extension channel. A provider that recognizes
  a navigation target supplies a language-specific discriminator. A host passes it to `DefinitionRequest`
  unchanged, and a host that does not recognize it ignores it.
- `HoverDecision` is hover evaluation input, not a provider contract or a request snapshot. The host selects
  which diagnostic to surface when its provider offers more than one, because the presentation renders exactly
  one message.

### Document symbols

- `IDocumentSymbolProvider` answers the whole outline of a document, and `DocumentSymbolRequest` carries no filter.
  The answer is a list of symbols, an empty list when the document has no symbols, or `null` when the provider has no
  answer (no server, the capability missing, a rejected, failed or timed-out request), so a host keeps the symbols it
  shows, as for the folding ranges. `DocumentSymbolFilter.FilterByName` is the shared rule for a host that narrows the outline by a name: a blank
  filter keeps every symbol, a symbol matches when its name contains the filter without regard to case, and a symbol
  stays visible when a descendant matches.
- Unlike the protocol's document symbol, both ranges are optional, and deprecation annotations are not
  modeled. Providers should keep `SelectionRange` contained in `Range` when both are known. The library stores
  ranges as supplied and does not validate containment, because a provider may supply partial range data.
- `DocumentSymbolOutlineBuilder` serves editor hosts that show a document outline. Its overloads produce one
  grouping level. A caller that needs deeper nesting builds the `DocumentSymbol` tree itself, because a symbol
  takes its children as an init-only list. `DocumentSymbolOutlineHooks` holds the selectors of one item type,
  and its name and kind selectors are required.
- A host that draws a symbol by its kind keeps a default branch, because the kind is open. The quick pick
  gives `Generic` and every custom kind the icon key `symbol-misc`, and, in the grouped mode, a separator of
  their own.

### Folding

- `IFoldingRangeProvider` answers the regions of a document that an editor can fold. A host without a language
  server implements it over its own parser. An empty list says that the document has nothing to fold, and
  `null` says that the provider has no answer, so a host keeps the folds it shows.
- A `FoldingRange` names a start line and an end line. Folding it hides the lines after the start line through
  the end line, so the start line stays visible and shows the collapsed text after its own text.
- `FoldingRangeKind` is an open vocabulary, like `CompletionItemKind`. `None` stands for a range with no kind,
  and `Comment`, `Imports` and `Region` are the kinds the protocol names.
- A kind beyond those three, such as one a server names, comes from `FromIdentifier` or `CreateCustom` and
  keeps its identifier. The language-server provider keeps the kind string of each range that way.
- A range carries no characters, because the editors fold whole lines. The language-server provider advertises
  `lineFoldingOnly` and ignores the character members of a range that a server sends anyway.
- The ranges come in any order and may nest. The [folding
  controller](EditorLanguageFeaturesNavigationGuide.md#folding) drops the ranges that it cannot show, and it
  clamps a range that ends past the last line.
- `ILanguageServerFeatureProvider` extends the contract, and the capability snapshot has no flag for it,
  because a host with a folding provider shows the folds unconditionally.

### Document highlights

- `IDocumentHighlightProvider` answers the occurrences of the symbol at a caret offset. An empty list says
  that the caret rests on no symbol, or that the provider has none.
- A `DocumentHighlight` pairs a `TextRange` of the text of the request with a `DocumentHighlightKind`: `Text`,
  `Read` or `Write`. The language-server provider reads a kind that the protocol does not number as `Text`,
  and it leaves out an occurrence without a usable range.
- The [highlight controller](EditorLanguageFeaturesDecorationsGuide.md#document-highlights) asks once the
  caret rests. The capability snapshot has `SupportsDocumentHighlights`, so a host can hide the marks of a
  server that has none.

### Selection ranges

- `ISelectionRangeProvider` answers the ranges that enclose a document offset as a list of `TextRange` values,
  from the innermost outward. An empty list says that the provider has no range for the offset.
- Each range of an answer contains the one before it. The language-server provider leaves out a step that
  repeats the one before it or does not hold it, and it ends the chain at a step without a usable range.
- The [selection range controller](EditorLanguageFeaturesNavigationGuide.md#selection-ranges) steps along the
  chain. The capability snapshot has `SupportsSelectionRanges`, so a host can hide the commands of a server
  that has none.

### Document links

- `IDocumentLinkProvider` answers the ranges of a document that link to a file or a URL, as `DocumentLink`
  values. An empty list says that the document has no link, and `null` says that the provider has no answer,
  so a host keeps the links it shows.
- A `DocumentLink` names a `TextRange` of the request text and the `DocumentUri` that it points to. The
  `Scheme` of the target tells the host how to open it, and what opening means stays the host's.
- A provider that computes targets on demand lists a link without a target, and implements
  `IDocumentLinkResolver`. The host resolves the one link the user chose. The language-server provider sends
  `documentLink/resolve` only for a link that it listed on the connection that is active.
- The language-server provider leaves out a link without a usable range, and a link whose target names no
  document. It keeps a link without a target for the resolve request.
- The [link controller](EditorLanguageFeaturesNavigationGuide.md#document-links) underlines the links and
  opens one on a modifier click. The capability snapshot has `SupportsDocumentLinks`, so a host can hide the
  command of a server that has none.

### Inlay hints

- `IInlayHintProvider` lists the labels that a range of the document shows between its characters, such as the
  name of a parameter or an inferred type, as `InlayHint` values. An empty list says that the range has no
  hint, and `null` says that the provider has no answer, so a host keeps the hints it shows.
- An `InlayHint` names the offset that it is drawn before, the label text, a `Kind`, whether it takes a space
  on either side, and an optional tooltip. A server's label parts join into one label, and a tooltip on the
  parts stands in for a hint without one.
- A hint is drawn, not written, so it never enters the text.
- A provider that computes tooltips on demand lists a hint without one, and implements `IInlayHintResolver`.
  The host resolves the one hint the user pointed at. The language-server provider sends `inlayHint/resolve`
  only for a hint that it listed on the connection that is active.
- `ILanguageServerFeatureProvider` extends the provider, so a host hands the language-server provider or the
  composite to the hint controller as it is. A source that has no hints implements the provider alone.
- A server asks for new hints with `workspace/inlayHint/refresh`. The language-server provider forwards the
  request, and a server's registration of the feature, through `IFeatureRefreshSource`, which the hint
  controller listens to.
- The [hint controller](EditorLanguageFeaturesDecorationsGuide.md#inlay-hints) asks for the lines that the
  editor shows. The capability snapshot has `SupportsInlayHints`, so a host can hide the toggle of a server
  that has none.

### Code lenses

- `ICodeLensProvider` lists the lines of text that a document shows above its declarations, such as a
  reference count or a link that runs something, as `CodeLens` values. An empty list says that the document
  has no lens, and `null` says that the provider has no answer, so a host keeps the lenses it shows.
- A `CodeLens` names a `TextRange` of the request text, which may be empty, because a lens belongs to the line
  that holds the start of its range. Its `Title` is the text it shows, and its `Command` is what a click runs.
- A lens that carries a `Command` and no text of its own takes the title of the command. A provider that
  computes the text on demand lists a lens with neither a `Title` nor a command, and implements
  `ICodeLensResolver`. The controller resolves the lenses that the editor shows, with up to
  `CodeLensControllerOptions.MaxConcurrentResolves` running at a time. The language-server provider sends
  `codeLens/resolve` only for a lens that it listed on the connection that is active.
- The language-server provider keeps the command of a lens whether the server executes it or leaves it to the
  client, as Roslyn leaves `roslyn.client.peekReferences`.
- `ICodeActionCommandRunner` runs the commands that the server executes, and it answers `false` for another,
  so the host's run hook interprets a client command.
- `ILanguageServerFeatureProvider` extends the provider. A server's `workspace/codeLens/refresh` reaches the
  controller through `IFeatureRefreshSource`.
- The [lens controller](EditorLanguageFeaturesActionsGuide.md#code-lenses) draws the lenses above their lines.
  The capability snapshot has `SupportsCodeLenses`, so a host can hide what depends on a lens.

### Document colors

- `IDocumentColorProvider` lists the pieces of text that stand for a color, such as a quoted hexadecimal
  literal, as `DocumentColor` values. An empty list says that the document has no color, and `null` says that
  the provider has no answer, so a host keeps the colors it shows.
- A `DocumentColor` names a `TextRange` of the request text and an `RgbColor` of
  `Nickelony.Toolkit.ColorSpaces` whose channels lie between 0 and 1, as the protocol writes them. The
  `DocumentColor` constructor rejects a channel outside that range, and `ToArgb` gives the byte channels of an
  engine.
- `IColorPresentationProvider` lists the ways to write a color in place of the text that stands for it. Each
  `ColorPresentation` has a label and a `TextIncrementalEdit` against the request text, and it may carry more
  edits, such as an import.
- A host asks for the presentations of the listed color, or of the color a picker chose, and never for every
  listed color.
- The language-server provider asks only a server that advertises `colorProvider`. It leaves out an entry
  without a range or a channel, and it clamps a channel beyond 0 and 1.
- For a presentation that sends no edit, the language-server provider replaces the range of the color with the
  label. A presentation with an edit that it cannot place is left out whole.
- `ILanguageServerFeatureProvider` extends the providers, so a host hands it to the color controller as it is.
  The capability snapshot has `SupportsDocumentColors`.
- The [color controller](EditorLanguageFeaturesDecorationsGuide.md#document-colors) draws a swatch in front of
  each color, and it writes the presentation that the user chose.

### Inline values

- `IInlineValueProvider` lists the values that a stopped debugger holds for the source of a range, as
  `InlineValue` entries, and a host draws them at the end of the lines. An empty list says that the range has
  none, and `null` says that the provider has no answer, so a host keeps the values it shows.
- An `InlineValueRequest` carries the range to list, normally the lines on show, and an `InlineValueContext`:
  the frame number of the debugger and the `TextRange` where it stopped. A provider lists no value past the
  stopped location.
- An `InlineValue` names the `TextRange` of the source that it describes, and how it gets its text. `Text` is
  the text to show, `VariableLookup` names a variable that the host's debugger reads, and
  `EvaluatableExpression` holds an expression that the debugger evaluates. A lookup states whether it
  distinguishes letter case.
- The language-server provider asks only a server that advertises `inlineValueProvider`. It leaves out an
  entry without a range or with an empty text. A lookup or an expression that names nothing looks up or
  evaluates the text of its range.
- `ILanguageServerFeatureProvider` extends the provider, and a server's `workspace/inlineValue/refresh`
  reaches the controller through `IFeatureRefreshSource`. The capability snapshot has `SupportsInlineValues`.
- The [inline value controller](EditorLanguageFeaturesDecorationsGuide.md#inline-values) asks while a debugger
  is stopped, asks the host's debugger for the lookups and the expressions, and draws the values.

### Call and type hierarchy

- `ICallHierarchyProvider` and `ITypeHierarchyProvider` answer a tree that expands one level per request.
  `Prepare...Async` returns the `HierarchyItem` values at a symbol offset, and an empty list says that the
  offset is on no function or type.
- `GetIncomingCallsAsync` and `GetOutgoingCallsAsync`, or `GetSupertypesAsync` and `GetSubtypesAsync`, list
  the level below one item.
- A `HierarchyItem` carries its own `DocumentUri` and its ranges as `TextPositionRange` values, because an
  item lies in a document that the host may not have open. `HierarchyCall.CallRanges` always addresses the
  text of the caller.
- An expansion answers `null` when the provider has no answer, such as a server that did not respond, and an
  empty list when nothing lies below the item. A host that asks again after `null` loses nothing.
- The language-server provider sends the expansion requests with the item as the server listed it. An item
  that another provider listed, or that an earlier connection listed, gets `null` and sends no request,
  because the `data` of an item means something only to the connection that listed it.
- `ILanguageServerFeatureProvider` extends the providers, so a host hands it to the hierarchy tree as it is.
  The capability snapshot has `SupportsCallHierarchy` and `SupportsTypeHierarchy`.
- The [hierarchy tree](EditorLanguageFeaturesNavigationGuide.md#call-and-type-hierarchy) loads the levels for
  a view.

### Workspace symbols

#### Merging providers

- `IWorkspaceSymbolProvider` answers a query with the symbols of a whole workspace. The provider owns the
  matching rule, so a host ranks symbols that the provider already chose and hides none of them.
- `WorkspaceSymbolMerger` is an `IWorkspaceSymbolProvider` over a list of providers, for a host that searches
  the workspaces of several languages. It asks them in parallel with one token, so canceling the token cancels
  them all, and it lists the symbols of the first provider first.
- The merger lists a symbol that two providers give alike (the same document, kind, container, name and start)
  once, under the first provider. The rule holds across providers only, so two symbols that one provider lists alike,
  as it does for symbols without a range, both stay, and the later one takes an occurrence suffix in its `Key`, which
  keeps the key unique within the document. A provider that throws costs only its own symbols.
- `WorkspaceSymbolMerger.MergeAsync` answers with the provider of each symbol, so the host resolves a symbol
  with the provider that listed it. The failures go to the `reportFault` callback of
  `GetWorkspaceSymbolsAsync` instead.
- `MergeStreamingAsync` of `WorkspaceSymbolMerger` reports the entries that arrived so far, without what another
  provider listed first, and the quick pick lists them.

#### Symbols and ranges

- A `WorkspaceSymbol` is flat. It names the symbol that contains it in `ContainerName` and carries no
  children, and it classifies itself with `DocumentSymbolKind`, the one symbol vocabulary of the library.
- `WorkspaceSymbol.IsDeprecated` is set for a symbol that the server tags as deprecated, and a host draws it
  struck through, as the quick pick does.
- `WorkspaceSymbolLocation.Range` is `null` while the provider has not computed it, as when a language server
  lists symbols without ranges. A host that opens such a symbol asks `IWorkspaceSymbolResolver` for the range
  first.
- The resolver returns a symbol unchanged when it already has a range, when another provider listed it, and
  when an earlier connection of the server listed it, because the opaque data of a symbol means something to
  one server on one connection.
- A language server lists the symbols of every file of its workspace, so `WorkspaceSymbolLocation.DocumentUri`
  names documents that no editor has open.
- LuaLS and Roslyn answer with ranges. The entries that carry a bare `{ uri }` location and a resolve round
  trip are specified but not sent by either, so the tests of those paths use synthetic answers.

#### Streaming and readiness

- `IWorkspaceSymbolStreamingProvider` extends `IWorkspaceSymbolProvider` for a source that streams its
  symbols, and `ILanguageServerFeatureProvider` extends it. `StreamWorkspaceSymbolsAsync` reports each batch
  to an `IProgress<IReadOnlyList<WorkspaceSymbol>>` as it arrives, and it returns the whole list.
- A batch holds no symbol that an earlier batch held.
- The language-server provider implements the streaming with a partial-result token, so a server that streams,
  such as Roslyn, lists a large workspace before it finishes. A server that ignores the token reports nothing
  and answers the whole list.
- `IWorkspaceSymbolReadiness` is a sibling of `IWorkspaceSymbolProvider` for a source that loads before it can
  answer, and `ILanguageServerFeatureProvider` extends it. The language-server provider implements it from the
  `$/progress` work that the server has begun and not ended, and a lost connection ends that work.
- The composite implements the interface explicitly, as the language-server provider does, and is loading while a
  member is. A host that finds no symbol waits on `WaitUntilLoadedAsync` through the interface and asks again,
  as the quick pick does, and a provider without the interface keeps the single ask.
- The language-server provider starts its stopped server for a search and answers once the server has
  initialized, bounded by the request timeout. An empty list ends the wait while the start goes on.

### Signature help

- `SignatureHelpInformation.ActiveParameterIndex` applies the LSP precedence. The active signature's own
  selection wins when it is specified, and an explicit `None` means no active parameter.
- Otherwise the payload-level selection applies. `NotSpecified` and an out-of-range index select the first
  parameter, and `None` reports none.
- A signature without parameters always reports `null`.
- `WithActiveSignature` re-resolves the active parameter for the newly selected signature by the same rule.
- `SignatureInformation.ActiveParameterSelection` and `SignatureHelpInformation.ActiveParameterSelection` read back
  the three-state selection as it was constructed, which a host that decorates the payload needs to build it
  again. The language-server provider writes each signature's own selection into the retrigger context with them.
- `SignatureInformation.GetParameterLabelRange(index)` answers the span to highlight: the `LabelRange` of the
  parameter, or else a whole-word search for its label after the previous parameter's span (after the signature
  name for the first parameter), or `null`.

### Navigation

- `DefinitionLocation.DocumentUri` names the document of the definition. `null` means the requested document,
  and a value names another document, whose opening is the host's.
- `SelectionRange` identifies the definition's name. It is expected to be contained in `TargetRange`, and the
  host navigates to its start, or to `TargetRange.Start` when it is `null`.
- The `GoTo...Async` calls of `CodeEditorDefinitionExtensions` resolve through asynchronous callbacks. An
  offset outside the text of the editor resolves to no navigation: `false`, or an empty result that did not navigate
  for `GoToImplementationAsync`.
- `GoToDefinitionByHoverAsync` composes a hover provider and a definition provider to resolve the symbol under
  the pointer.
- `DefinitionRequest` names the symbol and carries its `SymbolOffset` when the caller has one, so a language
  server resolves by position and a name-catalog provider resolves by name.
- `ITypeDefinitionProvider`, `IDeclarationProvider` and `IImplementationProvider` take a `DefinitionRequest`.
  The first two answer a single `DefinitionLocation`, and the implementation provider answers a list. A
  provider that answers by name only does not implement them.
- `GoToImplementationAsync` resolves a list of locations the way `GoToDefinitionAsync` resolves one, and it
  leaves out a location in the requested document that the text of the editor cannot hold. Its
  `ImplementationNavigationResult` says with `Navigated` whether the single location was navigated to.

### Semantic tokens

The slice ships payloads, well-known name constants, and the `ISemanticTokensSource` contract, because tokens
reach a host as a push: the source raises an event when the tokens of a document change.

The language-server provider also requests `textDocument/semanticTokens/full` after an open, once a run of
changes settles, and when the server asks for a refresh. Each set carries the version of the text it was
computed for, which is the number that the host gave that text, so a consumer can tell how far the text has
moved since. The version is `null` when the text has no number.

`GetSemanticTokens` returns a `SemanticTokensSnapshot`, which holds the tokens and that version from one read,
and `SemanticTokensChangedEventArgs` carries the same pair. The snapshot keeps the list it is given and rejects a
`null` element, so a source passes a list it no longer changes. The [editor language-features decorations
guide](EditorLanguageFeaturesDecorationsGuide.md#semantic-tokens) says which number the editor carries a late
set by.

Hosts convert their own token models, and `Nickelony.Lsp.Provider` ships the shared protocol-token conversion.
