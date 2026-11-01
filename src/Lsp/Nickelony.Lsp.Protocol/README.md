# Nickelony.Lsp.Protocol

**The message types of the Language Server Protocol for .NET**: the request and response payloads, the server capabilities, the method names and the tolerant JSON serialization that a client or a server reads and writes them with, targeting `net8.0` with nullable reference types.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Lsp.Protocol.svg)](https://www.nuget.org/packages/Nickelony.Lsp.Protocol)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/LanguageServer/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

A language client and a language server exchange the same JSON messages. This package holds those messages and the serializer options that read and write them, and nothing else: it references no other package of the repository, only `Microsoft.Extensions.Logging.Abstractions`, so a host takes it without a process host, an editor or a provider framework. [`Nickelony.LanguageServer.Client`](https://github.com/Nickelony/LanguageServer/blob/main/src/LanguageServer/Nickelony.LanguageServer.Client/README.md) is built on it. The folders of the package are the inventory of the messages, one per feature.

## Getting started

```sh
dotnet add package Nickelony.Lsp.Protocol --prerelease
```

```csharp
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.Lsp.Protocol;

// The logger receives each payload problem that a tolerant converter recovers from.
JsonSerializerOptions options = LspSerialization.ForMessages(NullLogger.Instance);

// A hover result from a server. The markup is read into a typed payload.
HoverResponse? hover = JsonSerializer.Deserialize<HoverResponse>(
    """{ "contents": { "kind": "markdown", "value": "**print**" } }""",
    options);

// The parameters of a request, written with the wire names.
string request = JsonSerializer.Serialize(
    new TextDocumentPositionParams(new TextDocumentIdentifier("file:///workspace/main.lua"), new PositionPayload(3, 7)),
    options);
// {"textDocument":{"uri":"file:///workspace/main.lua"},"position":{"line":3,"character":7}}
```

## Remarks

- **A wire type takes the specification's name and one suffix.** `...Params` holds the parameters of a request or notification, `...Response` what a request returns, `...Capability` a server capability record and `...Payload` any other structure. `LspMethodNames` holds the method strings.
- **Reading is tolerant.** A malformed element of a list is skipped with a warning instead of failing the message, and a non-array root of an edit-bearing collection is rejected, because an empty edit list would turn a broken payload into a successful no-op.
- **`ForMessages` builds a new instance on every call, and `ForPayloads` returns one shared, read-only instance** with lower-camel member names, for the payloads a peer builds itself. Copy it with `new JsonSerializerOptions(options)` before changing it. The converters are internal.
- **A few records keep an array member**, such as `SemanticTokensResponse.Data`. The array is not copied, so treat it as read-only.

See the [client guide](https://github.com/Nickelony/LanguageServer/blob/main/docs/ClientGuide.md#protocol-wire-shapes) for the wire-shape conventions and the choices behind them.

## License

MIT © 2026 Kewin Kupilas.
