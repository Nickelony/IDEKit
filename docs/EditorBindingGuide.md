# Editor-binding guide

This guide is for a developer adding an editor binding to `Nickelony.CodeKit`. The
editor-neutral logic a binding needs already lives in `Nickelony.CodeKit.Text`, `Nickelony.CodeKit.Editor`,
`Nickelony.CodeKit.LanguageFeatures` and `Nickelony.CodeKit.LanguageFeatures.Controllers`: the text model, edit
kernel, planners, request coordination, feature contracts and payloads, and the controllers that drive them.

The `Nickelony.CodeKit.Editor.Wpf` and `Nickelony.CodeKit.LanguageFeatures.Wpf` packages are the WPF
binding; the `Nickelony.CodeKit.Editor.Avalonia` and `Nickelony.CodeKit.LanguageFeatures.Avalonia` packages
are the cross-platform Avalonia/AvaloniaEdit binding.

They are the worked example of the shape this guide describes: every piece named in section 3 has a
counterpart in both, and the binding test suites pin their behavior.

The AvaloniaEdit binding is the `Nickelony.CodeKit.*.Avalonia` projects, each beside its WPF twin in the
folder of its feature, such as `src/CodeKit/Editor/`, with its suites in the same folder of `tests/CodeKit/`.
Its engine-neutral files are shared with the WPF binding ([editor sharing guide](EditorSharingGuide.md)), and
its engine divergences are the pieces section 4 marks as intentionally per-binding:

- It has no freezables, and its margin properties are `StyledProperty<T>` fields instead of
  `DependencyProperty` fields.
- It has no ambient pointer position, so its `TryMoveCaretToPointerPosition` takes the `PointerEventArgs` that
  carries one.

[Editor-binding patterns](EditorBindingPatternsGuide.md) owns the patterns a binding copies, the bring-up
order and test layering, and what a binding does not port.

| Sections | Page |
| --- | --- |
| 1. The tier model and dependency direction, 2. What a binding reuses, 3. What every binding writes, 4. Intentional per-binding pieces, 5. Sharing source and documentation between bindings | This page |
| 6. Binding patterns to copy, 7. Bring-up order and test layering, 8. Do not port | [Editor-binding patterns](EditorBindingPatternsGuide.md) |

## 1. The tier model and dependency direction

The [architecture guide](ArchitectureGuide.md#tiers) states the tier rule, and the [dependency
diagram](https://github.com/Nickelony/Toolkit/blob/main/README.md#dependency-diagram) of the root README
lists the references of every package. This section applies the rule to a binding.

The dependency direction is fixed:

- A binding references `Nickelony.CodeKit.Text` and `Nickelony.CodeKit.Editor`. A binding that hosts the
  language-feature controllers also references `Nickelony.CodeKit.LanguageFeatures` and
  `Nickelony.CodeKit.LanguageFeatures.Controllers`, and its language-features package references its own base
  package.
- Each TextMate and Markdown binding package references its base package the same way, and no neutral package
  references a binding.
- The neutral packages are never pushed upward: `Text`, `Editor`, `LanguageFeatures` and its controllers must not know
  about a UI toolkit, a binding, or a concrete editor control. A type that needs a toolkit
  type lives in the binding; the neutral half is the contract, planner, or record the
  binding consumes.
- `Nickelony.Lsp.Provider.Abstractions` references `Nickelony.CodeKit.LanguageFeatures` and `Nickelony.CodeKit.Text` and no editor package,
  so a binding hosts a language provider directly. See the [consumer integration
  guide](ConsumerIntegration.md) for construction, event marshaling, and cancellation behavior.
- A binding ships as its own packages in the repository's "Editor bindings" group (root
  README) and mirrors the AvalonEdit split: a base package (documents, editing, margins,
  renderers) plus a language-features package (controller factories and sources, the completion presenter
  and its windows, the code-action presenter, themes).
- The engine-neutral Markdown content model lives in `Nickelony.CodeKit.Markdown`, a neutral package beside
  `Editor` that references `Text`, the `ColorSpaces` and `TextFiles` Toolkit packages, Markdig, and the
  logging abstractions; the Markdown bindings reference it. It stays out of `Editor` because `Editor` must not
  take Markdig.
