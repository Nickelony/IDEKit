# Provider recipe

This page is the numbered recipe for a language package, from the profile and its contract through the disposal of the provider; the [provider authoring guide](ProviderAuthoring.md) holds the package shape, the traps and the server constraints.

## Recipe

A language package is one factory: it returns a profile that holds the language's data and the few rules that
only code can express. The skeleton below is the whole of a profile that exposes diagnostics; the steps after it
explain each part.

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

            // Optional: a mapping policy turns diagnostics on.
            DiagnosticMappingPolicy = DiagnosticMappingPolicy.Default with { UnknownMessage = "Unknown My language diagnostic." },

            // A change to this file makes the provider push the settings.
            ConfigurationFileNames = [".mylangrc"],

            ClientCapabilities = LanguageServerClientCapabilitiesOptions.Default with { CodeActionKinds = ["quickfix"] },

            Launch = LanguageServerLaunchOptions.Default with { ServerArguments = ["--stdio"] },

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
- The payload events cover `DiagnosticsUpdated`, `SemanticTokensUpdated`, `CapabilitiesChanged`,
  `StartupFailed`, `WorkspaceFileWatchFailed`.
- The document lifecycle of `IDocumentSynchronizationTarget` covers `OpenDocument`, `UpdateDocument`, `CloseDocument`,
  `RenameDocument`, `SaveDocument`.
- The provider publishes the `Capabilities` snapshot (step 7).

