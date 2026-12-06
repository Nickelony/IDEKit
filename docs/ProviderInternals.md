# Provider internals

The framework-internal machinery of `Nickelony.Lsp.Provider` manages provider state, requests, documents and
workspace watching behind the public contracts. The types of that machinery are `internal` composition
details, not host API. The document tracker with its snapshots, leases and records, the per-document operation
scheduler and the change forwarding are not public. Only `FileWatchSpecification` crosses the package
boundary, as the profile member that names the files to watch. The [provider guide](ProviderGuide.md) lists
the public surface.

This page gives the design rationale for the composition, the lifecycle and the test seams. Two pages cover
the rest:

- The [request internals page](ProviderRequestsInternals.md) owns how the provider coordinates, debounces,
  schedules and runs its document requests, and how it maps their responses.
- The [document internals page](ProviderDocumentsInternals.md) owns how the provider tracks documents and
  their identity, saves and file operations, diagnostics, and workspace watching.

Host-facing contracts are documented in the package `README.md` files, the [consumer integration
guide](ConsumerIntegration.md), and the [provider authoring guide](ProviderAuthoring.md). This page covers
only what happens behind those contracts. The machinery of the client under the provider is in the [client
internals guide](ClientInternals.md).

## Provider composition

`LanguageServerFeatureProvider` builds one set of collaborators per session. Each collaborator reads what it
needs from `ProviderContext` or from a context record of its own, so no collaborator reads a field of the
provider. A public member of the provider guards its arguments, applies the disposal and path checks that
belong to it, and passes the call on.

- Each request-and-response feature has an internal `{Feature}Provider`, such as `HoverProvider`, that builds
  a `DocumentRequestDescriptor` and sends it through `DocumentRequestPipeline`. The pipeline ensures the
  connection, applies the capability gate, synchronizes the document, sends the request, and releases the
  temporary request lease.
- A request that a language package defines for its server takes the same path. `SendDocumentRequestAsync`
  turns the public `DocumentRequest<TResult>` into a descriptor over the raw `JsonElement` result, so the
  gate, the synchronization, the lanes and the fallback policy are the ones of the built-in features.
- The descriptor answers the fallback for a JSON `null` result. The delegates of the request run as
  caller-supplied code.
- The capability gate runs after the connection is ensured and before the document is synchronized, so an
  unsupported request is neither synchronized nor temporarily tracked. The gate cannot run before startup,
  because the negotiated capabilities exist only after the initialize handshake.
- The pipeline classifies the outcome from the request, not from the response value. A value-type response
  still returns the fallback when the request settles with the fallback outcome.
- A reference-type response that arrives as JSON `null` returns the fallback without reaching the parser.
- A parameter builder or response parser that throws propagates its exception unchanged, because those
  delegates are caller-supplied code.
- A position-scoped descriptor carries the caret offset. The pipeline clamps the offset to the document and
  converts it to the protocol position. The response parser receives the `RequestedDocument`, whose normalized
  path and line map are built once for the request.
- `MirroredDocumentSynchronizer` mirrors the tracked documents to the server: open, change, close and save. It
  reports what it did to a document through `DocumentSignals`. A save raises none of them, and the
  synchronizer calls no feature.
- `DocumentNotificationSender` sends the document notifications, `DocumentCloser` completes the closes, and
  `DocumentRequestReleaseRunner` releases the request leases. `DocumentRenameCoordinator` renames a tracked
  document and its server copy to a new path. `DocumentRestartReplayRunner` reopens the tracked documents
  after a restart.
- A send that fails with an `IOException` or `ObjectDisposedException` marks the tracked record closed through
  `TrackedSynchronization`, because the new session never saw the document. The next synchronization therefore
  opens it again.
- A send that a cancellation aborts leaves the record open with unknown content, because the server holds the
  document and may hold the canceled change. The next synchronization therefore sends the whole text as a
  change, even when it equals the tracked text. A close still sends `textDocument/didClose`.