- The engine-neutral TextMate theme model and scope-ranking rule engine live in `Nickelony.CodeKit.TextMate`,
  a neutral package beside `Editor` that references the `ColorSpaces` Toolkit package and the logging
  abstractions; the TextMate bindings reference it and convert its `ArgbColor` results to brushes. It takes no
  TextMateSharp reference, because the rule engine never reads a token model.

### Terminology

This guide uses these nouns in a precise sense:

- **binding** - the [architecture guide](ArchitectureGuide.md#binding) defines it; the bindings are
  `Nickelony.CodeKit.Editor.Wpf` and `Nickelony.CodeKit.Editor.Avalonia` with their feature layers.
- **adapter**, **bridge** - not synonyms for a binding; each names a type that adapts a neutral contract to an
  engine API (the `TextEditorAdapter`, and the `PolicyIndentationStrategy` indentation bridge). A type named
  `...Adapter` works the other way, as the [vocabulary
  table](https://github.com/Nickelony/Toolkit/blob/main/CONVENTIONS.md#vocabulary-table) defines.
- **seam** - the [editor sharing guide](EditorSharingGuide.md#2-the-shared-source-shape-lever-b) defines it.
- **engine** - the underlying text-editor toolkit a binding targets (AvalonEdit over WPF, AvaloniaEdit
  over Avalonia). This guide uses "engine-neutral" and "engine-typed" in this sense.

One naming policy follows from that vocabulary:

- **A presentation-state visibility flag is qualified only to disambiguate.** A qualifier appears only
  where the record exposes more than one hideable surface: `CompletionPresentationState.IsListVisible`
  names the list because the record also reports a tooltip, while the single-popup
  `SignatureHelpPresentationState.IsVisible` stays plain.
- **A type's role suffix names its part in a feature, not its size.** Keep one suffix per role across a
  feature.
  - `Controller` - drives one language feature for one editor, as the
    [vocabulary table](https://github.com/Nickelony/Toolkit/blob/main/CONVENTIONS.md#vocabulary-table) defines it: `HoverController`.
  - `Coordinator` - sequences collaborators that it does not own, as the
    [vocabulary table](https://github.com/Nickelony/Toolkit/blob/main/CONVENTIONS.md#vocabulary-table) defines it: `DocumentViewCoordinator`.
  - `Tracker` - follows changing state and answers queries about it, as the same rules define it:
    `UnsavedChangesTracker`.
  - `Presenter` - maps neutral state onto a toolkit surface.
- **"presentation" carries inputs; "presentation state" carries observable state.** A `*PresentationOptions`
  record holds what a controller presents; a `*PresentationState` record holds what a host reads back. Keep
  the suffixes distinct.
- **A debounced unit takes the *Scheduled* qualifier.** Its cancel verb is `CancelScheduledRequest`.
- **Write "text run style" for `TextRunStyle` and the types around it.**

## 2. What a binding reuses

The neutral packages are the reusable half of every feature, consumed as-is by a binding.

### `Nickelony.CodeKit.Text` (engine-free)

The neutral text model and edit kernel, and the identifier and diagnostic
primitives over them. The package README and `PublicAPI.*.txt` list the full surface; one exemplar per slice:

- **Text model** (`CodeKit.Text`): the snapshot, line and range primitives - `ITextSnapshot`.
- **Edit kernel and boundary** (`CodeKit.Text.Editing`): `TextEditKernel`.
- **Diagnostics vocabulary** (`CodeKit.Text.Diagnostics`): `DiagnosticSpan`.
- **Identifiers** (`CodeKit.Text.Identifiers`): `IdentifierOperations`.

### `Nickelony.CodeKit.Editor` (engine-free)

The engine-free planners and contracts over the text model: the resolve/apply planners (auto-closing, line
comments, formatting, indentation) and the contracts a binding implements. The package README and
`PublicAPI.*.txt` list the full surface; one exemplar per slice:

- **Auto-closing** (`Editor.AutoClosing`): `AutoClosingPlanner`.
- **Comment and string scanning** (`Editor.Scanning`): `CommentOperations`.
- **Line comments** (`Editor.Comments`): `LineCommentPlanner`, `BlockCommentPlanner` and `CommentContinuationPolicy`.
- **Brackets** (`Editor.Brackets`): `BracketOperations`.
- **Character marks** (`Editor.CharacterMarks`): `CharacterMarkOperations`.
- **Line commands** (`Editor.LineEditing`): `LineEditPlanner`.
- **Navigation identity and history** (`Editor.Navigation`): `NavigationLocation`, `NavigationHistory` and `CodeEditorNavigationExtensions.AttachNavigationHistory`.
- **Line-status contracts** (`Editor.LineStatus`): `ILineStatusSource`.
- **Change notifications** (`Editor.Notifications`): `IChangeNotificationSource`.
- **Formatting** (`Editor.Formatting`): `IDocumentFormatter`, and `SavePassPlanner` for the pass before a save.
- **Indentation** (`Editor.Indentation`): `IIndentationPolicy`, with the measure of a line's indentation in `LineTextOperations`.
- **Bookmarks** (`Editor.Bookmarks`): `IBookmarkSource` and `IBookmarkToggler`, with the persistence behind `IBookmarkStore`, which `BookmarkWorkspaceStore` and `BookmarkSidecarStore` implement.
- **Highlighting** (`Editor.Highlighting`): `RegexHighlightingDefinitionHooks`.
- **Scanning** (`Editor.Scanning`): `IncrementalLineStateCache` for the per-line state of a tokenizer, beside the comment and string scanners.
- **Supporting primitives**: find/replace and theming helpers.

### `Nickelony.CodeKit.LanguageFeatures` (Text + Toolkit packages)

The neutral feature contracts, one namespace per feature. Each namespace holds its provider contract (or its
source, for a push-model feature) and its request and payload records. A feature has one contract, and a controller
takes that contract from the host.

The package README and `PublicAPI.*.txt` list the full surface; one exemplar per feature:

- **Completion**: `ICompletionProvider`.
- **Hover**: `IHoverProvider`.
- **Signature help**: `ISignatureHelpProvider`.
- **Definition navigation**: `IDefinitionProvider` and `IReferenceProvider`.
- **Diagnostics**: `IDiagnosticsProvider` and `IDiagnosticsSource`.
- **Code actions**: `ICodeActionProvider`.
- **Document symbols**: `IDocumentSymbolProvider`.
- **Folding**: `IFoldingRangeProvider`.
- **Workspace symbols**: `IWorkspaceSymbolProvider`, `IWorkspaceSymbolResolver` and `IWorkspaceSymbolStreamingProvider`.
- **Semantic tokens**: `ISemanticTokensSource` with the `SemanticToken` payload.
- **Rename and formatting**: `IRenameProvider`, `IFormattingProvider`, `IRangeFormattingProvider` and `IOnTypeFormattingProvider`.

### `Nickelony.CodeKit.LanguageFeatures.Controllers` (Text + Editor + LanguageFeatures + Toolkit packages + logging)

The `Toolkit` packages it takes are in the [dependency
diagram](https://github.com/Nickelony/Toolkit/blob/main/README.md#dependency-diagram) of the root README.
The engine-free behavior that drives those contracts sits in one namespace per feature: a controller for each
feature with its options, hooks and presentation state. It also holds the `CompletionSessionKernel` and
`SnippetExpander` that completion shares, the go-to calls of `CodeEditorDefinitionExtensions`, the
`DocumentSymbolOutlineBuilder` projection, and the quick-pick modes that read the
editor or the language server.
The [import map](ConsumerIntegrationImportMap.md#packages-and-imports-by-feature) names each namespace. A language-server
package never references it.

### `Nickelony.CodeKit.Markdown` (Text + Toolkit packages + Markdig + logging)

The package is the public Markdown content model and its render settings: its `PublicAPI.Unshipped.txt` lists
them, and a binding reads them as any host does, because only `Nickelony.CodeKit.Markdown.Tests` reaches the
package's internals.

- **Content model** (`Nickelony.CodeKit.Markdown.Model`): the Markdig parse and AST walk
  (`MarkdownDocumentModelBuilder`), rooted at `MarkdownDocumentModel`, with the block and inline node
  records it produces and their alignment/emphasis enums.
- **Render settings** (`Nickelony.CodeKit.Markdown`): `MarkdownRenderTheme` and `MarkdownRenderOptions` name
  no toolkit type, so a host builds one of each for either binding; the one engine-typed callback, the
  code-block highlighting installer, is an argument of the binding's renderer entry points.
- **The render plan is in the package** (`Nickelony.CodeKit.Markdown.Planning`). `MarkdownRenderPlanner` turns the
  content model into plan nodes that both emitters read, so the layout decisions exist once. The block-layout
  measurements, heading-scale lookup and code-surface inner width it applies are internal to the package, so
  tuning one changes no published contract.
- **The highlighting resolution order is in the package.** `MarkdownHighlightingResolver` applies the
  language-to-definition resolution order over a binding-supplied registry.
- **Block text is normalized inside the package.** The builder normalizes raw HTML block text, and
  `MarkdownCodeBlock.NormalizedCode` hands a code block's text to the bindings' code-block factory, so no
  binding links a copy of the rule.

### `Nickelony.CodeKit.TextMate` (Toolkit ColorSpaces + logging)

The package holds the TextMate token theme and the rule engine that ranks it, and a binding reads them as any
host does, because only `Nickelony.CodeKit.TextMate.Tests` reaches the package's internals.

- **Theme model** (`Nickelony.CodeKit.TextMate`): `TextMateTokenTheme` and its `TextMateTokenThemeRule`
  declarations, which hosts usually deserialize from theme data.
- **Rule engine**: `TextMateScopeResolver` parses the rules once, ranks the matches the way VS Code does, and
  returns a `TokenStyle`, an `ArgbColor` with font traits.
- **Conversion is the binding's job.** `TextMateThemeStyleResolver` of each binding turns a style into its
  brush and text decorations once per distinct style, so the package holds no toolkit type.

## 3. What every binding writes (AvalonEdit reference)

A binding ships each piece itself; the menu and window collaborators behind a piece stay internal, so a
binding is free to arrange them differently.

| Piece | AvalonEdit reference | Composes |
|---|---|---|
| Snapshot and document adapters | `TextDocumentSnapshot` (base) | `CodeKit.Text` snapshot/line contracts (`ITextSnapshot`) |
| Editor contract adapter | `TextEditorAdapter` and `TextEditorExtensions.GetCodeEditor` (base) | `CodeEditor` (`Editor`), with `IUiDispatcher` for its dispatcher |
| Edit-target adapter | `TextEditorEditTarget` (base, internal; the adapter hands it out as `CodeEditor.EditTarget`) | `ITextEditVersionTarget` (`CodeKit.Text.Editing`) |
| Auto-closing input service | `AutoClosingService` and `AutoClosingSession` (base) | `AutoClosingPlanner` (`Editor.AutoClosing`) |
| Bracket pair colors | `BracketPairColorizer` (base) | `BracketOperations` (`Editor.Brackets`), `CommentSyntax` (`Editor.Scanning`) |
| Character marks | `CharacterMarkRenderer` (base) | `CharacterMarkOperations` (`Editor.CharacterMarks`), `CommentSyntax` (`Editor.Scanning`) |
| On-type formatting attachment | `FormattingServiceExtensions.AttachOnTypeFormatting` (language features) | `FormattingService` (`Controllers.Formatting`), `IOnTypeFormattingProvider` (`LanguageFeatures.Formatting`) |
| Pointer-to-offset helpers | `TextAreaExtensions` and `TextEditorNavigationExtensions` (base) | none - they map a point through the layout of the text view |
| Navigation history reporting | `NavigationHistoryObserver` (base) | `NavigationHistory`, `CodeEditorNavigationExtensions.AttachNavigationHistory` (`Editor.Navigation`) |
| Pointer-driven definition navigation | `TextAreaNavigationExtensions.AttachGoToDefinitionOnClick` (language features) | `CodeEditorDefinitionExtensions` (`Controllers.Navigation`), `IDefinitionProvider` (`LanguageFeatures.Navigation`) |
| Line-status margins and markers | `LineStatusMarginBase` (base) | `Editor.LineStatus`/`Editor.Bookmarks` contracts |
| Bookmark persistence | `BookmarkTracker.SaveTo` and `RestoreFrom` (base) | `Editor.Bookmarks` store contracts |
| Diagnostics renderer | `DiagnosticsRenderer` (base) | `CodeKit.Text.Diagnostics` span and severity, fed by `DiagnosticSpanConversion` (`LanguageFeatures.Diagnostics`) |
| Text run styling | `TextRunStyle` (base) | none - toolkit styling |
| Regex highlighting | `RegexHighlightingDefinition` adapter (base) | `Editor.Highlighting` rule/span/style model |
| Dispatcher adapter | `UiDispatcher` (`Nickelony.Toolkit.AsyncCoordination.Wpf`, a package of its own) | `IUiDispatcher` (`Nickelony.Toolkit.AsyncCoordination.Threading`) |
| Completion controller factory | `CompletionControllerFactory` and `CompletionPresenter` (language features) | `CompletionController`, `ICompletionPresenter`, `CompletionEditorContext` and the shared session kernel (`Controllers.Completion`), with the `LanguageFeatures.Completion` contracts |
| Hover controller factory | `HoverControllerFactory` (language features) | `HoverController`, `IHoverPointerSource`, `HoverPointerOptions` (`Controllers.Hover`) and the `LanguageFeatures.Hover` provider and request contracts |
| Signature-help controller factory | `SignatureHelpControllerFactory` (language features) | `SignatureHelpController` and its options (`Controllers.SignatureHelp`), with the `LanguageFeatures.SignatureHelp` provider and payload family |
| Diagnostics controller factory | `DiagnosticsControllerFactory` (language features) | `DiagnosticsController` and its hooks and options (`Controllers.Diagnostics`), with the `LanguageFeatures.Diagnostics` provider and source contracts |
| Folding controller factory | `FoldingControllerFactory` and `FoldingPresenter` (language features) | `FoldingController`, its hooks and options, `FoldPlan` (`Controllers.Folding`), with the `LanguageFeatures.Folding` provider and request contracts |
| Breadcrumbs controller factory | `BreadcrumbsControllerFactory` and `BreadcrumbBar` (language features) | `BreadcrumbsController` and its hooks and options (`Controllers.Breadcrumbs`), over the symbols of `DocumentSymbolController` (`Controllers.DocumentSymbols`), `DocumentSymbolPath` (`LanguageFeatures.DocumentSymbols`) |
| Sticky-scroll controller factory | `StickyScrollControllerFactory` and `StickyScrollStrip` (language features) | `StickyScrollController`, its hooks and options, `StickyScrollHeader` (`Controllers.StickyScroll`), over the symbols of `DocumentSymbolController` |
| Hover and signature-help presenters | `HoverPresenter`, `SignatureHelpPresenter` (language features) | The display hooks of `HoverControllerHooks` and `SignatureHelpControllerHooks` |
| Code-action presenter | `CodeActionPresenter` (language features) | The controller's `Actions`, marked lines and `Changed` notification |
| Semantic-token colorizer | `SemanticTokensColorizer` (language features) | `LanguageFeatures.SemanticTokens` payloads; `TextRunStyle` for painting |

The editing extensions, the line-comment, block-comment and formatting services, the indentation and line commands,
the change tracker and the context document work over `CodeEditor` and live in `Nickelony.CodeKit.Editor`, so a binding
writes none of them. It writes the adapter, and they follow.

The document-symbol, selection-range and code-action controller factories, `FormattingService`, the workspace-edit
call `ApplyDocumentEdits` and the go-to calls of `CodeEditorDefinitionExtensions` work over `CodeEditor` too and
live in `Nickelony.CodeKit.LanguageFeatures.Controllers`.

## 4. Intentional per-binding pieces

These pieces belong to the binding packages rather than `Text`/`Editor`/`LanguageFeatures`: the toolkit-adjacent surface a
binding owns. A piece identical modulo the engine namespace is single-sourced into every binding, and the
[editor sharing guide](EditorSharingGuide.md) lists the files that stay forked. Port the shape, not the code:

- **Framework-typed hooks** carry toolkit values (`ContextMenu`, windows). They are the host's own editor
  state, exposed to a binding's presenter or controller (`CodeActionMenuHooks` for the menu).
- **Engine facts** stay in the binding, which supplies the caret, the selection and the text through the
  `CodeEditor` adapter, and the offset under the pointer through a delegate or a source
  (`IHoverPointerSource`), so the host is never asked for them.
- **Themes and style resolution** bind colors, brushes, and metrics to one toolkit's rendering model (the
  colorizer's style resolver).
- **Looks and templates** belong to the [lookless controls design](LooklessControlsDesign.md), which decides
  how a control separates its look from its behavior and how a host themes it.
- **Run styles** stay engine-typed. `TextRunStyle` carries brushes, typefaces and decoration collections,
  because a neutral run format would make the binding create an engine brush or typeface for every element on
  every paint pass.
- **Presenters and popup mechanics** (`CompletionPopupPresenter`, `CompletionPopup`, the tooltip pipeline,
  `CodeActionPresenter` and its menu) are toolkit windowing, not language logic.
- **Dispatcher adaptation** wraps one toolkit's dispatcher and thread-affinity rules behind the neutral
  `IUiDispatcher` interface. The public `UiDispatcher` of `Nickelony.Toolkit.AsyncCoordination.Wpf` and
  `Nickelony.Toolkit.AsyncCoordination.Avalonia` implements it over the toolkit dispatcher, so shared
  controller code never names a toolkit dispatcher type.
- **Dispatcher adapters** come from the toolkit package, so a binding writes none of its own and references
  that package.
- **The gutter** (`EditorGutter`) shapes the list of margins of one toolkit's text area. It names the engine's
  line number margin, its dotted line and the change event of the list, so it has no engine-free half.
- **Margins and renderers** (`LineStatusMarginBase`-derived margins, `DiagnosticsRenderer`) draw into one
  toolkit's visual layers. The margins derive from the engine's `AbstractMargin`, and the renderer implements
  `IBackgroundRenderer`.
- **A margin that joins or leaves** changes the list after the change event, on the dispatcher, as
  `EditorGutter` does. The list of `TextArea.LeftMargins` refuses a change made while it raises its change
  event, once the text area and another handler are subscribed. A margin that must not draw a frame is hidden
  at once instead of being moved.
- **Input services** bind to one toolkit's event shapes (text-entering, preview key, mouse).
  `AutoClosingService` is the reference.
- **Text-area glue**, such as `TextAreaNavigationExtensions` and `TextEditorNavigationExtensions`, applies
  neutral results to a concrete editor surface.
- **`PolicyIndentationStrategy`** adapts the neutral `IIndentationPolicy` onto one toolkit's indentation
  strategy.
- **Options records** that name no engine type belong in `LanguageFeatures.Controllers`. A controller options
  record holds request timing and trigger policy, such as a debounce delay, the pointer rest delay or the
  trigger rule.
- **Controller options records** serve every binding. `HoverPointerOptions` (`Controllers.Hover`) is read by
  the binding's pointer source, so a host that targets every binding names one type;
  `CompletionControllerOptions` (`Controllers.Completion`) is another.
- **Popup and menu options** are plain numbers and flags. `CompletionPopupOptions` and `CodeActionMenuOptions`
  hold geometry that the binding applies with its own toolkit.
- **Presentation options** stay per binding, because they carry what only one engine has: the WPF tooltip
  settings of the completion options, and the menu factory of the code-action options, which takes the
  engine's text area. The popup and menu options reach the presenters through them
  (`CompletionPresentationOptions.PopupOptions`, `CodeActionPresentationOptions.MenuOptions`).
- **Presentation-state records** that name no toolkit type belong in `LanguageFeatures.Controllers` too.
  `CompletionPresentationState` and `SignatureHelpPresentationState` hold what a host reads back from a
  controller, and the other engine-free controller types and shared session helpers live there as well.
- **Engine-free pieces** stay out of a binding package. A type that names no engine type belongs in a neutral
  package (`Text`, `Editor`, `LanguageFeatures`, `LanguageFeatures.Controllers`, or a neutral package such as
  `Markdown`). So the scrolling and selection enums are the `CodeKit.Editor.Editing` types `LineScrollingMode`
  and `LineReplacementSelectionMode`, and the focus enum is `Editor.Navigation.EditorFocusMode`.
- **Shared engine-free helpers** are not binding types. One that several packages need is public API of the
  lowest package they reference, as lever A of the [editor sharing
  guide](EditorSharingGuide.md#1-levers-for-sharing) sets out.
- **The completion popup and its tooltip** exist in every binding. Each binding hosts the list of its engine
  in a `CompletionPopup` that it owns, with the tooltip pipeline, the options and the hooks that go with it,
  so a Markdown documentation renders in both. The [language-features completion
  popup](EditorLanguageFeaturesCompletionPopupGuide.md#the-completion-popup) page describes them.

## 5. Sharing source and documentation between bindings

A binding pair keeps one copy of every file, test, and documentation block that is the same in both. The
[editor sharing guide](EditorSharingGuide.md) owns the sharing levers, the shape of a shared file, and the
list of files that stay forked.
