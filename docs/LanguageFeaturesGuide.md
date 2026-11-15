# Language features guide

`Nickelony.CodeKit.LanguageFeatures` holds the editor- and protocol-agnostic language-feature contracts and
payload records, and `Nickelony.CodeKit.LanguageFeatures.Controllers` holds the controllers, session helpers and
resolvers that drive them, none of which names an engine type; the language-feature bindings build on both. This guide covers
the conventions those types follow, the completion model and its resolve lifecycle, the payload shapes, and the
per-feature notes that do not belong on a signature.

## Text and position conventions

- All request contracts are asynchronous and take immutable snapshots: a provider method takes a request record and a
  cancellation token. The record carries the document URI and snapshot text of a document request, and the
  feature-specific context (an offset, a symbol name, a symbol filter, or a workspace query).
- Providers must be safe to call from any thread and hold no document state.
- Every request record except `WorkspaceSymbolRequest`, which names no document, carries a required
  `DocumentUri`, and a `null` one throws `ArgumentNullException`. A language-server provider answers for `file`
  URIs only, and a local provider may ignore it.
- Position-addressed request records carry zero-based UTF-16 offsets (`CompletionRequest`,
  `HoverRequest`, `SignatureHelpRequest`, `ReferenceRequest`, `RenameRequest`), as does the
  code-action request (`CodeActionRequest`) for the requested range.
- An offset member is named for what it addresses:
  - `CaretOffset` for a request made at the caret (`CompletionRequest`, `SignatureHelpRequest`,
    `CodeActionSelection`);
  - `HoveredOffset` for a request made at the pointer (`HoverRequest`);
  - `SymbolOffset` for a symbol the request names (`ReferenceRequest`, `RenameRequest`, and the optional offset of
    `DefinitionRequest`).
- Requests that identify content by name or filter, and the whole-document requests, carry no position
  (`DefinitionRequest`, which also accepts an optional symbol offset, `DocumentSymbolRequest`,
  `WorkspaceSymbolRequest`, `FormattingRequest`, `DiagnosticsRequest`, `FoldingRangeRequest`).
- Every response payload bound to the requested snapshot uses the same offsets (`HoverInformation.Range`,
  document symbols, semantic tokens, and completion text-edit ranges).
- The exceptions use zero-based line and character positions (`TextPositionRange`): `DefinitionLocation`,
  `ReferenceLocation`, `WorkspaceSymbolLocation`, and `TextEdit`. A definition can name a document the provider has not
  materialized, so the host converts when it opens the target. `FoldingRange` is the one exception that addresses
  whole lines, by zero-based line index.
- A `DefinitionLocation` line counts LF, CRLF and a lone CR as line terminators, as `TextLineMap` does, so
  `TextLineMap.GetOffset` over the target document's text converts its positions.
- A request always travels with the exact text its offsets index. The Text package's `TextLineMap` (`GetOffset` and
  `GetPosition`) converts between offsets and positions, so hosts convert at their boundary in one place.

## Vocabulary policy

