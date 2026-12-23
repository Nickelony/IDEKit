# Provider request internals

This page owns how the provider debounces, schedules, times out and maps its document requests. The [provider
internals guide](ProviderInternals.md) keeps the composition and the lifecycle.

## `PerDocumentRequestCoordinator`

`PerDocumentRequestCoordinator` coordinates the background requests of a push-model feature, such as semantic
tokens or pulled diagnostics. A newer request for a path cancels the previous one. A refresh of every open
document runs its requests concurrently, up to a fixed bound, and each refresh gets a fresh bound. A failed
request keeps the cached payload. `RequestRunner` turns a connection failure, a server rejection, a timeout
and an unprocessable response into its fallback value, so the coordinator logs only what the runner lets
through, at the level that `BackgroundFailurePolicy` gives it.

A request that the server rejected runs again after each wait of `PerDocumentRequestCoordinator.RetryDelays`,
while the document keeps the version that the request was made for. A server can reject every pending
semantic-token request with `ContentModified` when any workspace file changes. Without the retry, a change to
another document would leave the cached tokens describing older text until the next edit.

A request that timed out, or that the server answered with `null`, is final and is not retried. A retry of a
timeout waits as long for a slow server, and it would add another timeout to the streak toward the restart
threshold. The requests of one refresh, such as a pull and a semantic-token request, time out together and
count as one (see the timeout bookkeeping under `RequestRunner`). A slow first answer therefore does not end
the session. A pull of several sources asks again only for the sources that the server rejected. The waits run
on the provider's `TimeProvider`, the one that the refresh debouncer uses, so a test advances a fake clock
instead of sleeping.

## `DocumentRefreshDebouncer`

`DocumentRefreshDebouncer` holds the refresh of a changed document until its edits settle. A burst of changes
therefore starts one semantic-token request and one diagnostics pull, not one of each per change, because the
next change would supersede each of them. The debouncer sits between the synchronized signal and the sources,
which it drives in the order of the composition. The signal carries the kind of notification that the server
received. Only a change waits, and every document of a provider shares one debouncer.

A changed document keeps its latest snapshot and one timer. When the timer fires while a later change has
moved the deadline, the timer re-arms itself for the rest of
`LanguageServerFeatureProviderOptions.RefreshDebounceDelay`. A zero delay turns the debouncer off, so every
change refreshes at once.

| What happens to the document while its refresh is held | Effect on the held refresh |
| --- | --- |
| A later change | The deadline moves, and the refresh keeps the snapshot of the last change. |
| An open, a restart replay or a rename | The new refresh starts at once and replaces the held one unless the held snapshot is newer. |
| A close, a trim, a rename of the document or a failed send | The refresh is dropped with the in-flight work of the sources. |
| An update whose text the server already holds | Nothing is signaled, so the refresh stays held. |
| A save | Nothing is signaled, so the refresh keeps its snapshot and its deadline. |
| A refresh request from the server | Every open document refreshes at once, and the held refresh still starts, so the last change of a burst always gets its request. |
| Disposal of the provider | Every timer is disposed before anything else, so no timer outlives the provider. |

A save changes no text, so it does not flush a held refresh. A host that saves after every change would
otherwise start a request per change and defeat the delay. A server that reacts to a save publishes its
diagnostics or asks for a refresh itself.

A timer that fires for a document the tracker has dropped, or after disposal, starts nothing. A fault of the
start is logged and contained, because the timer callback is the top of its thread.

## Semantic-token deltas and ranges

`SemanticTokensSource` keeps, for each document, the last token stream that the server answered and its result
id. The stream is stamped with the connection generation. A refresh sends
`textDocument/semanticTokens/full/delta` with that result id when the server answers deltas and the stored
stream belongs to the current generation. The refresh then applies the returned edits to the stored stream
with `TryApplyEdits`. The edits must be ordered, disjoint and inside the stream.

