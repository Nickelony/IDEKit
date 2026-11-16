# Language-features guide

A host consumes the language-features binding of either a WPF
(`Nickelony.CodeKit.LanguageFeatures.Wpf`) or Avalonia
(`Nickelony.CodeKit.LanguageFeatures.Avalonia`) `Nickelony.CodeKit` editor.

Both bind the language-feature controllers and services to their engine's editor, one feature per namespace, as
[feature slices](#feature-slices) describes. Divergences are noted where real. The tier model is in the [editor binding guide](EditorBindingGuide.md), and the
shared-source rules are in the [editor sharing guide](EditorSharingGuide.md). A running version of the wiring below is
[`SampleLanguageSession`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Language/SampleLanguageSession.cs), which composes one collaborator per feature from the folder of that
feature.

## Feature slices

The package is organized into vertical feature slices, one namespace per feature folder (for example
`Completion`). Semantic tokens live in `SemanticTokens`, as they do in `LanguageFeatures`. The file tree and
the generated API reference are the inventory.

A helper stays in this package when it consumes a language-feature payload and would otherwise force the
base package to reference `LanguageFeatures` (dependency inversion). Editor-neutral, payload-free helpers
live in the base package; payload consumers live here.

`SemanticTokensColorizer` and `ISemanticTokenStyleResolver` are the clearest case - they paint
`Nickelony.CodeKit.LanguageFeatures.SemanticTokens.SemanticToken`.

Presentation has two senses here, and the names keep them apart. A `...PresentationState` is what a feature
shows now: the completion and signature help controllers expose it through a `CurrentPresentation` property, and
the hover controller deliberately does not, because the host owns the hover surface and learns every display
decision through its single display callback. A `...PresentationOptions` record is how a presenter shows the
feature: its themes, its window geometry and its own settings, which a host passes as the `presentation` argument
of the presenter.

Completion's state union is a visible list, a visible completion tooltip, or a scheduled request; a host
observes an in-flight request through the task that `RequestAsync` returns. Signature help's is a visible
popup, an in-flight request, or a scheduled request. Because the unions differ, neither controller exposes
these flags as separate pass-through properties; a host reads `CurrentPresentation`.

## From an editor to a language server

The controllers ask the contracts of `Nickelony.CodeKit.LanguageFeatures`, and `LanguageServerFeatureProvider` of
`Nickelony.Lsp.Provider` implements all of them over one language-server session. A host creates the provider for
its language and hands it to the factories as the provider of each feature:

```csharp
using Nickelony.Lsp.Lua;
using Nickelony.Lsp.Provider;

// The provider starts the server lazily, on the first document or request, so constructing it never blocks.
using var provider = new LanguageServerFeatureProvider(
    LuaLanguageServerProfileFactory.Create(),
    workspaceRootFolderPaths: [workspaceRoot],
    serverExecutablePath: luaLanguageServerPath);

provider.OpenDocument(documentUri, editor.Text);

// The provider is an ICompletionProvider, so it is the provider argument of CompletionControllerFactory.Create.
```

For C# or Visual Basic, `RoslynLanguageServerProfileFactory.Create(RoslynLanguage.CSharp)` replaces the Lua profile.
The host calls `UpdateDocument` when the text changes and `CloseDocument` when it closes the file. A host with a
document store lets a `DocumentSynchronizer` make those calls
([mirroring documents](DocumentViewsGuide.md#mirroring-documents-to-a-language-server)), and the
[consumer integration guide](ConsumerIntegration.md#construction-and-disposal) owns the lifecycle and disposal of the
provider.

## Providers that need no server

`Nickelony.CodeKit.LanguageFeatures.Controllers` answers four features from the text of a document, so a host with no
language server, or a language that has none, still completes words, folds blocks, lists an outline and marks the word
at the caret. Each provider implements the contract of its feature, so it is the `provider` argument of the controller
factory, in place of a server:

```csharp
var words = new WordCompletionProvider(new WordCompletionOptions { WordPattern = configuration.WordPattern });
var folds = new StructuralFoldingRangeProvider(configuration.CreateFoldingOptions(tabSize: 4));
var outline = new RegexDocumentSymbolProvider([functionRule], nestByIndentation: true);
var marks = new WordDocumentHighlightProvider(configuration.WordPattern);
```

- **`WordCompletionProvider` offers each word once, nearest to the caret first.** The word that is being typed is left
  out unless the text holds it elsewhere. `OtherDocuments` adds the words of the other open documents after the words
  of this one, and `MinimumWordLength` and `MaxItems` keep the list short.
- **`StructuralFoldingRangeProvider` folds by three sources in order.** The region markers come first, then the bracket pairs,
  then the indentation, and a line that starts a fold of an earlier source starts none of a later one. A closing bracket
  that starts its line stays visible. A brace on a line of its own starts the fold at that line, so a language that
  puts its opening brace there folds from the brace.
  `LanguageConfigurationFoldingExtensions.CreateFoldingOptions` takes the markers, the brackets, the comment syntax and
  the `offSide` rule from a [language configuration](EditorGuide.md#language-configuration).
- **`RegexDocumentSymbolProvider` lists a symbol for each match of a rule.** A `RegexSymbolRule` holds a pattern with
  the group `name`, and optionally `detail` and `level`. The length of `level` is the depth of the symbol, and
  `nestByIndentation` makes the indentation of the line the depth of a symbol that has no `level`. The range of a symbol
  runs to the start of the next symbol that is not deeper.
- **`WordDocumentHighlightProvider` marks whole words.** A word that the text holds once marks nothing, and every mark
  is of kind `Text`, because the text of a word does not tell a read from a write.
- **A pattern runs with its own timeout.** A pattern that runs past it ends the scan of its provider, and the answer
  holds what was found by then.
- **A language has one answerer.** A host gives a language its server or these providers and not both, because
  merging two answers would list a word, a fold or a mark twice. The
  [sample](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleServerSet.cs) picks per
  language, and replaces the providers of a document when the server of its language starts.

## Host wiring

The controllers and presenters are hook-driven: they take hooks for the host's decisions, so a host wires them to
its own editor state and themes. Host hooks are grouped in dedicated hook types - `HoverControllerHooks` and its
siblings for each controller, and `CompletionPresenterHooks` or `CodeActionMenuHooks` for a presenter - so wiring
stays declarative and new hooks can be added without growing the constructors.

The controllers and their factories take their arguments in the order of
[CONVENTIONS K2](https://github.com/Nickelony/Toolkit/blob/main/CONVENTIONS.md#composition); a neutral
controller takes the engine fact (a pointer source, a caret delegate) in place of the text area and its required
dispatcher before the options. The hover, signature help and code-action controllers take the
provider as a constructor argument, so a host does not rebuild the request in a callback; its hook builds the
request record and may veto it.

Gesture and popup-precedence policy stays in the host: "Ctrl+Space input", "F12 for go-to-definition", or
"do not show hover while another popup is open" are a few lines of host code and are deliberately not part of
the package. The Ctrl+click gesture is binding code, because it claims the press before the editor's selection
handler sees it ([definition navigation](#definition-navigation)).

The hover and signature-help presenters own the closes every popup shares, so a host decides precedence before
a show: a `BuildDecision` hook declines a hover while another popup is open, and the host calls `Dismiss` on the
signature-help controller when its own popup takes over.

### Completion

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
list is a `CompletionPopup` that `ConfigurePopup` hands to the host, and [the completion popup](#the-completion-popup)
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

### Hover and signature help

The hover and signature help controllers are neutral: `HoverControllerFactory.Create` and
`SignatureHelpControllerFactory.Create` take the text area they serve, the provider of the feature, and the
required hooks, and supply the engine facts (the pointer source and the caret) and the dispatcher. The hooks
carry only the host's decisions, and a binding's `HoverPresenter` and `SignatureHelpPresenter` show the answers
in a popup whose content the host builds, such as rendered Markdown:

```csharp
using var hoverPopup = new HoverPresenter(editor.TextArea, (hover, diagnostic) => RenderHover(hover, diagnostic));

using HoverController hover = HoverControllerFactory.Create(
    editor.TextArea,
    hoverProvider,
    new HoverControllerHooks
    {
        BuildRequest = offset => new HoverRequest(documentUri, editor.Text, offset),
        ShowHover = hoverPopup.Show
    });

using var signaturePopup = new SignatureHelpPresenter(editor.TextArea, information => RenderSignature(information));

using var signatures = SignatureHelpControllerFactory.Create(
    editor.TextArea,
    signatureHelpProvider,
    signaturePopup,
    buildRequest: (offset, context) => new SignatureHelpRequest(documentUri, editor.Text, offset, context));
```

The two popups share one frame, the lookless `FeaturePopupChrome`, whose look is a set of keys in
`LanguageFeaturesResourceKeys`: a host overrides `FeaturePopupChromeMaxWidth` for a wider popup, and a switch of the
theme variant restyles an open popup. `HoverPresentationOptions` holds the behavior (`KeepOpenOverPopup` and
`AnchorAtPointer`) and the text of the quick-fix row (`QuickFixLabel`). The [theming guide](ThemingGuide.md) says how a host includes and overrides the theme.
`CompletionPresenter` and `CodeActionPresenter` take a `presentation` argument with their own bag, and the keys of
`LanguageFeaturesResourceKeys` restyle them. The options that time or steer requests stay in the
options records of `Nickelony.CodeKit.LanguageFeatures.Controllers`.

A diagnostic in the popup can offer its quick fixes. Pass `HoverQuickFixHooks` as the `quickFixes` argument of
`HoverPresenter`: once the popup showed, the presenter asks `HasQuickFixesAsync` whether the diagnostic has any, and
adds a row below the content that reads `HoverPresentationOptions.QuickFixLabel` (`Quick Fix...` by default) when the
answer is `true`, so the hover never waits for the provider. Activating the row closes the popup and calls
`OpenQuickFixes` with the position the popup had. A popup without a diagnostic, a diagnostic without quick fixes and a
hook that throws show no row. The [quick fixes of a diagnostic](#quick-fixes-of-a-diagnostic) section shows the
controller and the menu that answer both hooks.

The presenters own the details every host gets wrong:

- The hover popup anchors at the start of the hover's range, else at the start of the diagnostic's range, else at
  the offset the controller targets, and the signature popup anchors at the offset of its request.
- The anchor follows an edit before it and the view's scrolling, and an Avalonia popup whose line scrolls out of
  view stays against the nearest edge of the text area.
- `HoverPresentationOptions.KeepOpenOverPopup` lets the pointer move onto the hover popup to select its text or
  follow a link in it: a hide that arrives while the pointer crosses waits a short grace, every decision that arrives
  while the pointer is over the popup leaves it as it is, and it closes once the pointer has left both the popup and
  the text. `HoverPresentationOptions.AnchorAtPointer` opens the popup under the pointer instead of under the
  hovered range, and the popup then stays where it opened when the view scrolls. Both default to `false`.
- A popup closes on Esc, when the text area loses keyboard focus, when its window deactivates and when the text
  area replaces its document, and a show while the window is inactive shows nothing.
- Any change of the text, typed, deleted, pasted or applied from another view, closes the hover popup and leaves
  the signature popup open.
- A WPF text area that no WPF `Window` owns, such as one in an `ElementHost`, follows the activation of the Win32
  top-level window that hosts it. An Avalonia text area inside a popup follows the window that hosts the popup.
- The popup takes the text area as its logical parent, so a code block of the content renders on Avalonia.
- The presenter overload of `SignatureHelpControllerFactory.Create` follows the caret: while the popup is open, a
  caret move schedules a `ContentChange` retrigger, whose `null` answer dismisses the popup, and a move before the
  offset that opened the popup dismisses it at once. `SignatureHelpPresenter.Hide` dismisses that controller too.
- Without a `ContextVersionProvider`, a controller from `HoverControllerFactory` counts the document's changes, so
  typed text discards the hover in flight.
- A `null` provider makes a controller that shows the diagnostic of `BuildDecision` under the pointer and never asks
  for hover content, so a host that only marks diagnostics writes no provider and no `BuildRequest` hook.

A host with a popup of its own passes its own `ShowHover`, and `SignatureHelpControllerHooks` to the other
`SignatureHelpControllerFactory.Create` overload; `ShowSignatureHelp` receives the answer and the offset of its
request.

Neither neutral controller decides when to ask. The pointer source of `HoverControllerFactory` asks the hover
controller once the pointer rests for `HoverPointerOptions.RestDelay`, and asks again at once when the pointer
leaves the text area, which hides the popup. A host with its own hover-intent policy sets the delay to `null`
and calls `hover.RequestAsync()` itself.

The controller asks its `IHoverPointerSource` for the document offset under the pointer when a request starts and
again when a result is about to be shown. The source maps the tracked position on every read, so a result for a
pointer that left or moved to another offset is discarded. A request while the source reports no offset - the
pointer left, has not moved since the source was created, or rests in the blank space past the end of a row -
requests nothing and hides the popup.

A host with a pen, touch, or synthetic pointer implements `IHoverPointerSource` over its own input and passes it
to the `HoverController` constructor with an `IUiDispatcher`.

Signature help opens on [typing triggers](#typing-triggers) through the presenter overload. A host on the hooks
overload forwards each typed character to `signatures.HandleCharacterTyped(typed)` after its input applied, and the
controller applies the trigger and retrigger characters of an `ISignatureHelpTriggerCharacters` provider; a host with
its own typing rules calls `signatures.RequestAsync(offset)` or `signatures.ScheduleRequest()` instead.

`BuildRequest` returns `null` to veto a request, which concludes the evaluation like a provider with nothing to
show. `ShowHover` receives `null` for both content arguments when the host should hide its popup, so one
callback shows and hides. Without a `BuildDecision` hook, the controller requests hover at the offset under the
pointer and shows the content; a host supplies the hook to show the diagnostic there too, or to decline a hover.
`HoverDecision.ForOffset(offset, diagnostic)` builds the usual answer, which asks the provider at the offset and
shows the diagnostic with the hover content, or alone when the provider has none.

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
[one controller per document](#one-controller-per-document) says.

## One controller per document

A controller serves the one document whose URI it carries, so a host recreates it on a document replacement or a
move. Each request carries the editor's current text under that URI, so a controller that kept working
after a replacement would hand the provider one document's text under another document's URI.

- `CompletionController` closes its popup, cancels its scheduled and in-flight requests, and requests nothing
  more once the text area replaces its document.
- A controller from `DiagnosticsControllerFactory` clears its underlines, cancels its pulls, and pulls and shows
  nothing more, pushes included. A host with its own editor calls `DiagnosticsController.HandleDocumentReplaced`.
- A controller from `FoldingControllerFactory` removes its folds and its margin, cancels its request, and asks nothing
  more. A host with its own editor calls `FoldingController.HandleDocumentReplaced`.
- A controller from `SemanticTokensControllerFactory` clears its tokens, stops listening to the source and removes its
  colorizer.
- The click navigation that `AttachPointerNavigation` attaches claims no click after a replacement, so a click there is
  a plain click.
- The hover, signature-help and code-action controllers take the URI from the host's `BuildRequest`
  hook, so a host whose hook captures one recreates them with the others.

## Request coordination semantics

The XML documentation of `HoverController`, `CompletionController`, and
`SignatureHelpController` is the normative contract for request coordination; this section is an
orientation, not the contract.

- `HoverController` - `CancelInFlightRequest` cancels the in-flight request, `InvalidateRequests`
  rejects outstanding results without canceling it, and the optional `ContextVersionProvider` value is
  captured before a request.
- `CompletionController` - the latest request wins: `RequestAsync` cancels the in-flight request and
  rejects its result.
  - `CancelInFlightRequest` cancels the provider token without invalidating the request.
  - `InvalidateRequests` rejects results without canceling.
  - The optional `ContextVersionProvider` value is captured when `RequestAsync` starts, and a decision that
    arrives after the value changed is discarded.
  - `CancelScheduledRequest` cancels only the debounced scheduled request.
  - A superseded tooltip description resolve of `CompletionPresenter` is canceled through the token passed to
    `ResolveDescriptionAsync`.
- `SignatureHelpController` - the latest request wins: starting a request cancels the in-flight one,
  and a superseded response is never applied.
  - `CancelScheduledRequest` clears the scheduled request.
  - `CancelInFlightRequest` cancels the provider token.
  - `InvalidateRequests` rejects results without canceling.
  - `Dismiss` does each of those, then invokes the host dismiss callback.
  - `RequestAsync` reports `true` when it published a presentation, and `false` when the request was
    superseded, canceled, dismissed, or failed.
  - `SignatureHelpControllerOptions` configures navigation and timing.

Each controller owns one internal request lifetime over `LatestRequestGate` of `Nickelony.Toolkit.AsyncCoordination`. The
gate cancels the superseded request's token and rejects its result, so a provider that ignores
cancellation cannot publish a canceled decision. A request that starts after disposal calls no provider,
and disposal cancels the request in flight without superseding it.

Provider failures follow one convention across the controllers. A failure of a provider call or a host
hook inside a controller-owned pipeline is contained, logged through the controller's logger, and the
operation reports its not-applied result. Timer, dispatcher, and event-handler callers therefore never
observe provider exceptions. On a contained failure, completion's `RequestAsync` reports `false`, hover
falls back to its diagnostic or hides its popup, and signature help's `RequestAsync` reports
`false` while the popup keeps its previous presentation.

After disposal, the controllers return safe defaults instead of throwing, because the editor can still raise
their callbacks during teardown; only argument validation throws.

Each debounce default lives on an options record: `RequestDebounceDelay` of `CompletionControllerOptions`,
`SignatureHelpControllerOptions` and `CodeActionControllerOptions`, and `CompletionPresentationOptions.TooltipResolveDelay`
for the tooltip, which the presenter debounces. The hover delay is
`HoverPointerOptions.RestDelay` of `Nickelony.CodeKit.LanguageFeatures.Controllers.Hover`, because the binding's
pointer source decides when the pointer rests, and the hover controller has no options record.

## The completion popup

The completion list is shown in a `CompletionPopup`, a popup that stays open when the user clicks elsewhere. The
rules below close it, each applied by the owner the table names. The popup refuses the keyboard focus, so the text
area keeps it, and the mouse wheel over the editor scrolls the list. `ConfigurePopup` hands the host the popup, and
its `CompletionList` carries the font, the item template and the other list settings
(`popup.CompletionList.FontSize = editor.FontSize`). A popup closes once and is never shown again.

The popup sits below the line that holds the start of the replaced text, with its left edge at that start, and above
the line when it does not fit below. It places itself again when the editor scrolls, and closes when the line leaves
the view. The bindings differ where the engines do:

| | WPF | Avalonia |
| --- | --- | --- |
| Host | A `Popup` window of its own, which the popup places itself against the work area of the monitor that holds the line, so a window on a second monitor, at any scaling, is placed against its own monitor | A `Popup` that Avalonia shows as a window of its own, which flips and slides inside the work area of the screen, so the popup can leave the editor's window. Where the platform has only overlays, such as a single-view lifetime, the popup sits in the overlay layer of the editor's window and never leaves it |
| Font | The system message font, so a host that wants the editor's font sets it in `ConfigurePopup` | The font of the application, which a host sets in `ConfigurePopup` the same way |
| Window moves | The popup places itself again, and checks its line again when the window resizes | The popup moves with its window, and checks its line again when the window resizes |

While the popup is open, the text area offers each preview key press to its list before any command binding runs:

- Up, Down, Page Up, Page Down, Home and End move the selection, and Enter and Tab insert the selected item.
- Esc closes the popup.
- Every other key, typed characters and Backspace included, reaches the editor, and the caret it moves filters the
  list by the text between the start of the range and the caret.

A click on an item selects it and a double click inserts it, in every binding. Setting
`CompletionPresentationOptions.AcceptOnSingleClick` makes a single click insert it instead.

The commit characters of the selected item insert it as the character is typed, through the policy that
`CompletionPresentationOptions.AcceptOnCommitCharacters` turns on.

The popup closes by these rules:

| Rule | Owner |
| --- | --- |
| Esc, or the text area popping its stack of input handlers, as it does when the host sets another active input handler | `CompletionPopupInputHandler` |
| The caret leaves the range from the start offset to the end offset | `CompletionPopupSession` |
| A removal ends where the range starts, such as Backspace after the character that opened completion | `CompletionPopupSession` |
| The text area replaces its document; the controller dismisses the presenter for the same event | `CompletionPopupSession` |
| The text area loses the keyboard focus, or its window deactivates or minimizes, checked after the pending input | `CompletionPopupSession` |
| The text area unloads, or the line scrolls out of view | `CompletionPopupSession` |
| An item is inserted by Enter, Tab, a click or a commit character; the popup closes before the item completes | `CompletionPopup` |
| The filtered list is empty and `DismissWhenEmpty` is on | `CompletionPresenter` |

A close by any rule except the empty list ends the completion session: the presenter invalidates the controller's
requests, so the answer of a request in flight does not reopen the popup.

## Completion popup sizing and tooltips

The completion popup sizes to its items under its own item template, font and chrome, and the
`CompletionPopupOptions` of the presentation set the limits. The font is the one the list carries when the presenter
measures it, and a host sets it in `ConfigurePopup`. On WPF the list carries the system message font, not the font of
the editor, so the first open measures the font that the open popup draws:

- The presenter lays the items out in a probe list that copies the item template, the item container style,
  the font, the border and the scroll bar rules of the popup's list, so each of them is part of the width.
- `MinWidth` and `MaxWidth` clamp the measured width, both including the popup chrome; the presenter
  constructor rejects a presentation whose `MaxWidth` is smaller than `MinWidth`.
- `MaxHeight` caps the content-driven height and decides whether the list needs a scroll bar.
- The probe holds a bounded number of items, the ones with the longest display text, because a list lays out
  a template instance for each item it shows.
- A list at or below the bound is measured whole, so the cost of an open or a refresh does not grow with the
  length of the list.
- The display text of an item is its displayed content, and a host whose template shows more, such as a detail
  beside the label, supplies `GetDisplayInfo` so that those items are among the measured ones.

All numeric options are validated. The popup frame takes its colors and border from the keys of
`LanguageFeaturesResourceKeys` that start with `CompletionPresenterPopup`, so a switch of the theme variant restyles an
open popup and a host overrides a key to change the frame. `ConfigurePopup`
runs before the presenter sizes the popup - on every open and on every in-place refresh - so an item
template, a font or a border that the hook sets reaches the width, and a host that needs an exact width sets
`MinWidth` and `MaxWidth` to it. On Avalonia the probe sits in the overlay layer of the editor's visual root
for the duration of the measurement, because a list lays out its items only while it is attached.

The presenter owns the tooltip of the popup (see [the completion tooltip](#the-completion-tooltip)). Its
resolve debouncer is created at construction and each selection change arms it, so `ResolveDescriptionAsync`
descriptions work even when nothing schedules a request. A selection change shows the description of the selected
item at once, without waiting for the debounce. String descriptions render in a wrapping `TextBlock`, and null
descriptions keep the tooltip hidden.

Without a `ResolveDescriptionAsync` hook, the tooltip resolves the selected item of the default
`CompletionItemAdapter` itself, so the documentation that a language server sends with `completionItem/resolve`
reaches the tooltip with no host code:

- The resolve runs once the debounce settles, so it covers the selected item only, and it calls the item's own
  resolve callback. An item without a callback, and an item of a host's own completion data, resolve nothing.
- Each item resolves at most once per list, and its commit shares the result: reselecting it shows the kept result and
  sends no second request. A failed or canceled resolve is not kept, so the next selection asks again.
- The resolved item's Documentation replaces what the tooltip shows, by its kind. A resolved item without
  documentation leaves the shown description in place.
- A failed resolve leaves the shown description in place and is logged as the tooltip's other failures are; a resolve
  that a newer selection canceled is not.
- A set hook wins, and the item's callback then never runs.

A Markdown documentation renders through the host's Markdown renderer, as a hover does, because the binding
references no renderer:

```csharp
// markdownTheme is host code; MarkdownRenderer is the binding's Markdown renderer.
var hooks = new CompletionPresenterHooks
{
    BuildMarkdownContent = markdown => MarkdownRenderer.CreateContent(markdown, markdownTheme)
};
```

- The default adapter's `Description` stays the Markdown text, and the tooltip reads the documentation with
  its kind beside it. The returned element replaces the editor's text in the same selection change, so the raw
  Markdown is never drawn.
- A documentation of the plain-text kind, an item that is not a `CompletionItemAdapter`, and a tooltip without the
  hook show their text in the wrapping `TextBlock`. So does a Markdown documentation whose builder returns `null` or throws,
  and the failure is logged.
- A resolved documentation follows the same rule by its kind, whether the item resolved itself or a
  `ResolveDescriptionAsync` result is a `MarkupContent`, so a host resolver returns the resolved item's `Documentation`.
- The element is built once per documentation: the selection change builds it, and the debounced pass and the
  resolved result reuse it while the documentation is the same, until the popup closes.
- `CurrentPresentation.TooltipContent` reports what the tooltip was given: the `MarkupContent` of a Markdown
  documentation while the hook is set, a `MarkupContent` that a host resolver returned, and the item's text
  otherwise.

The tooltip is placed by `CompletionPresentationOptions.TooltipPlacement` and `TooltipHorizontalOffset`, which apply
unconditionally to the item list the tooltip is anchored to. Its colors, border and padding are the keys of
`LanguageFeaturesResourceKeys` that start with `CompletionPresenterTooltip`.

`ConfigureTooltip` runs after the placement, so a host can make a final change to the tooltip. It runs
only when a popup opens, not when an open popup refreshes in place.

After an open, the best-matching item is selected. A preselected item (LSP's `preselect`) that survived
filtering wins and is scrolled into view, because the engine's selected-item setter does not scroll. The
flag is read through `ICompletionPreselection`, which the default adapter implements.

`PopupClosed` on the presenter's `PopupPresenter` is raised exactly once per shown popup, whether
it closes through `Close`, `Dispose`, or being replaced by a popup for a new range.

## Completion requests and decisions

Create the presenter and then the controller on the editor thread, and let the `using` declarations dispose them
in reverse order at the end of the scope. A decision the host computes outside a request is applied with
`CompletionPresenter.ApplyDirective`.

```csharp
// Also import the binding's Completion namespace.
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;

using var completion = new CompletionPresenter(editor.TextArea, CompletionPresentationOptions.Default);

using CompletionController controller = CompletionControllerFactory.Create(
    editor.TextArea,
    documentUri: DocumentUri.FromLocalPath("C:/scripts/main.lua"),
    provider,
    completion);

// RequestAsync asks the provider at the caret, applies the decision, and reports whether a popup opened.
bool applied = await controller.RequestAsync();
```

`RequestAsync` starts the request as the latest one with a snapshot of the document and the caret, and the
kernel computes the `CompletionSessionDirective` from the provider's items and the word before the caret. A
superseded or canceled result is discarded, and so is a result that arrives after the `ContextVersionProvider`
value changed. A result that arrives after typing follows the
[late-answer rule](#answers-that-arrive-after-typing).

It applies the decision on the editor thread through the dispatcher, even when the continuation already runs
there.

Cancellation and provider or callback failure are contained and report `false` rather than throwing, and a
failure is also logged.

A host that runs its own request steps, such as extra provider round trips or several sources, puts them in
its `ICompletionProvider`, which receives the request's token, or passes a kernel with its own
`CompletionWordLocator` and `CompletionItemFilter`. A failed request leaves an open popup as it is. An answer
without items closes it, because a popup that keeps the items of an earlier position commits the wrong text; set
`CompletionControllerOptions.ClosesOnEmptyAnswer` to `false` to keep the popup. An answer whose items the word
filtered out leaves the popup as it is under either setting, unless the presenter does not filter its list
(`FiltersList` is `false`), because that list would keep items that no longer match the word. A close that
`CompletionPresenter` performs while it applies an answer, such as opening, replacing or emptying the popup, keeps a
request that newer typing scheduled, so a server that truncates its list is asked again for the word typed since; a
close by the user, and `CompletionPresenter.Dismiss`, cancel that request.

`ApplyDirective` maps the decision's items through the `CompletionItemFactory` hook when it is set, and
through the built-in `CompletionItemAdapter` otherwise, so plain label/description/insert-text items
need no host mapper. A host that already holds shared `CompletionItem` instances wraps them with
`CompletionSessionDirective.Open(items, replacementRange)` and calls `ApplyDirective`.

`ApplyDirective` throws `InvalidOperationException` when the factory returns `null` for an item, so a
host maps only shapes it can present.

An empty item list reports `false` without mapping anything. A `NoMatches` decision, whose `AllItemsFilteredOut` is
`true`, reports `false`: the current word filtered every candidate out and the user is still typing, so the
popup stays as it is, unless the presenter does not filter its list (`FiltersList` is `false`), which the decision
closes.

The decision's item set is the shared session kernel's answer for the typed word. The engine's list
re-filters and ranks the same collection for display. The default adapter exposes the item's `FilterText`
as the engine's filter key, so both matchers read the same text.

The split is deliberate - the kernel owns session decisions and the engine owns list presentation -
which is why both filters must agree on the same key.

## Answers that arrive after typing

A provider can answer after the user typed on: a trigger character requests at once, and the letters typed
right after it arrive before the server answers. `RequestAsync` therefore compares the answer's word with the word
at the caret when the answer arrives, using the kernel's `CompletionWordLocator`, as VS Code does:

- **The answer stays valid** while the word at the caret starts where the answer's word started, reaches at least
  as far as it did, still begins with its text, and follows the same text on its line.
- **It then opens on the word as it stands now**: the popup spans the text typed since the request, and the
  kernel filters the answer's items by that word again with its configured filter, so the list holds the items
  that match it, whichever filter the engine applies. An answer that no item matches any more is a `NoMatches`
  decision.
- **For example,** an answer for `string.` with `re` typed after it opens the items that match `re`, and with the
  caret moved back between `r` and `e` it opens those that match `r`.
- **Any other change discards the answer.** A space or a line terminator after the word, a move to another word,
  a move back into the word the answer was computed for, and an edit before the word fail the test. An edit before
  the word on its line fails it even when it keeps the length of the text, so `a.fo` replaced by `b.fo` discards
  the answer for `a.fo`.
  `RequestAsync` reports `false` and leaves an open popup alone.
- **A commit replaces the typed text too.** When an item's range ends before the caret, the commit replaces from the
  range start up to the caret and never past the live completion segment's end, so `string.` plus `re` and the
  item `rep` commit `string.rep`.
- **The insert range of an `InsertReplaceEdit` keeps the text after the caret** when the segment spans the whole
  word. A range that reaches the caret or passes it is used as is.

`ApplyDirective` applies the decision it is given and checks none of this, so a host that applies its own
decisions discards a stale one itself.

### Carrying edits through the typing

`FormattingService.FormatDocumentAsync` reports a document that changed while the provider worked as `Stale`. A
host that passes an `EditorChangeTracker` of the editor lets the answer's edits move through the typing instead:

```csharp
using var changeTracker = new EditorChangeTracker(editor.GetCodeEditor());

FormattingOutcome outcome = await formatting.FormatDocumentAsync(editor.GetCodeEditor(), provider, documentUri, options, changeTracker: changeTracker);
```

The tracker records each change of the document in an engine-free `ChangeTracker` of `Nickelony.CodeKit.Text`, and
`ChangeTracker.TryMap` moves a prepared batch from the version a request captured to the text now:

- **An edit moves** with a change before it, so a formatting answer for line 10 still lands on line 10's text after a
  line is typed above.
- **Text typed at either end of an edit stays outside it**, so the edit keeps replacing the same text. Text typed at
  the offset of an empty edit moves the edit after the typed text.
- **A change that overlaps the replaced text refuses the whole batch**, and the outcome is `Stale` as without a tracker.
- **A document the editor swaps resets the tracker**, so every earlier version is refused.

A mapped edit replaces the same text, but its surroundings changed, so an answer that depends on them, such as a
rename, keeps the refusal. The service therefore maps only where a host opts in, and it refuses a moved edit whose
replaced text differs from the text it replaced in the request. The check compares text only, and formatting edits mostly
replace whitespace that recurs everywhere, so a tracker that missed a change can still move an edit onto other whitespace.
A long-lived tracker grows with every change until `ChangeTracker.Discard` forgets the versions no request can still ask for.

## Refreshing an open popup

`OpenOrRefresh(items, replacementRange)` takes the range the chosen item replaces; the shared
`CompletionSessionDirective` type carries the same range on every decision that has items, so
`ApplyDirective` never receives a partially populated decision.

When a popup is open and the requested range starts where the open popup starts, the popup
is refreshed in place. Its end offset and item list are updated, and the list is re-filtered for the new
query, even when the query did not change, including the empty query. The initial selection is
re-established, with no close/reopen flash and no second `PopupClosed` report.

Offsets beyond the document end are clamped.

A refreshed popup whose filtered list is empty closes itself when the popup option `DismissWhenEmpty` is enabled; the
call still reports `true`, because the refresh was applied.

A different start offset starts a new session: the old popup closes (reporting the closure) and a new
one opens for the new range.

- A `null` entry in the item collection is dropped, because a `null` item would throw inside the list's filtering and
  rendering.
- An empty collection reports `false` without opening or refreshing a popup, and so does a text area without a
  document, because the replacement range cannot be anchored.
- After an open, the initial selection is established on the dispatcher at `ContextIdle` priority, and a refresh
  re-selects synchronously as part of its re-filtering.
- A preselected item that survived the filtering wins over the best match and is scrolled into view.

## The completion tooltip

The `CompletionPopup` creates the tooltip that shows the documentation of the selected item and exposes it as
`Tooltip`. The popup styles the tooltip by key on WPF and by a style class on Avalonia, and the presenter is its only
writer: it places the tooltip, shows a description when the selection changes, and replaces it with the resolved
documentation when the debounce settles. The tooltip closes with the popup. On Avalonia the tooltip is a `ToolTip`
control in a popup of its own, placed against the list: a window of its own, nested in the popup window of the
list, or an overlay popup where the list sits in the overlay layer. When there is no room on that side of the list,
the engine places the tooltip on the other side.

## Semantic tokens

`SemanticTokensColorizer` applies the styles that an `ISemanticTokenStyleResolver` gives semantic tokens while the text
view renders. The host adds it to the text view's line transformers and removes it before the view is torn down, for
example when the editor is closed or the view is replaced, because the colorizer registers no event handlers.

A host that colors the tokens of a source creates the whole wiring with `SemanticTokensControllerFactory.Create`, which
adds a colorizer to the text area's view and subscribes it to the tokens that an `ISemanticTokensSource` publishes for one
document URI. The first delivery carries the tokens the source already holds, so a second editor of an open document is
colored at once. Disposing the `SemanticTokensController` clears the tokens, unsubscribes and removes the colorizer, and a
text area that replaces its document retires the controller the same way, so a host creates a new one for the new
document. After a theme change, a host redraws the text view.

`SemanticTokensControllerOptions` holds the behaviors a host opts into. `Changes` takes the `ChangeTracker` of the
editor's text (`EditorChangeTracker.Tracker`) and carries a set that was computed for earlier text through the typing
since, and `ChangesVersionOf` translates the number a source gives a text into a version of that tracker.
`RequestRangeAsync` asks the source for the lines on show before the source refreshes the whole document.

- **A push redraws only the lines whose tokens changed.** `ApplyTokens` compares the pushed set with the one on show,
  token by token in paint order, and redraws the lines of each token that only one set has or that the sets give another
  type or other modifiers. A push that changes nothing redraws nothing and returns `false`, and a push that differs in
  more than a few hundred places redraws the one span that holds them. `ApplyTokens` and `ClearTokens` verify the
  caller's access and throw `InvalidOperationException` off the UI thread.
- **Styles come from the resolver each time a line is drawn**, so a resolver that answers from the current theme needs
  no rebuild, and the host only redraws the text view. The resolver runs on the UI thread during the render pass, so it
  returns quickly and does not throw.
- **The tokens on show follow the edits made after a push.** A `SemanticTokenSet` applies the changes of the document
  one at a time.
  - A change before a token moves it, and a change after it leaves it.
  - A deletion inside a token shrinks it, and word characters (letters, digits and underscores) typed inside it or at
    its end extend it.
  - Text typed at its start moves it after the typed text, and other text typed at its end leaves it.
  - A change that crosses a boundary of a token, replaces the token or splits it with other text drops the token until
    the next push.
  - A document replaced in the view shows no styling until the next push.
- **A late set is carried through the typing since.** A source states the number that names the text the set describes,
  or none for a text without a number. The controller moves the set through the
  changes recorded since that text, with the rules above, so the colors land on the right text while the person types
  against a slow server.
  - The number is the `ChangeTracker.Version` of the text, unless `ChangesVersionOf` maps it. A source of the host's own,
    such as the sample's in-process tokenizer, is handed that version with the text it tokenizes.
  - A language-server provider states the `documentVersion` that the host gave `OpenDocument`,
    `UpdateDocument` or `RenameDocument` with the text the server computed the set for, also when the host has published
    newer text since. A document store numbers the texts it publishes, and an edit that the server answers states that
    number for the applier to compare, so the number cannot be the tracker version. The host records the tracker version
    beside each number it hands the provider, while the editor still shows that text, and gives `ChangesVersionOf` the
    lookup. A number the lookup does not know drops the set.
  - A set without a version, or sent to a controller without `Changes`, applies as the text is when it arrives. A text the
    host stated no version for, and a version below zero, state none.
  - A set whose version the tracker does not hold, or that more than `MaxCarriedChanges` changes outdate, is dropped, and the
    tokens on show stay until a fresh set arrives.
  - The tracker keeps every change until the host discards it with `Discard`.
- **The lines on show are asked for first.** Once the text and the viewport stay unchanged for `RangeSettleDelay`, and once
  after the controller is created, `RequestRangeAsync` receives the range of the lines on show. A redraw that shows the same
  lines of the same text, such as the one a pushed set causes, asks for nothing. The answer reaches the controller through
  the source, as the answer for the whole document does, so the whole document replaces what the range colored. A request
  that the next one supersedes is canceled, and a request that fails is logged and keeps the tokens on show.
- **A token is drawn on every line it spans**, clipped to each line.
- **Tokens on one line are applied in ascending order** of start offset, then length, then position in the pushed set, so
  where two tokens overlap, the later one is applied over the earlier one.
- **`ApplyTokens` copies the collection**, and the offsets of the pushed set address the text as it is when the call runs.

## Diagnostics

`DiagnosticsControllerFactory.Create` underlines the diagnostics of one document. It installs a
`DiagnosticsRenderer` in the text view, asks an `IDiagnosticsProvider` once the edits settle, and shows what an
`IDiagnosticsSource` pushes, such as the diagnostics of a language server. Disposing the controller removes the
renderer, whose colors are theme keys (see the [editor usage guide](EditorUsageGuide.md#theming-the-visuals)).

```csharp
using DiagnosticsController diagnostics = DiagnosticsControllerFactory.Create(
    editor.TextArea,
    documentUri,
    provider: null,
    source: languageServerProvider);

// The diagnostic under the pointer, found where its text is now.
Diagnostic? diagnostic = diagnostics.FindAt(offset);
```

- The underlines follow the edits made after a set arrived: a line typed above an error moves its underline at
  once, and a deletion over the faulty word removes it before the producer answers.
- The newest delivery wins. A pushed set replaces the shown one, and so does the answer of a pull, unless an edit
  or a push came after the pull started.
- A pushed set is shown at the offsets it carries, in the text as it is now: the controller does not map it through
  the edits made since its producer read the text.
- A source therefore delivers only a set for the text that the host last reported, as the
  [`IDiagnosticsSource` contract](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures/Diagnostics/IDiagnosticsSource.cs)
  says. `ProjectDiagnosticsSource` drops the result of an analysis that a later change superseded, and the
  language-server provider drops a payload that names another document version than the one it tracks.
- `CurrentVersion` names the version of the text that `Current` was computed for, which is the number the host
  gave that text, so a host that tells an agent which text its diagnostics describe reports it and not the
  version of its store at the delivery. The language-server provider states it, `ProjectDiagnosticsSource` and
  the answer of a pull state none, and the controller then answers `null`.
- A set reaches the controller one dispatcher turn after its source raised it, so an edit handled in between shows
  the set shifted until the next set replaces it.
- Every edit restarts `DiagnosticsControllerOptions.SettleDelay` and cancels the pull in flight, so typing pulls
  once, after the last keystroke.
- `Current` holds the ranges the producer reported, while `FindAt` and `TryGetShownRange` answer where each
  diagnostic is shown now.
- `FindAt` serves the diagnostic of a `HoverDecision`, so the hover anchors at the moved text, and a problems list
  reads each row's range through `TryGetShownRange` when `Changed` is raised or the text changes.
- A controller needs a provider, a source, or both.
- A diagnostic tagged `Unnecessary` fades its text and one tagged `Deprecated` strikes it through, drawn by the
  `DiagnosticTagColorizer` that the factory adds to the text view. The fade scales the opacity of the foreground the text
  already has by the `EditorResourceKeys.DiagnosticTagColorizerUnnecessaryOpacity` resource, which defaults to `0.5`, and
  the strike takes the `EditorResourceKeys.DiagnosticTagColorizerDeprecatedStrikeBrush` resource, or the color of the
  text when no resource defines it. A host overrides a key in the resources of the editor or of an ancestor.
- The colorizer moves itself behind the other line transformers of the view each time it gets a set, because a
  transformer that runs later sets the foreground again, and text that two diagnostics tag alike fades once.
- Build the hover of a diagnostic with `DiagnosticHoverOperations.BuildMarkdown`: the severity and the message, the
  source and the code as a link when `Diagnostic.CodeLink` is set, and one link for each related place. The renderer
  lists the scheme `DiagnosticHoverOperations.RelatedInformationScheme` as openable and hands each click to its
  `OpenHyperlink` callback, which reads the link with `TryGetRelatedInformation` and calls
  `CodeEditor.NavigateToRelatedInformation`. The editor selects a place in its own document, and the host opens a place
  in another document through the callback.

## Folding

`FoldingControllerFactory.Create` folds one document. It installs the editor's own folding manager, replaces the
margin that manager adds with a `FoldingChevronMargin`, asks an `IFoldingRangeProvider` for the foldable regions
once the edits settle, and shows them as folds. Disposing the controller uninstalls the manager and removes the
margin. A language server's provider answers from `textDocument/foldingRange`, and a host without a server
implements the contract over its own parser, as the sample's `MarkdownHeadingFoldingProvider` does for the headings
of a Markdown file.

```csharp
using FoldingController folding = FoldingControllerFactory.Create(
    editor.TextArea,
    documentUri,
    provider: languageServerProvider,
    configureMargin: margin => margin.ChevronPen = themeChevronPen);
```

- The controller asks once on the dispatcher turn after its creation. Every edit restarts
  `FoldingControllerOptions.SettleDelay` and drops the answer in flight, so typing asks once, after the last
  keystroke.
- A `FoldingRange` names lines, and the controller maps them onto the offsets of the text it sent. A fold starts at
  the end of the first line of the range, so that line stays visible, and ends at the end of its last line.
- A range that starts past the last line is dropped, and one that ends past it is clamped to it. A range with no
  line left to hide is dropped.
- The folds come in start order. A range that starts on the line of an earlier one is dropped, and the first one in
  the provider's order stays. A range that starts inside another range and ends after it is dropped too, because the
  margin shows one chevron per line and nests folds only fully.
- The margin fades in a chevron on the first line of each fold while the pointer rests anywhere on the gutter,
  and a collapsed fold keeps its chevron so it can be expanded. A fold that starts above or below the view draws
  no chevron. [The folding margin](EditorUsageGuide.md#folding-margin) describes how to change the fade.
- The shown folds follow the edits made after an answer arrived, because the manager anchors them to the document. A
  fold that the user collapsed stays collapsed when the next answer holds a fold that starts at the same offset, and
  a fold that the next answer omits is removed. An empty answer removes every fold.
- An answer that arrives after an edit is dropped, so the shown folds stay until the answer to the newest text
  arrives. A provider that has no answer returns `null`, and so does the language server's provider when its request
  times out, is rejected or is cut off by a restart, when the server lacks folding support, and when the server
  answers `null`, so the shown folds stay. A request that throws keeps them too and logs the failure.
- The controller asks again only after an edit. It does not watch the server, so after a restart the shown folds stay
  until the next edit refreshes them, and a host that wants them refreshed sooner calls `HandleTextChanged`.
- `CollapsedText` becomes the title of the fold, and a range without one shows the editor's own placeholder. The
  margin treats every `FoldingRangeKind` alike; a host with a surface of its own reads `FoldPlan.Kind` through
  `FoldingControllerHooks.ShowFolds`.
- Fold all and unfold all belong to the editor's folding manager: read it with
  `textArea.GetService(typeof(FoldingManager))` and set `IsFolded` on each of its `AllFoldings`.
- A text area holds one folding manager, so `Create` throws `InvalidOperationException` when it has one already.
- A host with its own editor drives `FoldingController` directly: it supplies the text and the folds' display
  through `FoldingControllerHooks` and reports each edit through `HandleTextChanged`.

## Document highlights

`DocumentHighlightControllerFactory.Create` marks the occurrences of the symbol at the caret. It asks an
`IDocumentHighlightProvider` once the caret rests and draws the answer as background rectangles behind the text. A
language server's provider answers from `textDocument/documentHighlight`. Disposing the controller removes the renderer.

```csharp
using DocumentHighlightController highlights = DocumentHighlightControllerFactory.Create(
    editor.TextArea,
    documentUri,
    provider: languageServerProvider,
    configureRenderer: renderer => renderer.WriteBrush = themeWriteBrush);
```

- The controller asks once on the dispatcher turn after its creation. Every caret move and every edit restarts
  `DocumentHighlightControllerOptions.SettleDelay` and drops the answer in flight, so a caret that travels asks once,
  where it stops.
- A caret move keeps the shown marks while the caret stays inside one of them, and removes them at once when it
  leaves every one. An edit removes them at once, because their ranges address text that is gone.
- An answer that arrives after a move or an edit is dropped. A request that throws keeps the shown marks and logs the
  failure, and an empty answer removes them.
- A `DocumentHighlight` carries a `TextRange` of the text of the request. An empty range, and one outside the text, is
  left out of the shown marks.
- `DocumentHighlightRenderer` fills a `Read` occurrence with `ReadBrush`, a `Write` occurrence with `WriteBrush` and any
  other with `TextBrush`. Each brush is the translucent fill of a key that starts with `DocumentHighlightRenderer`, a host
  assigns its own brush to override the key, and the renderer draws in the background layer, so the selection and the text stay above it.
- When the text area replaces its document, the controller removes the marks and asks and shows nothing more, so a
  host recreates it, as the [document rule](#one-controller-per-document) says.
- A host with its own editor drives `DocumentHighlightController` directly: it supplies the text, the caret and the
  display through `DocumentHighlightControllerHooks` and reports each move and each edit.

## Selection ranges

`SelectionRangeControllerFactory.Create` grows and shrinks the selection of a text editor one syntactic step at a time.
`ExpandAsync` asks an `ISelectionRangeProvider` for the ranges that enclose the selection and selects the smallest one
that is larger, and `Shrink` restores the selection before each expansion. A language server's provider answers from
`textDocument/selectionRange`.

```csharp
using SelectionRangeController selection = SelectionRangeControllerFactory.Create(editor.GetCodeEditor(), documentUri, languageServerProvider);

// Shift+Alt+Right grows the selection, and Shift+Alt+Left shrinks it back.
await selection.ExpandAsync();
selection.Shrink();
```

- The controller keeps the chain of the first expansion, so the expansions that follow step along it without another
  request. The chain asks about the start of the selection, and the provider answers the ranges from the innermost
  outward, each holding the one before it.
- `Shrink` restores the selections in the reverse order of the expansions, and the first selection is the one the user made.
- A selection that the user changed ends the steps, because the kept chain describes a selection that is gone. `CanShrink` tells
  whether a shrink would restore a selection.
- An edit ends the steps too, which the factory reports through the text change of the document. An answer that arrives
  after the text or the selection changed selects nothing and reports `false`.
- `ExpandAsync` reports `false` and changes nothing when the provider has no range that holds the selection, and when
  the selection is the outermost range. A fault of the provider reaches the caller of `ExpandAsync`.
- `ExpandAsync` resumes on the editor's thread, because it selects after the provider answered. When the editor
  replaces its document, the controller selects nothing more, so a host recreates it, as the
  [document rule](#one-controller-per-document) says.
- A host with its own editor drives `SelectionRangeController` directly: it supplies the text, the selection and the
  step that sets the selection through `SelectionRangeControllerHooks`.

## Inlay hints

`InlayHintControllerFactory.Create` draws the inlay hints of a text editor between its characters. It asks an
`IInlayHintProvider` for the lines the editor shows, widened by a margin, once the lines are laid out and after each edit
or scroll settles. A language server's provider answers from `textDocument/inlayHint`.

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

- A hint takes horizontal space in front of the character at its offset and owns no offset of its own, so the document, the
  undo stack, the selection and a copy of the text never see it. The caret crosses a hint in the same key press that moves it
  over the next character. A hint at the start or the end of a line leaves that line start or end a caret stop of its own.
- The controller asks for the visible range only, widened by `marginLines` on each side. A scroll to lines that an answer for
  the current text covers, or a request in flight asks about, asks nothing, and an answer replaces the hints inside the range
  it asked about and keeps the others.
- The generator anchors each hint to the document, so an edit moves the hint with the text until the answer to the new text
  replaces it. An answer that arrives after an edit is dropped, an answer of `null` keeps the hints on show, and an empty
  answer removes the hints of its range.
- A provider that implements `IFeatureRefreshSource` makes the controller ask again at once when the server asks for new hints.
- `ResolveAsync` completes the tooltip of a hint the user pointed at, when the provider implements `IInlayHintResolver`.
  The generator does not draw a tooltip itself: a host shows it from `InlayHintGenerator.Hints`.
- `InlayHintGenerator.Style` draws the hints; the default is italic text in the color of the key `InlayHintGeneratorForeground`.
- When the editor replaces its document, the controller removes the hints and asks nothing more, so a host recreates it, as
  the [document rule](#one-controller-per-document) says.
- A host with its own editor drives `InlayHintController` directly: it supplies the text, the visible range and the display
  through `InlayHintControllerHooks`, and reports each edit and scroll.

## Inline completions

`InlineCompletionControllerFactory.Create` draws the suggestion of an `IInlineCompletionProvider` as faded text after the
caret of a text editor. It asks once the text has stayed unchanged for the settle delay, and `Trigger` asks at once.

```csharp
InlineCompletionGenerator? generator = null;

using InlineCompletionController suggestions = InlineCompletionControllerFactory.Create(
    editor.TextArea,
    documentUri,
    provider,
    configureGenerator: created => generator = created
);
```

- The faded text takes the color of the key `InlineCompletionGeneratorForeground`, and a `Style` assigned to the generator outranks it. It takes
  horizontal space at the caret and owns no offset of its own, so the document, the undo stack, the
  selection and a copy of the text never see it. The caret stays in front of it. Only the first line of a suggestion is
  drawn, and a suggestion of several lines ends in a marker.
- Tab inserts the suggestion, Ctrl+Right inserts its next word, Alt+] and Alt+[ show the next and the previous suggestion
  of the answer, and Escape removes it. A key acts only while a suggestion is on show, no selection exists, no modal
  input handler is active and `isPopupOpen` reports no popup, so an open completion popup takes Tab first. A host that
  routes its keys through commands passes `handleKeys: false` and calls `AcceptAll`, `AcceptNextWord`, `ShowNext`,
  `ShowPrevious` and `Dismiss`.
- An insertion replaces the text from the caret to the end of the suggestion's range in one document change, so one undo
  reverts it. Accepting asks for no new suggestion; the next edit does.
- Typing the characters the suggestion continues with shortens the faded text and asks nothing. Any other edit or caret
  move removes the suggestion, and an edit asks again after the settle delay.
- An answer that arrives after an edit or a caret move is dropped, because its offsets and its caret describe text that is
  gone. A suggestion whose replaced text does not start with the text before the caret is left out, and so is one that adds
  nothing the document does not hold. A snippet is shown as the text of its default values.
- The faded text leaves out the end of the suggestion that the text after the caret, which the range replaces, holds already.
  With the caret in `foo(|)`, the suggestion `foo(bar)` over `foo()` shows `bar`, and accepting it yields `foo(bar)`.
- When the editor replaces its document, the controller removes the suggestion and asks nothing more, so a host recreates it,
  as the [document rule](#one-controller-per-document) says.
- A host with its own editor drives `InlineCompletionController` directly: it supplies the text, the caret and the display
  through `InlineCompletionControllerHooks`, and reports each edit with `HandleTextChanged` and each caret move on a later
  dispatcher turn with `HandleCaretMoved`.

## Code lenses

`CodeLensControllerFactory.Create` draws the code lenses of a text editor as a line of text above the line of each
declaration, and runs the command of a lens on a click. It asks an `ICodeLensProvider` for the lenses of the document
once the document opens and after each edit settles. A language server's provider answers from `textDocument/codeLens`.

```csharp
using CodeLensController lenses = CodeLensControllerFactory.Create(
    editor.TextArea,
    documentUri,
    languageServerProvider,
    tryRunAsync: (command, cancellationToken) => RunThroughTheWindowAsync(command, cancellationToken),
    presentation: new CodeLensPresentationOptions { Style = lensStyle }   // optional: the look of the lens row
);
```

- A line that holds lenses grows by a row, and the row shows the lenses of the line side by side, above the first
  character of the line that is not whitespace. The row belongs to the visual line, so a line number keeps standing next to
  the text of its line, the document gains no line, and the caret crosses the row in the same key press that moves it over
  the next character. The row paints the background of the editor, so a selection or another highlight of the line stops
  at the text.
- A lens is drawn smaller than the editor text, as Visual Studio Code draws it: `CodeLensPresentationOptions.FontScale` is the
  share of the editor font size and defaults to `0.9`, and `FontFamily` names another family, or leaves the editor's with
  `null`. The row is as tall as the scaled text needs, and never shorter than the editor's line height times the scale or
  1.3 times the scaled font size, which is the line spacing floor that Visual Studio Code uses, so an editor with a tight
  line height does not squeeze the row. The text is centered in the row by its measured height.
- A lens without text draws nothing until the provider resolves it. The controller resolves only the lenses of the lines
  on show, widened by `marginLines` on each side (`DefaultMarginLines` when it is `null`), and resolves the ones that
  scroll into view after `CodeLensControllerOptions.SettleDelay`. It shows the list again once per batch of resolved
  lenses, not once per lens, and `CodeLensControllerOptions.ResolveParallelism` bounds how many resolve at once. A click
  on a lens that has no text resolves it first, whether or not its line is on show.
- A click on a lens that carries a command passes the command to the callback, which maps it to the host's command pipeline.
  The language-server provider also implements `ICodeActionCommandRunner`, so a host runs the commands that the server
  executes with `TryRunAsync`. A command that the server leaves to the client reaches the callback too, and the host
  interprets it, as the [Roslyn guide](RoslynGuide.md#code-lenses) shows for the reference count. The factory
  contains every exception of the run: a failure is logged, a cancellation is ignored, and disposing the controller
  cancels the token that the callback received.
- Each lens anchors to the document, so an edit moves the lens with the text until the answer to the new
  text replaces it. An answer that arrives after an edit is dropped, an answer of `null` keeps the lenses on show, and an
  empty answer removes them.
- A provider that implements `IFeatureRefreshSource` makes the controller ask again at once when the server asks for new lenses.
- `CodeLensPresentationOptions.Style` draws the lenses; the default is text in the color of the key
  `CodeLensControllerFactoryLensForeground`, and `LensesShown` reports the lenses on show each time they change.
- When the editor replaces its document, the controller removes the lenses and asks nothing more, so a host recreates it, as
  the [document rule](#one-controller-per-document) says.
- A host with its own editor drives `CodeLensController` directly: it supplies the text, the lines on show, the display and
  the command run through `CodeLensControllerHooks` and reports each edit and each scroll.

## Document colors

`DocumentColorControllerFactory.Create` draws a small swatch in front of each piece of text of a text editor that stands for
a color, and writes a presentation of a color into the document on request. It asks an `IDocumentColorProvider` for the
colors of the document once the document opens and after each edit settles. A language server's provider answers from
`textDocument/documentColor`, and from `textDocument/colorPresentation` for the presentations.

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

- The border of a swatch is the brush of the key `DocumentColorGeneratorSwatchBorderBrush`. A swatch takes horizontal space in front of the first character of its color and owns no offset of its own, so the
  document, the undo stack and the selection never see it. The caret crosses a swatch in the same key press that moves it
  over the next character. The generator anchors each color to the document, so an edit moves the swatch with the text until
  the answer to the new text replaces it.
- An answer that arrives after an edit is dropped, an answer of `null` keeps the colors on show, and an empty answer removes
  them. `IsEnabled` turns the swatches off and on without losing the controller.
- `GetPresentationsAsync` asks for the presentations of a listed color, or of the color a host's picker chose when it passes
  `replacement`. It answers an empty list when the document changed since the colors on show were listed.
- `TryApplyPresentation` writes the edit of a presentation, and its additional edits, as one undo step. It applies only a
  presentation of the latest `GetPresentationsAsync` call, and only while the text is the one the call asked about. It answers
  `false` otherwise, and when the edits overlap.
- The list of presentations is the host's to show, because a picker, a menu and a quick pick all fit; the sample opens its
  quick pick in a mode of its own.
- When the editor replaces its document, the controller removes the swatches and asks nothing more, so a host recreates it,
  as the [document rule](#one-controller-per-document) says.
- A host with its own editor drives `DocumentColorController` directly: it supplies the text, the display and the write
  through `DocumentColorControllerHooks` and reports each edit.

## Linked editing

`LinkedEditingControllerFactory.Create` keeps the ranges of a text editor that change together equal while the user types in
one of them, as the name of a closing tag follows the name of its opening tag. It asks an `ILinkedEditingRangeProvider` for
the ranges at the caret once the caret rests, shades them, and writes each edit of one range into the others. A language
server's provider answers from `textDocument/linkedEditingRange`.

```csharp
using LinkedEditingController linked = LinkedEditingControllerFactory.Create(editor, documentUri, provider);

// A command turns the linking off and on without losing the controller.
linked.IsEnabled = !linked.IsEnabled;
```

- The controller holds the ranges while the caret stays in one of them or on its boundary, and asks again once the caret
  rests elsewhere. An answer that arrives after a move or an edit is dropped.
- An edit inside one range gives it new content, and the controller replaces the content of every other range with it, as
  the smallest change for each range. The edit of the user and these edits are one undo step. An edit between the ranges
  moves the ranges behind it.
- The content of the edited range has to match the word pattern, which the provider answers or `DefaultWordPattern` of the
  options gives. An edit that leaves other content, an edit that overlaps a range partly, and a change that the host cannot
  describe end the linking, and the document keeps what the user typed. Typing the name again after it was emptied works
  with the default pattern, which allows an empty name.
- `LinkedRanges` lists the ranges that an edit is written into now, and the factory shades them with a
  `DocumentHighlightRenderer`, which `configureRenderer` styles.
- When the editor replaces its document, the controller ends the linking and writes nothing more, so a host recreates it, as
  the [document rule](#one-controller-per-document) says.
- A host with its own editor drives `LinkedEditingController` directly: it supplies the text, the caret and the write through
  `LinkedEditingControllerHooks`, and reports each edit with `HandleTextChanged(TextIncrementalEdit)` and each move of the
  caret with `HandleCaretMoved`. The edits that the write causes reach `HandleTextChanged` before the hook returns, and the
  controller ignores them.

## Inline values

`InlineValueControllerFactory.Create` draws the values that a stopped debugger holds at the end of the lines of a text area,
as `x = 3` after the line that sets `x`. It asks an `IInlineValueProvider` for the lines the text area shows while the host
says a debugger is stopped, and a language server's provider answers from `textDocument/inlineValue`.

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

- The values take the italic text of the key `InlineValueGeneratorForeground`, and a `Style` assigned to the generator outranks it.
- The controller asks nothing until `Context` is set. Setting a context asks at once and clearing it removes the values.
  The stopped location is clipped to the text, so a stale location never fails a request.
- A value of kind `Text` is drawn as the provider listed it. For a `VariableLookup` or an `EvaluatableExpression`, the
  controller calls `evaluateAsync` on the dispatcher thread, one value at a time, and draws `name = result`. A value whose
  result is `null`, or whose evaluation fails, is left out and the others stay. Without the hook, only `Text` values are
  drawn.
- The values of one line share one run of text after the last character of the line, so a line with several values draws
  them in the order of their source. The run owns no offset of its own, so the document, the undo stack and the selection
  never see it. A caret at the end of the text takes one more step, to the far side of the run, before it leaves the line,
  because the text view gives the end of a line a stop of its own; a step back never rests on the run.
- An answer that arrives after an edit is dropped, and the generator anchors each value to its source, so an edit moves the
  value with the text until the answer to the new text replaces it. A scroll to lines that the answer covers, or a request in
  flight asks about, asks nothing, and a server's `workspace/inlineValue/refresh` asks again.
- When the editor replaces its document, the controller removes the values and asks nothing more, so a host recreates it, as
  the [document rule](#one-controller-per-document) says.
- A host with its own editor drives `InlineValueController` directly: it supplies the text, the visible range and the display
  through `InlineValueControllerHooks`, and reports each edit and each scroll.

## Call and type hierarchy

`HierarchyTree` is the engine-free model that a view of a call hierarchy or a type hierarchy binds to. The package draws
no tree: a host shows `VisibleNodes` in its own tree, list or panel.

```csharp
HierarchyTree tree = await HierarchyTree.OpenCallsAsync(
    provider,
    new HierarchyRequest(documentUri, editor.Text, editor.CaretOffset),
    HierarchyKind.IncomingCalls
);

tree.Changed += (_, _) => ShowRows(tree.VisibleNodes);

// Each expansion asks the provider for one level.
await tree.ExpandAsync(tree.Roots[0]);
await tree.ExpandAsync(tree.Roots[0].Children![0]);
```

- The roots are the items the provider prepared at the symbol. A node holds no children until the first expansion, so a
  recursive call chain stays finite, and collapsing and expanding a node again sends no request.
- `ExpandAsync` answers `false` when the provider had no answer. The node stays collapsed, and the next call asks again.
  A node that is loading joins the request in flight instead of sending another.
- `HierarchyNode.CallRanges` hold the places where the call between a node and its parent is made. They lie in the
  document of the caller, which is the node itself for incoming calls and its parent for outgoing calls, so a host opens
  the first range to show the call.
- A tree belongs to one thread, such as the UI thread. `Changed` is raised on it after the roots, the loading state or
  the expansion of a node changed.
- The sample lists the rows in its **Hierarchy** tab, an indented row for each visible node, and a double click or an
  arrow key opens or closes a row.

## Document links

`DocumentLinkControllerFactory.Create` underlines the links of a text editor and opens one on a modifier click. It asks
an `IDocumentLinkProvider` for the ranges of the document that link to a file or a URL, once the document opens and after
each edit settles. A language server's provider answers from `textDocument/documentLink`. What opening a target means is the
host's, so the factory takes a callback for it.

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

- The callback receives the target of the link and reports whether the host opened it. A host opens a `file` target in a
  tab and a web address in a browser, and answers `false` for a scheme it does not serve.
- A click that holds the modifiers (Control, or Meta on macOS for Avalonia) over a link opens it, and the editor never sees
  that press. The definition navigation of `AttachPointerNavigation` leaves such a click to the link whichever of the two
  attached first, so a Ctrl+click on a link opens the link while one elsewhere goes to the definition.
- A link that the provider listed without a target is resolved first, when the provider implements `IDocumentLinkResolver`.
  The language-server provider then sends `documentLink/resolve`, and a link it did not list on the active connection stays
  without a target.
- The colorizer anchors each link to the document, so an edit moves the underline with the text until the answer to the new
  text replaces the links. An answer that arrives after an edit is dropped. An answer of `null` keeps the links on show, and
  an empty answer removes them.
- `DocumentLinkColorizer.Style` draws the links; the default is an underline in the color of the key `DocumentLinkColorizerForeground`, which also colors the text.
- When the editor replaces its document, the controller removes the links and asks nothing more, so a host recreates it,
  as the [document rule](#one-controller-per-document) says.
- A host with its own editor drives `DocumentLinkController` directly: it supplies the text, the display and the opening
  through `DocumentLinkControllerHooks` and reports each edit.

## Document symbols and breadcrumbs

`DocumentSymbolControllerFactory.Create` keeps the symbols of one document current. It asks an
`IDocumentSymbolProvider` once on the dispatcher turn after its creation and again after each edit settles, and it
publishes the last answer as `DocumentSymbolController.Snapshot`, a `DocumentSymbolSnapshot` that holds the symbols with
the line map of the text they describe, and raises `Changed`. The features that read the symbols of a document share one controller and so one request.

`BreadcrumbsControllerFactory.Create` shows the symbol path of the caret in a `BreadcrumbBar`. It takes the controller of
the symbols, so the bar adds no request of its own.

```csharp
using DocumentSymbolController symbols = DocumentSymbolControllerFactory.Create(editor.GetCodeEditor(), documentUri, provider);
using BreadcrumbsController breadcrumbs = BreadcrumbsControllerFactory.Create(editor.GetCodeEditor(), symbols, bar);
```

- `DocumentSymbolPath.Find` builds the path: the chain of nested symbols whose `Range` contains the offset, from the
  outermost to the innermost, with the symbols of each level as the segment's siblings. A range contains both of its
  ends, so a caret right behind a symbol is still inside it. A symbol without a range contains nothing and hides its
  children.
- The controller recomputes the path after each caret move that the host reports and after each new answer, and it shows
  the path only when the chain of symbols changed, so a caret that moves within one symbol redraws nothing.
- Each segment opens a list of its siblings, with the symbol of the segment in bold. Picking one selects the name of that
  symbol (`SelectionRange`, or `Range` without one) and focuses the editor. A symbol without a range cannot be picked. A
  host that runs its own navigation handles `BreadcrumbBar.SymbolPicked` and reads `SymbolPickedEventArgs.Symbol`.
- The offsets of an answer address the text it was asked about, so between an edit and the answer to it the path is
  that of the older text, and a pick moves nothing. An answer that arrives after an edit is dropped, a failing request
  keeps the symbols on show and logs, and a provider that answers `null` keeps them without a log entry.
- A provider whose `Range` covers only the declaration line shows a path only while the caret is on that line. A language
  server answers the whole symbol, and the sample's Markdown provider answers the whole section.
- The bar keeps its height while the path is empty, so a caret that leaves every symbol shows an empty row as high as a
  row of segments and the text view under the bar does not move. Only the host hides the bar, by its visibility.
- A host that sets `BreadcrumbBar.FileName` gets the name of the document as the first segment, which picks nothing. An
  empty path then shows the name alone, and a path shows the name, a separator and the symbols.
- The bar is a lookless control. A segment takes the foreground, the font and the font size of the bar, so a host sets them
  on the bar, and a separator shows the `Separator` text, which builds the segments again when it changes. The colors come
  from the keys of `LanguageFeaturesResourceKeys` that start with `BreadcrumbBar`, so a switch of the theme variant restyles
  the bar with no call. The segments take no keyboard focus, but the list of a segment is a context menu, which does while it is
  open.
- The controller serves one document, like the others: when the text area replaces its document the symbols clear, and
  a host creates the controllers again.
- `DocumentSymbolControllerOptions.SettleDelay` sets how long the text stays unchanged before the controller asks.
- A host with its own editor drives `DocumentSymbolController` directly: it supplies the text and the detach step through
  `DocumentSymbolControllerHooks` and reports each edit and each document replacement.

## Sticky scroll

`StickyScrollControllerFactory.Create` pins the header lines of the scopes that the view is inside to the top of the text
view, so a long function or section keeps its heading in sight. It reads the symbols that a `DocumentSymbolController`
keeps, adds a `StickyScrollStrip` to the text view as a layer above the text, and follows the scrolling. The library
pins nothing until a host calls `Create`, so sticky scroll is off unless the host turns it on.

```csharp
using StickyScrollController sticky = StickyScrollControllerFactory.Create(
    editor.TextArea,
    symbols,
    new StickyScrollStrip(),
    StickyScrollControllerOptions.Default with { MaxLines = 3 });
```

- The controller chooses the headers. A scope is the `Range` of a symbol, its header is the line the range
  starts on, and a line is inside a scope when the scope starts on an earlier line and extends past the start of that
  line. A scope that ends at the start of the next line does not pin its header over that line.
- The pinned headers cover the first lines of the view, so the planner pins the headers of the first line that stays
  visible below them: the smallest number of headers that equals the number of scopes of the line below them. Where no
  such number exists, because pinning one more header moves that line out of a scope, it pins the most headers that any
  such line asks for. A scope whose header is the first visible line is pinned while an outer header covers it.
- `StickyScrollControllerOptions.MaxLines` caps the headers at 5 by default, and the outermost scopes win. Two scopes that
  start on one line pin that line once.
- A click on a row scrolls the view so that the header sits right below the headers of the scopes around it. A host
  that handles `StickyScrollStrip.HeaderClicked` itself reads `HeaderClickedEventArgs.Header`.
- A row is as high as a text line and shows the text of its header line in the editor's font, with tabs as spaces. The strip is
  a lookless control whose opaque background and text color are the keys that start with `StickyScrollStrip`, because the text it
  covers must not show through, so a switch of the theme variant recolors it with no call. A host whose editor draws with colors
  of its own assigns the same colors to the Background and Foreground of the strip. The strip reads the line height and the
  font again when they change, so a zoom restyles the rows without a host call.
- A caret that moves onto a line under the rows, as Arrow-Up does inside a long function, scrolls the view up until the
  caret line is the first line below the rows. A caret above the view stays where it is, because the user scrolled away
  from it.
- The lines of an answer address the text it was asked about, so between an edit and the answer to it the headers are those
  of the older text. A provider whose `Range` covers only the declaration line pins nothing.

## Code actions

`CodeActionController` is host-driven and engine-free: the host's `BuildRequest` hook builds a
`CodeActionRequest` from the editor context (returning `null` vetoes the context), the provider supplies the
actions, and the host's `ExecuteActionAsync` hook applies the invoked action. The controller sets the
`TriggerKind` of a request that leaves it unset: `Automatic` after the caret settles, `Invoked` for
`RequestAsync`, so a server that trims automatic answers does so only for the lightbulb. An action's edit can
name several documents, so a host applies it as it applies a rename, for example through
`WorkspaceEditApplier`, which plans every document's edits against the text its views published and changes
nothing when the plan fails.

`CodeActionControllerFactory.Create` takes a `CodeEditor` and supplies the editor side: it reads the caret, the
selection and the document of the editor, and runs the controller on the editor's dispatcher.

`CodeActionPresenter` shows the controller's actions in the text area. Its `Margin` renders the indicator,
and `TryOpenMenu` opens the themed menu at the indicator line. Add the margin to the editor's left
margins. Editor context changes schedule requests on their own. `RequestAsync` covers provider state that
changed without a caret move, for example new diagnostics, and it supersedes any scheduled or outstanding
request. The host key gesture (Ctrl+.) calls `TryOpenMenu`.

The published snapshot is readable through `Actions`. A host with its own indicator opens the same menu
at its own click point with `TryOpenMenu(line, anchor)`, and a host that has no line to name, because its actions
belong to a context other than the caret, with `TryOpenMenu(anchor)`. The default menu is a themed context menu. Its chrome
is customizable through `CodeActionMenuHooks.ConfigureMenu`, and each created item through
`CodeActionMenuHooks.ConfigureMenuItem`. A host with another popup surface implements `ICodeActionMenu` and
returns it from `CodeActionPresentationOptions.MenuFactory`; the presenter then drives that menu in place of the
context menu, keeps the anchoring and the stale-set closing, and disposes it with the presenter.

An action with `Children` is a submenu: the default menu shows its children as a nested menu, and choosing the submenu
runs nothing. Only an action without children reaches the execute hook, so `ExecuteActionAsync` ends with
`NotResolved` for a submenu. A replacement `ICodeActionMenu` shows the children the same way and invokes its callback
only for an action that has none. It may call the callback from any thread, because the presenter runs the action on
the thread of the text area, and the task the callback returns ends with the `CodeActionExecutionOutcome`, so a menu
can tell the user that the action is `AlreadyRunning`. A provider offers such actions only when its host asks, for example
`RoslynLanguageServerOptions.OfferNestedAndFixAllCodeActions`.

A newer published set closes an open menu by default, because its items present the older set. A host that finds the
close disruptive sets `CodeActionMenuOptions.RefreshesOpenMenu`: the presenter then replaces the items of the open
menu through `ICodeActionMenu.TryRefresh`, and a set that is empty still closes it. The refreshed menu is the same menu,
so no focus passes through the editor, and the item the user is on stays when the new set holds an action of the same
title, else the first item takes the focus. A menu whose `TryRefresh` returns `false` closes as it does by default.

The margin's left-press gesture is the library default: a host that owns the gesture sets
`CodeActionMargin.OpensOnLeftClick` to `false` and opens the menu itself. `CodeActionMargin.IndicatorPressed`
reports the line, the margin position and the menu anchor of each press on the indicator in an
`IndicatorPressedEventArgs`, with or without the default gesture. A host passes `Anchor` to `TryOpenMenu(line, anchor)`
to open the same menu without translating the position.

An action that a provider offered without an edit, with `Data` alone, is resolved when the user chooses it: the
controller asks the provider's `ICodeActionResolver` for the edit, once and only for that action, and the execute
hook receives the resolved action. After the hook returns, the provider's `ICodeActionCommandRunner` runs the
action's command, so the command sees the edit applied; a hook that throws ends the action before the command.

The language-server provider implements both contracts, so a Roslyn quick fix and a LuaLS command action work without
host code beyond the execute hook, and a server command that answers with `workspace/applyEdit` reaches the host
through `LanguageServerFeatureProviderHooks.ApplyWorkspaceEdit`.

Actions are snapshots, and the controller guards them: it refuses an action when the editor's text differs from the
text of the selection the published actions were requested for, or when the action is not one of `Actions`, and the
execute hook never receives a stale action. An action that needs the provider is checked again after the resolution
returns, because the user can type while the server computes the edit, and a second call for an action that is
still running does nothing.

`ExecuteActionAsync` returns a `CodeActionExecutionOutcome`, so a host with its own
menu or key command can tell the user why nothing changed; the controller logs the refusals as well.

The host's edit pipeline stays the last guard for text that changes after the hook starts. The menu presents the
snapshot that was published when it opened, and the presenter closes it whenever the controller replaces
or clears that snapshot, so its items always belong to the current set.

```csharp
using var codeActions = CodeActionControllerFactory.Create(
    editor.GetCodeEditor(),
    codeActionProvider,
    new CodeActionControllerHooks(
        BuildRequest: BuildCodeActionRequest,
        ExecuteActionAsync: ApplyCodeActionAsync));

using var presenter = new CodeActionPresenter(
    editor.TextArea,
    codeActions,
    CodeActionPresentationOptions.Default);

// The margin renders the light bulb in the color of the key CodeActionMarginIconBrush and opens the menu on a left press on its line;
// set OpensOnLeftClick = false to make the host own the gesture and call TryOpenMenu directly.
editor.TextArea.LeftMargins.Add(presenter.Margin);

// Request again whenever provider state changed outside the editor (for example diagnostics).
await codeActions.RequestAsync();
```

On editor teardown, dispose the presenter and then the controller, and remove the margin from the text
area. The presenter does not own the controller, and it leaves the margin in place when it is disposed.

### Quick fixes of a diagnostic

The controller of the caret answers for the caret, and a diagnostic can lie anywhere, such as under the pointer of a
hover. `DiagnosticQuickFixControllerFactory.Create` makes a `DiagnosticQuickFixController` whose
`RequestAsync(diagnostic)` pins the diagnostic and asks the provider for the `quickfix` actions of its range, with the
diagnostic in the request, and completes with whether it published any. The actions are those of its `Controller`, a
`CodeActionController` of its own, so the light bulb of the caret keeps its actions and a presenter over this controller
shows the fixes in a menu at a position the host names:

```csharp
using DiagnosticQuickFixController quickFixes = DiagnosticQuickFixControllerFactory.Create(
    editor.GetCodeEditor(), codeActionProvider, documentUri, ApplyCodeActionAsync);

// The margin of this presenter stays out of the editor: the menu opens where the hover popup was.
using var menu = new CodeActionPresenter(
    editor.TextArea,
    quickFixes.Controller,
    new CodeActionPresentationOptions { MenuOptions = CodeActionMenuOptions.Default with { RefreshesOpenMenu = true } });

using var hoverPopup = new HoverPresenter(
    editor.TextArea,
    (hover, diagnostic) => RenderHover(hover, diagnostic),
    quickFixes: new HoverQuickFixHooks(
        HasQuickFixesAsync: quickFixes.RequestAsync,
        OpenQuickFixes: (diagnostic, origin) => menu.TryOpenMenu(origin)));
```

- The diagnostic stays pinned until another diagnostic replaces it or the text changes, because its range addresses the text
  it was reported for. An edit unpins it and clears what it published, and the controller refuses to run an action that
  was offered for older text.
- The marked line of `Controller` is the line the diagnostic starts on, and `TryOpenMenu(Point)` opens the menu without a
  line, because no caret line belongs to these actions.
- A newer request supersedes the one in flight: the older task completes with `false`, so a row never shows for a
  diagnostic the popup has left.
- A fix that the provider offers without an edit is resolved when the user chooses it, and its command runs after the
  edit, as for the actions of the caret.

## Definition navigation

`CodeEditorDefinitionExtensions` navigates an editor to a definition, and `AttachPointerNavigation` of
`TextAreaNavigationExtensions` binds the Ctrl+click gesture to a text area. A host with an `IDefinitionProvider`, a
language-server provider included, calls `GoToDefinitionAsync` from its F12 command and attaches the gesture once:

```csharp
// F12: the definition of the symbol at the caret.
await editor.GetCodeEditor().GoToDefinitionAsync(documentUri, provider, editor.CaretOffset, OpenOtherDocumentAsync);

// Ctrl+click, or Command+click on macOS in the Avalonia binding, until the subscription is disposed.
using IDisposable pointerNavigation = editor.TextArea.AttachPointerNavigation(documentUri, provider, OpenOtherDocumentAsync);
```

- The gesture claims a single left press that holds exactly its modifiers over the text of a line, so the press
  neither moves the caret nor starts a selection.
- A press without the modifiers, a double press, and a press on a margin or past the end of a line stay plain
  clicks.
- A click that resolves no definition places the caret at the click, where a plain click puts it.
- A later navigating click cancels the one in flight, and only the later one navigates.
- A definition in another document goes to the cross-file callback, which opens that document and moves its
  caret.
- `GoToDefinitionByHoverAsync` serves a provider whose hover names the symbol, and `GoToDefinitionBySymbolAsync`
  serves a name catalog that resolves without a position. Neither navigates against a language server, because
  its hover names no symbol and it resolves by position only.
- `GoToTypeDefinitionAsync` and `GoToDeclarationAsync` take an `ITypeDefinitionProvider` and an `IDeclarationProvider`
  and navigate the way `GoToDefinitionAsync` does, because the three requests carry one parameter set and answer
  with locations of one shape.
- `GoToImplementationAsync` takes an `IImplementationProvider` and answers the list of locations. It navigates only
  when the list holds exactly one location, so a host shows a longer list itself, as the sample does in its
  references panel.

Every entry point shares these rules:

- A resolved in-document position moves the caret to the start of the location's selection range, or of its target
  range when no selection range is present, without selecting text. `DefinitionLocation.NavigationStart` applies that
  rule, and a column past the end of its line is clamped to the line end.
- A location that names another document goes to the cross-file callback, or is reported as not navigated when the
  callback is omitted, because opening the target document stays host-owned. A text area whose document was cleared or
  never assigned reports not navigated.
- Every entry point awaits resolver delegates, so a provider that performs I/O or blocking work fits. The entry points
  run on the thread that owns the text area and fail fast with the dispatcher's threading error otherwise, and they
  marshal the resolver calls and the applied navigation back to that thread.
- A within-document target is applied only while the document still carries the captured snapshot, so a document that
  changed or was replaced while a resolver was running reports `false`. A cross-file location still goes to the
  callback, because its coordinates address the other document.
- A token canceled before the target is applied applies nothing and cancels the call.
- A navigation that shows its target is a jump of the [navigation history](EditorGuide.md#navigation-history) attached
  to the editor: the entry point and the pointer gesture begin the step from the caret before the target is shown, and
  complete it afterward, so the Back command returns to the place they left. A host attaches the history once and
  passes it to no call; a request that finds no location, a stale or canceled one and a cross-file callback that
  returns `false` leave the history as it was.

## Accessibility

Each popup and bar reports a role and a name through the automation API of its engine, which is a peer in WPF and a peer or
automation properties in Avalonia, so a screen reader announces it and a drive tool finds it. A name that the host sets with
`AutomationProperties.Name` wins over the default one.

| Control | Role | Name |
| --- | --- | --- |
| `FeaturePopupChrome`, the frame of the hover and the signature help | Tooltip | The text of the content, which the peer reads from its text blocks, boxes, editors and documents |
| The list of the completion popup | List, with a list item for each completion item | `Completions`, and each item by its label; the selected item is exposed through the selection pattern |
| The code-action menu | Menu, with a menu item for each action | `Code actions`, and each item by its title |
| `BreadcrumbBar` | Group, with a button for each segment | `Breadcrumbs`, and each segment by its symbol name |
| `StickyScrollStrip` | Group | `Sticky scroll`, and each row reads as the text of its header |

The library announces nothing by itself: a live announcer or an audio cue for a change, such as a diagnostic or an opened
popup, is a host's to build over these peers.

## Thread affinity

The controllers are created and used on the thread that owns the state they touch: for the
editor-bound controllers, the editor thread. A neutral controller reads the editor through its source and
shows results through host hooks on that thread, the completion controller drives its popup there, and
the debounce timers run on that thread's dispatcher.

Provider requests stay asynchronous. Their continuations marshal back to the owning thread, and every publish
goes through the dispatcher even when that continuation already runs there. A provider that completes on a
thread-pool thread therefore never touches dispatcher-bound state from there.

The marshaled publish is a blocking dispatch. A caller that starts a request on the owning thread must
await the returned task, because blocking the owning thread prevents the publish from running.

Every controller runs on one dispatcher, and it fails fast when it is created on another thread. Each neutral
controller takes its `IUiDispatcher` as a constructor argument, so a test can drive it, and its debounce timer,
with a dispatcher of its own. Their factories pass the adapter of the text area's dispatcher (the `UiDispatcher` of
`Nickelony.Toolkit.AsyncCoordination.Wpf` or `.Avalonia`) and verify the thread before they subscribe to the text area.

A host that implements `ICodeActionEditorContextSource` raises its two events on that dispatcher's thread, because the
controller rejects a notification from another thread. The publication step runs on that dispatcher
and checks once more that its request is still current, so a result that a newer request,
`InvalidateRequests`, `CancelInFlightRequest`, disposal, a code-action context change, or for signature help
`Dismiss`, made stale never shows, whichever thread the provider continuation ran on.

## Logging

Controllers accept an optional `Microsoft.Extensions.Logging.ILogger` and default to `NullLogger` when none is
supplied, so hosts control where request failures are logged. A log line that repeats text from a server, such as the
title of a code action or the name of its command, is cut at `TextTruncator.MaxLoggedCharacters` and ends with
`[cut: N characters]`. Event ids follow the [log event ids](ArchitectureGuide.md#log-event-ids) registry.
