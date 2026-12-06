# Provider recipe

This page owns the numbered recipe for a language package, from the profile and its contract through the
disposal of the provider. The [provider authoring guide](ProviderAuthoring.md) holds the package shape, the
traps and the server constraints.

## Recipe

A language package is one factory. It returns a profile that holds the language's data and the few rules that
only code can express. The skeleton below is the whole of a profile that exposes diagnostics. The steps after
it explain each part.

```csharp
using System.Text.Json.Nodes;
using Nickelony.Lsp.Client;
using Nickelony.Lsp.Provider;

public static class MyLanguageServerProfileFactory
{
    public static LanguageServerProfile Create()
    {
        return new LanguageServerProfile
        {
            LanguageId = "mylang",
            LanguageDisplayName = "My language",
            ServerDisplayName = "My language server",

            WatchSpecifications =
            [
                new("*.mylang", IncludeSubdirectories: true),
                new(".mylangrc", IncludeSubdirectories: false),
            ],

            // Optional: DiagnosticMappingPolicy.Default maps the diagnostics when this is left out, and null exposes none.
            DiagnosticMappingPolicy = DiagnosticMappingPolicy.Default with { UnknownMessage = "Unknown My language diagnostic." },

            // A change to this file makes the provider push the settings.
            ConfigurationFileNames = [".mylangrc"],

            ClientCapabilities = LanguageServerClientCapabilitiesOptions.Default with { CodeActionKinds = ["quickfix"] },

            Launch = LanguageServerLaunchOptions.Default with { ArgumentList = ["--stdio"] },

            Hooks = new LanguageServerProfileHooks
            {
                SettingsFactory = static () => new JsonObject { ["MyLang"] = new JsonObject { ["Strict"] = true } },
                InitializationOptionsFactory = static () => null,
            },
        };
    }
}
```

A host creates the provider from the profile, the workspace roots and the server path:

```csharp
using var provider = new LanguageServerFeatureProvider(
    MyLanguageServerProfileFactory.Create(),
    [workspaceRootFolderPath],
    serverExecutablePath,
    logger: logger);
```

### 1. Profile and contract

The provider implements `ILanguageServerFeatureProvider` end to end, which includes the diagnostics and
semantic-token sources:

- The lifecycle and cached reads cover `IsAvailable`, `GetDiagnostics`, `GetSemanticTokens`.
- The payload events cover `DiagnosticsChanged`, `SemanticTokensChanged`, `CapabilitiesChanged`,
  `StartupFailed`, `WorkspaceFileWatchFailed`.
- The document lifecycle of `IDocumentSynchronizationTarget` covers `OpenDocument`, `UpdateDocument`,
  `CloseDocument`, `RenameDocument`, `MarkDocumentSaved`.
- The provider publishes the `Capabilities` snapshot (step 7).

