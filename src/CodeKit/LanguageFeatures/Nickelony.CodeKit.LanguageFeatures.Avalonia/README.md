# Nickelony.CodeKit.LanguageFeatures.Avalonia

**The AvaloniaEdit binding of the `Nickelony.CodeKit` language features**: it binds the language-feature controllers
and services to an AvaloniaEdit editor, one feature per namespace, as the
[feature slices](https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesGuide.md#feature-slices)
describe.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.LanguageFeatures.Avalonia.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.LanguageFeatures.Avalonia)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

It builds on the engine-free `Nickelony.CodeKit.Editor` contracts, `Nickelony.CodeKit.LanguageFeatures`,
`Nickelony.CodeKit.LanguageFeatures.Controllers` and the `Nickelony.CodeKit.Editor.Avalonia` document and editing
helpers. It targets `net8.0` and also depends on `Avalonia.AvaloniaEdit`.

## Getting started

```powershell
dotnet add package Nickelony.CodeKit.LanguageFeatures.Avalonia --prerelease
```

A `CompletionPresenter` shows the answers in the completion popup, and a controller from
`CompletionControllerFactory` asks the provider for them. Every hook is optional. Typed letters then open the
popup on their own, and so do the trigger characters of a provider that implements `ICompletionTriggerCharacters`.
Without a `GetScopeAt` hook every offset counts as code, so a letter in a comment opens the popup too. The example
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
    new CompletionPresenterHooks { ConfigurePopup = popup => popup.CompletionList.FontSize = editor.FontSize });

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
- The controllers are hook-driven, with the host hooks grouped in dedicated hook types, and they are created and
  used on the editor's UI thread. Key gestures and popup precedence stay in the host.
- Completion and the presenter overload of `SignatureHelpControllerFactory` open on typed characters.
- A host that starts every completion request itself sets `CompletionTriggerPolicy.Manual` on
  `CompletionControllerOptions.Triggers`. One that turns typing triggers off at run time answers
  `CompletionScopeKinds.None` from `GetScopeAt`.
- Controllers accept an optional `Microsoft.Extensions.Logging.ILogger` and default to `NullLogger`; a
  provider failure inside a controller-owned pipeline is logged and reported as a not-applied result instead of
  thrown.
- The completion, hover and code-action presenters take their settings as one `presentation` argument, the
  `...PresentationOptions` record of their feature, and the signature-help presenter takes the function that builds
  its content. A presenter's look is a key of `LanguageFeaturesResourceKeys`, such as
  `CompletionPresenterPopupBackground`, which a host overrides in the resources of its application, as the
  [editor and drawn-surface keys](https://github.com/Nickelony/Toolkit/blob/main/docs/ThemingEditorKeysGuide.md) lists.
  The theme gives the hover of a completion row, `CompletionPresenterRowBackgroundHover`, no value, so the hover of the
  platform theme shows until a host defines the key.
- Semantic-token colorizing lives here, not in the base package, because it paints a language-feature payload.
  `ThemeSemanticTokenStyleResolver` styles the tokens with the semantic styles of an imported color theme.
- The controllers whose request logic names no engine type come from
  `Nickelony.CodeKit.LanguageFeatures.Controllers`. This package adds the factories that read the control and
  the presenters that show the results.
- The [language-features
  guide](https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesGuide.md) owns the
  completion popup, the typing triggers, folding, breadcrumbs, sticky scroll, code actions and thread
  affinity.

## License

MIT © 2018-2026 Kewin Kupilas.
