# Per-binding source, tests and mirrors

This page holds sections 4 to 6 of the [editor sharing guide](EditorSharingGuide.md): what stays per-binding
and why, how the test source is shared, and the optional-integration mirrors.

## 4. What stays per-binding, and why

A mirrored file is shared unless its divergence is real. The pairs that stay per-binding have distinct
causes:

- **An engine drawing or measurement surface** (the engine half of `BookmarkMargin`, `ChangeMarkerMargin`,
  `LineStatusIconMarginBase` and `LineStatusMarginBase`, and the whole of `CodeActionMargin`): the body draws
  into or measures one engine's visual layers, and the geometry-figure, styled-property, and typeface-shape
  APIs differ beyond their type names.
- Their `*Property` fields are a `DependencyProperty` on WPF and a `StyledProperty<T>` on Avalonia, so the
  declaration site, its invalidation metadata, and the figure geometry all differ. Whatever reads the same in
  every engine sits in a shared partial half, `X.Common.cs`, in the margin's folder under `shared/Editor/`.
- The icon geometry of `BookmarkMargin` and `CodeActionMargin` also stays in each binding's half and does not
  go through `StreamGeometrySeam`, because that seam draws the open polylines of the renderers and of
  `FoldingChevronMargin`, while the icons fill and close their figures.
- The bulb of `CodeActionMargin` sits in the `LanguageFeatures` assembly, which cannot reach an internal seam of
  `Editor`, so a second seam would repeat the figure calls for one use.
- **An engine popup model** (`CompletionSeam`): the construction of the popup is the difference. Each binding
  builds its `CompletionPopup` over the `Popup` and the completion list of its engine, with the row template,
  the tooltip host, the placement and the engine events that move and close it. The type, its session, its
  input handler, its placement geometry and the tooltip pipeline are shared source. The engine half of each
  partial type holds what names an engine event or a popup member.

The engine-typed **public** members that stay on purpose are the margin `*Property` fields, the diagnostics
renderer, the Markdown facade, and the framework-typed host hooks; none can be re-shaped neutrally without losing the host-facing capability it
exists for.

