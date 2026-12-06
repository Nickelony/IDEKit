# Nickelony.Lsp.Lua

**A lightweight Lua language-server provider** for the [`Nickelony.Lsp`](https://github.com/Nickelony/Toolkit) family, backed by [LuaLS](https://github.com/LuaLS/lua-language-server) (`lua-language-server` executable).

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Lsp.Lua.svg)](https://www.nuget.org/packages/Nickelony.Lsp.Lua)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

Turns [LuaLS](https://github.com/LuaLS/lua-language-server) into a language-feature provider for editor-class
applications. It implements the language-service contracts from
[`Nickelony.Lsp.Provider.Abstractions`](https://github.com/Nickelony/Toolkit/blob/main/src/Lsp/Nickelony.Lsp.Provider.Abstractions/README.md)
on top of the
[`Nickelony.Lsp.Client`](https://github.com/Nickelony/Toolkit/blob/main/src/Lsp/Nickelony.Lsp.Client/README.md)
LSP client, through the language-neutral
[`Nickelony.Lsp.Provider`](https://github.com/Nickelony/Toolkit/blob/main/src/Lsp/Nickelony.Lsp.Provider/README.md)
framework. Its public surface is the profile factory and the option type; StreamJsonRpc arrives
transitively through the client.

## Getting started

```sh
dotnet add package Nickelony.Lsp.Lua --prerelease
```

```csharp
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.Lsp.Lua;
using Nickelony.Lsp.Provider;
using Nickelony.Lsp.Provider.Abstractions;
using Nickelony.Toolkit.LocalPaths;

var workspaceRoot = "/home/user/workspace";   // any absolute local path
var serverExecutablePath = "/opt/lua-language-server/bin/lua-language-server";

// Settings are optional: call `Create()` to keep the defaults, or override only what is needed.
var profile = LuaLanguageServerProfileFactory.Create(LuaLanguageServerOptions.Default with { RuntimeVersion = "LuaJIT" });

// An ILogger is an optional constructor argument.
var provider = new LanguageServerFeatureProvider(
    profile,
    workspaceRootFolderPaths: [workspaceRoot],
    serverExecutablePath: serverExecutablePath);

provider.DiagnosticsChanged += (_, eventArgs) => { /* eventArgs.DocumentUri, eventArgs.Diagnostics */ };
provider.SemanticTokensChanged += (_, eventArgs) => { /* eventArgs.DocumentUri, eventArgs.Tokens */ };

DocumentUri documentUri = DocumentUri.FromLocalPath(Path.Combine(workspaceRoot, "main.lua"));
string sourceText = "local text = 'hi'\ntext:";
provider.OpenDocument(documentUri, sourceText);

var completions = await provider.GetCompletionItemsAsync(
    new CompletionRequest(documentUri, sourceText, sourceText.Length, CompletionContext.ForCharacter(':')));

provider.UpdateDocument(documentUri, sourceText + "upper()");
provider.CloseDocument(documentUri);
provider.Dispose();
```

Every `*Async` language-feature method carries the current document text (directly or in its request record),
so a host can call it from a live buffer without first waiting for the server to receive each edit. Callbacks
may fire on background threads; marshal to the owning thread before touching thread-affine state.

## Remarks

- **The LuaLS executable is required at runtime.** Pass its path to the provider, or pass `serverExecutablePath: null` when no installation is available: the provider still constructs, reports a persistent startup failure, and every call returns its documented fallback until it is recreated with a valid path.
- **Process settings go on the profile's `Launch`.** An environment variable, an extra LuaLS argument such as
  `--logpath` or the working directory is set with
  `profile with { Launch = profile.Launch with { ArgumentList = [.. profile.Launch.ArgumentList, "--logpath=logs"] } }`,
  which keeps any argument that is already set and adds one. An `ArgumentList` of its own replaces them.
- **Documents must be on disk.** The profile serves `file` documents only. A call about a document of another
  scheme is a no-op, and a query returns its empty or `null` fallback (a `null` argument throws).
- **Untitled and purely virtual documents are not supported.** LuaLS operates on files on disk, and the profile
  keeps `DocumentSchemes` at `file` because the package has not verified the server against another scheme.
- **Two LuaLS settings are fixed, not options.** Third-party checks stay disabled because a library cannot answer interactive prompts, and completion call snippets stay enabled so snippet insert texts are consumed end to end.
- **LuaLS keeps its plugin trust check.** A workspace's `.luarc.json` can name a plugin that runs in the server, and the package never tells LuaLS to trust the client, so see the [Lua guide](https://github.com/Nickelony/Toolkit/blob/main/docs/LuaGuide.md#trust) before opening a workspace you do not trust.
- **The provider owns its client and watcher.** Capability-gated requests start the server lazily; construct
  with `LanguageServerFeatureProvider.Create(profile, ...)` to drive a client the host already owns instead, which
  then carries its own settings.

The [Lua guide](https://github.com/Nickelony/Toolkit/blob/main/docs/LuaGuide.md) owns the options, the configuration-file watching, the per-feature mapping notes, and the limitations. The [consumer integration guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ConsumerIntegration.md) owns the lifecycle, threading, document-lease, cancellation, and disposal contract.

## License

MIT © 2018-2026 Kewin Kupilas.