A server that answers a delta with a new token set replaces the stream. A delta that fails, answers nothing or
sends edits that do not fit drops the stream, so the retry asks for the full set. The stream is kept even when
the tracker declines the decoded tokens as stale, because the next delta names that result id.

A full or range request whose answer arrives after the legend changed on the same connection drops the answer
and asks again with the new legend. No restart replay follows a legend change, so the source must ask again
itself. A full request drops the stored stream first. The retry then asks for the full set, instead of merging
a delta into data that the old legend numbered. An answer from a replaced connection is dropped without a new
request, because the restart replays the document.

A range request runs on a coordinator of its own. A newer range request therefore cancels only an earlier
range request, and never the refresh of the whole document. The source remembers the highest document version
whose full or delta result the tracker adopted. A range result for that version or an older one is dropped,
because it covers less.

Closing a document and invalidating its server copy clear the stream and the version. A new connection
generation makes a stored stream unusable.

## Semantic-token versions and late sets

A set states the text it describes by the host's version of that text. The host's version is the
`documentVersion` that the host gave to `OpenDocument`, `UpdateDocument` or `RenameDocument` with the text.
`TrackedDocumentState` remembers that version for each recent tracked version. A text that the host gave no
version for, a version below zero and a version that the record forgot state no version.

The cache keeps the tracked version of the set. Every read and every event maps that version back to the
host's version. A read takes the tokens and the tracked version from one state of the cache, so a store
between two reads cannot pair new tokens with an old version.

The store runs under the tracker lock and accepts a set of the tracked version. It also accepts a set of an
earlier version when the host published newer text during the request, but only when the host gave a version
for that text. The editor carries a numbered set through the typing since, and it has no way to place a set
without a number. The cache still rejects a set older than the one it holds. A document that the tracker does
not hold, such as a closed or renamed one, rejects every set.

## `DocumentOperationScheduler`

`DocumentOperationScheduler` serializes per-document operations, coalesces pending latest-only updates, runs
exclusive operations that temporarily take ownership of one or two documents, and keeps the order of the calls
that wait for the connection. It queues each operation on the lanes of an `OperationLaneTracker`. That tracker
holds one ordered lane per document, plus one lane that every exclusive operation joins. The scheduler shares
its lock with that tracker, with the `LatestUpdateTracker` and with the `CallOrderTracker`.

- A **per-document** operation joins its document's lane.
- An **exclusive** operation, such as a rename, joins the shared exclusive lane and the lanes of its affected
  documents. Exclusive operations therefore run one at a time.
- A **latest-only** update appends a coalescable node. The node is skipped when a newer update superseded it
  before it started. `LatestUpdateTracker` keeps the newest and the running update of each document, so a
  cancellation reaches a running update that a newer one superseded.

Enqueuing captures the tails of the lanes that the node joins, waits for them, and installs the node as their
new tail. Later work on a lane therefore never overtakes the node.

A document call that has to wait for the connection reaches its lane late, and a call that the host made after
it must not overtake it. `MirroredDocumentSynchronizer` therefore reserves the call's place in the
`CallOrderTracker` when the host makes the call, before the call waits for the connection. The call joins its
lane only after every reservation made before it on its documents is complete.

- A call completes its reservation on every exit path. A reservation counts as complete for the calls behind
  it only when the reservations before it are complete too. A call that fails early therefore never lets a
  later call overtake an earlier one.
- An update completes its reservation when it has joined the scheduler, so a later update can still supersede
  it before it starts. An open, a close and a rename complete theirs when they have finished. An open keeps
  its reservation through the retries that follow a skipped attempt.
- `CancelLatestUpdate` supersedes the updates that reserved a place and still wait for the connection. It
  cancels the queued and the running ones, so an open or a completed rename drops them. A close does not, so
  every update that the host made before it reaches the server first.
- An update that runs while a startup or a restart replay owns the tracked records is skipped. Like an open,
  it waits for the startup to settle and then applies its text. It does so only while no later open or update
  of the document has stated newer text and the document is still tracked.
