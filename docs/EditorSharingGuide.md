# Editor sharing guide

The editor bindings keep one copy of every file, test, and documentation block they have in common: a file
under `shared/` is compiled into each package that needs it through a `<Compile>` item, and a test file that
two suites share lives under `tests/CodeKit/` the same way.

This guide says when a piece is shared that way, how a shared file is shaped, and which pieces stay
per-binding. The tier model and the pieces a binding reuses and writes are in the [editor binding
guide](EditorBindingGuide.md), and the [architecture guide](ArchitectureGuide.md) owns the reasons, in its
[one home for a rule](ArchitectureNamespacesGuide.md#one-home-for-a-rule) and
[internals](ArchitectureGuide.md#internals) sections.

- [Per-binding source, tests and mirrors](EditorSharingPerBindingGuide.md) owns what stays per-binding,
  how the test source is shared, and the optional-integration mirrors.

| Sections | Page |
| --- | --- |
| 1. Levers for sharing, 2. The shared-source shape (lever B), 3. Sharing the documentation (lever C) | This page |
| 4. What stays per-binding, and why, 5. Sharing the test source, 6. The optional-integration mirrors | [Per-binding source, tests and mirrors](EditorSharingPerBindingGuide.md) |

## 1. Levers for sharing

| Lever | Mechanism | Use when |
|---|---|---|
| **A. Move down a tier** | The type exists once, in a neutral package | The type uses no engine type at all |
| **B. Share the source** | One file under `shared/Editor/`, linked into every binding, with an `#if` header that selects the namespace and the engine `using` | The body is identical modulo the engine namespace |
| **C. Share the doc text** | `<inheritdoc/>` on a contract member, or an `<include>` fragment for prose that cannot move with code | The code must stay per-binding but its prose repeats |

Prefer A, then B, then C. Lever A removes the duplicate type entirely; lever B removes the duplicate
file; lever C leaves both files and removes only the repeated text.

A type moves down a tier when it names no engine type. The [one-home
rule](ArchitectureNamespacesGuide.md#one-home-for-a-rule) says where a rule that two families need lives.

Lever A extends to shared helpers:

- An engine-free type that needs a dependency `Editor` must not take moves to a neutral package beside `Editor` that
  can hold it; `Nickelony.CodeKit.Markdown` is the worked example
  ([tier model](EditorBindingGuide.md#1-the-tier-model-and-dependency-direction)).
- An engine-free helper that several packages need becomes public API of the lowest package they reference,
  with a direct test: `NumericValidation` is `CodeKit.Text.Validation` and `TextMatchProbe` is `CodeKit.Text`.
- The helpers that `Editor` reads from the text model, such as `LineTerminatorProbe` and `TextLineEnumerator`, are
  public API of `Nickelony.CodeKit.Text` for the same reason.
- A helper that a package outside `CodeKit` needs lives in a `Nickelony.Toolkit.*` package that both reference, with
  its own tests: `ActionSubscription`, `CallbackContainment`, `DispatcherDebouncer` and `StopGate` are in
  `Nickelony.Toolkit.AsyncCoordination` ([one home for a rule](ArchitectureNamespacesGuide.md#one-home-for-a-rule)).
- A helper that only the language-features bindings use, such as `CompletionPopupSizing`, is editor source of its
  slice: it sits in `shared/Editor.LanguageFeatures/Completion/` and declares the binding namespace in its `#if`
  header.
- Every helper that stays linked has a direct test in an assembly that compiles it.
- An `internal` helper that belongs to one editor feature takes that feature's binding namespace through an
  `#if` header (`MarkedLineWalker` in `...LineStatus`).
- A **public** type takes its feature's binding namespace through an `#if` header, so the type compiled
  into every binding does not collide (`CS0433`) for a consumer that references both; `HoverControllerFactory` in
  `...Hover` is the worked example.

Placement rules a new binding follows:

- `IBookmarkSource` and `IBookmarkToggler` are `Editor.Bookmarks` contracts, because they name only `Editor` types.
- The engine-free completion contracts and the `RegexHighlightingDefinitionOptions` record are neutral types
  (lever A), so a binding declares neither and their surface stays symmetric in both builds. A binding that
  maps items to custom completion data implements the completion contracts, and its regex-highlighting
  factory takes the `Editor` options record.
- The Markdown content model lives in the `Nickelony.CodeKit.Markdown` project as public API, not in
  `shared/Editor.Markdown/` source compiled twice, and so do `MarkdownRenderTheme` and
  `MarkdownRenderOptions`, because neither names an engine type.
- The theme carries a neutral `MarkdownFlowDirection`, and the one engine-typed callback, the code-block
  highlighting installer, is an argument of the renderer entry points.
- The render planner and the plan nodes it builds are public API of that package as well, because the emitters of
  the bindings read them; the block-layout metrics stay internal to the package, so a visual tweak is not a
  contract.
- `RangeReplacementRequest` names no engine type, yet it stays shared source under `shared/Editor/` as an internal
  type of each binding, because only shared binding code reads it.
- A neutral package would have to make `RangeReplacementRequest` public for the bindings to see it, and a type no
  host needs does not join the surface ([internals](ArchitectureGuide.md#internals)).
- The block-text normalization stays inside the model package and reaches the code-block factory through
  `MarkdownCodeBlock.NormalizedCode`.
- The shared Markdown binding tree holds only the files that name an engine type, because each Markdown `.csproj`
  links the whole tree with one wildcard.
- Test hooks stay in their own `*TestHooks.cs` file, for example `DocumentStoreTestHooks`, even
  when the type has a single member; do not fold them into the shipping type's file.
- A hook marks an interleaving point only. State that a test reads is an `internal` property of its owner
  (`CompletionPresenter.IsTooltipUpdatePending`), and a dependency that a test replaces is a constructor
  parameter (the show action of `CompletionPopupPresenter`).
- A click that a test cannot position goes through `LineStatusIconMarginBase.TryHandleClickAt`, which the press
  handler calls too.
- Shared controller code holds the dispatcher only as the neutral `IUiDispatcher` and debounces through
  `DispatcherDebouncer` of `Nickelony.Toolkit.AsyncCoordination.Threading`.
- A controller that serves a text area, or the factory of a neutral one, adapts the text area's dispatcher once, with
  `UiDispatcher.From` of `Nickelony.Toolkit.AsyncCoordination.Wpf` or `Nickelony.Toolkit.AsyncCoordination.Avalonia`,
  so no controller field or parameter names a toolkit dispatcher type.
- `BrushAndPenFactory` is a fork per base binding (step 7 of section 2): its body diverges throughout, so each
  base binding project keeps its own `Media/BrushAndPenFactory.cs` with the same member names.
- The feature bindings cannot see `BrushAndPenFactory`, so they build their brushes with the public `ToBrush`
  conversion of `ArgbColor` in the base binding's `Media` namespace.
- `UiDispatcher` is a single shared file, not a sibling pair: the toolkit `using`, `FromCurrent`, `Post`, the
  timer constructor, and the task of `InvokeCoreAsync` are the only toolkit-specific sites, so they sit behind
  `#if AVALONIA`, and `Nickelony.Toolkit.AsyncCoordination.Wpf` and
  `Nickelony.Toolkit.AsyncCoordination.Avalonia` link the one file from `shared/AsyncCoordination/`.
- The editor bindings that need a dispatcher reference those packages and hold no copy of `UiDispatcher`.
- `TextEditorNavigationExtensions.TryMoveCaretToMousePosition` has a different signature in each binding, so each
  binding keeps its overload in an own file, a `partial` half of the shared static class, rather than behind
  `#if AVALONIA` in the shared file.
- WPF reads the ambient mouse position; Avalonia exposes none, so its overload takes the `PointerEventArgs` that
  carries the position. Both overloads call the shared `TryMoveCaretToPointInTextView`, which holds the rule that the
  position must lie in the text view.

## 2. The shared-source shape (lever B)

A shared file opens with the engine-neutral `using` lines, then one `#if` block that holds the engine `using`
lines and the file-scoped namespace of each engine. A binding project states its engine once, as
`<EditorEngine>Wpf</EditorEngine>` or `<EditorEngine>Avalonia</EditorEngine>`, and `Directory.Build.targets`,
which MSBuild imports after the project body, derives the rest from it: it defines `AVALONIA` for an Avalonia
project, so the AvalonEdit projects compile the `#else` branch.

```csharp
using Nickelony.CodeKit.Text;
#if AVALONIA
using AvaloniaEdit.Document;

namespace Nickelony.CodeKit.Editor.Avalonia.Text;

#else
using ICSharpCode.AvalonEdit.Document;

namespace Nickelony.CodeKit.Editor.Wpf.Text;

#endif // AVALONIA
```

A `using` alias stays in its branch, each branch keeps a blank line between its last `using` and the
namespace, and the closing `#endif` names its condition, which `ZA0404` requires. A file with no engine
`using` opens with a block that holds the namespace alone. A guard test fails a file that opens one block for
its usings and another for its namespace.

The toolkit adapters use the same header and the same symbol. An adapter project and its test project state
`<AdapterEngine>Wpf</AdapterEngine>` or `<AdapterEngine>Avalonia</AdapterEngine>` once, and
`Directory.Build.targets` defines `AVALONIA` for an Avalonia project, so a new adapter group needs no define
of its own. Each project links its home with one wildcard `<Compile>` item, and the WPF project compiles the
`#else` branch. A project states one of the engine properties, never more than one, so the one symbol means the
same engine in every file it compiles. None of the adapter projects states an editor engine, because they
reference no editor.

A home under `shared/` may share only part of a type:

- **MessageBox and TreeList.** The shared half of each control sits under `shared/`; each package keeps the toolkit
  half of each type in its own file and the theme files of the controls in its `Themes` folder.
- **DragAndDrop.** Each package keeps its seam, which is the one file that names the `DragDrop` class of its engine,
  and its interop for the cursor and the preview window.

The header is one of several mechanisms. Take the first of these that fits, in this order:

1. Only the engine namespace and the product namespace differ: a header alias. The `#if AVALONIA` header
   holds the engine `using`, the aliases and the file-scoped namespace.
2. One or two isolated differences: a body `#if`. A site is at most 8 lines, and a file holds at most 15 lines
   of body `#if` in all; `StructureReportTests` lists the files past 15.
3. The engine code needs no private state of the shared type, has the same members in every engine, is called
   only from shared code, and either subscribes to an event or delegate whose type differs per engine or serves
   a divergence at three or more sites: a seam, `{Feature}Seam`.
4. The engine code needs the shared type's private state: a partial half, an own file in each binding
   project, never under `shared/`.
5. Some members read the same in every engine, in a type whose other members diverge: a shared partial half,
   `X.Common.cs` under `shared/`, beside the engine half that each binding keeps as `X.cs` in its project.
6. Several test assemblies of one engine need a helper: a twin pair in a `TestSupport` folder (`X.Wpf.cs` and
   `X.Avalonia.cs`), which each test project links by name. A helper that more than one family needs has its twins
   in the `Wpf/` and `Avalonia/` subfolders of `tests/TestSupport`.
7. The whole type diverges: a fork per binding, with the parity test guarding the public surface.
8. Real platform interop exists in one engine only: `...Interop` in that binding only, called from that
   binding's seam.

Rules for a shared file:

- The body keeps **no** engine word in prose. Write "the editor's `<see cref="TextDocument"/>`", not
  "an AvalonEdit `TextDocument`": the header's `using` resolves the `cref` to each engine's own type, so the
  sentence stays accurate in each package.
- A pure **type-name** difference is absorbed by a conditional alias in the same header, so the body
  reads one name in both builds: `using Brush = Avalonia.Media.IBrush;` in the `#if` branch and
  `using Brush = System.Windows.Media.Brush;` in the `#else` branch.
- The header is the single place that states the mapping; a type whose name is already the same in every engine
  keeps its plain `using`.
- In the body, name an engine type through the header's `using` or alias, never qualified from the engine
  root, because the product namespaces `Nickelony.CodeKit.Editor.Avalonia` and `Nickelony.Toolkit.KeyBindings.Avalonia`
  shadow the engine roots `AvaloniaEdit` and `Avalonia`.
- A difference in a **call or a shape**, not a name (a null-returning translation, a hosting check, a
  font-weight constant), stays behind a body `#if` (step 2). A file whose body needs `#if` scattered through it
  past that bound is a fork per binding (step 7).
- A divergence that meets a trigger of step 3 moves behind a per-binding seam rather than a block at every site.
- A divergence that one helper serves is a shared internal helper with the `#if` written once
  (`ScrollOffsetRestorer`).
- A test helper named for its engine takes a prefix (`WpfTestHost`, `AvaloniaTestHost`).
- A *seam* is an `internal static` class with the same members in each binding, written twice (once per engine)
  and called only from shared code; this section is the one home of the term.
- `CompletionSeam` is the worked example: it wraps the engines' text-input stages, list-box click events,
  window construction and width measurement. Every other seam is named `{Feature}Seam` and sits in each binding project beside the shared
  code it serves.
- A seam that creates a subscription returns it as an `IDisposable`, so the shared body never names an
  engine event or delegate type.
- A **public member that only one engine has** goes into a partial half of its type, as an own file in that
  binding.
- A sealed options or hooks record cannot take a partial property before C# 13, so it declares the
  member behind `#if !AVALONIA` in the shared file, and the binding parity allow-list names it with its reason.
- Such a declaration-level block is outside the 15-line measure of step 2, which counts member bodies.
- A **doc comment cannot be split** by a preprocessor directive: Roslyn reports `CS1587` ("XML comment is
  not placed on a valid language element") because the halves stop attaching to the member.
- When only the documented exception depends on the engine's type shape, state the condition in one neutral
  sentence ("... is `<see langword="null"/>`, where the binding's typeface type is a reference type.")
  instead of two `#if` branches.
- `PublicAPI.Unshipped.txt` stays per-project. A shared file that declares a public type is listed
  under each binding's own namespace, and the analyzer proves the surface did not move.
- A binding links a shared home with one wildcard item, so a new file of the home compiles without a project
  edit and a dropped file cannot hide in a hand-kept list:

  ```xml
  <Compile Include="..\..\..\..\shared\Editor\**\*.cs" LinkBase="." />
  ```

  `LinkBase="."` keeps the folder below the home, so `shared/Editor/Text/X.cs` lands in the project's
  `Text\` folder beside the project's own files of that folder. A file of another home keeps an explicit item
  with its own `Link`, so the compile items of a project are its wildcard and its few cross-home links. The
  comment above them names the shared homes whose folders merge into the project's, so a reader who finds half
  a feature knows where the rest is.
- A file whose body genuinely diverges is a fork: each binding project keeps its own file of the same name,
  as `Media/BrushAndPenFactory.cs` does. Do not force a divergent file through `#if` branches; move the
  divergence to the engine-specific call and share the rest.

## 3. Sharing the documentation (lever C)

| Doc location | Engine-free type | Engine-typed, implements a neutral contract | Engine-typed, no contract |
|---|---|---|---|
| Type `<summary>`/`<remarks>` | Lives once in `Text`/`Editor`/`LanguageFeatures` | `/// <inheritdoc/>` inherits the contract's type doc | Lever B, or an `<include>` fragment |
| Interface member | n/a | `/// <inheritdoc/>` | n/a |
| Own member (ctor, static, internal) | Lever A | `<inheritdoc cref="Neutral.Member"/>` when a neutral twin exists | Lever B, or `<include>` |
| Engine-specific behavior | n/a | Per-binding `<remarks>` after the `<inheritdoc/>` | Per-binding `<remarks>` |

Rules:

- **Never** cref from one binding into the other (`Nickelony.CodeKit.Editor.Wpf...` from AvaloniaEdit, or the
  reverse). Only `Text`/`Editor`/`LanguageFeatures` members are valid `cref` targets from every binding.
- `<inheritdoc/>` first, then a per-binding `<remarks>` for the divergence - the existing convention.
- Measured behavior (Roslyn): `<inheritdoc/>` satisfies CS1591 but is emitted into the
  XML **verbatim** as `<inheritdoc />`; documentation tools and the IDE expand it, the compiler does
  not. A single edit to the contract therefore changes every binding's *rendered* docs, but not the
  literal XML text of the binding that inherits.
- `<include file=... path=.../>` **is** expanded by the compiler: the fragment text lands in the emitted
  XML of every package that includes it, and the path is relative to the including file.
- Put the fragments under `shared/docs/`, one file per mirrored type, one `<member name="...">` per doc
  block, and reference a block with `path="doc/members/member[@name='...']/*"`. A shared block has one copy.
- Name the members so the intent reads: `X.Class` is a class `<summary>` (with its `<remarks>` when the
  bindings share the whole thing), `X` is a normal member's block, and `X.Remarks` holds the shared `<para>`
  children when one binding appends its own paragraph.
- When only some of a member's paragraphs are shared, because the rest are engine-only or reference a
  binding-only member, give each shared `<para>` its own `<member>` keyed `X.Remarks.<Key>` (or
  `Type.Member.Remarks.<Key>`).
- The shared paragraphs are then included one by one and the divergent ones stay inline, as in the forked Markdown
  facade.
- A block with an engine-only tail keeps that tail **inline** - `<include .../>` followed by the binding's
  own `<para>` or `<exception>` - because `<include>` expands in place anywhere in the comment, including
  inside `<remarks>`.
- A block that differs only by engine wording ("WPF"/"Avalonia", "metadata"/"default value",
  "click"/"press") is neutralized and shared.
- A block that documents a real engine difference (Avalonia's inherited-font-size and frozen-geometry notes, the WPF
  dispatcher-shutdown guard and `ArgumentException` blocks) stays inline, where it cannot drift.
- A silent compiler trap: an `<include>` whose XPath is valid but matches nothing is left **verbatim** in
  the emitted XML with no warning and no CS1591. No build step or test counts these, so after changing a
  fragment, search each built XML file for `<include` and expect no match.
- A `<param>` tag delivered through an `<include>` is not matched against a **record primary constructor**
  (CS1572), so document such parameters as `<remarks>` prose.
- The trade-off is IDE hover showing the `<include>` element and F12 not navigating into the fragment.
- Lever B beats lever C whenever it applies: a shared source file gives real text in both XML files
  and removes the duplicate code in the same move.

The hand-maintained Markdown documents (for example the base `README.md` files) have no include mechanism,
so the halves of a pair stay separate files. Keep such a pair in lockstep by drift reconciliation: the
common body reads identically modulo the engine name, and only the intentionally per-binding sections (for
example the tooltip bullets in the LanguageFeatures README `Remarks` section) differ.
