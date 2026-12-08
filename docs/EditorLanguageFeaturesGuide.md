# Language-features guide

A host consumes the language-features binding of a WPF (`Nickelony.CodeKit.LanguageFeatures.Wpf`) or Avalonia
(`Nickelony.CodeKit.LanguageFeatures.Avalonia`) `Nickelony.CodeKit` editor.

Each feature group has its own page:

- The [completion page](EditorLanguageFeaturesCompletionGuide.md) owns the completion controller, its snippet
  commits, and the typing triggers that open the list.
- The [completion popup page](EditorLanguageFeaturesCompletionPopupGuide.md) owns the popup that shows the
  list, its sizing and tooltip, and the requests and late answers that refresh it.
- The [popup dismissal page](EditorLanguageFeaturesPopupDismissalGuide.md) owns the events that close the hover,
  the signature help, the completion popup and the code-action menu, and how they compare with Visual Studio Code.
- The [decorations page](EditorLanguageFeaturesDecorationsGuide.md) owns the features that mark text in place:
  semantic tokens, diagnostics, document highlights, inlay hints, document colors, and inline values.
- The [navigation page](EditorLanguageFeaturesNavigationGuide.md) owns the structure of a document and the
  moves through it: folding, selection ranges, call and type hierarchies, document links, document symbols and
  breadcrumbs, sticky scroll, and definition navigation.
- The [actions page](EditorLanguageFeaturesActionsGuide.md) owns the features that act on the text: inline
  completions, code lenses, linked editing, and code actions with their quick fixes.

