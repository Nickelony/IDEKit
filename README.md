# <img width="32" height="32" alt="Nickelony Toolkit" src="https://github.com/user-attachments/assets/3b8c6718-3f76-4780-9872-168eee8fab74" /> Nickelony Toolkit - .NET libraries for code editors, language servers and desktop tools

Nickelony Toolkit is a set of lightweight .NET libraries in three families. Each family answers one question,
so a package is placed by what it is for, and a host takes only the families it needs:

| Family | A package belongs here when | It holds |
| --- | --- | --- |
| `Nickelony.CodeKit` | it only means something next to a code editor | The text model, the engine-free editor logic, the language-feature contracts and controllers, Markdown and TextMate support, the document store, and the WPF and Avalonia editor bindings. |
| `Nickelony.Lsp` | it speaks the Language Server Protocol | The message types, a client, a provider framework, and ready Lua and Roslyn language packages. |
| `Nickelony.Toolkit` | it is useful to an application with no code editor, such as a 3D map editor | Typed commands, key bindings and a quick pick for a command palette or a quick open, plus leaf libraries for files, paths, state, watching, matching, async work and processes. |

No family has a meta-package. Reference the top package of the feature you use and NuGet brings the rest: for
example, `Nickelony.CodeKit.LanguageFeatures.Wpf` alone brings the editor stack. The
[import map](docs/ConsumerIntegrationImportMap.md#packages-and-imports-by-feature) names that package for each common host.

[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

## Features

### CodeKit (`Nickelony.CodeKit.*`)

- **Text model** - snapshots, ranges and positions, the offset-based edit kernel, identifier boundaries, and
  diagnostic spans, referencing only the text diff and text files leaves.
- **Engine-free editor primitives** - comment and string scanning, auto-closing, indentation, and
  find/replace over the text model.
- **Language-feature contracts** - completion, hover, signature help, code actions, diagnostics,
  document and workspace symbols, folding ranges, and snippet payloads as plain editor types.
- **Document store** - open, reload, rename, delete, and edit application over a file system,
  with reservations that serialize conflicting operations; an optional view-coordination layer
  keeps attached document views in sync.
- **Editor bindings** - the WPF AvalonEdit binding (editing, language-feature controllers, Markdown
  rendering, TextMate highlighting) and its cross-platform AvaloniaEdit mirror.

### Lsp (`Nickelony.Lsp.*`)

- **Message types** - the request and response payloads and method names of the Language Server
  Protocol, with the tolerant JSON serialization that a client and a later server share.
- **Provider contract** - the interface a host codes against, with its capability snapshot and failure
  payloads, in `Nickelony.Lsp.Provider.Abstractions`, so a host takes it without the client.
- **Real LSP client** - process hosting, `initialize` handshake, capability negotiation,
  JSON-RPC over stdio or TCP via [StreamJsonRpc](https://github.com/microsoft/vs-streamjsonrpc), over the message types
  of `Nickelony.Lsp.Protocol`.
- **Lifecycle and recovery** - restart-on-crash at the provider layer, connection generation fencing, graceful
  shutdown, and workspace re-sync after restart.
- **Document tracking** - full and incremental text-document synchronization, plus a workspace
  file watcher that forwards file changes to the server.
- **Plug-and-play language packages** - point the Lua package at a `lua-language-server` executable, or the
  Roslyn package (C# and Visual Basic) at `roslyn-language-server`, and get
  language features, diagnostics, and semantic coloring in the editor.

### Toolkit (`Nickelony.Toolkit.*`)

- **Typed commands** - operations that a key, a menu, the command palette, a script and an agent run the same
  way, with JSON arguments, a generated parameter schema and a runner.
- **Key bindings** - a UI-framework-neutral key-binding catalog with persisted overrides, key dispatch and
  typed-text handling.
- **Agent bridge** - an MCP server over a local pipe that the current user can open, and on Windows the
  Administrators group too when the application runs elevated ([threat
  model](docs/CommandsAgentBridgeGuide.md#threat-model)).
- A local AI agent lists, describes and runs the commands of a running desktop application, and a host that
  does not start it exposes nothing.
- **Rebinding and display text** - validated user overrides with a defined precedence order, plus Windows,
  macOS, and Linux display-text formatters that need no UI framework, and WPF and Avalonia input adapters.
- **Command palette and quick open** - a UI-framework-neutral controller that picks a mode by the typed prefix,
  queries its provider, filters, ranks and previews the items, and accepts one. A host offers the modes
  it wants, from a command palette alone to the files, commands and symbols of an IDE.
- **WPF and Avalonia windows** - a popup with an input over a virtualized list, placed against any element of a
  host, with no editor control involved.
- **Fuzzy matching** - the subsequence scoring of the VS Code quick open, the word matching of its command
  palette and an approximate match that tolerates a typo, for any list that filters as the user types.
- **File watching** - debounced file-system watching that recovers the changes missed while a watcher was
  unavailable.
- **Local paths** - normalize a local file-system path to one spelling, compare paths by the case rule of the
  operating system, and find the casing a path has on disk, with nothing else referenced.
- **Atomic file writes** - stage beside the destination, flush and publish by a replace or a move, so a crash
  leaves the old file or the complete new one.
- **Text-file encoding** - decode and encode a file strictly. A UTF-8 or UTF-16 byte-order mark decides the
  encoding, an ordered list of candidates, such as UTF-8 and then an ANSI code page, decides the rest, and a
  write reproduces the bytes read for UTF-8, UTF-16 and the Windows code pages.
- **Workspace state** - choose where the state of a project folder lives, key the documents below the folder
  by workspace-relative paths, and read and write named state files whole and atomically.
- **Async coordination** - latest-wins request gates, a debouncer, a stop gate, callback containment and a
  UI-dispatcher contract, with nothing else referenced, and WPF and Avalonia adapters of that contract.
- **Batch process execution** - run an external process to completion and capture its output.

## Getting started

### Consume a ready provider

The fastest way to get going is to reference the **Lua** package and host a
`LanguageServerFeatureProvider` over `LuaLanguageServerProfileFactory.Create()` in the editor. The **Roslyn**
package follows the same shape with `RoslynLanguageServerProfileFactory`, which serves C# or Visual Basic through
`RoslynLanguage.CSharp` or `RoslynLanguage.VisualBasic`:

```sh
dotnet add package Nickelony.Lsp.Lua --prerelease
```

```csharp
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.Lsp.Lua;
using Nickelony.Lsp.Provider;
using Nickelony.Lsp.Provider.Abstractions;
using Nickelony.Toolkit.LocalPaths;

var provider = new LanguageServerFeatureProvider(
    LuaLanguageServerProfileFactory.Create(),
    workspaceRootFolderPaths: ["/home/user/workspace"],   // for example @"C:\my\workspace" on Windows
    serverExecutablePath: "/opt/lua-language-server/bin/lua-language-server");

provider.DiagnosticsChanged += (_, eventArgs) =>
{
    // Diagnostics for eventArgs.DocumentUri may arrive on a background thread - marshal to the
    // owning thread and show them in the editor's error list / squiggles.
};

const string sourceText = "local text = 'hi'\ntext:";
DocumentUri documentUri = DocumentUri.FromLocalPath("/home/user/workspace/main.lua");
provider.OpenDocument(documentUri, sourceText);

var completions = await provider.GetCompletionItemsAsync(
    new CompletionRequest(documentUri, sourceText, caretOffset: sourceText.Length));
```

### Compose a provider

A new language walks the composition path. Reference **Provider**, which brings **Provider.Abstractions** and
**Client** transitively, and ship a factory that returns a `LanguageServerProfile`. The profile carries what the
sealed `LanguageServerFeatureProvider` needs: the language identifier and display names, the watch
specifications, the client capabilities and the few hooks that only code can express:

```csharp
using Nickelony.Lsp.Provider;

public static class MyLanguageServerProfileFactory
{
    public static LanguageServerProfile Create() =>
        new()
        {
            LanguageId = "mylang",
            LanguageDisplayName = "My language",
            ServerDisplayName = "My language server",
            WatchSpecifications = [new("*.mylang", IncludeSubdirectories: true)],

            // The message defaults, the empty settings document and the default hooks fit a simple language.
            DiagnosticMappingPolicy = DiagnosticMappingPolicy.Default, // the default; null exposes no diagnostics
        };
}
```

A host passes the profile, the workspace roots and the server path to the provider:

```csharp
using Nickelony.Lsp.Provider;

var provider = new LanguageServerFeatureProvider(
    MyLanguageServerProfileFactory.Create(),
    workspaceRootFolderPaths: ["/home/user/workspace"],
    serverExecutablePath: "/opt/my-language-server/my-language-server");
```

The [Provider README](src/Lsp/Nickelony.Lsp.Provider/README.md) and the
[provider authoring guide](docs/ProviderAuthoring.md) describe the profile end to end; the Lua
package is the reference implementation.

See the [Lua package README](src/Lsp/Nickelony.Lsp.Lua/README.md) for the full example, or the
[Provider](src/Lsp/Nickelony.Lsp.Provider/README.md),
[Client](src/Lsp/Nickelony.Lsp.Client/README.md),
[Provider.Abstractions](src/Lsp/Nickelony.Lsp.Provider.Abstractions/README.md), and
[Protocol](src/Lsp/Nickelony.Lsp.Protocol/README.md) READMEs for the lower layers.
The [consumer integration guide](docs/ConsumerIntegration.md) documents construction,
disposal, event marshaling, document leases, and cancellation behavior.

## Architecture

At run time the editor calls a language package, which drives the language server through the provider
framework and the LSP client. Both speak the message types of `Nickelony.Lsp.Protocol`. The [dependency diagram](#dependency-diagram) lists each package's references.

```
┌───────────────────────────────┐
│         The editor            │
└───────────────┬───────────────┘
                │ uses
┌───────────────▼───────────────┐
│   Nickelony.Lsp.Lua / .Roslyn │  language packages
│                               │  (LanguageServerProfile factories)
└───────┬───────────────┬───────┘
        │               │
        │       ┌───────▼──────────────┐
        │       │ Provider             │  provider framework: lifecycle, document sync,
        │       │ (watcher + requests) │  workspace watching, request machinery
        │       └───────────────┬──────┘
        │                       │
┌───────▼───────────────┐ ┌─────▼───────────────┐
│ Provider.Abstractions │ │ Client              │  LSP over stdio (StreamJsonRpc)
│ (contracts)           │ │ (process + RPC)     │
└───────────────────────┘ └──────┬──────────────┘
                                 │ stdio (JSON-RPC)
                         ┌───────▼──────────────┐
                         │  Language server     │  for example LuaLS or roslyn-language-server
                         └──────────────────────┘
```

## Requirements

- .NET 8. The packages whose id ends in `.Wpf` target `net8.0-windows`, and every other package, the `.Avalonia`
  ones included, targets `net8.0`.
- The `.Avalonia` packages need Avalonia 12, and the `Nickelony.CodeKit.*.Avalonia` ones also need
  `Avalonia.AvaloniaEdit` 12. [`Directory.Packages.props`](Directory.Packages.props) holds the range of each: the lowest
  version they are built and tested against, up to but not including the next major, so a host on another Avalonia major
  is not supported.
- The **Lua** package additionally needs the `lua-language-server` executable at runtime
  (download from the [LuaLS releases](https://github.com/LuaLS/lua-language-server/releases)).
- The **Roslyn** package needs the `roslyn-language-server`
  executable at runtime. Get it as a .NET tool, `dotnet tool install --global roslyn-language-server --prerelease`,
  which needs a newer .NET runtime than the packages target ([server runtime](docs/RoslynGuide.md#server-runtime)
  names it and says how a missing one shows). The packages themselves target .NET 8.

## Package catalog

A host takes the areas that cover its feature and none of the others. The areas are a catalog of what ships;
the [architecture guide](docs/ArchitectureGuide.md#tiers) defines tiers as dependency levels and states the
direction of their references, and the [import map](docs/ConsumerIntegrationImportMap.md#packages-and-imports-by-feature)
names the package a common host references. Each package name links to its folder and README, and the
[dependency diagram](#dependency-diagram) lists each package's references.

### CodeKit

| Area | Packages | Purpose |
|---|---|---|
| **Text model** (references the text diff and text files leaves) | [`Nickelony.CodeKit.Text`](src/CodeKit/Text/Nickelony.CodeKit.Text/) | Text snapshots, ranges and positions, the offset-based edit kernel, identifier boundaries, and diagnostic spans, for any code editor. |
| **Text conversions** | [`Nickelony.CodeKit.Text.Roslyn`](src/CodeKit/Text/Nickelony.CodeKit.Text.Roslyn/) | Conversions between the text model and the spans, changes and line positions of Roslyn. |
| **Foundations** (UI-framework-neutral) | [`Nickelony.CodeKit.Editor`](src/CodeKit/Editor/Nickelony.CodeKit.Editor/), [`Nickelony.CodeKit.Editor.Commands`](src/CodeKit/Editor/Nickelony.CodeKit.Editor.Commands/), [`Nickelony.CodeKit.Editor.Tasks`](src/CodeKit/Editor/Nickelony.CodeKit.Editor.Tasks/), [`Nickelony.CodeKit.LanguageFeatures`](src/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures/), [`Nickelony.CodeKit.LanguageFeatures.Controllers`](src/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures.Controllers/), [`Nickelony.CodeKit.Chat`](src/CodeKit/Chat/Nickelony.CodeKit.Chat/), [`Nickelony.CodeKit.Markdown`](src/CodeKit/Markdown/Nickelony.CodeKit.Markdown/), [`Nickelony.CodeKit.TextMate`](src/CodeKit/TextMate/Nickelony.CodeKit.TextMate/), [`Nickelony.CodeKit.ColorThemes`](src/CodeKit/ColorThemes/Nickelony.CodeKit.ColorThemes/), [`Nickelony.CodeKit.Documents`](src/CodeKit/Documents/Nickelony.CodeKit.Documents/), [`Nickelony.CodeKit.Documents.Views`](src/CodeKit/Documents/Nickelony.CodeKit.Documents.Views/), [`Nickelony.CodeKit.Documents.Views.FileOperations`](src/CodeKit/Documents/Nickelony.CodeKit.Documents.Views.FileOperations/) | Editor primitives, editor contracts, the bridge that files the problems of a task in the problems list, the model of a chat transcript, the import of a Visual Studio Code color theme file, document store, optional document-view coordination, and the bridge that lets the file operations of a host follow the open documents. Reusable from any UI toolkit. |
| **Editor bindings** | [`Nickelony.CodeKit.Editor.Wpf`](src/CodeKit/Editor/Nickelony.CodeKit.Editor.Wpf/), [`Nickelony.CodeKit.LanguageFeatures.Wpf`](src/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures.Wpf/), [`Nickelony.CodeKit.Editor.Avalonia`](src/CodeKit/Editor/Nickelony.CodeKit.Editor.Avalonia/), [`Nickelony.CodeKit.LanguageFeatures.Avalonia`](src/CodeKit/LanguageFeatures/Nickelony.CodeKit.LanguageFeatures.Avalonia/) | Editor UI bindings: editing, documents, status, and the language-feature controllers, for WPF (AvalonEdit) and cross-platform Avalonia (AvaloniaEdit). |
| **Optional integrations** | [`Nickelony.CodeKit.Markdown.Wpf`](src/CodeKit/Markdown/Nickelony.CodeKit.Markdown.Wpf/), [`Nickelony.CodeKit.Chat.Wpf`](src/CodeKit/Chat/Nickelony.CodeKit.Chat.Wpf/), [`Nickelony.CodeKit.TextMate.Wpf`](src/CodeKit/TextMate/Nickelony.CodeKit.TextMate.Wpf/), [`Nickelony.CodeKit.Documents.Views.Wpf`](src/CodeKit/Documents/Nickelony.CodeKit.Documents.Views.Wpf/), [`Nickelony.CodeKit.Markdown.Avalonia`](src/CodeKit/Markdown/Nickelony.CodeKit.Markdown.Avalonia/), [`Nickelony.CodeKit.Chat.Avalonia`](src/CodeKit/Chat/Nickelony.CodeKit.Chat.Avalonia/), [`Nickelony.CodeKit.TextMate.Avalonia`](src/CodeKit/TextMate/Nickelony.CodeKit.TextMate.Avalonia/), [`Nickelony.CodeKit.Documents.Views.Avalonia`](src/CodeKit/Documents/Nickelony.CodeKit.Documents.Views.Avalonia/) | Leaf packages for a specific feature; each is optional. |

### Lsp

| Area | Packages | Purpose |
|---|---|---|
| **Protocol** (no references) | [`Nickelony.Lsp.Protocol`](src/Lsp/Nickelony.Lsp.Protocol/) | The message types of the Language Server Protocol and the serializer options that read and write them, for a client. |
| **Language-server packages** | [`Nickelony.Lsp.Provider.Abstractions`](src/Lsp/Nickelony.Lsp.Provider.Abstractions/), [`Nickelony.Lsp.Client`](src/Lsp/Nickelony.Lsp.Client/), [`Nickelony.Lsp.Provider`](src/Lsp/Nickelony.Lsp.Provider/), [`Nickelony.Lsp.Lua`](src/Lsp/Nickelony.Lsp.Lua/), [`Nickelony.Lsp.Roslyn`](src/Lsp/Nickelony.Lsp.Roslyn/) | The provider contract, an LSP client, a provider framework, a Lua provider, and a Roslyn provider for C# and Visual Basic. |

### Toolkit

| Area | Packages | Purpose |
|---|---|---|
| **Command surface** (UI-framework-neutral) | [`Nickelony.Toolkit.Commands`](src/Toolkit/Commands/Nickelony.Toolkit.Commands/), [`Nickelony.Toolkit.Commands.Mcp`](src/Toolkit/Commands/Nickelony.Toolkit.Commands.Mcp/), [`Nickelony.Toolkit.Commands.Mcp.Lua`](src/Toolkit/Commands/Nickelony.Toolkit.Commands.Mcp.Lua/), [`Nickelony.Toolkit.Commands.Surface`](src/Toolkit/Commands/Nickelony.Toolkit.Commands.Surface/), [`Nickelony.Toolkit.Commands.Surface.Wpf`](src/Toolkit/Commands/Nickelony.Toolkit.Commands.Surface.Wpf/), [`Nickelony.Toolkit.Commands.Surface.Avalonia`](src/Toolkit/Commands/Nickelony.Toolkit.Commands.Surface.Avalonia/), [`Nickelony.Toolkit.KeyBindings`](src/Toolkit/KeyBindings/Nickelony.Toolkit.KeyBindings/), [`Nickelony.Toolkit.KeyBindings.Wpf`](src/Toolkit/KeyBindings/Nickelony.Toolkit.KeyBindings.Wpf/), [`Nickelony.Toolkit.KeyBindings.Avalonia`](src/Toolkit/KeyBindings/Nickelony.Toolkit.KeyBindings.Avalonia/) | Typed commands with JSON arguments, a generated parameter schema and a runner, an MCP server that lets a local AI agent run them, a Lua script tool for the agent, the menus and toolbars of a catalog with WPF and Avalonia emitters, and key bindings with a key-binding catalog, persisted overrides, validation, rebinding, and key dispatch, for any application with a command surface. |
| **Quick pick** (UI-framework-neutral) | [`Nickelony.Toolkit.QuickPick`](src/Toolkit/QuickPick/Nickelony.Toolkit.QuickPick/), [`Nickelony.Toolkit.QuickPick.Wpf`](src/Toolkit/QuickPick/Nickelony.Toolkit.QuickPick.Wpf/), [`Nickelony.Toolkit.QuickPick.Avalonia`](src/Toolkit/QuickPick/Nickelony.Toolkit.QuickPick.Avalonia/), [`Nickelony.Toolkit.QuickPick.Files`](src/Toolkit/QuickPick/Nickelony.Toolkit.QuickPick.Files/), [`Nickelony.Toolkit.QuickPick.Commands`](src/Toolkit/QuickPick/Nickelony.Toolkit.QuickPick.Commands/), [`Nickelony.Toolkit.FuzzyMatching`](src/Toolkit/Nickelony.Toolkit.FuzzyMatching/) | A command palette or a quick open for any application: the controller, its WPF and Avalonia popups as a lookless control with a Light, Dark and high-contrast theme, the file list of a quick open, the commands of a catalog as a palette, and the fuzzy matching it ranks with. |
| **Color picker** (UI-framework-neutral, WPF and Avalonia) | [`Nickelony.Toolkit.ColorPicker`](src/Toolkit/ColorPicker/Nickelony.Toolkit.ColorPicker/), [`Nickelony.Toolkit.ColorPicker.Wpf`](src/Toolkit/ColorPicker/Nickelony.Toolkit.ColorPicker.Wpf/), [`Nickelony.Toolkit.ColorPicker.Avalonia`](src/Toolkit/ColorPicker/Nickelony.Toolkit.ColorPicker.Avalonia/) | The palettes of color slots, the texts of the default template and the swatch gesture kinds, which a view model names with no engine reference, and a lookless color picker that takes its whole look from theme keys and templates: a saturation and value square, channel sliders, swatches of recent colors and palettes with custom slots, hex and numeric fields, an optional intensity above 1, and a compact picker in a popup that anchors to an element or a rectangle, where a drag is a live change and Enter, OK or a click outside commits and Escape restores, with a Light, Dark and high-contrast theme in each engine. |
| **Files** (no editor) | [`Nickelony.Toolkit.LocalPaths`](src/Toolkit/Nickelony.Toolkit.LocalPaths/), [`Nickelony.Toolkit.AtomicFiles`](src/Toolkit/Nickelony.Toolkit.AtomicFiles/), [`Nickelony.Toolkit.TextFiles`](src/Toolkit/Nickelony.Toolkit.TextFiles/), [`Nickelony.Toolkit.EditorConfig`](src/Toolkit/Nickelony.Toolkit.EditorConfig/), [`Nickelony.Toolkit.WorkspaceState`](src/Toolkit/Nickelony.Toolkit.WorkspaceState/), [`Nickelony.Toolkit.FileWatching`](src/Toolkit/Nickelony.Toolkit.FileWatching/), [`Nickelony.Toolkit.FileEnumeration`](src/Toolkit/Nickelony.Toolkit.FileEnumeration/), [`Nickelony.Toolkit.FileOperations`](src/Toolkit/Nickelony.Toolkit.FileOperations/), [`Nickelony.Toolkit.ArchiveExtraction`](src/Toolkit/Nickelony.Toolkit.ArchiveExtraction/), [`Nickelony.Toolkit.RecycleBin`](src/Toolkit/Nickelony.Toolkit.RecycleBin/), [`Nickelony.Toolkit.FileSearch`](src/Toolkit/Nickelony.Toolkit.FileSearch/), [`Nickelony.Toolkit.FindPattern`](src/Toolkit/Nickelony.Toolkit.FindPattern/) | Path normalization with case-aware path comparison, on-disk casing and file-URI conversion, atomic file writes, the swap of a folder with a rollback and the processes that hold a file, strict text-file encoding with a byte-order mark and an ANSI code-page fallback, the `.editorconfig` settings of a file, the per-workspace state of a project folder, debounced file watching, a path glob filter and file-tree walk, file operations with name validation, conflicts, a trash and undo, an archive extraction that reads zip archives and never writes outside its folder, a send to the Windows recycle bin that never deletes permanently, find and replace in the files of a folder, and the find pattern that a find bar and a search of files share, for any application. |
| **Async coordination** (no editor) | [`Nickelony.Toolkit.AsyncCoordination`](src/Toolkit/AsyncCoordination/Nickelony.Toolkit.AsyncCoordination/), [`Nickelony.Toolkit.AsyncCoordination.Wpf`](src/Toolkit/AsyncCoordination/Nickelony.Toolkit.AsyncCoordination.Wpf/), [`Nickelony.Toolkit.AsyncCoordination.Avalonia`](src/Toolkit/AsyncCoordination/Nickelony.Toolkit.AsyncCoordination.Avalonia/) | Latest-wins request gates, debouncing and a UI-dispatcher contract, with WPF and Avalonia adapters of that contract, so the command runner and the other packages that take a dispatcher marshal to the UI thread of an application with no code editor. |
| **Processes** (no editor) | [`Nickelony.Toolkit.Subprocess`](src/Toolkit/Subprocess/Nickelony.Toolkit.Subprocess/), [`Nickelony.Toolkit.Subprocess.Windows`](src/Toolkit/Subprocess/Nickelony.Toolkit.Subprocess.Windows/) | A batch process runner with a child-process lifetime guard and the read of the login-shell environment, and the Windows job object that guard builds on, for any application. |
| **Text diff** (no editor) | [`Nickelony.Toolkit.TextDiff`](src/Toolkit/Nickelony.Toolkit.TextDiff/) | A line diff with a word diff, hunks to stage or revert and a three-way merge, for any application. |
| **Colors** (no editor) | [`Nickelony.Toolkit.ColorSpaces`](src/Toolkit/Nickelony.Toolkit.ColorSpaces/) | An ARGB color value with hexadecimal parsing and blending and the RGB, HSV and HSL models that a color picker edits, for any application. |
| **Modal** (UI-framework-neutral, WPF and Avalonia) | [`Nickelony.Toolkit.Modal`](src/Toolkit/Modal/Nickelony.Toolkit.Modal/), [`Nickelony.Toolkit.Modal.Wpf`](src/Toolkit/Modal/Nickelony.Toolkit.Modal.Wpf/), [`Nickelony.Toolkit.Modal.Avalonia`](src/Toolkit/Modal/Nickelony.Toolkit.Modal.Avalonia/) | The contract of a modal surface: the keys a button answers, where a modal shows, the session that carries its answer and how it ended, with a WPF and an Avalonia host that show any content in a window or as a dimmed overlay in the owner window, answer Enter and Escape by the role of a button, keep the focus inside the overlay and the window on the screens that exist, and look as a lookless overlay with a Light, Dark and high-contrast theme. |
| **Message box** (UI-framework-neutral, WPF and Avalonia) | [`Nickelony.Toolkit.MessageBox`](src/Toolkit/MessageBox/Nickelony.Toolkit.MessageBox/), [`Nickelony.Toolkit.MessageBox.Wpf`](src/Toolkit/MessageBox/Nickelony.Toolkit.MessageBox.Wpf/), [`Nickelony.Toolkit.MessageBox.Avalonia`](src/Toolkit/MessageBox/Nickelony.Toolkit.MessageBox.Avalonia/) | The preset button sets, icons and outcomes of the Windows message box and the host's own buttons, with a WPF and an Avalonia message box that the modal host shows in a window or as an overlay in the owner window, answer by the same keys, take one options record for the texts, images and presentation, and look as a lookless content control with a Light, Dark and high-contrast theme. |
| **Dialogs** (UI-framework-neutral, WPF and Avalonia) | [`Nickelony.Toolkit.Dialogs`](src/Toolkit/Dialogs/Nickelony.Toolkit.Dialogs/), [`Nickelony.Toolkit.Dialogs.Wpf`](src/Toolkit/Dialogs/Nickelony.Toolkit.Dialogs.Wpf/), [`Nickelony.Toolkit.Dialogs.Avalonia`](src/Toolkit/Dialogs/Nickelony.Toolkit.Dialogs.Avalonia/) | The contract of dialogs that a view model opens: a service that shows a view model and returns its typed result, a view-model base with accept, cancel, validation and a busy state, and the options of the open, save and folder pickers, with a WPF and an Avalonia service that show the view of the view model in a window or as an overlay over its owner, a view locator, a lookless dialog frame with a Light, Dark and high-contrast theme, and the pickers of the platform. |
| **Spaced panels** (WPF) | [`Nickelony.Toolkit.SpacedPanels.Wpf`](src/Toolkit/Nickelony.Toolkit.SpacedPanels.Wpf/) | A grid, stack panel, dock panel, uniform grid and wrap panel for WPF whose spacing properties, defaults and gaps match the native spacing of the Avalonia 12 panels, and the Avalonia string shorthand for the grid definitions. |
| **Numeric field** (WPF) | [`Nickelony.Toolkit.NumericUpDown.Wpf`](src/Toolkit/Nickelony.Toolkit.NumericUpDown.Wpf/) | A lookless numeric up-down for WPF with a minimum, a maximum, small and large steps, decimal places, wrap-around, culture-aware text, the mouse wheel, an automation peer with the range value pattern, and a drag to scrub that wraps the cursor at the edge of the field. |
| **Drag and drop** (UI-framework-neutral) | [`Nickelony.Toolkit.DragAndDrop`](src/Toolkit/DragAndDrop/Nickelony.Toolkit.DragAndDrop/), [`Nickelony.Toolkit.DragAndDrop.Wpf`](src/Toolkit/DragAndDrop/Nickelony.Toolkit.DragAndDrop.Wpf/), [`Nickelony.Toolkit.DragAndDrop.Avalonia`](src/Toolkit/DragAndDrop/Nickelony.Toolkit.DragAndDrop.Avalonia/) | The core of drag and drop for any control: the session and payload of a drag, a hub that connects sources and targets, the coordinators that decide an effect, an indicator and the work of a drop, and the policies of a source and a target, with the WPF and Avalonia calls of the drag of the system, the reading of a drop, the lookless drop line, drop highlight and drop hint, and the preview that follows the pointer. |
| **Tree list** (UI-framework-neutral) | [`Nickelony.Toolkit.TreeList`](src/Toolkit/TreeList/Nickelony.Toolkit.TreeList/), [`Nickelony.Toolkit.TreeList.Files`](src/Toolkit/TreeList/Nickelony.Toolkit.TreeList.Files/), [`Nickelony.Toolkit.TreeList.Wpf`](src/Toolkit/TreeList/Nickelony.Toolkit.TreeList.Wpf/), [`Nickelony.Toolkit.TreeList.Avalonia`](src/Toolkit/TreeList/Nickelony.Toolkit.TreeList.Avalonia/) | A tree or list model for items of any type: the flattened rows, expand state, selection, keyboard, inline rename and drag-and-drop decisions between trees, windows and the operating system, and a file explorer model over a folder with nested creation, compact folders, nesting and a watcher, and a virtualized WPF and Avalonia view with an inline rename box and drag and drop. |
| **Undo** (UI-framework-neutral) | [`Nickelony.Toolkit.Undo`](src/Toolkit/Undo/Nickelony.Toolkit.Undo/), [`Nickelony.Toolkit.Undo.Commands`](src/Toolkit/Undo/Nickelony.Toolkit.Undo.Commands/) | An undo and redo history for any application: one history per context, groups that one user action fills as one step, steps that span several histories, an undo for each of several authors, a saved point, and barriers for what cannot be reverted; and the undo and redo commands of a command runner over the active history. |
| **Localization** (UI-framework-neutral) | [`Nickelony.Toolkit.Localization`](src/Toolkit/Localization/Nickelony.Toolkit.Localization/), [`Nickelony.Toolkit.Localization.Wpf`](src/Toolkit/Localization/Nickelony.Toolkit.Localization.Wpf/), [`Nickelony.Toolkit.Localization.Avalonia`](src/Toolkit/Localization/Nickelony.Toolkit.Localization.Avalonia/) | Per-language JSON files with a fallback chain of language tags, CLDR plural forms, named placeholders that never throw, keys scoped by type, a report for every lookup that does not resolve and a key check for a test, with the `Localize` markup extension for WPF and Avalonia. |
| **Operation tracking** (UI-framework-neutral) | [`Nickelony.Toolkit.OperationTracking`](src/Toolkit/Nickelony.Toolkit.OperationTracking/) | A tracker for the long operations an application runs: a handle with a title, a progress value and a cancel request, a snapshot of the running operations, and a change event marshaled to the UI thread, which the command runner can feed. |
| **Single instance** (UI-framework-neutral) | [`Nickelony.Toolkit.SingleInstance`](src/Toolkit/Nickelony.Toolkit.SingleInstance/), [`Nickelony.Toolkit.UserPipes`](src/Toolkit/Nickelony.Toolkit.UserPipes/) | A gate that lets the first instance of a desktop application own its name, lets a later instance hand its command line to the owner on Windows, Linux and macOS, and lets an updater ask every running executable of an install to save and exit, and the per-user named pipes that it and the agent bridge are built on. |
| **Shell integration** (no editor) | [`Nickelony.Toolkit.FileAssociation`](src/Toolkit/Nickelony.Toolkit.FileAssociation/), [`Nickelony.Toolkit.NativeIcons`](src/Toolkit/Nickelony.Toolkit.NativeIcons/) | The association of a file extension with an application for the current user on Windows and Linux, with the `Info.plist` entries that macOS declares at build time instead, and the icons of an application on Windows, macOS and Linux, written from one image on any host, with the icon that the operating system shows for a file. |
| **Editor groups and docking** (UI-framework-neutral, WPF and Avalonia) | [`Nickelony.Toolkit.EditorGroups`](src/Toolkit/Nickelony.Toolkit.EditorGroups/), [`Nickelony.Toolkit.Docking`](src/Toolkit/Docking/Nickelony.Toolkit.Docking/), [`Nickelony.Toolkit.Docking.AvalonDock.Wpf`](src/Toolkit/Docking/Nickelony.Toolkit.Docking.AvalonDock.Wpf/), [`Nickelony.Toolkit.Docking.Dock.Avalonia`](src/Toolkit/Docking/Nickelony.Toolkit.Docking.Dock.Avalonia/) | The layout model of the editor area of an application: the groups of tabs, the splits, the floating areas, the close rules that ask before unsaved text goes, and a saved state; the library-neutral core that keeps that layout and a docking library in step; and the AvalonDock and Dock.Avalonia adapters that show it with floating windows and drop overlays and host the panels of the application. A host with no document store and no code editor takes them to dock its panes. |
| **Image files** (no editor) | [`Nickelony.Toolkit.Imaging`](src/Toolkit/Imaging/Nickelony.Toolkit.Imaging/), [`Nickelony.Toolkit.Imaging.Png`](src/Toolkit/Imaging/Nickelony.Toolkit.Imaging.Png/), [`Nickelony.Toolkit.Imaging.Bmp`](src/Toolkit/Imaging/Nickelony.Toolkit.Imaging.Bmp/), [`Nickelony.Toolkit.Imaging.Tga`](src/Toolkit/Imaging/Nickelony.Toolkit.Imaging.Tga/), [`Nickelony.Toolkit.Imaging.Pcx`](src/Toolkit/Imaging/Nickelony.Toolkit.Imaging.Pcx/), [`Nickelony.Toolkit.Imaging.Psd`](src/Toolkit/Imaging/Nickelony.Toolkit.Imaging.Psd/) | An image of 8-bit red, green, blue and alpha pixels with a resize, and a package for each image file format that decodes and encodes it, or for a layered document decodes its flattened image, in managed code on every platform, so a host takes the formats it reads and nothing else. |
| **Windowing** (UI-framework-neutral) | [`Nickelony.Toolkit.Windowing`](src/Toolkit/Windowing/Nickelony.Toolkit.Windowing/), [`Nickelony.Toolkit.Windowing.Wpf`](src/Toolkit/Windowing/Nickelony.Toolkit.Windowing.Wpf/), [`Nickelony.Toolkit.Windowing.Avalonia`](src/Toolkit/Windowing/Nickelony.Toolkit.Windowing.Avalonia/), [`Nickelony.Toolkit.Windowing.OperationTracking`](src/Toolkit/Windowing/Nickelony.Toolkit.Windowing.OperationTracking/) | Where a window opens, how it asks for attention and what its taskbar button shows: a plan that fits saved window bounds to the screens that exist now, a request that flashes the taskbar button, bounces the Dock icon or sets the urgency hint, and the progress of the taskbar button on Windows, with the adapters that apply them to a WPF or Avalonia window, and the package that mirrors an operation tracker onto the progress. |
| **Theming** (UI-framework-neutral, WPF and Avalonia) | [`Nickelony.Toolkit.Theming`](src/Toolkit/Theming/Nickelony.Toolkit.Theming/), [`Nickelony.Toolkit.Theming.Wpf`](src/Toolkit/Theming/Nickelony.Toolkit.Theming.Wpf/), [`Nickelony.Toolkit.Theming.Avalonia`](src/Toolkit/Theming/Nickelony.Toolkit.Theming.Avalonia/) | A catalog that resolves the named themes of a host by name or alias, and what the lookless controls and the drawn surfaces of the Toolkit share: a source that resolves a theme resource for an object that is no element and raises one event when it changes, in every engine, the warning that names a part that a template lacks, and in Avalonia the warning that names the theme to include when a control has no template and the HighContrast theme variant that follows the contrast preference of the platform. |
| **Settings** (UI-framework-neutral) | [`Nickelony.Toolkit.Settings`](src/Toolkit/Settings/Nickelony.Toolkit.Settings/), [`Nickelony.Toolkit.Settings.KeyBindings`](src/Toolkit/Settings/Nickelony.Toolkit.Settings.KeyBindings/), [`Nickelony.Toolkit.Settings.QuickPick`](src/Toolkit/Settings/Nickelony.Toolkit.Settings.QuickPick/) | A JSON settings file with defaults, a normalize step, upgrade steps per version, an atomic save that can merge with another process and a reload event, which never overwrites a file it cannot read, and the stores that keep the key-binding overrides and the quick-pick recent items in such a file. |
| **Tasks** (UI-framework-neutral) | [`Nickelony.Toolkit.Tasks`](src/Toolkit/Nickelony.Toolkit.Tasks/) | A task runs a tool with variables such as `${file}` and `${workspaceFolder}` through the process runner, and problem matchers turn the lines of its output into problems with a file, a place, a severity and a code: single-line and multi-line patterns, a file location rule and the cycles of a background task. |

### Package notes and non-goals

- **Packages without a `.Wpf` or `.Avalonia` suffix are UI-framework-neutral.** They target `net8.0` and
  reference no WPF or AvalonEdit types, and `Directory.Build.targets` fails the build of one that gains a
  UI-framework dependency.
- **The AvalonEdit and AvaloniaEdit bindings reuse the `Nickelony.CodeKit.Editor` and
  `Nickelony.CodeKit.LanguageFeatures` slices.**
  The [editor-binding guide](docs/EditorBindingGuide.md) names those slices and the pieces each binding writes.
- **The quick pick needs no editor.** `Nickelony.Toolkit.QuickPick*` and `Nickelony.Toolkit.FuzzyMatching` are
  `Toolkit` packages and reference no `CodeKit` package, so a host that wants a command palette in a view with no
  editor takes `Nickelony.Toolkit.Commands`, `Nickelony.Toolkit.QuickPick*` and, for the shortcuts,
  `Nickelony.Toolkit.KeyBindings*`, and nothing from `CodeKit`.
- **The modes of the quick pick live with what they list.** The files mode lives in
  `Nickelony.Toolkit.QuickPick.Files`, the command mode in `Nickelony.Toolkit.QuickPick.Commands`, and the
  open editors mode in `Nickelony.Toolkit.QuickPick`, because the host describes its tabs. The go to line and
  symbol modes live in the `CodeKit` packages that own them.
- **Document views are optional.** The document packages split the document store
  (`Nickelony.CodeKit.Documents`, usable headless) from view coordination
  (`Nickelony.CodeKit.Documents.Views`). A host that only needs the document store never takes
  the view contracts.
- **Base `Nickelony.CodeKit.Editor.Wpf` does not depend on the document packages** (see the diagram below).
- The document packages ship the document-view coordination and the engine-free editor view base
  `DocumentTextViewBase`, and the packages `Nickelony.CodeKit.Documents.Views.Wpf` and
  `Nickelony.CodeKit.Documents.Views.Avalonia` ship the `EditorDocumentView` over `TextEditor`, so an
  application takes the view of its engine or derives one from the base for another editor control.
- **`Nickelony.CodeKit.Editor.Avalonia` mirrors the AvalonEdit binding cross-platform.** Each binding ships the
  same feature slices over its own engine (AvalonEdit over WPF, `Avalonia.AvaloniaEdit` over Avalonia), and
  the [editor sharing guide](docs/EditorSharingGuide.md) records how the bindings share source and
  documentation.
- **The TextMate integrations share the neutral `Nickelony.CodeKit.TextMate` theme model and rule engine and
  the `shared/Editor.TextMate/` sources**, so they carry one ranking implementation (see the
  [optional-integration mirrors](docs/EditorSharingPerBindingGuide.md#6-the-optional-integration-mirrors)
  section of the guide).
- **The Markdown integrations share the neutral `Nickelony.CodeKit.Markdown` model, theme, and options and
  the `shared/Editor.Markdown/` sources**, so they carry one mapping and one shared test suite. The Markdown
  mirror builds a native Avalonia control tree because Avalonia has no `FlowDocument`.
- **The chat transcript is a package of its own.** `Nickelony.CodeKit.Chat` holds the engine-neutral model and
  references no package, and `Nickelony.CodeKit.Chat.Wpf` and `Nickelony.CodeKit.Chat.Avalonia` render each answer
  through the Markdown bindings and share the `shared/Editor.Chat/` sources. The Markdown packages reference none of
  them.
- **`Nickelony.Toolkit.Subprocess` is batch-scoped by design**: one request runs
  one process to completion, and its redirected output is captured while the process
  runs. The output-drain grace period bounds the wait for the pipes to close after the exit.
- **`Nickelony.Toolkit.Subprocess` has no interactive mode.** A run feeds its child a fixed text or closes its input
  and hands the output lines to the host while the run goes on, but it holds no conversation; hosts that need
  interactive processes drive `System.Diagnostics.Process` directly, and the LSP client lives in `Nickelony.Lsp.Client`.

### Dependency diagram

Each line lists the direct references in a package's project file, except the build-time
`Microsoft.CodeAnalysis.PublicApiAnalyzers` that every library references. In-repo packages drop the `Nickelony.`
prefix; any other name is a NuGet package, and `Logging` stands for
`Microsoft.Extensions.Logging.Abstractions`.

```
CodeKit packages:
  CodeKit.Text                          -> Toolkit.TextDiff, Toolkit.TextFiles
  CodeKit.Text.Roslyn                   -> CodeKit.Text, Microsoft.CodeAnalysis.Common
  CodeKit.Editor                        -> CodeKit.Text, Toolkit.AsyncCoordination, Toolkit.AtomicFiles, Toolkit.ColorSpaces, Toolkit.LocalPaths, Toolkit.Localization, Toolkit.TextDiff, Toolkit.TextFiles, Toolkit.FindPattern, Toolkit.WorkspaceState, Logging (UI-framework-neutral)
  CodeKit.Editor.Commands               -> CodeKit.Text, CodeKit.Editor, CodeKit.LanguageFeatures, Toolkit.Commands, Toolkit.LocalPaths, Toolkit.TextFiles (UI-framework-neutral)
  CodeKit.Editor.Tasks                  -> CodeKit.Text, CodeKit.Editor, Toolkit.LocalPaths, Toolkit.Tasks (UI-framework-neutral)
  CodeKit.LanguageFeatures              -> CodeKit.Text, Toolkit.ColorSpaces, Toolkit.LocalPaths
  CodeKit.LanguageFeatures.Controllers  -> CodeKit.Text, CodeKit.Editor, CodeKit.LanguageFeatures, Toolkit.FuzzyMatching, Toolkit.QuickPick, Toolkit.Localization, Toolkit.AsyncCoordination, Toolkit.ColorSpaces, Toolkit.LocalPaths, Toolkit.TextFiles, Logging
  CodeKit.Chat                          no references
  CodeKit.Markdown                      -> CodeKit.Text, Toolkit.ColorSpaces, Toolkit.TextFiles, Markdig, Logging
  CodeKit.TextMate                      -> Toolkit.ColorSpaces, Logging
  CodeKit.ColorThemes                   -> CodeKit.TextMate, Toolkit.ColorSpaces, Logging
  CodeKit.Documents                     -> CodeKit.Text, Toolkit.AsyncCoordination, Toolkit.AtomicFiles, Toolkit.FileWatching, Toolkit.LocalPaths, Toolkit.TextFiles
  CodeKit.Documents.Views               -> CodeKit.Text, CodeKit.LanguageFeatures, CodeKit.Documents, Toolkit.AsyncCoordination, Toolkit.LocalPaths, Toolkit.Localization, Toolkit.TextDiff, Toolkit.TextFiles, Toolkit.Undo
  CodeKit.Documents.Views.FileOperations  -> CodeKit.Documents.Views, Toolkit.FileEnumeration, Toolkit.FileOperations, Toolkit.LocalPaths, Toolkit.Localization

CodeKit editor packages, per engine (<Engine> is Wpf or Avalonia):
  CodeKit.Editor.<Engine>               -> CodeKit.Text, CodeKit.Editor, Toolkit.AsyncCoordination, Toolkit.AsyncCoordination.<Engine>, Toolkit.ColorSpaces, Toolkit.LocalPaths, Toolkit.TextDiff, Toolkit.TextFiles, Toolkit.Theming.<Engine>, engine (no Documents)
  CodeKit.LanguageFeatures.<Engine>     -> CodeKit.Editor.<Engine>, CodeKit.Text, CodeKit.Editor, CodeKit.LanguageFeatures, CodeKit.LanguageFeatures.Controllers, CodeKit.TextMate, CodeKit.ColorThemes, Toolkit.AsyncCoordination, Toolkit.AsyncCoordination.<Engine>, Toolkit.ColorSpaces, Toolkit.LocalPaths, Toolkit.Theming.<Engine>, engine, Logging
  CodeKit.Markdown.Wpf                  -> CodeKit.Editor.Wpf, CodeKit.Text, CodeKit.Markdown, Toolkit.ColorSpaces, engine, Logging
  CodeKit.Markdown.Avalonia             -> CodeKit.Editor.Avalonia, CodeKit.Text, CodeKit.Markdown, Toolkit.ColorSpaces, Toolkit.Theming.Avalonia, engine, Logging
  CodeKit.Chat.Wpf                      -> CodeKit.Chat, CodeKit.Markdown, CodeKit.Markdown.Wpf, engine
  CodeKit.Chat.Avalonia                 -> CodeKit.Chat, CodeKit.Markdown, CodeKit.Markdown.Avalonia, Toolkit.Theming.Avalonia, engine
  CodeKit.TextMate.<Engine>             -> CodeKit.Editor, CodeKit.Editor.<Engine>, CodeKit.Text, CodeKit.TextMate, Toolkit.AsyncCoordination.<Engine>, Toolkit.ColorSpaces, TextMateSharp, engine, Logging
  CodeKit.Documents.Views.<Engine>      -> CodeKit.Editor, CodeKit.Editor.<Engine>, CodeKit.Documents.Views, Toolkit.AsyncCoordination, Toolkit.AsyncCoordination.<Engine>, Toolkit.ColorSpaces, Toolkit.LocalPaths, Toolkit.TextDiff, Toolkit.Theming.<Engine>, Toolkit.Undo, engine
  engine: AvalonEdit for WPF, or Avalonia and Avalonia.AvaloniaEdit for Avalonia

Toolkit packages:
  Toolkit.LocalPaths                    no references
  Toolkit.AtomicFiles                   no references
  Toolkit.ColorSpaces                        no references
  Toolkit.TextFiles                     no references
  Toolkit.EditorConfig                  -> Toolkit.TextFiles
  Toolkit.TextDiff                      no references
  Toolkit.FindPattern                   no references
  Toolkit.WorkspaceState                -> Toolkit.AtomicFiles, Toolkit.LocalPaths
  Toolkit.AsyncCoordination             no references
  Toolkit.FuzzyMatching                 no references
  Toolkit.Subprocess                    -> Toolkit.Subprocess.Windows
  Toolkit.Subprocess.Windows            no references
  Toolkit.Commands                      -> Toolkit.AsyncCoordination, Toolkit.OperationTracking, System.Text.Json
  Toolkit.Commands.Mcp                  -> Toolkit.Commands, Toolkit.UserPipes, ModelContextProtocol.Core
  Toolkit.Commands.Mcp.Lua              -> Toolkit.Commands, Toolkit.Commands.Mcp, LuaCSharp
  Toolkit.FileEnumeration               -> Toolkit.LocalPaths
  Toolkit.FileOperations                -> Toolkit.AsyncCoordination, Toolkit.AtomicFiles, Toolkit.FileEnumeration, Toolkit.LocalPaths, Toolkit.Localization, Toolkit.Undo
  Toolkit.ArchiveExtraction             -> Toolkit.AtomicFiles, Toolkit.LocalPaths
  Toolkit.RecycleBin                    no references
  Toolkit.FileSearch                    -> Toolkit.FileEnumeration, Toolkit.LocalPaths, Toolkit.TextFiles, Toolkit.FindPattern
  Toolkit.FileWatching                  -> Toolkit.AsyncCoordination, Toolkit.AtomicFiles, Toolkit.LocalPaths, Logging
  Toolkit.OperationTracking             -> Toolkit.AsyncCoordination
  Toolkit.Tasks                         -> Toolkit.AsyncCoordination, Toolkit.LocalPaths, Toolkit.Subprocess
  Toolkit.UserPipes                     no references
  Toolkit.SingleInstance                -> Toolkit.AsyncCoordination, Toolkit.UserPipes
  Toolkit.FileAssociation               -> Toolkit.Subprocess
  Toolkit.NativeIcons                   -> Toolkit.AtomicFiles, Toolkit.Imaging, Toolkit.Imaging.Bmp, Toolkit.Imaging.Png, Toolkit.Subprocess

Toolkit command surface packages:
  Toolkit.Commands.Surface              -> Toolkit.AsyncCoordination, Toolkit.Commands (UI-framework-neutral)
  Toolkit.Commands.Surface.Wpf          -> Toolkit.Commands.Surface (WPF)
  Toolkit.Commands.Surface.Avalonia     -> Toolkit.Commands.Surface, Avalonia

Toolkit UI-dispatcher packages:
  Toolkit.AsyncCoordination.Wpf         -> Toolkit.AsyncCoordination (WPF)
  Toolkit.AsyncCoordination.Avalonia    -> Toolkit.AsyncCoordination, Avalonia

Toolkit key-binding packages:
  Toolkit.KeyBindings                   -> Toolkit.AsyncCoordination, Logging (UI-framework-neutral)
  Toolkit.KeyBindings.Wpf               -> Toolkit.KeyBindings (WPF)
  Toolkit.KeyBindings.Avalonia          -> Toolkit.KeyBindings, Avalonia

Toolkit color picker packages:
  Toolkit.ColorPicker                   -> Toolkit.ColorSpaces (UI-framework-neutral)
  Toolkit.ColorPicker.Wpf               -> Toolkit.ColorPicker, Toolkit.ColorSpaces, Toolkit.Theming.Wpf (WPF)
  Toolkit.ColorPicker.Avalonia          -> Toolkit.ColorPicker, Toolkit.ColorSpaces, Toolkit.Theming.Avalonia, Avalonia

Toolkit modal packages:
  Toolkit.Modal                         no references
  Toolkit.Modal.Wpf                     -> Toolkit.Modal, Toolkit.Windowing, Toolkit.Windowing.Wpf (WPF)
  Toolkit.Modal.Avalonia                -> Toolkit.Modal, Toolkit.Theming.Avalonia, Toolkit.Windowing, Toolkit.Windowing.Avalonia, Avalonia

Toolkit dialogs packages:
  Toolkit.Dialogs                      -> Toolkit.Modal, Toolkit.Windowing
  Toolkit.Dialogs.Wpf                  -> Toolkit.Dialogs, Toolkit.Modal, Toolkit.Modal.Wpf, Toolkit.Theming.Wpf (WPF)
  Toolkit.Dialogs.Avalonia             -> Toolkit.Dialogs, Toolkit.Modal, Toolkit.Modal.Avalonia, Toolkit.Theming.Avalonia, Avalonia

Toolkit message box packages:
  Toolkit.MessageBox                    -> Toolkit.Modal
  Toolkit.MessageBox.Wpf                -> Toolkit.MessageBox, Toolkit.Modal, Toolkit.Modal.Wpf, Toolkit.SpacedPanels.Wpf, Toolkit.Theming.Wpf (WPF)
  Toolkit.MessageBox.Avalonia           -> Toolkit.MessageBox, Toolkit.Modal, Toolkit.Modal.Avalonia, Toolkit.Theming.Avalonia, Avalonia

Toolkit theming packages:
  Toolkit.Theming                       no references
  Toolkit.Theming.Wpf                   no references (WPF)
  Toolkit.Theming.Avalonia              -> Avalonia

Toolkit spaced panel package:
  Toolkit.SpacedPanels.Wpf              no references (WPF)

Toolkit numeric field package:
  Toolkit.NumericUpDown.Wpf            -> Toolkit.Theming.Wpf (WPF)

Toolkit drag and drop packages:
  Toolkit.DragAndDrop                      -> Toolkit.Localization
  Toolkit.DragAndDrop.Wpf                  -> Toolkit.DragAndDrop (WPF)
  Toolkit.DragAndDrop.Avalonia             -> Toolkit.DragAndDrop, Toolkit.Theming.Avalonia, Avalonia

Toolkit tree list packages:
  Toolkit.TreeList                      -> Toolkit.AsyncCoordination, Toolkit.DragAndDrop, Toolkit.FuzzyMatching
  Toolkit.TreeList.Files                -> Toolkit.TreeList, Toolkit.DragAndDrop, Toolkit.FileEnumeration, Toolkit.FileOperations, Toolkit.FileWatching, Toolkit.LocalPaths
  Toolkit.TreeList.Wpf                  -> Toolkit.TreeList, Toolkit.FuzzyMatching, Toolkit.DragAndDrop, Toolkit.DragAndDrop.Wpf, Toolkit.Theming.Wpf (WPF)
  Toolkit.TreeList.Avalonia             -> Toolkit.TreeList, Toolkit.FuzzyMatching, Toolkit.DragAndDrop, Toolkit.DragAndDrop.Avalonia, Toolkit.Theming.Avalonia, Avalonia

Toolkit undo package:
  Toolkit.Undo                          -> Toolkit.AsyncCoordination (UI-framework-neutral)
  Toolkit.Undo.Commands                 -> Toolkit.AsyncCoordination, Toolkit.Commands, Toolkit.Undo (UI-framework-neutral)

Toolkit windowing packages:
  Toolkit.Windowing                     no references
  Toolkit.Windowing.Wpf                 -> Toolkit.Windowing (WPF)
  Toolkit.Windowing.Avalonia            -> Toolkit.Windowing, Avalonia
  Toolkit.Windowing.OperationTracking   -> Toolkit.Windowing, Toolkit.OperationTracking, Toolkit.AsyncCoordination

Toolkit editor groups and docking packages:
  Toolkit.EditorGroups                  -> Toolkit.AsyncCoordination, Toolkit.LocalPaths, Toolkit.Windowing (UI-framework-neutral)
  Toolkit.Docking                       -> Toolkit.EditorGroups, Toolkit.AsyncCoordination, Toolkit.Windowing (UI-framework-neutral)
  Toolkit.Docking.AvalonDock.Wpf        -> Toolkit.EditorGroups, Toolkit.Docking, Toolkit.AsyncCoordination, Toolkit.Windowing, Toolkit.Windowing.Wpf, Dirkster.AvalonDock, Dirkster.AvalonDock.Serializer.Xml (WPF)
  Toolkit.Docking.Dock.Avalonia         -> Toolkit.EditorGroups, Toolkit.Docking, Toolkit.AsyncCoordination, Toolkit.Windowing, Toolkit.Windowing.Avalonia, Dock.Avalonia, Dock.Model.Avalonia

Toolkit localization packages:
  Toolkit.Localization                  no references
  Toolkit.Localization.Wpf              -> Toolkit.Localization (WPF)
  Toolkit.Localization.Avalonia         -> Toolkit.Localization, Avalonia

Toolkit settings packages:
  Toolkit.Settings                      -> Toolkit.AsyncCoordination, Toolkit.AtomicFiles, Toolkit.LocalPaths
  Toolkit.Settings.KeyBindings          -> Toolkit.KeyBindings, Toolkit.Settings
  Toolkit.Settings.QuickPick            -> Toolkit.QuickPick, Toolkit.Settings

Toolkit image packages:
  Toolkit.Imaging                       no references (UI-framework-neutral)
  Toolkit.Imaging.Png                   -> Toolkit.Imaging (UI-framework-neutral)
  Toolkit.Imaging.Bmp                   -> Toolkit.Imaging (UI-framework-neutral)
  Toolkit.Imaging.Tga                   -> Toolkit.Imaging (UI-framework-neutral)
  Toolkit.Imaging.Pcx                   -> Toolkit.Imaging (UI-framework-neutral)
  Toolkit.Imaging.Psd                   -> Toolkit.Imaging (UI-framework-neutral)

Toolkit quick-pick packages:
  Toolkit.QuickPick                     -> Toolkit.FuzzyMatching, Toolkit.AsyncCoordination, Toolkit.LocalPaths (UI-framework-neutral)
  Toolkit.QuickPick.Wpf                 -> Toolkit.QuickPick, Toolkit.FuzzyMatching, Toolkit.AsyncCoordination, Toolkit.Theming.Wpf (WPF)
  Toolkit.QuickPick.Avalonia            -> Toolkit.QuickPick, Toolkit.FuzzyMatching, Toolkit.AsyncCoordination, Toolkit.Theming.Avalonia, Avalonia
  Toolkit.QuickPick.Files               -> Toolkit.FileEnumeration, Toolkit.FileWatching, Toolkit.QuickPick, Toolkit.AsyncCoordination, Toolkit.LocalPaths
  Toolkit.QuickPick.Commands            -> Toolkit.Commands, Toolkit.QuickPick, Toolkit.AsyncCoordination

Lsp packages:
  Lsp.Protocol                          -> Logging (no editor dependency)
  Lsp.Provider.Abstractions             -> CodeKit.LanguageFeatures, CodeKit.Text, Toolkit.LocalPaths
  Lsp.Client                            -> Lsp.Protocol, Toolkit.AsyncCoordination, Toolkit.LocalPaths, Toolkit.Subprocess, StreamJsonRpc, Logging (no editor dependency)
  Lsp.Provider                          -> Lsp.Provider.Abstractions, Lsp.Client, Lsp.Protocol, CodeKit.Text, Toolkit.FileWatching, Toolkit.FileEnumeration, CodeKit.LanguageFeatures, Toolkit.AsyncCoordination, Toolkit.ColorSpaces, Toolkit.LocalPaths, Toolkit.TextFiles, Logging
  Lsp.Lua                               -> Lsp.Provider, CodeKit.Text, Toolkit.FileWatching
  Lsp.Roslyn                            -> Lsp.Provider, Lsp.Client, CodeKit.Text, CodeKit.LanguageFeatures, Toolkit.FileWatching, Toolkit.LocalPaths, Toolkit.TextFiles
```

## Building and testing

```sh
dotnet build Nickelony.slnx
dotnet test  Nickelony.slnx
```

The solution needs the .NET 10 SDK, because the WPF sample targets `net10.0-windows` and the `.slnx` format
needs SDK 9.0.200 or later. The test projects of the `net8.0` packages also need the .NET 8 runtime.
`global.json` names the SDK and rolls forward within the feature bands of its major and minor version, so a
newer installed band needs no change to it.

The test suite covers all packages, plus opt-in integration tests that drive a real LuaLS or Roslyn language server
process. Neither server is bundled, so those tests report inconclusive until `NICKELONY_LUA_LANGUAGE_SERVER_ARCHIVE`
names a LuaLS archive and `NICKELONY_ROSLYN_LANGUAGE_SERVER` names `Microsoft.CodeAnalysis.LanguageServer.exe`; the
[LuaLS fixture README](tests/Lsp/Nickelony.Lsp.Lua.Tests/Integration/README.md) states
what the archive must contain. Run `dotnet test` for the current counts.

Tests in the `InteractiveWindow` category show real WPF content in a window, so they need an interactive window
station (a desktop session). The [test-support README](tests/TestSupport/README.md) documents each category and
what a headless run reports.

## Samples

Two runnable editors, a WPF host and an Avalonia host, wire the editor, language-feature, key-binding, quick-pick,
document and subprocess packages together. Start one with `dotnet run --project samples/Nickelony.Samples.Wpf` or the
Avalonia head, and read the [sample README](samples/README.md) for what each file shows and how to point the editor at
a language server.

## Repository layout

```
src/        the packages, one folder per family (CodeKit/, Lsp/ and Toolkit/), and in it one folder per feature or group
samples/    the runnable sample hosts, WPF and Avalonia
benchmarks/ the BenchmarkDotNet project for the Text, Editor and KeyBindings hot paths
shared/     product source compiled into more than one project; shared/Samples/ holds the sample source
tests/      the test projects, mirroring src/, and their TestSupport/ helpers; tests/TestSupport/ states the environment-category policy
docs/       the guides, published as a DocFX site
icons/      the package and site icons
```

## License

[MIT](LICENSE) © 2018-2026 Kewin Kupilas.
