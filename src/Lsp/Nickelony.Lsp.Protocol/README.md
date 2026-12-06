# Nickelony.Lsp.Protocol

**The message types of the Language Server Protocol for .NET**: the request and response payloads, the method names and the tolerant JSON serialization that a client reads and writes them with, targeting `net8.0` with nullable reference types.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Lsp.Protocol.svg)](https://www.nuget.org/packages/Nickelony.Lsp.Protocol)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

A language client and a language server exchange the same JSON messages. This package holds those messages and the serializer options that read and write them, and nothing else: it references no other package of the repository, only `Microsoft.Extensions.Logging.Abstractions`, so a host takes it without a process host, an editor or a provider framework. [`Nickelony.Lsp.Client`](https://github.com/Nickelony/Toolkit/blob/main/src/Lsp/Nickelony.Lsp.Client/README.md) is built on it. Its folders group the messages by feature.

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

- **A wire type takes the specification's name and one suffix.** `...Params` holds the parameters of a request or notification, `...Response` what a request returns when no other structure carries it and `...Payload` any other structure. `LspMethodNames` holds the method strings.
- **Reading is tolerant.** A malformed element of a list is skipped with a warning instead of failing the message, except in the `data` stream of a semantic-token answer and the `edits` of a delta, which are read as sent. A non-array root of an edit-bearing collection is rejected, because an empty edit list would turn a broken payload into a successful no-op.
- **The two option sets differ in use and in sharing.** `ForMessages` is the set that reads every message of a server, and it writes the requests of the host; it builds a new instance on every call. `ForPayloads` returns one shared, read-only instance that writes an object a host builds and carries none of the tolerant converters, so a server message is read with `ForMessages`. Both write lower-camel member names, and a record of this package goes out the same under either, except for a `JsonElement` member that carries no converter of its own, such as `CapabilityRegistrationPayload.RegisterOptions`: one that holds `default(JsonElement)` is written as `null` by `ForMessages` and rejected by `ForPayloads` with an `InvalidOperationException`, while a `null` one is left out by both. A host object that goes into an `object` member, such as `DidChangeConfigurationParams.Settings`, keeps the member casing of the options that write it, so write it with `ForPayloads()`, or send it through `Nickelony.Lsp.Client`, which does so. Copy the shared instance with `new JsonSerializerOptions(options)` before changing it. The converters are internal.
- **A few records keep an array member.** `SemanticTokensResponse.Data` is one of them, and the array is not copied, so treat it as read-only.

See the [client wire guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ClientWireGuide.md#protocol-wire-shapes) for the wire-shape conventions and the choices behind them.

## License

MIT © 2018-2026 Kewin Kupilas.
