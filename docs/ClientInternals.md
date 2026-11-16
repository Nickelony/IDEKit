# Client internals

The framework-internal machinery of `Nickelony.Lsp.Client` manages connection sessions, server messages,
requests, settings and teardown behind the public contracts. This guide gives the design rationale for that
machinery. The types it describes are `internal` composition details, not host API, and the [client
guide](ClientGuide.md) lists the public surface.

Host-facing contracts are documented in the package `README.md` and the [consumer integration
guide](ConsumerIntegration.md). This guide covers only what happens behind those contracts. The machinery of
the provider on top of the client is in the [provider internals guide](ProviderInternals.md).

## `ClientComposition`, `StartupCoordinator` and `HandshakeRunner`

`ClientComposition` builds the collaborators of one client from the values that the `LanguageServerClient`
constructor validated, and the client reaches them through it. A collaborator test builds the same composition
around its own owner callbacks, so the wiring exists once. The collaborators call back into the client through
delegates that read the client when they run, not while the composition is built.

`StartupCoordinator` sequences one startup attempt. `EnsureStartedAsync` returns a ready
`LanguageServerStartupResult` at once for a ready client, and it starts no process. Otherwise, it takes the
single-permit start lock. A caller that waits for the lock checks readiness again. When an earlier start
succeeded, the waiting caller reuses that session and gets a ready result. When the earlier start failed, the
waiting caller starts its own attempt and gets that attempt's result, so a result never carries the failure of
another caller's attempt.

An attempt that fails, is canceled or times out disposes the session it created. An attempt that failed with
an exception returns that exception as the `Exception` of its result. A caller that is canceled while it waits
for the lock has no attempt, so it throws `OperationCanceledException` and leaves the active session alone.
Disposal ends such a wait with a result that is not ready and has no failure.

Only disposal ends a call with a result that is not ready and has no failure. A server that exits during
startup fails the attempt with a `LanguageServerConnectionUnavailableException` that names the exit code. Any
step can meet the exit: the check right after the session is activated, the `initialize` request that the loss
ended, or the handshake that found its session invalidated. A lost connection can close before its process
reports the exit, so the attempt waits a short grace period for the exit code, except under a disposal, which
does not wait. A server that exceeded an output bound reports that bound instead. A server's error answer to a
request stays that answer, even when the process exits after it.

`HandshakeRunner` completes the handshake of an activated session in this order: it refreshes the settings
snapshot, sends the `initialize` request, captures the server's capabilities, sends `initialized`, sends the
host's session-start notifications, pushes the settings, and publishes readiness. The first refresh comes
before the `initialize` request, so a configuration request that the server sends right after `initialized`
gets the settings of this start. Each publication is fenced on the connection generation, so a session that
was invalidated in the meantime is not reported as ready. `SessionStartNotificationBuilder` runs the host's
factory and serializes the payloads before anything is sent. A factory fault, or a payload that does not
serialize, is logged, and the start goes on without those notifications.

## `ConnectionSessionFactory`

`ConnectionSessionFactory` assembles a connection session around the connection that the client's transport
returns:

1. `Create` makes the session with the next connection generation.
2. `AttachJsonRpc` adds the message handler, the RPC target and the JSON-RPC instance. It registers the host
   handlers of `LanguageServerClientHooks.ServerMessages` on that instance, one `HostServerMessageTarget` for
   each method name, and it subscribes to the exit of the server process.
3. `StartListening` starts the JSON-RPC listener and the standard-error loop.

`StartupCoordinator` runs these steps itself, because it checks for disposal after creating the session and
for an early process exit after activating it. The factory reports a process exit or a disconnect only by
calling the handler that it receives for that event.

## `ConnectionSessionSupervisor` and `FailedSessionDisposer`

`ConnectionSessionSupervisor` handles the failure of the active connection session. It reports an unexpected
process exit or JSON-RPC disconnect, and it detaches the affected session. `FailedSessionDisposer` disposes a
detached session in the background, after every earlier disposal. A slow teardown therefore cannot block the
connection thread that reported the failure, and two failures never tear down their resources at the same
time.

A session that fails during startup is disposed before `EnsureStartedAsync` returns, except a session that the
supervisor detached for a process exit or a disconnect. That session went to `FailedSessionDisposer`, so its
disposal can finish after the call returns.

## `SessionTeardown`

