# Provider internals

The framework-internal machinery of `Nickelony.Lsp.Provider` manages provider state, requests, documents, and
workspace watching behind the public contracts. This guide gives the design rationale for that machinery. The
types it describes are `internal` composition details, not host API: the document tracker with its snapshots,
leases and records, the per-document operation scheduler and the change forwarding are not surface, and only
`FileWatchSpecification` crosses the package boundary, as the profile member that names the files to watch.
The [provider guide](ProviderGuide.md) lists the public surface.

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
  [its section](#documentrefreshdebouncer) describes.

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

## `PerDocumentRequestCoordinator`

`PerDocumentRequestCoordinator` coordinates the background requests of a push-model feature, such as semantic
tokens or pulled diagnostics. A newer request for a path cancels the previous one, and a refresh of every open
document runs its requests concurrently up to a fixed bound, with a fresh bound for each refresh. A failed
request keeps the cached payload. `RequestRunner` turns a connection failure, a server rejection, a timeout
and an unprocessable response into its fallback value, so the coordinator logs only what the runner lets
through, at the level that `BackgroundFailurePolicy` gives it.

A request that the server rejected runs again after each wait of `PerDocumentRequestCoordinator.RetryDelays`
while the document keeps the version it was requested for. LuaLS, for one, rejects every pending semantic-token
request with `ContentModified` when any workspace file changes, so without the retry a change to another
document would leave the cached tokens describing older text until the next edit. A request that timed out, or
that the server answered with `null`, is final and is not retried: the retry of a timeout waits as long for a
slow server, and a retry would add a timeout to the streak toward the restart threshold. The requests of one refresh,
such as a pull and a semantic-token request, time out together and count as one (see the timeout bookkeeping under
`RequestRunner`), so a slow first answer does not end the session. A pull of several sources asks again only for the
sources that the server rejected. The waits run on the provider's
`TimeProvider`, the one the refresh debouncer uses, so a test advances a fake clock instead of sleeping.

## `DocumentRefreshDebouncer`

`DocumentRefreshDebouncer` holds the refresh of a changed document until its edits settle, so a burst of
changes starts one semantic-token request and one diagnostics pull instead of one per change, each of which
the next change would supersede. It sits between the synchronized signal and the sources, which it drives in
the order of the composition. The signal carries the kind of notification the server received: only a change
waits, and every document of a provider shares one debouncer.

A changed document keeps its latest snapshot and one timer, and the timer re-arms itself for the rest of
`LanguageServerFeatureProviderOptions.RefreshDebounceDelay` when it fires while a later change has moved the
deadline. A zero delay turns the debouncer off, so every change refreshes at once.

| What happens to the document while its refresh is held | Effect on the held refresh |
| --- | --- |
| A later change | The deadline moves, and the refresh keeps the snapshot of the last change. |
| An open, a restart replay or a rename | The new refresh starts at once and replaces the held one unless the held snapshot is newer. |
| A close, a trim, a rename of the document or a failed send | The refresh is dropped with the in-flight work of the sources. |
| An update whose text the server already holds | Nothing is signaled, so the refresh stays held. |
| A save | Nothing is signaled, so the refresh keeps its snapshot and its deadline. |
| A refresh request from the server | Every open document refreshes at once, and the held refresh still starts, so the last change of a burst always gets its request. |
| Disposal of the provider | Every timer is disposed before anything else, so no timer outlives the provider. |

A save changes no text, so it does not flush a held refresh: a host that saves after every change would
otherwise start a request per change and defeat the delay, and a server that reacts to a save publishes its
diagnostics or asks for a refresh itself.

A timer that fires for a document the tracker has dropped, or after disposal, starts nothing. A fault of the
start is logged and contained, because the timer callback is the top of its thread.

## Saving a document

`WillSaveProvider` sends the notification and the request of a save in progress through `DocumentRequestPipeline`, so the
pipeline synchronizes the text that is about to be written and runs the capability gate first. The gate passes for a server
that wants either message. One unit sends `textDocument/willSave` to a server that wants it and then
`textDocument/willSaveWaitUntil` to a server that answers it, and a retry across a connection boundary sends both again to
the new connection. A timeout of its own, `WillSaveWaitUntilTimeout` on the provider's clock, bounds the unit apart from the
request timeout, because a save is waiting; the timeout does not count toward the restart threshold.

## File operations

`FileOperationProvider` sends `workspace/will{Create,Rename,Delete}Files` through `RequestRunner` and the matching `did` notification
through the client. `FileOperationFilterMatcher` selects the files that the negotiated filters of the operation ask for, so a
batch sends only its matching files and a batch without one sends nothing. The glob matching is `ServerGlobMatcher`, the same
matching the registered file watchers use. A provider whose server is not ready sends nothing and starts nothing, because
starting a server to ask about one rename would cost more than the edit is worth, and the server scans the files when it starts.
The edit a `will` request answers is parsed like every other workspace edit, so an edit with a resource operation is dropped
whole unless the host set `ApplyResourceOperations`. A `did` notification that fails on the connection marks it
unavailable and still completes, because the operation already happened.

## Semantic-token deltas and ranges

`SemanticTokensSource` keeps, for each document, the last token stream the server answered and its result id, stamped with the
connection generation. A refresh sends `textDocument/semanticTokens/full/delta` with that result id while the server answers
deltas and the stored stream belongs to the current generation, and applies the returned edits to the stored stream with
`TryApplyEdits`, whose edits must be ordered, disjoint and inside the stream. A server that answers a delta with a new token
set replaces the stream. A delta that fails, answers nothing or sends edits that do not fit drops the stream, so the retry asks
for the full set. The stream is kept even when the tracker declines the decoded tokens as stale, because the next delta names
that result id.

A full or range request whose answer arrives after the legend changed on the same connection drops the answer
and asks again with the new legend, because no restart replay follows a legend change. A full request drops the stored
stream first, so the retry asks for the full set instead of merging a delta into data that the old legend numbered. An
answer from a replaced connection is dropped without a new request, because the restart replays the document.

A range request runs on a coordinator of its own, so a newer range request cancels only an earlier range request and never the
refresh of the whole document. The source remembers the highest document version whose full or delta result the tracker
adopted, and a range result for that version or an older one is dropped, because it covers less. Closing a document and
the invalidation of its server copy clear the stream and the version, and a new connection generation makes a stored stream unusable.

## Semantic-token versions and late sets

A set states the text it describes by the host's version of that text. The host's version is the `documentVersion` it gave
`OpenDocument`, `UpdateDocument` or `RenameDocument` with the text, and `TrackedDocumentState` remembers it for each recent
tracked version. A text the host gave no version for, a version below zero and a version the record forgot state no version.
The cache keeps the tracked version of the set, and every read and every event maps that version to the host's again. A read
takes the tokens and the tracked version from one state of the cache, so a store between two reads cannot pair new tokens with
an old version.

The store runs under the tracker lock and accepts the set of the tracked version. It also accepts the set of an earlier
version, which arrives when the host published newer text during the request, but only when the host gave a version for that
text: the editor carries a numbered set through the typing since and has no way to place a set without a number. The cache
still rejects a set older than the one it holds, and a document the tracker does not hold, such as a closed or renamed one,
rejects every set.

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

## Document identity

A tracked document is identified by a `DocumentUri` of `Nickelony.Toolkit.LocalPaths`, never by a path string.
The [local paths guide](LocalPathsGuide.md#document-identity) owns the type, the spellings it treats as one
document and the `DocumentIdentityPolicy` that decides them. The protocol records keep the URI a `string`, as
the specification types it, and the client and the provider convert at the wire, so every collaborator past
that boundary reads a `DocumentUri`.

### What the provider takes from the identity

- **One policy reaches every collection keyed by document.** A host sets one policy on the client, the
  provider, the document store and the controllers, and the tracked records, the lanes of the scheduler, the
  pending closes, the refresh debouncer and the pull coordinator all take its `Comparer`.
- **The comparer orders the lanes.** The scheduler takes the lanes of two documents in comparer order, so it
  never takes the same two in opposite orders. That holds because equality, hash and order read one comparison
  key.
- **The tracker mirrors the first spelling and reports the latest.** The server sees the URI a document was first
  seen with, or last renamed to, so it holds the document under one URI, and every notification and request
  names that URI, whatever spelling the caller of a request uses. An event carries the URI the host last
  opened or renamed the document with.
- **A workspace root and a configuration path stay local paths.** Both name something on disk, never a
  document. The policy still checks the roots for duplicates, so two roots that differ only by case are one
  folder on a case-insensitive volume and two folders on a case-sensitive one.
- **The volume of a file decides a case-only rename.** `RenameDocument` asks the comparer whether the two URIs
  name one document, so the rename sends nothing on a case-insensitive volume, where the events of the document
  carry the new spelling, and is a close followed by an open on a case-sensitive one.
- **Watching reads `FileDefault` alone, except for routing.** The watchers, the snapshots and the change buffers
  compare file paths under the default rule, whatever volumes the policy declares. The dispatcher routes a change
  to the root that holds it with the comparer, so two roots that differ only by case inside a case-sensitive
  volume keep their own changes.

### Schemes and the server selector

`LanguageServerProfile.DocumentSchemes` lists the URI schemes the server serves, as the `scheme` of an LSP
document selector does, and defaults to `file`. A language package widens it only for a scheme its server
handles.

- **A call about a document outside the list is ignored.** The provider logs it at debug level, tracks
  nothing, sends nothing and answers a request with its fallback.
- **A document that crosses the list is an open or a close.** A rename from a scheme outside the list into it
  opens the new URI with one open lease, as `OpenDocument` does. A rename out of it closes the old URI and
  releases every open lease of the document, because the host's later closes name the new URI, which the
  provider ignores.

### Untitled save as: a close followed by an open

The specification has no rename of an open document, so a rename is a `textDocument/didClose` of the old URI
followed by a `textDocument/didOpen` of the new one with the full text. Saving an untitled document under a
file name is that rename:

1. The document store changes the URI of the snapshot from the untitled URI to the file URI and keeps the
   `DocumentKey`, so the editors, bookmarks and views that hold the document keep it.
2. The synchronizer calls `RenameDocument` with the two URIs, the text and the version.
3. `DocumentRenameCoordinator` runs one exclusive operation on both URIs, so no request sees the old URI
   closed before the new one is open, and sends the close and then the open.

Two URIs that are equal under the policy are one document, so a rename between them changes nothing. Two
spellings that differ only in case are two documents on a volume that the policy declares case-sensitive, and
a rename between them is a rename.

A rename onto a URI the provider already tracks never leaves a ghost behind:

- A destination that no host holds open (a request left it tracked) is closed on the server first, and the renamed
  document takes its place.
- A destination that a host holds open keeps its record and takes the open leases of the renamed document, so the
  host closes it once per open it made. The server closes the old URI, and it closes and reopens the destination only
  when the text of the rename differs from the destination's text.

### Watching, edits and diagnostics for a non-file document

- **Watching reads files only.** A non-file document is never watched, and no file change names one.
- **A workspace edit reaches a non-file document only when the provider tracks it.** An edit that names an
  untracked non-file document fails closed and applies nothing, as an edit that names a remote file does under
  `FileUriAuthorityPolicy.LocalOnly`. A file target keeps the authority rule.
- **Diagnostics are keyed by `DocumentUri`** in the client and the provider, so a payload for a tracked
  non-file document reaches its record, and a payload for a document that nothing tracks is dropped for every
  scheme unless `ReportWorkspaceDiagnostics` asks for it, as [the section on unopened
  documents](#diagnostics-for-documents-nothing-tracks) describes.
- **A read-only result passes a non-file URI through.** A definition, reference or symbol target with a
  non-file URI reaches the host with a `null` `LocalPath`, and the host decides how to show it.

## `DocumentOperationScheduler`

`DocumentOperationScheduler` serializes per-document operations, coalesces pending latest-only updates, runs
exclusive operations that temporarily take ownership of one or two documents, and keeps the order of the
calls that wait for the connection. It queues each operation on the lanes of an `OperationLaneTracker`, which
holds one ordered lane per document plus one lane that every exclusive operation joins, and it
shares its lock with that tracker, with the `LatestUpdateTracker` and with the `CallOrderTracker`.

- A **per-document** operation joins its document's lane.
- An **exclusive** operation (a rename) joins the shared exclusive lane and the lanes of its affected documents, so
  exclusive operations run one at a time.
- A **latest-only** update appends a coalescable node that is skipped when it was superseded before it
  started. `LatestUpdateTracker` keeps the newest and the running update of each document, so a cancellation
  reaches a running update that a newer one superseded.

Enqueuing captures the tails of the lanes the node joins, waits for them, and installs the node as their new
tail, so later work on a lane never overtakes it.

A document call that has to wait for the connection reaches its lane late, and a call the host made after it
must not overtake it. `MirroredDocumentSynchronizer` therefore reserves the call's place in the
`CallOrderTracker` when the host makes the call, before the call waits for the connection, and the call joins
its lane only after every reservation made before it on its documents is complete:

- A call completes its reservation on every exit path. A reservation counts as complete for the calls behind
  it only when the reservations before it are complete too, so a call that fails early never lets a later call
  overtake an earlier one.
- An update completes its reservation when it has joined the scheduler, so a later update can still supersede
  it before it starts. An open, a close and a rename complete theirs when they have finished, and an open
  keeps its reservation through the retries that follow a skipped attempt.
- `CancelLatestUpdate` supersedes the updates that reserved a place and still wait for the connection, as it
  cancels the queued and the running ones, so an open or a completed rename drops them. A close does not,
  so every update the host made before it reaches the server first.
- An update that runs while a startup or a restart replay owns the tracked records is skipped. Like an open, it
  waits for the startup to settle and then applies its text, but only while no later open or update of the
  document has stated newer text and the document is still tracked.
- The check that skips a superseded update and the update's join of the lane are one critical section of the
  scheduler's lock.
- A reservation blocks only the calls on its own documents, a rename holds both of its documents, and disposal ends
  the wait of a call that waits for its turn.
- A request does not reserve a place: it carries the content it needs and synchronizes it for itself.

Queued delegates must not call back into the scheduler while they execute: every enqueue method asks the
`OperationReentrancyGate` and rejects flow-local re-entrancy with an `InvalidOperationException` instead of
risking a deadlock. The rule stays fail-fast: a delegate that enqueues work for its own path and waits for it
waits on its own lane, and a wait on another path can close a cycle with that path's lane. A delegate inlines
the nested work, and a caller queues follow-up work after the operation completed.

Provider-owned work that must be detached from the operation that started it runs through
`RunDetachedFromActiveContext`, which hides the operation from the gate, so it does not inherit that
operation's re-entrancy scope (this is how the semantic-token refresh and diagnostics pull run without
inheriting their document operation).

## Newest wins and admit until closed

A newer request replaces an older one in several places, and the older one meets a different fate in each:

- `DocumentOperationScheduler` keeps the latest update of a document in its task queue. The older update
  is not canceled: it stays in the document's lane and is skipped when its turn comes, so the work around it
  keeps its order.
- `KeyedLatestRequestGate` in `Nickelony.Toolkit.AsyncCoordination.Requests` keeps one cancellation source per
  key, and the provider keys it by document through `PerDocumentRequestCoordinator`. A newer request
  cancels the older one while it runs.
- `LatestRequestGate` in `Nickelony.Toolkit.AsyncCoordination.Requests` keeps one current request with no key.
  A newer request cancels the older one, and only the newest request may publish. It has no per-document ordering,
  document exclusivity or coalescing, so it is not a substitute for the scheduler.

A task queue and a cancellation differ in what the older request does, so the scheduler stays apart from the
two gates. The two gates share the cancel-the-older-request behavior and differ in whether a key picks the
request to replace.

Two kinds of gate admit work until they close, and they differ in what a close does with work in flight:

- A **close** never waits for work in flight.
  - `KeyedLatestRequestGate` cancels its requests, and `ProviderEvents` checks the disposal before each
    handler of a raise in flight, so a close requested from inside a callback completes.
  - The keyed gate sets a closed flag under its lock, so a request that begins afterwards gets an already
    canceled lease.
  - `WorkspaceChangeForwarder` counts its operations in flight under a stop flag: its disposal returns at
    once, also when an operation requests it, and releases the synchronization gate when the last operation in
    flight leaves.
- A **drain** waits for every operation in flight. `StopGate` of
  `Nickelony.Toolkit.AsyncCoordination.Teardown` is the shared drain gate: it tracks the admitted operations,
  so a stop refuses to run from inside one of them.

`LatestRequestGate` decides which result may publish and `StopGate` decides whether new work is admitted at
all, so a component that needs both holds one of each: the latest-wins gate supersedes and cancels the
request, and the stop gate refuses a request once its owner stops.

`StopGate` and `DocumentOperationScheduler` each keep a flow-local mark (an `AsyncLocal`) of the operation
that the current call runs inside. Each uses it to refuse, with an `InvalidOperationException`, a call that
would wait on its own flow: a stop requested from inside an operation, or an enqueue from inside a queued
delegate. The two share the idea and no code, because one guards a drain and the other an ordered lane.

## `RequestRunner`

`RequestRunner` applies the timeout and restart policy to provider requests. It owns the single retry across a
connection boundary, `RequestAttemptRunner` sends one attempt under its own timeout and classifies how it
settled, and `RequestTimeoutCounter` counts the consecutive timeouts of each connection generation. A request
reaches the runner as a `ServerRequest`: the call through a typed request method of
`LanguageServerClientExtensions`, and the LSP method that names it in the log lines.

- A request that exceeds the timeout returns its fallback, and consecutive timeouts on one generation mark
  that connection unresponsive once the restart threshold is reached, so the restart ends the session without the
  graceful shutdown wait. The timeout runs on the provider's `TimeProvider`, so a test advances a fake clock
  instead of sleeping. `SendClassifiedAsync` reports a timeout as `RequestAttemptOutcome.TimedOut`, apart from a
  rejection, so a background refresh does not retry it.
- A request whose connection is replaced or unavailable is retried once after the connection restarts, and a
  failure of the retry returns the fallback value. A document request builds the retry again under the URI its
  tracked document has then, so a rename that landed while the request was in flight does not send the old URI to
  a connection that holds only the new one. The replay of the restart opens the renamed record even when the
  rename landed after the replay captured its documents.
- A request that can change state on the server, such as `workspace/executeCommand`, goes through
  `SendOnceAsync` (the `RequestSendPolicy.Once` policy):
  - no attempt times out, so only the caller's token and the provider's disposal cancel it;
  - a wait never counts toward the restart threshold;
  - a connection boundary ends the request with its fallback instead of a second send, because the server may
    already have acted on the first.
- The document-request pipeline, the completion-item resolve, and the semantic-token and pull-diagnostics
  requests all route through it, sharing the same policy.
- `ResolveRunner` is the shared skeleton of the code-action, completion-item and workspace-symbol resolves: it
  sends the request, adopts the answer only while the connection that listed the item is still active, and
  returns the unresolved item for every other outcome except the caller's cancellation.
- A server-side rejection is deterministic and is not retried.
- A response payload that cannot be deserialized as the expected type is logged and reported as the fallback
  value instead of leaking the serializer fault.
- Timeout bookkeeping is per connection generation and resets when a request settles on its generation or a
  new generation finishes starting. A settlement from a superseded generation is ignored, so a late success
  cannot mask consecutive timeouts on the active one.
- Timeouts of requests that waited together count once: a timeout whose request started before the last counted
  timeout of its generation is not counted, so the pull and the token request that one document change sends add one
  to the streak when a slow server answers neither. A server that answers nothing still ends the session, because
  each request that starts after a counted timeout adds one. A counted timeout is dated to the moment it was due, the
  start of its request plus the request timeout, and not to the moment it was recorded, which can come later.
- A timeout of a generation older than the tracked one is not counted, so a late timeout of a replaced connection
  leaves the streak of the active one alone.

The `Provider/Pipeline` folder sends requests to the server under that policy, and
`Nickelony.Toolkit.AsyncCoordination.Requests` decides which of an editor's own requests may publish. The
per-document coordinator of the folder supersedes through the keyed gate of `AsyncCoordination`, and the two
share no other code.

## Response mapping

The response parsers, `DiagnosticsParser`, and `WorkspaceEditParser` turn server payloads into shared editor
models with one stance: a malformed piece is dropped or degraded, and never approximated into something the
server did not send.

- A range that only selects or highlights text, such as a hover or an outline range, converts through
  `ProtocolRangeConversion.TryGetOffsetRange`. It rejects an inverted or negative range on its raw
  coordinates, because clamping can collapse an inverted range into a valid-looking zero-length one.
- A stale coordinate of such a range is then clamped to the document.
- A completion edit whose range is inverted, negative, or starts or ends on a line outside the document is
  dropped, and the item stays usable through its insert text or label.
- A character past the end of its line is clamped. The shared rule differs here on purpose: an edit commits
  text, so a line clamped to the last line would insert it at the wrong place.
- A malformed additional edit is skipped on its own.
- A diagnostic without a range is skipped.
- The related locations of a diagnostic map through the line numbering of the other document: a location in the
  diagnostic's own document counts over the text of the payload, and one in another tracked document over that
  document's text. A location whose URI or range cannot be read is dropped without dropping the diagnostic.
- Diagnostic coordinates past the snapshot are clamped, and an inverted range collapses to a zero-length range
  at its start, which falls back to the word or content anchor there. The shared rule differs here on purpose:
  a stale or malformed diagnostic must still be shown.
- A workspace edit prefers `documentChanges` over `changes`, and falls back to `changes` when the list yields
  no usable edit.
- A `documentChanges` entry that states a version becomes the host's version of that text through the
  [tracker](#mirroreddocumenttracker). An entry that states none, or whose document the host never numbered,
  states none; one for a numbered document whose text the host numbered nothing for states `long.MinValue`,
  which no text holds.
- A profile whose `ServerLineTerminators` is `Unicode` builds every line map in that mode: the request's
  `RequestedDocument`, `DiagnosticsParser`, `SemanticTokensDecoder` and the incremental change ranges of the
  committer count U+0085, U+2028 and U+2029 as line ends, as the server does. A result that carries lines or
  positions as the server counts them is then converted back to the host's lines through the text the provider
  holds for the document (`ServerPositionMapper`): a workspace edit, a formatting response, a folding range (the
  host line that holds the first character of the server's line), the ranges of a definition, reference,
  hierarchy or workspace symbol, the range of a rename preparation and the selection of a shown document. A
  location in the requested document converts over the text of the request, a location in another document over
  the tracked text, and a position in a document the provider holds no text of keeps what the server sent.
- An unresolvable URI fails the whole edit closed, and so does a resource operation (create, rename, or delete) unless
  the host set `ApplyResourceOperations`, because a partial rename must not be applied. A text edit that cannot be
  mapped or has no `newText` is skipped, never turned into a deletion.
- With `ApplyResourceOperations`, a `documentChanges` list that holds a resource operation parses as an ordered edit:
  each text entry stays a step of its own, so entries of one document stay apart around an operation, and each carries the
  host version its own stated version maps to. An operation needs file targets, and one that lacks a member or names a
  document that is no file fails the whole edit closed. The option also decides the `workspace.workspaceEdit` capability
  (`documentChanges`, create, rename and delete, and the `abort` failure handling), which `LanguageServerClientCapabilitiesBuilder`
  leaves out without it, so a server that is told nothing sends no operation.
- A change annotation resolves by identifier against the `changeAnnotations` of the edit. A text edit or a file operation
  that names a declared identifier carries that annotation, an annotation without a label takes its identifier as the label,
  and an identifier the edit never declares leaves its change unannotated, so it applies like a plain one.
  `ConfirmAnnotatedEdits` adds `changeAnnotationSupport` with `groupsOnLabel` to the `workspace.workspaceEdit` capability,
  beside `documentChanges`, and a host that sets neither option gets no `workspace.workspaceEdit` at all.

Provider is the one boundary that sees both a model type and a wire type of the same name, such as the
diagnostic severity enums. A file that names both qualifies the wire side with `Protocol.`, which a file under
`Nickelony.Lsp` resolves through its parent namespace, as Roslyn's language server (`LSP.`) and
vscode-languageclient (`proto.`) qualify it.

A pair of same-meaning enums maps through one explicit `switch` in a `...Conversion` type and never through a
cast, so a value that only one side defines cannot leak across, and a test lists every member of both enums.
Each range that goes to the server passes through `ProtocolRangeConversion` and each position through
`ProtocolPositionConversion`, and both clamp a negative coordinate to zero. A mapping from a request into a
wire structure follows the home rule of the [provider authoring guide](ProviderAuthoring.md#6-feature-slices).

## `MirroredDocumentTracker`

`MirroredDocumentTracker` tracks each document as content plus a version, counts the leases that keep a record
tracked, and fences the payloads it caches for each record (diagnostics, semantic tokens) against the version
they were parsed for. `LanguageServerFeatureProvider` creates one per provider, so a language package declares
no tracker.

- `TrackedDocumentState` is the record of one document: its URI, content, version, leases and payload caches.
- `TrackedDocumentSet` holds the records by document URI, hands out the access stamps that order them, and
  evicts the idle records oldest first.
- `DocumentSynchronizationCommitter` commits the content and the leases of a synchronization to the records
  and returns the directive that mirrors it to the server.
- `DocumentVersionPolicy` is the version-acceptance rule.
- `VersionFencedCache` is the version-fenced cache behind it.
- A feature declares the payload cache it keeps in every record as a static `PayloadSlot` in its own folder,
  so `Tracking/` names no feature type. The diagnostics slice declares its slot beside `ParsedDiagnostics` and
  the `DiagnosticEntry` it holds.

`MirroredDocumentTracker` owns the lock that guards its tracked state, shares it with the set and the
committer, which assert it in a debug build, and never blocks inside it on work that needs another thread to
take that lock:

- `Synchronize` commits the content and version under the lock, but it computes the incremental
  change range and its line mapping outside it.

A rename runs under the same lock. It replaces the URIs of a record, and when the content differs it
also replaces the content and clears the payload caches, so no reader sees the new URI beside the payloads of
the old text.

A record also keeps the version the host stated for each recent text, because a server names the version the
provider sent it and a host numbers its documents on its own. `WorkspaceEditParser` asks the tracker for the
host's version of the tracked version that a server states, so an edit that the server computed for older text
still names the older text after the host moved on.

A synchronization that a request makes states no host version. When the host's own update for the same text
follows, the tracker restates the version for the version the request created, without advancing it.

## Pull diagnostics sources

`DiagnosticsPullCoordinator` pulls once per entry of `NegotiatedCapabilities.DiagnosticIdentifiers`, all at once, and
applies each report when it arrives, so the quick source of a document shows before the slow project-wide one. A
document keeps the result id and the last full report of every source. A full report of one source replaces that
source's earlier report, and the payload that reaches the diagnostics cache holds the reports of all the sources in the
order they first reported, so one source never erases another. An unchanged report keeps the report it refers to. A
server with a single source gets its payload unchanged. The sources of a document apply one at a time, and a report
that a newer report of another source already covers does not raise the update event.

A pull drops the sources that the server stopped registering. When a dropped source had reported diagnostics, the
merged report of the sources that remain is stored and raised at once, because the remaining sources may answer that
nothing changed. A report of a dropped source that is still being applied when the newer pull begins is refused, so it
cannot bring the source back. A request that the runner repeats after a restart builds its parameters again, so it carries
the result id of the new session and never the one of the ended session.

## Diagnostics version fence

A diagnostics payload reaches the cache through one path for push and pull delivery, and each stage after the
first rejects a stale payload. Semantic tokens pass the last stage, and a store rule of their own replaces the third, as the
[stamps and late sets](#semantic-token-stamps-and-late-sets) describe.

1. A push notification for a document that is not tracked takes the path of
   [an unopened document](#diagnostics-for-documents-nothing-tracks), and the cache never sees it. A pull report is
   parsed against the snapshot taken when the request was issued, and its version is that snapshot's version.
2. `DiagnosticsParser.TryParse` rejects a payload whose known version differs from the snapshot version it
   parses against. A payload without a version passes.
3. `MirroredDocumentTrackerDiagnosticsExtensions.TryStoreDiagnostics` runs under the tracker lock and rejects
   the payload when the tracked version moved on after the snapshot was taken, which closes the window between
   parse and store.
4. `VersionFencedCache` rejects a payload older than the cached version, and stores an unversioned
   payload only while no version is cached.

A rejected payload raises no `DiagnosticsUpdated`. A close that removes a record holding diagnostics raises it
once with the empty set and no version, so a host that builds a problems list from the events drops the entry.
`InvalidateServerSynchronization` and
`MarkServerContentUnknown` reset the cached versions, so the next payload is accepted whatever version it
reports. An unchanged pull report advances the stored result id only while the tracked version still equals
the snapshot version.

A payload that passed the fence describes the text of the snapshot it was parsed against, also when the server
stated no version, so the event, the cached set and `GetDiagnostics` name the number the host gave
that text. The tracker stores the number with the entries under its lock, because the history of tracked
versions is bounded and a read after more edits could not map the tracked version again. A text the host gave
no number states none. The composite names the oldest number of its members, because a member that computed
its set for older text makes the merged set describe that text too.

## Diagnostics for documents nothing tracks

A server that analyzes a workspace publishes diagnostics for files the host never opened. The provider drops
them by default, and `ReportWorkspaceDiagnostics` makes it report them through `IWorkspaceDiagnosticsSource`.

- **The positions are the server's.** The provider holds no text of such a document and reads no file on the
  connection thread, so `WorkspaceDiagnosticsParser` keeps the line and character of the server instead of an
  offset. A negative coordinate collapses to zero, and a reversed range collapses to its start.
- **The URI is parsed under `FileUriAuthority`.** The host receives it as the identity of a file it may open,
  so a file URI that names another machine is dropped under the default policy. A scheme the profile does not
  serve is dropped as well.
- **`WorkspaceDiagnosticsStore` keeps the last set of each document, with the result id of its pull report.** A
  document with no diagnostic is not listed, and an empty publication ends its entry unless a result id keeps it. A set
  equal to the stored one raises nothing, so a server that republishes unchanged sets does not wake the host.
- **A document the host opens leaves the store.** `DiagnosticsSource.Trigger`, a payload for a tracked document and a
  pull report of a tracked document drop its entry with its result id and raise an empty set under the URI the entry
  is stored under, so the document is listed once, by `IDiagnosticsSource`. The next pull after the host closes it
  sends no result id for it, so the server answers with a full report.
- **A restart ends what the connection before it reported.** The store stamps each entry with the connection that stored
  it. When the provider becomes ready on a new connection, `DiagnosticsSource` drops the older entries and raises an
  empty set for each that listed diagnostics, because a restarted server never minted the old result ids and reports
  only the files it analyzes now. What the new connection reported before that stays.
- **`WorkspaceDiagnosticsRunner` pulls the other files of a workspace, again and again.** For a server that advertises
  `workspaceDiagnostics`, it sends `workspace/diagnostic` when the provider becomes ready and again on
  `workspace/diagnostic/refresh`, and a newer pull replaces the running one. A request takes no timeout, because a
  server may hold it open until it has something to report, so only a newer pull, the loss of the connection and
  disposal end it. The runner sends the next request two seconds after each answer, on the provider's clock, as
  vscode-languageclient does, because a server that holds the request open sends no refresh. It stops after five
  failures in a row until a refresh or a new connection starts a pull, and it ends when the connection changes. A
  server that streams answers each batch in `$/progress` under the partial-result token, and the batches and the
  response apply in the order they arrive.
- **A pull report applies to a document that nothing tracks.** `DiagnosticsSource` forgets the document of a report
  that the provider tracks, because its own pull delivers it with offsets, and stores the result id of every other
  report, which the runner sends back as `previousResultIds`. An unchanged report keeps the stored set, and a full
  report goes through the path of a published payload.
  `DiagnosticsPullCoordinator` pulls tracked documents and never reaches the store.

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

## Workspace watching

The watching engine (the watcher, the debouncer, the supervisor and the snapshot tracker) is the
`Nickelony.Toolkit.FileWatching` package, which the [file watching guide](FileWatchingGuide.md) describes. The
provider adds the part that talks to the server:

- `WorkspaceChangeDispatcher` creates one `FileWatchSupervisor` per root, with `MissingRootRetryInterval` and the
  provider's clock so a missing root is reported and retried, and the shared `WorkspaceChangeForwarder` that forwards
  their changes to the server, and routes each change to the root with the longest matching prefix. An empty
  watch-specification list disables workspace watching entirely.
- The dispatcher follows `ILanguageServerClient.WorkspaceFoldersChanged`. It keeps its roots in an array that a change
  replaces, so a reader iterates the array it read without a lock. A folder that joins gets a supervisor, which starts
  in the background once the roots have started and otherwise with them. A folder that leaves has its supervisor
  disposed, and a path below it is outside every root from then on.
- `FileWatchFailureConversion` turns a supervisor's `FileWatchFailure` into the `WorkspaceFileWatchFailure`
  that a host receives through `WorkspaceFileWatchFailed`, with the provider's wording and failure code. The
  payload is declared in `Provider.Abstractions`, because the provider contract raises the event.
- `WorkspaceChangeSender` sends a forwarded batch to the server as a `workspace/didChangeWatchedFiles`
  notification, preceded by a settings push through the client when the batch touched a configuration path.
  `ProtocolFileChangeConversion` maps each `FileChangeKind` to the protocol's `FileChangeType`.
- `ConfigurationPathRule` is the sender's configuration-path test. It accepts a path whose file name equals a
  name of the profile's `ConfigurationFileNames` under the file case rule of the provider's document identity, and
  asks the profile's hook only for a path that no name accepts. A profile with no names hands the hook through.
- `WorkspaceWatchingFactory` creates the default watcher and snapshot tracker of a root with the file case rule
  of the provider's document identity, unless a replacement factory was given.
- `RegisteredFileWatcherFilter` narrows what the sender forwards once the server has registered watchers. It matches
  with `ServerGlobMatcher`, which runs the shared `PathGlobFilter` of `Nickelony.Toolkit.FileEnumeration` after expanding the
  `{a,b}` alternatives of a pattern, and a pattern with a `[` range accepts every path of its kinds, because forwarding an
  unrequested change costs less than dropping a requested one. The sender reads the watchers
  from the client snapshot on every send, so a replay after a restart meets the registrations of the new connection, and
  a change sent before the server registered anything went out unfiltered. A configuration path still pushes the settings
  whether or not a watcher lists it.
- `RegisteredWatchPlanner` widens the watching to the files a registered glob selects and the profile's
  `FileWatchSpecification` list does not. It derives one folder per glob (the leading literal folders below the base
  folder, a workspace root or the absolute prefix) and one file-name pattern (the last segment, with `{a,b}` expanded, and
  `*` for a `[` range), recursive when the glob holds a folder segment or no slash. A pattern the profile already
  watches below a root plans nothing.
- The dispatcher keeps one `FileWatchSupervisor` per planned folder beside the root supervisors, started in the
  background once the roots started. It plans again on `NegotiatedCapabilitiesChanged`, on a change of the workspace
  folders (a string pattern is relative to them) and at every `EnsureWorkspaceFileWatcherStartedAsync`, which the replay
  after a restart calls, so the supervisors follow the registrations of the new connection. A plan with the same folder
  and patterns keeps its supervisor and snapshot, and a supervisor the plan drops is retired before it is disposed, so a
  batch it still delivers goes nowhere. A folder outside every workspace root is watched as the glob's base says.
  Each supervisor has a snapshot of its own, so a rescan after an outage covers its files.
- A path belongs to the longest-prefix root, unless a registered supervisor selects the path and the profile's patterns
  below that root do not, so one change reaches the server once whichever watcher saw it.

`WorkspaceChangeForwarder` decides what happens to a change set that cannot be delivered right now, for every
root:

- A recoverable failure re-buffers the whole batch ahead of the changes buffered meanwhile, so a re-buffered
  delete cannot cancel against a newer create for the same path. Recoverable means an `IOException`, a
  disposed connection while the provider is alive, or a send canceled by something other than the caller's
  token.
- A startup that throws or reports no usable connection buffers the batch for a later replay, and a throw does
  not escape into the watcher that dispatched it.
- An unexpected failure is logged as a dropped batch, because replaying a partially observed batch could
  deliver it twice.
- A dispatch whose caller cancels re-buffers the batch while the provider is alive, and rethrows. The rule is
  the same whether the cancellation ends the connection start, the wait for the forwarding gate or the send.
- A replay canceled before it drained the buffer returns an empty list, because it took nothing from the
  buffer.
- A change set that arrives while forwarding is not allowed, which means no client exists or the provider is
  disposed, is dropped instead of buffered.
- Buffered changes are replayed when the connection starts or is found healthy, never by a new dispatch.
- A buffer that passes `WorkspaceChangeForwarder.DefaultMaxBufferedPaths` distinct paths during a long outage
  empties into the dispatcher, which flags the root of each path.
- The next replay starts a `RescanAsync` of each flagged root's supervisor, which forwards what the root's
  tracked snapshot lacks, so the collapse loses no change inside a root and the buffer stays bounded.

The forwarder admits operations until its disposal begins, and it disposes its synchronization gate when the
last operation in flight leaves, so a late operation never meets a disposed gate. A callback of an operation
may dispose the forwarder: the release then follows the exit of that operation.

## Test seams

A test reaches an internal point of the provider in one of the three ways that
[rule T1](https://github.com/Nickelony/Toolkit/blob/main/CONVENTIONS.md#tests) defines.

- `LanguageServerFeatureProvider` takes the workspace file watcher factory and the snapshot tracker factory
  through its internal constructor, so the framework's tests substitute the watching engine and the
  tracked-snapshot engine.
- The provider exposes `TestHooks` with the startup lock wait, the local commit and the document signals.
- `FileWatcher` and `FileSnapshotTracker` of the file watching package take their test hooks through an object
  initializer.
