# Provider internals

The framework-internal machinery of `Nickelony.Lsp.Provider` manages provider state, requests, documents, and
workspace watching behind the public contracts. This guide gives the design rationale for that machinery. The
types it describes are `internal` composition details, not host API: the document tracker with its snapshots,
leases and records, the per-document operation scheduler and the change forwarding are not surface, and only
`FileWatchSpecification` crosses the package boundary, as the profile member that names the files to watch.
The [provider guide](ProviderGuide.md) lists the public surface.

- The [request internals page](ProviderRequestsInternals.md) owns how the provider coordinates, debounces,
  schedules and runs its document requests, and how it maps their responses.
- The [document internals page](ProviderDocumentsInternals.md) owns how the provider tracks documents and
  their identity, saves and file operations, diagnostics, and workspace watching.

Host-facing contracts are documented in the package `README.md` files, the
[consumer integration guide](ConsumerIntegration.md), and the
[provider authoring guide](ProviderAuthoring.md). This guide is only about what happens behind those
contracts. The machinery of the client under the provider is in the
[client internals guide](ClientInternals.md).

## Provider composition

`LanguageServerFeatureProvider` builds one set of collaborators per session. Each reads what it needs from
`ProviderContext` or from a context record of its own, so no collaborator reads a field of the provider. A
public member of the provider guards its arguments, applies the disposal and path checks that belong to it,
and passes the call on.

- Each request-and-response feature has an internal `{Feature}Provider`, such as `HoverProvider`, that builds
  a `DocumentRequestDescriptor` and sends it through `DocumentRequestPipeline`. The pipeline ensures the
  connection, applies the capability gate, synchronizes the document, sends the request, and releases the
  temporary request lease.
- A request that a language package defines for its server takes the same path. `SendDocumentRequestAsync` turns the
  public `DocumentRequest<TResult>` into a descriptor over the raw `JsonElement` result and hands it to the pipeline,
  so the gate, the synchronization, the lanes and the fallback policy are the ones of the built-in features. The
  descriptor answers the fallback for a JSON `null` result, and the delegates of the request run as caller-supplied code.
- The capability gate runs after the connection is ensured and before the document is synchronized, so an
  unsupported request is neither synchronized nor temporarily tracked. It cannot run before startup, because
  the negotiated capabilities exist only after the initialize handshake.
- The pipeline classifies the outcome from the request, not from the response value, so a value-type response
  still returns the fallback when the request settles with the fallback outcome.
- A reference-type response that arrives as JSON `null` returns the fallback without reaching the parser.
- A parameter builder or response parser that throws propagates unchanged, because those delegates are
  caller-supplied code.
- A position-scoped descriptor carries the caret offset, which the pipeline clamps to the document and
  converts to the protocol position, and the response parser receives the `RequestedDocument`: its normalized
  path and its line map, built once for the request.
- `MirroredDocumentSynchronizer` mirrors the tracked documents to the server: open, change, close and save. It
  reports what it did to a document through `DocumentSignals`, which a save does not raise, and calls no
  feature.
- `DocumentNotificationSender` sends its notifications, `DocumentCloser` completes its closes, and
  `DocumentRequestReleaseRunner` releases the request leases. `DocumentRenameCoordinator` renames a tracked
  document and its server copy to a new path, and `DocumentRestartReplayRunner` reopens the tracked documents
  after a restart.
- A send that fails with an `IOException` or `ObjectDisposedException` marks the tracked record closed through
  `TrackedSynchronization`, because the new session never saw the document, so the next synchronization opens
  it again. A send that a cancellation aborts leaves the record open with unknown content, because the server
  holds the document and may hold the canceled change: the next synchronization sends the whole text as a
  change, even when it equals the tracked text, and a close still sends `textDocument/didClose`. An open is
  sent without the cancellation token, so a committed open always reaches the connection.
- `DiagnosticsSource` and `SemanticTokensSource` react to those signals through the `IServerPayloadRefresher`
  contract, and each runs its refreshes through a `PerDocumentRequestCoordinator`. The diagnostics source
  keeps the mapping of a published payload and hands its pull side to a `DiagnosticsPullCoordinator`, which
  also threads each document's last result id.