`SessionTeardown` disposes one connection session. For a session whose channel the client can observe (a
running process, or a connection that has no process), it sends the `shutdown` request and then the `exit`
notification without parameters. The `shutdown` request waits up to the configured shutdown request timeout.
The client waits a short grace period for a voluntary exit, and it forces termination only when the server did
not exit. A session disposed before its JSON-RPC instance was attached has no graceful channel, so its live
process is terminated directly.

A sent message has only reached the outbound pipe of the message handler. An `OutboundStreamForwarder` copies
that pipe to the connection's write stream. The handler and the forwarder leave both streams open for the
connection to release, and that release closes them. So after teardown disposes the JSON-RPC instance and the
handler, it waits for the copy to finish before it releases the connection.

The exit dispatch and this wait share one shutdown request timeout, which starts when the exit notification is
dispatched. The graceful sequence therefore costs at most two timeouts plus the exit grace period. A write
stream that stops draining loses what the copy has not written yet.

A failure in one stage is logged, and it never skips the release of the connection or the wait for the
background loops, which the dispose timeout bounds. A second disposal of the same session sends no further
messages, but it disposes the connection again. `ILanguageServerConnection` requires `DisposeAsync` to
tolerate that call.

## `ClientLifetime` and `ClientTeardown`

`ClientLifetime` owns the disposed flag, the cancellation token, the disposal budget and the completion of one
client's disposal. The first `Dispose` or `DisposeAsync` call claims disposal, sets the flag and runs the
teardown. A later caller receives the same completion, so it does not return while the teardown still runs.
The completion is set even when the teardown throws. The collaborators read the flag and the token through the
lifetime, so one value serves the facade, the sender, the supervisor, the standard-error reader and the
background loops.

`ClientTeardown` runs the shutdown in this order. It completes the signal channels and the subscribers,
cancels the lifetime, disposes the active session and the queued cleanup of failed sessions, finishes the
server-message loops, and disposes the start lock last, while it is held. Every stage spends from the one
disposal budget, `LanguageServerClientOptions.DisposeWaitTimeout`. A stage that does not finish within the
budget, or that finds the budget already used up, is reported and observed. A later fault is therefore logged
instead of surfacing as an unobserved task exception. The loop records and the cancellation source are
released even when a stage throws.

## Standard error

`StandardErrorReader` reads the server's standard error line by line for a session that has a process. Each
non-blank line goes to the debug log as `[LS stderr]`, and the session keeps the last five lines. A kept line
is trimmed and cut to at most 200 characters, followed by `...`. A startup, initialization, shutdown, or
unexpected exit or disconnect failure logs the kept lines in one warning, joined with ` | `.

No public member returns these lines. `ConnectionSession` is internal, so a host reads them only in its logs.

## Bounds on server output

`BoundedLineReader` reads the standard error. A line that passes `MaxStandardErrorLineCharacters` without a
line break fails the read instead of growing one string. `ConnectionSessionFactory.CreateMessageHandler` wraps
the read stream of the connection in a `FrameBoundedReadStream`. That stream tracks the header lines of each
frame as the bytes pass, and it throws as soon as the announced size, header block included, passes
`MaxFrameBytes`. By then the message handler has buffered the header block and one read, and no content.

The stream accepts one `Content-Length` line per frame in its plain form: digits, with optional spaces or tabs
around them, under the name in any letter case. StreamJsonRpc also reads a sign and other whitespace, matches
the name in one letter case only, and keeps the last of several lines. The stream therefore fails any other
form, a second line, and a line past its tracked window, instead of counting a length that the handler does
not read. Each of these failures is a `ServerOutputLimitException`, an `IOException` whose message names the
option.

`ConnectionSession.ServerOutputFailure` keeps the first such failure, and the stream records it before it
throws. A request or a startup attempt that fails with the loss of the connection therefore reports the bound
as its cause. `ProtocolSender` passes the failure as the inner exception of the
`LanguageServerConnectionUnavailableException`, and `StartupCoordinator` returns it as the `Exception` of the
start.

A frame failure arrives at the supervisor as the JSON-RPC disconnect that carries it. A line failure arrives
as `HandleServerOutputLimit`, which detaches and disposes the session as a disconnect does. Both log at error
level. `LoggedServerText.Cut` cuts the server text of a log line to `MaxLoggedTextCharacters`, and it appends
a note with the text's original length. The provider cuts with `TextTruncator` from `Nickelony.CodeKit.Text`,
which writes the same note. The client does not reference a `CodeKit` package, so it keeps its own cut.

