# Editor usage guide

This guide is for a host consuming a `Nickelony.CodeKit` editor binding. The WPF binding is
`Nickelony.CodeKit.Editor.Wpf`; the cross-platform binding is `Nickelony.CodeKit.Editor.Avalonia`. Both
expose the same surface over their engine's editor control, except where the engine forces a difference.

`TextEditorNavigationExtensions.TryMoveCaretToPointerPosition` shows where the engines differ. WPF reads the
ambient mouse position, and Avalonia takes the `PointerEventArgs` that carries the position. Both move the
caret only for a position inside the text view, so a pointer over a margin or a scroll bar leaves it. The
wiring below reads the same in either.

The sample hosts wire these services to a running editor: see
[`SampleEditingFeatures`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Editing/SampleEditingFeatures.cs) for typing assistance and
[`SampleLineStatus`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Editing/SampleLineStatus.cs) for bookmarks and change markers.

The [editor-binding guide](EditorBindingGuide.md) covers the structure of the binding packages and adding a
new binding.

- The [margins and visuals page](EditorUsageVisualsGuide.md) owns the bookmarks, change markers, folding
  chevron, diagnostic underlines, gutter, line height, bracket and character marks, highlighting, and the
  theme keys that color the visuals.
- The [editing behaviors page](EditorUsageEditingGuide.md) owns the indentation, line commands, line
  terminators, pasted blocks, wheel zoom, and save pass.

## Imports

Each feature has a namespace in the neutral `Nickelony.CodeKit.Editor` package and one in the binding, so
wiring one feature imports both. A host that wires several features declares the imports once in a
`global using` file. This one serves a WPF host that uses the features of the three usage pages, and an Avalonia
host writes `Avalonia` in place of `Wpf`:

```csharp
global using Nickelony.CodeKit.Editor;
global using Nickelony.CodeKit.Editor.AutoClosing;
global using Nickelony.CodeKit.Editor.Bookmarks;
global using Nickelony.CodeKit.Editor.Brackets;
global using Nickelony.CodeKit.Editor.Editing;
global using Nickelony.CodeKit.Editor.Formatting;
global using Nickelony.CodeKit.Editor.Highlighting;
global using Nickelony.CodeKit.Editor.Indentation;
global using Nickelony.CodeKit.Editor.LineEditing;
global using Nickelony.CodeKit.Editor.LineStatus;
global using Nickelony.CodeKit.Editor.Wpf;
global using Nickelony.CodeKit.Editor.Wpf.AutoClosing;
global using Nickelony.CodeKit.Editor.Wpf.Bookmarks;
global using Nickelony.CodeKit.Editor.Wpf.Brackets;
global using Nickelony.CodeKit.Editor.Wpf.Diagnostics;
global using Nickelony.CodeKit.Editor.Wpf.Highlighting;
global using Nickelony.CodeKit.Editor.Wpf.Indentation;
global using Nickelony.CodeKit.Editor.Wpf.LineStatus;
global using Nickelony.CodeKit.LanguageFeatures.Controllers.Formatting;
global using Nickelony.CodeKit.LanguageFeatures.Formatting;
global using Nickelony.CodeKit.LanguageFeatures.Wpf.Formatting;
global using Nickelony.CodeKit.Text.Editing;
```

