# Nickelony.Lsp.Provider.Abstractions

**The provider contract that hosts and language packages share** in the
[`Nickelony.Lsp`](https://github.com/Nickelony/Toolkit) family.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Lsp.Provider.Abstractions.svg)](https://www.nuget.org/packages/Nickelony.Lsp.Provider.Abstractions)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The editor-facing lifecycle contract of `Nickelony.Lsp`: the seam a text editor binds to and every language
provider implements. It inherits the language-feature contracts, whose models `Nickelony.CodeKit.Text` and
`Nickelony.CodeKit.LanguageFeatures` own, so this package defines no parallel model. A host that wants only
the shared values takes the `CodeKit` packages alone.

## Getting started

```sh
dotnet add package Nickelony.Lsp.Provider.Abstractions --prerelease
```

A host consumes the contract, whatever backs it:

```csharp
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.Lsp.Provider.Abstractions;
using Nickelony.Toolkit.LocalPaths;

// GetProvider returns the provider that the host built, for example a Lua or a Roslyn provider.
ILanguageServerFeatureProvider provider = GetProvider();

provider.DiagnosticsChanged += (_, eventArgs) =>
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

A language provider implements the same contract; see the [provider authoring
guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ProviderAuthoring.md).

## Remarks

- **A fake or a decorator derives from `LanguageServerFeatureProviderBase`.** The class implements the whole contract
  with the documented fallbacks (not available, no capabilities, an empty list or `null` for each request, no event), so a
  subclass overrides only the features it serves and raises an event through its protected `Raise` member.
- **Documents are named by `DocumentUri`.** Requests, location results, and events use the same word.
- **Document identity is an option.** The provider serves the URI schemes its profile lists, `file` by default, and
  compares documents with `LanguageServerFeatureProviderOptions.IdentityPolicy`, whose case rule for file paths
  defaults to the platform's. The [provider guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ProviderGuide.md#options)
  says how a host overrides it.
- **A URI the provider does not serve is ignored.** The member is a no-op or returns its documented fallback, and
  diagnostics for an untracked document are dropped.
- **The supplied text is authoritative.** A request synchronizes the tracked document to it, so no prior
  `OpenDocument` is needed.
- **The document members belong to `IDocumentSynchronizationTarget`.** The provider inherits them from that
  contract in `Nickelony.CodeKit.LanguageFeatures`. An editor host with a `DocumentViewCoordinator` hands the
  provider to a `DocumentSynchronizer` instead of calling them.
- **Hosts that save call `WillSaveDocumentAsync`.** A host that applies a server's last edits before a write
  calls `WillSaveDocumentAsync` of `IWillSaveTarget`, which `Nickelony.CodeKit.LanguageFeatures` owns.
- **Payloads are owned snapshots.** The edit collections, event-args lists, and modifier lists are copied on
  construction, so a provider may reuse or mutate its source.
- **Requests carry zero-based UTF-16 offsets.** The provider maps them to protocol positions, and a request
  rejects an offset outside its document text: the request records of `Nickelony.CodeKit.LanguageFeatures` throw
  `ArgumentOutOfRangeException`, for example `HoverRequest`. Two inputs clamp instead: the range of
  `RequestSemanticTokensForRangeAsync` and `DocumentRequest.Offset` of `Nickelony.Lsp.Provider`. The location results
  carry zero-based line and character positions.
- **Names separate the editor model from `LanguageServer*`.** A type without the prefix is the protocol-free
  editor model. `LanguageServer*` names the lifecycle and capability types, and a failure payload is named for
  what failed.
- **The session starts lazily** on the first request or lifecycle operation, and the `Capabilities` flags are
  `false` before the first successful start.
- **An event is raised on the thread that reports the change.** `StartupFailed`, `WorkspaceFileWatchFailed` and
  `CapabilitiesChanged` run synchronously there, possibly while the provider holds its startup lock, so a handler
  returns promptly and posts UI work to the thread of its view.
- **Read the snapshot again after `CapabilitiesChanged`**, compare it with the last one read (equal content
  means an equal snapshot), and read `IsAvailable` to show whether a session is ready. A request, an open or an
  update starts a stopped server, so a host that gates its requests on `IsAvailable` opens its documents first.

The [consumer integration guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ConsumerIntegration.md)
owns the lifecycle, threading, and disposal contract.

## License

MIT © 2018-2026 Kewin Kupilas.
