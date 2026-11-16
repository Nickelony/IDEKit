# Nickelony.Lsp.Roslyn

**A C# and Visual Basic language-server provider** for the
[`Nickelony.Lsp`](https://github.com/Nickelony/Toolkit) family, backed by Microsoft's Roslyn language server
(`roslyn-language-server`), the LSP server that powers the C# and Visual Basic experience in editors.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Lsp.Roslyn.svg)](https://www.nuget.org/packages/Nickelony.Lsp.Roslyn)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

One profile factory, `RoslynLanguageServerProfileFactory`, configures the Provider package's
`LanguageServerFeatureProvider` for either language, which then serves the `ILanguageServerFeatureProvider` surface
of `Nickelony.Lsp`.

There is no standalone C# or Visual Basic language server: the Roslyn language server serves both languages from one
process. So the handshake and the server launch arguments are shared, and a `RoslynLanguage` (`RoslynLanguage.CSharp`
or `RoslynLanguage.VisualBasic`) selects only the document language identifier, the display name, and the source and
project file patterns the provider watches. The payload caching and the pull-diagnostics loop live in
[`Nickelony.Lsp.Provider`](https://github.com/Nickelony/Toolkit/blob/main/src/Lsp/Nickelony.Lsp.Provider/README.md).

## Getting started

```sh
dotnet add package Nickelony.Lsp.Roslyn --prerelease
```

```csharp
using Nickelony.Lsp.Provider;
using Nickelony.Lsp.Roslyn;

string workspaceRootFolderPath = "/home/user/workspace";        // any absolute local path
string serverExecutablePath = "/home/user/.dotnet/tools/roslyn-language-server";

var profile = RoslynLanguageServerProfileFactory.Create(
    RoslynLanguage.CSharp,                                   // or RoslynLanguage.VisualBasic
    new RoslynLanguageServerOptions { MaxAutoLoadProjects = 20 });

using var provider = new LanguageServerFeatureProvider(profile, [workspaceRootFolderPath], serverExecutablePath);
```

The provider launches the `roslyn-language-server` executable at `serverExecutablePath`; the [Roslyn guide](https://github.com/Nickelony/Toolkit/blob/main/docs/RoslynGuide.md#server-acquisition) owns how to install it.

## Remarks

- **A `null` executable path** constructs a provider that reports a persistent startup failure and answers every
  call with its fallback value ([acquisition](https://github.com/Nickelony/Toolkit/blob/main/docs/RoslynGuide.md#server-acquisition)).
- **The provider asks the server to load the workspace's projects** at each session start
  ([project loading](https://github.com/Nickelony/Toolkit/blob/main/docs/RoslynGuide.md#project-loading)).
- **Pass only [trusted](https://github.com/Nickelony/Toolkit/blob/main/docs/RoslynGuide.md#trust) roots.** The walk is
  bounded by default, and loading a project can run code that the folder supplies.
- **One provider serves both languages.** `RoslynLanguageServerProfileFactory.CreateForLanguages` builds a profile that opens each document
  with the language identifier of its file extension, so a mixed workspace starts one server process
  ([languages](https://github.com/Nickelony/Toolkit/blob/main/docs/RoslynGuide.md#one-provider-for-both-languages)).
- **Only `file` documents are served.** A call about an untitled or other document is a no-op or answers its fallback
  ([limitations](https://github.com/Nickelony/Toolkit/blob/main/docs/RoslynGuide.md#limitations)).
- **Completions that insert more than a word commit in full.** The profile turns the command of an override or an
  `await` completion into its edit and caret, and the editor bindings resolve the item before they commit it
  ([completions](https://github.com/Nickelony/Toolkit/blob/main/docs/RoslynGuide.md#completions)).
- **`RoslynOnTypeFormattingProvider` sends the auto-insert request.** The server lists no on-type formatting.
  It writes the documentation comment skeleton after `///` through `textDocument/_vs_onAutoInsert`, so the
  provider sends that request for the characters the server lists
  ([auto-insert](https://github.com/Nickelony/Toolkit/blob/main/docs/RoslynGuide.md#auto-insert)). A host that
  loads a Roslyn extension assembly talks to it with `SendDocumentRequestAsync`
  ([extensions](https://github.com/Nickelony/Toolkit/blob/main/docs/RoslynGuide.md#extensions)).
- **Nested and fix-all code actions are opt-in.** `RoslynLanguageServerOptions.OfferNestedAndFixAllCodeActions`
  offers "Suppress or configure issues" and the fix-all actions as submenus, which the menus of the editor bindings show
  ([code actions](https://github.com/Nickelony/Toolkit/blob/main/docs/RoslynGuide.md#nested-and-fix-all-actions)).
- **Diagnostics are pull-oriented,** and a host still observes the one `DiagnosticsUpdated` event
  ([diagnostics](https://github.com/Nickelony/Toolkit/blob/main/docs/RoslynGuide.md#diagnostics)). The server
  sends no deprecated tag for a call of an obsolete member, so `DiagnosticMappingPolicy.DeprecatedCodes` maps
  the compiler codes of those diagnostics to it.
- **A loose source file with no project** gets reduced cross-file features; add it to a project
  ([limitations](https://github.com/Nickelony/Toolkit/blob/main/docs/RoslynGuide.md#limitations)).

The [Roslyn guide](https://github.com/Nickelony/Toolkit/blob/main/docs/RoslynGuide.md) owns the server installation, the options, the launch arguments, the project loading, the settings document, the watch set, and the limitations. The [consumer integration guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ConsumerIntegration.md) owns the host-facing lifecycle, threading, and disposal contract. The [Roslyn design note](https://github.com/Nickelony/Toolkit/blob/main/docs/RoslynProviderDesign.md) owns the rationale for one provider that serves both languages and for the pull-diagnostics design.

## License

MIT © 2018-2026 Kewin Kupilas.
