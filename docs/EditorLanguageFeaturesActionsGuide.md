# Language-features actions

This page of the [language-features guide](EditorLanguageFeaturesGuide.md) owns the features that act on the
text: inline completions, code lenses, linked editing, and code actions with their quick fixes.

## Inline completions

`InlineCompletionControllerFactory.Create` draws the suggestion of an `IInlineCompletionProvider` as faded
text after the caret of a text editor. It asks once the text has stayed unchanged for the debounce delay, and
`Trigger` asks at once.

```csharp
InlineCompletionGenerator? generator = null;

using InlineCompletionController suggestions = InlineCompletionControllerFactory.Create(
    editor.TextArea,
    documentUri,
    provider,
    configureGenerator: created => generator = created
);
```

- The faded text takes the color of the key `InlineCompletionGeneratorForeground`, and a `Style` assigned to
  the generator outranks it.
- The faded text takes horizontal space at the caret and owns no offset of its own, so the document, the undo
  stack, the selection and a copy of the text never see it. The caret stays in front of it.
- Only the first line of a suggestion is drawn, and a suggestion of several lines ends in a marker.
- Tab inserts the suggestion, Ctrl+Right inserts its next word, Alt+] and Alt+[ show the next and the previous
  suggestion of the answer, and Escape removes it.
- A key acts only while a suggestion is on show, no selection exists, no modal input handler is active, and
  `isPopupOpen` reports no popup. So an open completion popup takes Tab first.
- A host that routes its keys through commands passes `handleKeys: false` and calls `Accept`,
  `AcceptNextWord`, `ShowNext`, `ShowPrevious`, and `Dismiss`.
- An insertion replaces the text from the caret to the end of the suggestion's range in one document change,
  so one undo reverts it. Accepting asks for no new suggestion; the next edit does.
- Typing the characters the suggestion continues with shortens the faded text and asks nothing. Any other edit
  or caret move removes the suggestion, and an edit asks again after the debounce delay.
- An answer that arrives after an edit or a caret move is dropped, because its offsets and its caret describe
  text that is gone.
- A suggestion whose replaced text does not start with the text before the caret is left out, and so is one
  that adds nothing the document does not hold.
- A snippet is shown as the text of its default values.
- The faded text leaves out the end of the suggestion that the text after the caret already holds, since the
  range replaces that text. With the caret in `foo(|)`, the suggestion `foo(bar)` over `foo()` shows `bar`,
  and accepting it yields `foo(bar)`.
- When the editor replaces its document, the controller removes the suggestion and asks nothing more, so a
  host recreates it, as the [language-features
  guide](EditorLanguageFeaturesGuide.md#one-controller-per-document) says.
- A host with its own editor drives `InlineCompletionController` directly: it supplies the text, the caret and
  the display through `InlineCompletionControllerHooks`, and reports each edit with `HandleTextChanged`, which takes the
  `TextIncrementalEdit` of the edit as `LinkedEditingController` does, and each caret move on a later dispatcher turn with
  `HandleCaretMoved`.

## Code lenses

`CodeLensControllerFactory.Create` draws the code lenses of a text editor as a line of text above the line of
each declaration, and runs the command of a lens on a click. It asks an `ICodeLensProvider` for the lenses of
the document once the document opens and after each edit settles. A language server's provider answers from
`textDocument/codeLens`.

```csharp
using CodeLensController lenses = CodeLensControllerFactory.Create(
    editor.TextArea,
    documentUri,
    languageServerProvider,
    tryRunAsync: (command, cancellationToken) => RunThroughTheWindowAsync(command, cancellationToken),
    presentation: new CodeLensPresentationOptions { Style = lensStyle }   // optional: the look of the lens row
);
```

- A line that holds lenses grows by a row, which shows the lenses of the line side by side, above the first
  character of the line that is not whitespace.
- The row belongs to the visual line, so a line number keeps standing next to the text of its line, and the
  document gains no line. The caret crosses the row in the same key press that moves it over the next
  character.
- The row paints the background of the editor, so a selection or another highlight of the line stops at the
  text.
- A lens is drawn smaller than the editor text, as Visual Studio Code draws it.
  `CodeLensPresentationOptions.FontScale` is the share of the editor font size and defaults to `0.9`, and
  `FontFamily` names another family, or leaves the editor's with `null`.
- The row is as tall as the scaled text needs, and never shorter than the editor's line height times the
  scale, or than 1.3 times the scaled font size.
- The 1.3 factor is the line spacing floor that Visual Studio Code uses, so an editor with a tight line height
  does not squeeze the row.
- The text is centered in the row by its measured height.
- A lens without text draws nothing until the provider resolves it.
- The controller resolves only the lenses of the lines on show, widened by `overscanLines` on each side
  (`DefaultOverscanLines` when it is `null`), and resolves the ones that scroll into view after
  `CodeLensControllerOptions.DebounceDelay`.
- It shows the list again once per batch of resolved lenses, not once per lens.
  `CodeLensControllerOptions.MaxConcurrentResolves` bounds how many resolve at once.
- A click on a lens that has no text resolves it first, whether or not its line is on show.
- A click on a lens that carries a command passes the command to the callback, which maps it to the host's
  command pipeline.
- The language-server provider also implements `ICodeActionCommandRunner`, so a host runs the commands that
  the server executes with `TryRunAsync`.
- A command that the server leaves to the client reaches the callback too, and the host interprets it, as the
  [Roslyn guide](RoslynGuide.md#code-lenses) shows for the reference count.
- The factory contains every exception of the run: a failure is logged, a cancellation is ignored, and
  disposing the controller cancels the token that the callback received. A click whose command did not run, because the
  lens has none or the callback answered `false`, is logged as a warning too.
- Each lens anchors to the document, so an edit moves the lens with the text until the answer to the new text
  replaces it. An answer that arrives after an edit is dropped, an answer of `null` keeps the lenses on show,
  and an empty answer removes them.
- A provider that implements `IFeatureRefreshSource` makes the controller ask again at once when the server
  asks for new lenses.
- `IsEnabled` turns the lenses off and on without losing the controller. Turning them off cancels the request and
  the resolve calls in flight and removes the lenses, and turning them on asks at once.
  `RunAsync` keeps working while the lenses are off.
- `CodeLensPresentationOptions.Style` draws the lenses. The default is text in the color of the key
  `CodeLensControllerFactoryLensForeground`, and `LensesShown` reports the lenses on show each time they
  change.
- When the editor replaces its document, the controller removes the lenses and asks nothing more, so a host
  recreates it, as the [language-features guide](EditorLanguageFeaturesGuide.md#one-controller-per-document)
  says.
- A host with its own editor drives `CodeLensController` directly: it supplies the text, the lines on show,
  the display and the command run through `CodeLensControllerHooks`, and reports each edit and each scroll.

## Linked editing

`LinkedEditingControllerFactory.Create` keeps the ranges of a text editor that change together equal while the
user types in one of them, as the name of a closing tag follows the name of its opening tag. It asks an
`ILinkedEditingRangeProvider` for the ranges at the caret once the caret rests, shades them, and writes each
edit of one range into the others. A language server's provider answers from
`textDocument/linkedEditingRange`.

```csharp
using LinkedEditingController linked = LinkedEditingControllerFactory.Create(editor, documentUri, provider);

// A command turns the linking off and on without losing the controller.
linked.IsEnabled = !linked.IsEnabled;
```

- The controller holds the ranges while the caret stays in one of them or on its boundary, and asks again once
  the caret rests elsewhere. An answer that arrives after a move or an edit is dropped.
- An edit inside one range gives it new content, and the controller replaces the content of every other range
  with it, as the smallest change for each range. The edit of the user and these edits are one undo step. An
  edit between the ranges moves the ranges behind it.
- The content of the edited range has to match the word pattern, which the provider answers or
  `DefaultWordPattern` of the options gives.
- An edit ends the linking, and the document keeps what the user typed, when it leaves other content, when it
  overlaps a range partly, or when the host cannot describe the change.
- Typing the name again after it was emptied works with the default pattern, which allows an empty name.
- `LinkedRanges` lists the ranges that an edit is written into now, and the factory shades them with a
  `DocumentHighlightRenderer`, which `configureRenderer` styles.
- When the editor replaces its document, the controller ends the linking and writes nothing more, so a host
  recreates it, as the [language-features guide](EditorLanguageFeaturesGuide.md#one-controller-per-document)
  says.
- A host with its own editor drives `LinkedEditingController` directly: it supplies the text, the caret and
  the write through `LinkedEditingControllerHooks`.
- The host reports each edit with `HandleTextChanged(TextIncrementalEdit)` and each move of the caret with
  `HandleCaretMoved`. The edits that the write causes reach `HandleTextChanged` before the hook returns, and
  the controller ignores them.
- A caret move that an edit caused is reported after `HandleTextChanged` of that edit. A binding that batches edits
  in an update holds the move until the update ends, as the factory does, because the controller cannot see the
  update and the undo grouping of the engine.

## Code actions

`CodeActionController` is host-driven and engine-free. The host's `BuildRequest` hook builds a
`CodeActionRequest` from the editor context, and returning `null` vetoes the context. The provider supplies
the actions, and the host's `ApplyEditAsync` hook applies the edit of the invoked action and answers whether it did.

The controller sets the `TriggerKind` of a request that leaves it unset: `Automatic` after the caret settles,
and `Invoked` for `RequestAsync`. So a server that trims automatic answers does so only for the lightbulb.

An action's edit can name several documents, so a host applies it as it applies a rename, for example through
`WorkspaceEditApplier`. That applier plans every document's edits against the text its views published, and it
changes nothing when the plan fails.

`CodeActionControllerFactory.Create` takes a `CodeEditor` and supplies the editor side: it reads the caret,
the selection and the document of the editor, and runs the controller on the editor's dispatcher.

`CodeActionPresenter` shows the controller's actions in the text area. Its `Margin` renders the indicator, and
`TryOpenMenu` opens the themed menu at the indicator line. Add the margin to the editor's left margins. Editor
context changes schedule requests on their own. `RequestAsync` covers provider state that changed without a
caret move, for example new diagnostics, and it supersedes any scheduled or outstanding request. The cancellation
of the token that the caller passes to `RequestAsync` ends its task as canceled, while a request that a newer one
superseded completes normally. The host key gesture (Ctrl+.) calls `TryOpenMenu`, or awaits `OpenMenuAsync`, which
requests the actions of the current context first and then opens the menu.

The published snapshot is readable through `Actions`. The menu opens from the presenter in these ways:

- A host with its own indicator opens the same menu at its own click point with `TryOpenMenu(line, anchor)`.
- A host that has no line to name, because its actions belong to a context other than the caret, uses
  `TryOpenMenu(anchor)`.
- The default menu is a themed context menu. Its chrome is customizable through
  `CodeActionMenuHooks.ConfigureMenu`, and each created item through `CodeActionMenuHooks.ConfigureMenuItem`.
  `CodeActionMenuHooks.ActionRun` receives the action and its `CodeActionRunOutcome` after the user chose it, on the
  text area's thread, so a host can tell the user why nothing changed, for example after `Stale` or `EditRefused`.
- A host with another popup surface implements `ICodeActionMenu` and returns it from
  `CodeActionPresentationOptions.MenuFactory`. The presenter then drives that menu in place of the context
  menu, keeps the anchoring and the stale-set closing, and disposes it with the presenter.

An action with `Children` is a submenu. The default menu shows its children as a nested menu, and choosing the
submenu runs nothing. Only an action without children can reach the apply-edit hook, so `RunAsync` ends
with `NotResolved` for a submenu.

`RunAsync(action, cancellationToken)` links the token with the lifetime of the controller for the resolver, the
apply-edit hook and the command runner, so the caller's token and the disposal of the controller cancel them. A run
that either stopped ends with `CodeActionRunOutcome.Canceled`, also when the token was canceled before the call.

A replacement `ICodeActionMenu` shows the children the same way and invokes its callback only for an action
that has none. It may call the callback from any thread, because the presenter runs the action on the thread
of the text area. The task that the callback returns ends with the `CodeActionRunOutcome`, so a menu can
tell the user that the action is `AlreadyRunning`.

A provider offers such actions only when its host asks, for example
`RoslynLanguageServerOptions.OfferNestedAndFixAllCodeActions`.

A newer published set closes an open menu by default, because its items present the older set. A host that
finds the close disruptive sets `CodeActionMenuOptions.RefreshOpenMenu`. The presenter then replaces the
items of the open menu through `ICodeActionMenu.TryRefresh`, and a set that is empty still closes it.

The refreshed menu is the same menu, so no focus passes through the editor. The item the user is on stays when
the new set holds an action of the same title. Otherwise, the first item takes the focus. A menu whose
`TryRefresh` returns `false` closes as it does by default.

The margin's left-press gesture is the library default: a host that owns the gesture sets
`CodeActionMargin.OpenOnLeftClick` to `false` and opens the menu itself. `CodeActionMargin.IndicatorPressed`
reports the line, the margin position and the menu anchor of each press on the indicator in an
`IndicatorPressedEventArgs`, with or without the default gesture. A host passes `Anchor` to
`TryOpenMenu(line, anchor)` to open the same menu without translating the position.

An action that a provider offered without an edit, with `Data` alone, is resolved when the user chooses it.
The controller asks the provider's `ICodeActionResolver` for the edit, once and only for that action, and the
apply-edit hook receives the `WorkspaceEdit` of the resolved action. An action that carries only a command skips
the hook. After the hook applied the edit, the provider's `ICodeActionCommandRunner` runs the action's command,
so the command sees the edit applied. A hook that throws ends the action before the command with `HookFailed`.
A hook that answers `false` refused the edit: the controller logs it with the title of the action and ends the
action with `EditRefused`, without running the command.

The language-server provider implements both contracts, so a Roslyn quick fix and a LuaLS command action work
without host code beyond the apply-edit hook. A server command that answers with `workspace/applyEdit` reaches
the host through `LanguageServerFeatureProviderHooks.ApplyWorkspaceEditAsync`.

Actions are snapshots, and the controller guards them. It refuses an action when the editor's text differs
from the text of the context that the published actions were requested for, or when the action is neither one
of `Actions` nor a child of one. The apply-edit hook never receives the edit of a stale action. An action that needs the
provider is checked again after the resolution returns, because the user can type while the server computes
the edit. A second call for an action that is still running returns `AlreadyRunning` and runs nothing.

`RunAsync` returns a `CodeActionRunOutcome`, so a host with its own menu or key command can
tell the user why nothing changed. The controller logs the refusals as well.

The host's edit pipeline stays the last guard for text that changes after the hook starts. The menu presents
the snapshot that was published when it opened, and the presenter closes it whenever the controller replaces
or clears that snapshot, so its items always belong to the current set.

```csharp
using var codeActions = CodeActionControllerFactory.Create(
    editor.GetCodeEditor(),
    codeActionProvider,
    new CodeActionControllerHooks(
        BuildRequest: BuildCodeActionRequest,
        ApplyEditAsync: ApplyCodeActionAsync));

using var presenter = new CodeActionPresenter(
    editor.TextArea,
    codeActions,
    CodeActionPresentationOptions.Default);

// The margin renders the light bulb in the color of the key CodeActionMarginIconBrush and opens the menu on a left press on its line;
// set OpenOnLeftClick = false to make the host own the gesture and call TryOpenMenu directly.
editor.TextArea.LeftMargins.Add(presenter.Margin);

// Request again whenever provider state changed outside the editor (for example diagnostics).
await codeActions.RequestAsync();
```

On editor teardown, dispose the presenter and then the controller, and remove the margin from the text area.
The presenter does not own the controller, and it leaves the margin in place when it is disposed.

### Quick fixes of a diagnostic

The controller of the caret answers for the caret, but a diagnostic can lie anywhere, such as under the
pointer of a hover. `DiagnosticQuickFixControllerFactory.Create` makes a `DiagnosticQuickFixController` whose
`RequestAsync(diagnostic)` pins the diagnostic, asks the provider for the `quickfix` actions of its range with
the diagnostic in the request, and completes with whether it published any. The actions are those of its
`Controller`, a `CodeActionController` of its own. So the light bulb of the caret keeps its actions, and a
`DiagnosticQuickFixPresenter` over this controller shows the fixes in a menu where the hover popup was, and hands the
hover the hooks that ask for them. The `Quick Fix...` link of the hover then opens the same code action menu as the
light bulb, with the fixes of the hovered diagnostic:

```csharp
using DiagnosticQuickFixController quickFixes = DiagnosticQuickFixControllerFactory.Create(
    editor.GetCodeEditor(), documentUri, codeActionProvider, ApplyCodeActionAsync);

using var quickFixMenu = new DiagnosticQuickFixPresenter(editor.TextArea, quickFixes);

using var hoverPopup = new HoverPresenter(
    editor.TextArea,
    (hover, diagnostic) => RenderHover(hover, diagnostic),
    quickFixHooks: quickFixMenu.Hooks);
```

The presenter owns a menu-only `CodeActionPresenter` over `Controller`, whose margin it never adds to the editor, and
it opens that menu with `TryOpenMenu(Point)`. A host that wires the two hooks itself passes
`quickFixes.RequestAsync` as the first and a `TryOpenMenu(Point)` of its own presenter as the second.

- The diagnostic stays pinned until another diagnostic replaces it or the text changes, because its range
  addresses the text it was reported for.
- An edit unpins the diagnostic and clears what it published, and the controller refuses to run an action that
  was offered for older text.
- The marked line of `Controller` is the line the diagnostic starts on, and `TryOpenMenu(Point)` opens the
  menu without a line, because no caret line belongs to these actions.
- A newer request supersedes the one in flight: the older task completes with `false`, so a row never shows
  for a diagnostic the popup has left.
- The cancellation of the token that the caller passes to `RequestAsync` ends the task as canceled instead, and a
  token that was canceled before the call pins nothing. The hover row ignores that end, because the token is the
  one the presenter cancels when the popup changes content or closes.
- A fix that the provider offers without an edit is resolved when the user chooses it, and its command runs
  after the edit, as for the actions of the caret.
