# Provider document internals

This page owns how the provider tracks documents and their identity, saves and file operations, reports
diagnostics and watches the workspace. The [provider internals guide](ProviderInternals.md) keeps the
composition and the lifecycle.

## Saving a document

`WillSaveProvider` sends the notification and the request of a save in progress through
`DocumentRequestPipeline`. The pipeline therefore synchronizes the text that is about to be written, and it
runs the capability gate first. The gate passes for a server that wants either message. One unit sends
`textDocument/willSave` to a server that wants it, and then `textDocument/willSaveWaitUntil` to a server that
answers it. A retry across a connection boundary sends both again to the new connection.

The unit has a timeout of its own, `WillSaveWaitUntilTimeout`, which runs on the provider's clock. It bounds
the unit apart from the request timeout, because a save is waiting. The timeout does not count toward the
restart threshold.

## File operations

`FileOperationProvider` sends `workspace/will{Create,Rename,Delete}Files` through `RequestRunner`, and the
matching `did` notification through the client. `FileOperationFilterMatcher` selects the files that the
negotiated filters of the operation ask for. A batch therefore sends only its matching files, and a batch
without one sends nothing. The glob matching is `ServerGlobMatcher`, the same matching that the registered
file watchers use.

A provider whose server is not ready sends nothing and starts nothing, because starting a server to ask about
one rename would cost more than the edit is worth. The server scans the files when it starts. The edit that a
`will` request answers is parsed like every other workspace edit. An edit with a resource operation is
therefore dropped whole, unless the host set `ApplyResourceOperations`. A `did` notification that fails on the
connection marks the connection unavailable and still completes, because the operation already happened.

## Document identity