- `DocumentRefreshDebouncer` decides when the sources start the refresh of a synchronized document, as
  [its section](ProviderRequestsInternals.md#documentrefreshdebouncer) describes.

The composition drives the sources in one order per signal: a synchronized document refreshes its semantic
tokens before it pulls its diagnostics, an invalidated document cancels both in that order, and a renamed
document announces its diagnostics before its tokens.

## Provider folder order

The provider has one flat namespace, so its folders carry the structure and `FolderCycleGuardTests` fails a
cycle between them. Each line below is a layer: a folder names only folders on the lines above it, and a
reference in a doc comment counts as a name. The package root is two layers of its own: `(root)` holds the
types that the folders name, and `(composition)` holds the facade, the provider partials and the types that
compose them. `Watching` stands for the files directly in that folder, and `Watching/Changes` is a folder of
its own. A feature folder (`Completion/`, `Hover/`, `Navigation/` and so on) holds the internal provider of
that feature, its response parser and its converters, and `Markup/` and `Ranges/` hold only the rules several
features share. `Composite/` holds the provider that serves a document from several providers, and it talks to
them only through the provider contract, so it names no other folder.

```text
ClientCapabilities, Composite, Globs, Markup, Ranges, Tracking
Editing
(root)
Scheduling, Session
Lifecycle, Watching/Changes
Mirroring, Watching
Pipeline
CodeLenses, Completion, Diagnostics, DocumentColors, DocumentHighlights, DocumentLinks, DocumentSymbols, FileOperations, Folding, Formatting, Hover, InlayHints, InlineCompletions, InlineValues, LinkedEditing, Navigation, Rename, SelectionRanges, SemanticTokens, SignatureHelp, Synchronization
CodeActions, Hierarchy, WorkspaceSymbols
(composition)
```

## `StartupState`

`StartupState` holds the startup flags, the consecutive start-failure count, and the connection generations
that fence stale connection events. It serializes them with every write to the provider state under one lock.
When a connection is lost, the startup-succeeded flag is cleared before the provider state changes, and the
readiness check requires that flag. The provider therefore reports itself unavailable as soon as the
connection is gone, even while its state still reads ready. The coordinator states that check once, as the
startup flag together with the client's readiness, and both the start path and the readiness snapshot read it.

## `ProviderLifecycleCoordinator`

`ProviderLifecycleCoordinator` runs the provider's startup and restart replay. One startup lock serializes
startup and restart, so concurrent callers share one recovery flow. It never starts from inside a document's
lane: a restart replays the tracked documents through per-document scheduler operations, and an operation
that queued one from inside itself would deadlock its own lane while it waits on the startup lock.

While the client is down, a document operation records a document locally only through the coordinator, which
decides and commits under the startup lock. It skips the commit while a start holds the lock, the client is
ready, the provider is starting or failed, or a replay owns the tracked records. A synchronization that only
committed locally reports that outcome, so an open does not retry it and a request counts the document as not
synchronized.

A start holds the lock from
its replay snapshot to its completion, so it never snapshots between the decision and the commit. Only a start
that finds the client down takes the snapshot, so a commit made while the client is ready would never be
replayed. The operation only tries the lock and never waits on it.

The startup lock is never disposed. The semaphore allocates a kernel handle only when its wait handle is
requested, so skipping the disposal avoids racing a start that still releases it.

A start replays the documents that were tracked before it through `IDocumentReopener` (the replay runner),
then completes on the generation it started, resets the request timeout tracker for that generation and
restores workspace watching through `IWorkspaceWatchRestorer` (the workspace change dispatcher). Both call
back into the coordinator, so the composition attaches them once, after it built them and before it hands the
provider out.

A start runs these phases in order, and each member documents the state it fences:

1. `TryLatchHardFailure` refuses a provider whose consecutive start failures reached the threshold, before the
   caller queues on the startup lock and again under it.
2. `TryReuseHealthyConnectionAsync` restores workspace watching on a started, ready connection without taking
   the lock.
3. `JoinSharedRestartAsync` makes every caller of a down connection wait for one restart that runs without a
   caller token, so a canceled caller leaves the wait and the restart goes on for the others; disposal ends it. The
   restart clears its shared task before it releases the startup lock, so a caller that takes the lock next starts
   a restart of its own and never joins one that ended. A restart that faults after every caller left has its fault
   read, so no unobserved task exception reaches the host.
4. `TryJoinCompletedStartAsync` joins a start that completed while the caller waited for the lock.
5. `PrepareReopen` captures the documents a restart owes, or resumes the remainder of an interrupted replay.
6. `EnsureClientStartedAsync` starts the client if needed and reads the connection generation of its session.
7. `RecaptureReopenList` replaces a resumed remainder with the complete list when the start replaced the
   session the remainder was captured for.
8. `ReplayTrackedDocumentsAsync` reopens the captured documents and keeps the unfinished remainder pending.
9. `SettleStartAsync` completes the start on the generation it read, resets the timeout tracker and restores
   workspace watching, or counts the attempt as failed.

A caller writes provider state only for an attempt it owns, which begins after the join check, where the
caller enters the `Starting` state. A caller canceled earlier writes nothing, so a start that completed while
it waited stays ready. A canceled owner marks the provider unavailable unless its own start had already
completed. Restoring workspace watching observes the start's token, so an owner canceled during the baseline
snapshot capture releases the lock, and the next restore starts the watcher and the capture again.

A restart reopens every leased document itself instead of waiting for each document's next request, because
the server pushes diagnostics for open documents that no request touches. The replay includes a document that
only a request holds, as [the request lease section](#request-leases-deferred-closes-and-restart-replay)
explains. The next start resumes an interrupted replay even when the client stayed ready.

## `StartupFailureReporter`

`StartupFailureReporter` logs every failed start, a persistent failure as an error and a transient one as a
warning. It reports a failure to the host through the startup-failed event only for the first transient
failure and the first persistent failure since the last successful start, because a successful start re-arms
both. The report is claimed before the language package's message hook runs, so a blank message or a fault in
the hook uses up the report of its persistence. A provider with no client reports its persistent failure
through the same claim.

## `ProviderLifetime` and `ProviderEvents`

`ProviderLifetime` claims the provider's one teardown. The first `Dispose` or `DisposeAsync` call wins
`TryBegin`, and a later caller waits for the teardown instead of returning while it continues. `Signal`
cancels the dispose token, and the disposed flag reads that token, so a collaborator that sees one sees the
other. The provider signals first in its teardown, so every collaborator stops admitting work from that point
on.

The token source is never disposed: a request that links its timeout token against a disposed source would
throw `ObjectDisposedException` where the documented disposal fallback belongs. `ClientLifetime` claims a
client's disposal the same way, and the two stay separate copies, because `ClientLifetime` runs the teardown
and releases its source afterwards, whereas `ProviderLifetime` leaves the teardown to its caller and never
releases its source. Both cancel their token through `CallbackContainment.TryCancel`, so a callback registered
on it that throws is logged and never skips the teardown that follows.

`ProviderEvents` holds the provider's event subscribers, and one lock orders subscribing, raising and closing.
After disposal began, it drops a handler that is added later, and a raise stops at the next handler boundary.
A raise copies the subscribers under the lock and invokes them outside it, so no subscriber code runs while
the lock is held and a handler that throws does not stop the later ones. The provider closes the events right
after it signals the disposal, which releases every subscriber.

## `BackgroundFailurePolicy`

`BackgroundFailurePolicy` decides the log level of a failure in the provider's own background work, so every
site that logs one agrees: detached tasks, the best-effort notifications of the document closes and the
per-document background requests all ask it. Each site classifies cancellation before it asks, because only
the caller knows who owns the token.

| Failure | Level | Why |
| --- | --- | --- |
| `ObjectDisposedException` after the provider started disposing | none | The provider is going away, so nobody reads the outcome. |
| `IOException`, or `ObjectDisposedException` while the provider is live | debug | The connection is lost, and the next call recovers or falls back. |
| Anything else | warning | Nothing expected it. |

## Provider state

The table lists how the provider enters each `LanguageServerFeatureProviderState` value, and which methods
write it. `ProviderLifecycleCoordinator` owns every listed method except
`StartupState.TryCompleteSuccessfulStart` and `DisposeCore`, which belong to `StartupState` and
`LanguageServerFeatureProvider`.

| State | Entered when | Written by |
| --- | --- | --- |
| `Unavailable` | The provider is constructed. A start attempt fails below the failure threshold, or its owner is canceled before the start completed. The connection is lost or marked unhealthy, including by a failed workspace-change send. A document or request call fails with an `IOException` or `ObjectDisposedException` outside disposal. | `RegisterFailedStartupAttempt`, `EnsureConnectionStartedAsync`, `HandleClientConnectionUnavailable`, `MarkConnectionUnavailable` |
| `Starting` | A call holds the startup lock and finds no start that succeeded on the current generation, as on a cold start or a restart. | `EnsureConnectionStartedAsync` |
| `Ready` | A start completes on the current connection generation. | `StartupState.TryCompleteSuccessfulStart` |
| `Failed` | The consecutive start failures reach `HardStartupFailureThreshold`, the restarts in `ServerRestartWindow` reach `MaxServerRestarts` (a `RestartBudget` counts the starts after a server that exited or lost its connection, and not the first start or a resumed replay; a second `RestartBudget`, with the same limit and window, counts the starts after a timeout-driven restart, so a server that stays slow ends in the failed state with a `RestartLimitReached` report), or a call finds no configured client. The provider stops starting until `RestartServerAsync` clears the counts or it is recreated, and a refused restart stops the client, which ends the last session's process and leaves the client able to start another. | `RegisterFailedStartupAttempt`, `RegisterRestartLimitReachedAsync`, `ReportMissingClientFailure`, `TryLatchHardFailure` |
| `Disposed` | The first `Dispose` or `DisposeAsync` call begins teardown. Later transitions are ignored. | `DisposeCore` |

## Request leases, deferred closes, and restart replay

A request takes a request lease while it synchronizes its document, which happens only when the connection is
ready and the capability gate, if any, passes. A `finally` block releases the lease through
`DocumentRequestReleaseRunner`, so a canceled request still releases it, in the document's lane and
with no cancellation token.

The release comes first, so the record becomes eligible for the close it deferred
and for the idle trim, and both run in that operation. The trim evicts idle records beyond
`LanguageServerFeatureProviderOptions.MaxTrackedIdleDocuments`, and `DocumentCloser` closes the server copy of
each open record it evicts, after that operation and while the client is ready.

`MirroredDocumentTracker.Close` reports `DocumentCloseOutcome.BusyWithRequests` when a close releases the
last open lease while a request lease remains. `DocumentCloser` then records the pending close and
sends nothing. The close completes at the first request release that leaves the record idle, and
`textDocument/didClose` is sent only while the client is ready.

An open of the document cancels the pending close. A rename carries it to the new URI, and the release
follows the record through every rename that lands while it runs, so the close completes through the URI
where the record stops. The follow has no hop limit, because a hop needs a rename that landed after the
previous hop read the URI.

A request's open of a document no host holds refreshes nothing. The host's first open lease on a record whose
server copy is open and holds the same text sends no notification and starts the refresh, because the host
shows the document for the first time. That record is one that only a request holds, an idle one, or one whose
close is deferred. A second open lease on a record the host already holds signals nothing while the text stays
the same.

`PendingCloseTracker` remembers the pending closes. It lives beside the synchronizer and the closer rather
than inside `MirroredDocumentTracker`, because the tracker would otherwise depend on scheduling and connection
policy, so the tracker reports only the `BusyWithRequests` outcome of `Close` and the release paths. A claim
and the re-mark that can follow it are two calls, so a caller runs them inside the document's lane.

`DocumentNotificationSender` turns a synchronization directive into `textDocument/didOpen`, `didChange` or
`didClose`. A change carries the computed range under incremental synchronization, and the whole content under
full synchronization or without a range. A session that negotiated no synchronization mode has its changes
skipped: the first skipped change of a connection generation logs a warning, and the later ones log at debug
level, so the session does not log one warning per keystroke.

The open and the close follow the `openClose` option alone. The converter reads the number form of
`textDocumentSync` as `false` for `None` and `true` for the other kinds, reads the object form as `false` when
the member is absent, and reads a server that advertises no `textDocumentSync` as `false` too, because the
specification's default is `None`. The option is unset only in a snapshot that states nothing. The sender
skips both notifications only for an explicit `false`. An open that the sender skips still starts the refresh
of the document, because the server answers requests by its URI. The number form of a kind other than `None`
also asks for `textDocument/didSave` without the text.

A start that finds the client not ready calls `MirroredDocumentTracker.PrepareForRestart`, which marks every
tracked record closed. The records that hold a lease are replayed, in the tracker's enumeration order, which the
code does not sort. A record that only request leases hold is replayed too, because the request retries once on
the new connection and asks the server about its document. That replay refreshes nothing, as the request's own
open does not. Each replay runs in its own lane, one record at a time, and skips a record that is untracked,
holds no lease any more, or is already open.

A rename that lands after the capture moves its record to a URI the captured snapshots do not name. When the
captured list is done, the replay takes every record that holds a lease and is still closed, under the URI it
has now, and repeats until a pass finds none, so a renamed document is reopened under its new URI.

- A reopen that fails with an `IOException` or `ObjectDisposedException` stops the replay.
- The failed record is marked closed, but it keeps its leases, so a later start can reopen it.
- The failed record and every record after it stay pending, and the start counts as a failed startup attempt.
- A later start resumes the pending records while the client is ready, and otherwise captures the leased
  records again.

## Test seams

A test reaches an internal point of the provider in one of the three ways that
[rule T1](https://github.com/Nickelony/Toolkit/blob/main/CONVENTIONS.md#tests) defines.

- `LanguageServerFeatureProvider` takes the workspace file watcher factory and the snapshot tracker factory
  through its internal constructor, so the framework's tests substitute the watching engine and the
  tracked-snapshot engine.
- The provider exposes `TestHooks` with the startup lock wait, the local commit and the document signals.
- `FileWatcher` and `FileSnapshotTracker` of the file watching package take their test hooks through an object
  initializer.