- The check that skips a superseded update and the update's join of the lane are one critical section of the
  scheduler's lock.
- A reservation blocks only the calls on its own documents. A rename holds both of its documents, and disposal
  ends the wait of a call that waits for its turn.
- A request does not reserve a place. It carries the content that it needs and synchronizes that content for
  itself.

Queued delegates must not call back into the scheduler while they execute. Every enqueue method asks the
`OperationReentrancyGate`, which rejects flow-local re-entrancy with an `InvalidOperationException` instead of
risking a deadlock. The rule stays fail-fast. A delegate that enqueues work for its own path and waits for it
waits on its own lane, and a wait on another path can close a cycle with that path's lane. A delegate
therefore inlines the nested work, and a caller queues follow-up work after the operation completes.

Provider-owned work that must be detached from the operation that started it runs through
`RunDetachedFromActiveContext`. That method hides the operation from the gate, so the work does not inherit
the operation's re-entrancy scope. The semantic-token refresh and the diagnostics pull run this way, so
neither inherits its document operation.

## Newest wins and admit until closed

A newer request replaces an older one in several places, and the older one meets a different fate in each:

- `DocumentOperationScheduler` keeps the latest update of a document in its task queue. The older update is
  not canceled. It stays in the document's lane and is skipped when its turn comes, so the work around it
  keeps its order.
- `KeyedLatestRequestGate` in `Nickelony.Toolkit.AsyncCoordination.Requests` keeps one cancellation source per
  key. The provider keys it by document through `PerDocumentRequestCoordinator`. A newer request cancels the
  older one while it runs.
- `LatestRequestGate` in `Nickelony.Toolkit.AsyncCoordination.Requests` keeps one current request with no key.
  A newer request cancels the older one, and only the newest request may publish. It has no per-document
  ordering, document exclusivity or coalescing, so it is not a substitute for the scheduler.

A task queue and a cancellation differ in what the older request does, so the scheduler stays apart from the
two gates. The two gates share the cancel-the-older-request behavior, and they differ in whether a key picks
the request to replace.

Two kinds of gate admit work until they close. They differ in what a close does with the work in flight:

- A **close** never waits for work in flight.
  - `KeyedLatestRequestGate` cancels its requests. `ProviderEvents` checks the disposal before each handler of
    a raise in flight, so a close requested from inside a callback completes.
  - The keyed gate sets a closed flag under its lock, so a request that begins afterwards gets an already
    canceled lease.
  - `WorkspaceChangeForwarder` counts its operations in flight under a stop flag. Its disposal returns at
    once, also when an operation requests it, and it releases the synchronization gate when the last operation
    in flight leaves.
- A **drain** waits for every operation in flight. `StopGate` of
  `Nickelony.Toolkit.AsyncCoordination.Teardown` is the shared drain gate. It tracks the admitted operations,
  so a stop refuses to run from inside one of them.

`LatestRequestGate` decides which result may publish, and `StopGate` decides whether new work is admitted at
all. A component that needs both holds one of each. The latest-wins gate supersedes and cancels the request,
and the stop gate refuses a request once its owner stops.

`StopGate` and `DocumentOperationScheduler` each keep a flow-local mark (a `ReentryMark`) of the operation
that the current call runs inside. Each uses the mark to refuse, with an `InvalidOperationException`, a call
that would wait on its own flow. Such a call is a stop requested from inside an operation, or an enqueue from
inside a queued delegate. The two share the mark and nothing else, because one guards a drain and the other an
ordered lane.

## `RequestRunner`

`RequestRunner` applies the timeout and restart policy to provider requests. It owns the single retry across a
connection boundary. `RequestAttemptRunner` sends one attempt under its own timeout and classifies how the
attempt settled. `RequestTimeoutCounter` counts the consecutive timeouts of each connection generation. A
request reaches the runner as a `ServerRequest`: the call through a typed request method of
`LanguageServerClientExtensions`, and the LSP method that names it in the log lines.

