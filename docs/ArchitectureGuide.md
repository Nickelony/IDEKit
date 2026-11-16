# Architecture guide

This page states the rules that place every package, folder and namespace in the repository, and the reason for
each. Read it before you add a project, a project reference, a namespace, a `shared/` folder or an
`InternalsVisibleTo` grant. The [home page](index.md) names the packages by feature, and the root
[README](https://github.com/Nickelony/Toolkit/blob/main/README.md#package-catalog) catalogs them.

## Families

A **family** is the segment that follows `Nickelony.` in a package id. It answers one question, so a reader can
place a package without reading it:

| Family | A package belongs here when |
| --- | --- |
| `Nickelony.CodeKit` | it only means something next to a code editor |
| `Nickelony.Lsp` | it speaks the Language Server Protocol |
| `Nickelony.Toolkit` | it is useful to an application with no code editor, such as a 3D map editor |

`CodeKit` holds the text model, the editor logic and the editor bindings, `Lsp` holds the message types, the
client and the language packages, and `Toolkit` holds what an application takes with or without an editor,
such as the key bindings and the quick pick. The package catalog of the root README lists every package of
each family.

A feature such as the command runner, the key bindings or the quick pick is a group of packages in the
`Toolkit` family, not a family of its own, because a family answers a placement question and these packages
answer it like the leaves around them.

The folder of a project follows its id, so a reader finds a project from its name alone: a package sits in
`src/{Family}/` and its test project in `tests/{Family}/`, a sample host sits directly below `samples/`, and
the benchmark project sits directly below `benchmarks/`.

A `CodeKit` project sits in the folder of its feature, the third segment of its id, so
`Nickelony.CodeKit.Editor.Wpf` is in `src/CodeKit/Editor/` beside `Nickelony.CodeKit.Editor`, and a `Toolkit`
package of a group sits in the folder of the group the same way. Two `Toolkit` packages that share the third
segment of their id are a group, so each of them and its test project sits in that folder, whether or not the
folder exists yet. `ProjectLayoutGuardTests` keeps this.

The family decides which packages a package may reference. The `Repository` guard tests keep these rules:

| Rule | Guard | Reason |
| --- | --- | --- |
| A `Toolkit` package references no `CodeKit` and no `Lsp` package. | `AToolkitPackageReferencesNoCodeKitOrLspPackage` | A `Toolkit` package serves an application with no code editor and no language server, so a host takes any of them without the editor stack. A reference upward would make the name false. |
| A `CodeKit` package references no `Lsp` package. | `ACodeKitPackageReferencesNoLspPackage` | An editor is useful without a language server, which a host adds through the provider contract. The `Lsp` packages take the text model and the language-feature contracts of `CodeKit`, so the reference runs the other way. |
| `Nickelony.Lsp.Protocol` and `Nickelony.Lsp.Client` reach no `CodeKit` package, directly or through another reference. | `TheClosureOfTheProtocolAndClientPackagesHoldsNoCodeKitPackage` | A host takes the language-server client and its message types with no code editor. |
| Only `Nickelony.CodeKit.Documents.Views` references `Nickelony.CodeKit.Documents`. | `OnlyTheViewsPackageMayReferenceTheDocumentsPackage`, and the `GuardNoDocumentsPackageReferences` target of `Directory.Build.targets` | An editor binding takes no document store, so the engine-free `DocumentTextViewBase` of `Documents.Views` connects an editor to it, and the packages `Documents.Views.Wpf` and `Documents.Views.Avalonia` are the optional adapters that derive the view of each engine, and `Documents.Views.FileOperations` is the optional adapter that lets the file operations of a host follow the open documents, so a host takes the store only with them. The target also stops a reference that a project file hides from the test, and it exempts the packages whose id starts with `Nickelony.CodeKit.Documents.Views`. |
| A [UI-framework-neutral](#ui-framework-neutral) library enables no WPF or Windows Forms, targets no `-windows` framework, and references no UI-framework package and no package typed to one editor engine. | `AUiFrameworkNeutralLibraryEnablesNoUiFrameworkAndReferencesNoEnginePackage`, `TheSourceBuildPropsMarkEveryLibraryUnderSrc`, and the `GuardUiFrameworkNeutralPackages` target of `Directory.Build.targets` | A UI-framework-neutral library loads on every operating system that runs .NET 8 and under every UI framework, so the engine stays in the `Wpf` and `Avalonia` packages. The target reads the evaluated properties, which include the ones that another imported file sets, and the target tells the engine of a library from its name, so a new library is guarded with no list to edit. |
| `Nickelony.Toolkit.Commands` and `Nickelony.Toolkit.KeyBindings` reach each other in neither direction. | `TheCommandsAndKeyBindingsPackagesReachEachOtherInNeitherDirection` | An agent or a script has no keyboard, and a host may run commands of its own, so neither package takes the other. |
| Only `Nickelony.Toolkit.Commands` references `System.Text.Json`. | `OnlyTheCommandsPackageReferencesSystemTextJson` | The runtime of `net8.0` lacks the schema generator, and the cost of the newer package stays on the hosts that run commands. |
| Only `Nickelony.Toolkit.Commands.Mcp`, the projects that reference it and the benchmark project turn central transitive pinning off. | `OnlyTheAgentBridgeAndTheProjectsThatReferenceItTurnCentralPinningOff` | The MCP SDK needs a newer logging abstraction than the central pin holds, and BenchmarkDotNet needs a newer compiler package than the test-only pin. Pinning stays on everywhere else so a fixed release of a dependency still reaches every host. |
| A project of one editor engine references that engine only, and a language package builds on the provider framework, never on another language package. | `NoProjectReferencesAProjectOfAnUnrelatedFamily` | A host chooses an engine once, and a shared rule lives in a package both sides reference instead of in a cross reference. |

`ProjectReferenceGuardTests` also holds the table of references that each library may take, so a new reference is
a decision made in that table, and the dependency diagram of the root
[README](https://github.com/Nickelony/Toolkit/blob/main/README.md#dependency-diagram) must match the project
files, which `ReadmeDiagramGuardTests` keeps. A library that references the provider framework is a
language package and needs no row.

No family has a meta-package. A host references the top package of the feature it uses and NuGet brings the
packages below it, so `Nickelony.CodeKit.LanguageFeatures.Wpf` alone brings the editor stack. The
[import map](ConsumerIntegrationImportMap.md#packages-and-imports-by-feature) names the package to reference for each
common host. A meta-package would add a package that only names the others, and adding one breaks no host.

## Tiers

A **tier** is a level of the package graph, and a package references only packages in a lower tier. The families
cross the tiers: `Toolkit` holds the lowest packages and some packages above them, `CodeKit` stacks from its text
model up to the engine bindings, and the `Lsp` packages reach `CodeKit` only through its text model and its
language-feature contracts:

```text
 editor bindings (one engine each)          Lsp language packages and provider
 CodeKit.*.Wpf, CodeKit.*.Avalonia          Lsp.Lua, Lsp.Roslyn, Lsp.Provider
              |                             reach only Text, LanguageFeatures
              |                             and the Toolkit leaves
              v                                          |
       neutral packages (no engine, no language          |
       server): LanguageFeatures, Controllers,  <--------+ (LanguageFeatures)
       Markdown, TextMate, Themes, Documents, Documents.Views
                 |                                |
                 v                                v
 CodeKit.Editor (engine-free,          Toolkit packages: Commands, quick pick,
 references Text, Toolkit leaves)      file watching, key bindings, and the leaves they share
                 |
                 v
 CodeKit.Text (the text model, references only the TextDiff and TextFiles leaves)
```

The neutral tier holds the packages above `Text` that name no editor engine and no language server.
`LanguageFeatures` holds the feature contracts, their request and payload records, and the vocabularies they
share. `LanguageFeatures.Controllers` holds the editor-side behavior that drives those contracts: the
controllers, and the engine-free machinery they drive, such as the completion sessions, the snippet expander
and the definition resolvers. It also holds the providers that answer a feature from the text of a document
when no language server does (words, folds, an outline from regular expressions and the marks of a word).

The package is named for its controllers because each feature centers on one, as each editor contribution of VS
Code's `src/vs/editor/contrib/` centers on a controller (`SuggestController`, `CodeActionController`) with its
sessions and models beside it.

`Documents` holds the document store, and `Nickelony.Toolkit.QuickPick.Files` holds the quick-open file list,
which follows the file system through `Nickelony.Toolkit.FileWatching`. The two are separate packages because a
leaf such as `FileWatching` holds one job: a host that only stores documents takes no quick-pick or file-watching
package. The tiers keep a host from taking more than it uses, and they keep a lower package from changing because
a higher one does:

- An `Lsp` package reaches `CodeKit` only through `Text` and `LanguageFeatures`, and reaches the `Toolkit` leaves
  it needs, which the
  [dependency diagram](https://github.com/Nickelony/Toolkit/blob/main/README.md#dependency-diagram) lists, so a
  language-server host takes no editor engine and no controller.
- An editor binding never references an `Lsp` package, so a host that wants an editor control takes no language
  server.
- A `Toolkit.KeyBindings` adapter references the key-binding package only, so key handling works in any
  application.
- The quick-pick packages reference `Toolkit` packages only, and `Nickelony.Toolkit.QuickPick` takes
  `Nickelony.Toolkit.FuzzyMatching`, `Nickelony.Toolkit.AsyncCoordination` and `Nickelony.Toolkit.LocalPaths` alone, so a
  command palette works in any application with no editor and no `CodeKit` package.
- A package that serves one narrow job, such as the fuzzy matcher, the Windows job object, the async coordination, the
  local-path rules or the LSP message types, references nothing.
- The language-server client takes the protocol package, the async coordination, the local-path rules and the
  process package, whose child-process lifetime guard binds the server process, and no other package.
- `Documents.Views` is the one package that references `Documents`: an editor binding takes no document store,
  so the engine-free `DocumentTextViewBase` of `Documents.Views` connects an editor to the store.
- The view of an engine, `EditorDocumentView`, is a package of its own (`Documents.Views.Wpf` and
  `Documents.Views.Avalonia`) because an editor binding must not reference the store and a host with another
  editor control derives its own view from the base.
- `Documents.Views` also references `LanguageFeatures`, because `WorkspaceEditApplier` applies a language-server
  `WorkspaceEdit` to the tracked documents and `DocumentSynchronizer` mirrors the documents that have a
  view to an `IDocumentSynchronizationTarget`, such as a language server.
- `Documents.Views` also references `Nickelony.Toolkit.Windowing`, because a floating area of the `EditorLayout` keeps
  its place as the `WindowBounds` that a host fits to the screens that exist.

`Nickelony.CodeKit.Text` references only the `Nickelony.Toolkit.TextDiff` and `Nickelony.Toolkit.TextFiles` leaves and
holds the text model that every package reads: snapshots, ranges, positions, line maps, the edit kernel, identifier
boundaries, diagnostic spans and the numeric argument checks. It takes `TextFiles` for the line-terminator rules that
its line maps and edit kernel apply, and it adds only the reading of a terminator from a snapshot
(`LineTerminatorProbe`). The [Text guide](TextGuide.md) owns the rules of each area, and the namespaces are the
inventory.

`Nickelony.CodeKit.Editor` references `Text` and the `Nickelony.Toolkit` leaves that its bookmark stores and
its editor context build on: the atomic write of a file, the local-path rules, the line-terminator rules, the find
pattern, the [workspace state](WorkspaceStateGuide.md) and the debouncer of the async coordination. Its types group by their
reader. The [editor guide](EditorGuide.md) owns the rules of each area, and the namespaces are the inventory:

- The host-facing engines that bindings and hosts call, such as comment scanning and planning, auto-closing,
  formatting and indentation, the language configuration and the catalog of languages, find and replace, highlighting
  rules, bookmarks, line status and navigation.
- The engine-free primitives that several editor packages share, such as color and change notifications.

`Nickelony.CodeKit.Editor.Commands` holds the commands that serve the editor context, the navigation of the
open documents, the diagnostics, the symbols and a proposed change to a command runner and its agent bridge. It is
a package of its own because the commands need `Nickelony.Toolkit.Commands`, which brings `System.Text.Json`, and a
host that reads the editor context with no command runner takes neither. It references `LanguageFeatures` for the
symbol providers its hooks take, and no review or document-store package: the host shows a proposed change through a
hook.

`Nickelony.CodeKit.Editor.Tasks` files the problems that a task of `Nickelony.Toolkit.Tasks` found in the `ProblemTracker`
of `Editor`. It is a package of its own because `Editor` takes no dependency that a host with no task needs, and the records
of `Toolkit.Tasks` name no editor type, so the reference runs from the editor package down to the leaf.

The quick pick is not an editor feature: its controller needs the synchronization context of the thread that
creates it and nothing else, and its popup is drawn against any element of a host. It sits in `Toolkit`, so a
host with no editor, such as a 3D view, takes a command palette without a `CodeKit` package.

The modes that list what a `CodeKit` package owns implement the provider contract of `Toolkit.QuickPick` in that
package. The files mode sits in `Toolkit.QuickPick.Files`, which owns the file list, the command mode sits in
`Toolkit.QuickPick.Commands`, which lists a `Toolkit.Commands` catalog, and the go to line and symbol modes sit in
`LanguageFeatures.Controllers`, which drives the editor, `IDocumentSymbolProvider` and `IWorkspaceSymbolProvider`.
`Toolkit.QuickPick` cannot hold them, because it would then reference `CodeKit` and break the family rule. The open
editors mode names no `CodeKit` type, because the host describes its tabs with `OpenTabDescriptor`, so it sits in
`Toolkit.QuickPick`.

`Editor.Bookmarks` holds the one file-persistence seam of `Editor` (`IBookmarkStore`, with the sidecar file system and
the workspace state file behind it), because a bookmark set is the only `Editor` data that outlives its document session, and the document
store in `Documents` stores text, not annotations. Every other `Editor` type works on text it is given.

A type belongs in `Editor` when it names no engine type, needs no dependency that `Editor` lacks, and is
either about editor text or used by two or more packages. A type that every editor package reads and that
needs nothing from `Editor` belongs in `Nickelony.CodeKit.Text`. A job that is not about editor text, such as
process running or file watching, is a `Toolkit` package (`Nickelony.Toolkit.Subprocess`), so a host takes it
without taking the editor packages. The package catalog of the root
[README](https://github.com/Nickelony/Toolkit/blob/main/README.md#package-catalog) lists what ships, whereas a
tier is a dependency level.

`Nickelony.Lsp.Provider.Abstractions` holds the contract of a language provider that an editor host
codes against: `ILanguageServerFeatureProvider`, its capability snapshot and its failure payloads. A host, a
test double and a second implementation of that contract reference it without the client or the provider
framework, so the contract is the one thing that the implementations must agree on.

The packages ship in lockstep. Every package carries one version, and `dotnet pack` writes each dependency on
another in-repo package as an exact range, so restore reports a host that mixes versions instead of leaving a
`MissingMethodException` or a `TypeLoadException` for run time. The `PinProjectReferenceVersions` target of
`Directory.Build.targets` writes the range, and `TheBuildPinsEveryProjectReferenceToItsExactVersion` keeps the
target. A package that read another package's internals would break at run time on any mismatch, so the
[internals rule](#internals) keeps them private.

## Slices

A **slice** is one feature, named once and used by every package that holds a piece of it. The name comes from the
LSP or from the editor feature (`Completion`, `Hover`, `Bookmarks`), and it names the feature's folder in each
package and, in `CodeKit`, its namespace. A reader who knows a feature's name finds its files in every tier, and renaming
the feature changes one word.

- `Completion` is a folder of `Nickelony.Lsp.Protocol`, in the neutral
  `LanguageFeatures` package and in each binding's language-features package, and it is a namespace in
  `LanguageFeatures` and in each of those binding packages.
- `Bookmarks` has no language-server half: it is a folder and a namespace in `Editor` and in each base binding.

A slice name can exist in Text or Editor and in LanguageFeatures with different meanings, because they model the
same feature at different levels:

- `Diagnostics` is the render primitive of a diagnostic span in Text and the diagnostic payload in LanguageFeatures.
- `Editing` is the offset-based edit kernel in Text and the LSP edit payloads in LanguageFeatures.
- `Formatting` is a synchronous text-to-text formatter in Editor and an asynchronous provider of edits in
  LanguageFeatures.
- `Navigation` is caret history and the navigation location of an editor in Editor and definition and reference
  locations in LanguageFeatures.

Text and Editor are offset-based, local and synchronous, and LanguageFeatures is shaped by providers: its
requests and most of its payloads address offsets, and the locations that name a place in another document use
positions.
`SliceGuardTests` lists these four names, so a fifth shared name fails until it carries a reason there.

A span of text is an offset range (`TextRange`) in the edit kernel of Text and a line and character range
(`TextPositionRange`) in the payloads of LanguageFeatures that address a position, because the edit kernel works on
offsets and a language server speaks positions.
`TextLineMap` converts between them, and a binding or a provider converts at its own boundary.

A feature has one request contract, and it lives in LanguageFeatures beside the feature's request and result
records: `IHoverProvider` is the only interface that answers a hover request, so a language server, a local
catalog and a test double all implement the same one. The `Lsp` packages inherit that contract
instead of declaring a twin, and a feature whose results reach the host without a request is a source in the
same slice (`IDiagnosticsSource`). A consumer of one feature depends on that feature's interface alone and
mocks it alone.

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
  [provider internals guide](ProviderDocumentsInternals.md#document-identity) says how the provider uses it.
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

## Internals

A shipped package reads no other package's internals. A package that extends another one, such as a language provider
built on the provider framework, uses only the public or protected surface that package documents, so the same route
stays open to a host and stays tested by the repository's own packages. `InternalsVisibleTo` names only test
assemblies.

## Log event ids

A package whose log events are a host-facing contract takes a numeric block for its event ids, and the blocks
are disjoint, so an id identifies one event across these packages:

| Packages | Block |
| --- | --- |
| The LanguageFeatures controllers package and its binding packages | 1000-1169 |
| The Markdown package and its binding packages | 2000-2003 |
| The TextMate package | 3000-3004 |
| `Nickelony.Toolkit.KeyBindings` | 4000-4008 |
| The Themes package | 5000-5001 |

A package that adds host-facing events takes an unused block and adds it to this table. Inside the Controllers
block, each feature takes its own decade (1000, 1010, and so on), so the block's upper bound grows by a decade
per feature. The id and name of each log are declared on the `LoggerMessage` attribute that produces it.

## Evolution after publication

Once a package is published, a breaking change to its public surface costs a major version, and an additive
change ships in any minor release. A change is breaking when a host that compiled against the previous version
fails to build, fails to bind at run time, or sees different behavior, so the classes are:

| Change | Class |
| --- | --- |
| A new type, or a new overload that no existing call binds to ambiguously | Additive |
| A new optional, init-only property on a record, record struct or class (not `required`) | Additive |
| A new virtual member on a public base type | Additive |
| A new member of an `...Outcome` enum, or of another enum whose remarks say it can grow | Additive |
| A new string in a `...FailureCodes` set | Additive |
| A new interface member with a default implementation | Additive |
| A new sibling interface that a type implements beside the one it has | Additive |
| A changed text of an answer of the agent bridge, with the first word of an error kept | Additive |
| A new tool of the agent bridge | Additive |
| A changed tuning or visual default: a timeout, a debounce, a cache size, a color or a layout metric | Additive |
| A rename, removal or move of a type or member to another namespace or package, a parameter rename included, because a named argument binds to it | Breaking |
| A changed default value or default behavior, output a host can observe included but a tuning or visual default and the text of a bridge answer excepted | Breaking |
| A new positional record parameter, or a new `required` member | Breaking |
| A new optional parameter on an existing method, because a compiled caller binds to the old signature | Breaking |
| A new overload that an existing call binds to ambiguously, such as a second delegate type that the same lambda fits (CS0121) | Breaking |
| A new abstract member on a public base type, or a new interface member without a default implementation | Breaking |
| A new member of a closed enum, which [the growth routes](#growth-routes) define | Breaking |
| A reordered or renumbered enum member | Breaking |
| A stricter validation, or a new exception from an existing member | Breaking |
| A fix that brings behavior to what its documentation states | Patch |
| A fix of behavior that no documentation states | Breaking |

The fix rows outrank the others, so a fix that throws the exception a member documents is a patch. A contract is what
the documentation of a member or a guide states, and a test alone does not make one.

A tuning or visual default sets how fast the library reacts or how a control looks, so its value is not a
contract, and a host that needs a particular value sets it on the option. A limit that truncates or refuses output,
such as the bound on a captured stream or on a frame, is not a tuning default, because a changed limit changes the
result of a call.

A new interface member takes a default implementation, which every target framework of the repository supports;
where a default cannot be written, the new member goes on a sibling interface that a host opts into.

### Growth routes

Each kind of public type has one route for new members. The remarks of a type state a rule of its own only where
the type differs from the route below.

- **Outcome enums.** Every public `...Outcome` enum can grow, so a host `switch` over one keeps a default
  branch, unless the enum's remarks say its set is closed by definition, as those of
  `KeyStrokeDispatchOutcome` do. Without a default branch, a new member reaches the `switch` unhandled, which
  costs a host most.
- **Other enums.** Every other enum is closed unless its remarks say it can grow, as those of `QuickPickFilterMode`
  do, so a host that switches over a closed enum needs no default branch.
- **Open kinds.** A kind a host may extend is a sealed class with static members, such as
  `CompletionItemKind`, and not an enum, so a new well-known member is additive. A host that draws by kind
  keeps a default branch for the kinds it does not know, a custom one included.
- **Failure codes.** A `...FailureCodes` string set is open, so a host that branches on a code keeps a default branch,
  and a failure mode that the operation's result had no word for arrives as a new code.
- **Interfaces.** An interface that a host can implement, whether as an adapter, a decorator or a fake, grows by a
  default member or by an interface that the library reads with a type test, as the coordinator reads
  `IDocumentPublishingView` on a view that implements it beside `IDocumentView`.
- **Hooks and profiles.** A hooks type and `LanguageServerProfile` grow by an optional init-only property, never
  by a positional parameter and never by a `required` member.
- **Wire records.** A record of `Nickelony.Lsp.Protocol` grows the same way, because most of its public types are
  positional records.
- **Markdown nodes.** The `MarkdownBlock` and `MarkdownInline` records of the content model and the
  `MarkdownBlockPlan` and `MarkdownInlinePlan` records of the render plan are open families, so a new node type is
  additive and a host `switch` over one keeps a default branch.
- **Markdown emitters.** The emitters of the bindings throw on an unknown plan node, because the planner and the
  emitters ship at one version, so a node type arrives with its case.
- **Bridge tools and text.** An MCP client lists the tools of the agent bridge at run time, so a new tool is
  additive. An answer's text may change in a minor release, while the first word of an error is stable, as the
  [commands guide](CommandsAgentBridgeGuide.md#the-agent-bridge) says.

An aggregate interface that a host implements, such as `ILanguageServerFeatureProvider`, never gains a base
interface, because that adds abstract members to every implementer. A feature added after publication arrives as a
sibling interface that the provider also implements, and a consumer reads it with a type test (`as` or `is`), so a
decorator or a fake that lacks it stays valid.

### Versions

The version number carries the classes of the table: a major version holds breaking changes, a minor version
additive ones, and a patch version holds the fixes that the table classes as a patch.

- **Prerelease.** A version with a prerelease suffix carries no compatibility promise.
- **Lockstep.** Every package ships at one version, and a package depends on another package of the repository at
  exactly that version, so a host that mixes versions fails at restore and not at run time.
- **Persisted formats.** A document a release writes loads in every later release of the same major version.
  The key binding overrides document carries a schema version and reads only the current one, so a release
  raising the version reads the one it replaces too, or waits for a major version.
- **Bookmark state.** The `bookmarks.json` state file of `BookmarkWorkspaceStore` follows the same rule. The bookmark
  sidecar has no version, so a release adds to its [format](EditorGuide.md#bookmarks) only with a line that an older
  reader skips.
- **Log event ids.** An event id of the [table above](#log-event-ids) keeps its event and its name, and a new event
  takes an unused id of the block of its package.
- **Dependencies.** A dependency whose types appear in the public surface of a package, such as an editor engine,
  the logging abstractions or `System.Text.Json`, moves to a new major version only with a major version of the
  package, because a host compiled against the old types fails to bind.
- **Dependency ranges.** The editor engines, Markdig and TextMateSharp state a range that stops below the next
  major, so a restore never picks one for a host.
- **Dependency floors.** The logging abstractions and `System.Text.Json` state a floor only, because they
  follow the runtime of the host and a cap would turn away a host on a newer one.
- **Range source.** `Directory.Packages.props` states each range once, and `PackedDependencyGuardTests` reads them
  back from the nuspec of packed packages.
- **Retirement.** A member leaves the surface in two steps: a minor release marks it `[Obsolete]` and names its
  replacement, and the next major release deletes it.

No entry of [BACKLOG.md](https://github.com/Nickelony/Toolkit/blob/main/BACKLOG.md) outside its release work of 1.0 and
its plan for 2.0 is breaking by this table: each entry is additive, fixes behavior that a document states, or touches no
public surface.

Every package targets `net8.0`, and the WPF packages target `net8.0-windows`, which `TargetFrameworkGuardTests`
keeps. An application on a later .NET consumes them unchanged. No package targets `netstandard2.0`,
because the code relies on the `ArgumentNullException.ThrowIfNull` family and on language and library
features that neither .NET Standard version has, and .NET Framework hosts are not the audience. Raising the
floor is a target-framework change, which is breaking for a host that stays on the older runtime, so it waits
for a major version.

## Terms

### Binding

A **binding** connects the neutral editor logic to one editor engine: the `Wpf` packages for AvalonEdit, or the
`Avalonia` packages for AvaloniaEdit. Each binding has a base package and feature layers, such as language features,
Markdown and TextMate, and the same feature exists in every binding. The last segment of a package id names the UI
framework (`Wpf`, `Avalonia`) for the editor bindings, the key-binding adapters and the quick-pick popups alike,
because a host chooses by UI framework. An editor binding project states its engine once, as
`<EditorEngine>Wpf</EditorEngine>` or `<EditorEngine>Avalonia</EditorEngine>`.

### UI-framework-neutral

A package or type is **UI-framework-neutral** when it references no UI framework, so a host on any UI framework, or on
none, can take it. The packages with a `.Wpf` or `.Avalonia` suffix are the ones that name a framework, and every
other package is neutral.

### Workspace

A **workspace** is the folders a host opens and the files below them, as in VS Code's `workspace` and the LSP's
workspace folders. The provider reports its folders and file changes to the server, and a workspace edit changes
several of its files. The text of the documents a host has open is not the workspace: the `Documents` package keeps
it in a [document store](DocumentStoreGuide.md), and the open editor panes that show it are
[views](DocumentViewsGuide.md). What a host remembers about a workspace, such as its open tabs and the bookmarks of its
documents, is its [workspace state](WorkspaceStateGuide.md).
