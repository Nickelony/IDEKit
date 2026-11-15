# Nickelony.CodeKit.LanguageFeatures.Avalonia

**The AvaloniaEdit binding of the `Nickelony.CodeKit` language features**: it binds the language-feature controllers
and services to an AvaloniaEdit editor, one feature per namespace, as the
[feature slices](https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesGuide.md#feature-slices)
describe.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.LanguageFeatures.Avalonia.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.LanguageFeatures.Avalonia)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It builds on the dependency-free `Nickelony.CodeKit.Editor` contracts, `Nickelony.CodeKit.LanguageFeatures`,
`Nickelony.CodeKit.LanguageFeatures.Controllers` and the `Nickelony.CodeKit.Editor.Avalonia` document and editing
helpers. It targets `net8.0` and also depends on `Avalonia.AvaloniaEdit`.

## Getting started

```powershell
dotnet add package Nickelony.CodeKit.LanguageFeatures.Avalonia --prerelease
```

A `CompletionPresenter` shows the answers in the completion window, and a controller from
`CompletionControllerFactory` asks the provider for them. Every hook is optional. Typed letters then open the
window on their own, and so do the trigger characters of a provider that implements `ICompletionTriggerCharacters`.
Without a `ScopeAt` hook every offset counts as code, so a letter in a comment opens the window too. The example
sets one presenter hook and also asks at once. Its provider is the `LanguageServerFeatureProvider` that
[from an editor to a language server](https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesGuide.md#from-an-editor-to-a-language-server)
creates:

```csharp
using AvaloniaEdit;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;

var editor = new TextEditor { Text = "pri", CaretOffset = 3 };

// A LanguageServerFeatureProvider also names the trigger characters of the server.
ICompletionProvider provider = languageServerProvider;

// AvaloniaEdit hosts the completion list in a popup that carries no font of its own, so the
// list gets the editor's font instead of the window.
using var presenter = new CompletionPresenter(
    editor.TextArea,
    CompletionPresentationOptions.Default,
    new CompletionPresenterHooks { ConfigureWindow = window => window.CompletionList.FontSize = editor.FontSize });

using CompletionController completion = CompletionControllerFactory.Create(
    editor.TextArea,
    documentUri: DocumentUri.FromLocalPath("C:/scripts/main.lua"),
    provider,
    presenter);

// Call on the UI thread. The chosen item replaces the word before the caret, "pri".
bool opened = await completion.RequestAsync();
```

An Avalonia control gets its look from a theme that the host includes once:

```csharp
Uri theme = LanguageFeaturesResourceKeys.ThemeUri;
Application.Current.Styles.Add(new StyleInclude(theme) { Source = theme });
```

## Remarks

- The package needs the Avalonia and `Avalonia.AvaloniaEdit` majors that the
  [requirements](https://github.com/Nickelony/Toolkit/blob/main/README.md#requirements) name.
- The controllers are hook-driven and created and used on the editor's UI thread; host hooks are grouped
  in dedicated hook types.
- Completion and the presenter overload of `SignatureHelpControllerFactory` open on typed characters, and key
  gestures and popup precedence stay in the host.
- A host that starts every completion request itself sets `CompletionTriggerPolicy.Manual` on
  `CompletionControllerOptions.Triggers`, and one that turns typing triggers off at run time answers
  `CompletionScopes.None` from `ScopeAt`.
- Controllers accept an optional `Microsoft.Extensions.Logging.ILogger` and default to `NullLogger`; a
  provider failure inside a controller-owned pipeline is logged and reported as a not-applied result
  instead of thrown.
- A presenter that draws a window, a menu or a popup takes its settings as one `presentation` argument, the
  `...PresentationOptions` record of its feature. Its look is a key of `LanguageFeaturesResourceKeys`, such as
  `CompletionPresenterWindowBackground`, which a host overrides in the resources of its application; the
  [theming guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ThemingGuide.md) lists them.
- The completion list is a `CompletionPopup`, a popup in the overlay layer of the editor's window that never takes the
  keyboard focus from the editor, and `ConfigureWindow` hands it to the host. Its tooltip renders a Markdown
  documentation through the `BuildMarkdownContent` hook. The
  [language-features guide](https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesGuide.md#the-completion-popup)
  lists its keys and the rules that close it.
- Semantic-token colorizing lives here, not in the base package, because it paints a language-feature
  payload and would otherwise force the base package to reference `LanguageFeatures`.
- `FoldingControllerFactory` folds a document in the folding margin of the editor: it installs the editor's own
  folding manager, asks an `IFoldingRangeProvider` after each edit settles, and keeps the folds the user collapsed
  while the next answer holds them.
- `BreadcrumbsControllerFactory` shows the symbol path of the caret in a `BreadcrumbBar`, over the symbols that a
  `DocumentSymbolControllerFactory` controller of `Nickelony.CodeKit.LanguageFeatures.Controllers` keeps; each segment lists its sibling
  symbols, and picking one moves the caret.
- `StickyScrollControllerFactory` pins the header lines of the scopes that the view is inside to the top of the text view in a
  `StickyScrollStrip`, over the same symbols; it is off until a host calls it, and a click on a row scrolls to the header.
- The [language-features guide](https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesGuide.md)
  owns the [typing triggers](https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesGuide.md#typing-triggers),
  the request-coordination semantics, the completion window sizing and tooltip rules, the refresh behavior,
  code actions, and thread affinity.
- The controllers whose request logic names no engine type come from `Nickelony.CodeKit.LanguageFeatures.Controllers`;
  this package adds the factories that read the control and the presenters that show the results.

## License

MIT © 2018-2026 Kewin Kupilas.