- A request that exceeds the timeout returns its fallback. Consecutive timeouts on one generation mark that
  connection unresponsive once the restart threshold is reached, so the restart ends the session without the
  graceful shutdown wait.
- The timeout runs on the provider's `TimeProvider`, so a test advances a fake clock instead of sleeping.
- `SendClassifiedAsync` reports a timeout as `RequestAttemptOutcome.TimedOut`, apart from a rejection. A
  background refresh therefore does not retry a timed-out request.
- A request whose connection is replaced or unavailable is retried once after the connection restarts. A
  failure of the retry returns the fallback value.
- A document request builds the retry again under the URI that its tracked document has then. A rename that
  landed while the request was in flight therefore never sends the old URI to a connection that holds only the
  new one. The restart's replay opens the renamed record even when the rename landed after the replay captured
  its documents.
- A request that can change state on the server, such as `workspace/executeCommand`, goes through
  `SendOnceAsync` (the `RequestSendPolicy.Once` policy):
  - no attempt times out, so only the caller's token and the provider's disposal cancel it;
  - a wait never counts toward the restart threshold;
  - a connection boundary ends the request with its fallback instead of a second send, because the server may
    already have acted on the first.
- The document-request pipeline, the completion-item resolve, and the semantic-token and pull-diagnostics
  requests all route through `RequestRunner`, and they share the same policy.
- `ResolveRunner` is the shared skeleton of the code-action, completion-item and workspace-symbol resolves. It
  sends the request and adopts the answer only while the connection that listed the item is still active. For
  every other outcome, except the caller's cancellation, it returns the unresolved item.
- A server-side rejection is deterministic, so it is not retried.
- A response payload that cannot be deserialized as the expected type is logged and reported as the fallback
  value. The serializer fault does not reach the caller.
- Timeout bookkeeping is per connection generation. It resets when a request settles on its generation, or
  when a new generation finishes starting. A settlement from a superseded generation is ignored, so a late
  success cannot mask consecutive timeouts on the active one.
- Timeouts of requests that waited together count once. A timeout whose request started before the last
  counted timeout of its generation is not counted. The pull and the token request that one document change
  sends therefore add one to the streak when a slow server answers neither. A server that answers nothing
  still ends the session, because each request that starts after a counted timeout adds one.
- A counted timeout is dated to the moment it was due, which is the start of its request plus the request
  timeout. It is not dated to the moment it was recorded, which can come later.
- A timeout of a generation older than the tracked one is not counted. A late timeout of a replaced connection
  therefore leaves the streak of the active one alone.

The provider's `Pipeline/` folder sends requests to the server under that policy.
`Nickelony.Toolkit.AsyncCoordination.Requests` decides which of an editor's own requests may publish. The
per-document coordinator of the folder supersedes through the keyed gate of `AsyncCoordination`, and the two
share no other code.

## Response mapping

The response parsers, `DiagnosticsParser`, and `WorkspaceEditParser` turn server payloads into shared editor
models with one stance: a malformed piece is dropped or degraded, and never approximated into something the
server did not send.

- A range that only selects or highlights text, such as a hover or an outline range, converts through
  `ProtocolRangeConversion.TryGetOffsetRange`. That method rejects an inverted or negative range on its raw
  coordinates, because clamping can collapse an inverted range into a valid-looking zero-length one.
- A stale coordinate of such a range is then clamped to the document.
- A completion edit whose range is inverted, negative, or starts or ends on a line outside the document is
  dropped. The item stays usable through its insert text or label.
- A character past the end of its line is clamped. The shared rule differs here on purpose, because an edit
  commits text, and a line clamped to the last line would insert the text at the wrong place.