The drawing and measurement pairs share their documentation blocks through `shared/docs/` fragments
(lever C of the [editor sharing guide](EditorSharingGuide.md#3-sharing-the-documentation-lever-c)): every block such a pair holds in common has one copy, and only the engine-only
paragraphs and exceptions stay inline, so a forked pair carries each shared block once.

The per-binding seam types (for example `CompletionSeam`) share their common member blocks the same
way, and the forked Markdown facade, scroller, and emitter pair share their common paragraphs and member
blocks (section 6).

The class remarks of the window seams stay inline, because each documents its own engine's access
model and the two share no substantive block.

An engine-neutral body that needs only a collaborator or a call-shape adapter rather than an `#if` region is
shared too:

- `LineStatusMarginBase`'s source-subscription and coalesced-invalidation state machine, its marker walk and
  its icon placement rules name no engine type, so the [one-home
  rule](ArchitectureNamespacesGuide.md#one-home-for-a-rule) decides where each lives. Each twin keeps the engine-bound
  parts, such as its property registration, the font-size and arranged-width reads, dispatcher binding, and
  paint entry point.
- `DocumentFormatterService` takes the new caret and selection from the public `EditorSelectionMapper` of
  `Editor`, and `CodeEditorNavigationExtensions.GetWordAt` takes its word from
  `IdentifierOperations.FindTokenRange` in `IdentifierRangeMode.AtOffset`. Both read the editor through `CodeEditor`, so
  no binding repeats them.
- The Markdown emitters' layout decisions are one render plan: `MarkdownRenderPlanner` builds it from the content
  model in `Nickelony.CodeKit.Markdown`, and each emitter only creates toolkit elements from its nodes.
- The Markdown block-layout metrics are internal to `Nickelony.CodeKit.Markdown`; the plan carries the values
  an emitter needs.

Inside one file, an operation with several entry points keeps one body. The asynchronous
entry points of `CodeEditorDefinitionExtensions` pass their resolver and cross-file hook to the private
`NavigateToDefinitionAsync`, which owns the snapshot capture and the applied target, and the pointer gesture calls
`GoToDefinitionAsync`. Route a new entry point through that body rather than repeating its steps.

What stays forked is what the levers cannot share: the head-to-head `*Property` declarations and font
metadata, the figure geometry, and the element emit and the engine block factory calls.

The mirrored editor test suites follow the same shape (section 5).

## 5. Sharing the test source

The mirrored editor test suites (`Nickelony.CodeKit.Editor.Wpf.Tests` / `...AvaloniaEdit.Tests` and their
`LanguageFeatures` siblings) share their bodies the same way: one test body lives under
`tests/CodeKit/Shared/Editor.Tests/` or `tests/CodeKit/Shared/Editor.LanguageFeatures.Tests/` and both suites
compile it. The helpers that these suites link live in `tests/CodeKit/TestSupport/` and in the neutral
`tests/TestSupport/`, and each project links them into its virtual `TestSupport\` folder.

Some mirrored pairs share an abstract base and keep only a thin per-binding subclass (section 5.2); some
keep one full file per binding and some files are one-sided (section 5.1).

A test project cannot list the shared tree file by file the way the library projects do. A forgotten link
would not fail the build; it would silently drop a test from one binding, so each test project includes
the whole tree with one wildcard statement instead. `LinkBase="."` shows each file in the project folder of
the same relative path, so a per-binding subclass sits beside its shared base:

```xml
<Compile Include="..\..\Shared\Editor.Tests\**\*.cs" LinkBase="." />
```

The AvaloniaEdit test projects state `<EditorEngine>Avalonia</EditorEngine>` exactly like the mirror libraries, which
defines `AVALONIA` and adds the Avalonia test packages, and the shared body opens with the same `#if AVALONIA`
header (lever B, [section 2](EditorSharingGuide.md#2-the-shared-source-shape-lever-b)). The header carries the binding's `using`
set and file-scoped `namespace`. What the test suites cannot share directly lives in the project file, as
`Using` items with an `Alias`, so every file of the project reads the same way:

- a `TestHost` alias (`WpfTestHost` / `AvaloniaTestHost`), so a call site reads `TestHost.CreateEditor(...)`
  in both builds;
- a `TestClassAttribute` / `STATestClassAttribute` alias in the Avalonia projects maps the WPF class attribute
  onto `AvaloniaTestClassAttribute`, so the attribute line and the test-body shape stay identical, as section
  7 of the [editor-binding patterns](EditorBindingPatternsGuide.md#7-bring-up-order-and-test-layering) page
  sets out. The WPF projects alias `STATestClassAttribute` to `WpfTestClassAttribute`, which runs each test on
  an STA thread and shuts the dispatcher of that thread down when the test ends.

An alias of an engine type (`Brush`, `FontWeights`) stays in the header of the file that uses it.

Only the WPF build carries the interactive-window category, wrapped at the class:

```csharp
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class ...
```

A shared test names no engine in prose or in a test name: write "the editor behavior" and
`ApplyEdit_WithEditorTarget_...`, not "the AvalonEdit behavior" and `ApplyEdit_WithAvalonEditTarget_...`, so
the bodies differ only where the engines do. A genuine API difference stays as a localized `#if` region
until the file reaches the bound of [step 2 of the shared-source shape](EditorSharingGuide.md#2-the-shared-source-shape-lever-b), and then it moves into a per-binding helper.

Where only a helper's *call shape* differs between the engines, the helper exposes one call shape in every
binding, so the shared call site needs no `#if`. Give a helper for a new shared body the same treatment
rather than adding a region at each call:

- `TestHost.TranslatePointTo` unwraps the nullable result of Avalonia's `TranslatePoint`, so
  `Navigation/TextEditorNavigationExtensionsTests.cs` reads one non-nullable call.
- `EditingTestHelpers.CreateTextArgs` builds each engine's text-input arguments, and the shared editing
  tests name that one call.
- `CreateBackspaceArgs(hostWindow, modifiers)` and `CreateKeyArgs(hostWindow, key)` take the same arguments
  in every binding, so the WPF `PresentationSource` and `FakeKeyboardDevice` plumbing stays inside the
  helper.
- `AvaloniaTestHost.PumpDispatcher` takes a nullable dispatcher and falls back to `Dispatcher.UIThread`,
  because an element's dispatcher is nullable on Avalonia, so a shared test passes an element's dispatcher
  directly.
- `DispatcherTestHelpers` has one overload set in both toolkits' twins, so a shared test can
  name the priority without naming the timeout (section 5.1 gives the cause).
- `CompletionPresenterTestHelpers` and `CodeActionTestHelpers` are declared in the `TestSupport/` folder of each
  binding test project under one type name and one member set. A setup, an assertion or an event that the
  engines spell differently lives there once, and the shared test calls it without an `#if`.
- `TestThreads.CaptureFailure` runs an action on a dedicated thread in every binding, because `Task.Run`
  can run inline on the headless Avalonia dispatcher thread, which leaves a thread-affinity check unexercised.

The presenter tests of the quick-pick popups share their body the same way, under
`tests/Toolkit/QuickPick/Shared/Presenter.Tests/`, which `Nickelony.Toolkit.QuickPick.Wpf.Tests` and
`Nickelony.Toolkit.QuickPick.Avalonia.Tests` compile with the `AVALONIA` header.

The tests of the UI-dispatcher adapters share their body under `tests/Toolkit/AsyncCoordination/Shared/Dispatcher.Tests/`, which
`Nickelony.Toolkit.AsyncCoordination.Wpf.Tests` and `Nickelony.Toolkit.AsyncCoordination.Avalonia.Tests` compile with the
`AVALONIA` header.

The conversion tests of the key-binding adapters share their body under
`tests/Toolkit/KeyBindings/Shared/Conversion.Tests/`, which `Nickelony.Toolkit.KeyBindings.Wpf.Tests` and
`Nickelony.Toolkit.KeyBindings.Avalonia.Tests` compile with the `AVALONIA` header. The class is
partial, and each project holds the engine half that names its own keys.

The tests of the sample heads share their body under `tests/Samples/Shared/Samples.Tests/`, which
`Nickelony.Samples.Wpf.Tests` and `Nickelony.Samples.Avalonia.Tests` compile with the `AVALONIA` header. Each
project declares `SampleTestHost` in its `TestSupport\` folder with the members that differ by head: `RunAsync`,
which starts the dispatcher a test runs on (a headless session on Avalonia, a pumped frame on WPF), and
`CloseWindowAsync`.

The shared half, `SampleTestHost.Common.cs`, opens the window and the workbench and waits for a
condition. `SampleWindowTestHelpers` reads the parts of the window that the toolkit decides, such as the explorer
rows, the tab groups and the tool tips, through one member set in each project.

A shared body awaits only inside the body that `RunAsync` pumps, because the WPF test runs on its STA thread and a continuation outside that pump
resumes on the thread pool. A test that asserts the behavior of one toolkit stays in the project of that toolkit.

**The shared test trees are guarded.** The wildcard include lets a dropped tree fail silently, so a
`Repository` guard test checks that every test project that compiles a shared test tree includes it with one
wildcard and keeps each of its files, with no `Compile Remove` that drops one. A shared editor test type is
declared in the flat test-project namespace that its `#if` header selects.

**Check a merged pair by reconstruction, not by a green build.** `#if` regions are placed by line position,
and a misplaced region can produce a *different* program for one binding than the forked file it replaces -
it still compiles, so nothing turns red. When you merge a forked pair into one shared file, reconstruct each
binding's branch from the shared file and compare it with that binding's forked file; a mismatch keeps the
pair forked.

### 5.1 The test forks

A mirrored pair stays per-binding either as thin subclasses of a shared abstract base (section 5.2) or as
one full file per binding. A thin subclass, one file per fork such as `Bookmarks/BookmarkMarginTests.cs`,
holds only the class attribute, the hooks, and the scenarios whose bodies genuinely differ. The full-file
pairs group by their dominant cause:

- **The window access model** (a Win32 activation hook against a deliberate no-op, because the Avalonia engine
  owns the popup): the WPF-only window-interop tests.
- **The routed-event model** (a click raised on the item container against one raised on a non-visual inline
  through the list box): each binding's `CompletionPresenterPopupTests.Host.cs` partial completes the
  shared `CompletionPresenterPopupTests` class and keeps the host-composition and interaction branches.

The dispatcher helper is a twin pair, not a fork: `tests/TestSupport/Wpf/DispatcherTestHelpers.cs` and
`tests/TestSupport/Avalonia/DispatcherTestHelpers.cs` hold one overload set, and only the usings and the dispatcher
calls differ. Every binding test project that pumps links its twin, so the base suites and the language-feature
suites pump the same way. The pair needs no `#if` because its overload difference, a struct against an optional
parameter, is a shape that one overload set covers rather than a genuine API or behavioral difference.

Further one-sided files (not forks) exist. The base editor suites hold a WPF-only test environment that disables
the UI Automation bridge, and an Avalonia-only headless-host test. The language-features suites hold the
AvalonEdit-only tooltip tests, which pin the reflected WPF tooltip member.

The test trees are the source of truth for the full set.

A fork is valid only when the difference is a genuine API or behavioral one - do not force such a pair
through `#if`. A pair whose bodies are the same modulo the engine calls uses the shared abstract base of
section 5.2.

### 5.2 The shared abstract base

When a mirrored pair's test bodies are the same but their engine calls differ, the pair does not need
interleaved `#if` regions. One shared abstract base holds every test body and the private test doubles;
each binding keeps a thin sealed subclass that supplies the class attribute and overrides a small set of
hooks. It is the `LineStatusMarginContractTestsBase` idiom applied to a binding pair.

Each base follows the same shape (one per fork, for example `LineStatus/LineStatusMarginBaseTestsBase.cs`):
the bodies that are the same modulo the hooks, plus the operation-named hooks the twins override - a draw
pass (`RunDrawPass`), an arrange-width read, marker-bounds capture, and the engine-specific assertions.

The engine-divergence facts the hooks encode stay load-bearing: WPF needs the COM single-threaded apartment
where Avalonia does not.

A scenario whose body genuinely differs stays as its own test in the subclass: a WPF
`FrameworkPropertyMetadata` flag read against an Avalonia behavioral check, or an Avalonia-only value-type
case. A scenario that observes a behavior only one engine has, such as the null-typeface checks (Avalonia's
`Typeface` is a value type) or the arrange invalidation of a margin (Avalonia's `InvalidateVisual` schedules a
render only), is compiled for that engine behind `#if !AVALONIA`, with a comment that states the divergence.
The other binding holds no placeholder test, because a test that reports inconclusive in every run pins nothing.

The base carries only the bodies that are the same modulo the hooks, and the header aliases (`Brush`,
`FontWeights`/`FontStyles`/`FontStretches`, `Pen`, `TestHost`) live in its `#if AVALONIA` header exactly
as in a lever-B file.

Rules that keep a shared base honest:

- **Name a hook for the operation, not the engine.** `GetArrangedWidth` (WPF reads `ActualWidth`; Avalonia
  reads `Bounds.Width`) reads the same at every call site where the two property reads would not.
- **Check each hook against its fork.** Each hook body makes the same engine calls its forked test made.
- **Verify by test-count parity and green suites.** A base is not a line-for-line reconstruction of either
  fork, so the reconstruct-and-compare check of section 5 does not apply. Both suites keep the same test
  count and pass.

A test that reads a dependency property's per-type metadata must force the owning type's static
registration first. The metadata override runs in the type's static constructor, and MSTest lists the
most-derived class's own tests before the base's, so a reordering can silently read the base metadata
instead of the override. Read the type's sample property, or create an instance, before the metadata read.

## 6. The optional-integration mirrors

The optional-integration packages follow the same levers, with new shared trees:

- `Nickelony.CodeKit.TextMate` holds the TextMate theme model and the scope-ranking rule engine with colors as
  `ArgbColor` (lever A), so the ranking exists once and each binding converts the resolved color and traits to
  its brush, typeface, and text decorations.
- `shared/Editor.TextMate/` holds the TextMate sources that name an engine type, one body compiled into both
  `Nickelony.CodeKit.TextMate.Wpf` and `Nickelony.CodeKit.TextMate.Avalonia` behind the
  `AVALONIA` header; its divergences are the toolkit `Brush`/`Typeface` aliases, a localized dispatcher
  adapter, and the WPF freeze/clone of the shared decoration values.
- `tests/CodeKit/Shared/Editor.TextMate.Tests/` shares the suite the same way, so both suites run one body, and
  `Nickelony.CodeKit.TextMate.Tests/` runs the ranking, selector, and color rules once in the neutral project.
- `Nickelony.CodeKit.Markdown` holds the Markdig parse and the UI-framework-neutral mapping.
- Avalonia has no `FlowDocument`, so the Markdown integration is **not** a like-for-like port: its neutral
  half is the public document model in `Nickelony.CodeKit.Markdown`, with the walk that produces it
  (`MarkdownDocumentModelBuilder`).
- The shared binding tree keeps the toolkit-typed files (the per-theme engine-resource cache, the code-block
  factory, the flow-direction, thickness and text-alignment conversions, and the highlighting installer
  delegate). The engine half of the code-block factory is an own file of each binding project.
- `MarkdownRenderPlanner` is public API of `Nickelony.CodeKit.Markdown`, compiled and tested once. It walks the
  content model once and builds a tree of plan nodes (`MarkdownBlockPlan` and `MarkdownInlinePlan`).
- The tree holds every decision the bindings would take alike: which blocks and inlines render, the
  margins, heading size and weight, list markers and indent, table cell structure, which links open and are
  keyboard stops, and which blocks lose their vertical spacing in a tight list or a table cell.
- The nodes carry numbers, strings and neutral enums only.
- Each binding keeps a **toolkit emitter** over the plan (`MarkdownFlowDocumentEmitter` for WPF,
  `MarkdownPanelEmitter` for Avalonia) plus its scroll chaining and the renderer facade.
- An emitter creates one element per node and resolves brushes and fonts from the theme, so it holds only what the
  toolkits do differently:
  - a `FlowDocument` block tree against a control tree;
  - a `Table` against a `Grid`;
  - an inline WPF `Hyperlink` against a link control;
  - the walk of a created table cell that applies column alignment through that toolkit's own nested containers.
- The emitters share their type remarks block. A plan node of an unknown kind throws, because the planner
  already leaves unknown model nodes out.
- The brush cache and the code-block factory are shared behind a per-binding brush alias and a handful of
  `#if` sites.
- The model is public and exists once, so neither binding's public surface doubles, and the mapping decisions
  live in the builder rather than in either emitter. The package grants its internals to its test project
  only, so a binding reads the model as any host does.
- The facade and the scroller keep forked code, because their public surface and mechanism genuinely differ, but
  share their common prose through `shared/docs/` fragments (for example `MarkdownRenderer.xml`).
- The facade's common steps (line-terminator normalization, the whitespace test, the guarded render, and the
  plain-text fallback) run in the shared `MarkdownRenderPipeline`, and the fallback of a single failing block
  runs in `MarkdownBlockFallback`, which each emitter calls for every block.
- `Nickelony.CodeKit.Markdown.Tests/` runs the UI-framework-neutral tests (the model mapping, the block-text
  normalization, the render planner and its layout, and the theme and options) once in the neutral project.
- `tests/CodeKit/Shared/Editor.Markdown.Tests/` holds the tests of the toolkit-typed render helpers,
  and the viewer-level renderer, global-highlighting, and code-block-editor scenarios; every binding
  suite compiles it.
- The same folder holds `MarkdownRendererTestsBase`, the shared abstract base of section 5.2 for
  the rendered-content scenarios: the content, theme, code-block, highlighting, link, and wheel-routing
  scenarios that both content models share are declared once.
- Each binding's `MarkdownRendererTests` answers probes that read its own content tree (a `FlowDocument` or a
  control tree) or raise its own input event into engine-neutral values.
- A scenario that reads one content model's own structure, such as a flow-document block, a routed hyperlink
  event or a control's pointer handler, stays in that binding's partial class - a split of the same kind section
  5.1 records for the editor suites.

The lever-B prose rule bites hardest here: the shared Markdown files must not name a toolkit, so they say
"the editor's" and "the toolkit" rather than "WPF" or "AvalonEdit". A decision only the toolkit can make
(a font-size cap, a brush type, a control type) stays in the emitter; everything the bindings would
decide the same way lives in the shared walk.