- An open is sent without the cancellation token, so a committed open always reaches the connection.
- `DiagnosticsSource` and `SemanticTokensSource` react to those signals through the `IServerPayloadRefresher`
  contract. Each runs its refreshes through a `PerDocumentRequestCoordinator`. The diagnostics source keeps
  the mapping of a published payload and hands its pull side to a `DiagnosticsPullCoordinator`, which also
  keeps the last result id of each document.
- `DocumentRefreshDebouncer` decides when the sources start the refresh of a synchronized document, as [its
  section](ProviderRequestsInternals.md#documentrefreshdebouncer) describes.

The composition drives the sources in one order for each signal. A synchronized document refreshes its
semantic tokens before it pulls its diagnostics. An invalidated document cancels both in that order, and a
renamed document announces its diagnostics before its tokens.

## Provider folder order

The provider has one flat namespace, so its folders carry the structure, and `FolderCycleGuardTests` fails a
cycle between them. Each line below is a layer: a folder names only folders on the lines above it, and a
reference in a doc comment counts as a name.

The package root is two layers of its own. `(root)` holds the types that the folders name, and `(composition)`
holds the facade, the provider partials and the types that compose them. `Watching` stands for the files
directly in that folder, and `Watching/Changes` is a folder of its own.

A feature folder, such as `Completion/`, `Hover/` or `Navigation/`, holds the internal provider of that
feature, its response parser and its converters. `Markup/`, `Ranges/` and `TriggerCharacters/` hold only the rules
that several features share. `Composite/` holds the provider that serves a document from several providers. It talks to
them only through the provider contracts, so it names no feature folder, only the shared rules of `TriggerCharacters/`
and these types of the root: the lifecycle contract `ILanguageServerLifecycleTarget` with its `ServerTraceMode`, and
`WorkspaceFolderPathValidation`, which checks the path of a workspace folder change before a member is asked.

```text
Globs, Markup, Ranges, Tracking, TriggerCharacters
Editing
(root)
Composite, Scheduling, Session
Lifecycle, Watching/Changes
Mirroring, Watching
Pipeline
CodeLenses, Completion, Diagnostics, DocumentColors, DocumentHighlights, DocumentLinks, DocumentSymbols, FileOperations, Folding, Formatting, Hover, InlayHints, InlineCompletions, InlineValues, LinkedEditing, Navigation, Rename, SelectionRanges, SemanticTokens, SignatureHelp, Synchronization
CodeActions, Hierarchy, WorkspaceSymbols
(composition)
```

## `StartupState`

`StartupState` holds the startup flags, the consecutive start-failure count and the connection generations
that fence stale connection events. One lock serializes these values with every write to the provider state.
When a connection is lost, the startup-succeeded flag is cleared before the provider state changes. The
readiness check requires that flag, so the provider reports itself unavailable as soon as the connection is
gone, even while its state still reads ready. `ProviderLifecycleCoordinator` states that check once, as the
startup flag together with the client's readiness, and both the start path and the readiness snapshot read it.

## `ProviderLifecycleCoordinator`

`ProviderLifecycleCoordinator` runs the provider's startup and restart replay. One startup lock serializes
startup and restart, so concurrent callers share one recovery flow. The coordinator never starts from inside a
document's lane. A restart replays the tracked documents through per-document scheduler operations, and an
operation that queued one from inside itself would deadlock its own lane while it waits on the startup lock.

While the client is down, a document operation records a document locally only through the coordinator, which
decides and commits under the startup lock. The coordinator skips the commit while a start holds the lock,
while the client is ready, while the provider is starting or failed, or while a replay owns the tracked
records. A synchronization that only committed locally reports `CommittedLocally`, which is not a success. An
open therefore does not retry it, and a request counts the document as not synchronized.

The decision and the commit run under the startup lock. A start holds that lock from its replay snapshot to
its completion, so a start never takes a snapshot or completes between the two. Only a start that finds the
client down takes the snapshot. A commit made while the client is ready would never be replayed, so the
coordinator skips that case. The operation only tries the lock and never waits on it, because a wait would
deadlock the operation's own lane while the start replays through the same lanes.

The startup lock is never disposed. The semaphore allocates a kernel handle only when its wait handle is
requested, so skipping the disposal avoids racing a start that still releases the lock.

A start replays the documents that were tracked before it through `IDocumentReopener`, which the replay runner
implements. It then completes on the generation it started, resets the request timeout tracker for that
generation, and restores workspace watching through `IWorkspaceWatchRestorer`, which the workspace change
dispatcher implements. Both collaborators call back into the coordinator, so the composition attaches them
once, after it builds them and before it hands the provider out.

A start runs these phases in order. Each phase names the state it fences:

1. `TryLatchHardFailure` refuses a provider whose consecutive start failures reached the threshold, before the
   caller queues on the startup lock and again under it.
2. `TryReuseHealthyConnectionAsync` restores workspace watching on a started, ready connection without taking
   the lock.
3. `JoinSharedRestartAsync` makes every caller of a down connection wait for one restart. The restart runs
   without a caller token, so a canceled caller leaves the wait and the restart goes on for the others.
   Disposal ends it.
4. `TryJoinCompletedStartAsync` joins a start that completed while the caller waited for the lock.
5. `PrepareReopen` captures the documents a restart owes, or resumes the remainder of an interrupted replay.
6. `EnsureClientStartedAsync` starts the client if needed and reads the connection generation of its session.
7. `RecaptureReopenList` replaces a resumed remainder with the complete list when the start replaced the
   session that the remainder was captured for.
8. `ReplayTrackedDocumentsAsync` reopens the captured documents and keeps the unfinished remainder pending.
9. `SettleStartAsync` completes the start on the generation it read, resets the timeout tracker and restores
   workspace watching, or counts the attempt as failed.

The restart clears its shared task before it releases the startup lock. A caller that takes the lock next
therefore starts a restart of its own, and it never joins one that ended. A restart that faults after every
caller left has its fault read, so no unobserved task exception reaches the host.

A caller writes provider state only for an attempt that it owns. An attempt begins after the join check, where
the caller enters the `Starting` state. A caller canceled earlier writes nothing, so a start that completed
while it waited stays ready. A canceled owner marks the provider unavailable, unless its start had completed
and the connection is still ready. Restoring workspace watching observes the start's token. An owner canceled
during the baseline snapshot capture therefore releases the lock, and the next restore starts the watcher and
the capture again.

A restart reopens every leased document itself instead of waiting for each document's next request, because
the server pushes diagnostics for open documents that no request touches. The replay includes a document that
only a request holds, as [the request lease section](#request-leases-deferred-closes-and-restart-replay)
explains. The next start resumes an interrupted replay even when the client stayed ready.

## `StartupFailureReporter`

`StartupFailureReporter` logs every failed start: a persistent failure as an error and a transient one as a
warning. It reports a failure to the host through the startup-failed event only for the first transient
failure and the first persistent failure since the last successful start, because a successful start re-arms
both. The profile's messages word the report and never suppress it, so every claimed report is raised. A provider
with no client claims its persistent failure the same way.

## `ProviderLifetime` and `ProviderEvents`

`ProviderLifetime` claims the provider's one teardown. The first `Dispose` or `DisposeAsync` call wins
`TryBegin`, and a later caller waits for the teardown instead of returning while it continues. `Signal`
cancels the dispose token, and the disposed flag reads that token, so a collaborator that sees one sees the
other. The provider disposes its held refreshes first and signals next, so every collaborator stops admitting
work from that point on.

The token source is never disposed. A request that links its timeout token against a disposed source would
throw `ObjectDisposedException` where the documented disposal fallback belongs. `ClientLifetime` claims a
client's disposal the same way, but the two stay separate copies. `ClientLifetime` runs the teardown and
releases its source afterwards, whereas `ProviderLifetime` leaves the teardown to its caller and never
releases its source.

Both cancel their token through `CallbackContainment.TryCancel`. A callback registered on the token that
throws is logged, so it never skips the teardown that follows.

`ProviderEvents` holds the provider's event subscribers, and one lock orders subscribing, raising and closing.
After disposal began, it drops a handler that is added later, and a raise stops at the next handler boundary.
A raise copies the subscribers under the lock and invokes them outside it. No subscriber code therefore runs
while the lock is held, and a handler that throws does not stop the later ones. The provider closes the events
right after it signals the disposal, which releases every subscriber.

## `BackgroundFailurePolicy`

`BackgroundFailurePolicy` decides the log level of a failure in the provider's own background work, so every
site that logs one agrees. Detached tasks, the best-effort notifications of the document closes and the
per-document background requests all ask it. Each site classifies cancellation before it asks, because only
the caller knows who owns the token.

| Failure | Level | Why |
| --- | --- | --- |
| `ObjectDisposedException` after the provider started disposing | none | The provider is going away, so nobody reads the outcome. |
| `IOException`, or `ObjectDisposedException` while the provider is live | debug | The connection is lost, and the next call recovers or falls back. |
| Anything else | warning | Nothing expected it. |

## Provider state

The table lists how the provider enters each `LanguageServerFeatureProviderState` value and the methods that
write it. `ProviderLifecycleCoordinator` owns every listed method except two.
`StartupState.TryCompleteSuccessfulStart` belongs to `StartupState`, and `DisposeCore` belongs to
`LanguageServerFeatureProvider`.

| State | Entered when | Written by |
| --- | --- | --- |
| `Unavailable` | The provider is constructed. A start attempt fails below the failure threshold. The owner of a start is canceled before the start completes. The connection is lost or marked unhealthy, including by a failed workspace-change send. A document or request call fails with an `IOException` or `ObjectDisposedException` outside disposal. | `RegisterFailedStartupAttempt`, `EnsureConnectionStartedAsync`, `HandleClientConnectionUnavailable`, `MarkConnectionUnavailable` |
| `Starting` | A call holds the startup lock and finds no start that succeeded on the current generation, as on a cold start or a restart. | `EnsureConnectionStartedAsync` |
| `Ready` | A start completes on the current connection generation. | `StartupState.TryCompleteSuccessfulStart` |
| `Failed` | The consecutive start failures reach `MaxConsecutiveStartupFailures`, the restarts in `ServerRestartWindow` reach `MaxServerRestarts`, or a call finds no configured client. The provider stops starting until `RestartServerAsync` clears the counts or the provider is recreated. | `RegisterFailedStartupAttempt`, `RegisterRestartLimitReachedAsync`, `ReportClientUnavailableFailure`, `TryLatchHardFailure` |
| `Disposed` | The first `Dispose` or `DisposeAsync` call begins teardown. Later transitions are ignored. | `DisposeCore` |

A `RestartBudget` counts the starts after a server that exited or lost its connection. It does not count the
first start or a resumed replay on a ready client. A second `RestartBudget`, with the same limit and window,
counts the starts after a timeout-driven restart. A server that stays slow therefore ends in the failed state
with a `RestartLimitReached` report. A refused restart stops the client, which ends the last session's process
and leaves the client able to start another.

## Request leases, deferred closes, and restart replay

A request takes a request lease while it synchronizes its document. That happens only when the connection is
ready and the capability gate, if any, passes. A `finally` block releases the lease through
`DocumentRequestReleaseRunner`, so a canceled request still releases it. The release runs in the document's
lane and with no cancellation token.

The release runs first, so the record becomes eligible for the close it deferred and for the idle trim, and
both run in that same operation. The trim evicts idle records beyond
`LanguageServerFeatureProviderOptions.MaxTrackedIdleDocuments`. `DocumentCloser` closes the server copy of
each open record that the trim evicts, after that operation and while the client is ready.

`MirroredDocumentTracker.Close` reports `DocumentCloseOutcome.BusyWithRequests` when a close releases the last
open lease while a request lease remains. `DocumentCloser` then records the pending close and sends nothing.
The close completes at the first request release that leaves the record idle, and `textDocument/didClose` is
sent only while the client is ready.

An open of the document cancels the pending close. A rename carries the pending close to the new URI. The
release follows the record through every rename that lands while it runs, so the close completes through the
URI where the record stops. The follow has no hop limit, because a hop needs a rename that landed after the
previous hop read the URI.

A request that opens a document no host holds refreshes nothing. The host's first open lease on a record whose
server copy is open and holds the same text sends no notification, but it starts the refresh, because the host
shows the document for the first time. That record is one that only a request holds, an idle one, or one whose
close is deferred. A second open lease on a record that the host already holds signals nothing while the text
stays the same.

`PendingCloseTracker` remembers the pending closes. It lives beside the synchronizer and the closer, not
inside `MirroredDocumentTracker`, because the tracker would otherwise depend on scheduling and connection
policy. The tracker reports only the `BusyWithRequests` outcome of `Close` and the release paths. A claim and
the re-mark that can follow it are two calls, so a caller runs them inside the document's lane.

`DocumentNotificationSender` turns a synchronization directive into `textDocument/didOpen`, `didChange` or
`didClose`. A change carries the computed range under incremental synchronization, and the whole content under
full synchronization or without a range. A session that negotiated no synchronization mode has its changes
skipped. The first skipped change of a connection generation logs a warning, and the later ones log at debug
level, so the session does not log one warning per keystroke.

The open and the close follow the `openClose` option alone. The converter reads `textDocumentSync` as follows:

- The number form reads `openClose` as `false` for `None` and as `true` for the other kinds.
- The object form reads `openClose` as `false` unless the member is `true`.
- A server that advertises no `textDocumentSync` reads as `false`, because the specification's default is
  `None`.

The option is unset only in a snapshot that states nothing, and the sender skips both notifications only for
an explicit `false`. An open that the sender skips still starts the refresh of the document, because the
server answers requests by its URI. The number form of a kind other than `None` also asks for
`textDocument/didSave` without the text.

A start that finds the client not ready calls `MirroredDocumentTracker.PrepareForRestart`, which marks every
tracked record closed. The records that hold a lease are then replayed. The first pass replays them in the
tracker's enumeration order, which the code does not sort. Later passes sort by the comparer of the document
identity. A record that only request leases hold is replayed too, because the request retries once on the new
connection and asks the server about its document. That replay refreshes nothing, as the request's own open
does not. Each replay runs in its own lane, one record at a time, and skips a record that is untracked, holds
no lease any more, or is already open.

A rename that lands after the capture moves its record to a URI that the captured snapshots do not name. When
the captured list is done, the replay takes every record that holds a lease and is still closed, under the URI
it has now. It repeats until a pass finds none, so a renamed document is reopened under its new URI.

When a reopen fails, the replay stops and the start counts as failed:

- A reopen that fails with an `IOException` or `ObjectDisposedException` stops the replay.
- The failed record is marked closed, but it keeps its leases, so a later start can reopen it.
- The failed record and every record after it stay pending, and the start counts as a failed startup attempt.
- A later start resumes the pending records while the client is ready. Otherwise it captures the leased
  records again.

## Test seams

A test reaches an internal point of the provider in one of the three ways that [rule
T1](https://github.com/Nickelony/Toolkit/blob/main/CONVENTIONS.md#tests) defines.

- `LanguageServerFeatureProvider` takes the workspace file watcher factory and the snapshot tracker factory
  through its internal constructor, so the framework's tests substitute the watching engine and the
  tracked-snapshot engine.
- The provider exposes `TestHooks` with the startup lock wait, the local commit and the document signals.
- `FileWatcher` and `FileSnapshotTracker` of the file watching package take their test hooks through an object
  initializer.
