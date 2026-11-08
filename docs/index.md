# Nickelony Toolkit

Nickelony Toolkit is a set of .NET libraries in three families, and each family answers one question:

- `Nickelony.CodeKit.*` only means something next to a code editor. Its packages hold the editor-neutral engines,
  the language-feature contracts and controllers, Markdown and TextMate support, the document store, and the WPF and
  Avalonia editor bindings.
  - `Nickelony.CodeKit.Text` holds the text model that the other packages build on: snapshots, ranges, positions,
    the edit kernel and line diffing.
- `Nickelony.Lsp.*` speaks the Language Server Protocol. `Nickelony.Lsp.Protocol` holds the message types and the
  serializer options that read and write them, for a client or a server. The client, the provider framework and the
  ready language packages implement the language-feature contracts over a real language server.
- `Nickelony.Toolkit.*` is useful to an application with no code editor, such as a 3D map editor. It holds
  typed commands, key bindings and a quick pick for a command palette or a quick open, plus leaf libraries for
  files, paths, state, watching, matching, async work and processes.

No family has a meta-package: a host references the top package of a feature and NuGet brings the rest. The
[import map](ConsumerIntegration.md#packages-and-imports-by-feature) names that package for each common host, and
the [architecture guide](ArchitectureGuide.md#families) states which family may reference which.

The guides cover the model, the lifecycles, and the deliberate trade-offs. The API reference is generated from
the XML documentation in the source, so a member's parameters, returns, exceptions, and remarks appear on its
page. The README of a package that a host uses directly gives its install command and a runnable example.

## Start here

- To show language features from a ready language package, read the
  [consumer integration guide](ConsumerIntegration.md) and the
  [Lua package README](https://github.com/Nickelony/Toolkit/blob/main/src/Lsp/Nickelony.Lsp.Lua/README.md).
- To install the LuaLS executable that the Lua package launches, read the
  [Lua guide](LuaGuide.md).
- To install the Roslyn language server that the Roslyn package launches for C# and Visual Basic, read the
  [Roslyn guide](RoslynGuide.md).
- To host an editor control, read the [editor usage guide](EditorUsageGuide.md) and the
  [WPF](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/Wpf/Nickelony.CodeKit.Editor.Wpf/README.md)
  or
  [Avalonia](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/Avalonia/Nickelony.CodeKit.Editor.Avalonia/README.md)
  package README.
- To implement a provider for a new language, read the [provider authoring guide](ProviderAuthoring.md) and
  the [Provider package README](https://github.com/Nickelony/Toolkit/blob/main/src/Lsp/Nickelony.Lsp.Provider/README.md).
- To name the operations of an application once and run them from a key, a menu, a script or an agent, read the
  [commands guide](CommandsGuide.md) and the
  [Commands package README](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Commands/Nickelony.Toolkit.Commands/README.md).
- To let a local AI agent list and run the commands of a running application, read the
  [agent bridge](CommandsGuide.md#the-agent-bridge) section of the commands guide and the
  [Commands.Mcp package README](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Commands/Nickelony.Toolkit.Commands.Mcp/README.md).
- To add commands and keyboard shortcuts, read the [key bindings guide](KeyBindingsGuide.md) and the
  [KeyBindings package README](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/KeyBindings/Nickelony.Toolkit.KeyBindings/README.md).
- To add a command palette, quick open or another quick pick, read the [quick pick guide](QuickPickGuide.md).
- To rank a list of names by a typed query, read the [fuzzy matching guide](FuzzyMatchingGuide.md).
- To track documents and their files without an editor, read the [document store guide](DocumentStoreGuide.md) and the
  [Documents package README](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/Nickelony.CodeKit.Documents/README.md).
- To keep the open tabs, the layout or the bookmarks of a project folder in one state folder and not in a file beside
  each document, read the [workspace state guide](WorkspaceStateGuide.md).
- To speak LSP to a server directly, read the [client guide](ClientGuide.md) and the
  [Client package README](https://github.com/Nickelony/Toolkit/blob/main/src/Lsp/Nickelony.Lsp.Client/README.md).
- To read or write the LSP messages in a client or a server, read the
  [Protocol package README](https://github.com/Nickelony/Toolkit/blob/main/src/Lsp/Nickelony.Lsp.Protocol/README.md).
- To see how the packages relate before you add a project, a reference or a namespace, read the
  [architecture guide](ArchitectureGuide.md).

## Reference

- The [text guide](TextGuide.md) covers the editor-neutral text model and the text-edit kernel, with diagnostic
  anchoring and line diffing.
- The [editor guide](EditorGuide.md) covers comment and string scanning, and the behavior rules of auto-closing, find
  and replace, indentation, and bookmarks.
- The [async coordination guide](AsyncCoordinationGuide.md) covers the latest-request gates that keep an older answer
  from replacing a newer one, and the stop gate, callback containment and task observation.
- The [language features guide](LanguageFeaturesGuide.md) covers the editor-agnostic language-feature
  contracts and payloads.
- The [editor language-features guide](EditorLanguageFeaturesGuide.md) covers completion, hover, signature help, code
  actions, folding, and navigation in a binding.
- The [editor binding guide](EditorBindingGuide.md) covers the structure of an editor binding and how to add one.
- The [editor sharing guide](EditorSharingGuide.md) covers how the two bindings share one copy of each file, test, and
  documentation block.
- The [Markdown guide](MarkdownGuide.md) covers Markdown rendering in the editor bindings.
- The [TextMate guide](TextMateGuide.md) covers TextMate grammar highlighting in the editor bindings.
- The [file watching guide](FileWatchingGuide.md) covers debounced file watching with snapshot-based recovery.
- The [subprocess guide](SubprocessGuide.md) covers running an external process to completion.
- The [atomic files guide](AtomicFilesGuide.md) covers writing a file so that a crash or a failed write leaves the old
  file or the complete new one.
- The [document views guide](DocumentViewsGuide.md) covers the document-view contract and the view-aware document
  coordinator.
- The [provider guide](ProviderGuide.md) covers the public surface and conventions of the Provider package.
- The [language server internals](LanguageServerInternals.md) covers the connection and provider machinery behind the Client
  and Provider packages.
- The [Roslyn design note](RoslynProviderDesign.md) explains why C# and Visual Basic share one package.
- The [key binding context design](KeyBindingContextDesign.md) explains the design of context-scoped key bindings.
- The [documentation style guide](DocStyleGuide.md) shows the documentation rules as before-and-after pairs.
- The [LocalPaths package README](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Nickelony.Toolkit.LocalPaths/README.md)
  covers normalizing, comparing and testing local paths, their casing on disk, and file-URI conversion.
- The [TextFiles package README](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Nickelony.Toolkit.TextFiles/README.md)
  covers strict text-file encoding with a byte-order mark and an ordered list of candidate encodings.
