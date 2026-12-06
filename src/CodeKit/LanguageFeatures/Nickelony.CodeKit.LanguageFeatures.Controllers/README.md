# Nickelony.CodeKit.LanguageFeatures.Controllers

**The editor-side behavior of the language features**, independent of any editor engine. The controllers drive one editor's features, such as
hover and completion, and the providers answer from the text of a document when no language server does. The
[editor language features guide](https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesGuide.md) lists them.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.LanguageFeatures.Controllers.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.LanguageFeatures.Controllers)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The completion popup names engine types, so it ships in the binding packages as `CompletionPresenter`. It depends on
`Nickelony.CodeKit.Text`, `Nickelony.CodeKit.Editor`, `Nickelony.CodeKit.LanguageFeatures` for the contracts it
drives, `Nickelony.Toolkit.FuzzyMatching` and `Nickelony.Toolkit.QuickPick` for the quick-pick modes,
`Nickelony.Toolkit.AsyncCoordination` and `Nickelony.Toolkit.LocalPaths`, and
`Microsoft.Extensions.Logging.Abstractions` for the logger a host supplies, and targets `net8.0` with nullable
reference types.

## Getting started

```powershell
dotnet add package Nickelony.CodeKit.LanguageFeatures.Controllers --prerelease
```

```csharp
using Nickelony.CodeKit.Text;              // StringTextSnapshot
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.Toolkit.LocalPaths;        // DocumentUri

// MyCompletionProvider is the host's ICompletionProvider, as in the LanguageFeatures package readme.
var kernel = new CompletionSessionKernel();
var provider = new MyCompletionProvider();
const string documentText = "pri";

CompletionSessionDirective directive = await kernel.GetDirectiveAsync(
    DocumentUri.FromLocalPath("C:/scripts/main.lua"),
    provider,
    new StringTextSnapshot(documentText),
    documentText.Length,
    CompletionContext.Invoked,
    cancellationToken: CancellationToken.None);

if (directive.ReplacementRange is { } replacementRange && directive.Items is { Count: > 0 } items)
{
    // The host shows its window: the items filtered by the typed word, and the range the chosen item replaces.
    Console.WriteLine($"{items.Count} items replace {replacementRange}");
}
else if (directive.AllItemsFilteredOut)
{
    // The typed word filtered every candidate out; a host may dismiss a narrowed session
    // instead of keeping stale entries.
}
```

## Remarks

- **A controller whose request logic names no engine type lives here**, and so does a factory that needs only
  the `CodeEditor` contract (`CodeActionControllerFactory.Create` over a `CodeEditor`). A controller that
  reads more, such as the pointer offset, comes from a binding's factory (`HoverControllerFactory.Create` over
  a text area), and a host with another editor implements `CodeEditor` or passes its own source or delegate.
- **The completion kernel keeps no state and no cache.** Every request invokes the provider again, so
  incompleteness, caching, and retriggering are host policy.
- **A host with another editor drives completion through `CompletionController`.** It passes a delegate that
  captures the document text and the caret, and an `ICompletionPresenter` that applies the directives, and it
  forwards each typed character and the replacement of its document.
- **The controller owns the triggers, the debounce and the rule that the newest request wins.** An editor
  binding creates it with its `CompletionControllerFactory.Create`.
- **The editor modes of the quick pick live here.** `GoToLineQuickPickProvider` (`:`) moves the caret, and
  `DocumentSymbolQuickPickProvider` (`@`, `@:`) and `WorkspaceSymbolQuickPickProvider` (`#`) drive `IDocumentSymbolProvider` and
  `IWorkspaceSymbolProvider`.
- **The quick pick providers share one contract.** All three implement the provider contract of `Nickelony.Toolkit.QuickPick`, and the open editors
  mode (`OpenEditorsQuickPickProvider`, `edt `) sits in that package itself. The
  [quick pick palette guide](https://github.com/Nickelony/Toolkit/blob/main/docs/QuickPickPaletteGuide.md#quick-open-open-editors-and-go-to-line) owns their rules.
- **The library never rewrites snippet text on the wire.** `SnippetExpander.Default.Expand` models the tabstop syntax, the editor bindings indent it
  with `CompletionInsertionPlanner` and insert it through the editor's snippet, and a host with its own completion data owns navigation and undo.

The [completion and editing payloads guide](https://github.com/Nickelony/Toolkit/blob/main/docs/LanguageFeaturesCompletionGuide.md)
owns the completion lifecycle and merge rules, and the
[per-feature notes](https://github.com/Nickelony/Toolkit/blob/main/docs/LanguageFeaturesNotesGuide.md) own the notes of each feature.

## License

MIT © 2018-2026 Kewin Kupilas.
