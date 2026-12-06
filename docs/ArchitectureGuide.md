# Architecture guide

This page states the rules that place every package and folder in the repository, and the reason for each.
Read it before you add a project, a project reference, a `shared/` folder or an `InternalsVisibleTo` grant,
and read the [namespaces page](ArchitectureNamespacesGuide.md) before you add a namespace. The [home
page](index.md) names the packages by feature, and the root
[README](https://github.com/Nickelony/Toolkit/blob/main/README.md#package-catalog) catalogs them.

- [Namespaces and one home for each rule](ArchitectureNamespacesGuide.md) owns the namespace rules, the shared
  primitives and the one-home rule.
- [Changing a published package](ArchitectureEvolutionGuide.md) owns the classes of change to a published
  package, the growth routes and the versions.

## Families

A **family** is the segment that follows `Nickelony.` in a package id. It answers one question, so a reader
can place a package without reading it:

| Family | A package belongs here when |
| --- | --- |
| `Nickelony.CodeKit` | it only means something next to a code editor |
| `Nickelony.Lsp` | it speaks the Language Server Protocol |
| `Nickelony.Toolkit` | it is useful to an application with no code editor, such as a 3D map editor |

`CodeKit` holds the text model, the editor logic and the editor bindings. `Lsp` holds the message types, the
client and the language packages. `Toolkit` holds what an application takes with or without an editor, such as
the key bindings, the quick pick and the docking of panes. The package catalog of the root README lists every
package of each family.

A feature such as the command runner, the key bindings or the quick pick is a group of packages in the
`Toolkit` family, not a family of its own, because a family answers a placement question and these packages
answer it like the leaves around them.

The folder of a project follows its id, so a reader finds a project from its name alone. A package sits in
`src/{Family}/` and its test project in `tests/{Family}/`. A sample host sits directly below `samples/`, and
the benchmark project sits directly below `benchmarks/`.

A `CodeKit` project sits in the folder of its feature, the third segment of its id. So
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
| Only `Nickelony.CodeKit.Documents.Views` references `Nickelony.CodeKit.Documents`. | `OnlyTheViewsPackageMayReferenceTheDocumentsPackage`, and the `GuardNoDocumentsPackageReferences` target of `Directory.Build.targets` | An editor binding takes no document store, so the engine-free `DocumentTextViewBase` of `Documents.Views` connects an editor to it. The packages `Documents.Views.Wpf` and `Documents.Views.Avalonia` are the optional adapters that derive the view of each engine. `Documents.Views.FileOperations` is the optional adapter that lets the file operations of a host follow the open documents, so a host takes the store only with them. The target also stops a reference that a project file hides from the test, and it exempts the packages whose id starts with `Nickelony.CodeKit.Documents.Views`. |
| A [UI-framework-neutral](#ui-framework-neutral) library enables no WPF or Windows Forms, targets no `-windows` framework, and references no UI-framework package and no package typed to one editor engine. | `AUiFrameworkNeutralLibraryEnablesNoUiFrameworkAndReferencesNoEnginePackage`, `TheSourceBuildPropsMarkEveryLibraryUnderSrc`, and the `GuardUiFrameworkNeutralPackages` target of `Directory.Build.targets` | A UI-framework-neutral library loads on every operating system that runs .NET 8 and under every UI framework, so the engine stays in the `Wpf` and `Avalonia` packages. The target reads the evaluated properties, which include the ones that another imported file sets. It reads the name of a library to tell an engine package from a neutral one, so a new library is guarded with no list to edit. |
| `Nickelony.Toolkit.Commands` and `Nickelony.Toolkit.KeyBindings` reach each other in neither direction. | `TheCommandsAndKeyBindingsPackagesReachEachOtherInNeitherDirection` | An agent or a script has no keyboard, and a host may run commands of its own, so neither package takes the other. |
| Only `Nickelony.Toolkit.Commands` references `System.Text.Json`. | `OnlyTheCommandsPackageReferencesSystemTextJson` | The runtime of `net8.0` lacks the schema generator, and the cost of the newer package stays on the hosts that run commands. |
| Only `Nickelony.Toolkit.Commands.Mcp`, the projects that reference it and the benchmark project turn central transitive pinning off. | `OnlyTheAgentBridgeAndTheProjectsThatReferenceItTurnCentralPinningOff` | The MCP SDK needs a newer logging abstraction than the central pin holds, and BenchmarkDotNet needs a newer compiler package than the test-only pin. Pinning stays on everywhere else so a fixed release of a dependency still reaches every host. |
| A project of one editor engine references that engine only, and a language package builds on the provider framework, never on another language package. | `NoProjectReferencesAProjectOfAnUnrelatedFamily` | A host chooses an engine once, and a shared rule lives in a package both sides reference instead of in a cross reference. |

`ProjectReferenceGuardTests` also holds the table of references that each library may take, so a new reference
is a decision made in that table. The dependency diagram of the root
[README](https://github.com/Nickelony/Toolkit/blob/main/README.md#dependency-diagram) must match the project
files, which `ReadmeDiagramGuardTests` keeps. A library that references the provider framework is a language
package and needs no row.

No family has a meta-package. A host references the top package of the feature it uses, and NuGet brings the
packages below it, so `Nickelony.CodeKit.LanguageFeatures.Wpf` alone brings the editor stack. The [import
map](ConsumerIntegrationImportMap.md#packages-and-imports-by-feature) names the package to reference for each
common host. A meta-package would add a package that only names the others, and adding one breaks no host.

## Tiers

A **tier** is a level of the package graph, and a package references only packages in a lower tier. The
families cross the tiers. `Toolkit` holds the lowest packages and some packages above them, `CodeKit` stacks
from its text model up to the engine bindings, and the `Lsp` packages reach `CodeKit` only through its text
model and its language-feature contracts:

```text
 editor bindings (one engine each)          Lsp language packages and provider
 CodeKit.*.Wpf, CodeKit.*.Avalonia          Lsp.Lua, Lsp.Roslyn, Lsp.Provider
              |                             reach only Text, LanguageFeatures
              |                             and the Toolkit leaves
              v                                          |
       neutral packages (no engine, no language          |
       server): LanguageFeatures, Controllers,  <--------+ (LanguageFeatures)
       Markdown, Chat, TextMate, ColorThemes, Documents, Documents.Views
                 |                                |
                 v                                v
 CodeKit.Editor (engine-free,          Toolkit packages: Commands, quick pick, file watching,
 references Text, Toolkit leaves)      key bindings, EditorGroups, Docking, and the leaves they share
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

The package is named for its controllers, because each feature centers on one. VS Code's
`src/vs/editor/contrib/` does the same: each editor contribution centers on a controller (`SuggestController`,
`CodeActionController`) with its sessions and models beside it.

`Documents` holds the document store, and `Nickelony.Toolkit.QuickPick.Files` holds the quick-open file list,
which follows the file system through `Nickelony.Toolkit.FileWatching`. The two are separate packages because
a leaf such as `FileWatching` holds one job: a host that only stores documents takes no quick-pick or
file-watching package. The tiers keep a host from taking more than it uses, and they keep a lower package from
changing because a higher one does:

- An `Lsp` package reaches `CodeKit` only through `Text` and `LanguageFeatures`, and reaches the `Toolkit`
  leaves it needs, which the [dependency
  diagram](https://github.com/Nickelony/Toolkit/blob/main/README.md#dependency-diagram) lists. So a
  language-server host takes no editor engine and no controller.
- An editor binding never references an `Lsp` package, so a host that wants an editor control takes no
  language server.
- A `Toolkit.KeyBindings` adapter references the key-binding package only, so key handling works in any
  application.
- The quick-pick packages reference `Toolkit` packages only, and `Nickelony.Toolkit.QuickPick` takes
  `Nickelony.Toolkit.FuzzyMatching`, `Nickelony.Toolkit.AsyncCoordination` and `Nickelony.Toolkit.LocalPaths`
  alone. So a command palette works in any application with no editor and no `CodeKit` package.
- A package that serves one narrow job, such as the fuzzy matcher, the Windows job object, the async
  coordination, the local-path rules or the LSP message types, references no other package of the repository.
- The language-server client takes the protocol package, the async coordination, the local-path rules and the
  process package, whose child-process lifetime guard binds the server process. It takes no other package of
  the repository.
- `Documents.Views` is the one package that references `Documents`, which the guard table above keeps.
- The view of an engine, `EditorDocumentView`, sits in the package of that engine (`Documents.Views.Wpf` and
  `Documents.Views.Avalonia`), because an editor binding must not reference the store. A host with another
  editor control derives its own view from the base.
- `Documents.Views` also references `LanguageFeatures`, because `WorkspaceEditApplier` applies a
  language-server `WorkspaceEdit` to the tracked documents, and `DocumentSynchronizer` mirrors the documents
  that have a view to an `IDocumentSynchronizationTarget`, such as a language server.
- `Toolkit.EditorGroups` holds the `EditorLayout` and the close rules, and references only `LocalPaths`,
  `AsyncCoordination` and `Windowing`, because a document is named by its `DocumentUri` and a floating area keeps
  its place as the `WindowBounds` that a host fits to the screens that exist. It names no store and no editor, so it
  and the three docking packages that reference it sit in the `Toolkit` family: a host with no text documents,
  such as a 3D map editor, docks its panels without the document stack, and the family guard keeps the claim.
  `EditorTabCloser` takes the unsaved check as a hook, and `Documents.Views` answers it for the documents of a
  coordinator with `IsDocumentDirty`, so neither package references the other.

`Nickelony.CodeKit.Text` references only the `Nickelony.Toolkit.TextDiff` and `Nickelony.Toolkit.TextFiles`
leaves. It holds the text model that every package reads: snapshots, ranges, positions, line maps, the edit
kernel, identifier boundaries, diagnostic spans and the numeric argument checks. It takes `TextFiles` for the
line-terminator rules that its line maps and edit kernel apply, and it adds only the reading of a terminator
from a snapshot (`LineTerminatorProbe`). The [Text guide](TextGuide.md) owns the rules of each area, and the
namespaces are the inventory.

`Nickelony.CodeKit.Editor` references `Text` and the `Nickelony.Toolkit` leaves that its bookmark stores and
its editor context build on: the atomic write of a file, the local-path rules, the line-terminator rules, the
color models, the text diff, the find pattern, the [workspace state](WorkspaceStateGuide.md) and the debouncer
of the async coordination. Its types group by their reader. The [editor guide](EditorGuide.md) and the pages
it lists own the rules of each area, and the namespaces are the inventory:

- The host-facing engines that bindings and hosts call, such as comment scanning and planning, auto-closing,
  formatting and indentation, the language configuration and the catalog of languages, find and replace,
  highlighting rules, bookmarks, line status and navigation.
- The engine-free primitives that several editor packages share, such as color and change notifications.

`Nickelony.CodeKit.Editor.Commands` holds the commands that serve the editor context, the navigation of the
open documents, the diagnostics, the symbols and a proposed change to a command runner and its agent bridge.
It is a package of its own because the commands need `Nickelony.Toolkit.Commands`, which brings
`System.Text.Json`. A host that reads the editor context with no command runner takes neither. It references
`LanguageFeatures` for the symbol providers its hooks take, and no review or document-store package: the host
shows a proposed change through a hook.

`Nickelony.CodeKit.Editor.Tasks` files the problems that a task of `Nickelony.Toolkit.Tasks` found in the
`ProblemTracker` of `Editor`. It is a package of its own because `Editor` takes no dependency that a host with
no task needs, and the records of `Toolkit.Tasks` name no editor type. So the reference runs from the editor
package down to the leaf.

The quick pick is not an editor feature. Its controller needs the synchronization context of the thread that
creates it and nothing else, and its popup is drawn against any element of a host. It sits in `Toolkit`, so a
host with no editor, such as a 3D view, takes a command palette without a `CodeKit` package.

A mode that lists what a package owns implements the provider contract of `Toolkit.QuickPick` in that package.
The files mode sits in `Toolkit.QuickPick.Files`, which owns the file list, and the command mode sits in
`Toolkit.QuickPick.Commands`, which lists a `Toolkit.Commands` catalog. The go to line and symbol modes sit in
`LanguageFeatures.Controllers`, which drives the editor, `IDocumentSymbolProvider` and
`IWorkspaceSymbolProvider`. `Toolkit.QuickPick` cannot hold them, because it would then reference `CodeKit`
and break the family rule. The open editors mode names no `CodeKit` type, because the host describes its tabs
with `OpenTabDescriptor`, so it sits in `Toolkit.QuickPick`.

`Editor.Bookmarks` holds the one file-persistence seam of `Editor` (`IBookmarkStore`, with
`BookmarkSidecarStore` and `BookmarkWorkspaceStore` behind it), because a bookmark set is the only `Editor` data that
outlives its document session, and the document store in `Documents` stores text, not annotations. Every other
`Editor` type works on text it is given.

A type belongs in `Editor` when it names no engine type, needs no dependency that `Editor` lacks, and is
either about editor text or used by two or more packages. A type that every editor package reads and that
needs nothing from `Editor` belongs in `Nickelony.CodeKit.Text`. A job that is not about editor text, such as
process running or file watching, is a `Toolkit` package (`Nickelony.Toolkit.Subprocess`), so a host takes it
without taking the editor packages. The package catalog of the root
[README](https://github.com/Nickelony/Toolkit/blob/main/README.md#package-catalog) lists what ships, whereas a
tier is a dependency level.

`Nickelony.Lsp.Provider.Abstractions` holds the contract of a language provider that an editor host codes
against: `ILanguageServerFeatureProvider`, its capability snapshot and its failure payloads. A host, a test
double and a second implementation of that contract reference it without the client or the provider framework.
So the contract is the one thing that the implementations must agree on.

The packages ship in lockstep. Every package carries one version, and `dotnet pack` writes each dependency on
another in-repo package as an exact range. So restore reports a host that mixes versions, instead of leaving a
`MissingMethodException` or a `TypeLoadException` for run time. The `PinProjectReferenceVersions` target of
`Directory.Build.targets` writes the range, and `TheBuildPinsEveryProjectReferenceToItsExactVersion` keeps the
target. A package that read another package's internals would break at run time on any mismatch, so the
[internals rule](#internals) keeps them private.

## Slices

A **slice** is one feature, named once and used by every package that holds a piece of it. The name comes from
the LSP or from the editor feature (`Completion`, `Hover`, `Bookmarks`), and it names the feature's folder in
each package and, in `CodeKit`, its namespace. A reader who knows a feature's name finds its files in every
tier, and renaming the feature changes one word.

- `Completion` is a folder of `Nickelony.Lsp.Protocol`, in the neutral `LanguageFeatures` package and in each
  binding's language-features package. It is a namespace in `LanguageFeatures` and in each of those binding
  packages.
- `Bookmarks` has no language-server half: it is a folder and a namespace in `Editor` and in each base
  binding.

A slice name can exist in Text or Editor and in LanguageFeatures with different meanings, because they model
the same feature at different levels:

- `Diagnostics` is the render primitive of a diagnostic span in Text and the diagnostic payload in
  LanguageFeatures.
- `Editing` is the offset-based edit kernel in Text and the LSP edit payloads in LanguageFeatures.
- `Formatting` is a synchronous text-to-text formatter in Editor and an asynchronous provider of edits in
  LanguageFeatures.
- `Navigation` is caret history and the navigation location of an editor in Editor, and definition and
  reference locations in LanguageFeatures.

Text and Editor are offset-based, local and synchronous. LanguageFeatures is shaped by providers: its requests
and most of its payloads address offsets, and the locations that name a place in another document use
positions. `SliceGuardTests` lists these four names, so a fifth shared name fails until it carries a reason
there.

A span of text is an offset range (`TextRange`) in the edit kernel of Text and a line and character range
(`TextPositionRange`) in the payloads of LanguageFeatures that address a position, because the edit kernel works on
offsets and a language server speaks positions. `TextLineMap` converts between them, and a binding or a
provider converts at its own boundary.

A feature has one request contract, and it lives in LanguageFeatures beside the feature's request and result
records. `IHoverProvider` is the only interface that answers a hover request, so a language server, a local
catalog and a test double all implement the same one. The `Lsp` packages inherit that contract instead of
declaring a twin. A feature whose results reach the host without a request is a source in the same slice
(`IDiagnosticsSource`). A consumer of one feature depends on that feature's interface alone, and mocks it
alone.

## Internals

A shipped package reads no other package's internals. A package that extends another one, such as a language
provider built on the provider framework, uses only the public or protected surface that package documents. So
the same route stays open to a host and stays tested by the repository's own packages. An `InternalsVisibleTo`
grant names only the test assembly of its own project.

## Log event ids

A package whose log events are a host-facing contract takes a numeric block for its event ids. The blocks are
disjoint, so an id identifies one event across these packages:

| Packages | Block |
| --- | --- |
| The LanguageFeatures controllers package and its binding packages | 1000-1179 |
| The Markdown package and its binding packages | 2000-2003 |
| The TextMate package | 3000-3004 |
| `Nickelony.Toolkit.KeyBindings` | 4000-4008 |
| The ColorThemes package | 5000-5001 |

A package that adds host-facing events takes an unused block and adds it to this table. Inside the Controllers
block, each feature takes its own decade (1000, 1010, and so on), so the block's upper bound grows by a decade
per feature. The id and name of each log are declared on the `LoggerMessage` attribute that produces it. An id that a package
retires is never given to another event, so a filter of a host keeps its meaning: the LanguageFeatures block retires `1012`.

## Terms

### Binding

A **binding** connects the neutral editor logic to one editor engine: the `Wpf` packages for AvalonEdit, or
the `Avalonia` packages for AvaloniaEdit. Each binding has a base package and feature layers, such as language
features, Markdown and TextMate, and the same feature exists in every binding. The last segment of a package
id names the UI framework (`Wpf`, `Avalonia`) for the editor bindings, the key-binding adapters and the
quick-pick popups alike, because a host chooses by UI framework. An editor binding project states its engine
once, as `<EditorEngine>Wpf</EditorEngine>` or `<EditorEngine>Avalonia</EditorEngine>`.

### UI-framework-neutral

A package or type is **UI-framework-neutral** when it references no UI framework, so a host on any UI
framework, or on none, can take it. The packages with a `.Wpf` or `.Avalonia` suffix are the ones that name a
framework, and every other package is neutral.

### Workspace

A **workspace** is the folders a host opens and the files below them, as in VS Code's `workspace` and the
LSP's workspace folders. The provider reports its folders and file changes to the server, and a workspace edit
changes several of its files. The text of the documents a host has open is not the workspace. The `Documents`
package keeps that text in a [document store](DocumentStoreGuide.md), and the open editor panes that show it
are [document views](DocumentViewsGuide.md). What a host remembers about a workspace, such as its open tabs
and the bookmarks of its documents, is its [workspace state](WorkspaceStateGuide.md).
