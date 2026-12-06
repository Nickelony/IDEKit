# Nickelony.CodeKit.Editor.Commands

**The commands of a code editor for a command runner and its agent bridge**: read what the user sees, open a
document, go to a position, select a range, reveal a line, read diagnostics and symbols, and propose a change
for the user to review.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.Editor.Commands.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.Editor.Commands)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package references `Nickelony.CodeKit.Editor`, `Nickelony.CodeKit.LanguageFeatures` and
`Nickelony.Toolkit.Commands`, and no UI-framework, document-store or language-server package. The commands
read the context of `EditorContextService`, move editors through the `CodeEditor` that the host gives for each
document, and reach the rest through hooks.

## Getting started

```sh
dotnet add package Nickelony.CodeKit.Editor.Commands --prerelease
```

```csharp
using Nickelony.CodeKit.Editor.Commands;
using Nickelony.CodeKit.Editor.Context;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.LocalPaths;

var context = new EditorContextService(dispatcher);

var hooks = new EditorCommandHooks
{
    OpenDocumentAsync = async (uri, cancellationToken) => await tabs.ShowAsync(uri),
    ReadTextAsync = async (uri, cancellationToken) => await tabs.ReadTextAsync(uri),
    GetDiagnosticsAsync = async (uri, cancellationToken) => await problems.ReadAsync(uri),
    ReviewChangeAsync = async (request, cancellationToken) => await reviews.ShowAsync(request, cancellationToken),
};

var identityPolicy = new DocumentIdentityPolicy();
var options = new EditorCommandOptions { WorkspaceRootFolderPaths = [projectFolder] };

var catalog = new CommandCatalog(EditorCommandFactory.CreateCommands(context, hooks, identityPolicy, options));
var runner = new CommandRunner(catalog, new CommandRunnerOptions { Dispatcher = dispatcher });

// An agent bridge serves the runner: CommandMcpServer.Start("my-app", runner, command => true, options), where the options set
// ApproveAsync to ask the user or ApproveEveryRun to run every exposed command unasked.
```

## Remarks

- **Positions are zero-based.** A line and a character count from 0 in UTF-16 code units, and the end of a
  range is exclusive. A position outside the document is an `InvalidArguments` error that names the bounds.
- **A path outside the workspace folders is refused** before the host sees it, and `WorkspaceRootFolderPaths` is
  empty by default, so no file is served until the host lists its folders (`null` accepts any path the process can
  read). A relative path starts at the first folder, and a URI of a scheme other than `file` and the ones `AdditionalDocumentSchemes` lists (`untitled` by
  default) is refused.
- **A drive-relative path is checked like any other.** `C:..` is one, and `editor.getContext` leaves out a
  document outside the folders. The check follows links: a path counts by the place it finally leads to.
- **A hook adds a command.** Only `OpenDocumentAsync` is required; the factory omits each command whose
  hook is unset. `editor.runCommand` needs `TryRunCommandAsync`, which decides an id's meaning. The
  bridge's approval covers `editor.runCommand`, not the id it names, so the callback answers `false` for an id
  that closes, reverts or deletes.
- **A diagnostics answer names the document version** it was computed for, so an agent
  compares it with its edit's version before it trusts an empty list. With `GetDocumentVersionAsync`,
  `editor.getContext` and `editor.proposeChange` use the same numbering.
- **An edit of a proposed change names its text, not an offset.** The old text must occur once, or the call
  ends as `Unavailable` before any review opens.
- **The call waits for the review.** It returns when the user decides, and it reports that it waits while the
  review is open. It holds the turn of the bridge's actions, so every other action waits for it.
- **The handlers touch the editors**, so the runner needs a dispatcher of the thread that owns them.

The [agent tools](https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsAgentToolsGuide.md#the-editor-commands) page owns the commands, and the [editor guide](https://github.com/Nickelony/Toolkit/blob/main/docs/EditorGuide.md#editor-context) owns the editor context they read.

## License

MIT © 2018-2026 Kewin Kupilas.
