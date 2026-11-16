# Namespaces and one home for each rule

This page states how a package chooses its namespaces, which primitives several slices share, and where a rule that two families need lives. It is one page of the [architecture guide](ArchitectureGuide.md).

## Namespaces

A namespace holds what a consumer imports together, and a folder serves the maintainer. The rule has two outcomes,
which follow from how a consumer uses a package:

- A `CodeKit` package that holds several features has one namespace per slice, and each namespace
  mirrors a folder. The slice name is the same in every tier, so a host that uses a feature imports that feature's
  namespaces from each package it takes. `Nickelony.Toolkit.AsyncCoordination` does the same for its features.
- An `Lsp` package, a `Toolkit` key-binding, quick-pick or dispatcher-adapter package, and a `Toolkit` package that holds
  one feature (`FuzzyMatching`, `LocalPaths`) have one namespace, because a host uses each as a whole. Their folders express
  slice ownership and layering only, apart from the second namespace named below.

`Nickelony.CodeKit.Text` keeps its text model in its root namespace and the features built on it in the
namespaces below.

A narrow package with one concept, such as `CodeKit.TextMate` or `Toolkit.Subprocess`, keeps all its files in one
folder, so its folder and its namespace agree. A narrow package takes feature namespaces instead when it
serves two audiences or holds more than 30 public types, because one namespace then makes every audience
import the types of the others; `PublicTypeBoundGuardTests` counts the public types of every namespace.

`Documents.Views` keeps its view contract and its failure codes in `Nickelony.CodeKit.Documents.Views`, the
coordinator and its results sit in `Nickelony.CodeKit.Documents.Views.Coordination`. The language-server
workspace edit applier sits in `Nickelony.CodeKit.Documents.Views.Editing`, the undo history of the documents
sits in `Nickelony.CodeKit.Documents.Views.History`, the mirror to a language server sits in
`Nickelony.CodeKit.Documents.Views.Synchronization`, the editor layout of areas, groups and tabs sits in
`Nickelony.CodeKit.Documents.Views.Layout`, and the review of a change sits in
`Nickelony.CodeKit.Documents.Views.Review`. `Markdown` keeps the host-facing options, theme and pipeline in
`Nickelony.CodeKit.Markdown`, the content model in `Nickelony.CodeKit.Markdown.Model`, the render plan that
the emitters read in `Nickelony.CodeKit.Markdown.Planning`, and the chat transcript with its streamed blocks
in `Nickelony.CodeKit.Markdown.Transcripts`.

A folder of a `CodeKit` package or of a shared editor home whose files declare only internal types keeps the
namespace of its parent folder. Folder-derived namespaces and the one-direction rule below would otherwise give the machinery behind a
slice a namespace of its own that the slice's own types name back, and a guard checks that each type in such a
folder is internal.

`Nickelony.Lsp.Client` is the facade that a host driving a provider imports. The LSP wire model lives in
its own package, `Nickelony.Lsp.Protocol`, which only protocol-level code imports. Outside Client, a file therefore
names a wire type only when it imports the wire namespace. A host that drives a provider imports the facade alone,
and the facade exposes a wire type through `DiagnosticsPublishedEventArgs.Parameters`,
`NegotiatedServerCapabilities.TextDocumentSyncKind` and the delegates of `LanguageServerClientHooks`, so a host that
names one of those types imports the wire namespace as well.

`Nickelony.Toolkit.DragAndDrop` has a second namespace for the code that adapts an engine or a control. A host names the
values, the policies, the hub and the options, which sit in `Nickelony.Toolkit.DragAndDrop`. Only the code that drives a
drag for a control names the coordinators and the facts they exchange with it (`DropState`, `DropHit`,
`IDropTargetLayout` and the like), so those sit in `Nickelony.Toolkit.DragAndDrop.Adapters`, under `Adapters/`. The root
namespace would otherwise pass the bound of public types, and every audience would import the types of the other.

`Nickelony.Toolkit.KeyBindings` has a second namespace for the entries of its override document. A host names
`KeyBindingOverrides` and `IKeyBindingOverrideStore`, because it persists the document through a store of its
own, but it reaches `KeyBindingOverrideEntry`, `KeyBindingOverrideChord` and `KeyBindingOverrideStroke` only through
the document, and a serializer reads them through the properties of the document without naming them. They sit
under `Overrides/Entries/` in `Nickelony.Toolkit.KeyBindings.OverrideEntries`, which only code that reads or edits an
entry imports. The common path keeps one import, which `PublicTypeBoundGuardTests` lists as a namespace that stays
above the bound of 30 public types.