It also exposes the standard LSP implementation of the feature members, each handed to an internal provider of
its slice. The class is sealed, so a language shapes the features only through the profile (Lua adds no contract
additions). A feature added after publication arrives as a sibling interface of the provider and not as a new base
of `ILanguageServerFeatureProvider`, as the [evolution rules](ArchitectureEvolutionGuide.md#evolution-after-publication)
say.

Diagnostics are optional: a profile that supplies no `DiagnosticMappingPolicy` exposes none, and the provider
drops every diagnostics payload. Semantic tokens need nothing from the language; the provider decodes and caches
them.

Each request method accepts a language-feature request record and a `CancellationToken`. The record carries
the document URI (this provider serves `file` URIs), the current document text, and, for a
position-scoped feature, a document offset, plus any feature-specific state. The synchronous reads return
owned snapshots.

No profile delegate runs during construction, so the provider never sees a half-initialized profile: the
identifiers, display names, watch specifications, messages and the mapping policy are data. The profile
validates its values as they are assigned and copies its lists, and the provider checks each watch specification
when it is constructed. Every hook runs lazily, on whichever thread reaches it. The synchronization path reads the
language identifier of a document on demand, when it opens the document.

### 2. Client construction and handshake

The provider creates one `LanguageServerClient` per instance from the profile and owns it (the client is
disposed with the provider). `LanguageServerFeatureProvider.Create(profile, roots, client)` adopts a client that
the host built itself instead; the launch settings, client capabilities and payload builders of the profile
apply only to a client that the provider creates.

- The provider normalizes the workspace roots first, so an invalid list fails before a client exists. The
  first entry is the primary root (`rootUri`); every entry is advertised through `workspace/workspaceFolders`
  and answered by the same callback. A host changes the roots later through `IWorkspaceFolderTarget`, and the
  `SessionStartNotificationsFactory` of a profile gets the roots as they stand at each start.
- A null, empty or whitespace server executable path yields no client, and the provider reports a persistent
  `StartupFailed` with the `MissingClientFailureMessage` of the profile. `StdioLanguageServerTransport` itself
  throws for such a path (`ArgumentNullException` for null, `ArgumentException` otherwise).
- The profile maps onto the client as follows:
  - `Launch` configures the `StdioLanguageServerTransport` that the provider creates over the executable path: the
    arguments, the working directory, the environment variables and the child-process guard.
  - `ClientCapabilities` feeds the client capabilities through `LanguageServerClientCapabilitiesBuilder`.
  - `ResponsivenessProbe`, when set, is the `ResponsivenessProbe` of the client, so a server that answers the
    probe still gets the graceful shutdown when the provider marks its connection unresponsive.
  - `Hooks.SettingsFactory` is the `SettingsFactory` of the client (a `Func<JsonNode>` that returns the settings
    document). The client caches it for `workspace/configuration` answers, pushes it through
    `workspace/didChangeConfiguration` at startup, and pushes it again when the provider calls `PushSettingsAsync`.
  - `Hooks.InitializationOptionsFactory` is the `InitializationOptionsFactory` of the client.
  - `Hooks.SessionStartNotificationsFactory`, when set, is the `SessionStartNotificationsFactory` of the client, which
    also receives a token that is canceled when the start is canceled, so a hook that walks the disk observes it.
  - `Hooks.ClientCodeActionsFactory`, when set, receives each code action of a response whose command the server
    does not execute, as a `ClientCodeCommand`, and returns the `ClientCodeAction` entries to offer in its place: a
    submenu through `Children`, or an action that resolves through a request of its own (`ResolveMethod` and
    `ResolveParameters`). Without it, the provider omits such an action.
  - `Hooks.ClientCompletionEditFactory`, when set, receives the command of a completion item whose command the server
    does not execute, as a `ClientCompletionCommand`, and returns the `ClientCompletionEdit` that the item commits in
    place of its own edit. Without it, the provider drops such a command.
- A host that needs the `InitializeRequestTimeout`/`ShutdownRequestTimeout`/`DisposeWaitTimeout` budgets builds the
  client itself.
- The `logger` goes to the client, so its connection and server-message diagnostics reach the host's logger.
- Declare the capability delta as a `LanguageServerClientCapabilitiesOptions.Default with { ... }` value. Build
  the settings document, and any initialization options that depend on the session options, in dedicated
  builders, so tests can pin them (Lua: `LuaLanguageServerProfileFactory.ClientCapabilities` and `SettingsBuilder`;
  Roslyn: `InitializationOptionsBuilder`). `LanguageServerClientCapabilitiesBuilder.Build` builds the neutral
  capability baseline from that value.
- Spell the settings document's member names exactly as the server expects them: the client applies no naming
  policy to a `JsonNode`, so a section such as LuaLS's `Lua` keeps its casing.

The hooks may run on background connection threads: keep them thread-safe, non-blocking, and cheap.

### 3. Lazy startup and recovery

The provider never starts the server from the constructor; it starts on demand (first request, first document
open/update, first workspace-change forwarding) through one serialized startup path with these behaviors:

- A fast path applies to an already-healthy client.
- A startup lock makes concurrent callers share one recovery flow.
- An `OpenDocument` call that lands inside a startup or restart-replay window is retried while that flow
  settles, up to a bounded number of retries. When the connection keeps failing, the call sends nothing.
- The record keeps its open lease for a later restart replay only when the open was committed locally. The
  provider commits locally only while the client is down, because only a start that finds it down takes the
  replay snapshot.
- The provider skips that commit while a start holds the startup lock, while the client is ready, while it is
  `Starting` or `Failed`, or while an interrupted replay is pending, and the open is retried as the previous bullet
  describes.
- An update skipped this way is dropped, and the next update carries the content.
- Consecutive-failure counting uses the hard failure threshold from `LanguageServerFeatureProviderOptions`,
  where a start that the client reports as not ready and an unexpected startup exception both count.
- Once the latch engages, the reported failed state holds until `RestartServerAsync` clears the count or the provider is
  recreated, and a later connection fault does not downgrade it.

The profile supplies the failure messages: `TransientStartupFailureMessage`, `PersistentStartupFailureMessage`
and `MissingClientFailureMessage`. They default to sentences built from `ServerDisplayName` and
`LanguageDisplayName`, and a blank value suppresses that report. A language package sets one only when its
wording differs, and the Lua and Roslyn packages set none. The report of a server that was restarted too often has
a message of its own, which these members do not change. The host, not the package, tunes the failure threshold
through `LanguageServerFeatureProviderOptions.HardStartupFailureThreshold`, and the cap on the restarts of a server
that starts and dies again through `MaxServerRestarts` and `ServerRestartWindow`.

### 4. Document synchronization

The provider maps the document lifecycle onto `textDocument/didOpen`, `textDocument/didChange`,
`textDocument/didClose`, and `textDocument/didSave`, driven through the framework's internal `DocumentOperationScheduler`
(per-document serialization, latest-update coalescing, and exclusive operations on one or two document
paths, as a rename uses) and the framework's document tracker.

A profile supplies these values for it:

- `LanguageId` is the `didOpen` language identifier (Lua sends `"lua"`, C# `"csharp"`, Visual Basic `"vb"`), and
  `LanguageIdsByExtension` overrides it for the extensions it names.
- `DiagnosticMappingPolicy` holds the mapping rules that turn diagnostics on. The provider parses and caches
  both a push `textDocument/publishDiagnostics` notification and a pull `textDocument/diagnostic` report with
  this one policy, so a pull-only language supplies only the policy. A profile that supplies none drops every
  diagnostics payload and exposes no diagnostics.

After an open or change synchronization, the provider refreshes the semantic tokens and, for a pull-capable
server, pulls diagnostics. A request that carries newer text refreshes after the change it sends, because the
host's update with the same text then has nothing to send, and the request's temporary open of a document the
host did not open refreshes nothing. The host's open that takes the first open lease of a document the server
already holds with the same text, such as one a request mirrored, sends nothing and still refreshes, because the
host shows the document for the first time. A change that the negotiated synchronization mode cannot express
skips the send and the refresh, because the server's copy still describes the previous content.

The open and the close follow the `openClose` option of `textDocumentSync` alone. A server that asked for neither
gets neither, and its requests still carry the document's URI; an open that is not sent still starts the refresh.
The change follows the negotiated `TextDocumentSyncKind` alone, as it does in vscode-languageclient, so a server that
asked for changes without the open gets changes for a document it was never told about.

A server that advertises no `textDocumentSync` asked for neither, because the specification's default is `None`. A
capability snapshot that states nothing, such as a host's test double, gets both the open and the close.

An open, a restart replay and a rename start their refresh at once. A change holds it until
`LanguageServerFeatureProviderOptions.RefreshDebounceDelay` passes without a later change, so a burst of edits
starts one request per feature, and the `didChange` notifications themselves never wait. The
[debouncer](ProviderRequestsInternals.md#documentrefreshdebouncer) owns the rules.

A host that saves calls `WillSaveDocumentAsync` of `IWillSaveTarget` before it writes the file. The call synchronizes the text
that is about to be written, sends `textDocument/willSave` to a server that asked for it, and sends
`textDocument/willSaveWaitUntil` to a server that answers it. It returns the server's edit as a `WorkspaceEdit` for the host to
apply first. The wait is bounded by `LanguageServerFeatureProviderOptions.WillSaveWaitUntilTimeout`, and a late answer is
dropped, so a stalled server delays a save by at most that bound.

A host that creates, renames or deletes a file calls `RunFileOperationAsync` of `IFileOperationTarget` around its own work. The
call asks the server for its edit first (`workspace/willCreateFiles`, `willRenameFiles` or `willDeleteFiles`), hands the edit to
the host's apply delegate, runs the operation, and then tells the server (`didCreateFiles`, `didRenameFiles` or `didDeleteFiles`).
The server states by glob which files it wants to hear about, so the provider sends only the files its filters select, and nothing
when none is left or the server is not ready. A rename is selected by its old URI. A host that wants the steps apart calls
`WillRunFileOperationAsync` and `DidRunFileOperationAsync` itself.

A host reports a written file with `SaveDocument`. The provider sends `textDocument/didSave` only when the server asked
for it through the `save` option of `textDocumentSync`, with the tracked text when the option asks for the text, and
only for a document the server holds open. The save changes no text, so it starts no refresh and does not move the
deadline of a held one.

The provider's code-action request sends the cached diagnostics as the context for the requested range, so a
profile with a policy gets the server's quick fixes. A profile without one sends an empty context, and a
server that derives its quick fixes from that context offers none.

The provider caches semantic tokens against the tracked document version. A set that arrives after the host published
newer text is stored when the host gave a version for the text the server computed it for, and it states that version, so
the editor can carry it through the typing since; a set for a text without a host version and a set older than the stored
one are rejected. A server that answers `textDocument/semanticTokens/full/delta` is asked for the edits to the token stream
it last sent, so an edit of a large document costs the changed part of the stream and not the whole of it; a server that
answers no deltas, a restart, and a delta whose edits do not fit the stored stream all fall back to a full request. A host
that colors only what a reader sees calls `RequestSemanticTokensForRangeAsync` of `ISemanticTokenRangeTarget` with the
offsets of the visible part: the range tokens arrive through the same `SemanticTokensUpdated` event, stamped with the version
they were computed for, and the refresh of the whole document that follows replaces them. A range result never replaces the
tokens of a full or delta result for the same or a newer version, and a range request for a text whose full or delta result is
held sends nothing. The version is the host's version, as the
[editor language features guide](EditorLanguageFeaturesDecorationsGuide.md#semantic-tokens) describes.

The provider chooses the change payload from the negotiated `TextDocumentSyncKind` (incremental when
accepted, full otherwise), keeps request-driven synchronization from triggering refreshes, and
degrades to the documented request fallback when a synchronization send fails.

A server that accepts neither mode fails loudly under the default client configuration; under a
client that does not require synchronization, a change that cannot be expressed is skipped with a
warning while the next session re-establishes the full content.

### 5. Workspace watching

The provider mirrors external workspace changes to the server with the [file-watching engine](FileWatchingGuide.md):

- The provider keeps one watch supervisor per root (watcher, snapshot tracker, recovery state, failure latch), so
  a failure is contained to its root and the failure message can name it.
- The provider uses a shared internal workspace-change forwarder that buffers recoverable gaps and replays them
  once the server is ready again.
- Forwarding is ownership-based when roots nest: a path is normally forwarded only by the scope whose root is
  its longest prefix, so overlapping watchers produce one notification, and a root whose own watcher is
  inactive stays covered by the delivering watcher.
- Snapshot reconciliation after watcher recovery drops changes that cannot be replayed unambiguously rather
  than approximating them.

The profile supplies:

- `WatchSpecifications` supplies the file patterns to watch (Lua: `*.lua` recursively
  plus `.luarc.*` in the workspace root; C#: `*.cs` and `*.csproj`; Visual Basic: `*.vb` and `*.vbproj`, all
  recursively, with the shared solution, project-asset, build-properties, build-targets, build-packages, and
  global-json patterns composed in by the Roslyn factory).
  - Each pattern follows the `FileWatchSpecification` contract, a file-name filter without
    directory separators, and the platform's file-name casing behavior.
  - An empty list disables watching, so a language package whose server watches files itself can opt out
    without faking a pattern. The client then leaves `workspace.didChangeWatchedFiles` out of its capabilities, so a
    server does not register watchers that no change would reach.
- `ConfigurationFileNames` names the files that configure the server. A change to one triggers a settings push
  before the watched-files notification is forwarded: the provider calls `ILanguageServerClient.PushSettingsAsync`,
  and the client sends the document its `SettingsFactory` returns, the same one that answers
  `workspace/configuration`. A file name matches anywhere in the workspace, under the file case rule of the
  provider's `DocumentIdentity`, which is the rule the watchers apply. A name does not watch a file, so the
  watch specifications must select it as well.
- `Hooks.IsConfigurationPath` is the predicate for a configuration rule that a file name cannot state, and it
  triggers the same push. It runs only for a path that no name selects.
- A language whose settings do not come from a workspace file names no file and keeps the default hook (Roslyn,
  for C# and Visual Basic: its options drive the settings, while a watched build-file change is still forwarded
  so the server reloads the affected projects).

The framework creates each root's watcher itself, with one `FileSystemWatcher` per `IncludeSubdirectories` value; the
[file watching guide](FileWatchingGuide.md#the-watcher) describes the machinery. A watcher that fails to start
is classified as a startup failure and reported once per root through `WorkspaceFileWatchFailed`, until a
watcher starts again, instead of escaping request APIs. A root folder that does not exist, whether it is missing at
start or deleted later, is reported once with the code `FileWatchRootUnavailable`, and the provider starts its watcher
again every `MissingRootRetryInterval`. A recovery that cannot forward the changes it missed after its retries is
reported the same way, with the code `FileWatchReconciliationFailed`, so the host knows the server's view of that
root may be stale.

### 6. Feature slices

Every feature already has its slice in the framework: an internal provider such as
`HoverProvider` sends the standard request, and a static parser beside it converts the response:
a `{Feature}ResponseParser`, or the shared `WorkspaceEditParser`, `DiagnosticsParser` or
`SemanticTokensDecoder` for the features that return those shapes. The provider is sealed and the request
pipeline is internal, so a language package gets the features as they are.

A language package sends a request that only its server defines, such as a vendor extension about a document, through
`LanguageServerFeatureProvider.SendDocumentRequestAsync`. The member takes a `DocumentRequest<TResult>`, which holds the
document, the method, a delegate that builds the parameters, a delegate that parses the JSON result and the fallback value:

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
    SupportsRequest = capabilities => capabilities.ExecuteCommands.Contains("mylang/countStatements"),
};

int? count = await provider.SendDocumentRequestAsync(request, cancellationToken);
```

The request runs through the pipeline of the built-in requests: it starts a stopped server, runs the capability gate before
it synchronizes the document, waits its turn on the document's lane, and runs under the request timeout and the restart
policy. The answer is the fallback value when the gate declines, the server rejects the request, the connection fails or
the result is JSON `null`. A delegate that throws propagates its exception, because the language package wrote it. A
request about a position sets `Offset`, and `buildParameters` receives that position counted the way the server counts
lines, together with the `RequestedDocument` whose `LineMap` converts the positions of the result to offsets.

A standard feature the framework lacks is added to the framework as a slice of the same shape:

1. A protocol payload family under `Nickelony.Lsp.Protocol` when the wire
   shape is not already modeled. Converters are tolerant by policy: malformed elements are
   skipped with a warning, missing optional pieces degrade instead of failing the whole
   response, and open protocol numerics (kinds, severities) stay representable for the provider
   to map.
2. A static `{Feature}ResponseParser` that maps payloads to the shared `CodeKit` models, unless a shared parser
   already maps the response shape. Convert protocol ranges through the document line map; never approximate a
   malformed edit (a range that cannot be mapped is dropped, not turned into a deletion).
3. An internal `{Feature}Provider` that implements the feature's language-feature contract:
   build a `DocumentRequestDescriptor` (the capability gate and a `ServerRequest` that calls the typed request
   method of `LanguageServerClientExtensions`), send it through
   `IDocumentRequestPipeline`, and map the response with the parser. The provider exposes it as a public
   member that guards its arguments and passes the call on. A request-to-wire mapping of one statement stays inline.
   A longer one is a static `{Feature}ContextConversion` beside the response parser, as `CompletionContextConversion`
   is, so the provider reads as a descriptor, a send and a parse.
4. The aggregate member. The feature contract lives in `Nickelony.CodeKit.LanguageFeatures` and
   `ILanguageServerFeatureProvider` inherits it, so the sealed `LanguageServerFeatureProvider` gains the public member
   in `LanguageServerFeatureProvider.Features.cs`, which calls the internal provider.
5. The composition. `ProviderComposition` creates the internal provider over the request pipeline and exposes it, as it
   does `HoverProvider`.
6. The baselines. Each new public member goes into the `PublicAPI.Unshipped.txt` of its package.

The pipeline accepts a reference-type or value-type `TResponse`. It classifies the outcome from the
request rather than the response value, so a value-type response needs no null check. A reference-type
payload that arrives as JSON null returns the fallback instead of reaching the parser.

### 7. Capability flags

The provider reads the negotiated server capabilities once per decision, from the client's
`NegotiatedCapabilities` snapshot, so the flags of one decision never mix two connection generations. The
provider publishes the flags a host decides on as one `Capabilities` snapshot
(`LanguageServerFeatureProviderCapabilities`), which reads as `None` while the provider is not available and
which `CapabilitiesChanged` announces. The pipeline gates each request at dispatch time with the client flag
(the request descriptor's `SupportsRequest` gate) and returns the feature's documented empty/fallback value
when the gate fails; a `null` gate leaves the request ungated. A descriptor whose `UnsupportedValue` is set creates
the result for a connected server that fails the gate, in place of the fallback value. Prepare rename uses it: a
server that supports rename without `prepareProvider` cannot vet a position, so the provider answers the identifier
at the offset, and a `null` answer from a server that does advertise it stays "not renameable".

The snapshot carries one `Supports...` flag for each feature a host can offer or hide, so a host consults
availability before it shows the feature. Some requests are gated on the flag, such as references, selection ranges,
document highlights, document links, inlay hints, inline completions, code lenses, document colors, linked editing, inline values, the call and type hierarchy, rename, range and on-type formatting, type
definition, declaration and implementation, and others always go out, such as hover, definition and signature help, so a host can
skip one the server cannot answer. A request that is not gated must still degrade through the fallback when the server
rejects it. For an ungated
request a flag gates presentation and never the request: the provider attempts a call whose flag is `false`, and the
call returns its documented fallback. For a gated one the provider sends nothing, and the call returns its fallback.

### 8. Callbacks and disposal

The provider owns the admission discipline and the disposal sequence. Registration ignores a handler added after
admission closes. Raises run the handlers serially, check admission again before each one, and isolate a
throwing handler (logged; later subscribers still run). Fire-and-forget work runs under a background observer,
so a fault is logged instead of surfacing as an unobserved task exception.

Disposal drops the refreshes that the debounce holds, so no timer outlives the provider. It then cancels the
disposal token, which closes callback admission and stops every collaborator from admitting work, drops the
event subscribers, unsubscribes from the client, disposes the workspace
coordinator (watchers and forwarding buffer), cancels queued document work, and disposes the client,
idempotently. The language package adds nothing to it: Lua and Roslyn need no teardown of their own, because
the provider removes the refresh-notification subscriptions and cancels the in-flight token and diagnostics
requests in its own disposal path.

A step of that sequence that throws is logged at warning level and does not stop the steps after it, and a callback
registered on the disposal token that throws is logged without ending the cancellation, so the client is always
disposed after the provider stopped listening to it.

