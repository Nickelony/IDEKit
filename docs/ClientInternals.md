# Client internals

The framework-internal machinery of `Nickelony.Lsp.Client` manages connection sessions, server messages,
requests, settings and teardown behind the public contracts. This guide gives the design rationale for that
machinery. The types it describes are `internal` composition details, not host API, and the
[client guide](ClientGuide.md) lists the public surface.

Host-facing contracts are documented in the package `README.md` file and the
[consumer integration guide](ConsumerIntegration.md). This guide is only about what happens behind those
contracts. The machinery of the provider on top of the client is in the
[provider internals guide](ProviderInternals.md).

## `ClientComposition`, `StartupCoordinator` and `HandshakeRunner`

`ClientComposition` builds the collaborators of one client from the values that the `LanguageServerClient`
constructor validated, and the client reaches them through it. A collaborator test builds the same composition
around its own owner callbacks, so the wiring exists once. The collaborators call back into the client through
delegates that read the client when they run, not while the composition is built.

`StartupCoordinator` sequences one startup attempt. `EnsureStartedAsync` returns a ready
`LanguageServerStartupResult` at once for a ready client and starts no process. Otherwise it takes the
single-permit start lock, and a caller that waits for the lock checks readiness again. When an earlier start
succeeded, the waiting caller reuses that session and gets a ready result. When the earlier start failed, the
waiting caller starts its own attempt and gets that attempt's result, so a result never carries the failure of
another caller's attempt.

An attempt that fails, is canceled or times out disposes the session it created, and an attempt that failed
with an exception returns it as the `Exception` of its result. A caller that is canceled while it waits for
the lock has no attempt, so it throws `OperationCanceledException` and leaves the active session alone, and
disposal ends such a wait with a result that is not ready and has no failure.

Only disposal ends a call with a result that is not ready and has no failure. A server that exits during
startup fails the attempt with a `LanguageServerConnectionUnavailableException` that names the exit code,
whichever step met the exit: the check right after the session is activated, the `initialize` request that the
loss ended, or the handshake that found its session invalidated. A lost connection closes a moment before its
process reports the exit, so the attempt waits a short grace for the exit code, except under a disposal, which
does not wait. A server that exceeded an output bound reports that bound instead, and a server's error answer
to a request stays that answer even when the process exits after it.

`HandshakeRunner` completes the handshake of an activated session: the refresh of the settings snapshot, the
initialize request, the capability capture, the `initialized` notification, the host's session-start notifications,
the settings push and the readiness publication. The first refresh comes before the initialize request, so a
configuration request that the server sends right after `initialized` is answered with the settings of this start.
Each publication is fenced on the connection generation, so a session that was
invalidated meanwhile is not reported as ready. `SessionStartNotificationBuilder` runs the host's factory and
serializes the payloads before anything is sent, so a factory or payload fault is logged and the start goes on
without those notifications.

## `ConnectionSessionFactory`

`ConnectionSessionFactory` assembles a connection session around the connection that the client's transport
returns:

1. `Create` makes the session with the next connection generation.
2. `AttachJsonRpc` adds the message handler, the RPC target and the JSON-RPC instance,
   registers the host handlers of `LanguageServerClientHooks.ServerMessages` on that instance, one `HostServerMessageTarget`
   for each method name, and subscribes to the exit of the server process.
3. `StartListening` starts the JSON-RPC listener and the standard-error loop.

`StartupCoordinator` runs these steps itself, because it checks for disposal after creating the session
and for an early process exit after activating it.
The factory reports a process exit or a disconnect only by calling the handler it receives for that event.

## `ConnectionSessionSupervisor` and `FailedSessionDisposer`

`ConnectionSessionSupervisor` handles the failure of the active connection session. It reports an unexpected
process exit or JSON-RPC disconnect and detaches the affected session. `FailedSessionDisposer` then disposes
it in the background after every earlier disposal, so a slow teardown cannot block the connection thread that
reported the failure, and two failures never tear down their resources at the same time. A session that fails
during startup is disposed before `EnsureStartedAsync` returns, except a session that the supervisor already
detached for a process exit or a disconnect: it went to `FailedSessionDisposer`, so its disposal can finish
after the call returns.

