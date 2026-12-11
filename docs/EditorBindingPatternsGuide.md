# Editor-binding patterns

This page holds sections 6 to 8 of the [editor-binding guide](EditorBindingGuide.md): the patterns a binding
copies, the bring-up order and test layering, and what a binding does not port.

## 6. Binding patterns to copy

### 6.1 Snapshot over the editor document

`TextDocumentSnapshot` implements the Text `ITextSnapshot`: it captures an immutable document snapshot on
the document's owner thread and stays readable from any thread. Line metadata is materialized lazily from
a full text copy on first line access, so keystroke-rate code reads only `TextLength`/`GetCharAt`.

The auto-closing resolver reads only those two members; the line-comment planner accepts the
materialization because toggling is a user-rate command. Copy both the shape and the cost discipline.

### 6.2 Edit target over the editor document

The adapter creates a `TextEditorEditTarget`, which implements `ITextEditTarget` and its version contract, and
hands it out as `CodeEditor.EditTarget`. The editing operations of `Editor` accept an optional host target and
apply through that target over the document when none is supplied. The [editor usage
guide](EditorUsageGuide.md#programmatic-edits-and-the-edit-target-contract) section on the edit-target
contract states what a host target must guarantee.

### 6.3 The resolve/apply split

Every per-keystroke or per-command transform follows the same shape: capture a snapshot, call the neutral
planner or resolver (`LineCommentPlanner`, `AutoClosingPlanner`, `IDocumentFormatter`), then
apply the result through the edit target.

The binding keeps only input glue, read-only policy, document edits, and insertion tracking
(`LineCommentService` in `Editor` and `AutoClosingService` in the binding are the references). `DocumentFormatterService` keeps the
same split: `EditorSelectionMapper` decides where the caret and the selection go, and the service applies
the result. If a new feature needs text-only logic that does not exist yet, add the planner to `Editor` with
this shape instead of keeping logic in the binding.

### 6.4 Margin over a line-status source

A margin takes an `ILineStatusSource` from `Editor`, draws a marker for each one-based marked line (scaling with the
editor's font metrics), and subscribes to `IChangeNotificationSource` when the source implements it to
invalidate itself. The `LineStatusInvalidationGate` of `Editor` owns that subscription and coalesces the invalidations
of a margin into one posted action, so a margin supplies only its connection check, its invalidate callback and
its dispatcher post.

`UnsavedChangesTracker` is the reference source for unsaved-change lines (built on `LineDiffer` of `Nickelony.Toolkit.TextDiff`); the
bookmark family shows the same pattern with persistence through an `IBookmarkStore` of `Editor` (the host takes
`BookmarkWorkspaceStore` or `BookmarkSidecarStore`).

### 6.5 Request lifecycle and dispatcher marshaling

Controllers run each request through `RequestLifetime` of `Nickelony.Toolkit.AsyncCoordination.Requests`, which owns one `LatestRequestGate`
and gates it on the controller's disposal. Its `RunAsync` admits the request only while the controller is alive,
awaits the work, and applies the result only while the controller is still alive. The controller's apply step
then runs on its dispatcher and checks the generation that `RequestLifetime` counts, so a result that a newer
request, a cancellation, an invalidation or a context change made stale is dropped.

A host that completes a request itself, outside a controller, admits it with the gate's `Begin` and validates
it with `CanPublish`, using the `RequestHandle` that admission returns; `IsCurrent` alone also accepts a
canceled request. The [language-features guide](EditorLanguageFeaturesGuide.md#request-coordination-semantics)
section on request coordination semantics defines how each controller cancels and rejects requests, and the
[async coordination guide](AsyncCoordinationGuide.md#request-coordination) defines the continuation context
and cancellation-source ownership of `RunAsync`.

Debounce input through `DispatcherDebouncer` (`Nickelony.Toolkit.AsyncCoordination.Threading`), marshal results to the UI thread explicitly
through the `IUiDispatcher` (`Invoke`/`InvokeAsync`), and expose state through the controller's state records
(`CompletionPresentationState`, `SignatureHelpPresentationState`). The hover controller exposes no
state, for the reason the [language-features guide](EditorLanguageFeaturesGuide.md#feature-slices) gives.

### 6.6 Signature parameter highlight

Signature help delivers parameter entries (`ParameterInformation`), each with a pre-resolved label
and, when the provider resolved it from the protocol's label-offset form, an exact
`TextRange` (`LabelRange`). Highlight the active parameter by the range that
`SignatureInformation.GetParameterLabelRange` returns for its index
(`SignatureHelpInformation.ActiveParameterIndex`); it returns `LabelRange` when it is present.

When the range is absent, the provider contract only guarantees that the label is a plain-text fragment of
`SignatureInformation.Label`, so `GetParameterLabelRange` locates the label text inside the signature label by search,
starting after the span of the previous parameter, and for the first parameter after the signature name (the run of
letters, digits and underscores at the start of the label, unless a comma, a semicolon or the end follows it). A match
counts only where it is not glued to word characters, so `Slot` resolves to the argument and not to the `Slot` inside
`AnimationSlot`; a label that starts or ends with punctuation (`...`, `[x]`) checks only its word sides. When no
whole-word match exists, the search retries from the start of the label for every parameter until one is located, and
then falls back to a plain ordinal search from the end of the previous parameter (or the label start), so a label that
resolved before still resolves. The list is resolved twice, skipping the name and from the label start, and the skipping
result is kept unless the other locates more parameters, so a label without a name (`x = 1, y = x`, `int x, int y`)
keeps its parameters; a label that stays ambiguous (`a -> a -> a`) needs explicit `LabelRange` values. A plain label can
repeat (`f(a, a)`) or appear earlier in the label, so the search is a fallback, not an exact position.

When a label cannot be located (for example because the server omitted parameter text from the signature
label, or because the provider left the label blank), `GetParameterLabelRange` returns `null`. Present the
signature without an active-parameter highlight then, instead of guessing a range. An empty label is never
locatable, so it is treated as unresolved rather than matched at position zero.

### 6.7 Log event ids

A binding package that logs through `LoggerMessage` takes its event ids from the block that the log event ids
registry of the [architecture guide](ArchitectureGuide.md#log-event-ids) lists for it.

### 6.8 Factory over a neutral controller

A controller whose request logic names no engine type lives in `Nickelony.CodeKit.LanguageFeatures.Controllers`. When
the facts it reads are in the `CodeEditor` contract, its factory lives there too and takes a `CodeEditor`, so no
binding writes it: `CodeActionControllerFactory`, `DocumentSymbolControllerFactory` and
`SelectionRangeControllerFactory` are the reference.

A controller that reads a fact the contract does not carry, such as the offset under the pointer, takes it through a
source or a delegate, and a binding writes one factory per such controller. The factory adapts the text area's
dispatcher to `IUiDispatcher`, builds the engine source (`IHoverPointerSource`) or the caret delegate, and creates the
controller. It disposes the source when the controller's constructor throws, because the controller owns the source
only once its constructor returns.

A source that subscribes to the text area is built after the thread check, so a call from another thread
subscribes to nothing. `HoverControllerFactory` is the reference. `DiagnosticsControllerFactory` passes the
editor's facts as hooks instead of a source, so its `Detach` hook releases the text-area subscriptions and the
renderer when the controller is disposed.

## 7. Bring-up order and test layering

Dependency-respecting order (each step builds on the previous):

1. Snapshot and document adapters (section 6.1) - the foundation everything else reads.
2. Edit-target adapter and the editing/line operations (section 6.2).
3. Services that compose neutral planners: auto-closing, line comments, formatting,
   indentation bridge.
4. Navigation helpers over `NavigationLocation`, plus the mouse helpers.
5. Line-status margins, the unsaved-changes tracker, and the bookmark family with
   store persistence.
6. Diagnostics renderer, fed from the neutral diagnostic projection.
7. Language features: completion first (popup presenter, themes, item bridge, hooks), then
   the factories of the neutral controllers (section 6.8), the diagnostics factory among them, with the hover and
   signature-help presenters, the code-action presenter, definition navigation, and the semantic-token colorizer.
   - The hover and signature-help presenters own how their popups anchor and close.
   - The completion controller and the presenter overload of the signature-help factory open on typed
     characters by default, through the internal `TypedTextSession`, which reports a character after its
     input applied (see [typing triggers](EditorLanguageFeaturesCompletionGuide.md#typing-triggers)).
8. Host wiring: key gestures, and which popup wins when two compete, stay host policy - the
   repository's `Nickelony.Toolkit.KeyBindings` package (with
   `Nickelony.Toolkit.KeyBindings.Wpf` for WPF hosts and `Nickelony.Toolkit.KeyBindings.Avalonia` for
   Avalonia hosts, and its UI-framework-neutral `DesktopKeyDisplayTextFormatter` for
   desktop-convention display text) or the
   host's own command code.

**A third engine.** The `#if AVALONIA` header of a shared file selects between two values, the Avalonia branch
and the WPF `#else`, so a shared file does not compile for a third engine as it stands. A third engine takes these
steps:

1. Add its binding and test projects. Each states its name once in `<EditorEngine>`, and `Directory.Build.targets`
   defines a symbol for the new value, as it defines `AVALONIA` for `Avalonia`.
2. Give every shared file a third branch: an `#elif` for the new symbol between the two branches of its header, or,
   where the body diverges, an own file of the new project by the
   [sharing order](EditorSharingGuide.md#2-the-shared-source-shape-lever-b).
3. Write the seams, the forks and the partial halves of the new project with the member names of the existing ones,
   so the shared code calls them unchanged.
4. Add the engine to the lists the guards read, `ProjectGraph.Engines` and the families of `EngineParityGuardTests`.
5. Follow the bring-up order and the test layering of this section.

**Files that would fork first.** A third binding forks the files whose bodies carry engine-shaped structure
rather than a type-name alias or a localized call shape, and forking one is an expected porting step. The
drawing and measurement margins and the window and tooltip access pairs are listed in section 4 of the
[per-binding source, tests and mirrors](EditorSharingPerBindingGuide.md#4-what-stays-per-binding-and-why)
page, and the Markdown facade, scroller, and emitter in its [section
6](EditorSharingPerBindingGuide.md#6-the-optional-integration-mirrors).

Only the engine-shaped body forks; the neutral decision logic it drives stays in `Text`/`Editor`/`LanguageFeatures`.

Test layering:

- The neutral logic is already covered in `tests/CodeKit/Text/Nickelony.CodeKit.Text.Tests`,
  `tests/CodeKit/Editor/Nickelony.CodeKit.Editor.Tests` (`AutoClosing`, `Comments`, ...),
  `tests/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures.Tests` and
  `tests/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures.Controllers.Tests`; a new binding does not re-test or
  duplicate those suites.
- Binding suites test only the adapters, factories and presenters: document
  application, edit targets, selection restoration, margin invalidation, and what the engine half of each
  feature reads and shows.
  `tests/CodeKit/Editor/Nickelony.CodeKit.Editor.Wpf.Tests` and
  `tests/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures.Wpf.Tests` are the reference suites, and
  their `tests/CodeKit/Editor/Nickelony.CodeKit.Editor.Avalonia*.Tests` mirror covers the same shape.
- Pin the toolkit UI thread: the AvalonEdit suites use MSTest `[STATestClass]` because WPF controls need
  STA. The AvaloniaEdit mirror runs its bodies on the Avalonia UI thread through the shared
  `AvaloniaTestHost` (`Avalonia.Headless`), whose `[AvaloniaTestClass]` dispatches each test method.
- Tests live in flat per-package namespaces; filter by type-name prefix, for example
  `--filter "FullyQualifiedName~LineComment"`.

## 8. Do not port

- Host-owned behavior: key gestures such as Ctrl+Space, the choice of which popup wins when two compete, the
  scope at the caret (`CompletionControllerHooks.GetScopeAt`), and undo grouping are host code, not binding surface.
- How a hover or signature-help popup anchors and closes, and which typed characters open completion and
  signature help, are binding surface, which the presenters and the completion controller own.
- Workspace-edit application is not binding surface either: `WorkspaceEditApplier` of
  `Nickelony.CodeKit.Documents.Views` applies a language-server edit to every view of the documents it names.
- Composition is host code too. A binding offers a type per feature, and a feature that hooks the typing of one
  editor comes as a session such as `AutoClosingSession`. No binding offers an object that installs the auto-closing,
  the trackers, and the margins in one call, a one-call workspace setup, or a lookup that picks a language server by
  file extension.
- Each host composes those pieces, as the base package readme shows, because the pieces a host installs and their
  order differ between hosts.
- The document packages (`Nickelony.CodeKit.Documents`, `Nickelony.Toolkit.QuickPick.Files`,
  `Nickelony.CodeKit.Documents.Views`) are independent of editor bindings; combine them with a binding in host code.
- Never fork neutral logic into a binding. Extend `Text`/`Editor`/`LanguageFeatures` with the
  resolve/apply split (section 6.3) so every binding benefits.
