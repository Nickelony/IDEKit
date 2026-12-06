# Language features guide

`Nickelony.CodeKit.LanguageFeatures` holds the editor- and protocol-agnostic language-feature contracts and
payload records, and `Nickelony.CodeKit.LanguageFeatures.Controllers` holds the controllers, session helpers
and resolvers that drive them, none of which names an engine type. The language-feature bindings build on
both.

Two pages hold the feature detail:

- [Completion and editing payloads](LanguageFeaturesCompletionGuide.md) owns the completion model with its
  snippet grammar, the resolve lifecycle and merge rules of a completion item, and the feature notes on code
  actions, editing, inline completions and linked editing.
- [Per-feature notes](LanguageFeaturesNotesGuide.md) owns the feature notes for the language features that the
  completion and editing payloads page does not cover, from diagnostics to semantic tokens.

## Text and position conventions

### Requests

- All request contracts are asynchronous and take immutable snapshots. A provider method takes a request
  record and a cancellation token. A document request's record carries the document URI and the snapshot text,
  along with the feature-specific context: an offset, a symbol name, a symbol filter, or a workspace query.
- Providers must be safe to call from any thread and hold no document state.
- Every request record except `WorkspaceSymbolRequest`, which names no document, carries a required
  `DocumentUri`, and a `null` one throws `ArgumentNullException`. A language-server provider answers only for
  the schemes that its profile lists in `LanguageServerProfile.DocumentSchemes`, which holds `file` by
  default, and a local provider may ignore the URI.
- Requests addressed by position carry zero-based UTF-16 offsets: `CompletionRequest`, `HoverRequest`,
  `SignatureHelpRequest`, `ReferenceRequest`, `RenameRequest`, `RenamePreparationRequest`, `DocumentHighlightRequest`,
  `LinkedEditingRangeRequest`, `InlineCompletionRequest`, `OnTypeFormattingRequest`, `SelectionRangeRequest`, and
  `HierarchyRequest`. `CodeActionRequest` carries the requested range in the same units.
- An offset member is named for what the request addresses:

| Member | Addresses | Carried by |
| --- | --- | --- |
| `CaretOffset` | A request made at the caret | `CompletionRequest`, `SignatureHelpRequest`, `DocumentHighlightRequest`, `LinkedEditingRangeRequest`, `InlineCompletionRequest`, `OnTypeFormattingRequest`, `CodeActionEditorContext` |
| `HoveredOffset` | A request made at the pointer | `HoverRequest` |
| `SymbolOffset` | A symbol the request names | `ReferenceRequest`, `RenameRequest`, `RenamePreparationRequest`, `HierarchyRequest`, and the optional offset of `DefinitionRequest` |
| `Offset` | The position a selection expands from | `SelectionRangeRequest` |

- Requests that identify content by name or filter, and whole-document requests, carry no position:
  `DefinitionRequest`, which also accepts an optional symbol offset, `DocumentSymbolRequest`,
  `WorkspaceSymbolRequest`, `FormattingRequest`, `DiagnosticsRequest`, and `FoldingRangeRequest`.
- A request always travels with the exact text its offsets index. `TextLineMap` in the Text package converts
  between offsets and positions through `GetOffset` and `GetPosition`, so a host converts at its boundary in
  one place.

### Responses and positions

- Every response payload bound to the requested snapshot uses the same offsets: `HoverInformation.Range`,
  document symbols, semantic tokens, and completion text-edit ranges.
- The payloads `DefinitionLocation`, `ReferenceLocation`, `WorkspaceSymbolLocation`, and `TextEdit` use
  zero-based line and character positions (`TextPositionRange`) instead of offsets.
- A definition can name a document that the provider has not materialized, so the host converts the positions
  when it opens the target.
- A `DefinitionLocation` line counts LF, CRLF and a lone CR as line terminators, as `TextLineMap` does, so
  `TextLineMap.GetOffset` over the target document's text converts its positions.
- `FoldingRange` is the one payload that addresses whole lines, by zero-based line index.

## Vocabulary policy

### Closed and open vocabularies