Both bind the language-feature controllers and services to their engine's editor, one feature per namespace,
as [feature slices](#feature-slices) describes. Each binding differs from the other only where its engine
does, and the text names each difference where it applies. The tier model is in the [editor binding
guide](EditorBindingGuide.md), and the shared-source rules are in the [editor sharing
guide](EditorSharingGuide.md). A running sample of the wiring on this page is
[`SampleLanguageSession`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Language/SampleLanguageSession.cs),
which composes one collaborator per feature from the folder of that feature.

## Feature slices

The package is organized into vertical feature slices, one namespace per feature folder, such as `Completion`.
Semantic tokens live in `SemanticTokens`, as they do in `LanguageFeatures`. The file tree and the generated
API reference are the inventory.

A helper that consumes a language-feature payload stays in this package, because the editor packages this one
builds on would otherwise have to reference `LanguageFeatures` (dependency inversion). An editor-neutral
helper that carries no payload belongs in those editor packages, and a payload consumer belongs here.

`SemanticTokensColorizer` and `ISemanticTokenStyleResolver` are the clearest case, because they paint
`Nickelony.CodeKit.LanguageFeatures.SemanticTokens.SemanticToken`.

The word presentation has two senses in this package, and the names keep them apart. A `...PresentationState`
is what a feature shows now. The completion and signature help controllers expose it through a
`CurrentPresentation` property. The hover controller does not, because the host owns the hover surface and
learns each display decision through its one display callback, `ShowHover`. A `...PresentationOptions` record
is how a presenter shows the feature: its themes, its popup geometry and its own settings. A host passes that
record as the `presentation` argument of the presenter.

Completion's presentation state reports a visible list, a visible tooltip, or a scheduled request. A host
observes an in-flight completion request through the task that `RequestAsync` returns. Signature help's state
reports a visible popup, a request in flight, or a scheduled request. Because the two states carry different
flags, neither controller exposes these flags as separate properties, and a host reads `CurrentPresentation`.

## From an editor to a language server

The controllers ask the contracts of `Nickelony.CodeKit.LanguageFeatures`. `LanguageServerFeatureProvider`,
from `Nickelony.Lsp.Provider`, implements all of them over one language-server session. A host creates the
provider for its language and passes it to the factories as the provider of each feature:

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

For C# or Visual Basic, pass `RoslynLanguageServerProfileFactory.Create(RoslynLanguage.CSharp)` in place of
the Lua profile. The host calls `OpenDocument` when it opens a file, `UpdateDocument` when the text changes,
and `CloseDocument` when it closes the file. A host with a document store lets a `DocumentSynchronizer` make
those calls ([mirroring documents](DocumentViewsEditsGuide.md#mirroring-documents-to-a-language-server)). The
[consumer integration guide](ConsumerIntegration.md#construction-and-disposal) owns the lifecycle and disposal
of the provider.

## Providers that need no server

The providers of `Nickelony.CodeKit.LanguageFeatures.Controllers` answer four features from the text of a
document. A host with no language server, or with a language that has none, still gets word completion,
folding, a document outline, and word highlights. Each provider implements the contract of its feature, so the
host passes it as the `provider` argument of the controller factory, in place of a server:

```csharp
var words = new WordCompletionProvider(new WordCompletionOptions { WordPattern = configuration.WordPattern });
var folds = new StructuralFoldingRangeProvider(configuration.CreateFoldingOptions(tabSize: 4));
var outline = new RegexDocumentSymbolProvider([functionRule], nestByIndentation: true);
var marks = new WordDocumentHighlightProvider(new WordDocumentHighlightOptions { WordPattern = configuration.WordPattern });
```

- **`WordCompletionProvider` offers each word once, nearest to the caret first.** The word that is being typed
  is left out unless the text holds it elsewhere. `GetOtherDocumentTexts` adds the words of the other open documents
  after the words of this one, and `MinWordCharacters` and `MaxItems` keep the list short.
- **`StructuralFoldingRangeProvider` folds by three sources in order.** The region markers come first, then
  the bracket pairs, then the indentation.
  - A line that starts a fold of an earlier source starts no fold of a later one.
  - A closing bracket that starts its line stays visible.
  - A brace on a line of its own starts the fold at that line, so a language that puts its opening brace there
    folds from the brace.
  - `LanguageConfigurationFoldingExtensions.CreateFoldingOptions` takes the markers, the brackets, the comment
    syntax and the `offSide` rule from a [language configuration](EditorGuide.md#language-configuration).
- **`RegexDocumentSymbolProvider` lists a symbol for each match of a rule.** A `RegexSymbolRule` holds a
  pattern with the group `name`, and optionally `detail` and `level`.
  - The length of `level` is the depth of the symbol.
  - `nestByIndentation` makes the indentation of the line the depth of a symbol that has no `level`.
  - The range of a symbol runs from the start of the line that holds its name to the start of the next symbol
    that is not deeper.
- **`WordDocumentHighlightProvider` marks whole words.** A word that the text holds once marks nothing, and
  every mark is of kind `Text`, because the text of a word cannot tell a read from a write. The scan runs on the
  thread pool, like the scan of `WordCompletionProvider`, so the caret pause of a large document does not hold the
  UI thread.
- **Each pattern runs with its own match timeout.** A pattern that runs past its timeout ends its scan, and
  the answer keeps what that scan found by then.
- **A language has one answerer.** A host gives a language its server or these providers and not both, because
  merging two answers would list a word, a fold or a mark twice.
  - The [sample](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleServerSet.cs)
    picks one answerer per language.
  - It replaces a language's providers when that language's server starts, and when the sample returns the
    language to these providers.

## Host wiring

The controllers and presenters are hook-driven. They take hooks for the host's decisions, so a host wires them
to its own editor state and themes. The hooks are grouped in dedicated types: `HoverControllerHooks` and its
siblings for each controller, and `CompletionPresenterHooks` or `CodeActionMenuHooks` for a presenter. The
grouping keeps the wiring declarative, and a new hook does not grow a constructor.

The controllers and their factories take their arguments in the order of [CONVENTIONS
K2](https://github.com/Nickelony/Toolkit/blob/main/CONVENTIONS.md#composition). A neutral controller takes an
engine fact, such as a pointer source or a caret delegate, in place of the text area, and it takes its
`IUiDispatcher` as a required argument before the options. The hover, signature-help and code-action
controllers take the provider as an argument. Their `BuildRequest` hook builds each request record and may
veto it, so a host does not rebuild the request in a callback.

Gesture and popup-precedence policy stays in the host. "Ctrl+Space input", "F12 for go-to-definition", and "do
not show hover while another popup is open" are a few lines of host code, and the package deliberately leaves
them out. The Ctrl+click gesture is binding code, because it claims the press before the editor's selection
handler sees it ([definition navigation](EditorLanguageFeaturesNavigationGuide.md#definition-navigation)).

The hover and signature-help presenters own the dismissal rules that every popup shares, so a host decides
precedence before a show. A `BuildDecision` hook declines a hover while another popup is open, and the host
calls `Dismiss` on the signature-help controller when its own popup takes over.

### Hover and signature help

The hover and signature-help controllers are neutral. `HoverControllerFactory.Create` and
`SignatureHelpControllerFactory.Create` take the text area that they serve, the provider of the feature, and
the required hooks. They supply the engine facts, the pointer source and the caret, and they supply the
dispatcher. The hooks carry only the host's decisions. A binding's `HoverPresenter` and
`SignatureHelpPresenter` show the answers in a popup whose content the host builds, such as rendered Markdown:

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

The two popups share one frame, the lookless `FeaturePopupChrome`. Its look is a set of keys in
`LanguageFeaturesResourceKeys`, so a host overrides `FeaturePopupChromeMaxWidth` for a wider popup, and a
switch of the theme variant restyles an open popup. `HoverPresentationOptions` holds the behavior
(`KeepOpenOverPopup` and `AnchorAtPointer`) and the text of the quick-fix row (`QuickFixLabel`). The [theming
guide](ThemingGuide.md) says how a host includes and overrides the theme. `CompletionPresenter` and
`CodeActionPresenter` take a `presentation` argument with their own bag, and the keys of
`LanguageFeaturesResourceKeys` restyle them. The options that time or steer requests stay in the options
records of `Nickelony.CodeKit.LanguageFeatures.Controllers`.

A diagnostic in the popup can offer its quick fixes. Pass `HoverQuickFixHooks` as the `quickFixHooks` argument of
`HoverPresenter`. Once the popup has shown, the presenter asks `HasQuickFixesAsync` whether the diagnostic has
any quick fixes, so the hover never waits for the provider. When the answer is `true`, the presenter adds a
row below the content that reads `HoverPresentationOptions.QuickFixLabel` (`Quick Fix...` by default).

Activating the row closes the popup and then calls `TryOpenQuickFixes` with the position that the popup had, once
the click has ended, so the menu does not open while the closing popup still holds the pointer. The row opens the
same code action menu as the light bulb, with the quick fixes of the diagnostic. The popup takes no keyboard focus,
so pressing the row, or a focusable link that the host builds into the content, does not close it. A popup without
a diagnostic, a diagnostic without quick fixes, and a `HasQuickFixesAsync` that throws show no row. The presenter
contains a fault of either hook and logs it as a warning through its optional `logger` argument. The [quick fixes
of a diagnostic](EditorLanguageFeaturesActionsGuide.md#quick-fixes-of-a-diagnostic) section shows the controller
and the menu that implement both hooks.

The presenters own these details, which a host would otherwise get wrong:

- The hover popup anchors at the start of the hover's range. Without a hover range, it anchors at the start of
  the diagnostic's range, and without that, at the offset that the controller targets. The signature popup
  anchors at the offset of its request.
- The anchor follows an edit that comes before it, and it follows the view's scrolling. An Avalonia popup
  whose line scrolls out of view stays against the nearest edge of the text area.
- `HoverPresentationOptions.KeepOpenOverPopup` lets the pointer move onto the hover popup, to select its text
  or to follow a link in it.
  - A hide that arrives while the pointer crosses waits a short grace period.
  - Every decision that arrives while the pointer is over the popup leaves it as it is.
  - The popup closes once the pointer has left both the popup and the text.
- `HoverPresentationOptions.AnchorAtPointer` opens the popup under the pointer instead of under the hovered
  range. The popup then stays where it opened when the view scrolls. Both options default to `false`.
- A popup closes on Esc, when the text area loses keyboard focus, when its window deactivates, and when the
  text area replaces its document. A show while the window is inactive shows nothing.
- Any change of the text, typed, deleted, pasted or applied from another view, closes the hover popup and
  leaves the signature popup open.
- A WPF text area that no WPF `Window` owns, such as one in an `ElementHost`, follows the activation of the
  Win32 top-level window that hosts it. An Avalonia text area inside a popup follows the window that hosts the
  popup.
- The popup takes the text area as its logical parent, so a code block in the content renders on Avalonia.
- The presenter overload of `SignatureHelpControllerFactory.Create` follows the caret. While the popup is
  open, a caret move schedules a `ContentChange` retrigger, and a `null` answer from it dismisses the popup. A
  move before the offset that opened the popup dismisses it at once. `SignatureHelpPresenter.Hide` dismisses
  that controller too.
- Without a `GetContextVersion`, a controller from `HoverControllerFactory` counts the document's
  changes, so typed text discards the hover in flight.
- A `null` provider makes a controller that shows the diagnostic of `BuildDecision` under the pointer and
  never asks for hover content, so a host that only marks diagnostics writes no provider and no `BuildRequest`
  hook.

A host with a popup of its own passes its own `ShowHover` hook. It passes `SignatureHelpControllerHooks` to
the other `SignatureHelpControllerFactory.Create` overload, and the `ShowSignatureHelp` hook receives the
answer and the offset of its request.

Neither neutral controller decides when to ask. The pointer source of `HoverControllerFactory` asks the hover
controller once the pointer rests for `HoverPointerOptions.RestDelay`, and it asks again at once when the
pointer leaves the text area, which hides the popup. A host with its own hover-intent policy sets `RestDelay`
to `null` and calls `hover.RequestAsync()` itself. The controller's `RestDelay` property changes the delay while
the controller lives, so a host that offers the delay as a setting assigns it and does not build the controller
again. A host command that hovers a place the pointer is not at, such as the caret, calls
`hover.RequestAsync(offset, cancellationToken)`, which runs the same decision, request and display rules for that
offset and never reads the pointer.

For a pointer request, the controller asks its `IHoverPointerSource` for the document offset under the pointer when a
request starts, and again when a result is about to be shown. The source maps the tracked position on every read, so
a result for a pointer that left or moved to another offset is discarded. A request while the source reports no offset
requests nothing and hides the popup. A request at an offset of the host does not read the source and does not check
its result against the pointer. The source reports no offset when the pointer has left, has not moved
since the source was created, or rests in the blank space past the end of a row.

A host with a pen, touch, or synthetic pointer implements `IHoverPointerSource` over its own input, and it
passes that source to the `HoverController` constructor with an `IUiDispatcher`.

Signature help opens on [typing triggers](EditorLanguageFeaturesCompletionGuide.md#typing-triggers) through
the presenter overload. A host on the hooks overload forwards each typed character to
`signatures.HandleCharacterTyped(typed)` after its own input applied. The controller then applies the trigger
and retrigger characters of an `ISignatureHelpTriggerCharacters` provider. A host with its own typing rules
calls `signatures.RequestAsync(offset)` or `signatures.ScheduleRequest()` instead.

`BuildRequest` returns `null` to veto a request. The evaluation then concludes as it does for a provider with
nothing to show. `ShowHover` receives `null` for both content arguments when the host should hide its popup,
so one callback both shows and hides.

Without a `BuildDecision` hook, the controller requests hover at the offset under the pointer and shows the
content. A host supplies the hook to show the diagnostic there too, or to decline a hover.
`HoverDecision.ForOffset(offset, diagnostic)` builds the usual answer. It asks the provider at the offset and
shows the diagnostic with the hover content, or the diagnostic alone when the provider has none.

## One controller per document

A controller serves the one document whose URI it carries, so a host recreates it on a document replacement or
a move. Each request carries the editor's current text under that URI. A controller that kept working after a
replacement would hand the provider one document's text under another document's URI.

- `CompletionController` closes its popup, cancels its scheduled and in-flight requests, and requests nothing
  more once the text area replaces its document.
- A controller from `DiagnosticsControllerFactory` clears its underlines, cancels its pulls, and pulls and
  shows nothing more, pushes included. A host with its own editor calls
  `DiagnosticsController.HandleDocumentReplaced`.
- A controller from `FoldingControllerFactory` removes its folds and its margin, cancels its request, and asks
  nothing more. A host with its own editor calls `FoldingController.HandleDocumentReplaced`.
- A controller from `SemanticTokensControllerFactory` clears its tokens, stops listening to the source, and
  removes its colorizer.
- The click navigation that `AttachGoToDefinitionOnClick` attaches claims no click after a replacement, so a click
  there is a plain click.
- The hover, signature-help and code-action controllers take the URI from the host's `BuildRequest` hook, so a
  host whose hook captures one recreates them with the others.

## Request coordination semantics

The XML documentation of `HoverController`, `CompletionController`, and `SignatureHelpController` is the
normative contract for request coordination. This section is an orientation, not the contract.

- `HoverController` - `CancelInFlightRequest` cancels the in-flight request, `InvalidateRequests` rejects
  outstanding results without canceling their requests, and the optional `GetContextVersion` value is
  captured before a request.
- `CompletionController` - the latest request wins: `RequestAsync` cancels the in-flight request and rejects
  its result.
  - `CancelInFlightRequest` cancels the provider token without invalidating the request.
  - `InvalidateRequests` rejects results without canceling.
  - The optional `GetContextVersion` value is captured when `RequestAsync` starts, and a decision that
    arrives after the value changed is discarded.
  - `CancelScheduledRequest` cancels only the debounced scheduled request.
  - A superseded tooltip description resolve of `CompletionPresenter` is canceled through the token passed to
    `ResolveDescriptionAsync`.
- `SignatureHelpController` - the latest request wins: starting a request cancels the in-flight one, and a
  superseded response is never applied.
  - `CancelScheduledRequest` clears the scheduled request.
  - `CancelInFlightRequest` cancels the provider token.
  - `InvalidateRequests` rejects results without canceling.
  - `Dismiss` does each of those, then invokes the host dismiss callback.
  - `RequestAsync` reports `true` when it published a presentation, and `false` when the request was
    superseded, canceled by `CancelInFlightRequest` or `Dismiss`, dismissed, or failed.
  - `SignatureHelpControllerOptions` configures navigation and timing.

Each controller owns an internal request lifetime built on `LatestRequestGate`, from
`Nickelony.Toolkit.AsyncCoordination`. The gate cancels the superseded request's token and rejects its result,
so a provider that ignores cancellation cannot publish a canceled decision. A request that starts after
disposal calls no provider. Disposal cancels the request in flight without superseding it.

The request and run members of the controllers take a `CancellationToken` as their last parameter, and one rule
covers it. The cancellation of the token that the caller passes propagates, as the cancellation of any other
asynchronous operation does: `RequestAsync` of `HoverController`, `CompletionController`, `SignatureHelpController`,
`CodeActionController` and `DiagnosticQuickFixController`, `OpenAsync` of `DocumentLinkController`, `RunAsync` of
`CodeLensController` and `GetPresentationsAsync` of `DocumentColorController` end their task as canceled, also for a
token that was canceled before the call, which leaves the state and the request in flight alone. A member that
reports an outcome returns the outcome instead: `CodeActionController.RunAsync` reports
`CodeActionRunOutcome.Canceled`. The controller contains the other cancellations of its own requests: a request that a
newer request superseded, `CancelInFlightRequest`, a dismissal and the disposal complete normally with the
result that the member documents for them, and that holds even when the caller's token was canceled too while a newer
request superseded the run. `Dispose` cancels the resolve and the host call of a running
`CodeLensController.RunAsync`, `DocumentLinkController.OpenAsync` and `CodeActionController.RunAsync`, and the
presenter of a running `DocumentColorController.GetPresentationsAsync`.

Provider failures follow one convention across the controllers. A failure of a provider call or a host hook
inside a controller-owned pipeline is contained and logged through the controller's logger, and the operation
reports its not-applied result. Timer, dispatcher, and event-handler callers therefore never observe provider
exceptions. On a contained failure, completion's `RequestAsync` reports `false`. Hover falls back to its
diagnostic or hides its popup. Signature help's `RequestAsync` reports `false` while the popup keeps its
previous presentation.

After disposal, the controllers return safe defaults instead of throwing, because the editor can still raise
their callbacks during teardown. Only argument validation throws.

Each debounce delay has its default on an options record. These are `DebounceDelay` of
`CompletionControllerOptions`, `SignatureHelpControllerOptions` and `CodeActionControllerOptions`, and
`CompletionPresentationOptions.TooltipResolveDebounceDelay` for the tooltip, which the presenter debounces. The hover
delay starts as `HoverPointerOptions.RestDelay` of `Nickelony.CodeKit.LanguageFeatures.Controllers.Hover`, because
the binding's pointer source decides when the pointer rests, and `HoverController.RestDelay` changes it later. The
hover controller has no options record.

## Accessibility

Each popup and bar reports a role and a name through the automation API of its engine: a peer in WPF, and a
peer or automation properties in Avalonia. A screen reader therefore announces it, and a drive tool finds it.
A name that the host sets with `AutomationProperties.Name` wins over the default one.

| Control | Role | Name |
| --- | --- | --- |
| `FeaturePopupChrome`, the frame of the hover and the signature help | Tooltip | The text of the content, which the peer reads from its text blocks, boxes, editors and documents |
| The list of the completion popup | List, with a list item for each completion item | `Completions`, and each item by its label; the selected item is exposed through the selection pattern |
| The code-action menu | Menu, with a menu item for each action | `Code actions`, and each item by its title |
| `BreadcrumbBar` | Group, with a button for each segment | `Breadcrumbs`, and each segment by its symbol name |
| `StickyScrollStrip` | Group | `Sticky scroll`, and each row reads as the text of its header |

The library announces nothing by itself. A live announcer or an audio cue for a change, such as a diagnostic
or an opened popup, is for the host to build over these peers.

## Thread affinity

The controllers are created and used on the thread that owns the state they touch. For the editor-bound
controllers, that is the editor thread. A neutral controller reads the editor through its source and shows
results through host hooks on that thread. The completion controller drives its popup there, and the debounce
timers run on that thread's dispatcher.

Provider requests stay asynchronous. Their continuations marshal back to the owning thread, and every publish
goes through the dispatcher even when that continuation already runs there. A provider that completes on a
thread-pool thread therefore never touches dispatcher-bound state from there.

The marshaled publish is a blocking dispatch, so a caller that starts a request on the owning thread must
await the returned task. Blocking the owning thread would prevent the publish from running.

Each controller runs on one dispatcher, and it fails fast when it is created on another thread. Each neutral
controller takes its `IUiDispatcher` as a constructor argument, so a test can drive the controller and its
debounce timer with a dispatcher of its own. The factories pass the adapter of the text area's dispatcher, the
`UiDispatcher` of `Nickelony.Toolkit.AsyncCoordination.Wpf` or `.Avalonia`, and they verify the thread before
they subscribe to the text area.

A host that implements `ICodeActionEditorContextSource` raises its two events on that dispatcher's thread,
because the controller rejects a notification from another thread. The publication step runs on that
dispatcher and checks once more that its request is still current. A result that a newer request,
`InvalidateRequests`, `CancelInFlightRequest`, disposal, or a code-action context change made stale never
shows. For signature help, `Dismiss` does the same, whichever thread the provider continuation ran on.

## Logging

Controllers accept an optional `Microsoft.Extensions.Logging.ILogger`, and they default to `NullLogger` when
none is supplied. Hosts therefore control where request failures are logged. A log line that repeats text from
a server, such as the title of a code action or the name of its command, is cut at
`TextTruncator.MaxLoggedCharacters` and ends with `[cut: N characters]`. Event ids follow the [log event
ids](ArchitectureGuide.md#log-event-ids) registry.