## `SessionTeardown`

`SessionTeardown` disposes one connection session. For a session whose channel the client can observe (a
running process, or a connection that has no process) it sends the `shutdown` request and then the `exit`
notification without parameters, each bounded by the configured shutdown request timeout. It waits a short grace period for a
voluntary exit and forces termination only when the server did not exit. A session disposed before its
JSON-RPC instance was attached has no graceful channel, so its live process is terminated directly.

A sent message has only reached the outbound pipe of the client's message handler, which an
`OutboundStreamForwarder` copies to the connection's write stream. The handler and the forwarder leave both
streams open for the connection to release, and the release closes them, so after disposing the JSON-RPC
instance and the handler, teardown waits for that copy to finish before it releases the connection.

The exit dispatch and this wait share one shutdown request timeout, which starts when the exit notification is
dispatched, so the graceful sequence costs at most two timeouts plus the exit grace period. A write stream
that stops draining loses what the copy has not written yet.

A failure in one stage is logged and never skips the release of the connection or the wait for the background
loops, which the dispose timeout bounds. A second disposal of the same session sends no further messages and
disposes the connection again, which `ILanguageServerConnection` requires `DisposeAsync` to tolerate.

## `ClientLifetime` and `ClientTeardown`

`ClientLifetime` owns the disposed flag, the cancellation token, the disposal budget and the completion of one
client's disposal. The first `Dispose` or `DisposeAsync` call claims disposal, sets the flag and runs the
teardown. A later caller receives the completion of that teardown instead of returning while it continues, and
the completion is set even when the teardown throws. The collaborators read the flag and the token through the
lifetime, so one value serves the facade, the sender, the supervisor, the standard-error reader and the
background loops.

`ClientTeardown` runs the ordered shutdown: the signal channels and subscribers complete, the lifetime is
canceled, the active session and the queued cleanup of failed sessions are disposed, the server-message loops
finish, and the start lock is disposed last, while it is held. Every stage spends from the one disposal budget
(`LanguageServerClientOptions.DisposeWaitTimeout`). A stage that does not finish within it, or that finds the
budget already used up, is reported and observed, so a later fault is logged instead of surfacing as an
unobserved task exception. The loop records and the cancellation source are released even when a stage throws.

## Standard error

`StandardErrorReader` reads the server's standard error line by line for a session that has a process.
Each non-blank line goes to the debug log as `[LS stderr]`, and the session keeps the last five lines. A kept
line is trimmed and cut to 200 characters plus an ellipsis. A startup, initialization, shutdown, or unexpected
exit or disconnect failure logs the kept lines in one warning, joined with ` | `.

No public member returns these lines. `ConnectionSession` is internal, so a host reads them only in its logs.

## Bounds on server output

`BoundedLineReader` reads the standard error, so a line that passes `MaxStandardErrorLineCharacters` without a
line break fails the read instead of growing one string. `ConnectionSessionFactory.CreateMessageHandler` wraps
the read stream of the connection in a `FrameBoundedReadStream`, which tracks the header lines of each frame
as the bytes pass and throws as soon as the announced size, header block included, passes `MaxFrameBytes`. The
message handler has buffered the header block and one read by then, and no content.

The stream reads one `Content-Length` line per frame, in its plain form: digits with optional spaces or tabs
around them, under the name in any letter case. StreamJsonRpc also reads a sign and other whitespace, matches
the name in one letter case only and keeps the last of several lines, so the stream fails any other form, a
second line and a line past its tracked window instead of counting a length the handler does not read. All of
these failures are a `ServerOutputLimitException`, an `IOException` whose message names the option.

`ConnectionSession.ServerOutputFailure` keeps the first such failure, and the stream records it before it
throws. A request or a startup attempt that fails with the loss of the connection therefore reports the bound
as its cause: `ProtocolSender` passes it as the inner exception of the
`LanguageServerConnectionUnavailableException`, and `StartupCoordinator` returns it as the `Exception` of the
start.

