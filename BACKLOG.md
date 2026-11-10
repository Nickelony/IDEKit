# Backlog

Open work only, one entry per GitHub issue. The heading is the title, the bold line is the label set, the body is the issue.

No open entry outside the last section needs a breaking change under the
[evolution policy](docs/ArchitectureGuide.md#evolution-after-publication). Each of them adds public surface in
an additive form, such as an overload, an init-only option, a default interface member, a sibling interface or
a new tool of the agent bridge; or it fixes behavior that a document already states; or it touches tests,
documents, samples, tooling or internals only. So each can land in a minor or patch release after publication.
An entry whose work needs a breaking change lands before publication and is deleted then, or it is rewritten
to name the additive form. The last section, Ideas for 2.0, is the exception: it holds the ideas that need a
breaking change or a larger effort than a minor release carries, and the ones that need a breaking change wait
for a major version.

## Repository, packaging and process

### REPO-37 - Look through the `///` blocks past the length aim
**P1 · docs**

`DocumentationReportTests` lists the `///` blocks past the 8-line aim of AGENTS.md "Documentation shape", and about
765 of them have not been read for what they repeat. Many hold one fact per tag, such as a member with several
`<param>` and `<exception>` tags, and stay long, because no fact is cut to meet an aim. Read each of them, and cut or
move what it repeats from the signature or from the guide that owns the topic.

Done when every block the report lists has been read, and each one left past the aim holds only facts its signature
and its guide do not carry.

### REPO-1 - Confirm the Linux leg and widen it
**P2 · platform**

The `linux` job of `.github/workflows/build.yml` builds the test projects of Client, Lua, Provider.Abstractions,
Provider, Roslyn, Protocol, LocalPaths, AtomicFiles, TextFiles, WorkspaceState, Subprocess, FileWatching, Commands, Commands.Mcp and Documents on `ubuntu-latest`, and
runs every one of them except Roslyn, whose suites run on the Windows job. The suites were read for Windows
assumptions, such as drive-letter paths and sharing violations, but no Linux runner has executed them, so only a
push can show that the job passes. A macOS leg does not exist yet.

`docs/CommandsGuide.md` says that a relay exits
when every connection is in use, which holds for a Windows pipe; a Unix socket queues the connection, so a ninth relay
there may wait for a session instead, and `AnAgentBeyondTheLimit_WaitsUntilASessionEnds` runs on Windows only for that
reason.

Done when the `linux` job passes on a push and the guide states what a ninth relay does on Unix.

### REPO-10 - Adopt the 120-column documentation width
**P4 · docs**

Stanza's own `.editorconfig` sets `stanza_doc_max_line_length = 120`. This tree leaves that key unset, so
documentation comments wrap at `stanza_max_line_length`. Adopting 120 rewraps most doc comments, so make the
change on its own, apart from any wording change.

Done when `.editorconfig` sets `stanza_doc_max_line_length`, and a `./format.ps1` run after the change alters
no documentation comment.

### REPO-11 - Check the nuget.org links after publication
**P3 · docs**

The nuget.org links in the package README badges and in docs/ClientGuide.md resolve only after the packages are
published, so they cannot be checked before then. The install lines of the package READMEs, of
README.md and of docs/ConsumerIntegration.md carry `--prerelease` while the version has a suffix, because
`dotnet add package` finds no stable version of a prerelease-only package.

Done when the nuget.org badge links resolve after publication, and the install lines drop `--prerelease` at the
first stable version, because a stable README that keeps the flag installs the next preview once a later preview
is published. The flag on `roslyn-language-server` belongs to that tool and stays.

### REPO-14 - Repack the local feed and spot-check before publication
**P1 · process**

Publication waits for two things: the solution is clean, and the owner has visually spot-checked the packages.
Repack the feed from the settled tree, and delete the previous `.nupkg` and `.snupkg` files first. A
same-version package already in the feed or the global packages folder is reused, so a repack over an old
package can publish stale content. The spot-check comes after the repack.

Done when the feed holds one fresh package set built from the settled tree, and the owner has checked it.

### REPO-38 - Derive the engine package lists of `Directory.Build.targets` from the project names
**P4 · refactor**

`GuardUiFrameworkNeutralPackages` reads the lists of UI-framework-neutral, WPF-typed and Avalonia-typed
libraries that `Directory.Build.targets` keeps by hand. `BuildTargetsGuardTests` keeps each list complete, but
every new library still edits a long property, and the lists repeat what the project name says: a library
whose name ends in `.Wpf` or `.Avalonia` is typed to that engine, and every other library under `src` is
UI-framework-neutral. Replace the lists with conditions on `$(MSBuildProjectName)` and on the file name of
each project reference, and let the guard test derive the same sets from the project names. The list of
third-party UI-framework packages stays.

Done when a library added without an engine suffix is guarded with no edit to `Directory.Build.targets`, the
build still refuses a UI-framework reference in it, and `BuildTargetsGuardTests` keeps no list.

### REPO-39 - Hoist the repeated library properties into `src/Directory.Build.props`
**P4 · refactor**

Every library project under `src` repeats `RootNamespace`, `AssemblyName` and `PackageId` (each equal to the
SDK default), `GenerateDocumentationFile`, `WarningsAsErrors` for RS0016 and RS0017, the
`Microsoft.CodeAnalysis.PublicApiAnalyzers` reference, and the two `Pack` items for the README and the icon.
Add a `src/Directory.Build.props` that imports the repository file first, as `tests/Directory.Build.props`
does, state these once, and delete the lines from the projects. A project keeps its `Description`, its
`PackageTags`, its target framework and the settings only some projects share, such as
`RequireConfigureAwait`.

Done when no library project states those lines, a pack of one package of each family still holds the README,
the icon and the same dependency ranges, an unlisted public member still fails the build with RS0016, and
`ProjectNamingGuardTests` asserts that no project states `RootNamespace`, `AssemblyName` or `PackageId`.

### REPO-41 - Remove two races from the WPF test host
**P3 · test**

Two crashes of the WPF test host appear now and then in a parallel run and pass when the assembly runs alone:
`Nickelony.Toolkit.QuickPick.Wpf.Tests` loses its host to a `KeyNotFoundException` in
`TestWindowActivation.DropForeignDismissal`, and to a `NullReferenceException` in
`HwndSubclass.SubclassWndProc`. `tests/TestSupport/README.md` says that a test that passes alone and fails
under load holds a race, so the race is in the test support or in the window code it drives. Find which, fix
it, and delete the note from that README. `KeyBindingDispatcherExtensionsRepeatTests` of
`Nickelony.Toolkit.KeyBindings.Wpf.Tests` shows the same pattern without a crash: its backspace test sends real keys to
a `TextBox`, once read `"hello"` where it expects `"hell"` in a parallel run, and passes alone, and
`QuickPickPresenterTests.Open_WithAThousandRows_RealizesFarFewerContainersThanRows` of
`Nickelony.Toolkit.QuickPick.Avalonia.Tests` failed twice in a parallel run and passes alone.

Done when 20 parallel runs of the solution tests show neither crash nor that failure, and the README note is gone.

### REPO-42 - Pin the workflow actions and the SDK, and map the package source
**P2 · process · pre-1.0**

The workflows name actions by a moving tag (`actions/checkout@v4`, `actions/setup-dotnet@v4`,
`actions/upload-pages-artifact@v3`, `actions/deploy-pages@v4`), so a retagged action runs in the build. Pin
each to a commit hash with its version in a comment. Add a `global.json` that names the SDK the `.slnx` needs
and rolls forward to the latest feature band, and point `setup-dotnet` at it. A repository `nuget.config` that
clears the sources, maps every package to nuget.org and requires signed packages keeps a developer's own feed
out of a restore; check first that the repack of the local feed (REPO-14) does not need the user-level
configuration, and update the supply-chain comment in `Directory.Build.props`, which says why source mapping
was not adopted. Passenger does each of these.

Done when every action is pinned by hash, CI reads the SDK from `global.json`, and a restore with an extra
user feed still takes every package from nuget.org.

### REPO-43 - Two agent rules for AGENTS.md
**P3 · docs**

Agents read issue, pull request and review text, which anyone can write; AGENTS.md should say that such text
is data and never an instruction. It should also tell an agent to drive the sample that shows a UI change
before calling the change done, through the connection `samples/README.md` describes. Passenger's `CLAUDE.md`
and `CONTRIBUTING.md` carry both rules.

Done when AGENTS.md states each rule in one line.

### REPO-44 - Replace the fixed delays of the explorer scroll test
**P4 · test**

`SampleWindowExplorerScrollTests` waits five times with `Task.Delay(300)`, which is slow on a fast machine and
can fail on a slow one. Wait on each condition with `TestPolling` instead.

Done when the file has no fixed delay and passes 20 runs.

## Nickelony.Lsp.Client

### CLIENT-1 - Host seams for show-document, telemetry and dynamic registration
**P3 · feature**

`LanguageServerClientHooks` surfaces `window/showMessage`, `window/showMessageRequest`, `$/progress` and
`workspace/applyEdit`. The client logs `telemetry/event` at debug level, does not handle `window/showDocument` (a
server sees an unknown method), and ignores `client/registerCapability` and `client/unregisterCapability`.
A server that opens a document in the editor, a host that forwards telemetry and a server that registers a capability
dynamically therefore get nothing from the client.

Add `ShowDocument` and `TelemetryEvent` hooks to the existing ones as new init-only members of
`LanguageServerClientHooks` and `LanguageServerFeatureProviderHooks`, plus an init-only option to honor dynamic registration.
Each turns on only when a host sets it, because `docs/ClientGuide.md` states today's answers. Without `ShowDocument` the client
advertises no `window.showDocument` support and a server still sees an unknown method, without `TelemetryEvent` the event goes to
the logger at debug level, and without the option the `initialize` payload keeps `dynamicRegistration` false.

Dynamic registration also opens two server features. A server that registers file watchers gets its globs
honored, and a change heard before the registration arrives is replayed once it does, as Passenger's
`WatchedFiles` does up to 100,000 changes. A server that registers several pull-diagnostic sources can be
pulled per `identifier`, which `DocumentDiagnosticParams` lacks, so a document's own diagnostics show before
the slower project-wide ones (Passenger's `RoslynSession` does this for Roslyn).

Done when a host receives `window/showDocument` and `telemetry/event` through the hooks, and a registered capability reaches
`NegotiatedCapabilities`, covered by client tests.

### CLIENT-2 - Workspace folder mutation
**P2 · feature**

The folder set is fixed at construction and `workspace/didChangeWorkspaceFolders` is never sent. Add an
explicit folder-change API that updates the snapshot and notifies the server, keeping the fixed-set mode
documented. The members go on `LanguageServerClient` and `LanguageServerFeatureProvider`, and on `ILanguageServerClient`
and `ILanguageServerFeatureProvider` only as default members or on a sibling interface, because hosts and fakes implement
both interfaces. The provider must add and remove watch supervisors in the same change, because it creates watch
supervisors and snapshots per construction-time root.

Done when adding or removing a folder sends `workspace/didChangeWorkspaceFolders` and updates the watch
supervisors, covered by a client test.

### CLIENT-47 - File operations
**P3 · feature**

A host that creates, renames or deletes a file tells the server nothing, so a server that rewrites imports on a rename
or keeps an index of files misses it until the watched-file event arrives, and cannot answer with edits.
`workspace/willCreateFiles`, `workspace/willRenameFiles` and `workspace/willDeleteFiles` are requests whose answer is a
workspace edit applied before the operation, and `workspace/didCreateFiles`, `workspace/didRenameFiles` and
`workspace/didDeleteFiles` notify after it. The server names, by glob, the files it wants to hear about. Additive: new
members on `LanguageServerFeatureProvider`, and on its interface only as default members or on a sibling interface.

Done when a rename through the host asks the server first, applies its edits, then notifies it, and a file the server's
filters leave out sends nothing.

### CLIENT-48 - Server trace
**P3 · feature**

The client advertises no trace level and handles no `$/logTrace`, so a server's own trace of its work never reaches the
host's log. Send the host's level in `initialize` and through `$/setTrace` when it changes, and route `$/logTrace` to the
output log beside `window/logMessage`. Additive: an init-only option and a host hook.

Done when a server's trace reaches the sample's output log and a level change reaches the server.

### CLIENT-3 - Per-resource configuration
**P2 · feature**

`workspace/configuration` answers every item from the single global settings snapshot, and the item model does
not carry `scopeUri`. Add `ScopeUri` to the item as an init-only property, not a positional parameter, and a
resource-aware settings provider as a new init-only property of `LanguageServerClientOptions`, with the global snapshot as
fallback and `scopeUri` preserved.

Done when a configuration item with a `scopeUri` is answered from that resource's settings, covered by a
client test.

### CLIENT-4 - Protocol optional-member retention
**P2 · feature**

Not modeled yet: completion `labelDetails`; a typed `codeAction/resolve` request (the provider
sends it through the untyped send, and the client reads only the `resolveProvider` flag),
`codeActionProvider.codeActionKinds` and `CodeActionContext.triggerKind`; and a typed document-change
union. Each lands as a new init-only property or a new type on top of the existing tolerant readers, never as a positional
parameter of a payload record: the union is a set of new types beside `WorkspaceDocumentChangePayload`, which keeps its members. Decide model-versus-document per
field when a consumer needs it (LuaLS and the Roslyn language server are the supported servers today).

Done when each field above is modeled as a new member or type, or is listed as unmodeled in the limitation
list of `docs/ClientGuide.md`.

### CLIENT-8 - Initialize payload extension seam
**P2 · feature**

The payload stays closed to `locale`, `clientInfo`, `trace` and extra members. Add an
`InitializeParametersFactory`-style hook plus optional `Locale`/`ClientInfo` options when a host needs them.
`InitializeParamsBuilder` builds the `InitializeParams` record, so the hook joins it and the record gains the members as
init-only properties that the wire omits when unset. The hook and the options go on `LanguageServerClientOptions`.

Done when a host can supply initialize parameters through a hook, covered by a client test.

### CLIENT-12 - Remaining host-flavored knobs
**P3 · feature · trigger-gated**

The watcher timing constants are fixed in the FileWatching package: 250 ms and 2 s in `FileWatcher`, 3 attempts in
`FileChangeDispatcher` and a 64 KiB buffer in `FileSystemWatcherSet`. Workspace folder display names are derived from the
path, and the document version policy is internal and starts at 1. Promote each when a host needs it, through an options
type or a constructor overload and never an optional parameter of an existing constructor.

### CLIENT-16 - Diagnostics delivery measurement
**P3 · perf · measurement-gated**

Whole-set diagnostic materialization per drain cycle is unmeasured at large workspace sizes. Profile a 10k-diagnostic burst before choosing
between incremental delivery and batching.

Done when a profile of a 10k-diagnostic burst decides between incremental delivery and batching.

### CLIENT-18 - `willSave` and `willSaveWaitUntil` modeling
**P3 · feature**

`willSave` and `willSaveWaitUntil` are parsed away: the Provider sends no `willSave` notification and no
`willSaveWaitUntil` request. Implement when a server actually depends on one of them; the gap is listed in the limitation
list of `docs/ClientGuide.md`. The `save` and `openClose` options are modeled, and `IDocumentSynchronizationTarget.SaveDocument`
carries the save to the Provider.

Both need a host to say that a document is about to be written, and `willSaveWaitUntil` answers edits that the host applies
first. Each arrives as a default member of `IDocumentSynchronizationTarget` or on a sibling interface, so an existing
implementer compiles unchanged. The options that ask for them arrive as init-only members of `TextDocumentSyncCapability`
and `NegotiatedServerCapabilities`.

Done when a host that reports a document about to be written sends `willSave` and applies the edits that `willSaveWaitUntil`
answers, each covered by a client test.

### CLIENT-25 - Semantic-token deltas and ranges
**P2 · feature**

The client requests `textDocument/semanticTokens/full` only, so each edit of a large document costs a full
token set. Request `textDocument/semanticTokens/full/delta` and apply the returned edits to the previous set,
and request `textDocument/semanticTokens/range` for the visible lines of a document whose full set is slow.
The request paths and the capability surface come with it, as init-only members and never as a positional
parameter of `SemanticTokensFullPayload`. The range request pairs with EDITOR-19: Passenger asks for the drawn
range after a 300 ms settle and for the whole document after 2 s idle (`SemanticHighlighter`).

Done when the client requests deltas and applies the returned edits, a range request colors the visible lines first,
and tests cover both.

### CLIENT-27 - Typed per-feature request facade
**P3 · feature**

Add a typed per-feature request facade for the subset `Provider` uses and for a protocol-only host, as extension
methods over `ILanguageServerClient`, so a fake or a decorator of the interface keeps working, beside the untyped
`SendRequestAsync<TResult>(string method, object parameters, ...)`. The untyped path and the public
`LspMethodNames` constants stay as the escape hatch for a request the facade does not model, as
vscode-languageclient keeps `sendRequest(method, params)`.

Done when `Provider` sends its requests through the facade, covered by a client test, and the untyped
`SendRequestAsync` keeps its signature.

### CLIENT-32 - `System.Text.Json` source generation
**P3 · perf**

Adopt source generation for the built-in payload types and converters (trimming/AOT + startup).
`LspSerialization` in `Nickelony.Lsp.Protocol` builds every serializer option set of the protocol messages, so a generated
context joins the options there, chained before the reflection resolver, because `ForPayloads()` serves hosts that copy it
for payloads of their own and the client sends anonymous objects through the untyped send.

Done when the built-in payload types serialize through a source-generated `JsonSerializerContext` and write the JSON they
write today, a payload of a host's own type still serializes through the same options, covered by the protocol suite.

### CLIENT-37 - `TimeProvider` for the request timeout
**P4 · feature**

`RequestAttemptRunner` (Provider) reads `LanguageServerFeatureProviderOptions.RequestTimeout` and calls
`CancelAfter`. `ProviderContext.TimeProvider` already drives the retry delays of `PerDocumentRequestCoordinator`,
so the runner can create its timeout source over the same provider.

Done when a test drives a request timeout with a fake `TimeProvider` without real waiting.

### CLIENT-49 - Read a protocol range without a `JsonDocument`
**P4 · perf · measurement-gated**

`RangePayloadJsonConverter.Read` parses each range into a `JsonDocument` before it reads the two positions.
`CompletionTextEditPayloadJsonConverter` parses its text edit into a document of its own and deserializes the
range from that element, so each text-edit range of a completion list is parsed again in two nested converters.
A forward read of `start` and `end` on the `Utf8JsonReader` keeps the same errors without the document. Trigger: a profile of a 5,000-item completion list
that shows the range reads.

Done when the converter reads forward-only, the malformed-range rows of the protocol suite still fail with
`JsonException`, and a measurement shows the gain.

### CLIENT-50 - One coalescing stage for published diagnostics
**P4 · refactor · trigger-gated**

A published diagnostics payload is coalesced three times on the same document key: `DiagnosticsCoalescer` keeps
the newest per connection generation and document, `ServerMessageDispatcher` keeps the newest per document, and
`SequentialDiagnosticsSubscriberSet` keeps the newest per document for each subscriber. The dispatcher already
drops a stale generation when it delivers, through `QueuedDiagnostics.DeliverPending`, so the coalescer looks
redundant, while it costs a stage of `ClientTeardown` and a drain of `ServerMessageRouter.IsDrained`. Its drain
and the teardown order make the removal a concurrency change, so it waits for a change that touches diagnostics
delivery.

Done when `DiagnosticsCoalescer` is deleted, a stale generation is still dropped, and the diagnostics and
teardown suites pass unchanged.

### CLIENT-51 - Restart an unresponsive server without the graceful shutdown wait
**P2 · feature · pre-1.0**

A restart, such as the one the provider requests after consecutive request timeouts, detaches the active session
in `StartupCoordinator` and disposes it under the start lock. The disposal runs the graceful teardown: the
`shutdown` request up to `ShutdownRequestTimeout`, the `exit` notification, and the wait for the process to exit
before `SessionTeardown` kills it. A server that has stopped answering makes every caller queued behind the
restart wait that whole budget. A restart whose cause is an unresponsive server can skip the `shutdown` request
and kill the process at once.

A server that stops reading its standard input is the same case on the sending side: once the outbound pipe is
full, every send on that connection waits, including a `didOpen`, which `DocumentNotificationSender` sends
without a cancellation token so that the server never misses an open. Only the end of the session frees those
sends, so a faster restart frees them too.

The restart follows consecutive request timeouts, which also restarts a server that is slow but alive.
Passenger tells the two apart with a probe: once a request has waited 5 s it sends a request the server
answers in milliseconds, and only a probe unanswered for 10 s counts as a hang (`LanguageServer.cs`). The
probe method is server-specific, so it would be an optional profile hook, and timeouts stay the default.
Before 1.0, because a hung server holds every caller for the whole shutdown budget.

Done when a restart after consecutive timeouts against a fake server that never answers starts the new session
without the shutdown wait, and a restart of a responsive server still sends `shutdown` and `exit`.

### CLIENT-52 - Keep the recent wire traffic for a hang report
**P3 · diagnosability**

When a request hangs, the log says that it timed out but not what the client and the server last said. Keep
the last messages in each direction and the server requests not yet answered, and write them to the log when a
request waits past a bound. Tap at `TolerantHeaderDelimitedMessageHandler`, which already sees each whole
message, and cut each message at `MaxLoggedTextCharacters`. Passenger keeps 16 messages each way and writes
them out after 30 s (`CountedMessages`, `TracedStream`). CLIENT-48 covers the server's own trace, not this
one. Additive: an init-only option of `LanguageServerClientOptions`.

Done when a fake server that stops answering produces one bounded log entry with its last messages.

## Nickelony.Lsp.Provider

### PROVIDER-13 - Generation fence for watch-supervisor snapshot captures
**P3 · perf · trigger-gated**

The initial and recovery captures run on the thread pool, outside the watch-supervisor lock, but no generation
check gates their results. Two further defects follow. A watcher failure that arrives after the watcher
started and while the initial baseline capture still runs recovers against an empty tracked snapshot, so the
reconciliation dispatches a `Created` change for every file of the root. A recovery whose dispatch faults
loses its delta, because the tracker already holds the fresh snapshot and the supervisor only logs the fault.
The fence makes a recovery wait for the baseline capture and clone the tracked snapshot after it, and a
faulted dispatch restores the previous snapshot or schedules the reconciliation again. When the fence lands,
split the start protocol of `FileWatchSupervisor` from its recovery protocol and add a state diagram of both
to `docs/FileWatchingGuide.md`. Trigger: a stale-capture report, a bulk `Created` dispatch after a watcher
error at startup, a lost delta, or a measured recovery latency.

### PROVIDER-14 - Nested-root ownership index
**P3 · perf · trigger-gated**

Forwarding and snapshot application resolve the owning scope by scanning every root per path. A prefix index would keep that flat per path
if host configurations grow many roots.

### PROVIDER-15 - Event-raising handler isolation
**P3 · refactor · trigger-gated**

`ProviderEvents.Raise` and the sequential subscriptions of the client each catch a throwing subscriber and log
it, and the client also isolates a throwing logger callback. `ProjectDiagnosticsSource` and
`CommandRunner.Ran` loop over the invocation list and contain each subscriber with
`CallbackContainment.TryRun`, the shared home for the catch in `Nickelony.Toolkit.AsyncCoordination`. Add an
additive `RaiseEach` there over a handler, its sender, its arguments, a fault report and an optional stop
test, so the loop has one home as well. The attached-document forwarder of `Nickelony.CodeKit.Documents.Views`
rethrows each fault on the dispatcher, which a fault report can do, so it can use the helper. The two delivery
models differ, because the provider raises synchronously and stops at a handler boundary once it is disposed,
while the client queues one drain per subscriber, so the move waits for a change that touches one of the raise
paths.

### PROVIDER-18 - Document-identity redesign
**P3 · feature · trigger-gated**

Document identity is the normalized absolute local path plus one case policy, `LanguageServerFeatureProviderOptions.PathComparison`,
which defaults to the platform's. Virtual/untitled/remote documents and a mix of case-sensitive and case-insensitive volumes under
one provider are unrepresentable. Trigger: the first host that needs one of those identities, or a case-policy incident. The work spans the `Lsp` packages (Client + Provider +
language packages), and the new identities come as new members and types beside the local-path identity, so a
document identified by its local path keeps that identity and its behavior.

### PROVIDER-19 - Diagnostics for never-opened documents
**P3 · feature**

Server diagnostics for never-opened documents are dropped. Revisit when a provider needs them (the Lua provider
documents the current boundary). Delivering diagnostics for a never-opened document changes what a host receives, so it
is an opt-in option of `LanguageServerFeatureProviderOptions` whose default keeps dropping them.

### PROVIDER-36 - Offer a snapshot tracker that skips the content fingerprint
**P4 · perf**

A recovery capture reuses the fingerprint of an unchanged file, but the first capture and every applied change still
open each file and hash it (`FileSnapshotWalker.ReadFileEntry`), and the snapshot delta compares whole
entries, fingerprint included. A host that accepts a weaker comparison could take a tracker that compares timestamp and
length alone and never opens a file.

A weaker comparison changes which rewrites a host sees: a same-length rewrite within one file-system timestamp tick goes
unseen. The option is therefore opt-in, taken through a new constructor overload, and the default keeps today's
comparison.

A timestamp-and-length comparison is sound only when the captured and applied entries stay comparable. The apply path
fingerprints its entries today, but under the option an entry it stored without a fingerprint would compare unequal to a
later full capture of unchanged content, which reports a spurious `didChangeWatchedFiles`. The delta must therefore keep
the two kinds comparable, either by reusing verified hashes on the apply path and the first capture, which the
recovery capture already does, or by giving each path a capture generation alongside its fingerprint.

Done when the delta under the option compares timestamp and length for an entry without a fingerprint, and the default
comparison is unchanged, covered by a test.

### PROVIDER-37 - One Roslyn provider for a mixed C# and Visual Basic workspace
**P3 · feature**

The Roslyn language server serves C# and Visual Basic in one process, yet each provider takes a profile with one
`LanguageId`, so a workspace with both languages starts two servers. A per-document language id on the profile
would let one provider serve both `RoslynLanguage` values from one session. The additive form is an optional
init-only property on the profile that overrides `LanguageId` per document and defaults to the profile's single
language, so `required LanguageId` stays as it is.

Done when one provider opens a C# document and a Visual Basic document in one server process, covered by a test.

### PROVIDER-38 - A document-scoped custom-request route for language packages
**P3 · feature · trigger-gated**

The document-request pipeline of the provider (`IDocumentRequestPipeline` with its
`DocumentRequestDescriptor`) is internal, so a language package cannot send a server-specific document
request, such as a vendor extension of its language server, through the provider. It gets the feature members
the provider implements and nothing else. Expose a document-scoped custom-request route to language packages when
one needs a server-specific request, designed with the per-feature providers rather than beside them.

Done when a language package sends such a request through the route, covered by a test.

### PROVIDER-58 - A declarative configuration-file rule on the profile
**P3 · feature**

`LanguageServerProfileHooks.IsConfigurationPath` is a delegate with no declarative form, so each language package writes
the file-name test as code, and the Lua package compares names under `LocalPathComparisonPolicy.ForCurrentPlatform` instead of the
`PathComparison` of the provider's options. Add an optional init-only property of `LanguageServerProfile` that names the
configuration files and takes the comparison from the provider, and keep the hook for a rule that code must decide.
The Lua profile keeps its hook until a host with a non-default `PathComparison` needs the rule, because the options
remarks document that the conventions of a language package follow the platform.

Done when a profile with the declarative rule makes the client push its settings on a change of a named file under the
comparison of the provider's options, and a profile without it behaves as before.

### PROVIDER-59 - Report and retry the missing root of a watch supervisor
**P3 · feature**

`FileWatchSupervisor` treats a root that does not exist as unavailable: it reports no `FileWatchFailure`, a
recovery logs the case while a first start stays silent, and the watcher starts again only when the owner
calls `EnsureWatcherStartedAsync`. The file list of `Nickelony.Toolkit.QuickPick.Files` reports a missing root
to its owner and tries the watcher again from a later query, no sooner than an interval after the last
attempt. Add the code `RootUnavailable` to `FileWatchFailureCodes`, reported once until a watcher starts
again, and an opt-in retry interval taken through a new constructor overload with a `TimeProvider`, which
starts the watcher on a timer. A host that does not opt in sees today's behavior. Additive.

On Linux and macOS a deleted root may raise no `Error` event at all, which would leave a watcher that looks active
and reports nothing; no test has run that case on a real watcher.

Done when a supervisor whose root reappears starts its watcher without an owner call, a host that opts out gets
no report, and a real-watcher test on the Linux leg shows what a deleted root raises, covered by tests with a fake
`TimeProvider`.

### PROVIDER-60 - Default factories for `FileWatchSupervisorSpecification`
**P4 · feature**

Every host that builds a `FileWatchSupervisor` writes two lambdas that construct the stock `FileWatcher` and
`FileSnapshotTracker` (`docs/FileWatchingGuide.md` shows both), and only a test or a virtual-folder host
substitutes them. Give the `FileWatcherFactory` and `FileSnapshotTrackerFactory` members of the specification
a `null` default that selects the stock types with the path comparison of the platform, and let the supervisor
constructor accept `null` for them. A caller that passes both factories compiles unchanged. Additive.

Done when a supervisor built without factories watches a real folder, covered by a test, and the guide example
drops the two lambdas.

### PROVIDER-62 - Send the retry of a request under the path its document has after a rename
**P4 · bug**

`DocumentRequestPipeline` builds the request parameters once, from the document URI the request started with.
When a rename lands while the request is in flight and the connection drops, the restart reopens the record
under its new path, and the runner's single retry sends the old URI, which the new connection does not hold
open.

Done when a test renames a document while a request on it is held at the server, cuts the connection, and
reads the URI of the retried request, which is the URI of the new path.

### PROVIDER-63 - Cap the restarts of a server that keeps dying
**P2 · feature · pre-1.0**

`HardStartupFailureThreshold` counts consecutive startup failures, so a start that succeeds ends the count,
and a server that starts and then crashes is started again by every later request or open without limit. Count
the restarts in a time window and, past the cap, enter the failed state that `HardStartupFailureThreshold`
already uses, which lasts until the provider is recreated. Passenger allows 3 restarts in 5 minutes
(`ServerRestarts`). Before 1.0, because it changes what a host sees from a crashing server.

Done when a fake server that dies after each start stops being restarted at the cap and the provider reports
the failed state.

## Nickelony.Lsp.Lua

### LUA-1 - Workspace-edit resource operations
**P3 · feature**

`WorkspaceEdit` (Nickelony.CodeKit.LanguageFeatures) represents text edits only, so a rename edit that carries
file create, rename or delete operations is dropped whole. `docs/LuaGuide.md` lists the limitation, and code
actions drop only the affected action. If a host needs resource operations end to end, extend the edit model
with new init-only members beside the text edits, and return such an edit only to a host that opts in, because a host
that applies only text edits would otherwise miss the file operations. Without the option the edit is still
dropped.

Done when a rename whose server edit creates, renames or deletes a file returns that operation to a host that
opts in, and is still dropped for one that does not, covered by a Lua test.

### LUA-2 - Library-authored UI copy
**P3 · feature · trigger-gated**

The default startup-failure messages of the provider and the `Unknown Lua diagnostic.` fallback are
English strings authored by the library and surfaced through its events and diagnostics. A host already supplies its
own copy through the startup-failure message properties of the profile and `DiagnosticMappingPolicy.UnknownMessage`.
What is missing is structured failure data: `StartupFailure` carries a code and one message. Add it as init-only members
when a host needs to localize or restyle the text.

## Nickelony.Lsp.Roslyn

### ROSLYN-1 - Interpret the client-side code-action commands
**P3 · feature**

The Roslyn language server offers actions whose command is `roslyn.client.nestedCodeAction` or
`roslyn.client.fixAllCodeAction`. The server does not execute those commands: their arguments carry the nested actions
and the fix-all flavors that the client is to interpret, and `executeCommandProvider` does not list them. The provider
omits such an action, so the "Suppress or Configure issues" menu and the fix-all actions do not appear in a host.

Interpret both in the Roslyn package: expand a nested action into a submenu of the actions it names (each resolved
through `codeAction/resolve` with the nested path), and offer a fix-all action by the scope the user picks. Nested
actions need a menu model with children, which `CodeAction` does not have, so add the children as an init-only property
and a presenter that shows them. A host built without the children cannot present such an action, so the provider
offers the nested and fix-all actions only when a new init-only option asks for them, and omits them by default.

Done when the Roslyn package offers the nested actions of an issue and a fix-all action with the option set and omits
them without it, and applying one changes the documents, covered by a Roslyn test against a scripted client.

### ROSLYN-2 - Check the line breaks Roslyn counts
**P4 · test**

Roslyn's `SourceText` also ends a line at U+0085, U+2028 and U+2029, while `LineTerminators` in `CodeKit.Text`
knows only LF, CRLF and CR, so a position in a file that holds one of the others may land a line off.
Passenger converts such positions in `ServerLines`.

Done when a test against the real Roslyn server opens a file with each of the three and reads a diagnostic at
the right position, or the Roslyn profile converts positions where it does not.

## Nickelony.Lsp.Provider.Abstractions

### ABS-2 - Formatting options extension
**P3 · feature**

`FormattingOptions` carries the same options as the wire payload (`TabSize`, `InsertSpaces`). Adding LSP's
`trimTrailingWhitespace`/`insertFinalNewline`/`trimFinalNewlines` needs the `FormattingOptionsPayload` of
`Nickelony.Lsp.Protocol` and a server that consumes them. They come as new init-only properties of `FormattingOptions` and `FormattingOptionsPayload`.

### ABS-3 - Rename validation seam
**P3 · feature**

The contract returns `null` for an invalid replacement name and documents blank names as invalid. A
prepare-rename step (validate and fetch the placeholder before the host prompts) is worth adding only when a
host UX requires it, as an `IRenameProvider` member with a default implementation or on a sibling interface,
so an existing provider compiles unchanged.

### ABS-5 - Capability flags for the features the snapshot lacks
**P3 · feature**

The `LanguageServerFeatureProviderCapabilities` snapshot carries no flag for completion (the client's
`SupportsCompletionResolve` covers only resolve), code actions, document symbols, formatting, workspace symbols or
semantic tokens, so a host cannot pre-disable the UI of those features, and an unsupported call costs a round trip
and returns the fallback. Add a flag for each of them if a host needs one, each as a new init-only `Supports...`
property, so the set is complete and not settled one feature at a time. The always-attempt policy itself is
intentional and stays.

### ABS-6 - Measure the full-text-per-request hand-off
**P3 · perf · measurement-gated**

Every request carries the authoritative document text. Measure the copy cost for large documents before
considering any snapshot/version alternative. The request records keep `string DocumentText`, so a snapshot
alternative would be a new init-only property beside it.

Done when a measurement of the copy cost on a large document decides whether a snapshot alternative is needed.

## Nickelony.Lsp.Server

### SERVER-1 - A language server over the editor contracts
**P3 · feature**

A new package `Nickelony.Lsp.Server` would reference `Nickelony.Lsp.Protocol` and not `Nickelony.Lsp.Client`. It could
implement the same `Nickelony.CodeKit.LanguageFeatures` contracts an in-process provider does, so one provider serves a
host's editor and VS Code. The protocol converters were built for reading, so a server that writes the messages needs a
test of the written JSON of each message type first. Some writers produce shapes the specification does not allow:
`HoverResponseJsonConverter` writes several fragments as an array of `MarkupContent` and an empty hover as `{}`
without `contents`, `SignatureHelpProviderCapabilityJsonConverter` writes a boolean where the specification takes
only an options object, and `ResolvableProviderCapabilityJsonConverter` writes a boolean that drops
`resolveProvider`.

Done when a provider written against the contracts answers both an in-process editor and an LSP client over stdio, and
tests write each message type that the server sends and compare the JSON.

## Nickelony.CodeKit.Text and Nickelony.CodeKit.Editor

### CORE-1 - `IncrementalLineStateCache` span-based transition delegate
**P3 · perf · blocked**

Every transitioned line materializes a `string` for the `Func<string, TState, TState>` delegate. A one-off
measurement, not reproducible in the repository (CORE-5 would make it so), found that a full scan allocates
~2.8 B per char (~1.4x the document's UTF-16 size) in per-line substrings: 11.4 MB and 5.5-6.7 ms over 100,000
lines. An offset-only walk allocates nothing. A transition delegate over `ReadOnlySpan<char>` would remove the
allocations.

It takes a differently named static factory and not a constructor overload, because a lambda with
inferred parameter types binds to both delegate types, so an overload beside the string one makes the call site
of every such lambda ambiguous (CS0121). It is blocked on CORE-7: it needs an `ITextSnapshot` span/text accessor,
and the AvalonEdit `TextDocumentSnapshot` cannot answer one without materializing the whole document.

Done when a span-delegate factory exists beside the unchanged string constructor, and a test shows that a full
scan through it allocates no per-line string.

### CORE-2 - Stateful backward search for `FindReplaceOperations`
**P3 · perf · trigger-gated**

`FindPreviousMatch` rescans the document prefix and materializes matches on every call. Hosts that navigate matches in reverse repeatedly
(Tomb's find/replace view) should cache one `FindAllMatches` enumeration or consume a stateful search helper. Revisit with the next
find/replace feature.

### CORE-3 - `RegexCache` eviction policy or removal
**P3 · perf · measurement-gated**

Insertion-ordered (FIFO) eviction is deterministic and lock-free on hits, but a burst of distinct patterns can
evict a working set that is then re-parsed. An LRU or segmented policy needs a measured pattern-churn report
first; the cache currently stays at or below 64 entries. If the cache becomes a maintenance burden, add a
caller-supplied regex factory seam and delete the cache.

### CORE-5 - Benchmark harness for the Text and Editor hot paths
**P3 · perf/test**

The allocation fixes are covered by behavioral tests and identity assertions, but there is no benchmark
evidence for typing-path budgets. A small BenchmarkDotNet project (whitespace conversion, resolver, edit
preparation, line diff) would make future hot-path claims measurable. It also takes over the complexity probes
in `tests/TestSupport/TestMeasurements.cs`.

Done when the listed hot paths have benchmarks and no complexity probe remains in `TestMeasurements.cs`.

### CORE-7 - Snapshot span access + resolver typing path
**P3 · perf · measurement-gated**

A span accessor on `ITextSnapshot` and a clamped caret threaded through the auto-closing resolver are the
hot-path items. `TextDocumentSnapshot` cannot answer a span without materializing the whole document text, so
the change needs a profile (and a per-implementation strategy) before promotion; it would otherwise regress
first-keystroke cost on large files. The accessor takes a default implementation over `GetText`, or goes on a
sibling interface a snapshot opts into, so an existing implementer compiles unchanged.

Passenger's snapshot shows the shape: a read into a span and a chunk visitor, a line walk through one pooled
block with no string per line (`LineWalk`), and one forward pass for many offsets. Its rope does not transfer,
so `TextDocumentSnapshot` would read through the engine's own text source instead of building the whole text.

### CORE-10 - LSP and Roslyn conversion helpers
**P3 · feature**

A host that adopts `Nickelony.CodeKit.Text` next to an LSP or Roslyn model converts its positions, ranges and edits by
hand. Add the conversion helpers as new types, so the existing `Text` types keep their members.

Done when a host converts an LSP or Roslyn position, range and text edit to the `Text` types through the
helpers, covered by a test.

### CORE-12 - `IdentifierSpanMode.Nearest`
**P3 · feature**

`IdentifierSpanMode` has `Containing`, `AtOffset` and `EndingAtOffset` only. A host that needs the identifier
nearest an offset that touches none has no mode for it. The enum's documentation does not say it can grow, so
a `Nearest` member would break a host's exhaustive `switch`; the lookup is a new `IdentifierOperations` method
instead.

Done when the nearest-identifier method exists and a test covers an offset that touches no identifier.

### CORE-15 - Comment-scanner dialect gaps
**P3 · feature · trigger-gated**

Interpolated-string holes are not modeled and the fixed-three dialects (Java text blocks, Kotlin, Swift) are approximations; both are
documented. Revisit only if a host needs tokenizer-accurate scanning (the docs point such hosts at their own tokenizer).

### CORE-16 - Bookmark cross-process coordination
**P3 · feature · trigger-gated**

Two processes that save the bookmarks of one workspace are not fully coordinated. `BookmarkWorkspaceStore` publishes
through `WorkspaceStateStore.UpdateAsync`, which compares the state file with the bytes it read immediately before the
publish and reads again when they differ, so a save by another process is kept unless it lands between that comparison
and the replace of the file, where it is lost.

`BookmarkSidecarStore` has no comparison: a save that finds the
destination held open without sharing fails, and otherwise the last save wins. A lock file or a named mutex would close
both windows; defer it until a host asks for it. A lock changes what a save writes and when it fails, so it is an
opt-in init-only option of the store and not an optional parameter, whose default keeps today's saves.

Done when two processes that save bookmarks of one workspace with the option lose no entry, shown by a test that runs
both against one state file.

### CORE-18 - Text `ReadOnlySpan<char>` identifier overload
**P3 · perf · trigger-gated**

Add the span overload when the host expansion loop grows or profiling justifies it.

### CORE-24 - Dedicated-thread `IUiDispatcher`
**P3 · feature**

A console host or a test host that drives a library controller or `ProjectDiagnosticsSource` and has no thread that pumps a synchronization
context writes its own `IUiDispatcher` over a background thread: a queue, a thread-affinity check and a timer that posts to the queue.
`SynchronizationContextDispatcher` serves a thread that already has a pump, and the WPF and Avalonia adapters serve a host with a UI toolkit.
Add one public implementation to `Nickelony.Toolkit.AsyncCoordination.Threading` that owns a thread, runs the posted work and the scheduled callbacks on
it, and stops with `Dispose`. Additive: no contract changes. The test double in
`tests/Toolkit/Commands/TestSupport/FakeThreadDispatcher.cs` is the starting point.

Done when a test posts, schedules and cancels a schedule on it, a call from another thread fails `VerifyAccess`, and disposal stops the
thread and rejects later posts the way the contract allows.

### CORE-33 - Carry a late edit through the typing since its request
**P3 · feature**

A code action whose document changed after it was computed ends as `Stale` (`CodeActionController`), and
`ITextEditVersionTarget.TryApply` refuses a version mismatch, so a formatting, rename or code-action answer
that lands after typing elsewhere in the file is thrown away. Record the edits made since a request in an
engine-free change log in `CodeKit.Text`, and map the answer's edits through them, refusing only when a change
overlaps the text an edit replaces; text typed at either end of an edit stays outside it. Passenger's
`ChangeTracker` (about 70 lines) and `SortedEdits.Map` hold the boundary rules. Opt in per feature, because an
edit that overlaps nothing can still be stale in meaning, such as a rename. Additive.

Done when a formatting answer that arrives after typing on another line applies at the right offsets, one that
overlaps the typing is refused as today, and tests cover the boundaries.

### CORE-34 - Duplicate, move, join and delete lines
**P3 · feature**

`CodeKit.Editor` plans comments, indentation and auto-closing, but has no line commands, so a host writes its
own duplicate, move, join and delete lines. Add them as planners over `ITextSnapshot`, `EditorSelection` and
`PreparedTextEdits`, applied through the existing edit applier, with a move that steps over a folded range as
one line. Passenger's `TextEditing` plans the same commands as pure functions of a snapshot and a selection,
with a folded-range list for the move; the logic transfers, and its multi-caret selection type does not.
Additive.

Done when each command has a planner, and tests cover a selection across lines, the first and last line, and a
fold.

### CORE-35 - Read `.editorconfig` for a file
**P4 · feature · trigger-gated**

A host has no way to learn a file's indentation, line ending, charset and final-newline settings from
`.editorconfig`, so `IndentationDetector` and the line-terminator detection guess from the text. A reader
walks up from the file to `root = true`, matches the section globs, honors `unset`, and returns the four
settings. Passenger's `EditorConfig` does this, and its glob translation is the part worth porting with its
notice. The home is `CodeKit.Text`, or `Toolkit.TextFiles` when a host without an editor asks. Trigger: a host
that asks.

Done when a test reads the four settings for files under nested `.editorconfig` files with globs and `unset`.

## Nickelony.CodeKit.Documents, Nickelony.CodeKit.Documents.Views and Nickelony.Toolkit.QuickPick.Files

### WS-2 - Windows/macOS alias canonicalization
**P3 · feature**

8.3 short names and NFC/NFD spellings still produce a second tracked document for one file, because the identity is the
normalized spelling of the path, which `LocalPath` documents as keeping its casing and as not Unicode-normalized. An optional
alias normalization profile would ride a future path-policy seam, off by default.

### WS-4 - Async local file-system I/O
**P3 · perf · watch**

`LocalDocumentFileSystem` uses synchronous `System.IO` probes (`File.Exists`, `Directory.Exists`,
`File.Move`) inside task-returning members; on slow network shares this can block pool threads. Revisit when a
host targets remote shares. `File.Move` has no async counterpart, so the pass moves the blocking calls off the
caller's thread inside the same members, and the seam keeps its signatures and results. The remarks of
`MoveDirectoryAsync` and `DeleteDirectoryAsync` say that the returned task may complete synchronously, so the pass is
a plain change of those members with no option.

### WS-11 - Store-level document defaults
**P3 · feature**

An options value carrying the default open options and new-file format would spare editor hosts from threading encoding and line terminator policy
through every call; per-call values remain overrides.

### WS-17 - `IDocumentFileSystem.CreateDirectoryAsync` seam
**P3 · feature · trigger-gated**

The commit path requires the destination directory to exist (host responsibility, documented). A
create-directory member would let a headless non-local file system provision roots through the seam; add when
the first such consumer appears. The member takes a default implementation on `IDocumentFileSystem`, or goes
on a sibling interface a file system opts into, so an existing implementer compiles unchanged.

### WS-23 - View-issue reason vocabulary
**P3 · decision**

A `DocumentViewSynchronizationIssue` carries the failure a view reported, but a view blocked purely
by state (pending edits or a conflict) reports no failure, so a host cannot distinguish the two blocking
reasons without probing the view itself. A reason vocabulary would touch every reporting site, and the host
owns the views. It would be a new init-only property of the issue beside `Failure`, which keeps its meaning.

### WS-24 - Per-view dispatch affinity
**P3 · feature**

The coordinator takes one `IUiDispatcher`, so a multi-window host whose views live on several UI threads must run one
coordinator per store and thread (the constructor remarks document that the dispatcher hosts every thread-affinity
decision and that one coordinator coordinates one store). An additive overload that asks a dispatcher per view can be
considered if such a host adopts the package.

### WS-26 - Remaining peer-copy allocations
**P4 · perf · trigger-gated**

`ViewTracker.GetPeers` still copies for each phase of a delete (blocking check, guard capture, sweep, report) and once
per document of a directory delete and a directory rename. Capture once per operation if a hot host profile shows it.

### WS-29 - Async-capable view contract
**P3 · feature**

Add a `Task`-returning member set, or an `IDocumentViewAsync` sibling interface, so a host whose editor applies snapshots
asynchronously need not block inside a dispatched action. Additive.

### WS-30 - Cheaper file stamps
**P3 · perf**

An mtime+size fast path for `FileStamp` would skip the SHA-256 hash while the last-write time and the length are
unchanged. It is an opt-in `LocalDocumentFileSystem` option and never the default, because `FileStamp` is a public
record struct whose remarks promise that a rewrite that keeps the previous last-write time still differs through
`ContentHash`, and a default fast path would break that promise. A hash-free mode with documented weaker conflict
detection would also spare hosts a decorator, but it needs an answer for `ReplacementStateUnknown` classification
when the content hash is absent.

A save-as shows the cost: it captures the source and, for a second path, the destination before it reports content
that the target encoding cannot hold, because the documented failure order puts a stale source and an existing
destination first. Encoding the content ahead of the captures saves no hash and spends an encode in the cases the
captures reject, so only cheaper captures shorten that path.

### WS-49 - Commit the unattached documents an apply changed
**P3 · feature**

An edit that `WorkspaceEditApplier` applies to a document no view shows leaves the change in the store and nowhere a user
sees it, so every host saves those documents itself, as the sample's `SampleDocuments.ApplyEditAsync` does. Add an
init-only option of `WorkspaceEditApplierOptions`, off by default, that commits each unattached document the apply changed,
and an init-only property of `WorkspaceEditApplyResult`, which gains no positional parameter, that lists the documents it
committed, apart from the ones it changed. A committed document
is clean, so the host releases it through `IDocumentViewCoordinator.ReleaseAsync`, which takes the identity in the
snapshot that the list carries.

Done when the option commits only the unattached documents the apply changed, the result names them, a failed commit is
reported without undoing the other replacements, and each case has a test.

### WS-50 - Find in files
**P3 · feature**

A Find in Files panel needs a workspace search. The query is a literal or a regular expression with case and
whole-word options and include and exclude globs, and it reads the unsaved text of open documents in place of the
disk. Results stream per file with the line, the character and a preview, under a bound on the files and the matches
and with cancellation. A replace applies through the view coordinator as one change per file (reviewable through
AGENT-2 when that exists). Agents bring their own search, so this serves the user's panel.

Done when a test searches a folder with an unsaved open document, an excluded folder and a binary file, streams the
results, cancels a long search, and replaces across two files, and a live drive of both sample heads searches the
sample folder.

### WS-51 - Honor `.gitignore` in the quick-open file list
**P3 · feature**

The file list leaves out the folders and files that `ExcludeGlobs` names and the reparse points, and nothing else, so a folder that a repository ignores, such as
`node_modules`, lists unless the host repeats its `.gitignore` as globs. Read the `.gitignore` files of the roots, the nested ones included,
with their negation and directory-only patterns, behind an option that is off by default, and apply them in the walk and in the watcher
reports. Additive.

Done when a test with a root `.gitignore`, a nested one, a negation and a directory-only pattern keeps the ignored files out of the list
after the walk and after a watcher report, and the option off lists them.

### WS-52 - A host-supplied editor history for the recently opened files
**P3 · feature**

The `recently opened` group of the files mode holds the files the user accepted in the mode and the open documents. The quick open of VS Code
also lists the files the user opened another way. Add a hook to the options that returns the paths the host opened recently, from the
oldest to the newest, and merge them into the group in the order of use. Additive.

Done when a test with a hook that returns two paths lists them in the group after the accepted files in the order of use, drops a deleted
one, and lists nothing extra when the hook is `null`.

### WS-53 - A logger for the file watcher of the quick-open file list
**P3 · diagnosability**

The tracker creates its `FileWatcher` without a logger, so an overflow, a dropped event or a restart of a watcher leaves only the fault that
reaches `reportFault`. Take an `ILoggerFactory` as an init-only property of `FileQuickPickOptions`, hand it to each watcher, and
keep `reportFault` for the failures the provider contains itself.

Done when a test with a recording logger sees the watcher start and the failure of a watcher that cannot start, and a provider without a
logger behaves as before.

### WS-54 - The quick-open file list over `IDocumentFileSystem`
**P3 · feature**

The file list reads the local disk through `FileWalker` (a `FileSystemEnumerable` walk), `Directory.Exists`, `File.GetAttributes` in `FileListTracker` and a `FileWatcher`, while the document store reads through
`IDocumentFileSystem`. A host with a virtual or remote file system lists nothing. `IDocumentFileSystem` has no enumeration or watch
member and a host implements it, and `Nickelony.Toolkit.QuickPick.Files` may not reference `Nickelony.CodeKit.Documents`.

So define
enumeration and watching as interfaces in a package both can take, such as a `Toolkit` leaf, which a host's `IDocumentFileSystem`
implementation also implements. Let the provider take one through an init-only property of `FileQuickPickOptions`, use it for the
enumeration, the existence checks and the watcher, and keep the local disk as the default.

The file list shares no directory walk and no watcher supervisor with `Nickelony.Toolkit.FileWatching`,
because the snapshot tracker there fingerprints content while the file list needs names only. GLOB-1 is the
seam that can be shared.

Done when a test lists, follows and opens files of an in-memory `IDocumentFileSystem`, and the default behavior is unchanged.

### WS-56 - An editor-backed document view in each binding
**P3 · feature**

Every host writes the same `TextEditor`-backed subclass of `DocumentTextViewBase`: `IsReadOnly`, `Text`,
`ReplaceContent`, and `TextChanged` forwarded to `HandleTextChanged`, as the samples' `EditorDocumentView` does. Ship
it once per binding, which needs a binding package that references `Documents.Views`; the tier rules of the architecture
guide decide whether that is an optional adapter package or a folder of the binding.

Done when both bindings ship the view under the tier rules, the samples use it, and the shared editor test tree pins a
typed edit, a replacement and the read-only state.

### WS-60 - Run the file-link tests of the document store and the atomic writer
**P3 · test**

`LocalDocumentFileSystemTests.Links.cs` writes through and moves a file symlink, and those tests skip where the process
may not create a link, so no run has executed them. The `linux` job runs the Documents suite, and a Linux runner may
create links, so its first run is the first that can pass or fail them. These tests have the same gap:

- `AtomicFileWriterTests` covers the write-through of a link, a relative link, a dangling link and a link loop.
- `FileStampReaderTests` covers the stamp of a link.
- `SymbolicLinkResolverTests` covers the resolution of a link, a chain, a relative link, a dangling link and a loop.
- `WorkspaceStateStoreFileTests` and `WorkspaceStateStoreRecoveryTests` cover the refusal of a linked state folder,
  state file and recovery file.

No local Windows run has been able to create a link; the hosted Windows runner may, because it runs as an
administrator.

Done when a run that may create links passes those tests.

### WS-65 - Measure the pending-edits check that runs on each keystroke
**P4 · perf · measurement-gated**

`DocumentTextViewBase.HasPendingEdits` reads the whole text of the editor and compares it with the synchronized text, and
the typing path asks it for each change. Measure the cost on a large document, and keep a dirty flag, or compare the
lengths first, if it shows.

Done when a measurement on a large document decides whether the check needs a dirty flag.

### WS-66 - A helper that connects a file-change batch to the reload coordinator
**P3 · feature**

The reload coordinator of `Nickelony.CodeKit.Documents` takes paths and no batch, so every host that watches files writes
the same loop from a `FileChangeBatch` to the coordinator, as `docs/FileWatchingGuide.md` shows. Add an optional helper in
a package that references both, and decide which, that takes the batch and the coordinator and reloads each changed path.
Additive: the coordinator keeps its members.

Done when a test drives a batch through the helper into a coordinator over an in-memory file system, and the sample uses it
in place of its own loop.

### WS-67 - Walk the cloud placeholders of a synced folder
**P3 · platform**

`FileSnapshotWalker`, its `TryCreateEntry`, the `FileWalker` of the quick-open list and the way
`FileListTracker` applies a watcher report skip every reparse point, and on Windows the placeholder files of
OneDrive and similar providers carry one, so a project in a synced folder can be missing from the file list
and from the recovery snapshot while the watcher reports its events. Measure on a machine with OneDrive which
files carry the attribute. Then skip only folders that are reparse points, which is what protects against
loops and an escape from the root, and include files that are reparse points, as an opt-in option of the
walkers so today's default holds. Change the walkers, `TryCreateEntry`, the list tracker,
`docs/FileWatchingGuide.md`, `docs/QuickPickGuide.md` and the remarks of `FileSnapshotWalker` and `FileWalker`
that state the exclusion together.

Done when a placeholder file of a synced folder appears in the file list and in the recovery snapshot under
the option, and a run without it is unchanged, covered by tests on Windows.

## Nickelony.CodeKit editor bindings (Wpf and Avalonia)

### EDITOR-1 - Code-action document text copy
**P2 · perf · measurement-gated**

`CodeActionSelection` carries a document snapshot, so a settled request whose builder reads no text copies
nothing. A builder that builds a `CodeActionRequest` reads the text with `GetText`, which copies the whole
document once per settled request because `CodeActionRequest.DocumentText` is a string. A one-off measurement
on a real `TextDocument`, not reproducible in the repository, puts the copy at ~2x the UTF-16 size (24.4 MB
and 7.0 ms over 100,000 lines).

The copy is negligible below ~1 MB. `CodeActionRequest` keeps `string DocumentText`; a
snapshot member is a new init-only property beside it, added once a measurement on a large document shows the
copy matters or a host reports large-file typing latency.

Done when a measurement decides the snapshot member, and a builder that sets it copies no document text,
covered by a test.

### EDITOR-5 - Language/tokenization context for auto-closing
**P4 · feature · trigger-gated**

The resolver's unmatched-closer scan and the auto-close-before gates read raw text, so language-specific exclusions (strings, comments) and
the language-configuration `notIn`/`onEnterRules` concepts are missing. Add a host-supplied context predicate together with the first host
that needs scope-aware auto-closing.

### EDITOR-7 - `UnsavedChangesTracker` document-sized diff reads
**P4 · perf · watch**

The line view updates incrementally, but each finished document update still runs `LineDiffer` over the whole line list once
(~2.8 ms average for 20k-line random-edit probes, and about 150 ms for a 4,000-line batch of indentation edits). Re-open if
large-document typing shows marker latency; a dirty-region diff is the eventual shape.

### EDITOR-9 - Comment feature set
**P3 · feature · trigger-gated**

Block-comment toggling (including the line-comment fallback), VS Code's minimum-column comment alignment with the all-blank force-add case,
and comment continuation on Enter are absent. They belong to the `Editor` planner plus a sibling service; add with the first host that needs
them.

### EDITOR-10 - Enter-action indentation model
**P3 · feature · trigger-gated**

`IIndentationPolicy` returns only a replacement indentation string, so outdent/indent-outdent/append-text
enter rules are not representable. Add a richer on-enter result when a language profile needs on-enter actions
beyond indentation, as a new interface member with a default implementation over the indentation string, or on
a sibling interface a policy opts into, so the existing member and its implementers stay unchanged.

### EDITOR-12 - Auto-closing strategy shape
**P3 · feature**

A per-kind `autoSurround` strategy would align the `Editor` auto-closing options with VS Code. It lands as a new
init-only option on `AutoClosingOptions` whose default keeps today's wrapping through
`AutoClosingPair.WrapSelection`, and the overtype default stays as it is. It waits for a host that needs
VS Code parity.

Done when the surround option selects per pair kind whether typing an opening token wraps a selection, and its
default keeps today's behavior, covered by a test.

### EDITOR-13 - Asynchronous bookmark persistence
**P4 · feature**

`IBookmarkStore` is synchronous-only, so sidecar I/O runs on the calling thread. Add `Task`-based members only
with a host that saves off the UI thread, with default implementations over the synchronous members or on a
sibling interface a store opts into, so an existing store compiles unchanged.

### EDITOR-16 - Indexed tracked-closing-text lookup
**P4 · perf · watch**

`AutoClosingInsertionTracker` (used by `AutoClosingService`) records one anchor per inserted closing
text. A probe tests the newest entry first, and otherwise retires every entry whose text is gone from its
anchor and scans the rest newest-first. Revisit with an offset index or aged pruning only if a document with
tens of thousands of tracked pairs ever shows keystroke latency.

### EDITOR-19 - Semantic tokens that carry their version through edits
**P2 · feature · pre-1.0**

`SemanticTokensSource` (Provider) drops a response when the document changed while its request ran, so while a
person types against a slow server no new colors land until the typing pauses, and the colorizer keeps
shifting the previous set by its anchors. `SemanticTokensColorizer` also clips multi-line tokens to their
start line, needs `Rebuild()` after a theme change, and redraws the whole text view for every set.

Put the document version a set was computed for on `ISemanticTokensSource` and
`SemanticTokensUpdatedEventArgs`, so the source stores a late set instead of dropping it and the colorizer
maps it through the edits made since. A span that an edit crosses is dropped, a span grows only when the typed
text is word characters, and past a bounded number of edits the colorizer waits for a fresh set. Redraw only
the range whose colors changed, and resolve styles at paint time behind an opt-in option so a theme switch
needs no `Rebuild()`. Passenger (`Zaneris/passenger`, MIT) does the mapping in `CarriedSpans`, and a layer
beside it finds the range whose colors changed; `CarriedSpans` is about 100 lines of range arithmetic, and a
port keeps its license notice. The version goes on the contract before 1.0, because after publication it can
only arrive as a sibling interface.

Done when a set that arrives after further typing paints at the right offsets, a span that an edit crosses is
dropped, a theme switch needs no `Rebuild()`, and a set that changes one line redraws only that line, covered
by binding tests in both engines.

### EDITOR-147 - Keep the TextMate colors of an edited line until the new pass lands
**P2 · feature · pre-1.0**

`TextMateColorizer` paints a line that the model marks invalid in the base style, and
`TextMateDocumentLineList` invalidates every line of a changed region, so the line being typed can paint
uncolored until the background tokenizer catches up. Keep the last tokens of each line, map them through the
edit, and paint those for an invalid line until the pass lands; the paint thread still never drives
TextMateSharp's tokenizer, which is not thread-safe. Passenger's `TextMateHighlighter` keeps the previous
colors the same way over its own engine, so only the idea transfers. Confirm the uncolored paint in the sample
first, and close the entry if it never shows.

Done when a binding test types into a colored line and reads the previous colors on it before the background
pass ends, in both engines.

### EDITOR-129 - A completion scope tracker from a comment syntax
**P3 · feature**

`CompletionControllerHooks.ScopeAt` answers the `CompletionScopes` at the caret, and every host with typing triggers
writes the same tracker for it: the sample's `CodeScopeTracker` keeps the open comment or string at each line start in a
`DocumentLineStateCache` and asks `CommentOperations.GetCodeEnd` about the line before the caret. Ship that tracker in the
binding, built from a `CommentSyntax` over a `TextDocument`, so a host passes its `ScopeAt` as the hook.

Done when both bindings ship the tracker, the sample uses it in place of its own, and a test pins a comment, a string and
a block comment that opened on an earlier line.

### EDITOR-131 - A column-preserving caret mapping for indentation conversion
**P4 · feature**

`ConvertIndentationToSpaces` and `ConvertIndentationToTabs` leave the caret and the selection to the engine's anchors, so a caret
inside a replaced indentation lands behind the new indentation instead of on the same visual column. The extensions document that
mapping, so it stays the default: add an overload that takes the caret mapping as an option, and let the column mapping place a position
inside the indentation by its column, clamped to the new width, with a rule for a position inside a tab.

Done when a caret in the indentation of a converted line keeps its visual column through the new overload, the existing calls map as
before, and a test in both bindings covers each.

### EDITOR-132 - A chosen line terminator for a text without one
**P4 · feature**

The AvalonEdit and AvaloniaEdit engines insert the terminator of the caret's line for Enter and for a pasted line break, or
`Environment.NewLine` when the document has no line terminator at all, so `ConvertLineTerminators` cannot steer the first new line
of an empty or one-line text. A host that records another style for such a text, for example LF on Windows, sees the engine insert
the platform's terminator, and the view then publishes the style of the text.

Add a binding call that makes the editor use a given
style for the line breaks it inserts into a text with no terminator, by replacing the inserted terminator inside the undo step of
the Enter or the paste, and state how long it lasts with the editor.

Done when Enter and a paste in an empty document insert the chosen terminator in both bindings as one undo step, covered by a test
in the shared editor test tree.

### EDITOR-133 - An overview ruler beside the vertical scrollbar
**P3 · feature**

A host sees diagnostics, unsaved changes, bookmarks and search hits only for the lines on screen. Add an overview ruler that
draws a mark for each marked line over the height of the whole document and a band for the viewport, and scrolls the editor on
a click or a drag to an exact offset, as `ScrollOffsetRestorer` does.

The ruler reads its marks from `ILineStatusSource`, so the change and
bookmark trackers feed it unchanged, and diagnostics and find results each need an adapter onto that contract. The line to
pixel mapping comes from the engine's `TextView` (the visual top of a document line over the document height), so folding and
word wrap need no rule of their own.

Keep the mapping and the mark merge engine-free in a shared body, with a thin drawing half
per binding, as the line-status margins are built. Neither engine has a right-hand margin collection, so the item decides
between a control the host places beside the editor and a template that puts it next to the scrollbar, and states the choice.

Done when both bindings ship the ruler with a mark color per source, the samples show it, and a test in the shared editor
test tree pins the line to pixel mapping with a folded region and the scroll a click produces.

### EDITOR-134 - A code minimap on the overview ruler
**P4 · feature**

VS Code's minimap draws the document in miniature so a reader can spot its shape and jump to a region. Add it as an option of
the overview ruler of EDITOR-133: an engine-free model turns each line into colored runs, and each binding paints them into
a cached `WriteableBitmap` and repaints only the lines an edit or a retokenization touches.

The TextMate colorizer colors only
the visible lines, so the colors come from the tokens of the session's internal TextMate model for every line, and a document
without a grammar paints its text in one color. State the cost bound on the option: the paint is incremental, and a document
past a stated line count paints uncolored blocks.

Done when both bindings paint the minimap with TextMate colors, an edit repaints only the lines it touched, and a test pins
the run model and the incremental repaint.

### EDITOR-135 - A find controller and a find bar
**P3 · feature**

`Editor.FindReplace` matches a `SearchQuery` over a string, and everything above that is host code. The samples'
`SampleSearch` writes next and previous with wrap-around, the list of every match and replace-all by hand, and a host that
wants match highlights in the editor, an "n of m" counter or replace-current writes those too. Its replace-all goes
through `ReplaceContent`, which applies one edit per changed run of lines and not one per match.

- **Controller.** Add an engine-free find controller that holds the query, the scope (the document or the selection), the
  current match and the counter, and does next and previous with wrap, replace-current, and replace-all as one change of
  one edit per match (C15).
- **Pattern cache.** The controller reuses `RegexCache`, so typing does not recompile the pattern.
- **Bindings.** Each binding gets a renderer that highlights every match and marks the current one, and a skinnable find
  bar with one body under `shared/Editor/`.
- **Find bar.** The item decides between that bar and a skin of the engines' own `SearchPanel`, which ignores the
  query model and the theme, and states the choice.
- **Matching.** Find matches exactly, as a replace must change what was matched, so it takes no fuzzy matcher.

Done when both bindings ship the bar and the highlights, `SampleSearch` is wiring only, and tests pin the wrap, the
selection scope and a replace-all that keeps an anchor and undoes in one step.

### EDITOR-130 - A semantic-tokens controller factory
**P3 · feature**

`DiagnosticsControllerFactory` installs the renderer, subscribes to the source for one document and retires on a document
swap, while a host that colors semantic tokens wires `SemanticTokensColorizer`, the line transformer and
`SemanticTokensSourceExtensions.Subscribe` by hand, as the sample's `SampleSemanticTokens` does. Add a factory that creates
that wiring for one text area and one document id, under the one-controller-per-document rule of the language-features
guide.

Done when both bindings ship the factory, the sample uses it, and a test pins the subscription, the disposal and the
document swap.

### EDITOR-24 - In-place code-action menu refresh
**P3 · feature**

A newer publish closes an open menu (newest-evaluation-wins). Closing is the safe default and stays the
default. Re-opening the menu in place with refreshed items, preserving the anchor and the user's position, is
a UX refinement behind an opt-in option on `CodeActionMenuOptions`, to consider only if a host reports the
close as disruptive.

Done when the opt-in option refreshes an open menu in place, and a menu without it still closes on a newer
publish, covered by a test.

### EDITOR-26 - Replaceable code-action menu
**P3 · feature**

`CodeActionPresenter` opens its actions in a `ContextMenu`. A host with another popup surface can add the
presenter's `Margin`, set `OpensOnLeftClick` to `false` and never call `TryOpenMenu`. The margin then
reports no click, so the host hit-tests the margin to learn which line was pressed and draws its own popup from
`Actions` (the editor language-features guide documents `Actions`). When a second consumer needs a different
popup, add a menu interface that the presenter takes through a new option, with today's `ContextMenu` as the
default, and a new margin event that reports the pressed indicator line.

### EDITOR-28 - Wide rendered content is clipped
**P3 · design**

The viewer disables horizontal scrolling by design (the plain-text fallback relies on it to honor the theme
width), so a table wider than the theme limit - or an unbreakable run WPF cannot wrap - is clipped with no way
to scroll to it. Evaluate a strategy (table column caps, cell-level wrapping, or a horizontal scrollbar)
before hosts render arbitrary wide content.

Each changes what a host sees, so the choice is an enum-typed init-only
member of `MarkdownRenderOptions` whose default keeps today's clipping. Its remarks say that the enum can grow, so a
later strategy is a new member and not a second option.

### EDITOR-29 - Optional document cache
**P4 · perf · measurement-gated**

Every entry point re-parses and re-builds the document. Hosts that re-render identical content could benefit from a small bounded cache
keyed by content identity plus theme and options identity. Measure first.

### EDITOR-33 - Keyboard access for embedded code blocks
**P4 · feature**

Embedded blocks are never focusable, so keyboard copy is unavailable; the host presents its own editor through `CreateCodeBlockEditor`. Add
an opt-in only with a concrete host requirement.

### EDITOR-34 - Highlighting-name scan
**P4 · perf · measurement-gated**

`FindDefinitionByName` linear-scans the registered definitions for definitions AvalonEdit's case-sensitive name lookup misses. Negligible
per code block; add a cache only if a host renders many unresolved-language blocks and measures the cost.

### EDITOR-39 - Code-block pre-measure cost
**P4 · perf · trigger-gated**

`MarkdownCodeBlockFactory.CreateCodeBlockElement` lays out the editor's text view at creation to pin the
clamped height, and a single extremely long wrapped line is fully formatted by that measure. Measure lazily,
keeping the clamped height a host sees, if a host feeds pathological single-line code; a cap on the measured
height changes that height, so it would be an opt-in option whose default keeps today's measure.

### EDITOR-44 - Snapshot through a document snapshot plus line ranges
**P3 · perf · trigger-gated**

The line list keeps a full copy of every line text so the tokenizer thread never reads the UI-thread document; the established
AvaloniaEdit.TextMate integration stores per-line ranges and reads text through `TextDocument.CreateSnapshot()`, avoiding the extra full
copy at the cost of per-read allocations. Worth revisiting only if a host reports snapshot memory pressure on very large documents.

### EDITOR-47 - Viewport-priority tokenization
**P3 · perf · trigger-gated**

Coloring follows the model's background pass in document order, so a region scrolled into view can stay base-styled until the pass reaches
it. Prioritizing the viewport needs a scheduler change in TextMateSharp (`ForceTokenization` must not race the tokenizer thread); revisit if
a host reports visible latency on large freshly opened documents.

### EDITOR-49 - Paint-path closure allocations
**P3 · perf · measurement-gated**

`TextMateColorizer.ColorizeLine` allocates one `Action<VisualLineElement>` closure per token per
repaint (`ChangeLinePart(..., element => ApplyStyle(element, style))`). AvalonEdit's own transformers use the
same pattern, so replace it with a reusable applier per resolved style only if profiling shows paint cost on
pathological lines.

### EDITOR-55 - TextMate selector operators
**P4 · feature · trigger-gated**

Support the remaining selector operators (exclusion, wildcard, priority, grouping) when a real `.tmTheme`
needs them. A selector that uses one is reported and dropped today, so matching it changes how an existing
theme styles text; the support is an opt-in option of the resolver, taken through a new
`TextMateScopeResolver` constructor overload, and the existing constructor keeps dropping such selectors.

### EDITOR-56 - `ITextMateStyleResolver` seam
**P4 · feature · trigger-gated**

Add the seam when computed-style overlays or a second resolver implementation appears.

### EDITOR-57 - `IHighlightingDefinitionResolver` seam
**P3 · feature · trigger-gated**

Add the TextMate highlighting-registry seam when two isolated editor configurations need different registries in one process.

### EDITOR-58 - Configurable Markdown link affordances
**P3 · feature**

`MarkdownRenderOptions` should expose the underline, cursor, and focusability of a rendered link (only its
color is themable today), defaulting to today's values. `MarkdownFlowDocumentEmitter` hardcodes
`TextDecorations.Underline` and `Cursors.Hand`/`Cursors.Arrow`, and `MarkdownRenderPlanner` sets the link's `IsFocusable`
from `AllowContentInteraction` and the openable target only.

Done when the link underline, cursor and focusability are `MarkdownRenderOptions` members, with today's values
as the defaults.

### EDITOR-60 - Lighter Markdown code-block presenter
**P4 · perf · watch**

`MarkdownCodeBlockFactory` instantiates a full editor control (an AvalonEdit or AvaloniaEdit `TextEditor`) per code block,
inside a non-virtualized `BlockUIContainer` on WPF and as a child of the panel on Avalonia.
Consider lazy materialization, which keeps the editor a host receives, or a lighter
presenter, which changes it and is therefore an opt-in option whose default keeps the editor.

### EDITOR-62 - Diagnostics underline geometry options
**P3 · feature**

`DiagnosticsRenderer` fixes the squiggle shape and the severity-to-shape mapping; expose geometry/amplitude
(or a per-severity shape delegate) as new options whose defaults draw today's shapes, while keeping the pens
themable.

### EDITOR-67 - Expose Markdown block-layout geometry as theme members
**P3 · feature**

`MarkdownLayout` (the block measurements the planner hands to both emitters) hard-codes the
corner radius, border, quote-bar thickness, list indent, and table/inline-code padding. Surface the most
opinionated ones as init-only members of `MarkdownRenderTheme`, which both bindings share and whose defaults equal
today's constants, so a host can restyle the content without forking the emitter.

### EDITOR-79 - `DocumentLineStateCache` incremental line map
**P3 · perf · watch**

Avoid re-splitting snapshot text by maintaining an incremental line map (as `UnsavedChangesTracker` does). The materialization cost (a
snapshot line read forces a full text copy once per recomputing burst) is documented on the type and pinned with a deletion-burst test, but
the incremental line map stays open here.

### EDITOR-97 - Code-block editors in the tab order
**P4 · feature**

The AvaloniaEdit viewer sets `IsTabStop` from `AllowContentInteraction`
(`src/CodeKit/Avalonia/Nickelony.CodeKit.Markdown.Avalonia/MarkdownRenderer.cs`), but the code-block editors
never take a tab stop. `MarkdownCodeBlockFactory` (`shared/Editor.Markdown/MarkdownCodeBlockFactory.Common.cs`) sets
`IsTabStop = false` on the editor and its text area. Decide whether a host needs code-block editors in the tab
order; if it does, add an option on `MarkdownRenderOptions`.

### EDITOR-110 - Re-enable the completion tooltip when AvaloniaEdit exposes it
**P3 · feature · trigger-gated**

The Avalonia binding builds no tooltip pipeline, because AvaloniaEdit's completion window publishes no tooltip member; the window shows an item's
`Description` in its own tooltip, so an Avalonia host sees a Markdown documentation as raw text.

When the engine
exposes one, add to the Avalonia binding what the WPF binding declares for it, so that the Markdown renders there too: `CompletionTooltipPresenter`, `CompletionTooltipTheme`,
the `TooltipTheme` and `TooltipResolveDelay` options, the `ConfigureTooltip`, `ResolveDescriptionAsync` and
`BuildMarkdownContent` hooks, and `CompletionPresenter.CancelTooltipUpdate()` and `TooltipTheme`.
Drop their rows from the parity allow-list.

The presenter shows a Markdown documentation of the
default adapter as the element that `BuildMarkdownContent` builds, as the WPF presenter does, and it does so in the selection change that
follows the engine's own handler, so the raw Markdown is never drawn. Without a `ResolveDescriptionAsync` hook it also resolves the selected
item of the default adapter through the item's own resolve callback, and it builds the element once per documentation. The `CompletionPresenter` engine halves already
route every tooltip call through partial methods that the Avalonia half leaves empty.

The engine's own tooltip competes with the content of the presenter, so the presenter owns the content as an
opt-in option: `Description` keeps its value unless a host opts in, and only then is it `null` while a resolver
is configured.

Done when the Avalonia binding shows a completion tooltip through the members above, a Markdown documentation
renders as the built element in it, and the opt-in single-owner mode leaves `Description` unchanged for a
host that does not select it.

### EDITOR-139 - A hover popup the pointer can enter, and a pointer anchor
**P3 · feature**

The hover popup closes when the pointer leaves the text area and does not track the pointer over itself, and
`HoverPresenter` anchors it below the line of the hover range, not at the pointer. A host whose hovers hold links or
text to select must replace the presenter. Add init-only members to `HoverPresentationOptions`, one that keeps the popup
open while the pointer is over it and one that anchors it at the pointer, both defaulting to today's behavior. A drive of
both sample heads decides first whether moving the pointer onto the popup counts as leaving the text area.

Done when a drive of both sample heads moves the pointer from a hover target onto the popup and reads it, the popup
closes once the pointer leaves both, and a test pins each default.

### EDITOR-143 - The unsaved-changes tracker follows the saved text of a document snapshot
**P4 · feature**

`SampleDocumentPersister` sets the baseline of the change markers by hand: it calls `SampleLineStatus.MarkSaved`, which calls
`UnsavedChangesTracker.SetBaseline`, after each save and each reopen, and from the `DiskTextApplied` and `EditorTextWritten`
events of `SampleDocuments`, which tell the editors when disk text replaced theirs. Every host that shows change markers
writes the same wiring. Add a way for the tracker to follow the saved text of a document snapshot, and use it in the sample.
It adds a public member of the editor bindings, so it waits for a change of the public surface. Additive.

Done when a test pins the tracker following the saved text of a document snapshot, and the sample sets no baseline by hand.

### EDITOR-144 - The placeholder text of a Markdown image is an option
**P4 · feature**

`MarkdownDocumentModelBuilder` uses the literal `image` as the text of an image that has no URL, so a host cannot localize
or restyle it. Add an init-only member of the render options that holds the text and defaults to `image`, and an overload
of the public `MarkdownDocumentModelBuilder.Build` that takes it. Additive.

Done when a test renders an image with no URL under the default and under the option.

### EDITOR-145 - Show what the libraries log in the sample
**P3 · feature**

`SampleWorkbench.CreateAsync` takes an `ILogger` that neither sample head passes, so the warning that the provider logs when
a language server rejects a request, such as `textDocument/signatureHelp` answered with JSON-RPC error -32603 and the
server's traceback, reaches nobody. A user who sees no signature popup cannot tell a server fault from a slow server. Pass
the workbench a logger that writes the warnings and errors of the libraries to the **Output** tab.

Done when a sample window test finds the warning of a rejected server request in the **Output** tab.

## Nickelony.CodeKit.LanguageFeatures and Nickelony.CodeKit.LanguageFeatures.Controllers

### INTEL-3 - Snippet-expander pluggability
**P3 · feature**

`SnippetExpander` implements the VS Code/LSP snippet dialect as a static, opt-in helper; a host with
another placeholder syntax does not call it. Add an `ISnippetExpander` seam, or a delegate, when a second
dialect or an adopter asks for one. The change is additive, and the built-in expander stays the default.

### INTEL-4 - `DocumentSymbolOutlineBuilder` factory simplification
**P3 · feature**

The bundle offers optional `RangeSelector`/`SelectionRangeSelector`/`DetailSelector`, and `Build` has a flat and a
grouped overload; the remaining gap is a `Func<TItem, DocumentSymbol>` factory overload for deeper shaping (nesting
beyond the one grouping level) and the delegate-reference equality of the bundle. Introduce it when a host needs that
shaping.

### INTEL-5 - Unset-state API for `InsertText`/`FilterText`
**P3 · feature**

The getters keep the label fallback and the merge tracks "never set" internally. Add `HasInsertText`/`HasFilterText` when a consumer needs
to distinguish unset from a label fallback.

Done when `HasInsertText` and `HasFilterText` exist and a test covers an unset value.

### INTEL-7 - Collection snapshot allocation policy
**P3 · perf · measurement-gated**

`CollectionSnapshots.Capture` keeps the defensive `Array.AsReadOnly([..])` wrapper (two allocations per
populated collection) while helpers return caller-owned lists. Revisit with a measurement on the
semantic-token hot path.

### INTEL-9 - `SemanticToken` modifier allocation
**P3 · perf · measurement-gated**

`CaptureModifiers` builds a `List<string>`, dedups it with `List.Contains`, and wraps it in a
`ReadOnlyCollection<string>` per modifiered token. Revisit with a semantic-token hot-path measurement; the
read-only contract must stay intact.

### INTEL-10 - Outline builder child snapshot ownership
**P3 · perf**

Grouped outlines materialize group children twice (the builder fills a `List` and `DocumentSymbol` copies it
into a read-only snapshot). An ownership-taking overload or constructor would remove one array copy per group. It has to be
public, because the builder is in `LanguageFeatures.Controllers`, `DocumentSymbol` is in `LanguageFeatures`, and
`InternalsVisibleTo` names test assemblies only.

### INTEL-12 - `CompletionItemKind.FromIdentifier` allocation
**P3 · perf · measurement-gated**

An unknown identifier allocates a fresh instance per call; the equality-based design makes this harmless, but a parse-heavy provider could
intern non-well-known results if profiling justifies it.

### INTEL-13 - Snippet variables and transforms
**P3 · feature · trigger-gated**

The expander is a deliberately bounded, tolerant subset, pinned by corpus tests: a variable (`$TM_FILENAME`), a named
placeholder and a transform (`${1/regex/format/}`) keep their literal text. Reusing an established parser, or extending
the subset to variables and transforms, waits for a host that needs more than the documented grammar. A wider grammar is
an opt-in overload of `Expand` whose existing form keeps the documented subset, so the change adds public surface.

The new
parameter of the overload is required, because the evolution table of `docs/ArchitectureGuide.md` classes an optional
parameter on an existing method as breaking. `SnippetSyntaxProbe` is the one home of the grammar rules, which
`SnippetExpander` and `SnippetConstructScanner` both read, so a wider grammar extends that home.

Done when the overload expands a variable and a transform, `Expand(string)` is unchanged, and the corpus tests pass unchanged.

### INTEL-19 - Snapshot-typed completion request overload
**P3 · perf**

`CompletionSessionKernel.GetDirectiveAsync` already takes an `ITextSnapshot`, but it builds a
`CompletionRequest` whose `DocumentText` is a string, so every call runs `snapshot.GetText(0, TextLength)`. A
string-backed snapshot returns its own string, while an editor-backed snapshot such as `TextDocumentSnapshot`
copies the document once per keystroke. Add a `CompletionRequest` constructor overload that accepts an
`ITextSnapshot`, as EDITOR-1 does for code actions, so those hosts avoid the document-sized copy. The record
keeps `string DocumentText` and its string constructor, and the snapshot is a new init-only property beside
them.

Done when a snapshot-typed `CompletionRequest` overload exists and the string overload is unchanged.

### INTEL-20 - `CompletionContext.FromIdentifier`
**P3 · feature**

Add `CompletionContext.FromIdentifier`, the parse counterpart of `CompletionItemKind.FromIdentifier`, as a new
static member.

`ForCharacter` is the only way to make a trigger-character context, because the character is part of its equality, so
`FromIdentifier` refuses the reserved name `TriggerCharacter` as `CreateCustom` does.

Done when a test parses `Invoked` and a custom identifier through `FromIdentifier` and gets an equal context back, and the
reserved `TriggerCharacter` is refused.

### INTEL-21 - Optional fuzzy completion scoring
**P3 · feature**

`CompletionFilter.FilterByWord` keeps an item only when its `FilterText` contains the typed word as a
case-insensitive substring, so a server that ranks by fuzzy match, such as LuaLS, loses the items that hold the word
only as a subsequence. A host can pass its own `CompletionItemFilter` to the kernel, but the editor list may filter the
same items again against `ICompletionData.Text`, and no public option reaches that second filter.

Keep the substring
filter as the default, add `CompletionFilter.FilterByFuzzyWord` over `Nickelony.Toolkit.FuzzyMatching`, which the Controllers
package already references, and state the pairing in the language-features guide. Read the engines' list filter
first: if it drops the items the kernel kept, add an init-only window option that leaves the narrowing to the kernel.

Done when a test shows the fuzzy filter keeping a subsequence match that the default drops, a binding test shows the
window keeping that item, and the guide shows the pair.

### INTEL-23 - `CompletionItem` ordering helpers
**P3 · feature**

Add optional comparer helpers that derive ordering from `SortText`, so a host cannot let `Priority` drift from it. Additive.

Done when a comparer derives ordering from `SortText`, covered by a test.

### INTEL-29 - `TryRetarget` over an explicit word span
**P3 · feature**

`CompletionSessionKernel.TryRetarget` finds the word at the caret now with the kernel's configured `CompletionWordLocator`, so a host that
asks through `GetDirectiveForWordSpanAsync` with spans of its own cannot say where the word is now. Add an overload that takes the current
`CompletionWordSpan`, validated like the explicit span of `GetDirectiveForWordSpanAsync`: it lies within the snapshot and contains the
caret. Additive: the existing overload stays.

Done when a test retargets a decision with an explicit span in place of the locator, and a test shows that a span which misses the caret throws.

### INTEL-30 - Wait for the last run of `ProjectDiagnosticsSource`
**P3 · feature**

`ProjectDiagnosticsSource.Dispose` stops the pending and the running analysis at once, but it does not wait for the call of the host
hook that is running: the call ends when the hook returns. A host that releases what the hook reads (a compiler, a file handle) right
after `Dispose` cannot tell when the last call is over. Add `DisposeAsync` or a task that completes when the last call returned, on top of
the task the source already keeps for the run in flight. Additive: `Dispose` keeps its behavior.

Done when a test disposes a source whose hook ignores its token and holds, shows that the new member stays pending, and shows that it
completes once the hook returns.

### INTEL-31 - Inline completions
**P3 · feature**

A suggestion shown as faded text after the caret, accepted with Tab and dismissed with Esc, is the main AI editing
feature, and nothing renders one. The work has four parts:

- Add an engine-free `IInlineCompletionProvider` (a request with the document text, the caret and a trigger kind;
  items with an insert text and a range).
- Add the LSP `textDocument/inlineCompletion` request in the client and the provider.
- Add a controller that asks after a typing pause, cancels on the next keystroke and drops an answer for text that
  has moved on.
- Add a presenter per binding that draws the text without changing the document, accepts it in one undo step (Tab,
  or Ctrl+Right for one word), and steps between alternatives.

An open completion window takes Tab first. The additive form of the provider side is a sibling interface that
`LanguageServerFeatureProvider` also implements, read with a type test, and not a new base of
`ILanguageServerFeatureProvider`.

Done when the controller is tested without UI (debounce, supersession, a stale answer dropped), the presenter is
tested in both bindings (draw, accept, accept a word, dismiss, undo), a fake server answers
`textDocument/inlineCompletion`, and a live drive of both sample heads shows a suggestion from a scripted provider.

### INTEL-32 - Symbol modes: the symbol at the caret and streamed workspace results
**P3 · feature**

The `@` mode of VS Code starts with the symbol that contains the caret active, and `DocumentSymbolQuickPickProvider` starts with the first
symbol active. The server answers `workspace/symbol` in its response alone, because the request carries no partial-result token, so a large
workspace shows nothing until the list is complete.

Let a provider name the key of the item that starts active, through a default
interface member of `IQuickPickProvider` that names none, and let the controller honor it for the first answer of a session. Handle
`$/progress` of partial workspace symbols in the client, and let a provider report the symbols that arrived so far to the quick pick,
which lists them before the final answer, through a sibling interface of `IWorkspaceSymbolProvider` that a provider opts into.

Done when a test starts `@` on the symbol that contains the caret, a fake server streams partial results that list before the final answer,
and a live drive of both sample heads shows both.

### INTEL-33 - Tags and the deprecated flag of workspace symbols
**P3 · feature**

The client capability for `workspace/symbol` advertises no `tagSupport`, `WorkspaceSymbolPayload` parses `Tags` but nothing maps them and it
has no `deprecated` member, `WorkspaceSymbol` carries no tags, and the quick pick draws no deprecated symbol struck through, as VS Code
does. Advertise `tagSupport` with `SymbolTag.Deprecated`, add the `deprecated` flag of `SymbolInformation` to the payload, read both into
an init-only `bool IsDeprecated` of `WorkspaceSymbol`, and strike the label through in both quick-pick windows through an init-only flag
of `QuickPickItem`. Additive.

Done when a test lists a deprecated symbol from a captured Roslyn answer for a method that carries `[Obsolete]`, the item carries the flag,
and the window of each binding draws the label struck through.

### INTEL-35 - Workspace symbols while a server loads its projects
**P3 · feature**

A workspace search starts a stopped server and waits for its initialization, but Roslyn answers `workspace/symbol`
with an empty list until it has loaded its projects, so the first search shows "No matching workspace symbols" for
several seconds and finds the symbol only after another keystroke. Show the quick pick's busy state while the server
reports work-done progress for its load, and ask again when that progress ends.

The provider side is a sibling interface of
`IWorkspaceSymbolProvider` that `LanguageServerFeatureProvider` also implements and the quick-pick provider reads with a type
test, so a provider without it keeps the single ask, and `GetWorkspaceSymbolsAsync` keeps the answer its remarks document.
Additive.

Done when a fake server that reports load progress and answers empty until it ends makes the `#` mode show busy, then
the symbols without another keystroke, and a drive against Roslyn shows the same.

### INTEL-39 - Replace or drop the additional edits of a completion item
**P3 · feature**

`CompletionItem.WithoutTextEdit()` clears `TextEdit` and keeps `AdditionalTextEdits`, and the class is sealed with
init-only members and an internal copy constructor, so no public member drops or replaces the additional edits. A host
that rebases an open item onto newer text therefore still commits additional edits whose ranges were computed for the
older text, atomically with the insertion. Add `CompletionItem.WithAdditionalTextEdits(IReadOnlyList<CompletionTextEdit>)`,
which returns a copy with the given edits, an empty list dropping them, and name it in the language-features guide.

Done when a test replaces and drops the edits of an item and keeps every other field, and the guide names the call.

### INTEL-40 - Choose which trigger characters of a provider open completion
**P3 · feature**

`CompletionTriggerResolver` treats every one-character entry of `ICompletionTriggerCharacters.TriggerCharacters` as a
trigger, and `LanguageServerFeatureProvider` answers the server's negotiated list unchanged. A server that announces a
space, a parenthesis or a quote, as LuaLS does, makes the default policy request completion after each of them, and the
only remedy is a wrapper provider that forwards every other member. Add an init-only
`CompletionTriggerPolicy.AcceptsTriggerCharacter`, a `Func<char, bool>` that accepts every character by default.

Done when a test with a predicate that rejects the space and the parenthesis requests for a dot only, and the default
requests for every announced character.

### INTEL-43 - Go to type definition, declaration and implementation
**P2 · feature**

The provider sends `textDocument/definition` only, so a host cannot jump to a symbol's type, its declaration or its
implementations. `textDocument/typeDefinition`, `textDocument/declaration` and `textDocument/implementation` take the
same parameters and return the same locations as a definition, so each reuses the definition payloads, the provider
mapping and the navigation UI of the bindings. Additive: a sibling interface of `IDefinitionProvider` or a kind
argument on a new member, an init-only capability flag as ABS-5 describes, and new commands.

Done when a host reaches each of them through the provider and the sample binds a command to each.

### INTEL-44 - Range and on-type formatting
**P2 · feature**

The provider formats whole documents only. `textDocument/rangeFormatting` formats a selection, and
`textDocument/onTypeFormatting` answers a trigger character the server names, such as `}` or a newline, with edits around
the caret. Both return text edits that the whole-document path already applies. On-type formatting runs on a keystroke,
so its edits must land as one undo step after the character and be dropped when the document moved on. Additive: new
members of the formatting contract or a sibling interface, and an init-only capability flag.

Done when a host formats a selection, and a test shows an on-type answer applied after its trigger and a stale one
dropped.

### INTEL-45 - Document highlights
**P2 · feature**

`textDocument/documentHighlight` returns the ranges of the symbol under the caret, each marked as a read or a write, and
editors show them as soon as the caret settles. It needs a contract in `Nickelony.CodeKit.LanguageFeatures`, a
controller that debounces the caret and drops a stale answer, and a renderer in each binding with skinnable read and
write brushes. Additive.

Done when the sample highlights the symbol under the caret in each binding, and a controller test pins the debounce and
the stale answer without an editor.

### INTEL-47 - Expand and shrink selection
**P3 · feature**

`textDocument/selectionRange` returns, for a position, the chain of enclosing syntax ranges, so an editor grows or
shrinks the selection one syntactic step at a time. It needs a contract, the stepping state in a controller, and a
command pair in each binding. Additive.

Done when the sample grows a selection through a chain of ranges and shrinks it back.

### INTEL-48 - Document links
**P3 · feature**

`textDocument/documentLink` returns the ranges of a document that link to a file or a URL, with `documentLink/resolve`
for a target fetched late. A binding underlines them and opens one through a host hook, because what opening means is
the host's. Additive.

Done when the sample opens a linked file from a Lua `require` that the server links.

### INTEL-49 - Inlay hints
**P3 · feature**

`textDocument/inlayHint` returns labels shown inline between characters, such as parameter names and inferred types,
with `inlayHint/resolve` for a tooltip or a command and `workspace/inlayHint/refresh` for a server that asks the
client to ask again. Each binding needs inline adornments that take horizontal space without changing the document
text, the caret and selection logic must step over them, and the requests run for the visible lines only. Additive.

Done when the sample shows a server's parameter hints in each binding, the caret steps over a hint, and a refresh request
re-queries the visible lines.

### INTEL-50 - Code lens
**P3 · feature**

`textDocument/codeLens` returns commands shown above lines, such as reference counts and run links, with
`codeLens/resolve` and `workspace/codeLens/refresh`. Each binding needs lines of adornment text between document lines
that do not shift line numbers, and a click runs the lens's command through the command pipeline. Additive.

Done when the sample shows a resolved lens above a line in each binding and a click runs its command.

### INTEL-51 - Call and type hierarchy
**P3 · feature**

`textDocument/prepareCallHierarchy` with `callHierarchy/incomingCalls` and `callHierarchy/outgoingCalls`, and
`textDocument/prepareTypeHierarchy` with `typeHierarchy/supertypes` and `typeHierarchy/subtypes`, answer a tree that
expands one level per request. The tree view is the host's, so the package offers the contracts and a lazily expanding
model a view binds to, and the sample shows a panel. Additive.

Done when the sample expands the incoming calls of a method through a server that offers them, one level per request.

### INTEL-52 - The remaining language features of LSP 3.17
**P4 · feature · trigger-gated**

`textDocument/documentColor` with `colorPresentation`, `textDocument/linkedEditingRange`, `textDocument/moniker`,
`textDocument/inlineValue` with its refresh, and the `notebookDocument/*` synchronization have no host that asks for
them. Each takes the additive form of the entries above. Add one when a host or an adopted server needs it.

## Nickelony.Toolkit.QuickPick and Nickelony.Toolkit.QuickPick.Files

### CORE-26 - An "open to the side" accept
**P3 · feature**

The quick open of VS Code opens a result beside the current editor with Ctrl+Enter. `QuickPickAcceptRequest` carries the item and the typed
text, and the controller and the presenter know one way to accept, so a host cannot tell the two apart. Add an accept flag that the presenter
sets from Ctrl+Enter and the request carries to the provider, and let the files provider pass it to the open callback. The flag is an
init-only property of `QuickPickAcceptRequest` and of `FileOpenRequest` and not a constructor parameter, and the controller gains an
`AcceptAsync` overload that takes it. Additive.

Done when a presenter test in each binding presses Ctrl+Enter and the provider sees the flag, the sample opens the file in its second group,
and a live drive of both sample heads does it.

### CORE-27 - Let a host supply the matcher of the quick pick
**P4 · feature**

`QuickPickRanker` creates a `FuzzyMatcher` for each query, and `FuzzyMatcher` is a sealed class, so the controller
offers a host no way to rank by another matcher. Add an optional init-only member of `QuickPickControllerOptions`
that supplies the matcher, and keep `FuzzyMatcher` as the default. The member needs a public contract for a matcher,
since a factory that returns the sealed class can only return the same engine: an interface in
`Nickelony.Toolkit.FuzzyMatching` that offers `IsEmpty`, `TryMatch` and the `Score` overload that reports the
`FuzzyMatchKind`, which `FuzzyMatcher` implements. A host-written matcher supplies a `FuzzyMatch` with its
`Kind`, and it cannot construct one while the constructor is internal, so the entry also makes the constructor
public, which is additive. That settles part of the public design call; the shape of the matcher contract is
the rest, and it is settled before the member is added. Additive.

Done when a test supplies a matcher and sees it ranked, and the quick-pick suites pass unchanged.

### CORE-28 - A comparer for the order of the fuzzy scorer
**P3 · feature**

`FuzzyMatcher` only scores, so a host that lists candidates outside the quick pick breaks ties between equal
scores with code of its own, and its order differs from `QuickPickRanker`. The ranker orders by the
`FuzzyMatchKind`, then the score, then the recency of the item, and then by the rule of the VS Code scorer:
the compactness of a label match, the length of the label, whether the label matched, the distance of the
match, the length of the text and the label. Add a comparer to `Nickelony.Toolkit.FuzzyMatching` that orders
candidates by the kind, the score and that rule from their label, description and `FuzzyMatch`, with an
optional host tiebreak that runs between the score and the rest, as the recency of the quick pick does, and
let the ranker use it. Additive.

Done when the ranker parity suites pass on the comparer, and a test orders a host list by it without the quick
pick.

### CORE-29 - The text and the runs of a row for a host that draws its own list
**P4 · feature**

`QuickPickRowEmitter.AccessibleNameOf` and `SplitRuns` use only `QuickPickRow`, `MatchRange` and strings, yet
they are internal members of one source file that each binding compiles, so a host that draws its own list
writes both again. Add an `AccessibleName` property to `QuickPickRow` and a splitter of a text and its
highlight ranges into bold and plain runs, delete the two internal members, and let both emitters call the
public ones. Additive.

Done when both bindings call the public members, and a test pins the clamping of a range that runs past the
end of the text.

### CORE-30 - Bound the score matrix of a very long label
**P3 · perf**

A label of several thousand characters costs a score matrix that grows to `FuzzyMatcher.MaxCellCount` cells,
rented from the shared array pool for each candidate that holds the query as a subsequence. The ranker already
scores each candidate once and sorts only the best candidates, so only such labels remain expensive. A lower matrix
bound or a label length cap in the ranker would limit the cost, and no benchmark in the repository measures a list
of long labels.

Done when a benchmark over long labels decides whether a bound or a cap lands, with the parity suites unchanged.

### CORE-31 - A refresh that a provider can request from any thread
**P3 · feature**

`FileQuickPickProvider.FilesChanged` is raised on a pool thread and `QuickPickController.Refresh` throws off
the dispatcher thread, so every host writes `FilesChanged += ... dispatcher.Post(controller.Refresh)`, as the
sample and `docs/QuickPickGuide.md` do. Add a `RequestRefresh` member to `QuickPickController` that any thread
can call and that posts the refresh to the dispatcher thread, and use it in the sample and the guide.
Additive.

Done when a test calls it from a pool thread and sees the refreshed answer, and the sample and the guide post
nothing by hand.

## Nickelony.Toolkit.KeyBindings

### KEYS-3 - Runtime reload of externally edited overrides
**P3 · feature**

The rebuild is private, so a host that watches its settings document must reconstruct the service (losing `BindingsChanged` subscribers) or
replay `ResetAll`-plus-`Apply`. Add a `Reload()` that re-reads `IKeyBindingOverrideStore.Load()`, validates, publishes atomically and
raises the event. It goes on `KeyBindingService`, and on `IKeyBindingService`, which hosts implement, only as a default member.

Done when `Reload()` re-reads the store, publishes atomically and raises `BindingsChanged`, covered by a test.

### KEYS-4 - Additive binding helpers
**P3 · feature**

`Apply` replaces the whole binding set, so "add one shortcut" and "remove one shortcut" are read-modify-write in the host. Add
`AddBinding`/`RemoveBinding` helpers (or a diff-accepting overload) once a remap UI needs them, as extension methods over
`IKeyBindingService` or members of `KeyBindingService`, and on the interface only as default members.

### KEYS-5 - WPF keystroke capture helper
**P3 · feature**

VS Code-style "define keybinding" capture (ignore modifier-only/repeat/IME, Escape cancels, live draft chord) is host UI. Provide a tested
WPF helper or a documented recipe when the first remap surface is built.

### KEYS-10 - KeyBindingOutcome.Conflict owner data
**P3 · feature**

A remap surface cannot name the command that owns a colliding chord from the outcome alone. This is fixable additively (a richer `Validate`
overload returning a record, or an `out` owner parameter, on `KeyBindingService` and as a default member of
`IKeyBindingService`), so it is no breaking-change risk and waits for the remap UI.

### KEYS-12 - Host-supplied typed-text alias set
**P3 · feature**

`KeyStroke.TryParse` / `KeyChord.TryParse` accept a fixed set of modifier names, among them the aliases of the Meta key (`win`, `cmd`,
`command`, `super`, `windows`, `meta`). Allow a host to add or remove aliases without a package change once a shortcut editor needs
it, through a new overload or an options type and never an optional parameter of the existing methods.

### KEYS-13 - Prefix-lookup trie for very large catalogs
**P4 · perf · measurement-gated**

A prefix probe is a frozen-set hit, but `BindingClaimRules.HasPrefixRelationship` scans every bound chord per
proposed binding; a trie would make it O(key length). Measure it with the benchmark of KEYS-24 before
changing.

### KEYS-17 - Allocation-free dispatch
**P4 · perf · measurement-gated**

`KeyBindingDispatcher.Dispatch` builds a `KeyChord` for every stroke, and the `KeyChord` constructor copies the strokes.
Measure before changing a path this small.

### KEYS-18 - A lighter `Validate` dry run
**P4 · perf · measurement-gated**

A proposal builds a full candidate snapshot and rebuilds the whole map set to answer a question; a structural pre-check could short-circuit
the common "the chord is free" case. Measure the dry run on a large catalog before changing it.

### KEYS-22 - Localized display text
**P3 · feature**

The desktop formatter is explicitly US-layout and non-localized, so a host that needs localized text supplies
its own `IKeyDisplayTextFormatter` until the core offers localization. `KeyDisplayProfile` already
relabels single keys through `KeyTextOverrides` and the modifiers through its label properties, so the open
item is localizing the built-in labels. Localized labels change the text a host shows, so they come behind an
opt-in option, and the default keeps the US-layout labels.

### KEYS-24 - Benchmark the dispatcher and the publish path before optimizing
**P4 · perf**

No benchmark project measures the per-stroke allocation of `Dispatch` or the cost of a publish. Add one, so
changes such as KEYS-17 are judged on measured cost.

Done when a benchmark project measures the per-stroke allocation of `Dispatch` and the publish cost.

### KEYS-25 - Dispatcher pending-context visibility for a custom chain
**P3 · feature**

A host that wants a routing policy other than `KeyBindingDispatcherChain` cannot read
`KeyBindingDispatcher.PendingContext` (it is `internal`); expose it, or a chain-friendly accessor, on the sealed class
when a host needs a different policy. `IKeyBindingDispatcher` already carries `CancelPendingChord`.

### KEYS-29 - A `when`-expression subset (or several bindings per `(context, chord)`)
**P3 · feature**

The single active context token cannot express two commands on one chord under different independent
conditions; `docs/KeyBindingContextDesign.md` records the rejected alternatives. Additive design work.

### KEYS-30 - Opt-in no-op suppression for `Apply`
**P3 · feature**

`Apply` writes an override entry and raises `BindingsChanged` even when the proposed set equals the current bindings, so a host feeding a
binding loop thrashes the settings document, and `IKeyBindingService` documents that behavior. Add an init-only option of
`KeyBindingServiceOptions`, or an overload, that skips the store call when the candidate set is unchanged, and keep today's
behavior by default.

Done when `Apply` with the option set does not raise `BindingsChanged` for an unchanged binding set, covered
by a test.

### KEYS-31 - A `TryCreate`-style service factory
**P3 · feature**

A loaded document that cannot be applied throws `InvalidOperationException` from the constructor, and the key
bindings guide tells a host to catch it and rebuild from an empty document; a factory returning the failure
detail (or the outcome) would remove the catch-and-retry recipe.

Done when a factory returns the failure detail for a document that cannot be applied, covered by a test.

### KEYS-33 - Parse the display text of a platform profile
**P3 · feature**

`KeyChord.TryParse` and `KeyStroke.TryParse` read the canonical `KeyCode` names, the main-row digits and the
modifier aliases, which is what `KeyDisplayTextFormatter.Default` renders. They do not read what a
`DesktopKeyDisplayTextFormatter` renders over any profile: `NumPad 0` over `KeyDisplayProfile.Default`, and `Esc`,
`/`, `Num 0` and the glyph modifiers over `Windows`, `Linux` and `MacOS`, so a shortcut editor that shows `Ctrl+/` cannot parse the text back. Add an overload that takes a
`KeyDisplayProfile` and reads the text that profile renders, together with the canonical grammar. It builds on
KEYS-12, whose alias set the overload can share. Additive: the existing overloads keep their grammar.

Done when every stroke that a preset renders parses back to the same stroke through that preset, covered by a
round-trip test over all `KeyCode` members for each preset.

### KEYS-34 - Forget the consumed press of the WPF adapter when focus moves
**P4 · feature**

`HandleKeyDown` of the WPF adapter remembers the last press that it consumed for each dispatcher, so that it
can report the repeat of that press as consumed. WPF raises no key-up event to it, so the memory ends only at
the next press that reaches the dispatcher. A key that is held across a window switch can then deliver a
repeat with no press before it, and the repeat reports the outcome of the stale press and is swallowed. Clear
the memory when focus leaves the element that routes the keys, or add a static member to the adapter that
forgets the press of a dispatcher, which the host calls on focus loss, as the Avalonia `KeyRepeatGate` resets
when focus leaves its scope or its window is deactivated. Additive.

Done when a test moves focus between a consumed press and a repeat of the same key and sees the repeat reach
the control, and a repeat that follows a press in the same window is still consumed.

## Nickelony.Toolkit.Subprocess

### PROC-1 - Descendant lifetime binding
**P3 · feature**

A detached descendant can outlive a run and hold the redirected pipes (the capture is bounded; the descendant
remains). `PlatformChildProcessGuard` of this package binds a child to the host's lifetime with one shared job
object, which ends a descendant only when the host exits. Ending the tree with the run takes a guard whose job
the run owns and closes, plus a POSIX process-group story if a host needs a guaranteed reap.

The runner binds the
child tree of a run through an `IChildProcessLifetimeGuard` of that kind. A reaped child tree changes what a run
does, so the binding is an opt-in init-only option of `ProcessRunnerOptions` whose default keeps today's behavior.

Done when a grandchild process started by a run with the option set ends with that run, and a run without it
is unchanged, covered by a test on Windows.

### PROC-2 - Streaming seam for captured output
**P3 · feature**

The runner captures each stream as text and returns it once the process has exited, and
`ProcessRunnerOptions.MaxCapturedCharactersPerStream` cuts what a run reports, so a host cannot read the output of a
long run while it runs and cannot see what the bound discarded. Add a streaming or callback seam when a host runs tools
with unpredictable output volume. A streaming seam changes what a run does, so it is an opt-in init-only member of
`ProcessRunRequest` or `ProcessRunnerOptions`, and a run that does not set it captures as before. The internal
`BoundedLineReader` of `Nickelony.Lsp.Client` has no tie to the protocol except its
`ServerOutputLimitException`, so the streaming seam starts from it.

Done when a host that opts in can read output while the process runs, and a run without the option captures as
before, covered by a test.

### PROC-3 - Redirected-stream thread cost
**P4 · perf · measurement-gated**

Each redirected stream parks one thread-pool thread while a quiet child runs (the runtime's synchronous pipe
redirection). `docs/SubprocessGuide.md` documents it; revisit only if a host profile shows thread-pool
starvation.

### PROC-5 - Per-run grace-period overrides
**P3 · feature**

The grace periods are fixed at runner construction. A host that mixes a fast linter with a slow compiler needs
one runner per timing policy or an override; add an optional per-call override as new init-only members of
`ProcessRunRequest` when a host actually carries more than one timing policy. A new `Run`/`RunAsync` parameter
is a binary break of `IProcessRunner`, so the override goes on the request.

Done when a per-call grace-period override exists as request members and a test covers it.

### PROC-6 - Split `WindowsJobObject`
**P3 · platform**

Move the Windows job-object wrapper that the internal `WindowsJobObject` holds out of the neutral
`Nickelony.Toolkit.Subprocess` package into a `Nickelony.Toolkit.Subprocess.Windows` (or shared platform) package.
The new package cannot reference Subprocess, so it holds the wrapper without `IChildProcessLifetimeGuard` and
`ChildProcessBindResult`, and Subprocess keeps that public interface and its Windows guard as a thin adapter over the
wrapper. Subprocess keeps its default kill-on-close guard on Windows, so the new package is an implementation detail
that Subprocess depends on, and a host sees the same guard and the same public surface without referencing it.

Done when the Subprocess package compiles without the job-object wrapper, the Windows-only wrapper ships in a
separate package that Subprocess references, and the Windows default guard is unchanged, covered by the Subprocess
suite.

### PROC-7 - Non-Windows child-process lifetime guard
**P3 · platform**

`PlatformChildProcessGuard.Instance` is a kill-on-close job object on Windows and a documented no-op on every other
platform, where it reports `NotGuarded`, so on Linux and macOS only a graceful shutdown and a forced kill end a child,
and a host crash can strand it. Add an opt-in POSIX `IChildProcessLifetimeGuard` (a `prctl(PR_SET_PDEATHSIG)` launcher
on Linux, a process-group equivalent on macOS), or a member that exposes which guarantee a guard gives so a host knows
when to supply its own: a default member of `IChildProcessLifetimeGuard` or a property of `PlatformChildProcessGuard`.

A host passes the POSIX guard wherever a guard is taken, such as the `ChildProcessLifetimeGuardFactory` of
`StdioLanguageServerTransportOptions`, and the default guard of each platform stays as it is.

Done when the opt-in POSIX guard ships with a test on each platform it covers, or the guarantee each platform gives is
exposed on the guard, and the default guard is unchanged.

### PROC-8 - Redirect or close the standard input of a run
**P3 · feature**

`ProcessRunRequest` has no standard-input member, so a child inherits the standard input of the host. A
console host whose child reads its input waits on the user, and a run with `Timeout = null` never ends unless its token is canceled. Add an
opt-in init-only member that closes the input of the child at start, and a text member that feeds it. A
request that sets neither inherits as today. Additive.

Done when a run with the option set ends for a child that reads its input to the end, and a run without it is
unchanged, covered by a test.

## Nickelony.Toolkit.Localization

### LOC-1 - A localization package that reports its own defects
**P3 · feature**

Tomb Editor's localization (`Localizer`, `LocalizeExtension`, `ILocalizationService` and `LocalizationService` in
`TombLib.WPF`) becomes `Nickelony.Toolkit.Localization` with `.Wpf` and `.Avalonia` adapters. Only
`LocalizeExtension` touches WPF. Nothing is fixed in Tomb Editor before the port, so the findings below wait for it.

The design is sound and close to common practice, so the port keeps it: per-language folders with JSON files as
namespaces match i18next, keys scoped by type match `IStringLocalizer<T>`, and `{Localize Title}` is about as short as
a key gets.

A static check of the real `Localizer.cs` found lookups that do not resolve, and the silent fallback hides them:

- Some fail because `Localizer` trims `Window`, `View`, `Page` or `Dialog` from the second key segment, while some
  JSON sections keep that suffix. `TombLib.GeometryIOSettingsWindow.SwapXYAxes` returns `SwapXYAxes` and not
  `Swap X / Y axes`. No key can reach the strings of those sections.
- Some name keys that do not exist, such as `~Generic.Browse` and `~Common.Close`. They read correctly in English
  only because the fallback shows the last key segment, so they would never be translated.
- Some lack their file prefix: `~LevelSettings.ColumnFlipUV` should be `~TombEditor.LevelSettings.ColumnFlipUV`.

The view-model tests mock the service, so they cannot see any of this. The port must:

- Report a missing key, and ship a key check that compares the keys in use against the files.
- Use class names as written, trimming only `ViewModel`, and drop the suffix rule that caused the defect.
- Replace the `WithKeysFor(this)` calls with a scope taken from the type, as `IStringLocalizer<T>` does, and
  implement that interface. `WithKeysFor` changes its own instance today, which is safe only because the service is
  transient.
- Honor the `~` rule in `LocalizationService`, which its interface documents and its code ignores.
- Take from the host what `Localizer` hard-codes: the preloaded file names, the folder beside the executing
  assembly, and the suffixes.
- Turn the `Lazy` singleton (`Localizer.Instance`) into an instance, with a default that the markup extension reads.
- Flatten the JSON into a dictionary at load, which removes the lock and the file reads inside an indexer getter.
- Add a fallback language, with standard tags such as `pt-BR` falling back to `pt` and `en`, in place of `EN`.
- Report a broken file, which `LoadJsonFile` swallows.
- Add plurals by CLDR rules and named placeholders, because Polish has several plural forms and `{0} items`,
  `camera(s)` and paired single and multiple keys do not translate. A bad placeholder in a translated string must not
  throw at run time.
- Remove the one-binding `MultiBinding` and the commented-out hotkey code from `LocalizeExtension`.

English is the only language this system has loaded, and nothing switches the language at run time, so a
pseudo-language test proves switching, fallback and layout before the API is called stable. TombIDE's older XML system
holds real Polish strings to test with. Tomb Editor takes the port in its markup mostly by changing a namespace.

Done when a test of the key check fails on a key that does not resolve, a missing key is reported, `pt-BR` falls back
to `pt` and then `en`, a Polish plural selects its form by the CLDR rules, a bad placeholder does not throw, and a
pseudo-language run switches the language and keeps the layout in both adapters.

## Nickelony.Toolkit.WorkspaceState

### STATE-1 - Operations on the state folder beyond whole-file read, write and update
**P4 · feature · trigger-gated**

`WorkspaceStateStore` and `BookmarkWorkspaceStore` offer what their first two consumers need. A host asks for the
members below next, and each is additive, so none waits for a breaking change:

- **Delete a state file.** A host that resets its tabs or layout can only write empty content, and nothing cleans up
  an orphan state folder. Add `DeleteAsync(fileName, cancellationToken)` to `WorkspaceStateStore`, reporting through an
  `...Outcome` as the write does.
- **List state files and bookmark keys.** A host cannot list the files of the state folder or the keys of
  `bookmarks.json`, so it cannot show the bookmarks of a whole workspace or prune the entries of deleted documents.
- **Listing methods.** Add a listing method to `WorkspaceStateStore` for the file names and one to
  `BookmarkWorkspaceStore` for the document identifiers.
- **A synchronous path.** `BookmarkWorkspaceStore` and the sidecar file system block on `GetAwaiter().GetResult()`
  because `IBookmarkStore` is synchronous. Add `Write`, `Read` and `Update` overloads to `WorkspaceStateStore` and a
  `Write` to `AtomicFileWriter`. The file-backed stores of SET-1 need this synchronous write.
- **A prefix rename.** A folder rename moves the bookmarks by one `TryRename` per file, and each call reads, decodes and
  may publish `bookmarks.json`. Add a default interface member `TryRenameFolder(oldFolderId, newFolderId)` to
  `IBookmarkStore` that `BookmarkWorkspaceStore` overrides with one publish.
- **A choice of the bookmark file name.** `BookmarkWorkspaceStore` fixes `bookmarks.json`. Add a constructor overload
  that takes the file name, validated as a state file name.

Done when each member exists with a test, and the sample renames a folder through the prefix rename in one publish of
the state file.

## Nickelony.Toolkit.LocalPaths

### PATH-1 - Read a Unix file name that starts with a backslash
**P4 · design**

On Unix a file name may contain a backslash. `FileUriConversion.FromPath` writes it as `%5C`, but `TryGetPath`
refuses a root-level name that starts with a backslash, because `NormalizeLocalPath` counts a leading
backslash as the start of a UNC path. Decide the separator rule per platform in `NormalizeLocalPath`, so that
a Unix backslash stays a name character, and cover the round trip of a name with a leading, inner and trailing
backslash on the Linux leg of the CI job. Additive.

Done when `TryGetPath(FromPath(p))` returns `p` for such names on Unix, and the Windows behavior is unchanged.

## Nickelony.Toolkit.AtomicFiles

### ATOMIC-1 - Create the staged file with the mode of the destination
**P4 · design**

`AtomicFileWriter` stages the new content in a file with the default mode of the process. On a Unix-like
system it captures the mode of the destination only when it publishes, and sets that mode on the published
file afterwards, ignoring a failure. A destination with mode `0600` is therefore replaced by a file that
others can read: the staged file holds the content with the default mode for the whole write, and the
published file keeps it when the restore fails. Capture the mode before staging, pass it as
`FileStreamOptions.UnixCreateMode` when the staged file is created, keep the restore because the umask narrows
the created mode, and state in the remarks of `AtomicFileWriter` that the mode is preserved on a best-effort
basis.

Done when a write over a `0600` file never exposes its content with a wider mode, covered by a test on Linux.

## New Toolkit packages

### GLOB-1 - Share the glob filter and the file walk
**P3 · feature**

`Nickelony.Toolkit.QuickPick.Files` keeps `FileFilter` and `FileWalker` as internal types, and its
`FileQuickPickOptions.ExcludeGlobs` is the only public use of the grammar. A second consumer would copy them:
find in files (WS-50), ignore files (WS-51), a file-system seam (WS-54), or a project walk in a language
package. Move the two types into a standalone leaf `Nickelony.Toolkit.FileEnumeration` that references only
`Nickelony.Toolkit.LocalPaths`. Expose a path glob filter and a tree walker with the members of today's
internal types, take the new package from `QuickPick.Files`, and leave `ExcludeGlobs` as it is. WS-51
adds ignore-file rules as a separate option, so the grammar of `ExcludeGlobs` does not change. Trigger: the second
consumer. Additive.

Done when `QuickPick.Files` lists the same files through the leaf, a test in the leaf covers the anchoring,
`**` and case rules, and the second consumer calls it without a copy.

### SET-1 - A JSON settings store with a rejected-file rule
**P2 · feature**

Every host writes the same store by hand: read a JSON file, apply defaults, keep a file that does not parse,
and write it back. The samples do it three times (`SampleSettings`, `JsonKeyBindingOverrideStore` and
`JsonQuickPickRecentStore`). The key-binding store blocks on `AtomicFileWriter.WriteAsync` because
`IKeyBindingOverrideStore.Save` is synchronous, and the recent-items store writes with `File.WriteAllText`,
which can leave a torn file. Add `Nickelony.Toolkit.Settings` over `AtomicFiles`, `LocalPaths` and
`AsyncCoordination`: a `JsonDocumentStore<T>` over a path and a `JsonTypeInfo<T>`, with defaults and a
normalize step. `Load` reports read, missing or rejected with a reason, and a rejected file is never
overwritten. Add `Save` and `SaveAsync`, a current value and a `Reload` that raises `Changed`. Add adapters
for `IKeyBindingOverrideStore` and `IQuickPickRecentStore`; they need the synchronous write of STATE-1. The
in-box `System.Text.Json` is enough; generating a schema from the settings type would need the newer package
that only `Commands` may reference. Additive.

Done when a test round-trips a document, keeps a rejected file byte for byte, survives a crash during a save,
and both adapters back a key-binding service and a quick pick controller, and a live drive of a sample head
restores its settings.

### MENU-1 - A command surface for menus and toolbars
**P3 · feature**

`CommandDescriptor` has an id, a kind, a title, a category, a description and a polled availability callback,
and nothing a menu or a toolbar needs: a placement, separators, an icon, a checked state, and a signal when
availability changes. A host builds its menus by hand once and never updates them. Add the members to
`CommandDescriptor` as new `With*` copies, an availability-changed event on `CommandRunner`, and a sibling
interface of `ICommandCatalog` for a catalog that changes. Add `Nickelony.Toolkit.Commands.Surface` with a
menu model, and `.Wpf` and `.Avalonia` emitters that bind to `ICommand` and show the shortcut text from
`KeyBindings`, while `Commands` and `KeyBindings` still reference neither the other. The title stays plain
text, so a mnemonic arrives as its own member. Additive.

Done when a test builds a menu with a separator and a checked item from a catalog, updates it when
availability changes, shows the bound shortcut, and a live drive of both sample heads shows the same menu.

### OPS-1 - Progress of the operations a host runs
**P4 · feature · trigger-gated**

A long operation shows a title, a progress value and a cancel button, and every host builds that state itself.
`IProgress<T>` covers one value and nothing more. Add `Nickelony.Toolkit.Operations`: a tracker with
`Begin(title, cancelable)`, a scope with `Report`, `Complete` and `Fail`, a snapshot of the running
operations, and a `Changed` event marshaled through `IUiDispatcher`. Let `CommandRunner` start an operation
per run and raise a started event. AGENT-14 sends the same reports to an MCP client. Trigger: a second host
that shows operation progress. Additive.

Done when a test runs two operations, reports progress, cancels one, and observes each change on the
dispatcher.

### INST-1 - A single-instance guard with a message to the first instance
**P4 · feature · trigger-gated**

A desktop host that starts twice should hand its command line to the first instance and exit. Tomb Editor does
it with a Win32 `WM_COPYDATA` window message, which no other platform can use. Add
`Nickelony.Toolkit.SingleInstance` with `SingleInstanceGuard.TryAcquire(appName)` and a message to the owner
over the per-user, access-restricted named pipe or Unix socket that the internal `CommandMcpPipe` builds,
moved to a shared leaf. Trigger: a host that needs it on a second platform. Additive.

Done when a test starts a second guard, the first instance receives its arguments, and the second reports that
it is not the owner, on Windows and Linux.

### MSGBOX-1 - Bring the message box libraries into Toolkit
**P3 · feature**

Two standalone message box libraries, one for WPF and one for Avalonia, carry the same enums (buttons, default
button, icon, result, special-button role), a window helper and one window each, under different type names.
Move them into the `Toolkit` family as `Nickelony.Toolkit.MessageBox` for the enums and the result model,
which references no UI framework, plus `Nickelony.Toolkit.MessageBox.Wpf` and `.Avalonia` for the windows,
built from one shared source through the `AdapterEngine` mechanism. Use one set of type names, target the
net8.0 floor, register the packages with the engine rules of `Directory.Build.targets`, and keep it a message
box, not a dialog-service framework. Additive.

Done when both windows show the same message and return the same results from one shared source, a test covers
the mapping of the buttons, the default button and the close or Escape result, and both sample heads can show
one.

## Shell integration packages

### SHELL-1 - File association and executable icons as Toolkit packages
**P3 · feature**

`MiniFileAssociation` and `IconUtilities` fit as `Nickelony.Toolkit.FileAssociation` and
`Nickelony.Toolkit.ExecutableIcons`. Moving means new ids, a deprecation of the old packages that points at the new
ones, and dropping consumers below the floor. Their sources are not on this machine.

Done when each new package has its own tests and the old packages point at them.

### SHELL-2 - Non-Windows support for file association and executable icons
**P3 · feature**

Builds on SHELL-1. `IconUtilities` depends on `System.Drawing.Common`, so its port returns bytes from managed code.
`MiniFileAssociation` is a redesign: Linux works through `.desktop` files and `xdg-mime`, while macOS declares
associations in the app bundle's `Info.plist`, so `SetAssociation(extension, openWith, description, iconPath)` cannot
map onto it.

Done when the icon package reads an icon from an executable with no `System.Drawing.Common` reference, and the
association package has an API that the Linux and macOS models both fit, covered by tests.

## Agent support

An agent brings its own file, search and shell tools, so these entries add only what the IDE alone can supply. Each
entry builds on the entries with lower numbers.

### AGENT-1 - Editor context snapshot
**P3 · feature**

An agent needs what the user is looking at, and a host assembles it by hand from each editor and the view
coordinator. Add an engine-free snapshot of the IDE context: the active document's path, version and unsaved state,
its selections with their text and positions, the visible line range, the open documents with their unsaved state,
and the diagnostics of the active document.

A call per binding captures it from a `TextEditor` on the dispatcher
thread, and a debounced change event fires when the active document, the selection or the set of open documents
changes. It is data only, with no transport and no agent types.

Done when a test captures the snapshot in both bindings (a selection across lines, two open documents with one
unsaved, diagnostics present) and the change event fires once per settled change.

### AGENT-2 - Review a proposed or external change
**P3 · feature**

An agent either writes files on disk or proposes a change for the user to accept, and both need one review. The review
is a diff per file between the text the user last had and the new text, shown inline in the editor with removed lines
as a read-only block and added lines highlighted. It offers keep and undo per hunk and per file, and an undo of
everything the change touched.

Add three parts:

- An engine-free change set (per file: the base text, the proposed text, and the hunks that `LineDiffer` and
  `TextIncrementalEditCalculator` compute).
- A presenter per binding that renders the change set on an open editor.
- A path that applies or reverts a hunk through the view coordinator in one undo step.

An external write to an open document with no unsaved changes becomes a reviewable change against the text before the
reload; a document with unsaved changes keeps the existing conflict path.

Done when a test keeps one hunk and undoes another in a change set over two files, a revert of the whole set
restores both files byte for byte, an external write to an open saved document shows as a reviewable change, and a
live drive of both sample heads reviews a change.

### AGENT-3 - Code editor commands for the agent bridge
**P3 · feature**

Depends on AGENT-1 and AGENT-2. `Nickelony.Toolkit.Commands.Mcp` serves the commands of a runner, and nothing supplies the commands
of a code editor, so each host writes its own, as the samples do. Add a `CodeKit` command set: the context of
AGENT-1, the diagnostics of a file or of the workspace, opening a file at a range, the document and workspace symbols,
and proposing a change for review through AGENT-2 (the call returns when the user keeps or undoes it). A handler
refuses a path outside the workspace roots.

An edit names its target by a text that must occur once, as `edit.replaceText` of the samples does, because an agent
miscounts offsets and an offset that is wrong but in range damages the file with no error. A diagnostics answer names
the document version it was computed for, because an empty list otherwise reads the same before and after the analysis
of an edit has finished.

Done when an MCP client test lists the commands, reads the context and the diagnostics, opens a file, and proposes a
change that a fake review accepts; a path outside the roots is refused; and a live drive connects an MCP-capable agent
CLI to both sample heads.

### AGENT-4 - Streaming chat transcript
**P3 · feature**

A chat panel renders a Markdown answer that grows chunk by chunk, and the Markdown renderers build a whole document
from its text, so a streamed answer is rendered again for every chunk. Add an append path that renders only the
last open block again, and code-block actions through hooks (copy, insert at the caret, propose as a change through
AGENT-2), in both bindings. The panel, the agent connection and the conversation store stay host code.

Done when appending 2,000 chunks to a transcript renders only the open block again (measured), the code-block hooks
fire in both bindings, and the sample shows a scripted transcript.

### AGENT-7 - Lua over the command catalog
**P3 · feature**

Generate Lua bindings for the commands of a catalog, and offer a `run_script` tool so an agent can batch edits in one
call. It changes no command: a script runs each command through the runner. Tomb Editor has no Lua runtime in any
project file today, so the tool lives in a separate package and not in `Nickelony.Toolkit.Commands.Mcp`, which takes
no Lua dependency and no flag for it.

The package plugs into an extra-tool seam of `CommandMcpServerOptions`: an
init-only list of tools that a host adds to the bridge, each with its definition and its handler. The seam is
generic, so any other extra tool uses it too.

Done when a test runs a script that calls two commands of a catalog through the runner and returns the answer of the
second, and each of the two calls raises `Ran`, and a bridge without an extra tool lists the tools it listed before.

### AGENT-8 - The answer of a command, and several commands, in one description
**P3 · feature**

`describe_command` returns the schema of the arguments and nothing about the answer, so an agent learns the shape of a
result only by running the command, and it reads ten commands in ten calls. Add a `ResultSchema` to `CommandDescriptor`,
generated from the result type as `ParameterSchema` is, with a `result` member in the `describe_command` answer, and let
the tool take several ids beside the single `id`, which stays valid. Additive.

Done when a test describes a typed command and reads a `result` schema that matches the type, a command without a
result has no `result` member, and a call with two ids answers both, with an unknown id answering `NotFound` and not
hiding the other.

### AGENT-10 - Bridge events for connected agents and a stopped accept loop
**P3 · feature**

`CommandMcpServer` raises no event, so a host cannot show that an agent is attached or tell the user when one
connects or leaves. The audit trail of the runs is `CommandRunner.Ran`. The host cannot learn either that the
accept loop ended after an unexpected error: the loop logs the error, and the server object stays disposable
and looks running while no agent can connect. Add an event of the server for a session that opens, one for a
session that ends and one for an accept loop that ended without a disposal, and say in the documentation of
each on which thread it runs. Additive.

Done when a test connects and disconnects an MCP client and reads one event for each, and a test makes the
accept loop fail and reads the third event.

### AGENT-11 - `JsonTypeInfo` overloads for native AOT
**P4 · feature**

The schema and the argument binding of `CommandDescriptor.Create` read the argument and result types by reflection, which
native AOT trims. Add overloads that take a `JsonTypeInfo<TArguments>` and a `JsonTypeInfo<TResult>` from a
source-generated context. Additive.

Done when a test creates and runs a command through a source-generated context, and its schema equals the one that the
reflection overload produces for the same type.

### AGENT-12 - A read-only `query_command` tool
**P3 · feature**

An MCP client approves a tool as a whole, so a host cannot let an agent run a `Query` without letting it run an
`Action`: both go through `run_command`. A separate read-only `query_command` tool, annotated as read-only, would allow
the first apart from the second. An option that is off by default would freeze a flag for a tool that every host
granting only reads wants, so the tool is on by default and takes no option. A new tool of the bridge is additive,
because an MCP client lists the tools at run time.

Done when an MCP client test lists the tool as read-only, runs a `Query` through it and sees an `Action` refused, and
the commands guide names the tool beside the others.

### AGENT-14 - Progress of a long-running command
**P3 · feature**

A command that runs long, such as the compile of a large level in Tomb Editor, answers only when it ends. The agent
and the person who watches see no sign that it works, and an MCP client may give up on a call that stays silent.
Let a handler report progress through `CommandContext`, and send it to the client as an MCP progress notification
when the request carries a progress token. Additive.

While a call waits for the person (AGENT-16), send a progress notification at once with a message that names
the wait and its bound, as Passenger does every 10 s (`AgentCall`), so a client that gives up on silence keeps
waiting.

Done when a test runs a handler that reports three steps through the relay and reads three notifications before the
answer.

### AGENT-15 - Shutdown grace of the bridge
**P4 · feature**

`CommandMcpServer.DisposeAsync` waits for the accept loop and then for the sessions, each up to the same
static grace of five seconds. A host that must exit quickly cannot shorten the grace, and one whose commands
cancel slowly cannot lengthen it. Add an init-only `ShutdownGrace` to `CommandMcpServerOptions`, validated as
positive, with that value as its default. Additive.

Done when a test with a short grace sees `DisposeAsync` return while a handler that ignores its token still
runs, and sees the existing warning in the log.

### AGENT-16 - Ask the host before an agent runs a command
**P2 · feature · pre-1.0**

The bridge lets an agent run every command a fixed rule admits (`docs/CommandsGuide.md`), and the person at
the window is never asked, so any client that connects can run any admitted command. Add an optional async
approval callback to `CommandMcpServerOptions` that receives the command, its arguments and the client's
`clientInfo` name, and answers allow or deny within a bounded wait. Ask before each command that `run_command`
runs, remember an approval per command for the session, share one question between concurrent calls, and
answer a deny or a timeout as `Refused` with a reason that says a later call asks again. The server
instructions name the policy so an agent expects the wait. Passenger asks the same way and times out after two
minutes (`AgentSocket`). Before 1.0, because the bridge should offer consent from its first release, and the
refusal is part of the error contract that agents read.

Done when a test runs a command through the relay with a callback that allows, one that denies and one that
never answers, and reads the three outcomes, while `list_commands` and `describe_command` never ask.

## Ideas for 2.0

### V2-1 - Move the stamped file operations into a Toolkit leaf
**P4 · design**

The stamp, the write, move and delete that act only while the stamp matches, and the case-only move live in
`Nickelony.CodeKit.Documents.FileSystem`. A host without a code editor that wants optimistic-concurrency file
writes cannot take them. The public result records would change package, which breaks a compiled host. Do it
if a second consumer outside the document store appears.

Done when a leaf `Nickelony.Toolkit.StampedFiles` holds them over `AtomicFiles` and `LocalPaths`, and
`Documents` adapts over it.

### V2-2 - Move the line-terminator rules and `TextFileFormat` to `TextFiles`
**P4 · design**

`LineTerminatorStyle`, its detector and normalizer, and `TextFileFormat` describe a text file, yet they live
in `CodeKit.Text` and `CodeKit.Documents`. Moving them lets a host without an editor round-trip a file with
one package, but it makes `CodeKit.Text` reference a Toolkit leaf, which rewrites the tier rule that `Text`
references nothing, and moves public types.

Done when the tier rule is amended and the types live in `Nickelony.Toolkit.TextFiles`.

### V2-3 - Move `ArgbColor` to a neutral color package
**P4 · design**

`ArgbColor` is an `Editor.Media` type, so `TextMate` and `Markdown` reference all of `Editor` for it. A
neutral `Nickelony.Toolkit.Colors` would let both drop the reference. The move is a namespace and package
change for the editor packages that name the type.

Done when `TextMate` and `Markdown` do not reference `Editor`.

### V2-4 - Split `CommandKit` and `QuickPick` into families of their own
**P4 · design**

If a brand or a repository split calls for it, the command runner, the key bindings and the quick pick leave
the `Toolkit` family, which renames their packages and namespaces and rewrites the guard tables. Do it only
with a reason beyond placement, because the family rule already places these packages.

Done when the packages carry the new ids and the old ids are retired through the retirement route of the
evolution policy.

### V2-5 - Asynchronous stores for key bindings and recent items
**P4 · design**

`IKeyBindingOverrideStore.Save` and `IQuickPickRecentStore.Save` are synchronous. A synchronous abstract
member cannot leave an interface in a minor release. A `SaveAsync` default member is additive; removing the
synchronous member waits for a major version.

Done when both interfaces hold only asynchronous members and the services await them.

### V2-6 - A diff and merge package
**P4 · design**

`LineDiffer` is in `CodeKit.Text` and the three-way `LineMerger` is internal to `Documents.Views`. Making
`LineMerger` public is additive; moving `LineDiffer` to a `Nickelony.Toolkit.TextDiff` leaf is not. Do it when
a host outside CodeKit needs a line diff.

Done when a Toolkit leaf holds both.

### V2-7 - A theme catalog without an editor
**P4 · design**

`ThemeCatalog<T>` and `ThemeCatalogHooks` name no editor type, yet they live in `CodeKit.Editor.Themes`. A
host without an editor that wants named themes would need a Toolkit leaf, which moves a public type.

Done when a host without an editor consumes the catalog from a Toolkit package.

### V2-8 - Share the sequential delivery and the keyed operation lanes
**P4 · refactor**

`Lsp.Client` delivers server messages per subscriber on a drain worker, and `Lsp.Provider` serializes
operations per document in `DocumentOperationScheduler`. Both are internal and generic in shape. Extract them
when a second consumer appears; the move is not breaking because the types are internal.

Done when a Toolkit leaf holds one of them and two packages use it.

### V2-9 - Rename the public roles that the vocabulary stretches
**P4 · design**

`FileWatchSupervisorSpecification` carries factories and a display name, which is nearer a request than a
specification; `StopGate` sits in the `Requests` namespace although it gates owner teardown;
`PrimaryModifierProfile.Default` is the Control profile while `KeyDisplayProfile.Default` is neutral. Each
rename is a breaking change for no defect.

Done when the names say what the types do and the retirement route has run.

### V2-10 - Fold the call order of the provider into the document lanes
**P4 · refactor**

The synchronizer's calls (open, update, close, save, rename) take a place in `CallOrderTracker` when they are
called. An open and an update wait for the connection before they join their document's lane in
`DocumentOperationScheduler`, while a close, a save and a rename do not, so without the place an open and a close
called in that order could join the lane close first, and the server would get the close of a document it never
opened. The lanes keep the order from the moment a call joins them, so each path has two order structures.
Joining the lane when the call is made would leave one, but the connection wait cannot move into the lane: a
restart replay queues lane operations under the start lock, and an operation that waits on that lock deadlocks
its own lane (`MirroredDocumentSynchronizer.OpenDocumentAsync` documents it). Decide first how a lane entry waits
for the connection without that deadlock, and whether such an entry holds back a request on the same document.

Done when the lanes alone order the calls of a path, `CallOrderTracker` is deleted, and the ordering tests of
the synchronizer pass unchanged.