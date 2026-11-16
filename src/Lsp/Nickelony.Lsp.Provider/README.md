# Nickelony.Lsp.Provider

**The language-neutral provider framework** of the [`Nickelony.Lsp`](https://github.com/Nickelony/Toolkit) family. It supplies the lifecycle, document synchronization, workspace watching, and request machinery a language package builds on, so a new language ships a profile instead of re-implementing the orchestration.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Lsp.Provider.svg)](https://www.nuget.org/packages/Nickelony.Lsp.Provider)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package sits on
[`Nickelony.Lsp.Provider.Abstractions`](https://github.com/Nickelony/Toolkit/blob/main/src/Lsp/Nickelony.Lsp.Provider.Abstractions/README.md)
(the editor-facing contracts) and
[`Nickelony.Lsp.Client`](https://github.com/Nickelony/Toolkit/blob/main/src/Lsp/Nickelony.Lsp.Client/README.md)
(the LSP client), and it implements the `Nickelony.CodeKit.LanguageFeatures` model. The client carries no editor
dependency, so the document tracker, the forwarding of workspace changes, and the mapping of server responses into
editor models live here. The file watcher itself is in `Nickelony.Toolkit.FileWatching`.

## Getting started

```sh
dotnet add package Nickelony.Lsp.Provider --prerelease
```

A language package ships a factory that returns a `LanguageServerProfile`, and the host hands the profile, the
workspace roots and the server executable path to the sealed `LanguageServerFeatureProvider`. The provider
creates the language-server client from the profile and disposes it with the provider:

```csharp
using Nickelony.Lsp.Provider;

public static class MyLanguageServerProfileFactory
{
    public static LanguageServerProfile Create() =>
        new()
        {
            LanguageId = "mylang",                                                      // the didOpen language identifier
            LanguageDisplayName = "My language",                                        // the name in log and diagnostic text
            ServerDisplayName = "My language server",
            WatchSpecifications = [new("*.mylang", IncludeSubdirectories: true)],       // an empty list disables watching
            DiagnosticMappingPolicy = DiagnosticMappingPolicy.Default,                 // null exposes no diagnostics
        };
}
```

A host then drives the provider through the `Nickelony.Lsp.Provider.Abstractions` contract. It
overrides a tunable with a `with` expression on the default options:

```csharp
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.Lsp.Provider;
using Nickelony.Toolkit.LocalPaths;

string scriptRootFolderPath = "/home/user/scripts";
string serverExecutablePath = "/opt/my-language-server/my-language-server";
DocumentUri documentUri = DocumentUri.FromLocalPath(Path.Combine(scriptRootFolderPath, "main.mylang"));
string content = "print(";

LanguageServerFeatureProviderOptions options = LanguageServerFeatureProviderOptions.Default with { RequestTimeout = TimeSpan.FromSeconds(30) };

using var provider = new LanguageServerFeatureProvider(
    MyLanguageServerProfileFactory.Create(),
    [scriptRootFolderPath],                     // absolute local paths
    serverExecutablePath,                       // null or blank leaves the language server unavailable
    hooks: null,                                // the delegates for server messages; see below
    options: options,                           // null selects LanguageServerFeatureProviderOptions.Default
    logger: null);                              // null selects a no-op logger

provider.OpenDocument(documentUri, content);
provider.UpdateDocument(documentUri, content);

IReadOnlyList<CompletionItem> completions = await provider.GetCompletionItemsAsync(
    new CompletionRequest(documentUri, content, caretOffset: content.Length));

provider.CloseDocument(documentUri);
```

The reference implementation is [`Nickelony.Lsp.Lua`](https://github.com/Nickelony/Toolkit/blob/main/src/Lsp/Nickelony.Lsp.Lua/README.md); the [provider authoring guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ProviderAuthoring.md) walks the profile and traps end to end.

## Remarks

- **Startup is lazy, and every failure has a fallback.** The first request, open or update starts the server, and a close or a save never does. A provider constructed with no server path still constructs, reports a persistent startup failure, and returns each request's documented fallback value.
- **A hard startup failure lasts until a restart on request.** After `HardStartupFailureThreshold` consecutive startup failures, or `MaxServerRestarts` restarts in `ServerRestartWindow`, the provider stays in its failed state until `RestartServerAsync` starts the server again or the provider is recreated.
- **The profile's `Launch` holds the process settings.** The provider launches the executable through a
  `StdioLanguageServerTransport` with them.
- **A host overrides one setting and keeps the package's arguments.** For example,
  `profile with { Launch = profile.Launch with { EnvironmentVariables = variables } }`.
- **Events are raised on the thread that reports the change.** A pull-diagnostics report raises the same event
  from the pull task, so handlers must tolerate either path.
- **Push-diagnostics delivery is serialized per client.** The diagnostic mapping and every
  `DiagnosticsUpdated` handler finish before the next payload is dispatched, so handlers must be cheap and
  must not block.
- **A server's own messages reach the host through `LanguageServerFeatureProviderHooks`.** The hooks receive a
  message to show, a question with actions, work-done progress and an edit that the server asks the host to apply,
  as shared models.
- **An unset hook keeps the default of its message.** The
  [consumer integration guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ConsumerIntegration.md#server-messages)
  shows the host side.
- **A burst of edits refreshes semantic tokens and diagnostics once.** The provider waits `RefreshDebounceDelay`
  after the last change of a document, then requests both; an open refreshes at once, and a zero delay requests
  at every change.
- **The framework tunables are in `LanguageServerFeatureProviderOptions`.** A server that indexes a workspace
  while it starts can exceed the request timeout on a slow-but-healthy run.
- **Consecutive request timeouts restart the connection, which discards the server's warm-up work.** Raise
  `RequestTimeout`, or set `RequestTimeoutRestartThreshold` to zero to disable timeout-driven restarts.

The [provider framework guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ProviderGuide.md) owns the options, the host hooks, the behavior every provider shares, and the limitations. The [provider internals guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ProviderInternals.md) owns the machinery behind the provider, and the [consumer integration guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ConsumerIntegration.md) owns the host-facing lifecycle, threading, and disposal contract.

## License

MIT © 2018-2026 Kewin Kupilas.