## `ConnectionState`

`ConnectionState` publishes the immutable capability snapshot that the public surface reads. The snapshot
carries a connection generation. Publishing a capability update is fenced on that generation, so a stale
session cannot republish readiness. `IsReady`, `ConnectionGeneration`, and `NegotiatedCapabilities` all read a
single snapshot reference, so a reader never observes a half-updated capability set.

`NegotiatedServerCapabilitiesConversion` turns the initialize response into that capability set before
`ConnectionState` publishes it. It rejects three kinds of response, each with a `NotSupportedException` that
startup reports as an initialization failure:

- a response without a capabilities payload,
- a position encoding other than UTF-16, and
- a server without text synchronization when the client requires it.

Marking a generation unhealthy republishes the default snapshot for that generation and records an
invalidation marker. The marker makes a second mark a no-op, and it stops a late startup completion from
republishing the generation as ready.

Each new connection session takes the next generation from `NextConnectionGeneration`, an interlocked counter,
so a restart never reuses a generation. The first session is generation 1, and generation 0 means that no
connection exists. `TryMarkConnectionUnhealthy` returns `false` for a generation that does not own the
published snapshot, so a stale value cannot invalidate a newer connection.

## `ServerMessageRouter`

`ServerMessageRouter` routes the diagnostics payloads and refresh requests that the server sends to the
client's subscribers through a chain of background loops.

- `DiagnosticsCoalescer` keeps the newest payload per connection generation and document identity. The
  identity is the normalized local path for a file URI, and the raw URI text for any other document. It
  forwards a payload only while its generation still accepts server messages.
- `ServerMessageDispatcher` delivers the pending refreshes in the order of `ServerRefreshKind`, then the
  pending capability-change notice, then the pending diagnostics of every document. It checks each document's
  generation again before delivery.
- Repeated refresh requests collapse into one flag per kind, and a newer payload for a document replaces the
  queued one.
- `ServerMessageSubscriberSet` holds the subscribers of the client's server-message events and delivers each
  message to the subscribers of its kind. The events add and remove their handlers there, so the router only
  routes.
- A subscriber set drains each subscriber on its own background work item, so a subscriber sees one callback
  at a time. A handler that throws is logged without stopping the later subscribers.
- A `DrainWorker` runs each loop. It wakes the loop through a bounded channel of capacity one that drops a
  write while one is pending, so a burst of notifications costs one wake-up instead of a growing queue.
- A pass takes its snapshot of the pending payloads through the dictionary's own `ToArray`. That stays correct
  while other threads queue payloads. A copy that sizes its array from the count would throw when a payload
  arrives in between, and the exception would end the loop.
- Both loops are observed background loops. An unexpected termination marks the connection unhealthy rather
  than restarting the loop in place, because only a fresh session can guarantee that no queued delivery was
  lost.

Disposal completes the server-message dispatcher and then the diagnostics coalescer, which drops what is still
queued. Then it completes the subscriber sets, which drops the deliveries that have not started. A handler
that already started runs to completion, and a server message that arrives after completion is dropped.

### Partial results

`PartialResultTracker` keeps one subscriber per partial-result token, and the subscriber set owns it. The
subscribers of the events drain on background work items, but a partial result is delivered inline.
StreamJsonRpc can complete a request before the handler of an earlier notification runs, so a queued delivery
could reach its handler after the response completed the request.

- `TolerantSystemTextJsonFormatter` decodes the messages in the order the server sent them, on the thread that
  reads the connection. It hands the token and the value of each `$/progress` notification to the delivery
  that `ConnectionSessionFactory` gives it. That delivery drops the value for a generation that has stopped
  accepting server messages.
- `ClientRpcTarget.Progress` then does nothing for a token that has a subscriber, so the progress hook never
  receives a partial result.
- A handler that throws is logged, and a value that does not read as the subscription's type is dropped.
  Either fault costs only that one value.

## `ProtocolSender`

`ProtocolSender` owns request and notification dispatch to the active session.

A server that answers a request with the `RequestCancelled` error (`-32800`) while the caller did not cancel
it surfaces as `LanguageServerRequestRejectedException` with that code, although StreamJsonRpc completes such
a request as a canceled task. The provider's request runner answers it with the fallback value, as it does
`ContentModified`, and the per-document refreshes retry such a request. The caller's own cancellation still
throws `OperationCanceledException`.

