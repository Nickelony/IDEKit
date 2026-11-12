# Nickelony.CodeKit.Editor.Commands

**The commands of a code editor for a command runner and its agent bridge**: read what the person sees, open a document, go to a position, select a range, reveal a line, read the diagnostics and the symbols of the workspace, and propose a change for the person to review.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.Editor.Commands.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.Editor.Commands)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package references `Nickelony.CodeKit.Editor`, `Nickelony.CodeKit.LanguageFeatures` and `Nickelony.Toolkit.Commands`, and no UI-framework, document-store or language-server package. The commands read the editor context of `EditorContextService`, move the editors through the `IEditorNavigationTarget` that the host gives for a document, and reach everything else through hooks of the host.

## Getting started

```sh
dotnet add package Nickelony.CodeKit.Editor.Commands --prerelease
```

```csharp
using Nickelony.CodeKit.Editor.Commands;
using Nickelony.CodeKit.Editor.Context;
using Nickelony.Toolkit.Commands;

var context = new EditorContextService(dispatcher);

var hooks = new EditorCommandHooks
{
    OpenDocumentAsync = async (uri, cancellationToken) => await tabs.ShowAsync(uri),
    ReadTextAsync = async (uri, cancellationToken) => await tabs.ReadTextAsync(uri),
    ReadDiagnosticsAsync = async (uri, cancellationToken) => await problems.ReadAsync(uri),
    ReviewChangeAsync = async (request, cancellationToken) => await reviews.ShowAsync(request, cancellationToken),
};

var options = new EditorCommandOptions { WorkspaceRoots = [projectFolder] };

var catalog = new CommandCatalog(EditorCommandFactory.CreateCommands(context, hooks, options));
var runner = new CommandRunner(catalog, new CommandRunnerOptions { Dispatcher = dispatcher });

// An agent bridge serves the runner: CommandMcpServer.Start("my-app", runner, command => true).
```

## Remarks

- **Positions are zero-based.** A line and a character count from 0, a character counts UTF-16 code units, and the end of a range is exclusive. A position outside the document is an `InvalidArguments` error that names the bounds.
- **A path outside the workspace folders is refused** before the host sees it. A relative path starts at the first folder, and a URI of a scheme other than `file` and the ones `DocumentSchemes` lists (`untitled` by default) is refused. A text such as `C:..` is a drive-relative path, checked like any other. `editor.getContext` leaves out a document outside the folders, and the check follows no symbolic link.
- **A hook adds a command.** Only `OpenDocumentAsync` is required, and the factory leaves out each command whose hook the host does not give. `editor.runCommand` needs `RunEditorCommandAsync`, which decides what an id means. The bridge's approval covers `editor.runCommand` and not the id it names, so the callback answers `false` for an id that closes, reverts or deletes.
- **A diagnostics answer names the document version** it was computed for, so an agent that edited a document compares it with the version of its edit before it trusts an empty list. With `GetDocumentVersionAsync`, `editor.getContext` and `editor.proposeChange` name the version of a document in the same numbering.
- **An edit of a proposed change names its text, not an offset.** The old text must occur once, or the call ends as `Unavailable` before any review opens, and the call returns when the person has decided. It reports that it waits while the review is open, and it holds the turn of the actions of the agent bridge, so every other action waits for it.
- **The handlers touch the editors**, so the runner needs a dispatcher of the thread that owns them.

The [commands guide](https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsGuide.md#the-editor-commands) owns the commands, and the [editor guide](https://github.com/Nickelony/Toolkit/blob/main/docs/EditorGuide.md#editor-context) owns the editor context they read.

## License

MIT © 2026 Kewin Kupilas.