A model type and a wire type may share a name, such as the diagnostic severity enums, because each name
follows its own specification. Only Provider sees both, and a file there qualifies the wire side with
`Protocol.`, which resolves through the parent namespace `Nickelony.Lsp`. Each such enum pair has one
`...Conversion` that maps it through an explicit `switch`, because
the tier wall forbids one shared type and a cast would let a value that only one side defines cross.

The namespaces of one package with feature namespaces depend on each other in one direction, so a reader can follow
the package from its root outward. A nested namespace sees its parent without an import, so the compiler alone does
not keep that direction, and a `Repository` guard test fails a cycle.

The folders of a package with one namespace depend on each other in one direction too, for the same reason.
The namespace cannot show that direction, so the folder graph is the only structure to keep, and a
`Repository` guard test fails a cycle between folders. The files at the package root are two nodes of the same
graph: the types that several folders share, and the composition (the facade, controller, provider or teardown)
that builds the folders' collaborators. An edge into or out of either counts like one between folders.

No consumer imports a test type, so the folders of a test project organize files without adding namespaces:
each test file declares the name of its project, and a `Repository` guard test checks it.

The .NET design guidelines state the same principle: they group namespaces by the scenarios a consumer uses together,
and they treat folder and assembly layout as separate concerns. Roslyn keeps `Solution`, `Project` and `Document` in
`Microsoft.CodeAnalysis` while their files sit under `Workspace/Solution/`, `Microsoft.VisualStudio.LanguageServer.Protocol`
ships flat, and AvalonEdit splits its namespaces by feature.