- **Enum vocabularies** are closed, unless the [growth routes](ArchitectureEvolutionGuide.md#growth-routes)
  open them. A class-based vocabulary is open: it accepts custom identifiers, and an unrecognized value maps
  at the payload or protocol boundary.
- **Open kinds**, such as `CompletionItemKind` or `DocumentSymbolKind`, serialize as their identifier, a
  string, and read back through `FromIdentifier`, so a custom kind round-trips through the JSON of the agent
  bridge.
- **`SignatureHelpTriggerKind`** is closed because signature triggering is a protocol context (invoked,
  trigger character, content change), unlike completion triggering.
- **Semantic-token type and modifier names** are plain string constants, because the token vocabulary is
  open-ended and hosts map unknown names onto a default presentation.

### Completion and symbol kinds

- **The completion taxonomy** mirrors the protocol's `CompletionItemKind`. Every protocol kind has a
  well-known member whose identifier matches the protocol name, so providers map protocol kinds one-to-one
  instead of collapsing them onto renderable categories. The mapping to numeric protocol values lives in
  `Nickelony.Lsp.Provider`.
- **`Generic`** is the presentation fallback for an item whose producer cannot supply a category (it is not a
  protocol kind), and a member with no protocol counterpart is a library-only extension.
- **`CompletionItemKind.CreateCustom`** defines a category that the host's editor distinguishes. The identifier
  of a well-known kind, such as `Generic`, gives that kind, as `FromIdentifier` does, so a category that a host
  declares keeps working when a later release adds a well-known kind of the same name. Equality compares the
  normalized identifier ordinally. A renderer that does not recognize a custom identifier uses `Generic` presentation while
  preserving the original `Identifier` value, so custom categories need no registry.
- **`DocumentSymbolKind`** mirrors the protocol's `SymbolKind` one-to-one and is open the same way. `Section`
  names a part of a document that no code construct declares, such as a header of a script, and `Generic` is
  the presentation fallback.
- A protocol kind that the package does not define reads as `Generic` in a document symbol, a workspace
  symbol, and a hierarchy item, and the entry stays in the list.

### Context, markup and identifiers

- **`CompletionContext`** is an open vocabulary (`Invoked` by default). A host defines custom triggers the
  same way. The `Invoked` identifier gives `Invoked`, and the `TriggerCharacter` identifier is refused, because only
  `ForCharacter` creates that trigger with its character.
- `CompletionContext.ForCharacter` names the character a user typed, and any character qualifies, a whitespace
  character included.
- **`MarkupContent`** rejects an undefined `MarkupKind` at construction.
- **`Diagnostic`** does not validate `Severity`, so an undefined value reaches the renderer, which chooses its
  presentation.
- **Open-vocabulary identifiers** are trimmed, and a blank one is rejected, by the same rule for every
  open-vocabulary type.

### Extension points and presentation

- **Extension points are shaped deliberately.** A typed discriminator (`DefinitionDiscriminator`) names a
  known navigation target, and opaque host data (`CodeAction.Data`, `DocumentSymbol.Data`) carries data that
  the library never inspects and hands back unchanged. A new seam prefers the typed form when the set of
  values is known.
- **Controller option records and presentation-state records** live in
  `Nickelony.CodeKit.LanguageFeatures.Controllers`, because they name no toolkit type.
- **Popup geometry** as plain numbers (`CompletionPopupOptions`) lives there too, whereas popup mechanics and
  brush-typed themes stay with the editor bindings, in their presentation options.
- **A presentation state** (`CompletionPresentationState`, `SignatureHelpPresentationState`) is an immutable
  record struct that its controller publishes through `CurrentPresentation`. The controller replaces the whole
  value on each change, so a host reads one consistent value and never changes it.

## Payload conventions

- **Value-like payloads are records** (for example `CompletionRequest`) or record structs (for example
  `CompletionTextEdit`). A payload constructor stores the values it is given as they are, apart from rules
  such as these:

| Payload | Rule |
| --- | --- |
| Any payload with a required argument | Throws `ArgumentNullException` when the argument is `null`. |
| `CompletionRequest`, `HoverRequest`, `SignatureHelpRequest`, `ReferenceRequest`, and `RenameRequest` | Reject an offset outside the document text. |
| `CodeActionRequest` | Rejects a range that extends past the document text. |
| `Diagnostic` | Rejects a blank message. |
| `SignatureHelpContext` | Rejects an undefined trigger kind. |
| `SemanticToken` | Trims and deduplicates its modifiers. |
| The custom completion-trigger and item-kind factories | Reject a blank identifier. |
| `DefinitionRequest` | Trims its symbol name. |
| `CompletionWordSpan` | Normalizes its word. |

- **Request records keep record equality**, which compares the document text, so two requests over different
  text stay unequal. They are call data rather than high-volume dictionary keys, and a host that keys a
  dictionary by request projects the members it needs.
- **Payloads such as `SemanticToken`, `DocumentSymbol`, and `SignatureInformation` are classes** whose
  construction validates or normalizes their arguments and captures their collections.
- `CompletionItem` is also a class and normalizes in its accessors. Create one with
  `new CompletionItem("label")`, and set the optional fields with an object initializer.
- **Value-like payloads compare structurally.** A host that needs another comparison projects the relevant
  components. A record whose member is a collection compares that member by reference unless the type
  documents otherwise: `SnippetExpansion.Placeholders` compares by reference, while `TextDocumentEdit` and
  `WorkspaceEdit` compare their edits element-wise.
- The signature payloads, `SignatureInformation` and `SignatureHelpInformation`, use reference equality rather
  than structural equality, because a structural comparison would compare the owned parameters or signatures
  list by reference and give a partial result. A caller compares the members it needs.
- **Payload collections are owned read-only snapshots.** The shared helpers (`CompletionFilter`,
  `DocumentSymbolOutlineBuilder`) return caller-owned lists, except that a non-empty word that matches nothing
  yields a shared empty array from the filter, which callers must not mutate.
- **Blank or whitespace text values are generally passed through** unless a type documents otherwise.
  `CompletionItem` trims `Detail`, and `MarkupContent` trims plain text and keeps Markdown unchanged. Required
  display strings reject blank input, and optional strings normalize blank to absent.
- **Documentation keeps its markup kind with its text.** `CompletionItem`, `HoverInformation`,
  `SignatureInformation` and `ParameterInformation` hold a `MarkupContent`, and a string converts implicitly
  to plain-text content. A server's Markdown signature documentation keeps its kind and its code fences, so a
  host that shows signature help as plain text strips the fences itself.

## Providers and sources

The `I{Feature}Provider` interfaces are the shared contract for in-process and custom providers, with one
interface per feature. Each interface has one method, which takes a request record and a cancellation token
and returns a task. A host that owns local catalogs, such as an editor host or a language package that answers
from local state, implements them directly and completes them synchronously where the work is cheap. A
language-server-backed provider projects server payloads onto the shared values.

A feature whose results reach the host without a request is a source instead. `IDiagnosticsSource` and
`ISemanticTokensSource` raise an event when the current values of a document change, and they return the
latest values on demand. A producer that answers a diagnostics request for one snapshot implements
`IDiagnosticsProvider`.

A source that also reports the documents the host has not opened implements the sibling
`IWorkspaceDiagnosticsSource`. It keys line-and-character diagnostics by `DocumentUri` for a problems list,
and a host that holds only an `IDiagnosticsSource` reads it with a type test. `ProjectDiagnosticsSource` implements
it, and `ILanguageServerFeatureProvider` extends it. The `ProblemTracker` of the [editor problems and diff
guide](EditorProblemsAndDiffGuide.md#problems) holds such a list.

An editor of one document subscribes through the `Subscribe` extension of
`Nickelony.CodeKit.LanguageFeatures.Controllers`. The subscription delivers the current values first, and then
each change of that document on the UI thread:

```csharp
IDisposable subscription = source.Subscribe(documentUri, identity, dispatcher, (diagnostics, version) => Underline(diagnostics));
```

The version is the number that the host gave the text the diagnostics were computed for, or `null` when the
producer numbers no text. `GetDiagnostics` returns a `DiagnosticsSnapshot`, which holds the diagnostics and
that version from one read, and `DiagnosticsChangedEventArgs` carries the same pair. The snapshot keeps the list it is
given and rejects a `null` element, so a source passes a list it no longer changes. The first delivery
matters for a second editor of an open document, which would otherwise show nothing until the source publishes
again. A [diagnostics controller](EditorLanguageFeaturesDecorationsGuide.md#diagnostics) subscribes this way
and pulls from a provider too.

A consumer depends on the one interface of the feature it uses, so it mocks that interface alone. The
aggregate language-server provider implements every interface at once.

### A diagnostics source over a project analysis

`ProjectDiagnosticsSource` is the `IDiagnosticsSource` of a host whose analysis covers a whole project, such
as a compiler that reads every script and reports problems in any of them. The host calls
`HandleProjectChanged` for each change, and the source calls the analysis once the project has been quiet for
`ProjectDiagnosticsSourceOptions.DebounceDelay`.

- **The analysis is a host hook.** `ProjectDiagnosticsSourceHooks.AnalyzeAsync` takes a cancellation token and
  returns the diagnostics of each document that has any, keyed by `DocumentUri`.
- **The call stays on the dispatcher thread.** The source calls the hook there and does not move the call off
  it, so the hook captures the text it needs synchronously, such as the text of the open editors, and then
  offloads the compile itself.
- **At most one analysis runs and one waits.** The source cancels the token of the run that a later change
  supersedes, and it starts the next analysis only after that call returned, so a hook that ignores its token
  never runs twice at once.
- **A raised set is current.** The source drops the result of a superseded run even if the run completes, so
  it raises a set only when no change was reported after the analysis started. The [`IDiagnosticsSource`
  contract](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures/Diagnostics/IDiagnosticsSource.cs)
  states this rule for every source.
- **Each changed document raises once.** The source raises `DiagnosticsChanged` on the dispatcher thread for
  each document whose diagnostics differ from the previous analysis. A document that had diagnostics and has
  none now gets an empty set, so an editor clears its underlines.
- **The workspace diagnostics list the documents of the analysis, open or not.** `ProjectDiagnosticsSource` also
  implements `IWorkspaceDiagnosticsSource`, so a problems list sees the documents that no editor shows. The source
  cannot tell which documents are open, so a host that shows both sources keys its list by URI, or leaves out the
  documents an editor shows by returning `null` from `ReadTextAsync`.
- **`ReadTextAsync` supplies the line and the character.** A diagnostic of the result counts offsets, so the
  source reads the text of each document that has diagnostics through the optional
  `ProjectDiagnosticsSourceHooks.ReadTextAsync`, on a thread-pool thread and one call at a time. A run that a later
  change supersedes stops after the read in progress, even if the hook ignores its token. The hook returns `null` for
  a document the host skips, such as one that an editor shows, and a throw fails the analysis. Without the hook, the
  workspace diagnostics are empty.
- **`WorkspaceDiagnosticsChanged` raises like `DiagnosticsChanged`.** The source raises it on the dispatcher
  thread, once for each document whose workspace diagnostics differ from the previous analysis, with an empty set
  for a document that dropped out.
- **A change that a subscriber reports during the raise** takes effect from the next analysis, and the rest of
  the raise still happens.
- **A failed analysis keeps the previous diagnostics.** An analysis that throws, returns `null`, returns a
  `null` list, entry or task, or cancels itself without a request is logged, and the source raises nothing for
  it. The set that stays describes the text of the last successful analysis.
- **Disposal is final.** `Dispose` runs on the dispatcher thread, cancels the pending and the running
  analysis, and the source raises nothing afterwards.
- **`DisposeAsync` waits for the hook.** `Dispose` does not wait for a hook that ignores its token. A host
  that releases what the hook reads, such as a compiler or a file handle, awaits `DisposeAsync` instead, and
  its task completes once the last call of the hook returned. It may be called from any thread: off the
  dispatcher thread it disposes the source through the dispatcher, and a dispatcher that has shut down ends only the
  work of the source itself: the token of the hook is canceled, and the task waits for the hook.

The source has no analysis until the first `HandleProjectChanged`, so a host calls it once when it opens the
project.

The adapter below wraps a compiler that reads unsaved text. The compiler reports a path, a one-based line, a
zero-based character and a length for each problem, and a length of 0 means the rest of the line.

The adapter passes the text of every open editor as the unsaved text, because a document store such as
`IDocumentReader` trails the editors by the publish debounce delay of their views, and a result computed from that
store can describe text from before the last keystroke:

```csharp
var source = new ProjectDiagnosticsSource(new ProjectDiagnosticsSourceHooks(AnalyzeAsync), identity, dispatcher, logger: logger);

// From each editor's change event, and after a save or a reload from disk.
source.HandleProjectChanged();

Task<IReadOnlyDictionary<DocumentUri, IReadOnlyList<Diagnostic>>> AnalyzeAsync(CancellationToken cancellationToken)
{
    // On the dispatcher thread: the text of every open editor, which the compiler reads in place of the file.
    Dictionary<string, string> editors = openEditors.ToDictionary(editor => editor.FilePath, editor => editor.Text);

    return Task.Run(() => CompileAsync(editors, cancellationToken), cancellationToken);
}

async Task<IReadOnlyDictionary<DocumentUri, IReadOnlyList<Diagnostic>>> CompileAsync(
    Dictionary<string, string> editors,
    CancellationToken cancellationToken)
{
    CompilerReport report = await compiler.AnalyzeAsync(editors, cancellationToken).ConfigureAwait(false);

    // The compiler canceled its run: that is a cancellation, not a project without problems.
    if (report.IsCanceled)
        throw new OperationCanceledException(cancellationToken);

    var result = new Dictionary<DocumentUri, IReadOnlyList<Diagnostic>>();

    // A problem with no file or no line belongs in an output pane, so the adapter skips it.
    foreach (var file in report.Problems.Where(problem => problem.Path.Length > 0 && problem.Line >= 1).GroupBy(problem => problem.Path))
    {
        // One line map per file, over the text the compiler read: the editor's text, else the file on disk.
        string text = editors.TryGetValue(file.Key, out string? open)
            ? open
            : await File.ReadAllTextAsync(file.Key, cancellationToken).ConfigureAwait(false);
        var lineMap = TextLineMap.Build(text);

        result[DocumentUri.FromLocalPath(file.Key)] = [.. file.Select(problem => new Diagnostic(
            problem.IsError ? DiagnosticSeverity.Error : DiagnosticSeverity.Warning,
            problem.Message,
            DiagnosticRangeConversion.FromLineAndCharacter(lineMap, problem.Line - 1, problem.Column, problem.Length == 0 ? null : problem.Length)))];
    }

    return result;
}
```

A file that no editor shows is read from disk, by the compiler and by the adapter alike. A change on disk
between the two reads shows at worst until the next analysis, which the host's file watcher triggers with
`HandleProjectChanged`.

An editor of one document takes the sets of the source through the `Subscribe` extension, or through a
[diagnostics controller](EditorLanguageFeaturesDecorationsGuide.md#diagnostics), which also says how the
controller shows a set. The keys of the result are the URIs that the editors subscribe with. A host gives its
`DocumentIdentityPolicy` to the `ProjectDiagnosticsSource`, to each diagnostics controller, and to each
`Subscribe` call, with no default, so the source and the editors agree on which spellings are one document.

A set reaches a `Subscribe` callback one dispatcher turn after the source raised it, so a keystroke handled in
between shows the set shifted by that edit until the next analysis replaces it.

## What stays outside these packages

- **The framework-typed presentation surface** ships from editor binding packages such as
  `Nickelony.CodeKit.LanguageFeatures.Wpf`, because it is written against one editor framework's types. The
  [editor binding guide](EditorBindingGuide.md#4-intentional-per-binding-pieces) lists those pieces, among
  them the controller factories, the sources that read the pointer, the caret, and the selection of a text
  area, brush-typed themes, and presenters.
- **The popup and menu options** that hold only plain numbers and flags, such as the completion popup geometry
  and the code-action menu height, live in the controllers package.
- **The UI-framework-neutral state** that those surfaces display, such as the hover evaluation and the
  code-action request records, lives in the feature slices of the contracts and controllers packages. The
  controllers whose request logic names no engine type live in the controllers package.
- **A binding** supplies the engine to such a controller through a source or a delegate, and a factory builds
  the controller over a text area.
- **`CompletionPresenter`** stays in the bindings because it drives an engine popup, and it takes its commit
  policy and commit planner from the controllers package.
- **The language-server provider lifecycle** (document open, update, close and rename, startup events, and the
  capability snapshot) lives in `Nickelony.Lsp.Provider.Abstractions`. That package depends on the contracts
  package for the request contracts and the shared payload values, and never on the controllers package.
- **LSP protocol and connection types** live in `Nickelony.Lsp.Client` and stay at the protocol boundary as
  DTOs. The protocol kind bridges live in `Nickelony.Lsp.Provider`.
- **Text primitives**, such as snapshots, ranges, line maps and edit kernels, live in
  `Nickelony.CodeKit.Text`, and these packages depend on it for `TextRange` and related primitives.
