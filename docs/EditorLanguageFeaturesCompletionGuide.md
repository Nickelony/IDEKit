# Language-features completion

This page of the [language-features guide](EditorLanguageFeaturesGuide.md) owns completion, which takes its
provider and the document URI as arguments of `CompletionControllerFactory.Create`, as
[host wiring](EditorLanguageFeaturesGuide.md#host-wiring) describes for the other controllers.

## Completion

Completion takes its provider and the document URI the same way, and its `CompletionSessionKernel` turns the
provider's items into a decision.

Completion is neutral the same way, with the popup half in a presenter. `CompletionPresenter` takes the text area, a
`CompletionPresentationOptions` bag (its `CompletionPopupOptions`, its commit-character setting, whether it
filters the list, and the timing of its resolve requests) and a `CompletionPresenterHooks` bag, and creates the
`CompletionPopupPresenter` for that text area itself, exposed as `presenter.PopupPresenter`. It keeps the popup,
its sizing, its tooltip and the commit-character policy. A host observes popup closures through
`PopupPresenter.PopupClosed` without keeping its own popup-tracking state. A host keeps its own completion-item
and its items (an `ICompletionData` implementation) and can supply item factories and display-text selectors. The look
of the window is a set of keys that a host restyles through the [theming guide](ThemingGuide.md).

`CompletionControllerFactory.Create` takes the text area, the document URI, the provider, that presenter, a
`CompletionControllerHooks` bag (the scope at the caret and the host context version), a
`CompletionControllerOptions` record (the request delay, the trigger rule and whether an empty answer closes the popup) and an optional kernel. It supplies the
engine facts (the caret and the typed characters) and the dispatcher.

The controller it returns owns the triggers, the debounce, the rule that the newest request wins, the move of a late
answer onto the word at the caret and the end of the session when the document is replaced. The two bags share no
member, so a host passes each to the type that reads it.

A host with another editor constructs `CompletionController` over a delegate that captures the document text and
the caret as a `CompletionEditorContext` and an `ICompletionPresenter` that shows the decisions, and forwards
each typed character to `HandleCharacterTyped` and the replacement of its document to `HandleDocumentReplaced`.

The completion list never takes the editor's keyboard focus, so typing goes on while it is open. The presenter
installs explicit click selection on the list, so a click selects an item without moving the focus. The
list is a `CompletionPopup` that `ConfigurePopup` hands to the host, and [the completion popup](EditorLanguageFeaturesCompletionPopupGuide.md#the-completion-popup)
describes how it keeps the focus in the editor.

The presenter installs the commit-character input policy while it is alive. When the selected item's
completion data declares commit characters (`ICompletionCommitCharacters`, which the default adapter
implements from the shared item), a typed character from that set accepts the item and is still typed.
One keystroke therefore both commits and inserts the character.

The policy runs on the text area's tunneling text-input stage (`PreviewTextInput` on WPF, the tunnel pass of
`TextInput` on Avalonia), which precedes `TextEntering`. A `TextEntering` service such as auto-closing
therefore sees the committed item whatever the subscription order. Programmatic input through
`PerformTextInput` bypasses that stage and does not commit. `AcceptOnCommitCharacters = false` in the
presentation turns the policy off.

The default adapter feeds item facts into behavior: the item's additional text edits are applied with
the insertion as one undo unit, and the shared edit kernel skips each entry individually. An entry is
skipped when its replacement text is null, when its range lies outside the document, or when it
conflicts with an earlier entry that was kept. The conflict rules are:

- A boundary touch is accepted: an insertion at a replacement's start or end is kept.
- An insertion strictly inside a replacement conflicts with it.
- Two replacements that overlap conflict.
- A replacement and an insertion at the same start offset do not conflict; the replacement is applied
  first, so the insertion's text lands before the replacement's text.
- The primary insertion is listed first, so a later entry cannot skip it. An entry with an empty range
  and empty text changes nothing and is not reported.

The commit text is the item's text edit when it carries one, which supersedes the insertion text. Otherwise it is the
insertion text, or the label when no insertion text is set. The edit's own range replaces the text while it still fits
the current document, and the completion popup's segment is the fallback for a missing or stale range.

The edit can name the caret: `CompletionTextEdit.CaretOffset` is an offset in the text of the edit, which stays on the
character it names when the commit rewrites the line terminators of a multi-line text, and a snippet places the caret by
its own tabstops. The language-server provider sets it for an edit that a server sends as a client command, such as the
Roslyn [completions that insert more than a word](RoslynGuide.md#completions).

An item with `ResolveBeforeCommit` commits as its resolved item, because its server sends part of the commit data with
the resolved item only, such as the additional edits of an auto-import or a command:

- The commit uses the item that the tooltip resolved when it did, and otherwise it waits for the resolve. It returns
  at once and lands when the resolve ends, in the same undo unit as any commit.
- The wait ends after `CommitResolveTimeout` of `CompletionPresentationOptions`, so a slow or hung server cannot
  leave Enter without an effect. The commit then inserts the item as listed, and the resolve that ends later
  changes nothing. VS Code never waits for the resolve and inserts the listed item at once; a timeout of zero does the
  same here, and drops what the server would have added.
- The commit lands only while the caret still stands in the word that was open, in the document that was open, and
  while the `CompletionPresenter` that listed the item is not disposed.
- A failed resolve commits the item as listed, and a late commit that fails leaves the document unchanged.
- A commit by a typed commit character never waits, because the character reaches the document right after the
  commit, so it commits the item as listed unless the tooltip resolved it.
- A host with its own completion data resolves the item with `ResolveAsync` and commits the item it returns. A host
  that builds the default adapter itself passes the timeout to its constructor.

The command of the committed item reaches the `RunCommandAsync` hook of `CompletionItemAdapterHooks` once the commit
has applied the edits. A host passes the `ICodeActionCommandRunner` of its provider, which runs a command that the
server executes. The adapter never awaits the task, and the host owns the failure of the command.

The label is the displayed content, the item's documentation text feeds the tooltip, and its priority feeds the
editor's ranking. A snippet commit text is expanded with `SnippetExpander.Default` before it is inserted. A snippet with a
numbered tabstop starts a [snippet session](#snippet-commits), and otherwise the caret lands after the final tabstop's text
when it has one.

The adapter applies no protocol sort text, so a host that styles its items differently or maps more protocol fields
supplies its own `ICompletionData` through `CompletionPresenterHooks.CompletionItemFactory`.

An item with `LabelDetails` renders as VS Code does: the muted detail right after the label, as sent, and the muted
description at the right edge of the row. The completion list of each binding lays its rows out across the full width
of the list for this, so a host that replaces the item template of the list keeps the description at the edge only
where its template also stretches the content. The language-server provider fills `LabelDetails` from the server's
`labelDetails` and advertises `labelDetailsSupport`.

`CompletionPresentationOptions.ShowsKind` puts the kind of an item in words, such as "enum member", in that place
for an item with no description, so a snippet and a keyword that share a label tell apart. A row of the default
adapter is announced by its text and its kind, such as "greet, function", whether or not the row shows the kind;
an item of kind `Generic` adds no kind to either.

A deprecated item's label renders struck through without changing selection or committing. On WPF the adapter implements
`INotifyPropertyChanged` and never raises it, because without the interface the list's binding keeps an item whose
`Content` is an element, and the popup that shows it, alive for the life of the process; a host's own `ICompletionData`
with element content does the same.

The item's commit characters drive the input policy, and the item's `FilterText` (falling back to the
label) is the filter key while the label stays the displayed content.

A host that draws item icons, declines a stale commit or rewrites the insertion keeps the default adapter and
its commit path, additional text edits included, by passing `CompletionItemAdapterHooks` through
`CompletionPresenterHooks.ItemAdapter`. In this example, `icons`, `documentVersion`, `Rewrite` and `provider` are host code:

```csharp
var hooks = new CompletionPresenterHooks
{
    ItemAdapter = new CompletionItemAdapterHooks
    {
        ImageFor = item => icons.For(item.Kind),
        CanCommit = item => item.RequestDocumentVersion == documentVersion,
        AdjustInsertion = (snapshot, offset, insertion) => Rewrite(snapshot, offset, insertion),
        RunCommandAsync = command => provider.TryRunAsync(command)
    }
};
```

- A `CanCommit` answer of `false` inserts nothing and applies no additional edit, and the window closes as it
  does after any commit.
- `AdjustInsertion` receives the document before the commit, the start offset of the range the insertion
  replaces, and the resolved insertion with a snippet already expanded and its continuation lines indented, so a
  host needs no hook for the indentation itself.
- The result of `AdjustInsertion` is applied with the additional edits in one undo unit, and a snippet stays
  navigable whatever text the result holds: its placeholders follow the rewrite, or the result's own
  `CompletionInsertion.Placeholders` decide ([snippet commits](#snippet-commits)).
- `ExpandSnippet` takes a `Func<string, SnippetExpansion>` for a host whose snippet items use another placeholder
  syntax, such as the `Expand` method of an `ISnippetExpander`; the adapter then inserts the text and starts its session over
  the placeholders that function returns, and the default is the LSP dialect.
- The hooks reach only the default adapter, so a `CompletionItemFactory` that wraps its items in
  `CompletionItemAdapter` passes them to the adapter's constructor.

## Snippet commits

The default `CompletionItemAdapter` commits a snippet item as a snippet session when its expansion has a tabstop besides the
final one, so a call such as LuaLS's `string.rep(s, n, sep?)` is filled in by tabbing through its parameters. The commit
selects the first tabstop, and a stacked input handler owns these keys until the session ends:

| Key | Effect |
| --- | --- |
| Tab | Selects the next tabstop by index, and after the last one ends the session with the caret at the final tabstop |
| Shift+Tab | Selects the previous tabstop, and stays on the first one |
| Enter | Ends the session with the caret where `$0` stood, or at the end of the inserted text without one |
| Esc | Ends the session with the caret where it is |

The session ends when the caret leaves the inserted text, when the text area replaces its document, when an edit cuts across
the edge of a tabstop or replaces the whole snippet, when no tabstop is left, and when another snippet is committed in the
same text area. The inner snippet replaces the outer one, so Tab then visits only the inner tabstops. Once the session has
ended, the editor handles Tab and Enter as it does anywhere else.

`SnippetSession` of `Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets` holds the tabstops and names no
editor engine: it keeps every occurrence of a tabstop as a range of the document that follows each edit, and the binding
feeds it the changes and the caret of the editor. The tabstops are shaded in the text, and the current one is shaded
stronger.

- **Tabstops are visited by index**, as the LSP orders them, so `${2:b} ${1:a}` visits `a` first. A caret that moves into
  another tabstop makes it the current one, and Tab continues from there.
- **Typing replaces the selected tabstop**, and the occurrences of one index mirror each other. The commit gives each
  repeat the text of the first occurrence that has text, so `$1 = ${1:value}` inserts `value = value`, and an edit inside
  any occurrence is copied into the others in the undo step of that edit.
- **Tabstops nest and touch.** `${1:foo ${2:bar}}` selects `foo bar`, and Tab then selects `bar`. Typing in the inner
  tabstop grows the outer one and updates its repeats, and typing over the outer one drops the inner one from the tab
  order. A tabstop that starts where another ends, as in `${1:name}${2:args}`, never takes the text typed in its neighbor.
- **A choice placeholder inserts its first choice**, and the session offers no list of the others.
- **A tabstop keeps its default text as the commit planned it.** A default with a line break or a tab is selected whole,
  with the indentation the commit gave it.
- **The commit is one undo step.** One document update holds the snippet and the item's additional edits, so one undo
  removes them all and ends the session. An additional edit applies before the snippet is inserted, so an insertion at
  the snippet's start stays outside the first tabstop.
- **The commit indents a multi-line text before it inserts it.** `CompletionInsertionPlanner` gives each continuation
  line the leading spaces and tabs of the line the text lands on, as far as the start of the replaced range, turns a tab
  in the indentation the text carries into the editor's indentation string, and breaks each line with the document's line
  terminator, or the platform's when the document has no line break yet. The caret and the tabstops move with the text
  they described.
- **An item's `InsertTextMode` picks the whitespace rule.** An item that names none takes `AdjustIndentation`, the
  default that the client advertises to the server, and it applies the rule above. `AsIs` keeps the whitespace of the
  text, and only its line breaks take the document's line terminator. A list's `itemDefaults.insertTextMode` fills in
  the mode of an item that names none, and the client advertises both modes.
- **The commit is plain text** when the expansion has only a final tabstop or none, because nothing is left to visit.
  The text goes in, and the caret lands where `$0` stood.
- **A typed commit character** reaches the document after the commit, so the caret stays at the final tabstop for it and
  no tabstop is selected for it to overwrite. The character joins the final tabstop, the session stays open, and Tab then
  selects the first tabstop.
- **`AdjustInsertion` may rewrite the text** of a snippet. `SnippetPlaceholderMapper` carries the placeholders through
  the rewrite, so a change outside a tabstop moves it and a change of its own text keeps its edges around the new text.
  A hook that returns `CompletionInsertion.Placeholders` for its own text decides the ranges instead. The session owns
  the caret, so the `CaretOffset` of the hook applies to a plain insertion only.
- **A key binding that a host handles above the text area wins in snippet mode too.** The session's handler runs on the
  text area's tunneling stage, so a window's `PreviewKeyDown` on WPF or a tunneling `KeyDown` handler on Avalonia, as the
  sample window installs, takes Tab, Enter and Esc first.
  - A host that binds one of them skips it while `TextArea.StackedInputHandlers` is not empty, which holds in snippet
    mode and while a completion popup is open.
  - A handler that runs later, such as a bubbling `KeyDown`, never sees these keys in snippet mode, because the session's
    handler marks them handled.
- **A host with its own completion data** inserts snippets itself. `CompletionInsertionResolver.Resolve` returns the
  text, the caret and the tabstops of the item, `CompletionInsertionPlanner.Plan` indents them to the line, and
  `SnippetSession.Create` creates the session that follows the tabstops in the host's own editor.

## Typing triggers

Completion and signature help open on typed characters by default:

- `CompletionControllerOptions.Triggers` holds a `CompletionTriggerPolicy`. Under `Default`, a letter or an
  underscore typed in code schedules a request after `RequestDebounceDelay`, and a trigger character requests at
  once in every scope, with the character in its `CompletionContext`.
- The scheduled request checks when it runs that the caret is still inside a word in a word scope, so a letter
  followed by a space within the delay requests nothing. `ScheduleRequest` requests at the caret without that check.
- The trigger characters come from a provider that implements `ICompletionTriggerCharacters`.
  `LanguageServerFeatureProvider` implements it from the server's negotiated capabilities, so the list is empty
  until the session starts, and a character typed before then opens nothing.
- A server can announce characters that should not request, such as a space, a parenthesis or a quote, and the
  default policy requests at once on each of them, so such a host wraps the provider as the next paragraph shows.
- `CompletionControllerHooks.ScopeAt` answers the `CompletionScopes` value at the caret. Telling a comment from
  code is language work, so it stays a host hook, and without it every offset counts as code. An answer of
  `None` opens nothing, trigger characters included, so the hook also turns typing triggers off at run time.
- Every `RequestAsync`, a trigger character's included, cancels the word request an earlier keystroke
  scheduled, and the next keystroke's request supersedes it.
- The presenter overload of `SignatureHelpControllerFactory.Create` schedules a `TriggerCharacter` request on a
  character of an `ISignatureHelpTriggerCharacters` provider: a trigger character opens or refreshes the popup,
  and a retrigger character refreshes an open one.
- A signature popup that cannot show because the window is inactive when the answer arrives drops the answer, so
  the next trigger character asks again.

Both evaluate a typed character after its input applied, whichever input handler applied it. The completion
window's commit on a commit character runs first, so a character that both commits and triggers inserts the
item, then opens a new window. An auto-closing insert or an overtype skip triggers as typing does; a wrap of a
selection does not, because the caret ends after the wrapped text.

Input of more than one character, such as a composition result, triggers nothing. Programmatic input such as `PerformTextInput` reaches no preview stage,
so when a `TextEntering` handler subscribed before the controller applies it, as an auto-closing service does,
it triggers nothing either.

A host with its own typing rules sets `CompletionTriggerPolicy.Manual`, then calls `ScheduleRequest` or
`RequestAsync(context)` itself; one with a run-time completion setting answers `None` from `ScopeAt` while the
setting is off. To change only the characters, it wraps its provider in one that answers its own
`TriggerCharacters`.

A host whose completion items come from its own catalog rather than a provider implements `ICompletionProvider`
over that catalog, or computes a `CompletionSessionDirective` itself and applies it with
`CompletionPresenter.ApplyDirective`, which applies a directive as the newest state, so the host discards a stale
one itself. A `RequestLifetime` of `Nickelony.Toolkit.AsyncCoordination.Requests` does that: `RunAsync` admits a
computation as the newest one, and the host applies its directive only while `IsCurrent` accepts the generation
`AdvanceGeneration` returned.

The controller's document URI is fixed, so a document replacement retires it, as
[one controller per document](EditorLanguageFeaturesGuide.md#one-controller-per-document) says.