A frame failure arrives at the supervisor as the JSON-RPC disconnect that carries it, and a line failure as
`HandleServerOutputLimit`, which detaches and disposes the session as a disconnect does. Both log at error
level. `LoggedServerText.Cut` cuts the server text of a log line to `MaxLoggedTextCharacters` and appends the
length it cut. The provider cuts with `TextTruncator` of `Nickelony.CodeKit.Text`, which writes the same note,
because the client references no `CodeKit` package.

## `ConnectionState`

`ConnectionState` publishes the immutable capability snapshot the public surface reads. The snapshot carries a
connection generation. Publishing a capability update is fenced on that generation, so a stale session cannot
republish readiness. `IsReady`, `ConnectionGeneration`, and `NegotiatedCapabilities` all read a single
snapshot reference, so a reader never observes a half-updated capability set.

`NegotiatedServerCapabilitiesConversion` turns the initialize response into that capability set before
`ConnectionState` publishes it. It rejects a response without a capabilities payload, a position encoding
other than UTF-16, and a server without text synchronization when the client requires it, each with a
`NotSupportedException` that startup reports as an initialization failure.

Marking a generation unhealthy republishes the default snapshot for that generation and records an
invalidation marker, which makes a second mark a no-op and stops a late startup completion from republishing
the generation as ready.

Each new connection session takes the next generation from `NextConnectionGeneration`, an interlocked counter,
so a restart never reuses a generation. The first session is generation 1, and generation 0 means that no
connection exists. `TryMarkConnectionUnhealthy` returns `false` for a generation that does not own the
published snapshot, so a stale value cannot invalidate a newer connection.

## `ServerMessageRouter`

`ServerMessageRouter` routes the diagnostics payloads and refresh requests that the server sends to the
client's subscribers through a chain of background loops.

- `DiagnosticsCoalescer` keeps the newest payload per connection generation and document identity, which is
  the normalized local path for a file URI and the raw URI text for any other document, and it forwards a
  payload only while its generation still accepts server messages.
- `ServerMessageDispatcher` delivers the pending refreshes in the order of `ServerRefreshKind`, then the pending
  diagnostics of every document, whose generation it checks again before delivery.
- Repeated refresh requests collapse into one flag per kind, and a newer payload for a document replaces the
  queued one.
- `ServerMessageSubscriberSet` holds the subscribers of the client's server-message events and delivers each
  message to the subscribers of its kind, so the events add and remove their handlers there and the router
  only routes.
- A subscriber set drains each subscriber on its own background work item, so a subscriber sees one callback
  at a time, and a handler that throws is logged without stopping the later subscribers.
- A `DrainWorker` runs each loop and wakes it on a bounded channel of capacity one,
  so bursty notifications collapse to one wake-up instead of an ever-growing queue.
- A pass takes its snapshot of the pending payloads through the dictionary's own `ToArray`, which stays
  correct while payloads are queued from other threads. A copy that sizes its array from the count would throw
  when a payload arrives in between, and the exception would end the loop.
- Both are observed background loops; an unexpected termination marks the connection unhealthy rather
  than recreating locally, because only a fresh session can guarantee that no queued delivery was lost.

Disposal completes the server-message dispatcher and then the diagnostics coalescer, which drops what is still
queued, and then completes the subscriber sets, which drops the deliveries that have not started. A handler
that already started runs to completion, and a server message that arrives after completion is dropped.

### Partial results

`PartialResultTracker` keeps one subscriber per partial-result token, and the subscriber set owns it. The
subscribers of the events drain on background work items, but a partial result is delivered inline, because
StreamJsonRpc can complete a request before the handler of an earlier notification ran, so a queued delivery
could reach its handler after the response completed the request.

- `TolerantSystemTextJsonFormatter` decodes the messages in the order the server sent them, on the thread that reads
  the connection. It hands the token and the value of each `$/progress` notification to the delivery that
  `ConnectionSessionFactory` gives it, which drops the value for a generation that has stopped accepting server messages.
- `ClientRpcTarget.Progress` then does nothing for a token that has a subscriber, so the progress hook never receives
  a partial result.
- A handler that throws is logged and a value that does not read as the subscription's type is dropped, so one value
  costs one value.

## `ProtocolSender`

`ProtocolSender` owns request/notification dispatch to the active session.

