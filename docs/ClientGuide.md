# LanguageServer client guide

`Nickelony.Lsp.Client` hosts a language server process and runs LSP JSON-RPC over it, as the protocol client
of the `Nickelony.Lsp` family. This guide is its host-facing reference: it owns the transport seam, capability
negotiation, dynamic registration, workspace folders, document synchronization, server events, and host hooks.

The lifecycle, threading, restart, failure-classification, and disposal contract is in the [consumer
integration guide](ConsumerIntegration.md). The machinery behind those contracts is in the [client internals
guide](ClientInternals.md). A host that wants editor-facing language features consumes a provider package such
as [`Nickelony.Lsp.Lua`](https://www.nuget.org/packages/Nickelony.Lsp.Lua) instead.

- The [client wire guide](ClientWireGuide.md) owns the protocol wire shapes, the bounds on server output, the hang
  report, the malformed-payload tolerance, and the client's limitations.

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

`Nickelony.Lsp.Provider` holds the stateful provider machinery: tracked documents, the operation scheduler,
workspace watching, response mapping, and semantic-token decoding.

## The transport seam

A transport opens the channel between the client and one server: it launches or reaches the server and returns
the connection whose streams the protocol runs over.

The client takes its transport as a constructor argument and asks it for a new connection on every session
start. `StdioLanguageServerTransport` launches an executable as a child process and runs the protocol over its
standard streams. Its `LanguageServerLaunchOptions` hold the launch settings: the arguments, the working
directory (the executable's folder unless set), the environment variables, and the child-process lifetime
guard.

The guard is an `IChildProcessLifetimeGuard` of `Nickelony.Toolkit.Subprocess` that
`ChildProcessLifetimeGuardFactory` returns once per connect. On Windows the default joins the child to a
shared kill-on-close job object, and every other platform uses a no-op, so a host that owns a container or job
of its own supplies a factory that binds the child to it. On Linux or macOS, a host can return
`PlatformChildProcessGuard.WithWatchdog`, whose watchdog ends the server about a second after the host is
gone. A guard reports a failure to bind in its `ChildProcessBindResult`, and the transport logs it at the
debug level and keeps the connection.

`TcpLanguageServerTransport` runs the protocol over a TCP socket. It comes in two forms:

- `Attach(port)` creates a transport that connects to a server that already listens. It tries once at each
  connect, because a refusal then means nothing listens.
- `Launch(serverExecutablePath, port, launch)` creates a transport that starts the server at each connect,
  with the same `LanguageServerLaunchOptions` as the stdio transport, and connects once it listens. The
  arguments in `launch` name the port, because the transport knows no command line of a server. It retries a
  refused connection until the server listens, exits, or `ListenTimeout` of `TcpLanguageServerTransportOptions`
  passes, which ends the start with a `TimeoutException`.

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

`TryMarkConnectionUnresponsive` invalidates the same way and also records that the server stopped answering.
The restart that follows skips the `shutdown` request, the `exit` notification and their waits, and terminates
the process at once, so a hung server does not hold every caller queued behind the restart for the whole
`ShutdownRequestTimeout`.

A client sends a probe before it ends an unresponsive session: `LanguageServerClientOptions.ResponsivenessProbe`
is `ResponsivenessProbe.UnknownRequest` by default, a request that every conformant server answers at once with
`MethodNotFound`. The restart sends the probe first, and a server that answers it within the probe's timeout still
gets the graceful sequence, while one that does not is terminated. A host sets `null` to end the session at once,
or sets a request of its own that its server answers cheaply. The provider marks a connection unresponsive
after consecutive request timeouts, and a profile supplies the probe through
`LanguageServerProfile.ResponsivenessProbe`, whose default is the same.

The probe, the `initialize`, `shutdown` and `exit` waits and the age of the requests in the hang report run on
`LanguageServerClientOptions.TimeProvider`, so a test with a fake clock lets a timeout elapse without waiting.
The disposal budget of the whole client runs on the system clock.

These terms name the parts of that picture:

- A **transport** opens a connection: `ILanguageServerTransport`, `StdioLanguageServerTransport` and `TcpLanguageServerTransport` are transports.
- A **connection** is the live link of one session: the streams and the optional server process that one
  `ConnectAsync` call returned. Its **connection generation** numbers it from `1` upward, and a host passes the
  generation it observed to `TryMarkConnectionUnhealthy`, so a late call cannot invalidate a newer session.

```csharp
var stdio = new StdioLanguageServerTransport(
    serverExecutablePath,
    LanguageServerLaunchOptions.Default with { ArgumentList = ["--stdio"] });

await using var client = new LanguageServerClient([workspaceRootFolderPath], stdio);

// A custom transport: ConnectAsync returns the ILanguageServerConnection of a server the host already runs.
await using var attached = new LanguageServerClient([workspaceRootFolderPath], new MyExistingProcessTransport());
```

The client's startup-failure log names the transport through its `ToString`: the stdio transport's includes
the executable path, and the TCP transport's includes the host and port.

## Capability negotiation

After `initialize` completes, the client publishes one immutable capability snapshot,
[`NegotiatedServerCapabilities`](https://github.com/Nickelony/Toolkit/blob/main/src/Lsp/Nickelony.Lsp.Client/NegotiatedServerCapabilities.cs),
through `ILanguageServerClient.NegotiatedCapabilities`. It carries:

- `TextDocumentSyncKind`, `SemanticTokenTypes`, and `SemanticTokenModifiers`.
- `SupportsDidOpenClose`, which reads the `openClose` option of `textDocumentSync`:
  - It is `false` when the server asked for no `textDocument/didOpen` and `didClose`. That includes an options object
    that leaves the member out, the number `0`, and a server that advertises no `textDocumentSync`, because the
    specification's default is `None` and vscode-languageclient registers neither notification then either.
  - It is `null` only for a snapshot that states nothing: `NegotiatedServerCapabilities.None`, or a snapshot
    that a host or a test double builds without setting the member. The provider sends both notifications
    then.
- `SupportsDidSave` and `DidSaveIncludesText`, which read the `save` option of `textDocumentSync`: the server asks for
  `textDocument/didSave` with `true` or an options object, and for the saved text with `includeText`. A
  `textDocumentSync` that is the number `1` or `2` asks for `didSave` without the text, as vscode-languageclient reads
  it, and the number `0` asks for none of the notifications.
- `ServerName` and `ServerVersion`, which read the optional `serverInfo` member of the `initialize` answer and are
  `null` when the server omits them or states them as anything but text. A host shows them, for example in a log, and a
  registration does not change them.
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

A `ClientCapabilitiesFactory` that returns `null` starts from an empty capabilities object, and the
normalization above still fills it. A payload that does not serialize to a JSON object is replaced by an empty
one with a logged warning.

`Locale` and `ClientInfo` of `LanguageServerClientOptions` fill the `locale` and `clientInfo` members of
`initialize`, and the wire omits each when it is unset. `InitializeParametersFactory` receives the workspace
roots and the built parameters, and returns the parameters to send.

A `with` expression changes a modeled member, such as setting `ProcessId` to `null` for a server that runs
behind a container or a remote host and cannot see the client's process. The `ExtensionData` dictionary adds a
member of the specification that no property names. The client normalizes the capabilities object that the
factory returns, whether the factory replaced it or edited it in place.

## Dynamic registration

`LanguageServerClientOptions.HonorDynamicRegistration` makes the client merge what a server registers with
`client/registerCapability` into `NegotiatedCapabilities`, and drop it again on `client/unregisterCapability`. The
option defaults to `false`; `Nickelony.Lsp.Provider` sets it from `LanguageServerFeatureProviderOptions`.

- **A registration publishes a new snapshot.** The snapshot is immutable and fenced by the connection generation, so a
  reader holds a consistent set while the client swaps in the next one, and a registration from a superseded
  connection changes nothing.
- **Registrations end with the connection.** A restarted server registers again, and the first snapshot of the new
  connection holds only what its `initialize` response stated.
- **The client advertises `dynamicRegistration` only for what it merges.** Those are the registrations of
  `workspace/didChangeWatchedFiles` and of `textDocument/diagnostic`, `workspace/symbol`, completion, hover, signature help,
  definition, type definition, declaration, implementation, references, document highlight, document symbol, selection range,
  document link, inlay hint, inline completion, code lens, document color, linked editing range, inline value, code action,
  formatting, range formatting, on-type formatting, rename, folding range, the call and type hierarchy preparations and
  semantic tokens. Each one is advertised only where the host's capabilities declare it. The client
  forwards no file change, so a host that wants watchers registered declares `workspace.didChangeWatchedFiles`
  and sends the changes itself. The provider's capability builder declares it, with `relativePatternSupport`,
  because the provider does, unless its profile names no watch specifications.
- **A registration of another method is ignored and logged at debug level.** So is one without an identifier or
  a method.
- **The document selector of a registration is not applied.** The provider sends a request only for a document of its
  own language.
- **The registrations of one method combine.** A server that registers a method once for each language gets
  the union of the trigger characters and the OR of the flags, and the later registration decides the rest.
  The legend of the semantic tokens is the exception, because token data indexes into one legend, so the later
  legend stands.
- **A capability from `initialize` counts as the first registration.** A registration adds to it, and its
  unregistration restores it. A request that repeats an identifier keeps the last registration of it.
- **A registration of a pull-diagnostic source, the semantic-token provider, inlay hints, code lenses or
  inline values raises the matching refresh event when it changes the snapshot**, so the host asks for the new
  source at once.
- **`NegotiatedCapabilitiesChanged` follows every change.** A registration or an unregistration that changed the
  snapshot raises it once the change is published, and a handler reads `NegotiatedCapabilities` for the set that
  stands then. The event fires only while `HonorDynamicRegistration` is `true`. A new connection raises nothing for
  what its `initialize` response states.
- **`PullDiagnosticIdentifiers` lists the pull sources.** It holds the identifier of `diagnosticProvider` and of each
  `textDocument/diagnostic` registration, and a `null` entry names a source that states none. The provider pulls each
  source with its `identifier` and threads a result id per source.
- **`FileWatchers` lists the registered watchers.** Each entry keeps the glob pattern, the base of a relative
  pattern and the file events the watcher wants. The provider forwards a change only when a watcher matches its path and
  kind, and forwards every change while the server registered none. It also watches the folders that a watcher names
  beyond its profile's own watching, and stops again when the registration goes.

## Workspace folders

`ILanguageServerClient.WorkspaceFolders` holds the folders as one immutable snapshot with a version, and
`AddWorkspaceFolderAsync` and `RemoveWorkspaceFolderAsync` change it at run time. Each folder is named after
the last segment of its path unless `LanguageServerClientOptions.GetWorkspaceFolderName` names it, which a host
uses to show a server the name of a project. A blank name counts as no name, so the folder keeps the last
segment of its path.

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
  changes in the order they applied. A token ends only the wait for the gate: once a folder joined or left, the call
  returns `true` and the server is told, whatever the token does afterwards, because a later change sends only its own
  difference.
- **A failed notification keeps the change.** A connection that fails while the notification goes out leaves the
  folders as they are, because the next session carries them.

## Document synchronization

The wire shapes for `textDocument/didOpen`, `didChange`, and `didClose` live in the `Synchronization` folder
of `Nickelony.Lsp.Protocol`. The stateful tracker of the documents, with its request leases and close
outcomes, is internal to `Nickelony.Lsp.Provider`.

## Server events

The client raises the events that `ILanguageServerClient` declares for what the server pushes (diagnostics and
refresh requests) and for what changes on the connection (the negotiated capabilities, the workspace folders and the
availability of the server). It pushes `workspace/didChangeConfiguration` once during initialization with the
document that `SettingsFactory` returns, and `PushSettingsAsync` pushes the current document again after the
host's settings change. `SettingsFactory` returns a `JsonNode`, so the server receives every member name as
the document spells it.

Diagnostics coalesce per document URI: a file URI by its normalized local path under the case rule that
`LanguageServerClientOptions.IdentityPolicy` gives its volume, and any other URI by its exact text. Every
handler receives its own one-level-deep copy of the diagnostics sequence, while the diagnostic entries and
their nested values stay shared and read-only.

The threading, marshaling, and disposal rules for event delivery are in the
[consumer integration guide](ConsumerIntegration.md#using-the-client-directly).

### Partial results

A server that supports partial results answers a request in `$/progress` notifications before its response, under the
`partialResultToken` the request carried, and the response is then empty. `SubscribePartialResults<TResult>(partialResultToken, handler)`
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
| `ShowMessage` | `window/showMessage` | the logger receives the message at a level that matches its type, and a blank message is not logged |
| `ShowMessageRequestAsync` | `window/showMessageRequest` | the logger receives the message, and the client answers `null` |
| `LogTrace` | `$/logTrace` | the logger receives the message at debug level |
| `Progress` | `$/progress` with a work-done report | the client drops the notification |
| `ApplyWorkspaceEditAsync` | `workspace/applyEdit` | the client answers that it did not apply the edit |
| `ShowDocumentAsync` | `window/showDocument` | the client advertises no support and answers a request as not shown |
| `TelemetryEvent` | `telemetry/event` | the logger records at debug level that the event was ignored, and never its payload |
| `ServerMessageHandlers` | a request or notification under a method name the host registers | a request is answered with `MethodNotFound`, and a notification is ignored |

- A set `Progress` hook advertises `window.workDoneProgress`, a set `ApplyWorkspaceEditAsync` hook advertises
  `workspace.applyEdit`, and a set `ShowDocumentAsync` hook advertises `window.showDocument`. Without the hook the
  client advertises none of them, whatever the host's capabilities payload says, so a server sends progress,
  edits and show-document requests only to a client that handles them.
- A server sends `$/logTrace` only while its trace level is above `off`. `LanguageServerClientOptions.Trace` sets the
  level that `initialize` carries, and `SetTraceAsync` changes it later with a `$/setTrace` notification. The client
  keeps the last level, so a restarted session starts with it, and a level set while a session starts, after its
  `initialize` request took the level, goes out with `$/setTrace` once the session is ready.
- `ShowMessage`, `LogTrace` and `Progress` run one at a time on a thread-pool thread, in the order the server sent the
  messages, so they return promptly: a later server message waits for them, while the answers to the host's own
  requests do not. A host that touches its UI posts to it.
- `ShowMessageRequestAsync`, `ApplyWorkspaceEditAsync` and `ShowDocumentAsync` return a task, so no server message waits for
  them, and they may take as long as the answer needs. Their token is canceled when the server cancels the
  request, the client is disposed, or the session that sent the request ends, such as at a stop, a restart or
  a lost connection. A hook that waits on the user therefore ends with its server, and a request of the next
  session does not queue behind it.
- `ShowMessageRequestAsync` is reentrant, because a host shows each message on its own, and `ShowDocumentAsync` is
  reentrant, because a host shows each document on its own. The three task hooks start on a thread-pool thread, so a host
  that touches its UI posts to it.
- `ApplyWorkspaceEditAsync` calls run one at a time in the order the server sent the requests, because two edits
  applied at once can interleave on one document, and a call that waits for the one before it is canceled with
  its token.
- The `ApplyWorkspaceEditAsync` hook runs while later edits wait, so it must not wait on a server request whose
  answer needs another `workspace/applyEdit`, such as a `workspace/executeCommand` sent from the hook. Such a
  wait holds until the server cancels the request, the connection ends or the client is disposed.
- A `ShowMessageRequestAsync` answer that names none of the offered actions counts as no choice. The client screens a
  `window/showMessageRequest` without message text (answered as no choice) and a `window/showDocument` without a URI
  (answered as not shown) before the hook runs, as it screens a `window/showMessage` without text, so a host does not
  repeat the check.
- A server's edit can name any file the user can write, whatever the workspace roots are, so a host that confines
  the server to its workspace refuses an edit outside it in the `ApplyWorkspaceEditAsync` hook.
- A hook that throws is logged, and the message is answered as if the hook were unset: the logger receives a
  `ShowMessage` or `ShowMessageRequestAsync` message, and the server hears the reason of an unset `ApplyWorkspaceEditAsync`
  hook, not the exception text. A message from a connection generation that does not accept server messages is
  dropped.
- `ServerMessageHandlers` maps a method name to a handler that receives the raw `params` as a `JsonElement`, a JSON `null` when the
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
  host that drives a provider never sees the wire types. Its `ServerMessageHandlers` is the member above, unchanged.
