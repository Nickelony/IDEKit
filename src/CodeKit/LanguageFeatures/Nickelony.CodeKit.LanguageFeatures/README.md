# Nickelony.CodeKit.LanguageFeatures

**Editor- and protocol-agnostic language-feature contracts and payload records** for editor hosts and language
tooling.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.LanguageFeatures.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.LanguageFeatures)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It depends on `Nickelony.CodeKit.Text` for snapshots, ranges, and text primitives and on `Nickelony.Toolkit.LocalPaths`
for `DocumentUri`, and targets `net8.0` with nullable
reference types. The behavior that drives these contracts in an editor lives in
`Nickelony.CodeKit.LanguageFeatures.Controllers`, and the language-server provider lifecycle lives in
`Nickelony.Lsp.Provider.Abstractions`.

## Getting started

```powershell
dotnet add package Nickelony.CodeKit.LanguageFeatures --prerelease
```

```csharp
using Nickelony.CodeKit.LanguageFeatures.Completion;

// A provider answers one request record and holds no document state.
public sealed class KeywordCompletionProvider : ICompletionProvider
{
    public Task<IReadOnlyList<CompletionItem>> GetCompletionItemsAsync(
        CompletionRequest request,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<CompletionItem> items =
        [
            new CompletionItem("local") { Kind = CompletionItemKind.Keyword },
            new CompletionItem("function") { Kind = CompletionItemKind.Keyword },
        ];

        return Task.FromResult(items);
    }
}
```

## Remarks

- **Providers are asynchronous and stateless.** Each `I{Feature}Provider` answers one request record, observes
  a cancellation token, is safe to call from any thread, and holds no document state. A feature whose results
  reach the host without a request is a source (`IDiagnosticsSource`, `ISemanticTokensSource`).
- **Every document request names its document.** A request record other than `WorkspaceSymbolRequest` carries a
  required `DocumentUri` beside the document text.
- **Requests and payloads address text by zero-based UTF-16 offsets.** `DefinitionLocation`,
  `ReferenceLocation`, `WorkspaceSymbolLocation`, and `TextEdit` are the exceptions, with zero-based line and
  character positions, and `FoldingRange` addresses whole lines; `TextLineMap` of `Nickelony.CodeKit.Text` converts
  between the families.
- **Vocabularies are closed or open by design.** Completion kinds and symbol kinds mirror the protocol's
  `CompletionItemKind` and `SymbolKind` one-to-one, except members such as `CompletionItemKind.Namespace` and
  `DocumentSymbolKind.Section` that have no protocol value. A host defines additional categories with
  `CompletionItemKind.CreateCustom` and `DocumentSymbolKind.CreateCustom`.
- **The library never rewrites snippet text on the wire.** A snippet item keeps its raw tabstop syntax.

The [language features guide](https://github.com/Nickelony/Toolkit/blob/main/docs/LanguageFeaturesGuide.md)
owns the text and vocabulary conventions and the payload shapes. The
[completion and editing payloads guide](https://github.com/Nickelony/Toolkit/blob/main/docs/LanguageFeaturesCompletionGuide.md)
owns the completion lifecycle and merge rules, and the
[per-feature notes](https://github.com/Nickelony/Toolkit/blob/main/docs/LanguageFeaturesNotesGuide.md) own the notes of each feature.

## License

MIT © 2018-2026 Kewin Kupilas.