- A malformed additional edit is skipped on its own.
- A diagnostic without a range is skipped.
- The related locations of a diagnostic map through the line numbering of the other document. A location in
  the diagnostic's own document counts over the text of the payload. A location in another tracked document
  counts over that document's text. A location whose URI or range cannot be read is dropped, without dropping
  the diagnostic.
- Diagnostic coordinates past the snapshot are clamped. An inverted range collapses to a zero-length range at
  its start, which falls back to the word or content anchor there. The shared rule differs here on purpose: a
  stale or malformed diagnostic must still be shown.
- A workspace edit prefers `documentChanges` over `changes`, and it falls back to `changes` when the list
  yields no usable edit.
- A `documentChanges` entry that states a version becomes the host's version of that text through the
  [tracker](ProviderDocumentsInternals.md#mirroreddocumenttracker). An entry that states none, or whose
  document the host never numbered, states none. An entry for a numbered document whose text the host numbered
  nothing for states `TextDocumentEdit.UnknownVersion`, which no text holds.
- A profile whose `ServerLineTerminators` is `Unicode` builds every line map in that mode. The request's
  `RequestedDocument`, `DiagnosticsParser`, `SemanticTokensDecoder` and the incremental change ranges of the
  committer then count U+0085, U+2028 and U+2029 as line ends, as the server does.
- A result that carries lines or positions as the server counts them converts back to the host's lines. The
  conversion runs through the text that the provider holds for the document (`ServerPositionMapper`). The
  results that convert are a workspace edit, a formatting response, a folding range (the host line that holds
  the first character of the server's line), the ranges of a definition, reference, hierarchy or workspace
  symbol, the range of a rename preparation, and the selection of a shown document.
- A location in the requested document converts over the text of the request. A location in another document
  converts over the tracked text. A position in a document that the provider holds no text of keeps what the
  server sent.
- An unresolvable URI fails the whole edit closed. So does a resource operation (create, rename, or delete),
  unless the host set `ApplyResourceOperations`, because a partial rename must not be applied. A text edit
  that cannot be mapped or has no `newText` is skipped, and it never turns into a deletion.
- With `ApplyResourceOperations`, a `documentChanges` list that holds a resource operation parses as an
  ordered edit. Each text entry stays a step of its own, so the entries of one document stay apart around an
  operation. Each entry carries the host version that its own stated version maps to.
- An operation needs file targets. An operation that lacks a member, or that names a document that is no file,
  fails the whole edit closed.
- The option also decides the `workspace.workspaceEdit` capability. That capability covers `documentChanges`,
  create, rename and delete, and the `abort` failure handling. `LanguageServerClientCapabilitiesBuilder`
  leaves it out without the option, so a server that is told nothing sends no operation.
- A change annotation resolves by identifier against the `changeAnnotations` of the edit. A text edit or a
  file operation that names a declared identifier carries that annotation. An annotation without a label uses
  its identifier as the label. An identifier that the edit never declares leaves its change unannotated, so
  the change applies like a plain one.
- `ConfirmAnnotatedEdits` adds `changeAnnotationSupport` with `groupsOnLabel` to the `workspace.workspaceEdit`
  capability, beside `documentChanges`. A host that sets neither option gets no `workspace.workspaceEdit` at
  all.

`Provider` is the one boundary that sees both a model type and a wire type of the same name, such as the
diagnostic severity enums. A file that names both qualifies the wire side with `Protocol.`. A file under
`Nickelony.Lsp` resolves that qualifier through its parent namespace, as Roslyn's language server (`LSP.`) and
vscode-languageclient (`proto.`) also do.

A pair of same-meaning enums maps through one explicit `switch` in a `...Conversion` type. It never maps
through a cast, so a value that only one side defines cannot leak across. A test lists every member of both
enums.

Each range that goes to the server passes through `ProtocolRangeConversion`, and each position passes through
`ProtocolPositionConversion`. Both clamp a negative coordinate to zero. A mapping from a request into a wire
structure follows the home rule of the [provider recipe](ProviderAuthoringRecipeGuide.md#6-feature-slices).
