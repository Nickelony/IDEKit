# Completion and editing payloads

This page of the [language features guide](LanguageFeaturesGuide.md) owns the completion model, with its
snippet grammar, the resolve lifecycle and merge rules of a completion item, and the feature notes on code
actions, editing, inline completions and linked editing.

## Completion model

### Packages and insertion

- The completion types sit in two packages. Their namespaces are
  `Nickelony.CodeKit.LanguageFeatures.Completion` for the item, request and provider contracts, and
  `Nickelony.CodeKit.LanguageFeatures.Controllers.Completion` for the controller, the session kernel with its
  filters, the options and the presentation state.
- Under the controllers' `Completion` folder, the `Commit` and `Snippets` folders hold the commit policy and
  planner, and the snippet expander, its model, the snippet session and the placeholder mapper.
- Completion items carry the protocol ordering data (`SortText`, `Preselect`, `Priority`). A
  snippet-format item keeps its insertion or edit text verbatim, with raw tabstop syntax, and
  `SnippetExpander.Default.Expand` turns that text into the visible text and a flat placeholder model.
- A host with another placeholder syntax implements `ISnippetExpander` and passes it to
  `CompletionInsertionResolver.Resolve`.
- The library never rewrites snippet text on the wire. The editor bindings' default adapter inserts the
  expansion and starts a `SnippetSession`, which owns tabstop navigation and mirroring, while the commit's one
  document update groups the undo ([snippet
  commits](EditorLanguageFeaturesCompletionGuide.md#snippet-commits)).
- A host with its own completion data reads the insertion of an item from
  `CompletionInsertionResolver.Resolve`. Its `Placeholders` hold one `SnippetPlaceholder` per tabstop
  occurrence, and `CompletionInsertionPlanner.Plan` indents the insertion to the line.
- `SnippetSession.Create` turns an expansion into a session that follows the tabstops through the edits of a
  document, mirrors the repeats of a tabstop, and visits the tabstops by index. It returns `null` when the
  expansion has no tabstop besides the final one.
- `SnippetPlaceholderMapper.Map` carries the placeholders through a rewrite of the text.

### Snippet grammar

- The expander understands numbered tabstops (`$1`, `${1}`), default-text placeholders (`${1:default}`),
  choice placeholders (`${1|a,b|}`, with the first choice embedded as the default), nesting, and the escapes
  `\$`, `\}`, `\\`, plus `\,` and `\|` inside a choice.
- A construct outside that subset is emitted literally with the `$` kept, and scanning continues inside the
  construct. Such constructs are a named placeholder, a variable (unless the resolver overload expands it), a
  digit body with unsupported syntax, a choice with a zero index, an empty choice element, a missing `|}`
  terminator, and a `|` not followed by `}`.
- A `${` without a matching close brace follows the same literal rule, and a default-text body at the maximum
  nesting depth is kept literal while its text is still scanned.
- `SnippetExpander.WithVariables(getVariableValue)` creates an expander that also resolves `$NAME`, `${NAME}`,
  `${NAME:default}` and `${NAME/regex/format/options}`. The `getVariableValue` function returns the value of a name,
  or `null` for a name it does not know. A value that is `null` or empty takes the default, which may hold
  placeholders, and an unknown name without a default keeps its literal text.
- A transform reads the match groups as `$1`, `${1:/upcase}`, `${1:+text}`, `${1:-text}` and
  `${1:?text:other}`, and its options are `g`, `i`, `m` and `s`. A transform ends at the `}` after its third
  unescaped slash, so a brace in the regular expression, as in `\d{2}`, belongs to the expression.
- A transform that does not apply keeps its source text as written and creates no tabstop from its format: one
  on a tabstop (`${1/a/b/}`), one on an unknown name, one whose regular expression does not compile, and one
  that runs past its time bound.
- The expander is an `ISnippetExpander`, so a host passes it to `CompletionInsertionResolver.Resolve`, and passes
  its `Expand` method as the `ExpandSnippet` hook of the binding's `CompletionItemAdapterHooks`, which takes a
  `Func<string, SnippetExpansion>`. `SnippetExpander.Default` resolves no variable.
- The expansion is a data model only: it holds no navigation, rendering, or undo behavior.

### Session kernel

- The kernel keeps no per-call state and no completion cache: every directive invokes the provider again, so a
  host that re-runs the kernel while typing re-queries the provider each time, whether or not the underlying
  protocol marked the list incomplete.
- Incompleteness, caching, and retriggering are host policy. `GetDirectiveAsync` passes its cancellation token
  to the provider and throws `OperationCanceledException` for a canceled token even when the provider ignores
  it.
- A host that supersedes in-flight work cancels the token and discards stale results with a
  `LatestRequestGate` of `Nickelony.Toolkit.AsyncCoordination`, or with the item stamps.
- The request copies the snapshot text only when a provider reads `DocumentText`, so a provider that reads
  ranges from `CompletionRequest.Snapshot` pays for no document-sized copy. The caret is validated before any
  text is read, and an invalid word or replacement range is rejected before the request is built.
- `CompletionSessionKernel.GetDirectiveForWordSpanAsync` takes a `CompletionWordSpan` in place of the
  configured locator, and its range must contain the caret, as the LSP requires of a replacement range. A span
  elsewhere, such as an unset `default` one away from the document start, throws.
- `CompletionSessionKernel.TryRetarget` takes the current `CompletionWordSpan` the same way, validated like
  that span, in place of the locator. `CompletionContext.FromIdentifier` parses the identifier of a trigger
  and refuses the reserved name of the trigger-character trigger, which `ForCharacter` alone creates.
- `CompletionTriggerPolicy.AcceptsTriggerCharacter` rejects the announced trigger characters that should not
  open completion, such as the space or the parenthesis that LuaLS announces. It accepts every character by
  default. `CompletionItem.SortTextComparer` orders items by sort text, falling back to the label.

The kernel narrows the items with `CompletionFilter.FilterByWord`, which keeps an item whose `FilterText`
contains the word, unless the host passes another filter. `CompletionFilter.FilterByFuzzyWord` keeps an item
that holds the word as a subsequence, as a server that ranks by fuzzy match, such as LuaLS, expects. It ranks
the items by fuzzy score, then by sort text.

Pair `FilterByFuzzyWord` with `FilterList = false` in the presentation options of an editor binding, because
the engine's own list match would hide the items that hold the word only as a subsequence. With that option
the list keeps the kernel's order and selects its first item when the engine's match rejects every item.
`TryRetarget` filters the items again by the word typed since the request.

## Completion resolve lifecycle and merge rules

A language-server-backed provider attaches `CompletionItem.ResolveCallbackAsync`. A host resolves lazily with
`ResolveAsync` and merges the richer response with `WithResolvedContent`. The lifecycle runs on the item and
in the host: `CompletionController` neither resolves nor merges an item. A host may call the callback on its UI
thread and with a token that cannot be canceled, so a callback must not block before its first await. A host
asks once for each item, and asks again only after a failure. The table below is the normative per-field rule
set.

The resolved item's value wins for the display and metadata fields (`Detail`, `LabelDetails`, `Documentation`
with its kind, and `Kind`) whenever it supplies one. The format and the mode of the commit text
(`InsertTextFormat` and `InsertTextMode`) follow the same rule, because a server that names one in its answer
means it for that text.

The commit and edit fields keep the current item's value, and they fall back to the resolved item only when
the current item left them unset. A never-assigned value counts as unset. `Tags` is the union of both.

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
| `Label`, `Priority`, `Preselect`, `ResolveBeforeCommit`, request stamps | always from the current item |

Both `InsertText` and `FilterText` read as the label when unset. A blank `FilterText` counts as unset, and a
whitespace-only `InsertText` counts as set.

### Host-side lifecycle

A host runs the completion calls in this order:

1. `CompletionSessionKernel.GetDirectiveAsync` filters the provider's items by the word at the caret, and it
   never resolves an item.
2. `CompletionItem.ResolveAsync` runs the item's resolve callback when the host needs richer content, and it
   returns the item unchanged when no callback is attached. The callback of the language-server provider also
   returns the item unchanged, without a request, once the server restarted since it listed the item.
3. `CompletionItem.WithResolvedContent` merges the resolved item into the current one, by the table above.
   Skip this step when the callback already returned a merged item, as the language-server providers do.
4. The commit path uses `TextEdit?.NewText` when it is non-null, and `InsertText` otherwise, which is the
   label when `InsertText` is unset.

The commit path uses the edit's range while that range still fits the current document.
`CompletionCommitPlanner` extends a range that ends before the caret up to the caret, but never past the live
completion segment's end.

A host whose answer arrives after the user typed on passes it through `CompletionSessionKernel.TryRetarget`.
That call moves the answer onto the grown word, or reports that the caret left the word, so the host discards
the answer ([late answers](EditorLanguageFeaturesCompletionPopupGuide.md#answers-that-arrive-after-typing)).

Steps 2 and 3 run on an item whose provider attached a resolve callback. The callback below answers with the
detail that the list left out, and the merge adopts it:

```csharp
using Nickelony.CodeKit.LanguageFeatures.Completion;

async Task<CompletionItem> ResolveDetailAsync(CancellationToken cancellationToken)
{
    var item = new CompletionItem("Parse")
    {
        ResolveCallbackAsync = _ => Task.FromResult(new CompletionItem("Parse") { Detail = "int Parse(string text)" }),
    };

    CompletionItem resolved = await item.ResolveAsync(cancellationToken);

    // The merge keeps the label and the insertion data of item and adopts the detail of resolved.
    return item.WithResolvedContent(resolved);
}
```

The merged item carries no resolve callback, so a second `ResolveAsync` returns it unchanged. A merge that adds
nothing returns the original item, resolve callback included, so `CanResolve` stays `true` on it.

A language-server provider, which returns a merged item from its callback, sets `ResolveBeforeCommit` on its
items, so a commit uses the returned item as it is. A server that sends the additional edits or the command of
an item in its resolved item only needs the resolve to precede the commit. A profile may replace the edit of
the listed item with the edit that the command stands for.

### Stamps and superseded items

- A host that supersedes in-flight pipeline runs admits them through a `LatestRequestGate` of
  `Nickelony.Toolkit.AsyncCoordination`.
- Item stamps (`RequestDocumentVersion`, a `long`, and `RequestGeneration`) are a carrier that the host owns,
  so the library never sets them on its own.
- A host sets the stamps so that an item which outlives the pipeline, such as an entry of an open completion
  session resolved asynchronously, stays attributable to the document state it was produced for.
- `WithRequestStamps` sets the stamps again on a copy, `WithoutTextEdit` drops a resolved edit payload, and
  `WithAdditionalTextEdits` replaces the secondary edits, and an empty list drops them.
- A host that rebases an open item onto a newer document version applies `WithRequestStamps` and
  `WithoutTextEdit`, so the commit uses the plain insertion text instead of an edit range captured against
  older text.
- `AdditionalTextEdits` stay on a rebased item with their ranges of the older text, so the host drops them
  with `WithAdditionalTextEdits`, or drops such an item instead of committing it.

## Feature notes

### Code actions

- `CodeActionEditorContext` is host request-policy input, not a provider contract. A host builds one from the
  editor's document, caret, and selection for a request that settled after the debounce delay, and passes it
  to its request builder.
- The selection carries an `ITextSnapshot`, so building it copies no text. A request builder that vetoes the
  request never pays for a copy, and one that builds a `CodeActionRequest` reads the text once with `GetText`.
- An action carries an edit, a `CodeActionCommand`, opaque `Data`, or any of them.
- An action with `Children` is a submenu that holds the actions of a nested menu, to any depth. Only an action
  without children runs.
- `Children` takes part in equality. A provider offers such an action only to a host that asks, because a menu
  without submenus cannot present it.
- A provider that offers actions cheaply and computes their edits on demand also implements
  `ICodeActionResolver`, and one whose actions carry commands implements `ICodeActionCommandRunner`. The
  language-server provider implements both explicitly, as it does the trigger-character contracts.
- The controller of the editor tier calls the resolver and the command runner only for the action the user
  chose, as the [language-features actions guide](EditorLanguageFeaturesActionsGuide.md#code-actions) says.
- A resolver returns the action unchanged when the document text differs from the text it was offered for,
  whether the document changed before the call or while the provider computed the edit.
- The language-server provider also returns the action unchanged when the server restarted since it offered
  the action, because the opaque data of an action means something to one server on one connection.
- The language-server provider sends a command once, without a request timeout and without a retry across a
  connection boundary, because a second send could repeat the command's change.
- `CodeActionRequest.Diagnostics` names the diagnostics that the host reports for the range. `Only` filters
  the action kinds, and `TriggerKind` says whether the user asked or the caret movement did.
- A provider that is given none of them uses what it knows. The language-server provider sends the diagnostics
  it cached for the request's exact text, and no trigger kind.

### Editing

- `WorkspaceEdit.Changes` lists the steps of an edit in the order they apply. A step is a `TextDocumentEdit`
  for the text of one document, or a `CreateFile`, `RenameFile` or `DeleteFile` for a file operation.
- `WorkspaceEdit.ForDocument(documentUri, textEdits)` builds the common edit of one document with the one step.
- `DocumentEdits` lists the text steps alone, so a host that applies only text reads it and misses the file
  operations.
- A provider returns a file operation only to a host that opted in. For any other host, it fails closed rather
  than applying a partial edit: the language-server provider returns `null` for the whole response, so a
  rename request yields no edit.
- A `TextEdit`, `CreateFile`, `RenameFile` or `DeleteFile` carries the `ChangeAnnotation` that a server
  attached to it in `Annotation`, or `null`. An annotation has a label, an optional description and
  `NeedsConfirmation`.
- `WorkspaceEdit.AnnotationGroups` collects the annotated changes by label, in the order each label first
  appears, with the documents each group touches. `WorkspaceEdit.NeedsConfirmation` says whether any
  annotation asks the user first.
- The model applies nothing. An applier asks the user first, as the [language-server edits and mirroring
  guide](DocumentViewsEditsGuide.md#edits-that-need-confirmation) describes.

### Inline completions

- `IInlineCompletionProvider` suggests the text that would follow the caret, as `InlineCompletionItem` values.
  An item names the text, the range it replaces, and whether the text is a snippet.
- An empty list says that the provider has no suggestion, and `null` says that it has no answer, so a host
  keeps the suggestion it shows.
- The text of the range before the caret must be a prefix of the insert text, because an editor shows only
  what follows the caret. The request carries the document text, the caret offset and whether the user asked
  (`Invoked`) or the editor asked after a typing pause (`Automatic`).
- `ILanguageServerFeatureProvider` extends the provider. The language-server provider sends
  `textDocument/inlineCompletion` only to a server that advertises `inlineCompletionProvider`, and the
  capability snapshot has `SupportsInlineCompletions`.
- The [inline completion controller](EditorLanguageFeaturesActionsGuide.md#inline-completions) asks after
  typing pauses, drops an answer for text that has moved on, and accepts a suggestion, a word of it, or a step
  to another suggestion.

### Linked editing

- `ILinkedEditingRangeProvider` lists the ranges of the document that change together with the one at the
  caret, such as the two names of a pair of tags or the occurrences of a local name, as a
  `LinkedEditingRanges` value. `null` says that the caret rests in no range that links, or that the provider
  has no answer.
- `LinkedEditingRanges` holds `TextRange` values of the request text and an optional `WordPattern`, a regular
  expression that the whole content of an edited range has to match to stay linked. A host that gets no
  pattern uses its own default.
- The language-server provider asks only a server that advertises `linkedEditingRangeProvider`. It answers
  `null` for an answer with fewer than two ranges, or with a range it cannot place, because a set with one
  such range would edit the wrong text.
- `ILanguageServerFeatureProvider` extends the provider, so a host hands it to the linked editing controller
  as it is. The capability snapshot has `SupportsLinkedEditing`.
- The [linked editing controller](EditorLanguageFeaturesActionsGuide.md#linked-editing) writes an edit of one
  range into the others as it is typed.