A tracked document is identified by a `DocumentUri` of `Nickelony.Toolkit.LocalPaths`, never by a path string.
The [local paths guide](LocalPathsGuide.md#document-identity) owns the type, the spellings that it treats as
one document, and the `DocumentIdentityPolicy` that decides them. The protocol records keep the URI as a
`string`, as the specification types it. The client and the provider convert at the wire, so every
collaborator past that boundary reads a `DocumentUri`.

### What the provider takes from the identity

- **One policy reaches every collection keyed by document.** A host sets one policy on the client, the
  provider, the document store and the controllers. The tracked records, the lanes of the scheduler, the
  pending closes, the refresh debouncer and the pull coordinator all take its `Comparer`.
- **The comparer orders the lanes.** The scheduler takes the lanes of two documents in comparer order, so it
  never takes the same two in opposite orders. That holds because equality, hash and order read one comparison
  key.
- **The tracker mirrors the first spelling and reports the latest.** The server sees the URI that a document
  was first seen with, or last renamed to, so it holds the document under one URI. Every notification and
  request names that URI, whatever spelling the caller of a request uses. An event carries the URI that the
  host last opened or renamed the document with.
- **A workspace root and a configuration path stay local paths.** Both name something on disk, never a
  document. The policy still checks the roots for duplicates. Two roots that differ only by case are therefore
  one folder on a case-insensitive volume, and two folders on a case-sensitive one.
- **The volume of a file decides a case-only rename.** `RenameDocument` asks the comparer whether the two URIs
  name one document. On a case-insensitive volume, the rename sends nothing, and the events of the document
  carry the new spelling. On a case-sensitive volume, it is a close followed by an open.
- **Watching reads `DefaultPathComparison` alone, except for routing.** The watchers, the snapshots and the change
  buffers compare file paths under the default rule, whatever volumes the policy declares. The dispatcher
  routes a change to the root that holds it with the comparer. Two roots that differ only by case inside a
  case-sensitive volume therefore keep their own changes.

### Schemes and the server selector

`LanguageServerProfile.DocumentSchemes` lists the URI schemes that the server serves, as the `scheme` of an
LSP document selector does. It defaults to `file`. A language package widens the list only for a scheme that
its server handles.

- **A call about a document outside the list is ignored.** The provider logs it at debug level, tracks
  nothing, sends nothing and answers a request with its fallback.
- **A document that crosses the list is an open or a close.** A rename from a scheme outside the list into it
  opens the new URI with one open lease, as `OpenDocument` does. A rename out of it closes the old URI and
  releases every open lease of the document. The provider ignores the host's later closes, because they name
  the new URI.

### Untitled save as: a close followed by an open

The specification has no rename of an open document. A rename is therefore a `textDocument/didClose` of the
old URI, followed by a `textDocument/didOpen` of the new one with the full text. Saving an untitled document
under a file name is that rename:

1. The document store changes the URI of the snapshot from the untitled URI to the file URI and keeps the
  `DocumentKey`. The editors, bookmarks and views that hold the document keep it.
2. The synchronizer calls `RenameDocument` with the two URIs, the text and the version.
3. `DocumentRenameCoordinator` runs one exclusive operation on both URIs, so no request sees the old URI
  closed before the new one is open. It sends the close and then the open.

Two URIs that are equal under the policy are one document, so a rename between them changes nothing. Two
spellings that differ only in case are two documents on a volume that the policy declares case-sensitive, and
a rename between them is a rename.

A rename onto a URI that the provider already tracks never leaves a ghost behind:

- A destination that no host holds open, because a request left it tracked, is closed on the server first. The
  renamed document then takes its place.
- A destination that a host holds open keeps its record and takes the open leases of the renamed document. The
  host closes it once for each open that it made. The server closes the old URI. It closes and reopens the
  destination only when the text of the rename differs from the text of the destination.

### Watching, edits and diagnostics for a non-file document

- **Watching reads files only.** A non-file document is never watched, and no file change names one.
- **A workspace edit reaches a non-file document only when the provider tracks it.** An edit that names an
  untracked non-file document fails closed and applies nothing. An edit that names a remote file fails the
  same way under `FileUriAuthorityPolicy.LocalOnly`. A file target keeps the authority rule.
- **Diagnostics are keyed by `DocumentUri`** in the client and the provider. A payload for a tracked non-file
  document therefore reaches its record. A payload for a document that nothing tracks is dropped for every
  scheme, unless `ReportWorkspaceDiagnostics` asks for it, as [the section on unopened
  documents](#diagnostics-for-documents-nothing-tracks) describes.
- **A read-only result passes a non-file URI through.** A definition, reference or symbol target with a
  non-file URI reaches the host with a `null` `LocalPath`. The host decides how to show it.

## `MirroredDocumentTracker`

`MirroredDocumentTracker` tracks each document as content plus a version. It counts the leases that keep a
record tracked, and it fences the payloads that it caches for each record (diagnostics and semantic tokens)
against the version that they were parsed for. `LanguageServerFeatureProvider` creates one tracker per
provider, so a language package declares no tracker.

- `TrackedDocumentState` is the record of one document: its URI, content, version, leases and payload caches.
- `TrackedDocumentSet` holds the records by document URI, hands out the access stamps that order them, and
  evicts the idle records oldest first.
- `DocumentSynchronizationCommitter` commits the content and the leases of a synchronization to the records.
  It returns the directive that mirrors the synchronization to the server.
- `DocumentVersionPolicy` is the version-acceptance rule.
- `VersionFencedCache` is the version-fenced cache behind it.
- A feature declares the payload cache that it keeps in every record as a static `PayloadSlot` in its own
  folder, so `Tracking/` names no feature type. The diagnostics slice declares its slot beside
  `ParsedDiagnostics` and the `DiagnosticEntry` that it holds.

`MirroredDocumentTracker` owns the lock that guards its tracked state. It shares that lock with the set and
the committer, which assert it in a debug build. It never blocks inside the lock on work that needs another
thread to take the lock:

- `Synchronize` commits the content and the version under the lock. It computes the incremental change range
  and its line mapping outside the lock.

A rename runs under the same lock. It replaces the URIs of a record. When the content differs, it also
replaces the content and clears the payload caches, so no reader sees the new URI beside the payloads of the
old text.

A record also keeps the version that the host stated for each recent text, because a server names the version
that the provider sent it and a host numbers its documents on its own. `WorkspaceEditParser` therefore asks
the tracker for the host's version of the tracked version that a server states. An edit that the server
computed for older text still names the older text after the host has moved on.

A synchronization that a request makes states no host version. When the host's own update for the same text
follows, the tracker restates the version for the version that the request created, without advancing it.

## Pull diagnostics sources

`DiagnosticsPullCoordinator` pulls once per entry of `NegotiatedCapabilities.PullDiagnosticIdentifiers`, all at
once. It applies each report when it arrives, so the quick source of a document shows before the slow
project-wide one. A document keeps the result id and the last full report of every source. A full report of
one source replaces that source's earlier report.

The payload that reaches the diagnostics cache holds the reports of all the sources, in the order that they
first reported, so one source never erases another. An unchanged report keeps the report that it refers to. A
server with a single source gets its payload unchanged. The sources of a document apply one at a time. A
report that a newer report of another source already covers does not raise `DiagnosticsChanged`.

A pull drops the sources that the server stopped registering. When a dropped source had reported diagnostics,
the merged report of the remaining sources is stored and raised at once, because the remaining sources may
answer that nothing changed. A report of a dropped source that is still being applied when the newer pull
begins is refused, so it cannot bring the source back. A request that the runner repeats after a restart
builds its parameters again. It therefore carries the result id of the new session, never the one of the ended
session.

## Diagnostics version fence

A diagnostics payload reaches the cache through one path for push and pull delivery. Each stage after the
first rejects a stale payload. Semantic tokens pass the last stage, and a store rule of their own replaces the
third, as [versions and late sets](ProviderRequestsInternals.md#semantic-token-versions-and-late-sets)
describe.

1. A push notification for a document that is not tracked follows the path of [an unopened
  document](#diagnostics-for-documents-nothing-tracks), and the cache never sees it. A pull report is parsed
  against the snapshot taken when the request was issued, and its version is that snapshot's version.
2. `DiagnosticsParser.TryParse` rejects a payload whose known version differs from the snapshot version that
  it parses against. A payload without a version passes.
3. `MirroredDocumentTrackerDiagnosticsExtensions.TryStoreDiagnostics` runs under the tracker lock. It rejects
  the payload when the tracked version moved on after the snapshot was taken, which closes the window between
  parse and store.
4. `VersionFencedCache` rejects a payload older than the cached version. It stores an unversioned payload only
  while no version is cached.

A rejected payload raises no `DiagnosticsChanged`. A close that removes a record holding diagnostics raises it
once, with the empty set and no version, so a host that builds a problems list from the events drops the
entry. `InvalidateServerSynchronization` and `MarkServerContentUnknown` reset the cached versions, so the next
payload is accepted whatever version it reports. An unchanged pull report advances the stored result id only
while the tracked version still equals the snapshot version.

A payload that passed the fence describes the text of the snapshot that it was parsed against. That holds also
when the server stated no version. The event, the cached set and `GetDiagnostics` therefore name the number
that the host gave that text. The tracker stores the number with the entries under its lock, because the
history of tracked versions is bounded, and a read after more edits could not map the tracked version again. A
text that the host gave no number states none. The composite names the oldest number of its members, because a
member that computed its set for older text makes the merged set describe that text too.

## Diagnostics for documents nothing tracks

A server that analyzes a workspace publishes diagnostics for files that the host never opened. The provider
drops them by default. `ReportWorkspaceDiagnostics` makes it report them through
`IWorkspaceDiagnosticsSource`.

- **The positions are the server's.** The provider holds no text of such a document, and it reads no file on
  the connection thread. `WorkspaceDiagnosticsParser` keeps the line and character of the server instead of an
  offset. A negative coordinate collapses to zero, and a reversed range collapses to its start.
- **The URI is parsed under `FileUriAuthority`.** The host receives the URI as the identity of a file that it
  may open. A file URI that names another machine is therefore dropped under the default policy. A scheme that
  the profile does not serve is dropped as well.
- **`WorkspaceDiagnosticsStore` keeps the last set of each document, with the result id of its pull report.**
  A document with no diagnostic is not listed. An empty publication ends its entry, unless a result id keeps
  it. A set equal to the stored one raises nothing, so a server that republishes unchanged sets does not wake
  the host.
- **A document the host opens leaves the store.** `DiagnosticsSource.Trigger`, a payload for a tracked
  document and a pull report of a tracked document each drop the entry of that document. The drop removes its
  result id and raises an empty set under the URI that the entry is stored under. The document is then listed
  once, by `IDiagnosticsSource`. The next pull after the host closes the document sends no result id for it,
  so the server answers with a full report.
- **A restart ends what the connection before it reported.** The store stamps each entry with the connection
  that stored it. When the provider becomes ready on a new connection, `DiagnosticsSource` drops the older
  entries. It raises an empty set for each entry that listed diagnostics, because a restarted server never
  minted the old result ids, and it reports only the files that it analyzes now. What the new connection
  reported before that stays.
- **`WorkspaceDiagnosticsRunner` pulls the other files of a workspace, again and again.** For a server that
  advertises `workspaceDiagnostics`, it sends `workspace/diagnostic` when the provider becomes ready, and
  again on `workspace/diagnostic/refresh`. A newer pull replaces the running one. A request has no timeout,
  because a server may hold it open until it has something to report, so only a newer pull, the loss of the
  connection and disposal end it.
  - The runner sends the next request two seconds after each answer, on the provider's clock, as
    vscode-languageclient does, because a server that holds the request open sends no refresh.
  - The runner stops after five failures in a row, until a refresh or a new connection starts a pull, and it
    ends when the connection changes.
  - A server that streams answers reports each batch in `$/progress` under the partial-result token. The
    batches and the response apply in the order that they arrive.
- **A pull report applies to a document that nothing tracks.** `DiagnosticsSource` forgets the document of a
  report that the provider tracks, because its own pull delivers that report with offsets. It stores the
  result id of every other report, which the runner sends back as `previousResultIds`. An unchanged report
  keeps the stored set, and a full report goes through the path of a published payload.
  `DiagnosticsPullCoordinator` pulls tracked documents and never reaches the store.

## Workspace watching

The watching engine, which is the watcher, the debouncer, the supervisor and the snapshot tracker, is the
`Nickelony.Toolkit.FileWatching` package. The [file watching guide](FileWatchingGuide.md) describes it. The
provider adds the part that talks to the server, and the dispatcher and the supervisors come first:

- `WorkspaceChangeDispatcher` creates one `FileWatchSupervisor` per root. Each supervisor takes
  `MissingRootRetryInterval` and the provider's clock, so a missing root is reported and retried. The
  dispatcher also holds the shared `WorkspaceChangeForwarder`, which forwards the changes of all the
  supervisors to the server. It routes each change to the root with the longest matching prefix. An empty
  watch-specification list disables workspace watching entirely.
- The dispatcher follows `ILanguageServerClient.WorkspaceFoldersChanged`. It keeps its roots in an array that
  a change replaces, so a reader iterates the array that it read, without a lock. A folder that joins gets a
  supervisor, which starts in the background once the roots have started, and otherwise starts with them. A
  folder that leaves has its supervisor disposed, and a path below it is outside every root from then on.
- The dispatcher keeps one `FileWatchSupervisor` per planned folder beside the root supervisors. It starts
  them in the background once the roots have started. It plans again on `NegotiatedCapabilitiesChanged`, on a
  change of the workspace folders (a string pattern is relative to them), and at every
  `EnsureWorkspaceFileWatcherStartedAsync`. The replay after a restart calls that method, so the supervisors
  follow the registrations of the new connection.
- A plan with the same folder and patterns keeps its supervisor and snapshot. A supervisor that the plan drops
  is retired before it is disposed, so a batch that it still delivers goes nowhere. A folder outside every
  workspace root is watched as the glob's base says. Each supervisor has a snapshot of its own, so a rescan
  after an outage covers its files.
- `WorkspaceWatchingFactory` creates the default watcher and snapshot tracker of a root, with the file case
  rule of the provider's document identity, unless a replacement factory was given.
- `FileWatchFailureConversion` turns a supervisor's `FileWatchFailure` into the `WorkspaceFileWatchFailure`
  that a host receives through `WorkspaceFileWatchFailed`. It uses the provider's wording and failure code, and
  names the profile's server and language, as `StartupFailure` does. The payload is declared in
  `Provider.Abstractions`, because the provider contract raises the event.

A path belongs to the longest-prefix root, unless a registered supervisor selects the path and the profile's
patterns below that root do not. One change then reaches the server once, whichever watcher saw it.

The sender and the filters decide what reaches the server:

- `WorkspaceChangeSender` sends a forwarded batch to the server as a `workspace/didChangeWatchedFiles`
  notification. When the batch touched a configuration path, a settings push through the client precedes the
  notification. `ProtocolFileChangeConversion` maps each `FileChangeKind` to the protocol's `FileChangeType`. The
  protocol has no rename in that notification, so the dispatcher first splits a `Renamed` change, which a host can
  receive by turning on `FileWatcherOptions.ReportRenames`, into a deleted change of the old path and a created change
  of the new path.
- `ConfigurationPathRule` is the sender's configuration-path test. It accepts a path whose file name equals a
  name of the profile's `ConfigurationFileNames`, under the file case rule of the provider's document
  identity. It asks the profile's hook only for a path that no name accepts. A profile with no names hands the
  hook through.
- `RegisteredFileWatcherFilter` narrows what the sender forwards once the server has registered watchers. It
  matches with `ServerGlobMatcher`, which runs the shared `PathGlobFilter` of
  `Nickelony.Toolkit.FileEnumeration` after it expands the `{a,b}` alternatives of a pattern. A pattern with a
  `[` range accepts every path of its kinds, because forwarding an unrequested change costs less than dropping
  a requested one.
- The sender reads the watchers from the client snapshot on every send. A replay after a restart therefore
  meets the registrations of the new connection. A change sent before the server registered anything goes out
  unfiltered. A configuration path still pushes the settings, whether or not a watcher lists it.
- `RegisteredWatchPlanner` widens the watching to the files that a registered glob selects and that the
  profile's `FileWatchSpecification` list does not. It derives one folder per glob: the leading literal
  folders below the base folder, which is a workspace root or the absolute prefix. It derives one file-name
  pattern: the last segment, with `{a,b}` expanded, and `*` for a `[` range. The pattern is recursive when the
  glob holds a folder segment or no slash. A pattern that the profile already watches below a root plans
  nothing.

`WorkspaceChangeForwarder` decides what happens to a change set that cannot be delivered right now, for every
root:

- A recoverable failure re-buffers the whole batch ahead of the changes buffered meanwhile. A re-buffered
  delete therefore cannot cancel against a newer create for the same path. Recoverable means an `IOException`,
  a disposed connection while the provider is alive, or a send canceled by something other than the caller's
  token.
- A startup that throws or reports no usable connection buffers the batch for a later replay. A throw does not
  escape into the watcher that dispatched the batch.
- An unexpected failure is logged as a dropped batch, because replaying a partially observed batch could
  deliver it twice.
- A dispatch whose caller cancels re-buffers the batch while the provider is alive, and then rethrows. The
  rule is the same whether the cancellation ends the connection start, the wait for the forwarding gate or the
  send.
- A change set that arrives while forwarding is not allowed is dropped instead of buffered. Forwarding is not
  allowed when no client exists or the provider is disposed.
- Buffered changes are replayed when the connection starts or is found healthy, never by a new dispatch. A
  replay canceled before it drains the buffer returns an empty list, because it took nothing from the buffer.
- A buffer that passes `WorkspaceChangeForwarder.DefaultMaxBufferedPaths` buffered entries during a long outage
  empties into the dispatcher, which flags the root of each path.
- The next replay starts a `RescanAsync` of each flagged root's supervisor. It forwards what the root's
  tracked snapshot lacks, so the collapse loses no change inside a root, and the buffer stays bounded.

The forwarder admits operations until its disposal begins. It disposes its synchronization gate when the last
operation in flight leaves, so a late operation never meets a disposed gate. A callback of an operation may
dispose the forwarder, and the release then follows the exit of that operation.
