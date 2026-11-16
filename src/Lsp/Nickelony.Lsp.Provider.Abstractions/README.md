# Nickelony.Lsp.Provider.Abstractions

**The provider contract that hosts and language packages share** in the
[`Nickelony.Lsp`](https://github.com/Nickelony/Toolkit) family.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Lsp.Provider.Abstractions.svg)](https://www.nuget.org/packages/Nickelony.Lsp.Provider.Abstractions)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The editor-facing lifecycle contract of `Nickelony.Lsp` - the seam a text editor binds to and every language
provider implements. The aggregate provider interface inherits the language-feature contracts and sources, and
the editor-model payloads they carry are owned by `Nickelony.CodeKit.Text` and
`Nickelony.CodeKit.LanguageFeatures`, so this package reuses that model instead of defining a parallel one; a
consumer that wants only the shared values takes the `CodeKit` packages alone.

## Getting started

```sh
dotnet add package Nickelony.Lsp.Provider.Abstractions --prerelease
```

A host consumes the contract, whatever provider backs it:

```csharp
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.Lsp.Provider.Abstractions;
using Nickelony.Toolkit.LocalPaths;

// GetProvider returns the provider that the host built, for example a Lua or a Roslyn provider.
ILanguageServerFeatureProvider provider = GetProvider();

provider.DiagnosticsUpdated += (_, eventArgs) =>
{
    // eventArgs.Diagnostics is an owned snapshot; marshal to the UI thread.
};

DocumentUri documentUri = DocumentUri.FromLocalPath("/home/user/workspace/main.lua");
string sourceText = "local greeting = 'hi'\nprint(gre";

provider.OpenDocument(documentUri, sourceText);

IReadOnlyList<CompletionItem> items = await provider.GetCompletionItemsAsync(
    new CompletionRequest(documentUri, sourceText, caretOffset: sourceText.Length));

provider.CloseDocument(documentUri);
```

A language provider implements the same contract; see the
[provider authoring guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ProviderAuthoring.md).

## Remarks

- **Documents are named by `DocumentUri`.** The provider serves the URI schemes its profile lists, `file` by
  default, and compares documents with its document identity, whose case rule for file paths defaults to the
  platform's (case-insensitive on Windows and macOS, ordinal elsewhere).
- **A URI the provider does not serve is ignored.** The member becomes a no-op or returns its documented
  fallback, and diagnostics published for a document the provider does not track are dropped.
- **The supplied text is authoritative.** A request synchronizes the tracked document to the text on the
  request, so it works without a prior `OpenDocument`.
- **The document members belong to `IDocumentSynchronizationTarget`.** The provider inherits `OpenDocument`,
  `UpdateDocument`, `RenameDocument`, `CloseDocument` and `SaveDocument` from that contract of `Nickelony.CodeKit.LanguageFeatures`,
  so an editor host that keeps its documents in a `DocumentViewCoordinator` hands the provider to a
  `DocumentSynchronizer` instead of calling them. A host that applies a server's last edits before it writes a file also
  calls `WillSaveDocumentAsync` of `IWillSaveTarget`, which `Nickelony.CodeKit.LanguageFeatures` owns too.
- **Payloads are owned snapshots.** The edit collections, the event-args lists, and each token's modifier
  list are copied on construction, so a provider may reuse or mutate its source.
- **Requests carry zero-based UTF-16 offsets.** The provider maps them to protocol positions, and a request
  rejects an offset outside its document text. The location results (`DefinitionLocation`,
  `ReferenceLocation`, `TextEdit`) carry zero-based line and character positions.
- **Editor model vs `LanguageServer*`.** A type without the prefix (`CompletionItem`, `HoverInformation`) is
  the protocol-free editor model owned by the `CodeKit` packages, and `LanguageServer*` names the lifecycle and
  capability types (`ILanguageServerFeatureProvider`, `LanguageServerFeatureProviderCapabilities`). A failure
  payload is named for what failed (`StartupFailure`, `WorkspaceFileWatchFailure`).
- **Every document is named by a `DocumentUri`.** Requests, location results and events use the same word. Each
  language package serves `file` URIs.
- **The session starts lazily** on the first request or lifecycle operation, and the `Capabilities` flags are
  `false` before the first successful start.
- **Read the snapshot again after `CapabilitiesChanged`**, compare it with the last one read (snapshots with the same
  content are equal), and decide on `IsAvailable` whether a request goes out.

The [consumer integration guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ConsumerIntegration.md) owns the
lifecycle, threading, and disposal contract.

## License

MIT © 2018-2026 Kewin Kupilas.
