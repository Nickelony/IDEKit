# Nickelony.Lsp.Client

**A lightweight LSP client for .NET**, built on [StreamJsonRpc](https://github.com/microsoft/vs-streamjsonrpc). It spawns a language-server process, or connects to one over TCP, and speaks the Language Server Protocol.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Lsp.Client.svg)](https://www.nuget.org/packages/Nickelony.Lsp.Client)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The client package of the [`Nickelony.Lsp`](https://github.com/Nickelony/Toolkit) family. It handles everything below the editor-facing contracts: hosting the server process, the `initialize` handshake, capability negotiation, JSON-RPC requests and notifications, and the document-synchronization payloads. Its only dependencies are StreamJsonRpc, Microsoft.Extensions.Logging.Abstractions, [`Nickelony.Lsp.Protocol`](https://github.com/Nickelony/Toolkit/blob/main/src/Lsp/Nickelony.Lsp.Protocol/README.md), `Nickelony.Toolkit.AsyncCoordination`, `Nickelony.Toolkit.LocalPaths` and `Nickelony.Toolkit.Subprocess`; it references no `CodeKit` package, so a protocol-only host takes nothing beyond them. The stateful provider machinery (tracked documents, workspace watching, the semantic-token decoder) lives in [`Nickelony.Lsp.Provider`](https://github.com/Nickelony/Toolkit/blob/main/src/Lsp/Nickelony.Lsp.Provider/README.md).

## Getting started

```sh
dotnet add package Nickelony.Lsp.Client --prerelease
```

```csharp
using Nickelony.Lsp.Client;
using Nickelony.Lsp.Protocol;

var transport = new StdioLanguageServerTransport(
    "/opt/example-language-server/example-language-server",
    LanguageServerLaunchOptions.Default with { ArgumentList = ["--stdio"] });

// The options and an ILogger are further optional constructor arguments.
await using var client = new LanguageServerClient(["/home/user/workspace"], transport);

client.DiagnosticsPublished += (_, eventArgs) =>
{
    // eventArgs.Parameters is an immutable payload; marshal to the UI thread.
};

LanguageServerStartupResult started = await client.EnsureStartedAsync(CancellationToken.None);

if (started.Succeeded)
{
    // The server has the document only after a textDocument/didOpen notification.
    const string documentUri = "file:///home/user/workspace/main.lua";

    await client.SendNotificationAsync(
        LspMethodNames.DidOpen,
        new DidOpenTextDocumentParams(new TextDocumentItemPayload(documentUri, "lua", 1, "local greeting = 'hi'")),
        CancellationToken.None);

    HoverResponse? hover = await client.RequestHoverAsync(
        new TextDocumentPositionParams(new TextDocumentIdentifier(documentUri), new PositionPayload(0, 0)),
        CancellationToken.None);
}
```

`RequestHoverAsync` is one of the typed requests in `LanguageServerClientExtensions`. A request that it does not
model goes through `client.SendRequestAsync<TResult>(method, parameters, cancellationToken)`.

`LanguageServerLaunchOptions` hold the launch settings of the server process, which `TcpLanguageServerTransport` uses too when it
starts a server on a port, and the client options tune
the lifecycle timeouts and provide the LSP payloads the host owns. Start from the `Default` of either and
override only what is needed. Supply a custom `ILanguageServerTransport` instead to reach a server over another
channel, such as one the host already spawned.

## Remarks

- **The client is low-level.** For editor-facing language features, consume a provider package such as
  [`Nickelony.Lsp.Lua`](https://github.com/Nickelony/Toolkit/blob/main/src/Lsp/Nickelony.Lsp.Lua/README.md),
  which implements the
  [`Nickelony.Lsp.Provider.Abstractions`](https://github.com/Nickelony/Toolkit/blob/main/src/Lsp/Nickelony.Lsp.Provider.Abstractions/README.md)
  contracts on top of this client.
- **Connection failures are classified by one base type.** Every connection-usability failure derives from `LanguageServerConnectionException` (itself an `IOException`), so one `catch` covers "no ready session yet", "became unavailable", and "superseded"; a server error response surfaces as `LanguageServerResponseErrorException` carrying the JSON-RPC `ErrorCode`. The client never restarts itself.
- **A start reports its own result.** A failed start carries its exception in `Exception`, and a caller that waited behind another caller's failed start makes its own attempt and reads that attempt's `Exception`.
- **Sends are concurrent** and capability reads are lock-free snapshot reads; re-read `NegotiatedCapabilities` after `EnsureStartedAsync`. The client raises `DiagnosticsPublished`, `ServerRefreshRequested`, `NegotiatedCapabilitiesChanged`, `WorkspaceFoldersChanged` and `ConnectionUnavailable`. The first three run on the thread pool, and the last two run synchronously on the thread that caused them.
- **Server messages that answer no request reach the host through a `LanguageServerClientHooks` constructor argument.** Set
  `ShowMessage`, `ShowMessageRequestAsync`, `LogTrace`, `Progress`, `ApplyWorkspaceEditAsync`, `ShowDocumentAsync` or
  `TelemetryEvent` to receive `window/showMessage`, `window/showMessageRequest`, `$/logTrace`, `$/progress`,
  `workspace/applyEdit`, `window/showDocument` and `telemetry/event`.
- **`ServerMessageHandlers` serves the messages outside the standard set.** It maps a method name, such as an extension message of
  Razor or ESLint, to a handler that receives the raw parameters and returns the result.
- **A set `Progress`, `ApplyWorkspaceEditAsync` or `ShowDocumentAsync` hook also advertises its client capability.** An unset hook keeps the
  default: the logger, a dropped notification or an answer that nothing was applied.
- **Positions are UTF-16 code units**, workspace folders change through `AddWorkspaceFolderAsync` and `RemoveWorkspaceFolderAsync`, and dynamic registration is opt-in through `LanguageServerClientOptions.HonorDynamicRegistration`.

The [client guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ClientGuide.md) owns the transport seam and capability negotiation, and the [client wire guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ClientWireGuide.md) owns the protocol wire-shape conventions and the full limitation list. The [consumer integration guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ConsumerIntegration.md) owns the lifecycle, threading, restart, failure-classification, and disposal contract. The [sample hosts](https://github.com/Nickelony/Toolkit/blob/main/samples/README.md) drive the Lua and Roslyn providers, which run over this client.

## License

MIT © 2018-2026 Kewin Kupilas.