The per-file namespace rules are in
[CONVENTIONS.md](https://github.com/Nickelony/Toolkit/blob/main/CONVENTIONS.md#namespaces), because a contributor applies
them to each file. The two editor bindings share their identical source through linked files, and the
[editor sharing guide](EditorSharingGuide.md) owns how those files pick each binding's namespace.

### Shared primitives

A primitive that several slices share sits in a slice of its own, even when that slice holds one type, and one that
several packages share sits in a leaf. `Nickelony.Toolkit.ColorSpaces` holds the color that highlighting, the TextMate
themes and the Markdown themes all use. Folding it into one consumer would make every other consumer depend on that
package, and a leaf that references nothing costs a host one reference and one `using`.
`Nickelony.CodeKit.Text.Validation` is the same case inside a package, for the numeric checks that the options
records of several packages share.

`Editor.Notifications` is the same case for `IChangeNotificationSource`, which line status, bookmarks and the
code-action controller each implement and no one of them owns. A public type sits in the root namespace of a package
with feature namespaces only when every namespace of the package uses it and its name carries the package concept;
the root namespace of `Nickelony.CodeKit.Text` is the exception, because it is the text model itself.

`Nickelony.Toolkit.AsyncCoordination.Callbacks` holds the plumbing around a delegate or a task that nobody awaits:
`CallbackContainment` contains a host callback's fault, `TaskFaultObserver` hands the fault of a task nobody awaits
to a delegate, and `ActionSubscription` detaches a handler on dispose. None concerns request ordering (`Requests`)
or dispatcher marshaling (`Threading`), and a package that runs a callback or a background task of a host takes
them from here instead of keeping its own.

`Nickelony.Toolkit.AsyncCoordination.Teardown` holds `StopGate`, which admits an owner's operations until the owner
stops. It gates the teardown of an owner and no request, so it stays out of `Requests`, and the document store and
the view coordinator both take it from here.

## One home for a rule

A rule that two families need lives in a package both reference, never in two hand-kept copies that drift apart.
Where one family must not reference the other (the client takes no `CodeKit` package, so it cannot take
`Editor`, and a `Toolkit` package takes none either), the rule lives in a `Toolkit` leaf that references nothing:

- The local-path identity rules and the conversion between a path and a file URI (`FileUriConversion`) are in
  `Nickelony.Toolkit.LocalPaths`.
- The identity of a document, which is a `DocumentUri` and the `DocumentIdentityPolicy` that decides which spellings
  of it are one document, is in `Nickelony.Toolkit.LocalPaths` beside the path rules it builds on. The
  [provider document internals](ProviderDocumentsInternals.md#document-identity) says how the provider uses it.
- The atomic write of a file, which stages the content, flushes it and publishes it by a replace or a move, is
  in `Nickelony.Toolkit.AtomicFiles`, together with the bounded retry of a sharing or lock violation
  (`SharingViolationRetry`).
- It also holds the names of the processes that hold a file or a folder when Windows refuses a move or a
  delete (`FileHolderLocator`). A host with no code editor takes the package alone.
- The document store and the bookmark sidecar write through `AtomicFiles`, and the document store's move and delete and
  the workspace state's read use its retry.
- The strict decode and encode of a text file, which a byte-order mark and an ordered list of candidate encodings (UTF-8,
  then an ANSI code page) drive, is in `Nickelony.Toolkit.TextFiles` (`TextFileCodec` and `TextEncoding`). A host with
  no code editor takes the package alone.
- The line-terminator rules are in `TextFiles` too: `LineTerminatorStyle` (the one enum for the style of a
  text and for the `end_of_line` of an `.editorconfig`), `LineTerminatorMode`, `LineTerminatorDetector`,
  `LineTerminatorNormalizer` and `LineTerminatorOperations`, and so is `TextFileFormat`, which pairs an
  encoding, a byte-order mark and a style.
- A host with no code editor round-trips a file with the one package, and the text model and the document
  store read the same rules instead of two copies.
- The line diff, the intra-line word diff, the hunks a host stages or reverts, and the three-way merge with
  its conflict decisions are in `Nickelony.Toolkit.TextDiff`.
- They name no editor, so an application that compares two files, reviews a change or merges a settings file
  takes the package alone, and the text model, the document views and the editor bindings build on the one
  search. The [text diff guide](TextDiffGuide.md) owns the rules.
- The regular expression and the options that a find text and its case, whole-word and regular-expression
  switches stand for, with one rule for LF and CRLF text, are in `Nickelony.Toolkit.TextSearch`
  (`FindPatternBuilder`).
- The find bar of `Nickelony.CodeKit.Editor` (`RegexFindQuery.From`) and the search of
  `Nickelony.Toolkit.FileSearch` build their expressions with it, so one query finds the same text in both,
  and a host that matches text for another job takes the package alone.
- The state of a workspace, which is the place of its state files, the key of each document in them and the whole-file
  read and write of a named file, is in `Nickelony.Toolkit.WorkspaceState`. A host with no code editor takes it alone
  to keep its tabs or its layout.
- The bookmark store of `Nickelony.CodeKit.Editor` keeps its numbers in `WorkspaceState`.
- The latest-request gates, the debouncer, the stop gate, the containment of host callbacks, the cancellation of a
  source whose callbacks may throw, and the UI-dispatcher contract are in `Nickelony.Toolkit.AsyncCoordination`, which
  every package that needs them references, so each exists once.
- The adapters of the dispatcher contract for WPF and Avalonia are the packages `Nickelony.Toolkit.AsyncCoordination.Wpf`
  and `Nickelony.Toolkit.AsyncCoordination.Avalonia`. The editor bindings that need a dispatcher reference them, and a
  host with no code editor takes them alone, so the adapter exists once.
- The menus and toolbars of a command catalog are in `Nickelony.Toolkit.Commands.Surface`, which references
  `Nickelony.Toolkit.Commands` only and takes the shortcut text as a hook, so `Commands` and `KeyBindings` still reach
  neither the other. The `CommandSurfaceEmitter` of `Nickelony.Toolkit.Commands.Surface.Wpf` and
  `Nickelony.Toolkit.Commands.Surface.Avalonia` is one source that both compile.
- The outcomes, button sets and button roles of a message box are in `Nickelony.Toolkit.MessageBox`, which
  references no UI framework, with `MessageBoxPresentationMode`, which names no toolkit type.
- The `MessageBoxWindowOptions`, the key holder `MessageBoxResourceKeys` and the shared halves of
  `MessageBoxContent`, `MessageBoxOverlay` and `MessageBoxWindow` of `Nickelony.Toolkit.MessageBox.Wpf` and
  `Nickelony.Toolkit.MessageBox.Avalonia` are one source that both compile, because their images, sizes and
  brushes are toolkit types, so a window and an overlay answer by the same roles.
- The theme files stay per engine. The WPF package references `Nickelony.Toolkit.SpacedPanels.Wpf` for the
  gaps of its template, and each package references the theming leaf of its engine.
- The popup of a quick pick holds the lookless `QuickPickBox` of `Nickelony.Toolkit.QuickPick.Wpf` and
  `Nickelony.Toolkit.QuickPick.Avalonia`.
- The key holder `QuickPickResourceKeys`, the `QuickPickRowModel` that a template of a row reads and the
  shared half of the box are one source that both compile, because their images and brushes are toolkit types,
  and the theme files stay per engine.
- `QuickPickRowKind` names what a row shows in `Nickelony.Toolkit.QuickPick`, which references no UI
  framework. Each package references the theming leaf of its engine.
- The color picker is the lookless `ColorSquare`, `ColorSlider`, `ColorSwatchGrid`, `ColorPicker` and
  `ColorPickerButton` of `Nickelony.Toolkit.ColorPicker.Wpf` and `Nickelony.Toolkit.ColorPicker.Avalonia`,
  with the `ColorPickerPopup` that anchors a picker to an element or a rectangle.
- Their shared halves and the key holder `ColorPickerResourceKeys` are one source that both compile, because
  their brushes and elements are toolkit types, and the theme files stay per engine.
- The `ColorPalette`, the texts of `ColorPickerLabels` and the `ColorSwatchActionKind` are in
  `Nickelony.Toolkit.ColorPicker`, which references no UI framework, so a view model names them with no engine
  reference.
- The color models, the hex format and the intensity split are in `Nickelony.Toolkit.ColorSpaces`, which
  references no UI framework either, so a package that needs no picker takes them too. Each picker package
  references both of them and the theming leaf of its engine.
- [The design note](ColorPickerDesign.md) gives the reasons.
- The warning that a lookless Avalonia control logs when its theme is not included, the warning that a
  lookless control logs when its template lacks an essential part, the HighContrast theme variant, and the
  `ThemeResourceSource` that a drawn surface reads its theme resources through are in
  `Nickelony.Toolkit.Theming.Avalonia` and `Nickelony.Toolkit.Theming.Wpf`, the second of which holds the part
  warning and the source only.
- They are `Toolkit` leaves because the controls of the `Toolkit` packages and of the editor bindings both
  need them and a `Toolkit` package references no `CodeKit` package.
- They ship no theme and no key, since a key has one home, the package of its owner type.
- The editor bindings reference the leaf of their engine.
- The catalog that resolves named themes by name or alias, `ThemeCatalog<TTheme>`, is in `Nickelony.Toolkit.Theming`,
  which references nothing and is generic over the theme type of the host. A host that loads its own themes takes it
  with no editor and no UI framework.
- The spacing panels of `Nickelony.Toolkit.SpacedPanels.Wpf` reference no other package and have no Avalonia counterpart,
  because Avalonia 12 spaces its grid, stack, dock, uniform and wrap panels natively with the same property names.
- The session, the payload, the hub, the policies and the coordinators of a drag and drop, which any control
  can take part in, are in `Nickelony.Toolkit.DragAndDrop`, which references no UI framework and no other
  package.
- The tree list takes it for the drags of its rows, and a list box or a control of a host takes it with no
  tree list package.
- The drag of the system, the reading of a drop, the lookless `DropLine`, `DropHighlight`, `DropHint` and
  `DragPreview`, and the preview window that follows the pointer are in `Nickelony.Toolkit.DragAndDrop.Wpf`
  and `Nickelony.Toolkit.DragAndDrop.Avalonia`.
- These packages are one source that both compile, with the key holder `DragAndDropResourceKeys`, a seam of
  each engine that is the one file naming the `DragDrop` class of the engine, and theme files that stay per
  engine. The Avalonia package references `Nickelony.Toolkit.Theming.Avalonia`.
- The tree list views take them, and so does a host with another control. The [drag-and-drop
  design](DragAndDropDesign.md) owns the rules.
- The rows, the selection, the keyboard, the inline edit and the zones of a drop of a tree or a list are in
  `Nickelony.Toolkit.TreeList`.
- It references no UI framework and takes the async coordination, the drag and drop core and the fuzzy
  matching of the filter on type, whose matched ranges a row carries.
- `Nickelony.Toolkit.TreeList.Files` adds the file source over the file enumeration, the file watching and the
  local-path rules, and drives the file operations of `Nickelony.Toolkit.FileOperations`.
- The `TreeListView` and `TreeListRowElement` of `Nickelony.Toolkit.TreeList.Wpf` and
  `Nickelony.Toolkit.TreeList.Avalonia`, their key holder `TreeListResourceKeys` and the shared halves of the
  view, the row and the boxes are one source that both compile. The theme files stay per engine, and each
  package references the theming leaf of its engine.
- The planning, the name rules, the conflicts, the trash and the undo entries of the create, rename, move,
  copy and delete of files are in `Nickelony.Toolkit.FileOperations`.
- It takes the file enumeration, the local-path rules and `Nickelony.Toolkit.Undo` and references no tree list
  and no drag and drop, so a host with a menu command and no tree takes it alone.
- `TreeList.Files` maps the effect of a drop to the `FileTransferMode` that the service takes, and the issue
  of a plan to the issue of an edit box.
- A document store joins an operation through a participant contract, so the package takes no `CodeKit`
  package.
- `Nickelony.CodeKit.Documents.Views.FileOperations` is the home of the join for a host with a document store:
  a file system that moves and deletes through the view coordinator, so open documents are re-keyed and
  closed, and a participant that refuses to delete unsaved text.
- It takes the coordinator, the one entry to the store and its views, and sits among the `Documents.Views`
  packages for that reason.
- The lookup of localized strings, with its fallback chain, plural forms, reports and key check, is in
  `Nickelony.Toolkit.Localization`. The `Localize` markup extension of `Nickelony.Toolkit.Localization.Wpf` and
  `Nickelony.Toolkit.Localization.Avalonia` is one source that both compile, so a host with no code editor takes
  localization alone.
- The JSON file of an application's settings, with its defaults, its normalize step, its atomic save and the
  rule that a file which cannot be read is never overwritten, is in `Nickelony.Toolkit.Settings`
  (`JsonDocumentStore<T>`), over `AtomicFiles`.
- The stores that keep the key-binding overrides and the quick-pick recent items in such a file are the
  packages `Nickelony.Toolkit.Settings.KeyBindings` and `Nickelony.Toolkit.Settings.QuickPick`, because
  `KeyBindings` and `QuickPick` reference no settings package and a host takes the store only when it keeps
  the document in a file.
- The fit of window bounds to the screens that exist now, the request for the attention of the user and the
  progress of the taskbar button are in `Nickelony.Toolkit.Windowing`, which references no UI framework. It is
  a `Toolkit` package because an application with no code editor places windows too.
- `Nickelony.Toolkit.Windowing.Wpf` and `Nickelony.Toolkit.Windowing.Avalonia` are the adapters that read the
  bounds and the screens of a `Window` and give its native handle, because a toolkit needs its UI framework
  for those and the fit rules, which depend on none, exist once in the core.
- `Nickelony.Toolkit.Windowing.Operations` mirrors an `OperationTracker` onto the progress of the button, and
  it is a package of its own because the core takes no other package, and a host that shows progress by hand
  takes no tracker.
- The run of a tool as a task, with variables such as `${file}`, and the problem matchers that turn the lines
  of its output into problems with a file, a place, a severity and a code, are in `Nickelony.Toolkit.Tasks`.
- It builds on `Subprocess`, the local-path rules and the callback containment of the async coordination.
- The records name no editor type, so a host with no code editor takes the package alone, and the [tasks
  guide](TasksGuide.md) owns the model.
- The undo and redo of an application, with one history per context, groups that one user action fills,
  entries that span several histories, a saved point and barriers, is in `Nickelony.Toolkit.Undo`, which
  references only the async coordination for the dispatcher contract.
- A host with no code editor and no command runner takes it alone, and the [undo guide](UndoGuide.md) owns the
  model.
- `Nickelony.Toolkit.Undo.Commands` registers the undo and redo commands over the active history and supplies
  the undo group of a command run, so the history references no command package and the command runner keeps
  its seam without referencing the history.
- The state of the long operations an application runs, with their progress and cancel requests, is in
  `Nickelony.Toolkit.Operations` (`OperationTracker`). `Nickelony.Toolkit.Commands` feeds it one operation per run, and a
  host that shows progress for work of its own takes the package alone.
- The Lua script tool of the agent bridge is in `Nickelony.Toolkit.Commands.Mcp.Lua`, which plugs into the extra-tool seam
  of `Nickelony.Toolkit.Commands.Mcp` (`CommandMcpServerOptions.ExtraTools`). It is a package of its own because the
  bridge takes no Lua dependency, and a host that wants no scripting takes no interpreter.
- The per-user named pipe, whose name holds a tag of the user and whose server end admits the current user alone, is in
  `Nickelony.Toolkit.UserPipes` (`UserPipe`). The agent bridge of `Nickelony.Toolkit.Commands.Mcp` and the
  [single-instance gate](SingleInstanceGuide.md) of `Nickelony.Toolkit.SingleInstance` build their pipes with it, so the
  rule that admits one user exists once.
- The request that asks the running executables of an install to save and exit before an update is in
  `Nickelony.Toolkit.SingleInstance` (`SingleInstanceCloser`), because the name that finds a running
  executable is the gate's.
- The swap of a component folder with a rollback is in `Nickelony.Toolkit.AtomicFiles`
  (`AtomicFolderReplacer`), beside the atomic write of a file.
- The [application updates guide](ApplicationUpdatesGuide.md) joins them. No package references an updater, so
  a host takes the updater of its choice.
- The association of a file extension with an application for the current user is in
  `Nickelony.Toolkit.FileAssociation`, and the icons of an application on Windows, macOS and Linux are
  written, and the icon of a file is looked up, in `Nickelony.Toolkit.NativeIcons`; the [shell integration
  guide](ShellIntegrationGuide.md) owns both.
- These packages are separate because a host that sets an association takes no PE parser and no image codec,
  and a host that writes an icon takes no registry or desktop-entry code.
- The icon package keeps the writers, which only write files, in its root namespace and the work that asks or
  changes the running machine in `Nickelony.Toolkit.NativeIcons.Host`, because two audiences import them.
- The exclusion of files and folders by gitignore-like globs and the walk of the files below a root folder are
  in `Nickelony.Toolkit.FileEnumeration` (`PathGlobFilter` and `FileTreeWalker`), with the `.gitignore` reader
  (`GitIgnoreFilter`) and the contract over the files it reads (`IFileTreeFileSystem`).
- The quick-open file list walks with it, the language-server provider matches the watchers a server registers
  against it, and a host that scans a folder for another job takes the package alone.
- The contract lives in this leaf and not in `Nickelony.CodeKit.Documents`, because a `Toolkit` package never
  references a `CodeKit` one, so a host with a virtual file system implements it beside `IDocumentFileSystem`.
- The search and the replacement of text in the files below a folder are in `Nickelony.Toolkit.FileSearch`
  (`FileSearchOperations`), which walks with `FileEnumeration` and decodes with `TextFiles`.
- It names no editor, so a host without one takes the package alone, and a host with one applies the planned
  edits through its own editing path, such as `WorkspaceEditApplier`.
- The binding of a child process to the lifetime of its parent, so a crashed host strands no helper process,
  is in `Nickelony.Toolkit.Subprocess` (`IChildProcessLifetimeGuard` and `PlatformChildProcessGuard`), over
  the Windows job object of `Nickelony.Toolkit.Subprocess.Windows`, which cannot reference the guard contract.
- The language-server client binds its server process through it, and any host that starts a helper process
  takes the package alone.

A leaf holds one job, so a host takes it without the packages around it, and a package that needs the rule takes
one more reference. The source of a rule is not linked into two assemblies, because each assembly would then declare
its own type of that name, and a host that takes both would see two.

Source is linked across packages only where the UI toolkit differs: the WPF and Avalonia builds of an editor binding or
an adapter compile one body, and each declares its own namespace. The [editor sharing guide](EditorSharingGuide.md)
owns those rules. Every other helper that several packages need is public API of the lowest package they reference,
with a direct test, because a shipped package reads no other package's internals.

A helper with state or logic, such as a gate, is public API of that package whoever calls it, and a type with a
host-facing role compiles once, in that package. A helper that names an engine type compiles once per engine, in
the base binding, which declares it in its `Media` namespace, and the feature bindings reach it through the public
`ToBrush` and `ToColor` conversions.
