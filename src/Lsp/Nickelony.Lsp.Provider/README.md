# Nickelony.Lsp.Provider

**The language-neutral provider framework** of the [`Nickelony.Lsp`](https://github.com/Nickelony/Toolkit)
family. It supplies the lifecycle, document synchronization, workspace watching, and request machinery a
language package builds on, so a new language ships a profile instead of re-implementing the orchestration.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Lsp.Provider.svg)](https://www.nuget.org/packages/Nickelony.Lsp.Provider)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package sits on
[`Nickelony.Lsp.Provider.Abstractions`](https://github.com/Nickelony/Toolkit/blob/main/src/Lsp/Nickelony.Lsp.Provider.Abstractions/README.md)
(the editor-facing contracts) and
[`Nickelony.Lsp.Client`](https://github.com/Nickelony/Toolkit/blob/main/src/Lsp/Nickelony.Lsp.Client/README.md)
(the LSP client). The client has no editor dependency, so this package maps server responses into the
`Nickelony.CodeKit.LanguageFeatures` model. The file watcher is in `Nickelony.Toolkit.FileWatching`.

## Getting started

```sh
dotnet add package Nickelony.Lsp.Provider --prerelease
```

A language package ships a factory that returns a `LanguageServerProfile`. The host passes it, with the
workspace roots and the server path, to the sealed `LanguageServerFeatureProvider`, which creates and disposes
the client:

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
            DiagnosticMappingPolicy = DiagnosticMappingPolicy.Default,                 // the default; null exposes no diagnostics
        };
}
```

A host then drives the provider through the `Nickelony.Lsp.Provider.Abstractions` contract and overrides a
tunable with a `with` expression:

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

The reference implementation is
[`Nickelony.Lsp.Lua`](https://github.com/Nickelony/Toolkit/blob/main/src/Lsp/Nickelony.Lsp.Lua/README.md); the
[provider authoring guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ProviderAuthoring.md) walks the
profile end to end.

## Remarks

- **Startup is lazy.** The first request, open, or update starts the server, and a close or a save never does.
  Without a server path, the provider reports a persistent startup failure and returns each request's
  documented fallback value.
- **The profile's `Launch` holds the process settings.** The provider launches the executable through a
  `StdioLanguageServerTransport`. Override one setting and keep the package's arguments:
  `profile with { Launch = profile.Launch with { EnvironmentVariables = variables } }`.
- **Events are raised on the thread that reports the change.** A pull-diagnostics report raises the same event
  from the pull task, so handlers must tolerate either path. Push-diagnostics delivery is serialized per client: the mapping and every
  `DiagnosticsChanged` handler finish before the next payload is dispatched, so handlers must be cheap and
  must not block.
- **A burst of edits refreshes semantic tokens and diagnostics once.** The provider waits
  `RefreshDebounceDelay` after the last change of a document, then requests both. An open refreshes at once, and a
  zero delay requests at every change.
- **A server's own messages reach the host through `LanguageServerFeatureProviderHooks`.** An unset hook keeps
  the client's default.
- **A file-operation filter ignores case when its server asks.** A filter that does not ask follows
  `IdentityPolicy.DefaultPathComparison` of the provider's options, and a declared volume does not change it. That
  comparison defaults to the platform rule, so by default it is case-insensitive on Windows and macOS.
- **Consecutive request timeouts restart the connection, which discards the server's warm-up work.** Raise
  `RequestTimeout`, or set `RequestTimeoutRestartThreshold` to zero to disable timeout-driven restarts. A
  server that indexes a workspace while it starts can exceed the timeout on a slow-but-healthy run.

`LanguageServerFeatureProviderOptions` holds the tunables. The [provider framework
guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ProviderGuide.md) owns the options and the host
hooks, and the [consumer integration
guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ConsumerIntegration.md) owns the lifecycle,
threading, and disposal contract.

## License

MIT © 2018-2026 Kewin Kupilas.
