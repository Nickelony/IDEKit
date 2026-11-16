# LanguageServer client guide

`Nickelony.Lsp.Client` hosts a language server process and runs LSP JSON-RPC over it, as the protocol client
of the `Nickelony.Lsp` family. This guide is its host-facing reference: it owns the transport seam,
capability negotiation, the protocol wire-shape conventions, and the client's limitations.

The lifecycle, threading, restart, failure-classification, and disposal contract is in the [consumer
integration guide](ConsumerIntegration.md). The machinery behind those contracts is in the [client internals
guide](ClientInternals.md). A host that wants editor-facing language features consumes a
provider package such as
[`Nickelony.Lsp.Lua`](https://www.nuget.org/packages/Nickelony.Lsp.Lua) instead.

## Position

The package handles everything below the editor-facing contracts: hosting the server process, the `initialize`
handshake, capability negotiation, JSON-RPC requests and notifications, and the document-synchronization
payload machinery. It references no editor or IDE package, so a protocol-only host takes only the references that the
[dependency diagram](https://github.com/Nickelony/Toolkit/blob/main/README.md#dependency-diagram) lists for
`Lsp.Client`.

The client takes the local-path rules of `LocalPath` from `Nickelony.Toolkit.LocalPaths`, which references
nothing, and its `FileUriConversion` converts between those paths and file URIs. `TryGetPath` returns `false`
instead of throwing for a URI whose path the rules reject, and for a file URI with a remote authority
(`file://server/share/a.lua`) unless the call passes `FileUriAuthorityPolicy.AllowRemote`, because a UNC path can make
Windows authenticate to the machine a server named. A host whose workspace sits on a network share opts back in with
that policy, and the empty and `localhost` authorities are local under either one.

The stateful provider machinery - tracked documents, the operation scheduler, workspace watching, response
mapping, and semantic-token decoding - lives in `Nickelony.Lsp.Provider`.

## The transport seam

A transport opens the channel between the client and one server: it launches or reaches the server and returns
the connection whose streams the protocol runs over.

The client takes its transport as a constructor argument and asks it for a new connection on every session
start. `StdioLanguageServerTransport` launches an executable as a child process and runs the protocol over its
standard streams. Its `LanguageServerLaunchOptions` hold the launch settings: the arguments, the working
directory (the executable's directory unless set), the environment variables, and the child-process lifetime
guard.

The guard is an `IChildProcessLifetimeGuard` of `Nickelony.Toolkit.Subprocess` that `ChildProcessLifetimeGuardFactory`
returns once per connect. On Windows the default joins the child to a shared kill-on-close job object and every other
platform uses a no-op, so a host that owns a container or job of its own supplies a factory that binds the child to it.
A host on Linux or macOS returns `PlatformChildProcessGuard.WithWatchdog`, whose watchdog ends the server about a second
after the host is gone.
A guard reports a failure to bind in its `ChildProcessBindResult`, and the transport logs it at the debug level and
keeps the connection.

`TcpLanguageServerTransport` runs the protocol over a TCP socket. It comes in two forms:

- `Attach(port)` connects to a server that already listens. It tries once, because a refusal then means nothing listens.
- `Launch(serverExecutablePath, port, launch)` starts the server with the same `LanguageServerLaunchOptions` as the stdio
  transport and connects once it listens. The arguments in `launch` name the port, because the transport knows no
  command line of a server. It retries a refused connection until the server listens, exits, or `ListenTimeout` of
  `TcpLanguageServerTransportOptions` passes, which ends the start with a `TimeoutException`.

`TcpLanguageServerTransportOptions.Host` defaults to the IPv4 loopback address. A server the transport starts is watched,
read for standard error and ended like a stdio server, and the transport discards its standard output, because the protocol
does not run over it. An attached server has no process, so the end of the stream ends the connection, and teardown sends
`shutdown` and `exit` and closes the socket without ending a process the transport did not start.

Supply a custom `ILanguageServerTransport` to reach a server over another channel, for example one the host already
spawned, a local socket other than TCP, or an in-memory pair; such a client names no executable at all.

A transport receives a `LanguageServerConnectRequest`, which carries the client's logger, and returns an
`ILanguageServerConnection` (the read and write streams plus the optional server process). What to connect to
belongs to the transport. The client adopts the connection for the session, watches the process for an
unexpected exit, reads its standard error, runs the graceful `shutdown`/`exit` sequence on teardown, and
disposes the connection after it. The transport owns everything it created until it returns the connection, so
a failed or canceled `ConnectAsync` must release it itself.

`TryMarkConnectionUnhealthy`, paired with the `ConnectionUnavailable` event, is the generation-safe way for a host
to invalidate a connection it observed failing.

`TryMarkConnectionUnresponsive` invalidates the same way and also records that the server stopped answering. The
restart that follows skips the `shutdown` request, the `exit` notification and their waits, and terminates the process
at once, so a hung server does not hold every caller queued behind the restart for the whole
`ShutdownRequestTimeout`. A host that cannot tell a hung server from a slow one sets
`LanguageServerClientOptions.ResponsivenessProbe`, a request that its server answers at once: the restart sends the
probe first, and a server that answers it within the probe's timeout still gets the graceful sequence. The
provider marks a connection unresponsive after consecutive request timeouts, and a profile supplies the probe through
`LanguageServerProfile.ResponsivenessProbe`. The probe, the `initialize`, `shutdown` and `exit` waits and the
age of the requests in the hang report run on `LanguageServerClientOptions.TimeProvider`, so a test with a fake clock
lets a timeout elapse without waiting; the disposal budget of the whole client runs on the system clock.

These terms name the parts of that picture:

- A **transport** opens a connection: `ILanguageServerTransport`, `StdioLanguageServerTransport` and `TcpLanguageServerTransport` are transports.
- A **connection** is the live link of one session: the streams and the optional server process that one
  `ConnectAsync` call returned. Its **connection generation** numbers it from `1` upward, and a host passes the
  generation it observed to `TryMarkConnectionUnhealthy`, so a late call cannot invalidate a newer session.

```csharp
var stdio = new StdioLanguageServerTransport(
    serverExecutablePath,
    LanguageServerLaunchOptions.Default with { ServerArguments = ["--stdio"] });

await using var client = new LanguageServerClient([workspaceRootFolderPath], stdio);

// A custom transport: ConnectAsync returns the ILanguageServerConnection of a server the host already runs.
await using var attached = new LanguageServerClient([workspaceRootFolderPath], new MyExistingProcessTransport());
```

The client's startup-failure log names the transport through its `ToString`, which for the stdio transport
includes the executable path and for the TCP transport the address.

## Capability negotiation

After `initialize` completes, the client publishes one immutable capability snapshot,
[`NegotiatedServerCapabilities`](https://github.com/Nickelony/Toolkit/blob/main/src/Lsp/Nickelony.Lsp.Client/NegotiatedServerCapabilities.cs),
through `ILanguageServerClient.NegotiatedCapabilities`. It carries:

- `TextDocumentSyncKind`, `SemanticTokenTypes`, and `SemanticTokenModifiers`.
- `SupportsDidOpenClose`, which reads the `openClose` option of `textDocumentSync`:
  - It is `false` when the server asked for no `textDocument/didOpen` and `didClose`. That includes an options object
    that leaves the member out, the number `0`, and a server that advertises no `textDocumentSync`, because the
    specification's default is `None` and vscode-languageclient registers neither notification then either.
  - It is `null` only for a snapshot that states nothing, which is `NegotiatedServerCapabilities.None` and a snapshot
    that a host or a test double builds without setting the member, and the provider sends both then.
- `SupportsDidSave` and `DidSaveIncludesText`, which read the `save` option of `textDocumentSync`: the server asks for
  `textDocument/didSave` with `true` or an options object, and for the saved text with `includeText`. A
  `textDocumentSync` that is the number `1` or `2` asks for `didSave` without the text, as vscode-languageclient reads
  it, and the number `0` asks for none of the notifications.
- A `Supports*` flag per negotiated request, documented on the snapshot type with the request it covers.

The snapshot reads `NegotiatedServerCapabilities.None` until initialization completes and after the active connection is
detached or becomes unavailable. `IsReady` and `ConnectionGeneration` stay separate members of the client, because
they describe the session rather than the server. Two snapshots compare equal when every member matches and each list
holds the same strings in the same order, so the snapshots of two sessions that negotiated the same capabilities are
equal.

The rules for reading the snapshot are in the
[consumer integration guide](ConsumerIntegration.md#using-the-client-directly).

The `initialize` payload is normalized to the capabilities the client services:

- `dynamicRegistration` is forced to `false` on every declared `workspace`/`textDocument` capability, except
  where the client [honors dynamic registration](#dynamic-registration).
- `workspace.applyEdit` and `window.workDoneProgress` follow the [host hooks](#host-hooks): each is `true` when its
  hook is set, and forced to `false` when the hook is unset and the host advertises it.
- `general.positionEncodings` is pinned to UTF-16.
- `multilineTokenSupport` and `overlappingTokenSupport` are forced to `false` when advertised.

A `ClientCapabilitiesFactory` that returns `null` yields an empty capabilities object, and a payload that does not
serialize to a JSON object is replaced by an empty one with a logged warning.

`Locale` and `ClientInfo` of `LanguageServerClientOptions` fill the `locale` and `clientInfo` members of `initialize`,
and the wire omits each when it is unset. `InitializeParametersFactory` receives the workspace roots and the built
parameters, and returns the parameters to send. A `with` expression changes a modeled member, such as setting
`ProcessId` to `null` for a server that runs behind a container or a remote host and cannot see the client's process,
and the `ExtensionData` dictionary adds a member of the specification that no property names. The client normalizes the
capabilities object that the factory returns, whether the factory replaced it or edited it in place.

## Dynamic registration

`LanguageServerClientOptions.HonorDynamicRegistration` makes the client merge what a server registers with
`client/registerCapability` into `NegotiatedCapabilities`, and drop it again on `client/unregisterCapability`. The
option defaults to `false`; `Nickelony.Lsp.Provider` sets it from `LanguageServerFeatureProviderOptions`.

- **A registration publishes a new snapshot.** The snapshot is immutable and fenced by the connection generation, so a
  reader holds a consistent set while the client swaps in the next one, and a registration from a superseded
  connection changes nothing.
- **Registrations end with the connection.** A restarted server registers again, and the first snapshot of the new
  connection holds only what its `initialize` response stated.
- **The client advertises `dynamicRegistration` only for what it merges.** `HonoredDynamicCapability` lists those
  capabilities, and each one is advertised only where the host's capabilities declare it. The client forwards no file
  change, so a host that wants watchers registered declares `workspace.didChangeWatchedFiles` and sends the changes
  itself; the provider's capability builder declares it, with `relativePatternSupport`, because the provider does.
- **A registration of another method is logged and ignored.** So is one without an identifier or a method.
- **The document selector of a registration is not applied.** The provider sends a request only for a document of its
  own language.
- **The registrations of one method combine.** A server that registers a method once for each language gets the union
  of the trigger characters and the OR of the flags, and the later registration decides the rest. The legend of the
  semantic tokens is the exception, because token data indexes into one legend, so the later legend stands. A
  capability the server also stated at `initialize` counts as the first registration, so a registration adds to it and
  its unregistration restores it. A request that repeats an identifier keeps the last registration of it.
- **A registration of a pull-diagnostic source or of the semantic-token provider raises the matching refresh event**,
  so the host asks for the new source at once.
- **`NegotiatedCapabilitiesChanged` follows every change.** A registration or an unregistration that changed the
  snapshot raises it once the change is published, and a handler reads `NegotiatedCapabilities` for the set that
  stands then. A new connection raises nothing for what its `initialize` response states.
- **`DiagnosticIdentifiers` lists the pull sources.** It holds the identifier of `diagnosticProvider` and of each
  `textDocument/diagnostic` registration, and a `null` entry names a source that states none. The provider pulls each
  source with its `identifier` and threads a result id per source.
- **`FileWatchers` lists the registered watchers.** Each entry keeps the glob pattern, the base of a relative
  pattern and the file events the watcher wants. The provider forwards a change only when a watcher matches its path and
  kind, and forwards every change while the server registered none. It also watches the folders that a watcher names
  beyond its profile's own watching, and stops again when the registration goes.

## Workspace folders

`ILanguageServerClient.WorkspaceFolders` holds the folders as one immutable snapshot with a version, and
`AddWorkspaceFolderAsync` and `RemoveWorkspaceFolderAsync` change it at run time. Each folder is named after the last
segment of its path unless `LanguageServerClientOptions.WorkspaceFolderName` names it, which a host uses to show a server the
name of a project; a blank name falls back to the path.

- **A change publishes a new snapshot.** The version starts at `0` and grows by one for every folder that joins or
  leaves. A call for a folder the client already holds, or does not hold, returns `false` and changes nothing.
- **The event comes before the notification.** `WorkspaceFoldersChanged` runs synchronously after the change applied, so
  a handler that follows the folders, as the provider's file watching does, has started no later than the server learns
  of the change.
- **The server hears of a change only if it asked.** A ready connection to a server whose `workspace.workspaceFolders`
  capability sets `changeNotifications` receives `workspace/didChangeWorkspaceFolders`; any other connection receives
  nothing.
- **A restart advertises the folders as they stand.** The `initialize` request and the answer to
  `workspace/workspaceFolders` read the current snapshot, so a server that restarts never sees a folder that left.
- **A change made during the handshake reaches the server.** The handshake sends the folders that joined or left after
  the `initialize` request was built, before it publishes readiness.
- **Changes take turns.** One gate orders the changes and the notifications they cause, so the server hears of two
  changes in the order they applied.
- **A failed notification keeps the change.** A connection that fails while the notification goes out leaves the
  folders as they are, because the next session carries them.

## Protocol wire shapes

Every LSP DTO and its `JsonConverter` lives in the `Nickelony.Lsp.Protocol` package, one folder per feature, in
the `Nickelony.Lsp.Protocol` namespace. A host that drives a provider imports
`Nickelony.Lsp.Client` only; protocol-level code, such as a custom request sent through
`SendRequestAsync`, imports the wire namespace as well.

The wire model is the contract between the client and the provider framework, and it is a package of its own,
so code that reads or writes the same messages takes it without taking the client. The converters are
internal: `LspSerialization` is the one public entry point, and it builds the serializer options that read and
write the messages. The server capabilities and the initialize response that the handshake reads are internal
to `Nickelony.Lsp.Client`, because no host receives them: a host reads the negotiated result through
`NegotiatedServerCapabilities`, and a new option of a feature never changes a public type. The conventions:

- A wire type takes the specification's name as its stem and one suffix:
  - `<Feature>Params` names the parameters of a request or notification.
  - `<Feature>Response` names what a request returns when no other structure carries it.
  - `...Capability` names the value of a `ServerCapabilities` member, an internal type of the client.
  - `...Payload` names any other structure, including a part of a capability (`SemanticTokensLegendPayload`) and a
    structure that a request returns and another structure also carries.
- Every enum, the identifier structures (`TextDocumentIdentifier`) and the specification's root names
  (`ServerCapabilities`, `WorkspaceFolder`) keep the bare specification name. In the suffixed names,
  `Reference` is the find-references request (`ReferenceParams`), not a .NET reference.
- A name the specification gives too generically to read alone takes its slice: `CapabilityRegistrationParams`
  for `RegistrationParams` and `WorkspaceConfigurationParams` for `ConfigurationParams`. `WindowMessageParams`
  serves `window/showMessage` and `window/logMessage`, which share one structure, and a capability record takes
  the name of the `ServerCapabilities` member that advertises it (`CompletionProviderCapability`).
- The references and formatting results are not a `<Feature>Response`: they are bare arrays of
  `LocationPayload` and `TextEditPayload`.
- A result that another structure carries too is a `...Payload`, not a `...Response`:
  - `DocumentDiagnosticReportPayload` is also the type of the `RelatedDocuments` entries of a report.
  - `SignatureHelpPayload` is also the embedded `activeSignatureHelp` of `SignatureHelpContextPayload`, the `context`
    of `SignatureHelpParams`.
  - `WorkspaceEditPayload` is also the `edit` of a code action and of `ApplyWorkspaceEditParams`.
- A wire type's shape follows what the type must guarantee:
  - A `readonly record struct` is the default for requests, params, positions, ranges, identifiers, and flat
    payloads. `default` is a harmless empty value there, so a member the specification requires stays nullable
    and a missing one does not fail a whole response.
  - A `sealed record` is a type that a struct could not keep honest. `default` would skip a validated or non-null
    member (`DefinitionTargetPayload`, `SymbolLocationPayload`, `MarkupContentPayload`), a non-null collection
    the constructor copies (`WorkspaceDocumentChangePayload`), or state beyond the members
    (`PublishDiagnosticsParams.IsDegraded`).
  - A payload with many members, most of them optional, is a `sealed record` as well (`CompletionItemPayload`,
    `DiagnosticPayload`, `CodeActionPayload`, `DocumentSymbolPayload`), and so is a response root whose `null`
    result the client reports as a failure instead of reading it as an empty value.
  - A `readonly record struct` whose every member is nullable by design may copy its collections in its
    constructor, because `default` (every member `null`) is the valid empty value: `WorkspaceEditPayload`.
  - A `sealed class` is a response root that a converter builds around a list or a few optional members
    (`CompletionResponse`, `DefinitionResponse`, `HoverResponse`).
  - A union is an `abstract record` with one `sealed record` per case (`CompletionTextEditPayload`).
- A required member that a type validates is validated in its initializer and in its constructor, so a
  `with` expression cannot bypass the check.
- The DTOs and converters are maintained by hand against the LSP specification, because no protocol package
  supplies this subset without an unwanted dependency.
- No type here references a shared editor model; a new bridge between an LSP payload and an editor payload
  belongs to `Nickelony.Lsp.Provider`.
- The semantic-token wire shapes are wire-only: the raw `int[]` stream and the tolerant response payload live in
  the `SemanticTokens` folder of `Nickelony.Lsp.Protocol`, and the decoded offset-based `SemanticToken` model lives in
  `Nickelony.CodeKit.LanguageFeatures`.
- `MarkupContentPayload` types every markup member, and a markup payload always writes back as `MarkupContent`.
  - A documentation member reads the protocol's `string | MarkupContent`, where a bare string is plain text.
  - `HoverResponse.Contents` is a list of them that reads `MarkupContent`, `MarkedString` and `MarkedString[]`,
    where a bare string is Markdown and a `{ language, value }` code block becomes a fenced Markdown block.
- A signature-help parameter's `label` is a `SignatureHelpParameterLabelPayload`: the label text, or the offsets of
  the label inside the signature label.
- A signature-help `activeParameter` is a `SignatureHelpActiveParameterPayload`: absent, an explicit `null` (no
  parameter is active) or an index as sent. The states stay apart because an absent value on a signature
  defers to the response's value, and `null` does not.
- Public payload collections are `IReadOnlyList<T>`, and a few serializer DTOs keep an array member instead, such
  as `SemanticTokensResponse.Data`. `WorkspaceConfigurationParams.Items` stays an array because its converter is
  declared for `WorkspaceConfigurationItemPayload[]`, so retyping it as `IReadOnlyList<T>` would bypass the converter
  that keeps each `workspace/configuration` entry at its request position.

### Wire names that differ from the specification

A wire type keeps the specification's name as its stem. These types take another stem, because the specification
name is too generic to read alone, one record serves several specification structures, or the specification
names no structure for the shape:

| Wire type | Specification | Why the stem differs |
| --- | --- | --- |
| `CapabilityRegistrationParams`, `CapabilityUnregistrationParams`, `CapabilityRegistrationPayload`, `CapabilityUnregistrationPayload` | `RegistrationParams`, `UnregistrationParams`, `Registration`, `Unregistration` | the slice prefix makes the name readable alone |
| `WorkspaceConfigurationParams`, `WorkspaceConfigurationItemPayload` | `ConfigurationParams`, `ConfigurationItem` | the slice prefix |
| `EmptyParams` | `InitializedParams` | the name states the shape, an empty object |
| `CodeActionDisabledPayload` | the `disabled` member of `CodeAction` | the specification names no structure for it |
| `WindowMessageParams` | `ShowMessageParams`, `LogMessageParams` | one record serves `window/showMessage` and `window/logMessage` |
| `CompletionRangeTextEditPayload` | `TextEdit` | the completion item's classic edit; `TextEditPayload` is the plain edit |
| `CompletionInsertReplaceTextEditPayload` | `InsertReplaceEdit` | the slice prefix |
| `DefinitionTargetPayload` | `Location`, `LocationLink` | one record reads both shapes |
| `SymbolLocationPayload` | the `location` of `SymbolInformation` | the specification names no structure for it |
| `WorkspaceSymbolLocationPayload` | the `location` of `WorkspaceSymbol`, a `Location` or a bare `{ uri }` | the specification names no structure for it |
| `WorkspaceSymbolPayload`, `WorkspaceSymbolResponse` | `SymbolInformation` and `WorkspaceSymbol`, and the array of either | one record reads both entry shapes, and the response root reads both arrays |
| `WorkspaceDocumentChangePayload` | `TextDocumentEdit`, `CreateFile`, `RenameFile`, `DeleteFile` | one flat record reads the entries of `documentChanges`, and its `Kind` tells the resource operations from a text-document edit |
| `ClientInfoPayload` | the `clientInfo` of `InitializeParams` | the specification names no structure for it |
| `WorkspaceResourceOperationOptionsPayload` | `CreateFileOptions`, `RenameFileOptions`, `DeleteFileOptions` | one record for the options of the three operations |
| `WorkspaceEditChangeAnnotationPayload` | `ChangeAnnotation` | the slice prefix |
| `SignatureHelpParameterLabelPayload` | the `label` of `ParameterInformation` | the specification names no structure for the string or offsets union |
| `SignatureHelpActiveParameterPayload` | the `activeParameter` of `SignatureHelp` and `SignatureInformation` | the specification names no structure for the value, which is a `uinteger` or `null` |
| `ApplyWorkspaceEditResponse` | `ApplyWorkspaceEditResult` | `Response` is the suffix of what a request returns |
| `LinkedEditingRangesResponse` | `LinkedEditingRanges` | `Response` is the suffix of what a request returns, and `LinkedEditingRanges` is the name of the editor model |
| `WorkDoneProgressPayload` | the `WorkDoneProgressBegin`, `WorkDoneProgressReport` and `WorkDoneProgressEnd` values of `$/progress` | one record serves the three reports, told apart by `Kind` |

## Document synchronization

The wire shapes for `textDocument/didOpen`, `didChange`, and `didClose` live in the `Synchronization` folder of `Nickelony.Lsp.Protocol`. The
stateful tracker of the documents, with its request leases and close outcomes, is internal to
`Nickelony.Lsp.Provider`.

## Server events

The client raises the events that `ILanguageServerClient` declares for what the server pushes (diagnostics and
refresh requests) and for what changes on the connection (the negotiated capabilities, the workspace folders and the
availability of the server). It pushes `workspace/didChangeConfiguration` once during initialization with the
document that `SettingsFactory` returns, and `PushSettingsAsync` pushes the current document again after the
host's settings change. `SettingsFactory` returns a `JsonNode`, so the server receives every member name as
the document spells it.

Diagnostics coalesce per document URI: a file URI by its normalized local path under the case rule that
`LanguageServerClientOptions.DocumentIdentity` gives its volume, and any other URI by its exact text. Every handler receives its own one-level-deep copy of the diagnostics sequence, while the diagnostic
entries and their nested values stay shared and read-only.

The threading, marshaling, and disposal rules for event delivery are in the
[consumer integration guide](ConsumerIntegration.md#using-the-client-directly).

### Partial results

A server that supports partial results answers a request in `$/progress` notifications before its response, under the
`partialResultToken` the request carried, and the response is then empty. `SubscribePartialResults<TResult>(token, handler)`
hands each value to the handler as `TResult`, and disposing the returned handle ends the subscription:

```csharp
using IDisposable subscription = client.SubscribePartialResults<WorkspaceSymbolResponse>(token, batch => received.Add(batch));

WorkspaceSymbolResponse? response = await client.RequestWorkspaceSymbolAsync(new WorkspaceSymbolParams(query) { PartialResultToken = token }, cancellationToken);
```

- **Subscribe before the request goes out**, so no value is missed, and give each request a token of its own. A token
  that already has a subscriber throws.
- **The handler runs on the thread that reads the connection**, before the client reads the next message, so it returns
  promptly. The handlers of a request have every value that the server sent before its response when the response
  completes the request.
- **A server that ignores the token** answers the whole result in its response and sends no notification.
- **A value that does not read as `TResult`**, and a handler that throws, are logged and cost that value only.
- **A notification of a token that has a subscriber** never reaches the [`Progress` hook](#host-hooks). One whose token
  has none goes to the hook if it is a work-done report, and is ignored otherwise.

## Host hooks

A `LanguageServerClientHooks` object, passed to the `LanguageServerClient` constructor before the options, holds the
optional delegates for the server messages that the client does not surface by itself:

```csharp
await using var client = new LanguageServerClient(
    [workspaceRootFolderPath],
    stdio,
    new LanguageServerClientHooks { Progress = report => Console.WriteLine(report.Value.Title) });
```

| Hook | Server message | Without the hook |
| --- | --- | --- |
| `ShowMessage` | `window/showMessage` | the logger receives the message at the level of its type |
| `ShowMessageRequest` | `window/showMessageRequest` | the logger receives the message, and the client answers `null` |
| `LogTrace` | `$/logTrace` | the logger receives the message at debug level |
| `Progress` | `$/progress` with a work-done report | the client drops the notification |
| `ApplyWorkspaceEdit` | `workspace/applyEdit` | the client answers that it did not apply the edit |
| `ShowDocument` | `window/showDocument` | the client advertises no support and answers a request as not shown |
| `TelemetryEvent` | `telemetry/event` | the logger receives the event at debug level |
| `ServerMessages` | a request or notification under a method name the host registers | a request is answered with `MethodNotFound`, and a notification is ignored |

- A set `Progress` hook advertises `window.workDoneProgress`, a set `ApplyWorkspaceEdit` hook advertises
  `workspace.applyEdit`, and a set `ShowDocument` hook advertises `window.showDocument`; without the hook the client
  advertises none of them, whatever the host's capabilities payload says, so a server sends progress, edits and
  show-document requests only to a client that handles them.
- A server sends `$/logTrace` only while its trace level is above `off`. `LanguageServerClientOptions.Trace` sets the
  level that `initialize` carries, and `SetTraceAsync` changes it later with a `$/setTrace` notification. The client
  keeps the last level, so a restarted session starts with it, and a level set while a session starts, after its
  `initialize` request took the level, goes out with `$/setTrace` once the session is ready.
- `ShowMessage`, `LogTrace` and `Progress` run one at a time on a thread-pool thread, in the order the server sent the
  messages, so they return promptly: a later server message waits for them, while the answers to the host's own
  requests do not. A host that touches its UI posts to it.
- `ShowMessageRequest`, `ApplyWorkspaceEdit` and `ShowDocument` return a task, so no server message waits for them, and they may
  take as long as the answer needs. Their token is canceled when the server cancels the request, the client is
  disposed or the session that sent the request ends, such as at a stop, a restart or a lost connection, so a hook that
  waits on the user ends with its server and a request of the next session does not queue behind it.
- `ShowMessageRequest` is reentrant, because a host shows each message on its own. `ApplyWorkspaceEdit` calls run one
  at a time in the order the server sent the requests, because two edits applied at once can interleave on one
  document, and a call that waits for the one before it is canceled with its token. The hook runs while later edits
  wait, so it must not wait on a server request whose answer needs another `workspace/applyEdit`, such as a
  `workspace/executeCommand` sent from the hook; such a wait holds until the server cancels the request, the connection
  ends or the client is disposed.
- A `ShowMessageRequest` answer that names none of the offered actions counts as no choice.
- A server's edit can name any file the user can write, whatever the workspace roots are, so a host that confines
  the server to its workspace refuses an edit outside it in the `ApplyWorkspaceEdit` hook.
- A hook that throws is logged, and the message is answered as if the hook were unset: the logger receives a
  `ShowMessage` or `ShowMessageRequest` message, and the server hears the reason of an unset `ApplyWorkspaceEdit`
  hook, not the exception text. A message from a connection generation that does not accept server messages is
  dropped.
- `ServerMessages` maps a method name to a handler that receives the raw `params` as a `JsonElement`, a JSON `null` when the
  message carries none, and returns the result as a `JsonElement?`. It serves the extension messages of servers such as
  Razor, ESLint or Godot, and the same handler serves a request and a notification, because the server drops the result of
  a notification.
  - A name the client answers itself, such as `workspace/applyEdit`, is rejected when the hooks are built, because a host
    hook or the provider framework serves it. So is a name that starts with `rpc.`.
  - Handlers run on a thread-pool thread, and their calls can overlap, so a host that needs the order of the
    notifications queues them. The token is canceled when the server cancels the request, the client is disposed or
    the session that sent the message ends.
  - A handler that throws is logged, and the server hears the JSON-RPC error `InternalError` without the exception text.
- A `$/progress` notification whose value is not a `begin`, `report` or `end` report, such as a
  [partial result](#partial-results), does not reach the hook.
- The provider framework offers the same hooks as shared models in `LanguageServerFeatureProviderHooks`, so a
  host that drives a provider never sees the wire types. Its `ServerMessages` is the member above, unchanged.

## Bounds on server output

A server decides how long its lines and its frames are, so `LanguageServerOutputOptions`, which
`LanguageServerClientOptions.ServerOutput` holds, bounds what the client buffers or logs for it:

| Option | Bounds | Past the bound |
| --- | --- | --- |
| `MaxStandardErrorLineCharacters` | One line of standard error | The session ends. |
| `MaxFrameBytes` | One frame of the protocol stream, header block and content together | The session ends. |
| `MaxLoggedTextCharacters` | The server text of one log line, in the client and in the provider that created it | The line is cut and states the length it cut. |

- Each option states its default, which is far above what the supported servers send, and `null` removes
  the bound.
- The client reads the header block of a frame as its bytes arrive and compares the announced size with the bound
  before it buffers the content, so a frame past the bound costs the header block and one read, not its content.
- A frame whose `Content-Length` header cannot be compared with the bound also ends the session:
  - A value that is not a plain run of digits, a value with too many digits after its leading zeros, a header line
    longer than the client tracks, and a second `Content-Length` header in one frame all end it.
  - The base protocol allows none of them, and the message handler reads some of them differently from the client,
    so the client lets none through.
- A session that a bound ends fails with a message that names the option and its value. The failure reaches the
  host in the error log, as the inner exception of each request the loss fails (a
  `LanguageServerConnectionUnavailableException`), and as the `Exception` of a start it ends.
- The client truncates no line and no frame in silence: it never answers a request with half of a frame, and it
  keeps no half of a line.
- The next startup attempt creates a new session, so a server that always exceeds a bound ends each one. A host
  that runs such a server raises the option, as the example of `LanguageServerOutputOptions` shows.
- A host that drives a provider sets the same bounds in `LanguageServerFeatureProviderOptions.ServerOutput`, which
  the provider hands to the client it creates.

## Hang report

A request that waits too long for the server's answer makes the client log one warning that names what happened
on the wire. `LanguageServerClientOptions.HangReport` (a `HangReportOptions`) tunes it:

- The client keeps the last `RecentMessagesPerDirection` messages it sent and received on each session, and
  the requests of either side that have no answer yet. The default is 16 messages each way, and zero turns the
  report off.
- A request that has waited `RequestWaitBound` (30 seconds by default) makes the client log the waiting requests,
  with the time each has waited, and the kept messages, with the time since each. The entry is one log call.
- The report cuts each message at the smaller of `MaxMessageCharacters` and
  `ServerOutput.MaxLoggedTextCharacters`, and a cut message states its size in bytes.
- The client logs the same entry at once, whatever the bound, when it ends a session while a request still waits:
  when the session is marked unresponsive, and when the teardown starts. A provider restarts a hung server after
  consecutive request timeouts, which is usually sooner than `RequestWaitBound`.
- A request is reported once. After the first entry, a session reports a request that waited past the bound only
  when the server sent a message since, so a server that stopped answering produces one entry and not one per
  request, and a server that answers other requests does not hide one that stalls later.
- The client bounds the waiting requests it keeps for each side and drops the oldest beyond the bound, so a request
  that never gets an answer does not grow the session without limit.
- A `workspace/diagnostic` request is never kept as waiting, because a server may hold it open until it has a report,
  so a long pull is not a hang.
- The kept messages include the content of the documents that notifications carry, up to the cut, so a host that must
  keep such text out of its log sets `RecentMessagesPerDirection` to zero.

## Malformed-payload tolerance

A malformed protocol payload follows a per-feature tolerance policy:

| Payload | Tolerance |
|---|---|
| Malformed list entries | skipped with a warning, except `workspace/configuration` request items, which keep their position as a placeholder answered with `null`, and selection range chains, which keep their position as an empty chain |
| Pull-diagnostics full-report `items` | one malformed diagnostic is skipped with a warning, matching push diagnostics; a non-array `items` root is rejected instead of degrading to an empty report |
| Edit-bearing collections (`documentChanges`, `changes`, `additionalTextEdits`) | a non-array root is rejected instead of degrading to an empty edit list |
| `publishDiagnostics` that cannot be read as well-formed | dropped at the RPC target so it can never clear stored diagnostics (`PublishDiagnosticsParams.IsDegraded` marks a payload a host deserializes directly) |
| Hover response with a malformed optional `range` | contents kept, range dropped |
| Hover `contents` element that is not markup | skipped with a warning; the other elements are kept |
| Documentation member that is neither a string nor a markup object | read as absent with a warning; the item or signature is kept |
| Parameter `label` that is neither a string nor a pair of integers | read as the empty label, so the parameter keeps its position |
| Definition target without a usable absolute URI | skipped; the definition reader is deliberately stricter than its sibling readers because a target is dereferenced to open a document |
| Response nested deeper than the base parser reads, such as a selection range chain or a tree of document symbols | read in full, up to the depth limit of the options from `LspSerialization.ForMessages`; a selection range chain is read in a loop, and a document symbol tree drops the children below a level that the stack of the reading thread cannot hold |
| Request, notification or error nested deeper than the base parser reads | the frame is dropped with a warning and the connection stays open |

## Limitations

- **Document identity follows `DocumentIdentity`.** `LanguageServerClientOptions.DocumentIdentity`, a
  `DocumentIdentityPolicy` of `Nickelony.Toolkit.LocalPaths`, decides whether two workspace roots are duplicates and
  whether two diagnostics payloads are for one document. The [local paths guide](LocalPathsGuide.md#document-identity)
  owns the rules.
  - It defaults to the platform rule (case-insensitive on Windows and macOS, ordinal elsewhere) with no declared volume,
    which is an assumption and not a probe of the volume, so a host on a case-sensitive volume declares the volume in
    `Volumes` or sets `FileDefault` to `LocalPathComparisonPolicy.CaseSensitive`.
  - A provider hands the client the `DocumentIdentity` of its own options, and a host that builds the client itself
    gives the client and the provider the same `DocumentIdentityPolicy` instance.
- **Workspace folders start as the list the constructor takes.** Each entry is validated: null, empty,
  whitespace-only, and relative entries are rejected, and so are duplicates, by normalized-path identity. Every entry
  is advertised through `workspace/workspaceFolders`, with the first as the primary `rootUri`. A host that never calls
  the [folder members](#workspace-folders) keeps that list for the life of the client.
- **An empty list models a folderless session.** The list is valid, and `rootUri` and `workspaceFolders` are sent
  as `null`. The client answers a `workspace/workspaceFolders` request of such a session with `null` as well.
- **Positions are UTF-16 code units.** The client advertises `general.positionEncodings: ["utf-16"]` and fails
  the startup when a server selects another encoding.
- **Text-document synchronization is required by default.** `RequireTextDocumentSynchronization` rejects servers
  that advertise neither full nor incremental `textDocumentSync`; set it to `false` to accept such servers. A server
  that advertises no `textDocumentSync` is then sent no `didOpen` and no `didClose`.
- **Dynamic registration is opt-in.** Without `HonorDynamicRegistration` the RPC target logs and ignores
  `client/registerCapability` and `client/unregisterCapability`, and the `initialize` payload sets
  `dynamicRegistration` to `false` (see [Dynamic registration](#dynamic-registration)).
- **The file operations are read, not sent.** The `workspace.fileOperations` options of the server read into
  `NegotiatedCapabilities.FileOperations`, one filter list per operation, and an empty list means the server asked for
  nothing of that operation. `Nickelony.Lsp.Provider` sends the requests and the notifications when the host reports a
  file operation through `IFileOperationTarget`. The client does not honor dynamic registration of file operations.
- **The client sends no document notification itself.** The `willSave` and `willSaveWaitUntil` options of
  `textDocumentSync` read into `NegotiatedCapabilities.SupportsWillSave` and `SupportsWillSaveWaitUntil`, and
  `Nickelony.Lsp.Provider` sends the notification and the request only when the host reports a save in progress
  through `IWillSaveTarget`. It sends `didOpen`/`didClose` unless the server's `openClose` option is `false`, and
  `didSave` only for a server that asks for it through `save` or through a `textDocumentSync` number other than `0`.
- **Child-process lifetime binding uses a Windows job object.** On other platforms the client relies on the
  graceful `shutdown`/`exit` teardown, which waits a short grace period for the process to exit on its own after
  `exit` before forcing termination.
- **`workspace/configuration` request items are answered from the global settings snapshot unless the host supplies
  per-resource settings.** An item that names a `scopeUri` is answered from `ResourceSettingsFactory` when it returns
  settings for that resource, and from the global snapshot when it returns `null`, throws, or is not set. Without a
  settings factory the client answers from an empty snapshot and pushes an empty `workspace/didChangeConfiguration`
  payload.
- **Pull diagnostics is modeled at the wire level only.** The client ships the `textDocument/diagnostic` and
  `workspace/diagnostic` request payloads, the full and unchanged report shapes, and raises
  `ServerRefreshRequested` with the `Diagnostics` kind. `NegotiatedCapabilities.SupportsWorkspaceDiagnostics`
  reports the `workspaceDiagnostics` option of `diagnosticProvider`, also when a registration states it. The
  request-and-apply loop that refreshes a host's diagnostics cache lives in `Nickelony.Lsp.Provider`, which runs it for a
  server that advertises `diagnosticProvider` and pulls each source by its `identifier`.
- **The `Lua` provider consumes push diagnostics only.** Its client capabilities advertise no pull support, and
  `textDocument/publishDiagnostics` is its only delivery model.
- **The interface sends generically, and extension methods type it.** `ILanguageServerClient` exposes
  `SendRequestAsync<TResult>`/`SendNotificationAsync` plus the records of `Nickelony.Lsp.Protocol`. The extension
  methods of `LanguageServerClientExtensions`, such as `RequestHoverAsync`, pair a method name with its parameter and
  result types and forward to `SendRequestAsync<TResult>`, so a fake or a decorator of the interface sees the same
  call. A method is named `Request{Name}Async` for the `LspMethodNames` constant it sends, so its number is the
  specification's (`RequestDocumentSymbolAsync`, `RequestReferencesAsync`). A request they do not model goes through
  the generic member. A request or notification sent with `null` parameters, such as `shutdown` and `exit`, carries no
  `params` member, because a strict server rejects one for a method that takes none. `LspMethodNames` holds the method strings
  those two members take, and a host sends only the client-to-server methods: the client sends the lifecycle
  methods and handles every server-to-client method itself.
- **A payload a host builds itself is serialized with `LspSerialization.ForPayloads()`.** The client normalizes only
  the payloads it builds (capabilities, initialization options, settings).
- **A restart is `EnsureStartedAsync` again, and `StopAsync` is the orderly stop.** After the connection was marked unhealthy,
  `EnsureStartedAsync` replaces the session (the documented restart contract). `StopAsync` ends the connection with the
  shutdown sequence and leaves the client able to start another, while disposal ends the client for good.
- **Completion snippets stay raw.** The client forwards `insertTextFormat`, `insertTextMode` and the snippet text
  untouched, so tabstop expansion and indentation stay the consuming host's commit-time concern.
- **`ConnectionUnavailable` reports only the lost generation.** A runtime connection loss exposes no cause. A
  startup failure is the `Exception` of the `LanguageServerStartupResult` that `EnsureStartedAsync` returns to the
  caller whose attempt failed. A server that exits during startup, before or after the `initialize` request, fails with
  a `LanguageServerConnectionUnavailableException` that names the exit code when the client could read it, and only
  disposal ends a call with a result that is not ready and carries no `Exception`.
- **`EnsureStartedAsync` requires a cancellation token.** No overload without one exists.