A server that answers a request with the `RequestCancelled` error (`-32800`) while the caller did not cancel
it surfaces as `LanguageServerRequestRejectedException` with that code, although StreamJsonRpc completes such
a request as a canceled task. The provider's request runner answers it with the fallback value, as it does
`ContentModified`, and the per-document refreshes retry it. The caller's own cancellation still throws
`OperationCanceledException`.

## `SettingsSnapshotCache`

`SettingsSnapshotCache` holds the host settings as one serialized snapshot that the
`workspace/didChangeConfiguration` push and the server's `workspace/configuration` requests share. The
settings factory runs synchronously on the JSON-RPC read loop under the snapshot lock, so the host factory
must be cheap, non-blocking, and must not re-enter the client. `ProtocolSender.PushSettingsAsync` refreshes
the snapshot from the factory before it sends, and contains a factory fault by logging it and skipping the
push, whereas the initialize handshake lets the same fault fail the startup attempt.

## `BackgroundTaskObserver`

`BackgroundTaskObserver` logs the late fault of a task whose caller stopped waiting, at debug level, through
`TaskFaultObserver`, so the fault does not surface as an unobserved exception. It also reports a background
loop that ends while the client is active: one warning per loop, and the connection is marked unhealthy. It
records the reported loops, so disposal logs no second warning for them.

## Handshake payloads

`WorkspaceRoots` normalizes the host's root folders once, so the host providers, the `rootUri`, the
workspace folders, and the log text all read the same normalized paths. `InitializeParamsBuilder` builds the
`InitializeParams` record from the roots and the providers, and `ClientCapabilitiesBuilder` rewrites the
host's capabilities into the payload; the [client guide](ClientGuide.md#capability-negotiation) lists the
flags it forces.

## Serializer options

The client takes its serializer options from `LspSerialization` in `Nickelony.Lsp.Protocol`. The message
options register the tolerant converters of every server message with the client's logger, so the session
factory builds them once per client. The payload options are one shared, read-only instance with lower-camel
member names, for the payloads the client serializes itself.

## Child-process lifetime guard

The transport binds the server process to an `IChildProcessLifetimeGuard` of `Nickelony.Toolkit.Subprocess`,
which on Windows places the process in a job object with kill-on-close, so a host crash does not strand the
server. The guard is injectable (`LanguageServerLaunchOptions.ChildProcessLifetimeGuardFactory`); non-Windows
platforms default to a documented no-op, and a host passes `PlatformChildProcessGuard.WithWatchdog` to get the
watchdog. The guard has no logger: it reports a failure in its `ChildProcessBindResult`, and the transport
logs a `Failed` outcome at the debug level and carries on, so a server without a guard still runs.

## Client folder order

The client has one flat namespace too, so its folders carry the structure and `FolderCycleGuardTests` fails a
cycle between them. The layers read as the [provider folder order](ProviderInternals.md#provider-folder-order)
explains them: a folder names only folders on the lines above it, `(root)` holds the types that the folders
name, and `(composition)` holds the facade, `ClientComposition` and `ClientTeardown`. `Connection` stands for
the files directly in that folder, and `Connection/Framing` is a folder of its own.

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

A test reaches an internal point of the client in one of the three ways that
[rule T1](https://github.com/Nickelony/Toolkit/blob/main/CONVENTIONS.md#tests) defines.

- `StdioLanguageServerTransport` takes its child-process lifetime guard through
  `LanguageServerLaunchOptions.ChildProcessLifetimeGuardFactory`, and the platform guard of
  `Nickelony.Toolkit.Subprocess` serves every transport that sets none and nothing disposes it.
- A test of the client passes a guard of its own, and a test of the job object creates its own and disposes
  it, which releases only that job.
- `LanguageServerClient` takes `LanguageServerClientTestHooks` as a constructor argument.

## Shared source

No language-server package links shared source: the client takes the local-path rules from the public API of
`Nickelony.Toolkit.LocalPaths` ([one home for a rule](ArchitectureGuide.md#one-home-for-a-rule)). A project
that sees a package's internals through `InternalsVisibleTo`, such as its test project, must not link a copy
of one of that package's files either. The project would then see two copies of each linked internal type, and
the compiler warns CS0436 at every use and binds it to the project's own copy, a type distinct from the
package's.
