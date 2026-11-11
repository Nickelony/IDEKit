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

### REPO-1 - Confirm the Linux leg
**P2 · platform**

The `linux` job of `.github/workflows/build.yml` builds and runs the test projects of every package that has no
editor-engine or Windows dependency on `ubuntu-latest`, except Roslyn, whose suites run on the Windows job. The suites
were read for Windows assumptions, such as drive-letter paths and sharing violations, but no Linux runner has executed
them, so only a push can show that the job passes. The Avalonia binding suites and `Nickelony.Repository.Tests` stay on
the Windows job, and a macOS leg does not exist yet.

`docs/CommandsGuide.md` says that a relay exits when every connection is in use, which holds for a Windows pipe; a Unix
socket queues the connection, so a ninth relay there may wait for a session instead, and
`AnAgentBeyondTheLimit_WaitsUntilASessionEnds` runs on Windows only for that reason.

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

### REPO-41 - Confirm that the WPF test-host races are gone
**P3 · test**

Four failures appeared now and then in a parallel run of the solution tests and passed when the assembly ran alone: a
`KeyNotFoundException` in `TestWindowActivation.DropForeignDismissal` and a `NullReferenceException` in
`HwndSubclass.SubclassWndProc`, both of which crash the host of `Nickelony.Toolkit.QuickPick.Wpf.Tests`; the backspace
test of `KeyBindingDispatcherExtensionsRepeatTests`, which read `"hello"` where it expects `"hell"`; and
`QuickPickPresenterTests.Open_WithAThousandRows_RealizesFarFewerContainersThanRows` of the Avalonia suite. None of them
reproduced in a stress run of the WPF and Avalonia suites.

Done when 20 parallel runs of the solution tests show none of the four, and then this entry is deleted.

## Nickelony.Lsp.Client

### CLIENT-1 - Dynamic registration
**P3 · feature**

The client ignores `client/registerCapability` and `client/unregisterCapability`, so a server that registers a capability
dynamically gets nothing from the client. The `ShowDocument` and `TelemetryEvent` hooks exist; what remains is an init-only
option to honor dynamic registration. Without the option the `initialize` payload keeps `dynamicRegistration` false, because
`docs/ClientGuide.md` states today's answer.

