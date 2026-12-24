# Nickelony Toolkit

Nickelony Toolkit is a set of .NET libraries in three families, and each family answers one question:

- `Nickelony.CodeKit.*` only means something next to a code editor. Its packages hold the editor-neutral engines,
  the language-feature contracts and controllers, Markdown and TextMate support, the import of Visual Studio Code
  color themes, the document store, and the WPF and Avalonia editor bindings.
  - `Nickelony.CodeKit.Text` holds the text model that the other packages build on: snapshots, ranges, positions,
    and the edit kernel.
- `Nickelony.Lsp.*` speaks the Language Server Protocol. `Nickelony.Lsp.Protocol` holds the message types and the
  serializer options that read and write them, for a client or a server. The client, the provider framework and the
  ready language packages implement the language-feature contracts over a real language server.
- `Nickelony.Toolkit.*` is useful to an application with no code editor, such as a 3D map editor. It holds
  typed commands, key bindings and a quick pick for a command palette or a quick open, plus leaf libraries for
  files, paths, state, watching, matching, async work and processes.

The [import map](ConsumerIntegrationImportMap.md#packages-and-imports-by-feature) names the package to reference for each
common host, and the [architecture guide](ArchitectureGuide.md#families) states which family may reference which.

The guides cover the model, the lifecycles, and the deliberate trade-offs, and the sidebar lists every one of them.
The API reference is generated from the XML documentation in the source, so a member's parameters, returns,
exceptions, and remarks appear on its page. The README of a package that a host uses directly gives its install
command and a runnable example.

## Start here

- To show language features from a ready language package, read the
  [consumer integration guide](ConsumerIntegration.md) and the
  [Lua package README](https://github.com/Nickelony/Toolkit/blob/main/src/Lsp/Nickelony.Lsp.Lua/README.md).
- To install the LuaLS executable that the Lua package launches, read the
  [Lua guide](LuaGuide.md).
- To install the Roslyn language server that the Roslyn package launches for C# and Visual Basic, read the
  [Roslyn guide](RoslynGuide.md).
- To host an editor control, read the [editor usage guide](EditorUsageGuide.md) and the
  [WPF](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/Editor/Nickelony.CodeKit.Editor.Wpf/README.md)
  or
  [Avalonia](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/Editor/Nickelony.CodeKit.Editor.Avalonia/README.md)
  package README.
- To implement a provider for a new language, read the [provider authoring guide](ProviderAuthoring.md) and
  the [Provider package README](https://github.com/Nickelony/Toolkit/blob/main/src/Lsp/Nickelony.Lsp.Provider/README.md).
- To name the operations of an application once and run them from a key, a menu, a script or an agent, read the
  [commands guide](CommandsGuide.md) and the
  [Commands package README](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Commands/Nickelony.Toolkit.Commands/README.md).
- To let a local AI agent list and run the commands of a running application, read the
  [agent bridge guide](CommandsAgentBridgeGuide.md) and the
  [Commands.Mcp package README](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Commands/Nickelony.Toolkit.Commands.Mcp/README.md).
- To add commands and keyboard shortcuts, read the [key bindings guide](KeyBindingsGuide.md) and the
  [KeyBindings package README](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/KeyBindings/Nickelony.Toolkit.KeyBindings/README.md).
- To add a command palette, quick open or another quick pick, read the [quick pick guide](QuickPickGuide.md).
- To rank a list of names by a typed query, read the [fuzzy matching guide](FuzzyMatchingGuide.md).
- To compare two texts line by line and word by word, stage or revert one change, or merge two edits of one base text,
  read the [text diff guide](TextDiffGuide.md).
- To show any content in a window or as a layer inside the window of its owner, with the same keys and the same
  answer in WPF and Avalonia, read the [modal guide](ModalGuide.md).
- To ask one question with a message box in WPF or Avalonia, with the same answers in both, read the
  [message box guide](MessageBoxGuide.md).
- To open the dialog of a view model from another view model, with a typed result, validation and the pickers of the system,
  in WPF or Avalonia, read the [dialogs guide](DialogsGuide.md).
- To let the user choose a color from a square, sliders, fields and swatches, in a popup or inline, with a live change and a
  committed one, read the [color picker guide](ColorPickerGuide.md).
- To include the theme of a lookless control, select Light, Dark or high contrast, and override a few keys, read the
  [theming guide](ThemingGuide.md).
- To open a window on a screen that exists, whatever monitors the user had last time, and to flash its taskbar button or
  bounce its Dock icon, read the [windowing guide](WindowingGuide.md).
- To space the rows, columns and children of a WPF layout the way Avalonia 12 does, read the
  [spaced panels guide](SpacedPanelsGuide.md).
- To edit one number in WPF with a range, steps, rounding, culture-aware text, the wheel and a drag to scrub, read the
  [numeric up-down guide](NumericUpDownGuide.md).
- To hold the tabs of an editor area in groups and splits, with pinned and preview tabs, floating areas, close rules that ask
  before unsaved text goes and a saved state, with no document store, read the [editor groups guide](EditorGroupsGuide.md).
- To keep the editor layout, with its pinned tabs and its preview tab, in step with a docking library that floats windows and
  shows drop overlays, read the [docking guide](DockingGuide.md).
- To show a tree or a list of any items with selection, inline rename and drag and drop between trees, read the
  [tree list guide](TreeListGuide.md). Drag and drop for any other control, a list box that reorders its items by drag included, is in the
  [drag and drop guide](DragAndDropGuide.md).
- To localize the strings of an application, with fallback languages, plural forms and a check that every key resolves,
  read the [localization guide](LocalizationGuide.md).
- To undo and redo the actions of an application in the order they were made, with one history per document,
  tree or level and one step for an action that changes several of them, read the [undo guide](UndoGuide.md),
  and for several people or agents who undo their own steps the [guide for several
  authors](UndoAuthorsGuide.md).
- To show the progress and the cancel request of the long operations an application runs, read the
  [operation tracking guide](OperationTrackingGuide.md).
- To run a tool as a task and turn the lines of its output into problems with a file, a place and a severity, read the
  [tasks guide](TasksGuide.md).
- To let the first instance of a desktop application own its name and receive the command line of a later one, or to
  ask the running executables of an install to save and exit before an update, read the
  [single-instance guide](SingleInstanceGuide.md). The [application updates guide](ApplicationUpdatesGuide.md) walks
  through such an update.
- To associate a file extension with an application, to write the icon of an application for Windows, macOS and Linux, or to
  look up the icon of a file, read the [shell integration guide](ShellIntegrationGuide.md).
- To read and write PNG, BMP, TGA and PCX files and to read the flattened image of a PSD file, as 8-bit RGBA pixels in
  managed code, and to pick the format of a file among the ones a host supports, read the [imaging guide](ImagingGuide.md).
- To keep the settings of an application in a JSON file that is never overwritten when it cannot be read, read the
  [settings guide](SettingsGuide.md).
- To track documents and their files without an editor, read the [document store guide](DocumentStoreGuide.md) and the
  [Documents package README](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/Documents/Nickelony.CodeKit.Documents/README.md).
- To keep the open tabs, the layout or the bookmarks of a project folder in one state folder and not in a file beside
  each document, read the [workspace state guide](WorkspaceStateGuide.md).
- To give a file path one spelling and one identity, compare paths by a case rule and convert them to `file:` URIs,
  read the [local paths guide](LocalPathsGuide.md).
- To write a file so that a crash leaves the old file or the complete new one, read the
  [atomic files guide](AtomicFilesGuide.md).
- To watch the files of a folder and receive them as coalesced batches of changes, read the
  [file watching guide](FileWatchingGuide.md).
- To create, rename, move, copy and delete files with a plan first, a conflict question, a trash and undo, read the
  [file operations guide](FileOperationsGuide.md).
- To read zip archives and write their entries into a folder without letting an entry land outside it, read the
  [archive extraction guide](ArchiveExtractionGuide.md).
- To send a file or a folder to the recycle bin of Windows and never delete it permanently, read the
  [recycle bin guide](RecycleBinGuide.md).
- To run an external process to completion and capture its output, read the [subprocess guide](SubprocessGuide.md).
- To read and write a text file in the encoding it had, and to tell its line terminators, read the
  [text files guide](TextFilesGuide.md).
- To read the `.editorconfig` settings of a file as typed values, and to see how the reader follows the specification, read
  the [editorconfig guide](EditorConfigGuide.md).
- To keep asynchronous work consistent with latest-request gates, a debouncer and a UI-dispatcher contract, read the
  [async coordination guide](AsyncCoordinationGuide.md).
- To speak LSP to a server directly, read the [client guide](ClientGuide.md) and the
  [Client package README](https://github.com/Nickelony/Toolkit/blob/main/src/Lsp/Nickelony.Lsp.Client/README.md).
- To read or write the LSP messages in a client or a server, read the
  [Protocol package README](https://github.com/Nickelony/Toolkit/blob/main/src/Lsp/Nickelony.Lsp.Protocol/README.md).
- To read and write text files in the encoding they had, with or without a byte-order mark, read the
  [TextFiles package README](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Nickelony.Toolkit.TextFiles/README.md).
- To see how the packages relate before you add a project, a reference or a namespace, read the
  [architecture guide](ArchitectureGuide.md).
