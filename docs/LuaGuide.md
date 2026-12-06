# Lua guide

This guide is the host-facing reference for `Nickelony.Lsp.Lua`, the LuaLS-backed provider of the
`Nickelony.Lsp` family. It owns the LuaLS executable requirement, the provider options, the
configuration-file watching, the per-feature mapping notes, and the limitations.

The lifecycle, threading, document-lease, and disposal contract is provider-neutral and lives in the
[consumer integration guide](ConsumerIntegration.md); the provider implementation model is in the
[provider authoring guide](ProviderAuthoring.md). A running host is
[`SampleLanguageServers`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/LanguageServers/SampleLanguageServers.cs).

## Position

`Nickelony.Lsp.Lua` turns [LuaLS](https://github.com/LuaLS/lua-language-server)
(`lua-language-server`) into a language-feature provider for editor-class applications. It implements the
language-service contracts from `Nickelony.Lsp.Provider.Abstractions` on top of the
`Nickelony.Lsp.Client` LSP client, through the language-neutral `Nickelony.Lsp.Provider`
framework.

Its public surface is the profile factory (`LuaLanguageServerProfileFactory`) and the option type
(`LuaLanguageServerOptions`). The host passes the profile to `LanguageServerFeatureProvider`.

## The LuaLS executable

The provider launches the `lua-language-server` executable the host passes to its constructor. Install the
binary from the [LuaLS releases page](https://github.com/LuaLS/lua-language-server/releases) and pass its path.

A `null` or whitespace-only `serverExecutablePath` is valid when no installation is available: the provider
still constructs, its first call reports a persistent startup failure, and every call returns its documented
fallback value until the provider is recreated with a valid path.

`LanguageServerFeatureProvider.Create` drives a client the host already owns instead of launching a server; ownership of the
supplied `ILanguageServerClient` transfers to the provider. The options below apply only to a client the provider
launches itself, so a host-supplied client carries the settings it was built with.

## Options

`LuaLanguageServerOptions` overrides the LuaLS settings payload for a workspace, and each member documents its
default and the setting it writes. A host starts from `LuaLanguageServerOptions.Default` and overrides only the members
it needs, or omits `options` entirely to keep the defaults.

Two LuaLS settings are fixed: `workspace.checkThirdParty` is always `Disable` (a library cannot answer LuaLS's
prompts), and `completion.callSnippet` is always `Replace` (the provider consumes snippet insert texts end to
end). Neither is a member of `LuaLanguageServerOptions`. Both live in the settings document that the profile's
`SettingsFactory` builds, so a host that needs another value replaces the profile's `SettingsFactory` hook.

### Trust

A workspace can make LuaLS run code: the `runtime.plugin` setting of its `.luarc.json` names a Lua file that the server
loads as a plugin, with the rights of the user. The package sends the initialization option `trustByClient` as `false`,
so LuaLS decides itself. It loads a plugin only when the `trusted` file in its log folder lists the path, or when the
user answers its `window/showMessageRequest` question with yes, and then it records the path in that file.

Without a `ShowMessageRequestAsync` hook the provider answers that the user chose no action, so a plugin that the server has
not recorded does not run. A host that sets the hook decides for its user, so it shows the question and does not
answer yes by itself. A host-supplied client sends the initialization options it was built with.

## Library folders and `.luarc.json`

Additional library folders can be declared through `AdditionalLibraryFolders` (workspace-relative paths are
resolved by LuaLS against the workspace folder) or through the workspace's own `.luarc.json` as
`workspace.library`. The provider watches the configuration file and sends `workspace/didChangeConfiguration` when it
changes, so a folder that appears later is picked up automatically.

Only the `.json` and `.jsonc` extensions are accepted, so a sidecar such as `.luarc.json.bak` or an editor backup
like `.luarc.json~` does not trigger a reload.

## Feature notes

- **Completion** carries a protocol-faithful kind mapping, the protocol `sortText`/`preselect` fields,
  `Priority` ordering hints that agree with the protocol `sortText` order, and `completionItem/resolve` support.
  - Snippet insert texts (`insertTextFormat: 2`) pass through with their raw placeholder syntax and the shared
    `CompletionInsertTextFormat` marker, and the editor bindings insert them at commit, selecting the first
    placeholder so Tab steps to the next ([snippet commits](EditorLanguageFeaturesCompletionGuide.md#snippet-commits)).
  - The server's list is projected unchanged: duplicate entries stay visible in response order, each carrying its own
    resolve round trip.
- **Diagnostics** are per document, with their server messages (a blank message becomes
  `Unknown Lua diagnostic.`) and the protocol `source`/`code` attribution preserved, delivered through
  `DiagnosticsChanged` and cached for on-demand reads. The
  [provider guide](ProviderGuide.md#feature-behavior) owns the severity fallback.
- **Hover** carries rich markdown content.
- **Navigation** covers go-to-definition and find-references.
- **Document symbols** map the hierarchical outline tree (names, kinds, full and selection ranges, nested
  children) onto the shared offset-based `DocumentSymbol` model.
  - The client advertises `hierarchicalDocumentSymbolSupport`, so LuaLS normally answers with the hierarchical form;
    the flat `SymbolInformation` fallback is still handled.
  - Symbols are best-effort: a server that does not advertise the capability yields no answer (`null`) without a request, so
    a host keeps the outline on show.
- **Folding ranges** come from `textDocument/foldingRange`, and the client advertises `lineFoldingOnly`, so each range
  names lines only.
  - LuaLS ends the range of a block on the line before its closing `end`, so a folded function keeps `end` visible.
- **Workspace symbols** come from the flat `workspace/symbol` answer, which carries a range for each symbol, so
  LuaLS advertises no `workspaceSymbol/resolve`.
  - LuaLS lists a global function twice and answers an empty query with every symbol of the workspace.
  - LuaLS answers `null` to a query of several words, so the quick pick sends it the first word only.
- **Code actions** map quick fixes and refactorings for a document range into `CodeAction` values with their
  workspace edits or their commands, and the [request context](ProviderGuide.md#feature-behavior) keeps LuaLS's
  diagnostic quick fixes reachable.
  - LuaLS lists its commands in `executeCommandProvider`, so a command action stays, and the host runs it through
    `ICodeActionCommandRunner` after it applied the action's edit.
  - Most commands answer by asking the client to apply an edit (`lua.removeSpace`, `lua.solve`, `lua.autoRequire`,
    `lua.jsonToLua`), which reaches the host through `LanguageServerFeatureProviderHooks.ApplyWorkspaceEditAsync`.
  - `lua.setConfig` ("Mark as defined global", "Disable diagnostics in the workspace") writes `.luarc.json` itself,
    which the configuration-file watcher then reports.
- **Rename** returns the server's edits as a `WorkspaceEdit`.
- **Formatting** sends the request's formatting options and returns the server's text edits as a
  `WorkspaceEdit`.
- **Signature help** supplies parameter info for function calls.
- **Semantic tokens** are shared `SemanticToken` values decoded from the server's full token stream and
  announced through `SemanticTokensChanged`, with `GetSemanticTokens` as the pull-side read of the same cache.
  - A refresh runs after a successful open, once a run of edits settles, and whenever LuaLS requests one; a failed
    refresh keeps the last cached tokens.
  - The option `LanguageServerFeatureProviderOptions.RefreshDebounceDelay` sets how long a run of edits must stay
    quiet.
  - The client implements full requests only and advertises no delta support, so every server is asked for full
    payloads.
- **Workspace coordination** tracks open documents, watches every configured workspace root for external changes,
  and re-opens tracked documents when the server restarts.

## Limitations

- **Diagnostics are push-only.** They arrive through `textDocument/publishDiagnostics`; LuaLS never serves a pull
  request, so the framework's pull-diagnostics loop is unused here.
  - Diagnostics for a document that was never synchronized are dropped because there is no content to map server
    ranges against.
  - A payload that omits the protocol version is mapped against the content tracked at publish time.
- **Definition resolves the first target a server returns.** A response that offers several targets surfaces only
  its first usable entry, because the shared definition model carries one location.
- **Positions are fixed to UTF-16 code units**; the client does not negotiate another position encoding.
- **Dynamic registration is opt-in**: the client advertises `dynamicRegistration = false` and ignores
  `client/registerCapability` and `client/unregisterCapability` requests unless the host sets
  `LanguageServerFeatureProviderOptions.HonorDynamicRegistration` (see the
  [client guide](ClientGuide.md#dynamic-registration)).
- **Semantic tokens cached for a document reflect the version they were decoded for** and can be briefly stale
  while a newer refresh is in flight; `SemanticTokensChanged` announces each new set.
- **Each workspace root gets its own watcher**; a watcher failure is contained to that root and reported through
  `WorkspaceFileWatchFailed`.
- **Configuration watching covers `.luarc.json`/`.luarc.jsonc` files in each workspace root only.** A custom
  configuration file supplied through LuaLS's `--configpath` flag is not watched.
- **The provider constructor takes the profile, the workspace roots, the executable path, the host hooks, the
  provider options and a logger; `LuaLanguageServerOptions` goes to the profile factory.**
  - A process setting, such as an environment variable, an extra argument or the working directory, goes on the
    profile's `Launch` (`profile with { Launch = profile.Launch with { ... } }`).
  - The client timeouts need a host-built `LanguageServerClient` passed to `Create`.
  - The client the provider creates reports its connection and server-message diagnostics to the provider's logger.
- **The profile keeps the default probe, `ResponsivenessProbe.UnknownRequest`**, because LuaLS has no
  request that only answers. When requests keep timing out, the provider restarts the server, and a LuaLS that
  answers the probe gets the graceful shutdown while one that does not is terminated.
- **Workspace folders change through the provider**: `AddWorkspaceFolderAsync` and `RemoveWorkspaceFolderAsync` send
  `workspace/didChangeWorkspaceFolders` to a server that asked for it, and report a `WorkspaceFolderChangeOutcome`:
  `Applied`, `Unchanged` for a folder the workspace already held or did not hold, `Unavailable` for a provider without
  a server, and `Canceled` for a token that ended the wait. A path that is blank or relative throws an
  `ArgumentException` whatever the state of the provider, before the outcome is decided.
- **A rename edit that contains resource operations** (file create, rename, or delete) reaches only a host that sets
  `LanguageServerFeatureProviderOptions.ApplyResourceOperations`, as `CreateFile`, `RenameFile` and `DeleteFile`
  steps beside the text edits. For any other host the edit is dropped whole instead of being applied partially, and
  the result is `RenameOutcome.FileOperationsWithheld`.
- **Documents must be on disk.** The Lua profile keeps `DocumentSchemes` at `file`, so a call about an untitled or
  purely virtual document is a no-op or answers its fallback: LuaLS operates on files on disk, and the package
  has not verified it against another scheme. The rule for member calls is in the
  [consumer integration guide](ConsumerIntegration.md).
