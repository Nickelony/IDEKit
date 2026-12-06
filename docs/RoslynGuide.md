# Roslyn guide

`Nickelony.Lsp.Roslyn` drives Microsoft's **Roslyn language server** (`roslyn-language-server`), the
LSP server that powers the C# and Visual Basic experience in editors. One profile factory,
`RoslynLanguageServerProfileFactory`, configures `LanguageServerFeatureProvider` for either language.

This guide owns the server acquisition, the session options, the launch arguments, the project loading, the
settings document, the pull-diagnostics model, the watch sets, the auto-insert edits, the extension recipe, and the
limitations.

The rationale for one package that serves both languages is in the [Roslyn design note](RoslynProviderDesign.md); the host-facing
lifecycle, threading, and disposal contract is in the [consumer integration guide](ConsumerIntegration.md). A running host is
[`SampleLanguageServers`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/LanguageServers/SampleLanguageServers.cs).

## Position

There is no standalone C# or Visual Basic language server: the Roslyn language server serves both languages
from one process. The handshake, the launch arguments, and the settings document are therefore shared, and a
[language](#languages) contributes only its identity and watch patterns:

```csharp
LanguageServerProfile profile = RoslynLanguageServerProfileFactory.Create(
    RoslynLanguage.CSharp,
    new RoslynLanguageServerOptions { MaxAutoLoadProjects = 20 });

using var provider = new LanguageServerFeatureProvider(profile, [workspaceRootFolderPath], serverExecutablePath);
```

## Server acquisition

The library takes a `serverExecutablePath` and stays out of acquisition, as the Lua package does with LuaLS.
The server is a .NET tool, so the machine that runs it needs the runtime the tool requires, which can be newer than the .NET 8 these packages target.
Install the tool with:

```bash
dotnet tool install --global roslyn-language-server --prerelease
```

The server that the C# extension of Visual Studio Code installs ships no Visual Basic assemblies, so it answers
C# documents only.

A `null` or whitespace-only path constructs a provider whose language features stay unavailable: it reports a
persistent startup failure instead of throwing, and every call returns its documented fallback value until the
provider is recreated with a valid path.

The `Create` factory on `LanguageServerFeatureProvider` drives a client the host already owns instead
of launching a server; ownership of the supplied
`ILanguageServerClient` transfers to the provider. The provider uses that client as supplied, so the launch
arguments, capabilities, initialization options, and settings that the profile builds from the
`RoslynLanguageServerOptions` apply only to a client the provider creates itself.

### Server runtime

Tool version 5.13.0-1.26514.10 targets `net10.0` and declares `Microsoft.NETCore.App` 10.0.0 with the roll-forward
policy `Major`, so a .NET 10 or later runtime runs it and a machine with only .NET 8 does not. The requirement can
change with the tool version, so read it for the installed version from `roslyn-language-server.runtimeconfig.json`
in the tool's folder under `~/.dotnet/tools/.store/`.

Without that runtime the server process exits at launch. The host gets `StartupFailed` with the code `StartFailed` and
a `LanguageServerConnectionUnavailableException` as its `Exception`, which names the exit code when the client could read
it. The runtime's error text appears only as Warning lines of the provider's `ILogger`, such as "exited unexpectedly" and
"recent language server stderr", beside the exit code. Read those lines first when the server does not start.

## Options

`RoslynLanguageServerOptions` configures the session, and each member documents its default. Start from
`RoslynLanguageServerOptions.Default`.

`ShowCompletionItemsFromUnimportedNamespaces` is sent as the
`dotnet_show_completion_items_from_unimported_namespaces` setting. `OfferNestedAndFixAllCodeActions` is not sent to the
server: it makes the profile offer the [nested and fix-all actions](#nested-and-fix-all-actions).

The initialization options carry `MaxAutoLoadProjects` as the `autoLoadProjects` value, and are empty while it
is `null`. The same maximum caps the [project loading](#project-loading). The measured server ignores that
value, as the [launch arguments](#launch-arguments) section records.

## Launch arguments

The server is launched with `--stdio --autoLoadProjects [<n>] --telemetryLevel off`. Only the automatic
project-loading maximum varies: a `null` maximum emits the bare `--autoLoadProjects` switch (the server's own
default cap), a positive maximum appends its value, and `0` omits the switch entirely, because the server
rejects a zero maximum. An absent switch means automatic loading is off. The default maximum is positive, so
the default launch carries its value.

Measured against the server of the C# extension 2.160.4 for Visual Studio Code, the switch makes the server
discover the projects below the workspace folders and log how many it found, and a numeric value trims that
list to its size. The switch alone usually left the discovered projects unloaded, and the `autoLoadProjects`
initialization option changed neither the discovery nor the cap, so the notifications of
[project loading](#project-loading) are what load a project.

Telemetry is pinned off because a library must not enable it on the host's behalf. The profile's `Launch`
carries these arguments, so a host that adds one keeps them:
`profile with { Launch = profile.Launch with { ArgumentList = [.. profile.Launch.ArgumentList, "--logLevel", "Trace"] } }`
(an example argument).

## Project loading

A C# file in no loaded project stays a file-based program with implicit usings, where a type error such as
`CS0029` and a missing `using` report nothing, and the `--autoLoadProjects` switch alone does not reliably
load the projects it discovers. On every session start, a restart included, the profile therefore asks the
server to load them with the notifications the C# extension of Visual Studio Code sends, right after
`initialized`:

- A root that holds exactly one `.sln` or `.slnx` file at its top level sends `solution/open` for it, and the
  server opens the solution whole.
- The project files of the language (`.csproj` for C#, `.vbproj` for Visual Basic) under the other roots go
  into one `project/open`. The walk skips the `bin`, `obj` and `node_modules` folders, hidden folders and
  folders whose name starts with a dot, and it visits shallower folders first.
- `MaxAutoLoadProjects` caps the project files across the roots, and `0` sends nothing, as it omits the switch.
  `null` puts no cap on the projects the profile asks the server to open (the walk is still bounded by
  `MaxAutoLoadFolders`) and passes the bare `--autoLoadProjects` switch, so the server's own discovery keeps its
  default cap.
- `MaxAutoLoadFolders` caps the folders the walk visits across the roots, shallower folders first, and `null`
  walks every folder.
  - The project cap counts project files only, so without the folder cap a tree that holds few of them is walked in
    full.
  - A walk that stops at the folder cap sends the projects it found.
  - A root that holds exactly one solution is not walked.

The walk reads the disk on a connection thread before the session reports ready, and a canceled start stops it
between two folders. The server then restores and loads the projects and reports
`workspace/projectInitializationComplete`. A source file in no loaded project stays in the server's
miscellaneous-files mode.

### Bounds of the walk

Each default sits above what an ordinary repository needs and below the cost of an arbitrary tree. Walking real
trees on one Windows machine with the algorithm of the profile gave these numbers:

- A folder costs 0.07 to 0.1 ms with a warm file cache and about 0.2 ms on the first, cold read.
- A walk of 5,000 folders takes about 0.4 s warm and 1 s cold, while a walk of 245,000 folders (a user's `AppData`)
  took 20 s warm and 39 s cold.
- The largest of 15 repositories holds 3,284 folders, and its last project file sits in the 1,229th folder. The
  repository with the most projects holds 128 of them in 787 folders.
- A folder of repositories (212 projects in 7,708 folders) and a package cache (12,073 folders, no project) are
  trees that are not workspaces, and the caps cut them short.

### Trust

Loading a project makes the server evaluate its MSBuild files and restore its packages, and the analyzers and
source generators of a loaded project run in the server, so a folder can supply code that runs on load. The
bounds limit what a folder costs, not whether it can run code. Pass only workspace roots the user has chosen to
trust, as an editor does when it opens a folder, and set `MaxAutoLoadProjects` to `0` for a root that is not
trusted: the profile then asks the server to open no solution or project and omits the launch switch. The option
belongs to one provider, so a workspace of mixed trust needs one provider for each trust level.

## Settings and watch set

The settings document is keyed by the exact `workspace/configuration` section names the server asks for. The
`csharp` and `visual_basic` prefixes are always present, because the server fetches each language's value even
when a provider serves only one of them; a section the document does not carry resolves to `null`, which leaves
the server's own default in place.

The shared build inputs that affect project loading are watched recursively: the solution patterns (`*.sln` and
`*.slnx`), the project-asset file (`project.assets.json`), the build-properties, build-targets, and
build-packages files (`Directory.Build.props`, `Directory.Build.targets`, `Directory.Packages.props`), and
`global.json`.

They are language-neutral, so the profile factory declares them once and composes a language's own source and
project patterns with them. A change to a watched input is forwarded to the server, which reloads the affected
projects.

## Diagnostics

The Roslyn language server is pull-oriented: it delivers diagnostics through `textDocument/diagnostic`, returns a
`resultId` that the client sends back as the next request's `previousResultId`, and asks the client to re-query
through `workspace/diagnostic/refresh`, rather than pushing `textDocument/publishDiagnostics`.

The framework's pull-diagnostics loop consumes those reports and feeds the same diagnostics cache and
`DiagnosticsChanged` event the push path uses, so a host observes one model either way. The rules every server
shares, such as the severity fallback, are in the [provider guide](ProviderGuide.md#feature-behavior).

The server tags the diagnostic of an unused `using` as unnecessary and gives each compiler diagnostic a link to its
documentation, but it sends no deprecated tag for a call of an obsolete member. The profile lists `CS0612`, `CS0618` and
`CS0619` in `DiagnosticMappingPolicy.DeprecatedCodes`, so an editor strikes such a call through. The server reports no
related locations for the compiler errors a probe tried, such as a duplicate declaration or an ambiguous call.

## Code actions

The Roslyn language server offers every code action with `data` and without an `edit`, and it computes the edit
when the client sends `codeAction/resolve`. The provider advertises the resolve support, keeps such an action, and
sends the resolve request only for the action the user chooses. A quick fix such as the missing `using` of a
`List<int>` therefore reaches the host as an action without an edit; the host's controller resolves it before it
applies the edit (see the [language-features actions
guide](EditorLanguageFeaturesActionsGuide.md#code-actions)).

The server also offers actions whose command is `roslyn.client.nestedCodeAction` or `roslyn.client.fixAllCodeAction`.
Those commands are not in the server's `executeCommandProvider`: their arguments carry nested actions and fix-all
flavors that the client interprets itself, and `workspace/executeCommand` does not run them. The provider omits an
action whose command the server does not execute, so the nested menu ("Suppress or configure issues") and the
fix-all actions do not appear unless the options ask for them.

### Nested and fix-all actions

`RoslynLanguageServerOptions.OfferNestedAndFixAllCodeActions` makes the profile interpret both commands. It is off
by default, because the actions arrive as submenus (`CodeAction.Children`) and a menu that cannot show a submenu
cannot present them. The menus of the editor bindings do.

- **A nested menu** lists its actions flat, and the path of each names the groups above it, so the profile
  rebuilds the groups: "Suppress or configure issues" opens "Suppress CS0168" and "Configure CS0168 severity", and
  those open the actions. Choosing one sends `codeAction/resolve` with the action and its own data, as for any
  action of the server.
- **A fix-all action** opens one entry for each scope the server lists, shown as words ("Containing member").
  Choosing one sends `codeAction/resolveFixAll` with the action and `scope`, which answers the edit for that scope.
- **Applying** works as for every action: the controller resolves the chosen action, the host applies the edit, and
  a document edit changes the document.

A "Configure severity" action in a folder with no `.editorconfig` answers an edit that creates the file. The provider
keeps that step only for a host that sets [`ApplyResourceOperations`](ProviderGuide.md#options); for any other host it
reports the action as not resolved and changes nothing.

## Completions

The Roslyn language server lists a completion whose change is more than the word typed, such as an override with its
body or an `await` in a method that is not `async`, with an edit that changes nothing beyond the word. It sends the
whole change with the resolved item, as the command `roslyn.client.completionComplexEdit`, which is not in the server's
`executeCommandProvider`: the arguments of the command are the document, the edit, whether its text is a snippet, and
the offset of the caret in the document the edit produces, or `-1` for none.

The profile turns that command into the edit of the item, so the host commits it like any other item:

- **The edit replaces the listed one.** Its range can start before the word, as for the `override` keyword and for the
  method that needs `async`, and the commit extends it over the word typed since the request.
- **The caret lands where the server puts it,** inside the body of the override. The edit names no caret when the
  server sends `-1`, and the caret stays after the text.
- **The text keeps the indentation the server wrote,** because the item's insert mode is `AsIs`.
- **The item resolves before it commits.** The default adapter of the [editor bindings](EditorLanguageFeaturesCompletionGuide.md#completion)
  waits for the resolve, up to its commit timeout, so a host with its own completion data resolves the item first and
  commits the resolved one. A commit that no resolve preceded, or that outlasted the timeout, inserts the listed item,
  which changes nothing beyond the word.

Another command of a completion item runs through `workspace/executeCommand` when the server lists it, and is dropped
otherwise. The [completion and editing payloads guide](LanguageFeaturesCompletionGuide.md#completion-resolve-lifecycle-and-merge-rules)
owns the merge rules.

## Code lenses

The server lists the reference count of each declaration as a lens, and sends the title and the command with the resolved lens. The
command is `roslyn.client.peekReferences`, with the document and the position of the declaration as arguments. It is not in the
server's `executeCommandProvider`, because the client shows the references itself.

- **The lens keeps the command,** so a click reaches the host's run hook of the [lens controller](EditorLanguageFeaturesActionsGuide.md#code-lenses).
  `ICodeActionCommandRunner` answers `false` for it, because the server executes nothing for it.
- **`RoslynClientCommandReader.TryReadPeekReferences` reads the document and the position** of the declaration from the
  command: the document as a `DocumentUri`, read under the `FileUriAuthorityPolicy` that the host passes, and the position in
  the line numbering of the server. The Roslyn server also ends a line at U+0085, U+2028 and U+2029, so a host whose editor
  does not end lines there reads the offset with the overload that takes the document text, which counts the lines as the server does. The host then
  finds the references at that offset through its own references feature, as the sample does.

## Auto-insert

The Roslyn server lists no on-type formatting. It answers the request `textDocument/_vs_onAutoInsert` instead, which
a client sends after a character the server lists in `_vs_onAutoInsertProvider`: `'`, `/`, a line break and `"`. The edit
writes the documentation comment skeleton after the third slash above a member, and writes nothing where the
server has no edit for the character.

`RoslynOnTypeFormattingProvider` sends the request, so a host that attaches the provider where it attached
`LanguageServerFeatureProvider` to its on-type formatting gets the edit with no other change:

```csharp
var onType = new RoslynOnTypeFormattingProvider(provider);

formatting.AttachOnTypeFormatting(editor, documentUri, onType, optionsFactory: () => options);
```

A host that holds the server as an `ILanguageServerFeatureProvider` tests for `IDocumentRequestTarget`, which
`LanguageServerFeatureProvider` implements, and passes both: `new RoslynOnTypeFormattingProvider(server, target)`.

- **The trigger characters** are `RoslynOnTypeFormattingProvider.AutoInsertTriggerCharacters`, a list of `char` values, and those that the
  wrapped provider names. A live test against the server keeps the list equal to the capability.
- **A request for any other character** goes to the wrapped provider, which answers `null` because the server lists no
  on-type formatting.
- **The server answers a snippet** where the edit places the caret, and the skeleton marks the inside of `<summary>` with `$0`. The
  provider writes the text without its tab stops, because the `Lsp` packages reach no snippet expander, so the caret stays where the apply step
  of the host leaves it.
- **A server that started a moment ago** answers nothing until it has loaded the document, and a typed slash asks once, so the first `///`
  after a start can write nothing.
- **A character the server writes nothing for** answers an empty list, and a request that the server rejects or does not
  know answers `null`.

The sample attaches the provider for its C# and Visual Basic files, and the live test of the sample types the third
slash into a language session that a real server answers.

## Extensions

The server loads an extension assembly that a host names with `--extension <full path>`, and writes its log to the folder that
`--extensionLogDirectory <directory>` names. The profile's `Launch` carries the launch arguments, so a host adds both and keeps the rest:

```csharp
LanguageServerProfile profile = RoslynLanguageServerProfileFactory.Create(RoslynLanguage.CSharp);

profile = profile with
{
    Launch = profile.Launch with
    {
        ArgumentList = [.. profile.Launch.ArgumentList, "--extension", extensionAssemblyPath, "--extensionLogDirectory", logDirectory],
    },
};

using var provider = new LanguageServerFeatureProvider(profile, [workspaceRootFolderPath], serverExecutablePath);
```

An extension adds request handlers to the server, and a host talks to one with `SendDocumentRequestAsync`, which sends the request
through the pipeline of the built-in requests: it starts a stopped server, synchronizes the document first, waits its turn on the
document's lane and runs under the request timeout and the restart policy. The recipe is the one that
`RoslynOnTypeFormattingProvider` follows for `textDocument/_vs_onAutoInsert`, a request that the server itself defines:

```csharp
var request = new DocumentRequest<int?>(
    documentUri,
    documentText,
    "myextension/countStatements",
    buildParameters: (document, _) => new { textDocument = new { uri = document.DocumentUri.ToString() } },
    parseResponse: (result, _) => result.GetProperty("count").GetInt32(),
    fallbackValue: null
);

int? count = await provider.SendDocumentRequestAsync(request, cancellationToken);
```

- **A request about a position** sets `DocumentRequest.Offset`, and `buildParameters` receives the position counted the way the server counts
  lines, which the Roslyn profile sets to the Unicode line terminators.
- **A message that the extension sends the client** reaches the host through `LanguageServerFeatureProviderHooks.ServerMessageHandlers`, keyed
  by its method name, as the [client guide](ClientGuide.md#host-hooks) describes.
- **An extension runs in the server process** with the rights of the server, and loading a project can run code that the folder supplies, so a host
  names only an assembly it trusts.

[Provider recipe](ProviderAuthoringRecipeGuide.md#6-feature-slices) owns the `DocumentRequest` contract.

## Workspace symbols

The Roslyn language server answers `workspace/symbol` with ranges, so it advertises no `workspaceSymbol/resolve` and
a host resolves nothing. It searches the files of the loaded projects, opened or not. Its container name is a
description such as `in Widget (project Probe (net8.0))`, not the name of the containing symbol, and an empty query
lists nothing. It streams the symbols under the partial-result token that a [streaming
search](LanguageFeaturesNotesGuide.md#workspace-symbols) sends, in `$/progress` notifications that carry one symbol each,
and answers the request with an empty list.

## Project-load progress

The server reports the loading of the projects as work-done progress. A host that sets
`LanguageServerFeatureProviderHooks.Progress` receives the reports. The provider reads the reports itself as well, so the
client advertises `window.workDoneProgress` without the hook, and a workspace search waits while the projects load, as the
[quick pick symbols guide](QuickPickSymbolsGuide.md#symbols-of-the-workspace) says.

## Languages

A `RoslynLanguage` selects what differs between the languages, and every profile reuses
`RoslynLanguageServerOptions`, because a single server serves C# and Visual Basic and the settings document
carries a section for each:

- `RoslynLanguage.CSharp` - the `csharp` document language identifier, the `*.cs`/`*.csproj` watch
  patterns, and the `"C#"` display name.
- `RoslynLanguage.VisualBasic` - the `vb` document language identifier, the `*.vb`/`*.vbproj` watch
  patterns, and the `"Visual Basic"` display name.

### One provider for both languages

`RoslynLanguageServerProfileFactory.CreateForLanguages` builds one profile for several languages, so a workspace
that holds both starts one server process:

```csharp
LanguageServerProfile profile = RoslynLanguageServerProfileFactory.CreateForLanguages(
    [RoslynLanguage.CSharp, RoslynLanguage.VisualBasic]);
```

The profile opens a document with the language identifier of its file extension (`.cs` as `csharp`, `.vb` as `vb`)
and any other document as the first language listed. Its watch specifications and the project files that the
[project loading](#project-loading) opens cover every language listed, and its display name joins the names.
A rename that changes the extension reopens the document with the identifier of the new name.

A server build that lacks a language answers no feature for a document of that language: the server of the C#
extension and the `roslyn-language-server` tool carry no Visual Basic, and they accept a `vb` document without an
error and report nothing for it.

## Limitations

- Loose source files with no project are loaded in the server's miscellaneous-files mode, where cross-file
  features are reduced and the server reports syntax errors and analyzer hints but no semantic compiler error. An
  unknown name (`CS0103`) or a type error shows nothing until the file belongs to a project.
  - A host needs a project file beside the sources or in a folder above them, for example a `.csproj` in the root it
    passes to the provider.
  - The server then loads the project and reports compiler errors soon after an edit.
  - The sample writes such a project into its starter folder.
- The settings document models only the options whose `workspace/configuration` section name is fixed by the
  server; the remaining options keep the server's defaults.
- The profile keeps `DocumentSchemes` at `file`, so a call about a document that is not a file, such as an
  untitled one, is a no-op or answers its fallback: the package has not verified the server against another
  scheme.
- The profile keeps the default probe, `ResponsivenessProbe.UnknownRequest`, because the Roslyn server has no
  request that only answers. When requests keep timing out, the provider restarts the server, and a server that
  answers the probe gets the graceful shutdown while one that does not is terminated.
- Beyond the profile, the roots and the executable path, the provider constructor takes the host hooks, the provider
  options and a logger; `RoslynLanguageServerOptions` goes to the profile factory.
  - A process setting, such as an environment variable or the working directory, goes on the profile's `Launch`.
  - The client timeouts need a host-built `LanguageServerClient` passed to `Create`.
  - The client the provider creates reports its connection and server-message diagnostics to the provider's logger.
- The project loading reads the roots when a session starts, so a solution or project added later is opened on
  the next start. That holds for a root added with `AddWorkspaceFolderAsync` too: it gets no `solution/open` or
  `project/open` until the next start.