- An enum vocabulary is closed, unless the [growth routes](ArchitectureGuide.md#growth-routes) open it. A class-based
  vocabulary is open: it accepts custom identifiers, and unrecognized values are mapped at the payload or protocol
  boundary.
- **The completion taxonomy mirrors the protocol's `CompletionItemKind`**: every protocol kind has a
  well-known member whose identifier matches the protocol name, so providers map protocol kinds one-to-one
  instead of collapsing them onto renderable categories (the mapping to numeric protocol values lives in
  `Nickelony.Lsp.Provider`).
- `Generic` is the presentation fallback for an item whose producer cannot supply a category (it is not a
  protocol kind), and a member with no protocol counterpart is a library-only extension.
- `CompletionItemKind.CreateCustom` defines a category the host's editor distinguishes. It rejects the
  identifier of a well-known kind, such as `Generic`, and equality compares the normalized identifier
  ordinally. A renderer that does not recognize a custom identifier uses `Generic` presentation while
  preserving the original `Identifier` value, so custom categories need no registry.
- `DocumentSymbolKind` mirrors the protocol's `SymbolKind` one-to-one and is open the same way. `Section` names a
  part of a document that no code construct declares, such as a header of a script, and `Generic` is the
  presentation fallback. A protocol kind that the package does not define reads as `Generic` in a document symbol, a
  workspace symbol and a hierarchy item, and the entry stays in the list.
- An open kind, such as `CompletionItemKind` or `DocumentSymbolKind`, serializes as its identifier, a
  string, and reads back through `FromIdentifier`, so a custom kind round-trips through the JSON of the agent bridge.
- `CompletionContext` is an open vocabulary (`Invoked` by default); a host defines custom triggers the same
  way, and the `Invoked` and `TriggerCharacter` identifiers are reserved. `CompletionContext.ForCharacter`
  names the character a user typed, and any character qualifies, a whitespace character included.
- `MarkupContent` rejects an undefined `MarkupKind` at construction. `Diagnostic` does not
  validate `Severity`, so an undefined value reaches the renderer, which chooses its presentation.
- `SignatureHelpTriggerKind` is closed because signature triggering is a protocol context (invoked, trigger
  character, content change), unlike completion triggering.
- Semantic-token type and modifier names are plain string constants because the token vocabulary is open-ended
  and hosts map unknown names onto a default presentation.
- `IdentifierVocabulary.Normalize` trims and rejects blank, and the rule is identical for every open-vocabulary
  type.
- **Extension points are shaped deliberately**: a typed discriminator (`DefinitionDiscriminator`) names a
  known navigation target; opaque host data (`CodeAction.Data`, `DocumentSymbol.Data`) carries
  data the library never inspects and hands back unchanged. A new seam prefers the typed form when the set of
  values is known.
- Controller option records and presentation-state records live in `LanguageFeatures.Controllers` because they
  name no toolkit type. Window geometry as plain numbers (`CompletionWindowOptions`) lives there too, whereas
  window mechanics and brush-typed themes stay with the editor bindings, in their presentation options.
- A presentation state (`CompletionPresentationState`, `SignatureHelpPresentationState`) is an immutable
  record struct that its controller publishes through `CurrentPresentation`. The controller replaces the whole
  value on each change, so a host reads one consistent value and never changes it.

## Completion model

- The completion types sit in two packages. `LanguageFeatures.Completion` holds the item, request and provider
  contracts, and `LanguageFeatures.Controllers.Completion` holds the controller, the session kernel with its filters,
  the options and the presentation state.
- In `LanguageFeatures.Controllers.Completion`, `Commit` holds the commit policy and planner, and `Snippets` holds the
  snippet expander, its model, the snippet session and the placeholder mapper.
- Completion items carry the protocol ordering data (`SortText`, `IsPreselected`, `Priority`), and a
  snippet-format item keeps its insertion or edit text verbatim with raw tabstop syntax, which
  `SnippetExpander.Default.Expand` turns into the visible text plus a flat placeholder model. A host with another
  placeholder syntax implements `ISnippetExpander` and passes it to `CompletionInsertionResolver.Resolve`.
- The library never rewrites snippet text on the wire. The editor bindings' default adapter inserts the
  expansion and starts a `SnippetSession`, which owns tabstop navigation and mirroring, while the commit's one
  document update groups the undo ([snippet commits](EditorLanguageFeaturesGuide.md#snippet-commits)).
- A host with its own completion data reads the insertion of an item from `CompletionInsertionResolver.Resolve`, whose
  `Placeholders` hold one `SnippetPlaceholder` per tabstop occurrence, and indents it to the line with
  `CompletionInsertionPlanner.Plan` ([snippet commits](EditorLanguageFeaturesGuide.md#snippet-commits)).
- `SnippetSession.Create` turns an expansion into a session that follows the tabstops through the edits of a document,
  mirrors the repeats of a tabstop, and visits the tabstops by index. It returns `null` when the expansion has no
  tabstop besides the final one. `SnippetPlaceholderMapper.Map` carries the placeholders through a rewrite of the text.
- **The kernel keeps no per-call state and no completion cache**: every decision invokes the provider
  again, so a host that re-runs the kernel while typing re-queries the provider each time, whether or not
  the underlying protocol marked the list incomplete.
- Incompleteness, caching, and retriggering are host policy. `GetDirectiveAsync` passes its cancellation token to the
  provider and throws `OperationCanceledException` for a canceled token even when the provider ignores it, and a host
  that supersedes in-flight work cancels the token and discards stale results with a `LatestRequestGate` of
  `Nickelony.Toolkit.AsyncCoordination` or the item stamps.
- The request wraps the snapshot and copies its text only when a provider reads `DocumentText`, so a provider that
  reads ranges from `CompletionRequest.Snapshot` pays for no document-sized copy. The caret is validated before any
  text is read, and an invalid word or replacement range is rejected before the request is built.
- `CompletionSessionKernel.GetDirectiveForWordSpanAsync` takes a `CompletionWordSpan` in place of the
  configured locator, and its range must contain the caret, as the LSP requires of a replacement range; a span
  elsewhere, such as an unset `default` one away from the document start, throws.
- `CompletionSessionKernel.TryRetarget` takes the current `CompletionWordSpan` the same way, validated like that
  span, in place of the locator. `CompletionContext.FromIdentifier` parses the identifier of a trigger and refuses the
  reserved name of the trigger-character trigger, which `ForCharacter` alone creates.
- `CompletionTriggerPolicy.AcceptsTriggerCharacter` rejects the announced trigger characters that should not open
  completion, such as the space or the parenthesis that LuaLS announces; it accepts every character by default.
  `CompletionItem.SortTextComparer` orders items by sort text, falling back to the label.

### Snippet grammar

- The expander understands numbered tabstops (`$1`, `${1}`), default-text placeholders (`${1:default}`), choice
  placeholders (`${1|a,b|}`, with the first choice embedded as the default), nesting, and the escapes `\$`,
  `\}`, `\\`, plus `\,` and `\|` inside a choice.
- A construct outside that subset is emitted literally with the `$` kept, and scanning continues inside the
  construct. Such constructs are a named placeholder, a variable (unless the resolver overload expands it), a digit
  body with unsupported syntax, a choice with a zero index, an empty choice element, a missing `|}` terminator, and
  a `|` not followed by `}`.
- A `${` without a matching close brace follows the same literal rule, and a default-text body at the
  maximum nesting depth is kept literal while its text is still scanned.
- `SnippetExpander.WithVariables(variables)` creates an expander that also resolves `$NAME`, `${NAME}`,
  `${NAME:default}` and `${NAME/regex/format/options}` through a host function that returns the value of a name, or
  `null` for a name it does not know. A value that is `null` or empty takes the default, which may hold placeholders.
  An unknown name without a default keeps its literal text. A transform reads the match groups as `$1`,
  `${1:/upcase}`, `${1:+text}`, `${1:-text}` and `${1:?text:other}`; the options are `g`, `i`, `m` and `s`. A
  transform ends at the `}` after its third unescaped slash, so a brace in the regular expression, as in `\d{2}`,
  belongs to the expression. A transform that does not apply keeps its source text as written and creates no tabstop
  from its format: one on a tabstop (`${1/a/b/}`), one on an unknown name, one whose regular expression does not
  compile, and one that runs past its time bound. The expander is an `ISnippetExpander`, so a host passes it where the
  commit path resolves a snippet, such as the `ExpandSnippet` hook of `CompletionItemAdapterHooks`;
  `SnippetExpander.Default` resolves no variable.
- The expansion is a data model only: it holds no navigation, rendering, or undo behavior.

## Completion resolve lifecycle and merge rules

A language-server-backed provider attaches `CompletionItem.ResolveCallback`; a host resolves lazily with
`ResolveAsync` and merges the richer response with `WithResolvedContent`. The lifecycle runs on the item and
in the host: `CompletionController` neither resolves nor merges an item. The table below is the normative
per-field rule set.

The resolved item's value wins for the display and metadata fields (`Detail`, `LabelDetails`, `Documentation` with its
kind, and `Kind`) whenever it supplies one, and so do the format and the mode of the commit text
(`InsertTextFormat` and `InsertTextMode`), because a server that names one in its answer means it for that text. The
commit and edit fields keep the current item's value and fall back to the resolved item only when the current item left
them unset; a never-assigned value counts as unset. `Tags` is the union of both:

| Field | Merge rule |
| --- | --- |
| `Detail` | resolved when non-blank |
| `LabelDetails` | resolved when the resolved item has one |
| `Documentation` (text and kind) | resolved when the resolved documentation is non-blank |
| `Kind` | resolved when the resolved item explicitly set one |
| `TextEdit`, `SortText` | adopted only when the current item lacks them |
| `InsertTextFormat`, `InsertTextMode` | resolved when the resolved item explicitly set one |
| `Tags` | union of both |
| `CommitCharacters`, `AdditionalTextEdits`, `Command` | adopted only when the current item has none |
| `InsertText` | adopted when the current item has no non-null value and no edit payload (a null assignment is the absent state; assign the label itself to pin the fallback) |
| `FilterText` | adopted when the current item never set it |
| `Label`, `Priority`, `IsPreselected`, `ResolveBeforeCommit`, request stamps | always from the current item |

Both `InsertText` and `FilterText` read as the label when unset. A blank `FilterText` counts as unset, and a
whitespace-only `InsertText` counts as set.

### Host-side lifecycle

A host runs the completion calls in this order:

1. `CompletionSessionKernel.GetDirectiveAsync` filters the provider's items by the word at the caret. It never
   resolves an item. A host whose answer arrives after the user typed on passes it through
   `CompletionSessionKernel.TryRetarget`, which moves it onto the grown word or reports that the caret left the
   word, so the host discards the answer ([late answers](EditorLanguageFeaturesGuide.md#answers-that-arrive-after-typing)).
2. `CompletionItem.ResolveAsync` runs the item's resolve callback when the host needs richer content. It
   returns the item unchanged when no callback is attached. The callback of the language-server provider also
   returns it unchanged, without a request, once the server restarted since it listed the item.
3. `CompletionItem.WithResolvedContent` merges the resolved item into the current one, by the table above.
   Skip this step when the callback already returned a merged item, as the language-server providers do. Such a
   provider sets `ResolveBeforeCommit` on its items, and a commit then uses the returned item as it is: a server
   that sends the additional edits or the command of an item with the resolved item only needs the resolve to precede
   the commit, and a profile may replace the edit of the listed item with the edit that the command stands for.
4. The commit path uses `TextEdit?.NewText` when it is non-null, and `InsertText` otherwise (the label when
   `InsertText` is unset). It uses the edit's range while that range still fits the current document, and
   `CompletionCommitPlanner` extends a range that ends before the caret up to the caret, never past the live
   completion segment's end.

The kernel narrows the items with `CompletionFilter.FilterByWord`, which keeps an item whose `FilterText` contains the
word, unless the host passes another filter. `CompletionFilter.FilterByFuzzyWord` keeps an item that holds the word as a
subsequence, as a server that ranks by fuzzy match, such as LuaLS, expects, and it ranks the items by fuzzy score, then
by sort text. Pair it with `FiltersList = false` in the presentation options of an editor binding, because the engine's
own list match would hide the items that hold the word only as a subsequence. With that option the list keeps the
kernel's order and selects its first item when the engine's match rejects every item, and `TryRetarget` filters the
items again by the word typed since the request.

Steps 2 and 3 run on an item whose provider attached a resolve callback. The callback below answers with the
detail that the list left out, and the merge adopts it:

```csharp
using Nickelony.CodeKit.LanguageFeatures.Completion;

async Task<CompletionItem> ResolveDetailAsync(CancellationToken cancellationToken)
{
    var item = new CompletionItem("Parse")
    {
        ResolveCallback = _ => Task.FromResult(new CompletionItem("Parse") { Detail = "int Parse(string text)" }),
    };

    CompletionItem resolved = await item.ResolveAsync(cancellationToken);

    // The merge keeps the label and the insertion data of item and adopts the detail of resolved.
    return item.WithResolvedContent(resolved);
}
```

The merged item carries no resolve callback, so a second `ResolveAsync` returns it unchanged.

- A host that supersedes in-flight pipeline runs admits them on a `LatestRequestGate` of `Nickelony.Toolkit.AsyncCoordination`.
- Item stamps (`RequestDocumentVersion`, a `long`, and `RequestGeneration`) are a carrier that the host owns: the
  library never stamps or reads them.
- A host sets the stamps so an item that outlives the pipeline, such as an entry of an open completion session
  resolved asynchronously, stays attributable to the document state it was produced for.
- `WithRequestContext` sets the stamps again on a copy, `WithoutTextEdit` drops a resolved edit payload, and
  `WithAdditionalTextEdits` replaces the secondary edits, an empty list dropping them.
- A host that rebases an open item onto a newer document version applies both, so the commit uses the plain
  insertion text instead of an edit range captured against older text.
- `AdditionalTextEdits` stay on a rebased item with their ranges of the older text, so the host drops them with
  `WithAdditionalTextEdits` or drops such an item instead of committing it.

## Payload conventions

- **Value-like payloads are records** (for example `CompletionRequest`) and record structs (for example
  `CompletionTextEdit`). Payload constructors store supplied values as-is apart from rules such as:
  - required-argument null guards;
  - the documented checks and normalizations: `CompletionRequest`, `HoverRequest`, `SignatureHelpRequest`,
    `ReferenceRequest`, and `RenameRequest` reject an offset outside the document text, `CodeActionRequest`
    rejects a range that extends past the document text, `Diagnostic` rejects a blank message,
    `SignatureHelpContext` rejects an undefined trigger kind, and `SemanticToken` trims and deduplicates
    modifiers;
  - the blank-identifier rejection on the custom completion-trigger and item-kind factories;
  - the symbol-name trimming on `DefinitionRequest`;
  - the word normalization on `CompletionWordSpan`.
- Request records keep record equality, which compares the document text, so two requests over different text
  stay unequal. They are call data rather than high-volume dictionary keys, and a host that keys a dictionary
  by request projects the members it needs.
- **Payloads such as `SemanticToken`, `DocumentSymbol`, and `SignatureInformation` are classes**
  whose construction validates or normalizes their arguments and captures their collections.
- `CompletionItem` is also a class and normalizes in its accessors; create it with
  `new CompletionItem("label")` and set optional fields with an object initializer. Required reference
  arguments throw `ArgumentNullException`.
- Value-like payloads compare structurally; a host that needs another comparison projects the relevant
  components. A record whose member is a collection compares that member by reference unless the type
  documents otherwise: `SnippetExpansion.Placeholders` compares by reference, while `TextDocumentEdit` and
  `WorkspaceEdit` compare their edits element-wise.
- The signature payloads (`SignatureInformation`, `SignatureHelpInformation`) use reference equality rather
  than structural equality, because a structural comparison would compare the owned parameters or signatures
  list by reference and give a partial result; a caller compares the members it needs.
- Payload collections are owned read-only snapshots. The shared helpers (`CompletionFilter`,
  `DocumentSymbolOutlineBuilder`) return caller-owned lists, except that a non-empty word that matches nothing
  yields a shared empty array from the filter, which callers must not mutate.
- Blank or whitespace text values are generally tolerated and passed through unless a type documents otherwise
  (for example `CompletionItem` trims `Detail`, and `MarkupContent` trims plain text and keeps
  Markdown unchanged). Required display strings reject blank input; optional strings normalize blank to absent.
- Documentation carries its markup kind in one value: `CompletionItem`, `HoverInformation`, `SignatureInformation`
  and `ParameterInformation` hold a `MarkupContent`, and a string converts implicitly to plain-text content. A
  server's Markdown signature documentation keeps its kind and its code fences, so a host that shows signature help
  as plain text strips the fences itself.

## Feature notes

### Code actions

- `CodeActionSelection` is host request-policy input, not a provider contract: a host builds one from the
  editor's document, caret, and selection for a request that settled after the debounce delay, and passes it
  to its request builder.
- The selection carries an `ITextSnapshot`, so building it copies no text. A request builder that vetoes the
  request never pays for a copy, and one that builds a `CodeActionRequest` reads the text once with `GetText`.
- An action carries an edit, a `CodeActionCommand`, opaque `Data`, or any of them.
- An action with `Children` is a submenu that holds the actions of a nested menu, to any depth, and only an action
  without children runs. `Children` takes part in equality, and a provider offers such an action only to a host that
  asks, because a menu without submenus cannot present it.
- A provider that offers actions cheaply and computes their edits on demand also implements `ICodeActionResolver`,
  and one whose actions carry commands implements `ICodeActionCommandRunner`; the language-server provider
  implements both explicitly, as it does the trigger-character contracts.
- The controller of the editor tier calls the resolver and the command runner only for the action the user chose,
  as the [editor language-features guide](EditorLanguageFeaturesGuide.md#code-actions) says.
- A resolver returns the action unchanged when the document text differs from the text it was offered for, whether
  the document changed before the call or while the provider computed the edit.
- The language-server provider also returns the action unchanged when the server restarted since it offered the
  action, because the opaque data of an action means something to one server on one connection.
- The language-server provider sends a command once, without a request timeout and without a retry across a
  connection boundary, because a second send could repeat the command's change.
- `CodeActionRequest.Diagnostics` names the diagnostics the host reports for the range, `Only` filters the
  action kinds, and `TriggerKind` says whether the user asked or the caret movement did. A provider that is given
  none of them uses what it knows: the language-server provider sends the diagnostics it cached for the request's
  exact text, and no trigger kind.

### Diagnostics

- `Diagnostic.ContainsOffset` treats an empty range as containing exactly its offset, so a zero-length
  diagnostic stays reachable through exact-offset selection. A host that looks for the diagnostics near a
  range calls `TextRange.Intersects` on `Diagnostic.Range`, where touching ranges intersect.
- `Diagnostic.Tags` marks text that an editor draws differently: `Unnecessary` for unused text, which an editor
  fades, and `Deprecated` for obsolete text, which an editor strikes through. A diagnostic can carry both, whatever its
  severity, and `DiagnosticSegmentConversion.Project` carries the tags to the renderer.
- `Diagnostic.RelatedInformation` lists the places that explain a diagnostic, such as the first declaration of a
  duplicate name. Each `DiagnosticRelatedInformation` holds a document and a line and character range instead of
  offsets, because the place can lie in a document that the provider has not opened. The list is empty when the
  producer gave none.
- `Diagnostic.CodeLink` is the absolute link to the documentation of `Code`, or `null`; assigning a relative `Uri`
  throws.
- `Diagnostic` and `WorkspaceDiagnostic` compare every member by value, and the related information element by
  element in order, so a host diffs two sets with the default comparer. `Diagnostic.WithRange` copies a diagnostic that
  an edit moved and keeps every other member.
- `DiagnosticSegmentConversion.Project` throws for a `null` list or a `null` entry, so a host finds a bad
  list where it projects it.
- `DiagnosticRangeConversion.FromLineAndCharacter` turns the zero-based line, the zero-based character and the
  optional length of a host analysis into a `TextRange` against a `TextLineMap`, which the caller builds once per
  text. A `null` length covers the rest of the line, so character 0 with a `null` length is the whole line.
- The conversion clamps a coordinate instead of throwing, so one bad coordinate cannot fail the diagnostics of a
  whole project:
  - a negative value counts as zero;
  - a line past the end gives an empty range at the end of the text;
  - a character past the end of its line gives an empty range at the end of the line.
- A line past the end differs from `TextLineMap.GetOffset`, which clamps to the last line, because an empty range
  at the end keeps a compiler's end-of-file diagnostic visible.

### Editing

- `WorkspaceEdit.Changes` lists the steps of an edit in the order they apply: a `TextDocumentEdit` for the text of one
  document, or a `CreateFile`, `RenameFile` or `DeleteFile` for a file operation. `DocumentEdits` lists the text steps
  alone, so a host that applies only text reads it and misses the file operations.
  A provider returns a file operation only to a host that opted in. For any other host it fails such a result closed
  instead of applying a partial edit: the language-server provider returns `null` for the whole response, so a rename
  request yields no edit.
- A `TextEdit`, `CreateFile`, `RenameFile` or `DeleteFile` carries the `ChangeAnnotation` that a server attached to it in
  `Annotation`, or `null`. An annotation has a label, an optional description and `NeedsConfirmation`.
  `WorkspaceEdit.AnnotationGroups` collects the annotated changes by label, in the order each label first appears, with the
  documents each group touches, and `WorkspaceEdit.NeedsConfirmation` says whether any annotation asks the person first.
  The model applies nothing: the [applier](DocumentViewsGuide.md#edits-that-need-confirmation) asks.

### Hover

- `HoverInformation.DefinitionDiscriminator` is the single typed extension channel: a provider that recognizes
  a navigation target supplies a language-specific discriminator, a host passes it to `DefinitionRequest`
  unchanged, and a host that does not recognize it ignores it.
- `HoverDecision` is hover evaluation input, not a provider contract or request snapshot; the
  host selects which diagnostic to surface when its provider offers more than one, because the presentation
  renders exactly one message.

### Document symbols

- `DocumentSymbolRequest.FilterText` has no protocol counterpart. `DocumentSymbolFilter.FilterByName` is the
  shared rule: a blank filter keeps every symbol, a symbol matches when its name contains the filter without
  regard to case, and a symbol whose descendant matches stays visible. A provider applies it to the response
  or documents its own rule.
- Unlike the protocol's document symbol, both ranges are optional and deprecation annotations are not
  modeled. Providers should keep `SelectionRange` contained in `Range` when both are known, but the library
  stores ranges as supplied and does not validate containment, because a provider may supply partial range
  data.
- `DocumentSymbolOutlineBuilder` serves editor hosts that show a document outline. The overloads produce
  one grouping level; a caller that needs deeper nesting builds the `DocumentSymbol` tree itself, because a
  symbol takes its children as an init-only list. `DocumentSymbolOutlineHooks` holds the selectors of one item
  type; the name and kind selectors are required.
- A host that draws a symbol by its kind keeps a default branch, because the kind is open: the quick pick gives
  `Generic` and every custom kind the icon key `symbol-misc` and, in the grouped mode, a separator of their own.

### Folding

- `IFoldingRangeProvider` answers the regions of a document that an editor can fold. A host without a language
  server implements it over its own parser. An empty list says that the document has nothing to fold, and `null`
  says that the provider has no answer, so a host keeps the folds it shows.
- A `FoldingRange` names a start line and an end line. Folding it hides the lines after the start line through the
  end line, so the start line stays visible and shows the collapsed text after its own text.
- `FoldingRangeKind` is an open vocabulary like `CompletionItemKind`. `None` stands for a range with no kind, and
  `Comment`, `Imports` and `Region` are the kinds the protocol names. A kind beyond them, such as one a server
  names, comes from `FromIdentifier` or `CreateCustom` and keeps its identifier, and the language-server provider
  keeps the kind string of each range that way.
- A range carries no characters, because the editors fold whole lines. The language-server provider advertises
  `lineFoldingOnly` and ignores the character members of a range that a server sends anyway.
- The ranges come in any order and may nest. The [folding controller](EditorLanguageFeaturesGuide.md#folding) drops
  the ranges that it cannot show and clamps a range that ends past the last line.
- `ILanguageServerFeatureProvider` includes the contract, and the capability snapshot has no flag for it, because a
  host with a folding provider shows the folds unconditionally.

### Document highlights

- `IDocumentHighlightProvider` answers the occurrences of the symbol at a caret offset. An empty list says that the caret
  rests on no symbol or that the provider has none.
- A `DocumentHighlight` pairs a `TextRange` of the text of the request with a `DocumentHighlightKind`: `Text`, `Read`
  or `Write`. The language-server provider reads a kind the protocol does not number as `Text`, and leaves out an
  occurrence without a usable range.
- The [highlight controller](EditorLanguageFeaturesGuide.md#document-highlights) asks once the caret rests, and the
  capability snapshot has `SupportsDocumentHighlight`, so a host can hide the marks of a server that has none.

### Selection ranges

- `ISelectionRangeProvider` answers the ranges that enclose a document offset as a list of `TextRange` values, from the
  innermost outward, and an empty list says that the provider has no range for the offset.
- Each range of an answer holds the one before it. The language-server provider leaves out a step that repeats the one before it
  or does not hold it, and it ends the chain at a step without a usable range.
- The [selection range controller](EditorLanguageFeaturesGuide.md#selection-ranges) steps along the chain, and the capability
  snapshot has `SupportsSelectionRange`, so a host can hide the commands of a server that has none.

### Document links

- `IDocumentLinkProvider` answers the ranges of a document that link to a file or a URL as `DocumentLink` values. An empty
  list says that the document has no link, and `null` says that the provider has no answer, so a host keeps the links it
  shows.
- A `DocumentLink` names a `TextRange` of the request text and the `DocumentUri` it points to. The `Scheme` of the target
  tells the host how to open it, and what opening means stays the host's.
- A provider that computes targets on demand lists a link without a target and implements `IDocumentLinkResolver`. The host
  resolves the one link the user chose, and the language-server provider sends `documentLink/resolve` only for a link it
  listed on the connection that is active.
- The language-server provider leaves out a link without a usable range and a link whose target names no document. It keeps
  a link without a target for the resolve request.
- The [link controller](EditorLanguageFeaturesGuide.md#document-links) underlines the links and opens one on a modifier
  click, and the capability snapshot has `SupportsDocumentLinks`, so a host can hide the command of a server that has none.

### Inlay hints

- `IInlayHintProvider` lists the labels that a range of the document shows between its characters, such as the name of a
  parameter or an inferred type, as `InlayHint` values. An empty list says that the range has no hint, and `null` says
  that the provider has no answer, so a host keeps the hints it shows.
- An `InlayHint` names the offset it is drawn before, the label text, a `Kind`, whether it takes a space on either side, and
  an optional tooltip. A server's label parts join into one label, and a tooltip on the parts stands in for a hint without
  one. A hint is drawn and not written: it never enters the text.
- A provider that computes tooltips on demand lists a hint without one and implements `IInlayHintResolver`. The host
  resolves the one hint the user pointed at, and the language-server provider sends `inlayHint/resolve` only for a hint it
  listed on the connection that is active.
- The provider is a sibling of `ILanguageServerFeatureProvider` that `LanguageServerFeatureProvider` also implements, so a
  host reads it with `provider as IInlayHintProvider`, and a decorator or a fake that has no hints stays valid.
- A server asks for new hints with `workspace/inlayHint/refresh`. The language-server provider forwards the request, and a
  server's registration of the feature, through `IFeatureRefreshSource`, which the hint controller listens to.
- The [hint controller](EditorLanguageFeaturesGuide.md#inlay-hints) asks for the lines the editor shows, and the capability
  snapshot has `SupportsInlayHints`, so a host can hide the toggle of a server that has none.

### Inline completions

- `IInlineCompletionProvider` suggests the text that would follow the caret, as `InlineCompletionItem` values. An item names
  the text, the range it replaces and whether the text is a snippet. An empty list says that the provider has no suggestion,
  and `null` says that it has no answer, so a host keeps the suggestion it shows.
- The text of the range before the caret must be a prefix of the insert text, because an editor shows only what follows the
  caret. The request carries the document text, the caret offset and whether the user asked (`Invoked`) or the editor asked
  after a typing pause (`Automatic`).
- The provider is a sibling of `ILanguageServerFeatureProvider` that `LanguageServerFeatureProvider` also implements, so a
  host reads it with `provider as IInlineCompletionProvider`. The language-server provider sends
  `textDocument/inlineCompletion` only to a server that advertises `inlineCompletionProvider`, and the capability snapshot
  has `SupportsInlineCompletion`.
- The [inline completion controller](EditorLanguageFeaturesGuide.md#inline-completions) asks after typing pauses, drops an
  answer for text that has moved on, and accepts a suggestion, a word of it or a step to another suggestion.

### Code lenses

- `ICodeLensProvider` lists the lines of text that a document shows above its declarations, such as a reference count or
  a link that runs something, as `CodeLens` values. An empty list says that the document has no lens, and `null` says that
  the provider has no answer, so a host keeps the lenses it shows.
- A `CodeLens` names a `TextRange` of the request text, which may be empty, because a lens belongs to the line that holds
  the start of its range. Its `Title` is the text it shows, and its `Command` is what a click runs.
- A provider that computes the text on demand lists a lens without a `Title` and implements `ICodeLensResolver`. The
  controller resolves each lens it lists, a few at a time, and the language-server provider sends `codeLens/resolve` only
  for a lens it listed on the connection that is active.
- The language-server provider keeps the command of a lens whether the server executes it or leaves it to the client, as
  Roslyn leaves `roslyn.client.peekReferences`. `ICodeActionCommandRunner` runs the commands that the server executes and
  answers `false` for another, so the host's run hook interprets a client command.
- The provider is a sibling of `ILanguageServerFeatureProvider` that `LanguageServerFeatureProvider` also implements, so a
  host reads it with `provider as ICodeLensProvider`. A server's `workspace/codeLens/refresh` reaches the controller
  through `IFeatureRefreshSource`.
- The [lens controller](EditorLanguageFeaturesGuide.md#code-lenses) draws the lenses above their lines, and the
  capability snapshot has `SupportsCodeLenses`, so a host can hide what depends on a lens.

### Document colors

- `IDocumentColorProvider` lists the pieces of text that stand for a color, such as a quoted hexadecimal literal, as
  `DocumentColor` values. An empty list says that the document has no color, and `null` says that the provider has no
  answer, so a host keeps the colors it shows.
- A `DocumentColor` names a `TextRange` of the request text and an `RgbaColor` whose channels lie between 0 and 1, as the
  protocol writes them. `RedByte` and its siblings give the byte channels of an engine.
- `IColorPresentationProvider` lists the ways to write a color in place of the text that stands for it. Each
  `ColorPresentation` has a label and a `TextIncrementalEdit` against the request text, and may carry more edits, such as an
  import. A host asks for the presentations of the listed color, or of the color a picker chose, never for every listed
  color.
- The language-server provider asks only a server that advertises `colorProvider`. It leaves out an entry without a range or
  a channel, clamps a channel beyond 0 and 1, and replaces the range of the color with the label for a presentation that
  sends no edit. A presentation with an edit it cannot place is left out whole.
- `LanguageServerFeatureProvider` implements the providers beside `ILanguageServerFeatureProvider`, so a host reads one
  with `provider as IDocumentColorProvider`. The capability snapshot has `SupportsDocumentColors`.
- The [color controller](EditorLanguageFeaturesGuide.md#document-colors) draws a swatch in front of each color and writes the
  presentation the user chose.

### Linked editing

- `ILinkedEditingRangeProvider` lists the ranges of the document that change together with the one at the caret, such as
  the two names of a pair of tags or the occurrences of a local name, as a `LinkedEditingRanges` value. `null` says that
  the caret rests in no range that links, or that the provider has no answer.
- `LinkedEditingRanges` holds `TextRange` values of the request text and an optional `WordPattern`, a regular expression
  that the whole content of an edited range has to match to stay linked. A host that gets no pattern uses its own default.
- The language-server provider asks only a server that advertises `linkedEditingRangeProvider`, and answers `null` for an
  answer with fewer than two ranges or with a range it cannot place, because a set with one such range would edit the wrong
  text.
- `LanguageServerFeatureProvider` implements the provider beside `ILanguageServerFeatureProvider`, so a host reads it with
  `provider as ILinkedEditingRangeProvider`. The capability snapshot has `SupportsLinkedEditing`.
- The [linked editing controller](EditorLanguageFeaturesGuide.md#linked-editing) writes an edit of one range into the others
  as it is typed.

### Inline values

- `IInlineValueProvider` lists the values that a stopped debugger holds for the source of a range, as `InlineValue`
  entries, and a host draws them at the end of the lines. An empty list says that the range has none, and `null` says that
  the provider has no answer, so a host keeps the values it shows.
- An `InlineValueRequest` carries the range to list, normally the lines on show, and an `InlineValueContext`: the frame
  number of the debugger and the `TextRange` where it stopped. A provider lists no value past the stopped location.
- An `InlineValue` names the `TextRange` of the source it describes and how it gets its text. `Text` is the text to show,
  `VariableLookup` names a variable that the host's debugger reads, and `EvaluatableExpression` holds an expression that the
  debugger evaluates. A lookup states whether it distinguishes letter case.
- The language-server provider asks only a server that advertises `inlineValueProvider`. It leaves out an entry without a
  range or with an empty text, and a lookup or an expression that names nothing looks up or evaluates the text of its range.
- `LanguageServerFeatureProvider` implements the provider beside `ILanguageServerFeatureProvider`, so a host reads it with
  `provider as IInlineValueProvider`, and a server's `workspace/inlineValue/refresh` reaches the controller through
  `IFeatureRefreshSource`. The capability snapshot has `SupportsInlineValues`.
- The [inline value controller](EditorLanguageFeaturesGuide.md#inline-values) asks while a debugger is stopped, asks the
  host's debugger for the lookups and the expressions, and draws the values.

### Call and type hierarchy

- `ICallHierarchyProvider` and `ITypeHierarchyProvider` answer a tree that expands one level per request. `Prepare...Async`
  returns the `HierarchyItem` values at a symbol offset, and an empty list says that the offset is on no function or type.
  `GetIncomingCallsAsync` and `GetOutgoingCallsAsync`, or `GetSupertypesAsync` and `GetSubtypesAsync`, list the level
  below one item.
- A `HierarchyItem` carries its own `DocumentUri` and its ranges as `TextPositionRange` values, because an item lies in a
  document the host may not have open. `HierarchyCall.CallRanges` always address the text of the caller.
- An expansion answers `null` when the provider has no answer, such as a server that did not respond, and an empty list
  when nothing lies below the item. A host that asks again after `null` loses nothing.
- The language-server provider sends the expansion requests with the item as the server listed it. An item that another
  provider listed, or that an earlier connection listed, gets `null` and sends no request, because the `data` of an item
  means something only to the connection that listed it.
- `LanguageServerFeatureProvider` implements the providers beside `ILanguageServerFeatureProvider`, so a host reads one with
  `provider as ICallHierarchyProvider`. The capability snapshot has `SupportsCallHierarchy` and `SupportsTypeHierarchy`.
- The [hierarchy tree](EditorLanguageFeaturesGuide.md#call-and-type-hierarchy) loads the levels for a view.

### Workspace symbols

- `IWorkspaceSymbolProvider` answers a query with the symbols of a whole workspace. The provider owns the matching
  rule, so a host ranks symbols that the provider already chose and hides none of them.
- `WorkspaceSymbolMerger` is an `IWorkspaceSymbolProvider` over a list of providers, for a host that searches the
  workspaces of several languages. It asks them in parallel with one token and lists the symbols of the first provider
  first.
- The merger lists a symbol that two providers give alike (the same document, kind, container, name and start) once,
  and a provider that throws costs only its own symbols.
- `WorkspaceSymbolMerger.MergeAsync` answers with the provider of each symbol, so the host resolves a symbol with the
  provider that listed it, and with the failures, which `GetWorkspaceSymbolsAsync` hands to the `reportFault`
  callback instead.
- A `WorkspaceSymbol` is flat. It names the symbol that contains it in `ContainerName` and carries no children, and
  it classifies itself with `DocumentSymbolKind`, the one symbol vocabulary of the library.
- `WorkspaceSymbol.IsDeprecated` is set for a symbol that the server tags as deprecated, and a host draws it struck
  through, as the quick pick does.
- `WorkspaceSymbolLocation.Range` is `null` while the provider has not computed it, as when a language server lists
  symbols without ranges. A host that opens such a symbol asks `IWorkspaceSymbolResolver` for the range first.
- The resolver returns a symbol unchanged when it already has a range, when another provider listed it, and when an
  earlier connection of the server listed it, because the opaque data of a symbol means something to one server on
  one connection.
- A language server lists the symbols of every file of its workspace, so `WorkspaceSymbolLocation.DocumentUri` names
  documents that no editor has open.
- The language-server provider starts its stopped server for a search and answers once the server has initialized,
  bounded by the request timeout, and an empty list ends the wait while the start goes on.
- `IWorkspaceSymbolStreamingProvider` is a sibling of `IWorkspaceSymbolProvider` for a source that streams its symbols.
  `StreamWorkspaceSymbolsAsync` reports each batch to an `IProgress<IReadOnlyList<WorkspaceSymbol>>` as it arrives and
  returns the whole list, and a batch holds no symbol that an earlier batch held. The language-server provider
  implements it with a partial-result token, so a server that streams, such as Roslyn, lists a large workspace before it
  finishes, and a server that ignores the token reports nothing and answers the whole list. `MergeStreamingAsync` of
  `WorkspaceSymbolMerger` reports the entries that arrived so far, without duplicates, and the quick pick lists them.
- `IWorkspaceSymbolReadiness` is a sibling of `IWorkspaceSymbolProvider` for a source that loads before it can answer. The
  language-server provider implements it from the `$/progress` work that the server has begun and not ended, and a lost
  connection ends that work. A host that finds no symbol waits on `WaitUntilLoadedAsync` and asks again, as the quick pick
  does, and a provider without the interface keeps the single ask.
- LuaLS and Roslyn answer with ranges, and the entries that carry a bare `{ uri }` location and a resolve round trip
  are specified but not sent by either, so the tests of those paths use synthetic answers.

### Signature help

- `SignatureHelpInformation.ActiveParameterIndex` applies the LSP precedence. The active signature's own
  selection wins when specified, and an explicit `None` means no active parameter. Otherwise the payload-level
  selection applies: `NotSpecified` and an out-of-range index select the first parameter, and `None` reports
  none. A signature without parameters always reports `null`.
- `WithActiveSignature` re-resolves the active parameter for the newly selected signature using the same
  rule.

### Navigation

- `DefinitionLocation.DocumentUri` names the document of the definition; `null` means the requested document,
  and a value names another document whose opening is the host's.
- `SelectionRange` identifies the definition's name, is expected to be contained in `TargetRange`, and the
  host navigates to its start, or to `TargetRange.Start` when it is `null`.
- The `GoTo...Async` calls of `CodeEditorDefinitionExtensions` resolve through asynchronous callbacks, and an offset
  outside the text of the editor resolves to no navigation: `false`, or an empty list for `GoToImplementationAsync`.
- `GoToDefinitionByHoverAsync` composes a hover provider and a definition provider to resolve the symbol under the
  pointer.
- `DefinitionRequest` names the symbol and carries its `SymbolOffset` when the caller has one, so a language server
  resolves by position and a name-catalog provider resolves by name.
- `ITypeDefinitionProvider`, `IDeclarationProvider` and `IImplementationProvider` take a `DefinitionRequest` and answer
  `DefinitionLocation` values, a single one for the first two and a list for the implementations. A provider that
  answers by name only does not implement them.
- `GoToImplementationAsync` resolves a list of locations the way `GoToDefinitionAsync` resolves one, and leaves out a
  location in the requested document that the text of the editor cannot hold.

### Semantic tokens

The slice ships payloads, well-known name constants, and the `ISemanticTokensSource` contract, because tokens
reach a host as a push: the source raises an event when the tokens of a document change. The language-server
provider also requests `textDocument/semanticTokens/full` after an open, once a run of changes settles and when
the server asks for a refresh. Each set carries the version of the text it was computed for, which is the number
the host gave that text, so a consumer can tell how far the text has moved since; the version is `null` when the text
has no number. `GetSemanticTokens` returns a `SemanticTokensSnapshot`, which holds the tokens and that version from one
read, and `SemanticTokensUpdatedEventArgs` carries the same pair. The
[editor language features guide](EditorLanguageFeaturesGuide.md#semantic-tokens) says which number the editor carries a
late set by. Hosts convert their own token models, and `Nickelony.Lsp.Provider` ships the shared protocol-token
conversion.

## Providers and sources

The `I{Feature}Provider` interfaces are the shared contract for in-process and custom providers: one interface
per feature, each with one method that takes a request record and a cancellation token and returns a task. A
host that owns local catalogs (an editor host, or a language package that answers from local state) implements
them directly and completes them synchronously where the work is cheap. A language-server-backed provider
projects server payloads onto the shared values.

A feature whose results reach the host without a request is a source instead: `IDiagnosticsSource` and
`ISemanticTokensSource` raise an event when the current values of a document change, and return the latest
values on demand. A producer that answers a diagnostics request for one snapshot implements
`IDiagnosticsProvider`. A source that also reports the documents the host has not opened implements the sibling
`IWorkspaceDiagnosticsSource`, which keys line-and-character diagnostics by `DocumentUri` for a problems list; a
host reads it with a type test, and the `ProblemTracker` of the [Editor guide](EditorGuide.md#problems) holds such
a list. An editor of one document subscribes through the `Subscribe` extension of
`Nickelony.CodeKit.LanguageFeatures.Controllers`, which delivers the current values first and then each change of
that document on the UI thread:

```csharp
IDisposable subscription = source.Subscribe(documentUri, identity, dispatcher, (diagnostics, version) => Underline(diagnostics));
```

The version is the number the host gave the text that the diagnostics were computed for, or `null` when the producer
numbers no text. `GetDiagnosticsSnapshot` returns a `DiagnosticsSnapshot`, which holds the diagnostics and that
version from one read, and `DiagnosticsUpdatedEventArgs` carries the same pair. The first delivery matters for a
second editor of an open document, which would otherwise show nothing until the source publishes again. A
[diagnostics controller](EditorLanguageFeaturesGuide.md#diagnostics) subscribes this way and pulls from a provider
too.

A consumer depends on the one interface of the feature it uses, so it mocks that interface alone. The aggregate
language-server provider implements every interface at once.

### A diagnostics source over a project analysis

`ProjectDiagnosticsSource` is the `IDiagnosticsSource` of a host whose analysis covers a whole project, such as a
compiler that reads every script and reports problems in any of them. The host calls `HandleProjectChanged` for
each change, and the source calls the analysis once the project has been quiet for
`ProjectDiagnosticsSourceOptions.SettleDelay`.

- **The analysis is a host hook.** `ProjectDiagnosticsSourceHooks.AnalyzeAsync` takes a cancellation token and
  returns the diagnostics of each document that has any, keyed by `DocumentUri`.
- **The call stays on the dispatcher thread.** The source calls the hook there and does not move the call off it,
  so the hook captures the text it needs synchronously, such as the text of the open editors, and then offloads the
  compile itself.
- **At most one analysis runs and one waits.** The source cancels the token of the run that a later change
  supersedes, and it starts the next analysis only after that call returned, so a hook that ignores its token never
  runs twice at once.
- **A raised set is current.** The source drops the result of a superseded run even if the run completes, so it
  raises a set only when no change was reported after the analysis started. The
  [`IDiagnosticsSource` contract](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures/Diagnostics/IDiagnosticsSource.cs)
  states this rule for every source.
- **Each changed document raises once.** The source raises `DiagnosticsUpdated` on the dispatcher thread for each
  document whose diagnostics differ from the previous analysis, and a document that had diagnostics and has none
  now gets an empty set, so an editor clears its underlines.
- **A change that a subscriber reports during the raise takes effect from the next analysis.** The rest of the raise
  still happens.
- **A failed analysis keeps the previous diagnostics.** An analysis that throws, returns `null`, returns a `null`
  list, entry or task, or cancels itself without a request is logged, and the source raises nothing for it. The set
  that stays describes the text of the last successful analysis.
- **Disposal is final.** `Dispose` runs on the dispatcher thread, cancels the pending and the running analysis, and
  the source raises nothing afterwards. `Dispose` does not wait for a hook that ignores its token, so a host that
  releases what the hook reads, such as a compiler or a file handle, awaits `DisposeAsync` instead: its task completes
  once the last call of the hook returned.

The source has no analysis until the first `HandleProjectChanged`, so a host calls it once when it opens the
project. The adapter below wraps a compiler that reads unsaved text and reports a path, a one-based line, a
zero-based character and a length for each problem, where a length of 0 means the rest of the line. It passes the
text of every open editor as the unsaved text, because a document store such as `IDocumentReader` trails
the editors by the publish delay of their views, and a result computed from it can describe text from before the
last keystroke:

```csharp
var source = new ProjectDiagnosticsSource(new ProjectDiagnosticsSourceHooks(AnalyzeAsync), dispatcher, logger: logger);

// From each editor's change event, and after a save or a reload from disk.
source.HandleProjectChanged();

Task<IReadOnlyDictionary<string, IReadOnlyList<Diagnostic>>> AnalyzeAsync(CancellationToken cancellationToken)
{
    // On the dispatcher thread: the text of every open editor, which the compiler reads in place of the file.
    Dictionary<string, string> editors = openEditors.ToDictionary(editor => editor.FilePath, editor => editor.Text);

    return Task.Run(() => CompileAsync(editors, cancellationToken), cancellationToken);
}

async Task<IReadOnlyDictionary<string, IReadOnlyList<Diagnostic>>> CompileAsync(
    Dictionary<string, string> editors,
    CancellationToken cancellationToken)
{
    CompilerReport report = await compiler.AnalyzeAsync(editors, cancellationToken).ConfigureAwait(false);

    // The compiler canceled its run: that is a cancellation, not a project without problems.
    if (report.IsCanceled)
        throw new OperationCanceledException(cancellationToken);

    var result = new Dictionary<string, IReadOnlyList<Diagnostic>>();

    // A problem with no file or no line belongs in an output pane, so the adapter skips it.
    foreach (var file in report.Problems.Where(problem => problem.Path.Length > 0 && problem.Line >= 1).GroupBy(problem => problem.Path))
    {
        // One line map per file, over the text the compiler read: the editor's text, else the file on disk.
        string text = editors.TryGetValue(file.Key, out string? open)
            ? open
            : await File.ReadAllTextAsync(file.Key, cancellationToken).ConfigureAwait(false);
        var lineMap = TextLineMap.Build(text);

        result[file.Key] = [.. file.Select(problem => new Diagnostic(
            problem.IsError ? DiagnosticSeverity.Error : DiagnosticSeverity.Warning,
            problem.Message,
            DiagnosticRangeConversion.FromLineAndCharacter(lineMap, problem.Line - 1, problem.Column, problem.Length == 0 ? null : problem.Length)))];
    }

    return result;
}
```

A file that no editor shows is read from disk, by the compiler and by the adapter alike. A change on disk between
the two reads shows at worst until the next analysis, which the host's file watcher triggers with
`HandleProjectChanged`.

An editor of one document takes the sets of the source through the `Subscribe` extension, or through a
[diagnostics controller](EditorLanguageFeaturesGuide.md#diagnostics), which also says how the controller shows a
set. The keys of the result are the URIs that the editors subscribe with. A host gives its `DocumentIdentityPolicy`
to the `ProjectDiagnosticsSource`, to each diagnostics controller and to each `Subscribe` call, with no default, so the
source and the editors agree on which spellings are one document.

A set reaches a `Subscribe` callback one dispatcher turn after the source raised it, so a keystroke handled in
between shows the set shifted by that edit until the next analysis replaces it.

## What stays outside these packages

- **Framework-typed presentation surface** ships from editor binding packages such as
  `Nickelony.CodeKit.LanguageFeatures.Wpf`, because it is written against one editor framework's
  types. The [editor binding guide](EditorBindingGuide.md#4-intentional-per-binding-pieces) lists those pieces,
  among them the controller factories and the sources that read the pointer, the caret, and the selection of a
  text area, brush-typed themes, and presenters.
- The window and menu options that hold only plain numbers and flags (the completion window geometry, the
  code-action menu height) live in the controllers package.
- The UI-framework-neutral state those surfaces display (the hover evaluation and the code-action request
  records) lives in the feature slices of the contracts and controllers packages, and the controllers whose
  request logic names no engine type live in the controllers package.
- A binding supplies the engine to such a controller through a source or a delegate, and a factory builds the
  controller over a text area.
- `CompletionPresenter` stays in the bindings because it drives an engine window, and it takes its commit policy
  and commit planner from the controllers package.
- The **language-server provider lifecycle** (document open/update/close/rename, startup events, the capability
  snapshot) lives in `Nickelony.Lsp.Provider.Abstractions`, which depends on the contracts package
  for the request contracts and the shared payload values, and never on the controllers package.
- **LSP protocol and connection** types live in `Nickelony.Lsp.Client` and stay at the protocol
  boundary as DTOs; the protocol kind bridges live in `Nickelony.Lsp.Provider`.
- **Text primitives** (snapshots, ranges, line maps, edit kernels) live in `Nickelony.CodeKit.Text`; these packages
  depend on it for `TextRange` and related primitives.
