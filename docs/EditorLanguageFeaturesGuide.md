# Language-features guide

A host consumes the language-features binding of either a WPF
(`Nickelony.CodeKit.LanguageFeatures.Wpf`) or Avalonia
(`Nickelony.CodeKit.LanguageFeatures.Avalonia`) `Nickelony.CodeKit` editor.

Both bind the language-feature controllers and services to their engine's editor, one feature per namespace, as
[feature slices](#feature-slices) describes. Divergences are noted where real. The tier model is in the [editor binding guide](EditorBindingGuide.md), and the
shared-source rules are in the [editor sharing guide](EditorSharingGuide.md). A running version of the wiring below is
[`SampleLanguageSession`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Language/SampleLanguageSession.cs), which composes one collaborator per feature from the folder of that
feature.

- The [completion page](EditorLanguageFeaturesCompletionGuide.md) owns the completion controller, its snippet
  commits, and the typing triggers that open the list.
- The [completion popup page](EditorLanguageFeaturesCompletionPopupGuide.md) owns the popup that shows the
  list, its sizing and tooltip, and the requests and late answers that refresh it.
- The [decorations page](EditorLanguageFeaturesDecorationsGuide.md) owns the features that mark text in place:
  semantic tokens, diagnostics, document highlights, inlay hints, document colors, and inline values.
- The [navigation page](EditorLanguageFeaturesNavigationGuide.md) owns the structure of a document and the
  moves through it: folding, selection ranges, call and type hierarchies, document links, document symbols and
  breadcrumbs, sticky scroll, and definition navigation.
- The [actions page](EditorLanguageFeaturesActionsGuide.md) owns the features that act on the text: inline
  completions, code lenses, linked editing, and code actions with their quick fixes.

## Feature slices

The package is organized into vertical feature slices, one namespace per feature folder (for example
`Completion`). Semantic tokens live in `SemanticTokens`, as they do in `LanguageFeatures`. The file tree and
the generated API reference are the inventory.

A helper stays in this package when it consumes a language-feature payload and would otherwise force the
base package to reference `LanguageFeatures` (dependency inversion). Editor-neutral, payload-free helpers
live in the base package; payload consumers live here.

`SemanticTokensColorizer` and `ISemanticTokenStyleResolver` are the clearest case: they paint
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
([mirroring documents](DocumentViewsEditsGuide.md#mirroring-documents-to-a-language-server)), and the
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
its own editor state and themes. Host hooks are grouped in dedicated hook types: `HoverControllerHooks` and its
siblings for each controller, and `CompletionPresenterHooks` or `CodeActionMenuHooks` for a presenter. That keeps
wiring declarative, and new hooks can be added without growing the constructors.

The controllers and their factories take their arguments in the order of
[CONVENTIONS K2](https://github.com/Nickelony/Toolkit/blob/main/CONVENTIONS.md#composition); a neutral
controller takes the engine fact (a pointer source, a caret delegate) in place of the text area and its required
dispatcher before the options. The hover, signature help and code-action controllers take the
provider as a constructor argument, so a host does not rebuild the request in a callback; its hook builds the
request record and may veto it.

Gesture and popup-precedence policy stays in the host: "Ctrl+Space input", "F12 for go-to-definition", or
"do not show hover while another popup is open" are a few lines of host code and are deliberately not part of
the package. The Ctrl+click gesture is binding code, because it claims the press before the editor's selection
handler sees it ([definition navigation](EditorLanguageFeaturesNavigationGuide.md#definition-navigation)).

The hover and signature-help presenters own the closes every popup shares, so a host decides precedence before
a show: a `BuildDecision` hook declines a hover while another popup is open, and the host calls `Dismiss` on the
signature-help controller when its own popup takes over.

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
hook that throws show no row. The [quick fixes of a diagnostic](EditorLanguageFeaturesActionsGuide.md#quick-fixes-of-a-diagnostic) section shows the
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
pointer that left or moved to another offset is discarded. A request while the source reports no offset (the
pointer left, has not moved since the source was created, or rests in the blank space past the end of a row)
requests nothing and hides the popup.

A host with a pen, touch, or synthetic pointer implements `IHoverPointerSource` over its own input and passes it
to the `HoverController` constructor with an `IUiDispatcher`.

Signature help opens on [typing triggers](EditorLanguageFeaturesCompletionGuide.md#typing-triggers) through the presenter overload. A host on the hooks
overload forwards each typed character to `signatures.HandleCharacterTyped(typed)` after its input applied, and the
controller applies the trigger and retrigger characters of an `ISignatureHelpTriggerCharacters` provider; a host with
its own typing rules calls `signatures.RequestAsync(offset)` or `signatures.ScheduleRequest()` instead.

`BuildRequest` returns `null` to veto a request, which concludes the evaluation like a provider with nothing to
show. `ShowHover` receives `null` for both content arguments when the host should hide its popup, so one
callback shows and hides. Without a `BuildDecision` hook, the controller requests hover at the offset under the
pointer and shows the content; a host supplies the hook to show the diagnostic there too, or to decline a hover.
`HoverDecision.ForOffset(offset, diagnostic)` builds the usual answer, which asks the provider at the offset and
shows the diagnostic with the hover content, or alone when the provider has none.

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