The provider also exposes the standard LSP implementation of the feature members. Each member is handed to an
internal provider of its slice. The class is sealed, so a language shapes the features only through the
profile. Lua adds no contract additions. A feature added after publication arrives as a sibling interface of
the provider, not as a new base of `ILanguageServerFeatureProvider`, as the [evolution
rules](ArchitectureEvolutionGuide.md#evolution-after-publication) say.

A profile maps diagnostics with `DiagnosticMappingPolicy.Default` unless it sets a policy of its own. A profile
that sets `DiagnosticMappingPolicy` to `null` exposes none, and the provider drops every diagnostics payload and
sends no pull request for them. Semantic tokens need nothing from the language, because the provider decodes
and caches them.

Each request method accepts a language-feature request record and a `CancellationToken`. The record carries
the document URI (this provider serves `file` URIs), the current document text, and, for a position-scoped
feature, a document offset, plus any feature-specific state. The synchronous reads return owned snapshots.

No profile delegate runs during construction, so the provider never sees a half-initialized profile. The
identifiers, display names, watch specifications, messages and the mapping policy are data. The profile
validates its values as they are assigned and copies its lists. The provider checks each watch specification
when it is constructed. Every hook runs lazily, on whichever thread reaches it. The synchronization path reads
the language identifier of a document on demand, when it opens the document.

### 2. Client construction and handshake

The provider creates one `LanguageServerClient` per instance from the profile, and it owns that client. The
client is disposed with the provider. `LanguageServerFeatureProvider.Create(profile, roots, client)` adopts a
client that the host built itself instead. The launch settings, client capabilities and payload builders of
the profile apply only to a client that the provider creates.

- The provider normalizes the workspace roots first, so an invalid list fails before a client exists. The
  first entry is the primary root (`rootUri`). Every entry is advertised through `workspace/workspaceFolders`
  and answered by the same callback. A host changes the roots later through `IWorkspaceFolderTarget`, and the
  `SessionStartNotificationsFactory` of a profile gets the roots as they stand at each start.
- A null, empty or whitespace server executable path yields no client. The provider then reports a persistent
  `StartupFailed` with the `ClientUnavailableFailureMessage` of the profile. `StdioLanguageServerTransport` itself
  throws for such a path: `ArgumentNullException` for null, and `ArgumentException` otherwise.
- The profile maps onto the client as follows:
  - `Launch` configures the `StdioLanguageServerTransport` that the provider creates over the executable path:
    the arguments, the working directory, the environment variables and the child-process guard.
  - `ClientCapabilities` feeds the client capabilities through `LanguageServerClientCapabilitiesBuilder`.
  - `ResponsivenessProbe` is the `ResponsivenessProbe` of the client, `ResponsivenessProbe.UnknownRequest` unless the
    profile sets another request, and `null` sends none. A server that answers the probe still gets the graceful
    shutdown when the provider marks its connection unresponsive.
  - `Hooks.SettingsFactory` is the `SettingsFactory` of the client, a `Func<JsonNode>` that returns the
    settings document. The client caches it for `workspace/configuration` answers, pushes it through
    `workspace/didChangeConfiguration` at startup, and pushes it again when the provider calls
    `PushSettingsAsync`.
  - `Hooks.InitializationOptionsFactory` is the `InitializationOptionsFactory` of the client.
  - `Hooks.SessionStartNotificationsFactory`, when set, is the `SessionStartNotificationsFactory` of the
    client. It also receives a token that is canceled when the start is canceled, so a hook that walks the
    disk observes the cancellation.
  - `Hooks.ClientCodeActionsFactory`, when set, receives each code action whose server command the server does
    not execute, as a `ClientCodeActionCommand`, and returns the `ClientCodeAction` entries to offer in its place: a
    submenu through `Children`, or an action that resolves through its own request (`ResolveMethod` and
    `ResolveParameters`). Without the hook, the provider omits such an action.
  - `Hooks.ClientCompletionEditFactory`, when set, receives the command of a completion item whose command the
    server does not execute, as a `ClientCompletionCommand`. It returns the `ClientCompletionEdit` that the
    item commits in place of its own edit. Without the hook, the provider drops such a command.
- `LanguageServerFeatureProviderOptions` carries the `InitializeRequestTimeout`, `ShutdownRequestTimeout` and
  `DisposeWaitTimeout` budgets of the client that the provider creates, with the client's defaults.
- The `logger` goes to the client, so its connection and server-message diagnostics reach the host's logger.
- Declare the capability delta as a `LanguageServerClientCapabilitiesOptions.Default with { ... }` value.
  Build the settings document, and any initialization options that depend on the session options, in dedicated
  builders, so tests can pin them. Lua uses `LuaLanguageServerProfileFactory.ClientCapabilities` and
  `SettingsBuilder`, and Roslyn uses `InitializationOptionsBuilder`.
  `LanguageServerClientCapabilitiesBuilder.Build` builds the neutral capability baseline from that value, and
  reads `ApplyResourceOperations` and `ConfirmAnnotatedEdits` from the `LanguageServerFeatureProviderOptions` it is given.
- Spell the settings document's member names exactly as the server expects them. The client applies no naming
  policy to a `JsonNode`, so a section such as LuaLS's `Lua` keeps its casing.

The hooks may run on background connection threads, so keep them thread-safe, non-blocking and cheap.

### 3. Lazy startup and recovery

The provider never starts the server from the constructor. It starts on demand, at the first request, the
first document open or update, or the first workspace-change forwarding. Every start goes through one
serialized startup path with these behaviors:

- A fast path applies to an already healthy client.
- A startup lock makes concurrent callers share one recovery flow.
- An `OpenDocument` call that lands inside a startup or restart-replay window is retried while that flow
  settles, up to a bounded number of retries. When the connection keeps failing, the call sends nothing.
- The record keeps its open lease for a later restart replay only when the open was committed locally. The
  provider commits locally only while the client is down, because only a start that finds the client down
  takes the replay snapshot.
- The provider skips that commit while a start holds the startup lock, while the client is ready, while it is
  `Starting` or `Failed`, or while an interrupted replay is pending. The open is then retried as the previous
  bullet describes.
- An update skipped this way is dropped, and the next update carries the content.
- Consecutive-failure counting uses the startup failure limit from `LanguageServerFeatureProviderOptions`. A
  start that the client reports as not ready counts, and so does an unexpected startup exception.
- Once the latch engages, the reported failed state holds until `RestartServerAsync` clears the count or the
  provider is recreated. A later connection fault does not downgrade it.

The profile supplies the failure messages: `TransientStartupFailureMessage`, `PersistentStartupFailureMessage`,
`ClientUnavailableFailureMessage` and `RestartLimitReachedFailureMessage`. The first three are never `null`: they
default to sentences built from `ServerDisplayName` and `LanguageDisplayName`, and `null` selects the default. The
fourth is `null` by default, which selects the sentence of the provider that names the restart limit. A blank value
is refused, and no message suppresses a report, because the provider raises `StartupFailed` for every failure
and the message only words it. A language package sets one only when its wording differs, and the Lua and Roslyn
packages set none. The host, not the package, tunes the failure
limit through `LanguageServerFeatureProviderOptions.MaxConsecutiveStartupFailures`. The host also tunes the
cap on the restarts of a server that starts and dies again, through `MaxServerRestarts` and
`ServerRestartWindow`.

### 4. Document synchronization

The provider maps the document lifecycle onto `textDocument/didOpen`, `textDocument/didChange`,
`textDocument/didClose` and `textDocument/didSave`. It drives them through the framework's internal
`DocumentOperationScheduler`, which serializes the operations of each document, coalesces latest updates, and
runs exclusive operations on one or two document paths, as a rename does. The framework's document tracker
works beside it.

A profile supplies these values for the synchronization:

- `LanguageId` is the `didOpen` language identifier (Lua sends `"lua"`, C# `"csharp"`, Visual Basic `"vb"`).
  `LanguageIdsByExtension` overrides it for the extensions that it names.
- `DiagnosticMappingPolicy` holds the mapping rules for diagnostics, `DiagnosticMappingPolicy.Default` unless the
  profile sets its own. The provider parses and caches both a push `textDocument/publishDiagnostics` notification and
  a pull `textDocument/diagnostic` report with this one policy. A pull-only language therefore supplies at most the
  policy. A profile that sets `null` drops every diagnostics payload, sends no pull request for them and exposes no
  diagnostics.

After an open or change synchronization, the provider refreshes the semantic tokens and, for a pull-capable
server, pulls diagnostics. A request that carries newer text refreshes after the change that it sends, because
the host's update with the same text then has nothing to send. The request's temporary open of a document that
the host did not open refreshes nothing.

The host's open takes the first open lease of a document that the server already holds with the same text,
such as one that a request mirrored. That open sends nothing, but it still refreshes, because the host shows
the document for the first time. A change that the negotiated synchronization mode cannot express skips the
send and the refresh, because the server's copy still describes the previous content.

The open and the close follow the `openClose` option of `textDocumentSync` alone. A server that asked for
neither gets neither, and its requests still carry the document's URI. An open that is not sent still starts
the refresh. The change follows the negotiated `TextDocumentSyncKind` alone, as it does in
vscode-languageclient. A server that asked for changes without the open therefore gets changes for a document
that it was never told about.

A server that advertises no `textDocumentSync` asked for neither, because the specification's default is
`None`. A capability snapshot that states nothing, such as a host's test double, gets both the open and the
close.

An open, a restart replay and a rename start their refresh at once. A change holds it until
`LanguageServerFeatureProviderOptions.RefreshDebounceDelay` passes without a later change. A burst of edits
therefore starts one request per feature, and the `didChange` notifications themselves never wait. The
[debouncer](ProviderRequestsInternals.md#documentrefreshdebouncer) owns the rules.

A host that saves calls `WillSaveDocumentAsync` of `IWillSaveTarget` before it writes the file. The call
synchronizes the text that is about to be written. It sends `textDocument/willSave` to a server that asked for
it, and `textDocument/willSaveWaitUntil` to a server that answers it. The call returns the server's edit as a
`WorkspaceEdit` for the host to apply first. The wait is bounded by
`LanguageServerFeatureProviderOptions.WillSaveWaitUntilTimeout`, and a late answer is dropped, so a stalled
server delays a save by at most that bound.

A host that creates, renames or deletes a file calls `RunFileOperationAsync` of `IFileOperationTarget` around
its own work. The call asks the server for its edit first (`workspace/willCreateFiles`, `willRenameFiles` or
`willDeleteFiles`). It hands the edit to the host's apply delegate, runs the operation, and then tells the
server (`didCreateFiles`, `didRenameFiles` or `didDeleteFiles`). The server states by glob which files it
wants to hear about, so the provider sends only the files that its filters select. It sends nothing when no
file is left or when the server is not ready. A rename is selected by its old URI. The call throws before the
operation runs for a `null` file, a rename entry without a new URI (`ArgumentException`), a kind that is not defined
(`ArgumentOutOfRangeException`), and a token that is canceled while the server is asked
(`OperationCanceledException`). A host that wants the steps apart calls `WillRunFileOperationAsync` and
`DidRunFileOperationAsync` itself.

A host reports a written file with `MarkDocumentSaved`. The provider sends `textDocument/didSave` only when the
server asked for it through the `save` option of `textDocumentSync`. The notification carries the tracked text
when the option asks for the text, and it goes out only for a document that the server holds open. The save
changes no text, so it starts no refresh and does not move the deadline of a held one.

The provider's code-action request sends the cached diagnostics as the context for the requested range, so a
profile with a policy gets the server's quick fixes. A profile without one sends an empty context, and a
server that derives its quick fixes from that context offers none.

The provider caches semantic tokens against the tracked document version. A set that arrives after the host
published newer text is stored when the host gave a version for the text that the server computed it for. The
stored set states that version, so the editor can carry it through the typing since. A set for a text without
a host version, and a set older than the stored one, are rejected.

A server that answers `textDocument/semanticTokens/full/delta` is asked for the edits to the token stream that
it last sent. An edit of a large document therefore costs the changed part of the stream, and not the whole of
it. A server that answers no deltas, a restart, and a delta whose edits do not fit the stored stream all fall
back to a full request.

A host that colors only what a reader sees calls `RequestSemanticTokensForRangeAsync` of
`ISemanticTokensRangeTarget` with the `TextRange` of the visible part. The range tokens arrive through the same
`SemanticTokensChanged` event, stamped with the version that they were computed for. The refresh of the whole
document that follows replaces them. A range result never replaces the tokens of a full or delta result for
the same or a newer version, and a range request for a text whose full or delta result is held sends nothing.
The version is the host's version, as the [language-features decorations
guide](EditorLanguageFeaturesDecorationsGuide.md#semantic-tokens) describes.

The provider chooses the change payload from the negotiated `TextDocumentSyncKind`: incremental when the
server accepts it, full otherwise. Request-driven synchronization never triggers refreshes. A synchronization
send that fails degrades to the documented request fallback.

> [!WARNING]
> A server that accepts neither mode fails loudly under the default client configuration. Under a client that does not require synchronization, a change that cannot be expressed is skipped with a warning, and the next session re-establishes the full content.

### 5. Workspace watching

The provider mirrors external workspace changes to the server with the [file-watching
engine](FileWatchingGuide.md):

- The provider keeps one watch supervisor per root: a watcher, a snapshot tracker, recovery state and a
  failure latch. A failure is contained to its root, so the failure message can name the root.
- The provider uses a shared internal workspace-change forwarder. It buffers recoverable gaps and replays them
  once the server is ready again.
- Forwarding is ownership-based when roots nest. A path is normally forwarded only by the scope whose root is
  its longest prefix, so overlapping watchers produce one notification. A root whose own watcher is inactive
  stays covered by the delivering watcher.
- Snapshot reconciliation after watcher recovery drops the changes that cannot be replayed unambiguously,
  rather than approximating them.

The profile supplies:

- `WatchSpecifications` supplies the file patterns to watch. Lua watches `*.lua` recursively, plus `.luarc.*`
  in the workspace root. C# watches `*.cs` and `*.csproj`. Visual Basic watches `*.vb` and `*.vbproj`. All of
  them are recursive, and the Roslyn factory composes in the shared solution, project-asset, build-properties,
  build-targets, build-packages and global-json patterns.
  - Each pattern follows the `FileWatchSpecification` contract: a file-name filter without directory
    separators, and the platform's file-name casing behavior.
  - An empty list disables watching. A language package whose server watches files itself can opt out without
    faking a pattern. The client then leaves `workspace.didChangeWatchedFiles` out of its capabilities, so a
    server does not register watchers that no change would reach.
- `ConfigurationFileNames` names the files that configure the server. A change to one of them triggers a
  settings push before the watched-files notification is forwarded. The provider calls
  `ILanguageServerClient.PushSettingsAsync`, and the client sends the document that its `SettingsFactory`
  returns, the same document that answers `workspace/configuration`. A file name matches anywhere in the
  workspace, under the file case rule of the provider's `IdentityPolicy`, which is the rule the watchers
  apply. A name does not watch a file, so the watch specifications must select it as well.
- `Hooks.IsConfigurationPath` is the predicate for a configuration rule that a file name cannot state. It
  triggers the same push, and it runs only for a path that no name selects.
- A language whose settings do not come from a workspace file names no file and keeps the default hook. Roslyn
  is such a language for C# and Visual Basic. Its options drive the settings, while a watched build-file
  change is still forwarded, so the server reloads the affected projects.

The framework creates each root's watcher itself, with one `FileSystemWatcher` per `IncludeSubdirectories`
value. The [file watching guide](FileWatchingGuide.md#the-watcher) describes the machinery. A watcher that
fails to start is classified as a startup failure. It is reported once per root through
`WorkspaceFileWatchFailed`, until a watcher starts again, instead of escaping request APIs.

A root folder that does not exist is reported once with the code `FileWatchRootUnavailable`, whether it is
missing at start or deleted later. The provider starts its watcher again every `MissingRootRetryInterval`. A
recovery that cannot forward the changes it missed, even after its retries, is reported the same way with the
code `FileWatchReconciliationFailed`. The host then knows that the server's view of that root may be stale.

### 6. Feature slices

Every feature already has its slice in the framework. An internal provider, such as `HoverProvider`, sends the
standard request, and a static parser beside it converts the response. That parser is a
`{Feature}ResponseParser`, or the shared `WorkspaceEditParser`, `DiagnosticsParser` or `SemanticTokensDecoder`
for the features that return those shapes. The provider is sealed and the request pipeline is internal, so a
language package gets the features as they are.

A language package sends a request that only its server defines, such as a vendor extension about a document,
through `SendDocumentRequestAsync`, which `LanguageServerFeatureProvider` implements for `IDocumentRequestTarget`, so a
package takes the interface and a test hands it a fake. The member takes a
`DocumentRequest<TResult>`. It holds the document, the method, a delegate that builds the parameters, a
delegate that parses the JSON result, and the fallback value:

```csharp
var request = new DocumentRequest<int?>(
    documentUri,
    documentText,
    "mylang/countStatements",
    buildParameters: (document, _) => new { textDocument = new { uri = document.DocumentUri.ToString() } },
    parseResponse: (result, _) => result.GetProperty("count").GetInt32(),
    fallbackValue: null
)
{
    SupportsRequest = capabilities => capabilities.ExecuteCommandNames.Contains("mylang/countStatements"),
};

int? count = await provider.SendDocumentRequestAsync(request, cancellationToken);
```

The request runs through the pipeline of the built-in requests. It starts a stopped server, runs the
capability gate before it synchronizes the document, waits its turn on the document's lane, and runs under the
request timeout and the restart policy. The answer is the fallback value when the gate declines, the server
rejects the request, the connection fails, or the result is JSON `null`. The request is sent as a repeatable read:
each attempt has the request timeout, and a connection boundary earns one resend, so `DocumentRequest<TResult>` is
not for a request that changes server state, because a second send could repeat the change. A delegate that throws
propagates its exception, because the language package wrote it. A request about a position sets `Offset`, which
clamps to the document text instead of throwing. `buildParameters` then receives that position, counted the way the
server counts lines, together with the `RequestedDocument`. The `LineMap` of that document converts the positions of
the result to offsets.

A standard feature that the framework lacks is added to the framework as a slice of the same shape:

1. A protocol payload family under `Nickelony.Lsp.Protocol`, when the wire shape is not already modeled.
  Converters are tolerant by policy. Malformed elements are skipped with a warning, missing optional pieces
  degrade instead of failing the whole response, and open protocol numerics, such as kinds and severities,
  stay representable for the provider to map.
2. A static `{Feature}ResponseParser` that maps payloads to the shared `CodeKit` models, unless a shared
  parser already maps the response shape. Convert protocol ranges through the document line map. Never
  approximate a malformed edit: a range that cannot be mapped is dropped, not turned into a deletion.
3. An internal `{Feature}Provider` that implements the feature's language-feature contract. It builds a
  `DocumentRequestDescriptor` with the capability gate and a `ServerRequest` that calls the typed request
  method of `LanguageServerClientExtensions`. It sends the descriptor through `IDocumentRequestPipeline`, and
  it maps the response with the parser. A request-to-wire mapping of one statement stays inline. A longer
  mapping is a static `{Feature}ContextConversion` beside the response parser, as
  `CompletionContextConversion` is, so the provider reads as a descriptor, a send and a parse.
4. The aggregate member. The feature contract lives in `Nickelony.CodeKit.LanguageFeatures`, and
  `ILanguageServerFeatureProvider` inherits it. The sealed `LanguageServerFeatureProvider` therefore gains the
  public member in `LanguageServerFeatureProvider.Features.cs`, which calls the internal provider.
5. The composition. `ProviderComposition` creates the internal provider over the request pipeline and exposes
  it, as it does `HoverProvider`.
6. The baselines. Each new public member goes into the `PublicAPI.Unshipped.txt` of its package.

The pipeline accepts a reference-type or value-type `TResponse`. It classifies the outcome from the request
rather than from the response value, so a value-type response needs no null check. A reference-type payload
that arrives as JSON null returns the fallback instead of reaching the parser.

### 7. Capability flags

The provider reads the negotiated server capabilities once per decision, from the client's
`NegotiatedCapabilities` snapshot. The flags of one decision therefore never mix two connection generations.
The provider publishes the flags that a host decides on as one `Capabilities` snapshot
(`LanguageServerFeatureProviderCapabilities`). The snapshot reads as `None` while the provider is not
available, and `CapabilitiesChanged` announces each change to it.

The pipeline gates each request at dispatch time, with the client flag (the request descriptor's
`SupportsRequest` gate). A gate that fails returns the feature's documented empty or fallback value, and a
`null` gate leaves the request ungated. A descriptor whose `GetUnsupportedValue` is set creates the result for a
connected server that fails the gate, in place of the fallback value. Prepare rename uses it. A server that
supports rename without `prepareProvider` cannot vet a position, so the provider answers the identifier at the
offset. A `null` answer from a server that does advertise the flag stays "not renameable".

The snapshot carries one `Supports...` flag for each feature that a host can offer or hide, so a host consults
availability before it shows the feature. Some requests are gated on the flag: references, selection ranges,
document highlights, document links, inlay hints, inline completions, code lenses, document colors, linked
editing, inline values, the call and type hierarchy, rename, range and on-type formatting, type definition,
and declaration and implementation. Others always go out, such as hover, definition and signature help, so a
host can skip one that the server cannot answer. A request that is not gated must still degrade through the
fallback when the server rejects it.

For an ungated request, a flag gates presentation and never the request. The provider attempts a call whose
flag is `false`, and the call returns its documented fallback. For a gated request, the provider sends
nothing, and the call returns its fallback.

### 8. Callbacks and disposal

The provider owns the admission discipline and the disposal sequence. Registration ignores a handler that is
added after admission closes. Raises run the handlers serially, check admission again before each one, and
isolate a throwing handler. The isolated handler is logged, and the later subscribers still run.
Fire-and-forget work runs under a background observer, so a fault is logged instead of surfacing as an
unobserved task exception.

Disposal drops the refreshes that the debounce holds, so no timer outlives the provider. It then cancels the
disposal token, which closes callback admission and stops every collaborator from admitting work. It drops the
event subscribers and unsubscribes from the client. It disposes the workspace coordinator (the watchers and
the forwarding buffer), cancels the pending latest updates and the semantic-token and diagnostics requests in
flight, and disposes the client. Disposal is idempotent.

The language package adds nothing to that sequence. Lua and Roslyn need no teardown of their own, because the
provider removes the refresh-notification subscriptions and cancels the in-flight token and diagnostics
requests in its own disposal path.

A step of that sequence that throws is logged at warning level, and it does not stop the steps after it. A
callback registered on the disposal token that throws is logged without ending the cancellation. The client is
therefore always disposed after the provider has stopped listening to it.