## `SettingsSnapshotCache`

`SettingsSnapshotCache` holds the host settings as one serialized snapshot. The
`workspace/didChangeConfiguration` push and the server's `workspace/configuration` requests share that
snapshot. The settings factory runs synchronously under the snapshot lock, and a `workspace/configuration`
request that finds no cached snapshot runs it on the JSON-RPC read loop. So the host factory must be cheap,
non-blocking, and must not re-enter the client.

`ProtocolSender.PushSettingsAsync` refreshes the snapshot from the factory before it sends. It contains a
factory fault by logging it and skipping the push. The initialize handshake does not contain it: the same
fault fails the startup attempt.

## `BackgroundTaskObserver`

`BackgroundTaskObserver` logs the late fault of a task whose caller stopped waiting, at debug level, through
`TaskFaultObserver`. The fault therefore does not surface as an unobserved exception. The observer also
reports a background loop that ends while the client is active. It logs one warning per loop and marks the
connection unhealthy. It records the reported loops, so disposal logs no second warning for them.

## Handshake payloads

`WorkspaceRoots` normalizes the host's root folders once, so the host providers, the `rootUri`, the workspace
folders, and the log text all read the same normalized paths. `InitializeParamsBuilder` builds the
`InitializeParams` record from the roots and the providers. `ClientCapabilitiesBuilder` rewrites the host's
capabilities into the payload. The [client guide](ClientGuide.md#capability-negotiation) lists the flags that
it forces.

## Serializer options

The client takes its serializer options from `LspSerialization` in `Nickelony.Lsp.Protocol`. The message
options register the tolerant converters of every server message with the client's logger, so the session
factory builds them once per client. The payload options are one shared, read-only instance with lower-camel
member names, for the payloads that the client serializes itself.

## Child-process lifetime guard

The transport binds the server process to an `IChildProcessLifetimeGuard` of `Nickelony.Toolkit.Subprocess`.
On Windows, that guard places the process in a job object with kill-on-close, so a host crash does not strand
the server. The guard is injectable through `LanguageServerLaunchOptions.ChildProcessLifetimeGuardFactory`. On
other platforms, the default guard is a documented no-op. A host that wants the watchdog passes
`PlatformChildProcessGuard.WithWatchdog`. The guard has no logger. It reports a failure in its
`ChildProcessBindResult`, and the transport logs a `Failed` outcome at debug level and carries on, so a server
still runs without a guard.

## Client folder order

Like the provider, the client has one flat namespace, so its folders carry the structure, and
`FolderCycleGuardTests` fails a cycle between them. The layers read as the [provider folder
order](ProviderInternals.md#provider-folder-order) explains them. A folder names only folders on the lines
above it. `(root)` holds the types that the folders name, and `(composition)` holds the facade,
`ClientComposition` and `ClientTeardown`. `Connection` stands for the files directly in that folder, and
`Connection/Framing` is a folder of its own.

```text
Configuration, Transport
(root)
Connection/Framing, Handshake, Session
ServerMessages
Connection
Lifecycle
(composition)
```

## Test seams

A test reaches an internal point of the client in one of the three ways that [rule
T1](https://github.com/Nickelony/Toolkit/blob/main/CONVENTIONS.md#tests) defines.

- `StdioLanguageServerTransport` takes its child-process lifetime guard through
  `LanguageServerLaunchOptions.ChildProcessLifetimeGuardFactory`. The platform guard of
  `Nickelony.Toolkit.Subprocess` serves every transport that sets none, and nothing disposes it.
- A test of the client passes a guard of its own. A test of the job object creates its own guard and disposes
  it, which releases only that job.
- `LanguageServerClient` takes `LanguageServerClientTestHooks` as a constructor argument.

## Shared source

No language-server package links shared source. The client takes the local-path rules from the public API of
`Nickelony.Toolkit.LocalPaths` ([one home for a rule](ArchitectureNamespacesGuide.md#one-home-for-a-rule)). A project
that sees a package's internals through `InternalsVisibleTo`, such as its test project, must not link a copy
of one of that package's files either. Such a project would see two copies of each linked internal type. The
compiler then warns CS0436 at every use and binds to the project's own copy, which is a type distinct from the
package's.