The [package import map](ConsumerIntegrationImportMap.md#packages-and-imports-by-feature) lists the namespaces
of every other feature.

## The editor contract

An editor feature that needs only the text, the caret, the selection or the view of an editor takes a `CodeEditor` of
`Nickelony.CodeKit.Editor`, and not the control of an engine. The binding gives the contract over its control, and
`GetCodeEditor` returns the same adapter for the same control every time:

```csharp
TextEditorAdapter codeEditor = editor.GetCodeEditor();   // a CodeEditor; editor is the TextEditor of the engine
TextEditor control = codeEditor.Engine;                   // the control again, for a renderer or a margin
```

- **The adapter holds the control and the engine types.** `TextEditorAdapter.Engine` is the control, so a renderer, a
  margin, a colorizer or an element generator still reaches the engine. Those extension points, and the constructors
  of the controls, are bound to the engine and take its types.
- **The editing extensions and services work on the contract.** The programmatic edits, the indentation and
  line commands, the comment and formatting services, the navigation locations and the context document take a
  `CodeEditor`, so the examples of the [editing behaviors page](EditorUsageEditingGuide.md) call them on
  `codeEditor`. What reads the engine's input or layout keeps the engine types: mapping a point of the screen
  to an offset, the auto-closing service, and the renderers, margins and colorizers.
- **A navigation location is planned, then applied.** `ApplyLocation` plans the selection, the caret and the line to
  reveal with `NavigationLocationPlanner`, which returns a `NavigationLocationPlan`, and applies the plan through the
  members of the contract.
- **The members are the ones the features read.** They cover the dispatcher, the text and its snapshot, the edit
  target, the caret, the selection, the lines, the view, the indentation options, and the events that follow a
  replaced document, an edit, the caret, the selection and the scroll position. Every member runs on the thread of
  the dispatcher, and every event is raised there.
- **The adapter subscribes on demand.** It subscribes to the control only while an event has a handler, so an
  adapter that nobody listens to adds no handler to the control or its document.
- **A host with another control derives from `CodeEditor`** and implements every abstract member. A member added after
  the first release is virtual with a default, so a derived class keeps compiling.
- **A seam that also serves something other than an editor stays an interface.** `ITextEditTarget` and
  `ITextEditVersionSource` belong to the text model, and a view of a document that shows no editor implements
  them when it takes part in the edit-target contract below. `IChangeNotificationSource` is implemented by the
  trackers and the controllers that feed a margin. `IEditorContextDocument` describes a document that an
  editor shows or a store holds.

## Thread affinity

The editor-facing helpers, services, margins, and renderers are called on the UI thread that owns the
editor, like all engine document access. The documented cross-thread exceptions are the members whose
own documentation states the rule: a `TextDocumentSnapshot` may be read from any thread after it is
captured, and `UnsavedChangesTracker.SetSavedText` may be called from any thread.

`UnsavedChangesTracker.Changed` is raised on the thread that caused the change. For an edit it arrives
inside the document's own change notification, so a subscriber must not edit the document synchronously
(the engine rejects a change inside another change).

Shared controller code marshals across the boundary through the engine-neutral
`Nickelony.Toolkit.AsyncCoordination.Threading.IUiDispatcher` interface. `Nickelony.Toolkit.AsyncCoordination.Wpf` and
`Nickelony.Toolkit.AsyncCoordination.Avalonia` adapt it: `UiDispatcher.From(dispatcher)` wraps a specific dispatcher,
and `UiDispatcher.FromCurrent()` wraps the calling thread's dispatcher on WPF and `Dispatcher.UIThread` on Avalonia.

## Lifecycle

- A margin detaches when it is removed from the editor's margins: the source-notification subscription
  ends with the text-view connection.
- `UnsavedChangesTracker` and `TextDocumentLineStateCache<TState>` dispose optionally. Both keep working
  without disposal, and a disposed instance degrades to reporting no marked lines or `default` states
  instead of throwing from a render pass. A write to a disposed instance still fails:
  `UnsavedChangesTracker.SetSavedText` raises `ObjectDisposedException`.
- `AutoClosingSession` subscribes only to the editor and its text area, so an editor that is dropped takes the session
  along. `Dispose`, which is idempotent, stops the handling while the editor lives.
- Without a document, the editing helpers throw `InvalidOperationException` ("The editor has no document
  assigned."), and the auto-closing handlers report no action.
- The read-only members report that nothing is there: `GetMarkedLineNumbers` returns an empty list,
  `TryGetOffsetFromPoint` returns `false`, and the bookmark tracker reports no bookmarks.

## Programmatic edits and the edit-target contract

The editing operations apply through an optional `ITextEditTarget`, the interface of the Text package for a
target that owns a document store. The generic helpers stay reusable, and a host wires the target where it
needs it. With no target, edits apply directly to the editor's document through the built-in target of
`CodeEditor.EditTarget`. With a target, the edit goes through it.

A host-supplied target must satisfy the contract:

- It holds the same content as the editor's document when the call is made.
- It applies synchronously; the document is updated before the call returns.
- The whole batch is a single undo step, or the target documents its own granularity; the built-in target
  applies one undo step.
- A target that is not the built-in one may raise its notifications per operation. The built-in target
  replaces the span the batch covers in one document change, so a `Changed` handler of the document runs once
  per batch, and the engine's anchors still move per operation.

The requested caret and selection offsets are clamped to the editor's current document length, not to the
target's content. A target that does not update the editor's document leaves that length stale, so the
host sets the view state after it publishes the change.

The built-in target of `CodeEditor.EditTarget` derives its change stamp from the editor's current document, so a
document swap, including clearing the document, invalidates a batch prepared against the previous
document once `CaptureVersion` observes it. It holds no event subscriptions. `Text` and `CaptureVersion` never
throw: an editor without a document reports empty text, and the stamp changes only when `CaptureVersion`
or an apply observes a change. `ITextEditVersionSource` offers the one read, `CaptureVersion`, which observes the
editor; a type that wants a cheap read of the last stamp keeps it on its own type.

For an editor without a document, the built-in target's `Apply` throws `InvalidOperationException`, and its
`TryApply` reports `false`, unless the batch is entirely no-ops. A batch of no-ops changes neither the
document nor the undo stack, so it needs no document.

The same optional target is exposed by the other editing surfaces:

- `LineCommentService.ApplyEdit`, `BlockCommentService.ApplyEdit` and `DocumentFormatterService.FormatDocument` route comment
  transformations and whole-document formatting through it; the formatter receives the editor's text, and
  `FormatDocument`, `LineCommentService.ApplyEdit` and `BlockCommentService.ApplyEdit` throw
  `InvalidOperationException` before they edit when the target's content differs from the editor's document.
- `CodeEditorEditingExtensions` exposes it on its replacement operations; its selection and caret helpers
  act on the editor directly, so a host that owns its documents must observe those calls and keep
  its own content in sync.
- `AutoClosingService.HandleTextEntering` and `TryDeletePair` apply the typed pair (or the pair
  deletion) through it as one batch, so a single undo removes or restores the whole pair.
- `TryDeletePair` belongs in a tunneling key-down handler (`PreviewKeyDown` on WPF, a tunneling `KeyDown` handler on
  Avalonia), because the text area marks Backspace handled in its own bubbling handling and the method then does
  nothing.

`AutoClosingSession` connects a service to the typing of one editor, so a host writes no handler:

```csharp
var autoClosing = new AutoClosingSession(editor, options);  // dispose it to stop the handling
autoClosing.Options = optionsOfTheNewLanguage;              // on a change of language
```

It handles `TextEntering` and a tunneling key-down, and passes its `EditTarget` to both calls. A `TextEntering`
handler that must see the input first, such as a host's own commit of an AvalonEdit or AvaloniaEdit completion
window, subscribes before it. The `CompletionPresenter` of the language features needs no particular order, because it commits on the
preview text-input stage, as the [completion guide](EditorLanguageFeaturesCompletionGuide.md) describes. A host that
needs the `AppliedAutoClosing` of each input calls the service from handlers of its own.

`AutoClosingService.HandleTextEntering` ignores an input event that is already handled and an editor without a
document. The rest of its behavior:

- **An insert action** applies the typed text and the closing text as one edit, keeps the caret between them, and
  marks the event handled. A refused insertion at the caret, which the editor's read-only section provider
  decides, leaves the event unhandled.
- **A non-empty selection is wrapped** and stays selected, unless `AutoClosingOptions.SurroundMode` or the
  `WrapSelection` of the pair keeps its kind from wrapping. A whitespace-only selection, a selection that only
  repeats the typed quote text, and a selection the provider will not replace wholesale fall through to normal
  text input.
- **A column selection** wraps each of its non-empty parts in the same edit and stays a column selection over
  the enclosed text. The same cases fall through when taken over its parts.
- **A skip action** moves the caret past the existing closing text and marks the event handled without changing
  text or involving a target. It is ignored when a selection is active.
- **A handled event raises no `TextEntered`.** A host that reacts to typed characters, such as a completion or
  signature-help trigger, must therefore also react to a result whose action is not `None`.

`TryDeletePair` removes the pair as one edit when the opening token ends at the caret and its closing text
starts there, and `AutoClosingOptions.PairDeletionTracking` decides whether the pair qualifies. It does nothing
when the event is already handled, the key is not Backspace, a Ctrl or Alt modifier is held, the editor has no
document or has an active selection, or the editor's read-only section provider refuses the deletion.

`FormattingService` in `Nickelony.CodeKit.LanguageFeatures.Controllers` is the formatting service for a
provider: it asks an `IFormattingProvider` to format the document, which answers a list of `TextEdit` for the
document of the request, converts the answer's line and character edits to offsets, validates them as one batch, and
hands the batch to `IDocumentFormatterService.ApplyEdits`.
It reports the result as a `FormattingOutcome` instead of throwing for a provider's answer. An editor without
a document still throws `InvalidOperationException`. An edit the user makes while the provider works makes the
outcome `Stale`, so the answer never overwrites it. A token canceled before the edits are applied makes it
`Canceled`.

The same service formats a part of the document. `FormatRangeAsync` asks an `IRangeFormattingProvider` to format a
`TextRange`, and `FormatOnTypeAsync` asks an `IOnTypeFormattingProvider` to format around the caret after a character
was typed. Both apply the answer with the rules above, so the answer to an earlier keystroke is dropped as `Stale`
once the document moved on.

`AttachOnTypeFormatting` is an extension of `FormattingService` in the engine package of the language
features. It requests the on-type formatting for a text editor until the returned subscription is disposed:

- The characters come from a provider that implements `IOnTypeFormattingTriggerCharacters`, a list of `char`
  values, and a provider without it triggers on nothing. `LanguageServerFeatureProvider` implements it from the negotiated
  `documentOnTypeFormattingProvider` capability: the first trigger character, then the further ones, without an entry of
  more than one character.
- A later trigger cancels the request of the earlier one, and disposal cancels the one in flight.
- A fault of the provider goes to the optional `reportFault` callback, or is logged as a warning through the optional
  `logger` when there is no callback, because no caller awaits a request that a keystroke started.

A line number passed to `SelectLine` or `ReplaceLine` is one-based and must name a line of the document, or the call
throws `ArgumentOutOfRangeException` before it changes anything.

`AutoClosingService`, `LineCommentService`, and `BlockCommentService` are sealed classes that a host composes
once per editor, and a host normally composes `AutoClosingSession`, which owns an `AutoClosingService`, instead of
the service. `IDocumentFormatter` is the interface that a host implements to format with a formatter of
its own. Fixed behavior is a static helper class; behavior a host may substitute per editor is an instance
service behind an interface.

## Host-owned defaults and engine-neutral contracts

"Host-owned" describes a type or authority the consuming host supplies and the package never creates itself.
Where the package needs a starting point, it ships a documented default the host overrides: the margin
geometry and metrics, and the default auto-closing pairs. The colors are theme keys, which the [editor and
drawn-surface keys](ThemingEditorKeysGuide.md) page owns.

- `BookmarkSidecarStore` requires the sidecar extension to be supplied by the host (for example
  `.bookmarks`) and uses it for every sidecar it reads or writes.
- `NavigationLocation` equality compares the document by `DocumentUri` equality, which is ordinal over the
  normalized text; `IsEquivalentTo(other, identity)` compares documents under the `DocumentIdentityPolicy` of the
  host.
- The `AutoClosingOptions` in the `Editor` package default to the language-neutral pairs (parentheses, braces,
  brackets, double quotes, and single quotes); language-specific tokens such as angle brackets and backticks
  are opt-in through `AutoClosingPair` presets, and quote-like pairs are configured explicitly with
  `AutoClosingPair.Kind`.
  - Auto-closing applies when the character after the caret is the end of the text, whitespace, a character that
    starts or ends a string or a comment (when `AutoClosingOptions.GetScopeAt` is set), or a character of the
    pair kind's default auto-close-before preset (`AutoClosingOptions.DefaultBracketAutoCloseBefore` or
    `...DefaultQuoteAutoCloseBefore`).
  - `AutoCloseBefore` replaces that preset rather than narrowing it, so an empty set admits only whitespace, the
    end of the text, and those string and comment boundaries.
  - Skipping existing closing text and Backspace pair deletion default to
    `AutoClosingTrackingMode.TrackedOnly`. Under that mode, both apply only to closing text the service
    inserted and tracked itself. A host that applies resolutions through its own edit path selects
    `Always` or `Never` instead.
- The engine-independent contracts live in the engine-neutral `Nickelony.CodeKit.Editor` package:
  `IIndentationPolicy`/`IndentationRequest`, `BookmarkSidecarStore`, and `LineCommentPlanner`.

## Provided by the engine

Some editor features need no bridge. Engine-provided features such as search, folding, and current-line
highlighting are installed directly on the editor, not wrapped by the bindings.