Dynamic registration also opens two server features. A server that registers file watchers gets its globs
honored, and a change heard before the registration arrives is replayed once it does, as Passenger's
`WatchedFiles` does up to 100,000 changes. A server that registers several pull-diagnostic sources can be
pulled per `identifier`, which `DocumentDiagnosticParams` lacks, so a document's own diagnostics show before
the slower project-wide ones (Passenger's `RoslynSession` does this for Roslyn).

Done when a registered capability reaches `NegotiatedCapabilities`, a registered file watcher filters the changes the provider
forwards, and a registered pull-diagnostic source is pulled by its `identifier`, covered by client and provider tests.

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

### CLIENT-32 - `System.Text.Json` source generation
**P3 · perf**

Adopt source generation for the built-in payload types and converters (trimming/AOT + startup).
`LspSerialization` in `Nickelony.Lsp.Protocol` builds every serializer option set of the protocol messages, so a generated
context joins the options there, chained before the reflection resolver, because `ForPayloads()` serves hosts that copy it
for payloads of their own and the client sends anonymous objects through the untyped send.

Done when the built-in payload types serialize through a source-generated `JsonSerializerContext` and write the JSON they
write today, a payload of a host's own type still serializes through the same options, covered by the protocol suite.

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

## Nickelony.Lsp.Provider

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

### PROVIDER-59 - Confirm what a deleted watch root raises on Linux and macOS
**P4 · verification**

A `FileWatchSupervisor` built with a root retry interval reports a missing root and starts its watcher again when the
root reappears. On Linux and macOS a deleted root may raise no `Error` event at all, which would leave a watcher that
looks active and reports nothing. The integration test of a deleted real root ends inconclusive where the platform
raises none, and no Linux or macOS run has shown which case holds.

Done when a Linux and a macOS run of the `Integration` category shows the test passing, or shows the platform raising
no error and the supervisor then checks the existence of its root itself.

### PROVIDER-64 - Read workspace file paths under the case rule of their volume
**P3 · design**

The workspace watchers, the snapshot trackers and the change buffers of the provider compare file paths under the
`FileDefault` of `LanguageServerFeatureProviderOptions.DocumentIdentity`, whatever volumes the policy declares, while the
documents, the lanes, the roots and the store's directory operations read the volume that holds each path. Below a
case-insensitive default, a case-sensitive volume therefore coalesces two files that differ only by case into one change, and
a watch specification matches their names without regard to case. The `Nickelony.Toolkit.FileWatching` types take one
`LocalPathComparisonPolicy`, so the change either gives each root the policy of its volume or has the types take a path
comparer that the identity supplies. The file list of the quick pick, the file enumeration filters and the keys of the workspace
state take one `LocalPathComparisonPolicy` as well and need the same decision.

Done when a test with a case-sensitive volume below a case-insensitive default reports two changes for two files that differ
only by case, and a watch specification matches a file name by the rule of the volume that holds the file.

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

## Nickelony.Lsp.Provider.Abstractions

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

Every transitioned line materializes a `string` for the `Func<string, TState, TState>` delegate. A measurement,
which `LineStateCacheBenchmarks.FullScan` reproduces, found that a full scan allocates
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
first (`RegexCacheBenchmarks` measures it); the cache currently stays at or below 64 entries. If the cache becomes a maintenance burden, add a
caller-supplied regex factory seam and delete the cache.

### CORE-5 - Retire the complexity probes of `TestMeasurements`
**P3 · perf/test**

`tests/TestSupport/TestMeasurements.cs` times two input sizes in a test and fails on a ratio, which a loaded machine
can disturb. `QuoteRunBenchmarks` and `TextSnapshotBenchmarks` in `benchmarks/` show the same scaling for the
comment scanner and the snapshot line table without gating a build. The completion window sizing probe has no
benchmark, because it needs a WPF host.

Done when no complexity probe remains in `TestMeasurements.cs`, and each scaling claim it pinned is either a
benchmark or a deterministic test.

### CORE-7 - Snapshot span access + resolver typing path
**P3 · perf · measurement-gated**

A span accessor on `ITextSnapshot` and a clamped caret threaded through the auto-closing resolver are the
hot-path items. `TextDocumentSnapshot` cannot answer a span without materializing the whole document text, so
the change needs a profile (`AutoClosingBenchmarks` measures the resolver) and a per-implementation strategy before promotion; it would otherwise regress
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

### WS-2 - Windows/macOS alias canonicalization
**P3 · feature**

8.3 short names and NFC/NFD spellings still produce a second tracked document for one file, because the identity is the
`DocumentUri` of the normalized path, which `LocalPath` documents as keeping its casing and as not Unicode-normalized.
An optional alias normalization profile would ride a new member of `DocumentIdentityPolicy`, off by default.

### WS-4 - Async local file-system I/O
**P3 · perf · watch**

`LocalDocumentFileSystem` uses synchronous `System.IO` probes (`File.Exists`, `Directory.Exists`,
`File.Move`) inside task-returning members; on slow network shares this can block pool threads. Revisit when a
host targets remote shares. `File.Move` has no async counterpart, so the pass moves the blocking calls off the
caller's thread inside the same members, and the seam keeps its signatures and results. The remarks of
`MoveDirectoryAsync` and `DeleteDirectoryAsync` say that the returned task may complete synchronously, so the pass is
a plain change of those members with no option.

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

### EDITOR-7 - `UnsavedChangesTracker` document-sized diff reads
**P4 · perf · watch**

The line view updates incrementally, but each finished document update still runs `LineDiffer` over the whole line list once
(~2.8 ms average for 20k-line random-edit probes, and about 150 ms for a 4,000-line batch of indentation edits). Re-open if
large-document typing shows marker latency; a dirty-region diff is the eventual shape.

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

`ISemanticTokensSource` and `SemanticTokensUpdatedEventArgs` carry the document version a set was computed for. What
remains is the carry: the source stores a late set instead of dropping it and the colorizer
maps it through the edits made since. A span that an edit crosses is dropped, a span grows only when the typed
text is word characters, and past a bounded number of edits the colorizer waits for a fresh set. Redraw only
the range whose colors changed, and resolve styles at paint time behind an opt-in option so a theme switch
needs no `Rebuild()`. Passenger (`Zaneris/passenger`, MIT) does the mapping in `CarriedSpans`, and a layer
beside it finds the range whose colors changed; `CarriedSpans` is about 100 lines of range arithmetic, and a
port keeps its license notice.

Done when a set that arrives after further typing paints at the right offsets, a span that an edit crosses is
dropped, a theme switch needs no `Rebuild()`, and a set that changes one line redraws only that line, covered
by binding tests in both engines.

### EDITOR-29 - Optional document cache
**P4 · perf · measurement-gated**

Every entry point re-parses and re-builds the document. Hosts that re-render identical content could benefit from a small bounded cache
keyed by content identity plus theme and options identity. Measure first.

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

### EDITOR-60 - Lighter Markdown code-block presenter
**P4 · perf · watch**

`MarkdownCodeBlockFactory` instantiates a full editor control (an AvalonEdit or AvaloniaEdit `TextEditor`) per code block,
inside a non-virtualized `BlockUIContainer` on WPF and as a child of the panel on Avalonia.
Consider lazy materialization, which keeps the editor a host receives, or a lighter
presenter, which changes it and is therefore an opt-in option whose default keeps the editor.

### EDITOR-79 - `DocumentLineStateCache` incremental line map
**P3 · perf · watch**

Avoid re-splitting snapshot text by maintaining an incremental line map (as `UnsavedChangesTracker` does). The materialization cost (a
snapshot line read forces a full text copy once per recomputing burst) is documented on the type and pinned with a deletion-burst test, but
the incremental line map stays open here.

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

## Nickelony.CodeKit.LanguageFeatures and Nickelony.CodeKit.LanguageFeatures.Controllers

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

### CORE-30 - Bound the score matrix of a very long label
**P3 · perf**

A label of several thousand characters costs a score matrix that grows to `FuzzyMatcher.MaxCellCount` cells,
rented from the shared array pool for each candidate that holds the query as a subsequence. The ranker already
scores each candidate once and sorts only the best candidates, so only such labels remain expensive. A lower matrix
bound or a label length cap in the ranker would limit the cost, and no benchmark in the repository measures a list
of long labels.

Done when a benchmark over long labels decides whether a bound or a cap lands, with the parity suites unchanged.

## Nickelony.Toolkit.KeyBindings

### KEYS-13 - Prefix-lookup trie for very large catalogs
**P4 · perf · measurement-gated**

A prefix probe is a frozen-set hit, but `BindingClaimRules.HasPrefixRelationship` scans every bound chord per
proposed binding; a trie would make it O(key length). Measure it with `KeyBindingServiceBenchmarks` before
changing.

### KEYS-17 - Allocation-free dispatch
**P4 · perf · measurement-gated**

`KeyBindingDispatcher.Dispatch` builds a `KeyChord` for every stroke, and the `KeyChord` constructor copies the strokes.
Measure it with `KeyBindingDispatchBenchmarks` before changing a path this small.

### KEYS-18 - A lighter `Validate` dry run
**P4 · perf · measurement-gated**

A proposal builds a full candidate snapshot and rebuilds the whole map set to answer a question; a structural pre-check could short-circuit
the common "the chord is free" case. Measure the dry run on a large catalog with `KeyBindingServiceBenchmarks` before changing it.

## Nickelony.Toolkit.Subprocess

### PROC-1 - Descendant lifetime binding on POSIX
**P4 · platform · trigger-gated**

`ProcessRunnerOptions.EndDescendantsWithRun` ends the descendants of a run on Windows through a job object of the
run's own and has no effect on Linux and macOS, where a detached descendant outlives the run and holds the redirected
pipes. A guaranteed reap there takes a process group of the run's own, which `Process.Start` cannot set, so the runner
would launch through a helper that calls `setsid`. Trigger: a host that runs a tool with detached descendants on
Linux or macOS and needs the output of the run at once.

Done when a grandchild started by a run with the option set ends with that run on Linux and macOS, covered by a test
on each.

### PROC-3 - Redirected-stream thread cost
**P4 · perf · measurement-gated**

Each redirected stream parks one thread-pool thread while a quiet child runs (the runtime's synchronous pipe
redirection). `docs/SubprocessGuide.md` documents it; revisit only if a host profile shows thread-pool
starvation.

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
  `Write` to `AtomicFileWriter`.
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

## Nickelony.Toolkit.TreeList, Nickelony.Toolkit.TreeList.Files and the window packages

### TREELIST-1 - Clipboard cut, copy and paste of files
**P3 · feature**

The explorer moves and copies by drag and drop only. Add the keyboard route: Ctrl+X, Ctrl+C and Ctrl+V on the selected
entries, with a paste into the focused folder. The clipboard carries the file paths in the format of the system, so a paste
into another application and a paste from the file manager work, and a cut that was pasted moves the items through the same
`FileOperationService` call as a drop. Additive: a clipboard adapter beside the view, and a `TreeListKeyKind` member.

Done when a cut and paste inside the tree, a copy to the file manager and a paste from it behave like the matching drops,
including the conflict question.

### TREELIST-2 - Filter the rows by typed text
**P3 · feature**

A tree of thousands of rows is searched by type-ahead only. Add a filter that keeps the rows whose label matches the text and
their ancestors, expands the matches, and leaves the expand state of the unfiltered tree untouched when it clears. The filter
is a projection of the controller, so any source gets it. Additive: a controller member and a key of the keyboard model.

Done when a filter over a ten-thousand-row tree answers in the time of one frame and clearing it restores the earlier
expand state and selection.

### TREELIST-3 - A trash seam for delete
**P3 · feature**

`FileOperationService.DeleteAsync` removes the items for good and empties the undo history, because the disk has no way back.
Offer an `IFileTrash` seam that moves an item to the recycle bin or a trash folder and returns what an undo needs to restore
it, so a delete becomes an undoable entry. The sample's document store already moves a deleted file to a trash folder, which is
the shape the seam abstracts. Additive: an optional constructor argument of the service.

Done when a delete through a service with a trash undoes, and a service without one keeps its barrier.

### TREELIST-4 - Choose the level of a drop below an expanded folder
**P3 · feature**

A drop in the lower band of an expanded folder is always a first-child drop. Editors let the pointer's horizontal position pick
the level, so a drop after the last child of a nested folder can land beside the folder instead of inside it. Add the level to
`DropPosition` from the pointer's offset, for reorderable trees only. A policy that needs a slow answer, such as one that reads a
file before it accepts, also has no way to return a pending decision; add one. Additive: a `DropPosition.Level` value that the
view fills in, and a pending member of `DropDecision`.

Done when a drop after the last child of a nested folder lands at the level under the pointer, and a policy can answer after the
pointer left the row without a stale indicator.

### TREELIST-5 - Keep the rename box out of an IME composition
**P3 · feature**

Typing in the rename box validates after every text change, and Enter commits. While an input method editor composes text,
neither the validation nor Enter should act on the unfinished composition. Read the composition state in the seam of each toolkit
and defer the commit, the validation and the selection cycle until it ends.

Done when typing a composed name in an input method editor commits the finished text only.

### TREELIST-6 - A drag preview that follows the pointer on every system
**P4 · platform**

The preview window follows the pointer everywhere on Windows, because the view polls the cursor position there; on other systems it
follows only the drag-over positions that the window of the list sees, and outside that window the drop indicator and its text carry
the feedback. Find the supported way to read the pointer outside the window during a system drag on macOS and on X11 and Wayland, or
confirm that none exists and say so in the guide.

Done when the preview follows the pointer outside the window on a system that offers a way to read it, and the guide names the
systems that do not.

### TREELIST-7 - Confirm the file explorer on Linux and macOS
**P2 · platform**

No Linux or macOS run has executed the file explorer. The name rules of `FileNamePolicy` for Linux and macOS, the watcher echo on
inotify and FSEvents, the drag out of the tree to the file manager and the drop of files into it from the file manager are written
against the documented behavior of those systems and exercised on a Windows disk only.

Done when the Files tests pass on the Linux leg, and a drive of the Avalonia sample on Linux and on macOS shows the drags within
the tree, between two trees, from the file manager and to it.

### TREELIST-8 - A document-store participant package
**P3 · feature**

`IFileOperationParticipant` lets a host keep its documents in step with a file operation, and the sample implements one by hand
for its document store. Offer the common part as a package beside the document store, so a host with a `DocumentStore` gets the
refusal of a delete that would lose unsaved text, the re-keying of an open document after a rename and the closing of a deleted one
without writing the participant. The package sits in the `CodeKit` family and references the Files package; the Toolkit packages
keep no reference to `CodeKit`.

Done when the sample's participant is replaced by the package and its tests pass unchanged.

### TREELIST-9 - Ask before a drag moves files
**P4 · feature**

Some hosts want a confirmation before a drag moves items. Add an option on `FileTreePolicy` that answers a move with a question to a
host-supplied callback and treats a refusal as a canceled drop. Additive: an init-only option.

Done when a move through the tree asks once, a copy never asks, and a refusal changes nothing.

### TREELIST-10 - Expose the rows to assistive technology
**P3 · feature**

The view draws rows as elements of its own, so UI Automation sees the text of a row and not a list or tree item with a selected and
an expanded state. Add automation peers to `TreeListView` in both toolkits that report the rows as tree items with their level,
selection and expand state and the actions to expand, collapse and select.

Done when a screen reader announces the selected row with its level and expand state, and the samples' automation drive reads them.

### TREELIST-11 - Compact folders for any tree
**P4 · design**

`FileTreeSource` folds a chain of single-folder rows into one compact row inside the file package. A projection option on the
controller would give any source the same row, such as a namespace chain in a symbol tree. Decide the projection contract, and
move the folding behind it. Additive: a controller option, and the file source keeps its own folding until the projection serves it.

Done when a symbol tree folds a chain of namespaces with no code of its own, and the file tree keeps its rows.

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
