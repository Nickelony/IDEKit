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

Three failures appeared now and then in a parallel run of the solution tests and passed when the assembly ran alone: a
`KeyNotFoundException` in `TestWindowActivation.DropForeignDismissal`, which crashes the host of
`Nickelony.Toolkit.QuickPick.Wpf.Tests`; the backspace test of `KeyBindingDispatcherExtensionsRepeatTests`, which read
`"hello"` where it expects `"hell"`; and
`QuickPickPresenterTests.Open_WithAThousandRows_RealizesFarFewerContainersThanRows` of the Avalonia suite. None of them
reproduced in a stress run of the WPF and Avalonia suites.

Done when 20 parallel runs of the solution tests show none of the three, and then this entry is deleted.

## Nickelony.Lsp.Client

### CLIENT-16 - Diagnostics delivery measurement
**P3 · perf · measurement-gated**

Whole-set diagnostic materialization per drain cycle is unmeasured at large workspace sizes. Profile a 10k-diagnostic burst before choosing
between incremental delivery and batching.

The pull has a second cost that the same profile can show. `DiagnosticsPullCoordinator` pulls every identifier that the server lists for a
document on each refresh, all at once, and applies each report as it arrives, so the quick sources show first. The Roslyn server also lists
the project-wide source `NonLocal`, which in a large project answers a change long after the rest, and every refresh asks it again.
Passenger pulls the sources of the document alone as the user types and the project-wide source in a pass of its own
(`DiagnosticPull.Own` and `DiagnosticPull.ProjectWide`, in `src/Passenger.Lsp/DiagnosticPull.cs`). A schedule per source would be a
new init-only option or a hook of the profile, so it adds to the surface and breaks nothing.

Done when a profile of a 10k-diagnostic burst decides between incremental delivery and batching, and a profile of a large solution decides
whether the project-wide source needs a pull schedule of its own.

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

### CLIENT-53 - One event for every server refresh request
**P3 · refactor · trigger-gated**

`ILanguageServerClient` raises the refresh requests of a server through separate mechanisms: `SemanticTokensRefreshRequested`,
`DiagnosticRefreshRequested`, and `ServerRefreshRequested` with a `ServerRefreshKind` (inlay hints, code lenses, inline values).
They answer one job, the host asking again for a feature, and the dispatcher, the subscriber sets, the
`LanguageServerFeatureProvider` handlers and the fake clients carry them side by side. Fold the first two into
`ServerRefreshRequested` by adding `SemanticTokens` and `Diagnostics` to `ServerRefreshKind`, and delete the two dedicated events,
which is a breaking change that lands before publication. The change reaches the provider's diagnostics and semantic-token
handlers and their tests, so its trigger is a point where no other change edits them.

Done when `ILanguageServerClient` declares `ServerRefreshRequested` alone for the refresh requests, the provider handles every
feature from it, the public API baseline lists no dedicated refresh event, and the client and provider suites pass.

### CLIENT-54 - Run the disposal budget of the client on its clock
**P3 · tests**

`LanguageServerClientOptions.TimeProvider` carries the clock of the probe, the shutdown and exit waits, the initialize
timeout and the hang report, but the disposal budget of the whole client still runs on a `Stopwatch` and the
`Task.WaitAsync` of `BackgroundTaskObserver`, and the wait for the startup gate is a `SemaphoreSlim` wait with a timeout.
A test of `ClientTeardown` that exhausts the budget therefore waits in real time.

Done when `ClientLifetime`, `ClientTeardown` and `BackgroundTaskObserver` measure the budget on the clock of the options,
the wait for the startup gate is bounded on that clock too, and the budget tests of the client advance a fake clock.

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

### PROVIDER-59 - Confirm what a deleted watch root raises on Linux and macOS
**P4 · verification**

A `FileWatchSupervisor` whose request sets a `RootRetryInterval`, as the provider does from `MissingRootRetryInterval`,
reports a missing root and starts its watcher again when the root reappears. On Linux and macOS a deleted root may raise no `Error` event at all, which would leave a watcher that
looks active and reports nothing. The integration test of a deleted real root ends inconclusive where the platform
raises none, and no Linux or macOS run has shown which case holds.

Two further failures of the native watchers have no handling of their own. On Linux the watches of a user can run out, and the watcher
raises an error that does not say how to raise the limit. Passenger names `fs.inotify.max_user_watches` and the command that raises it
(`src/Passenger.Workspace/FolderWatching.cs`). On macOS the queue of FSEvents drops changes without an error when a few hundred arrive
within a second, and the watcher of .NET passes over it. Passenger takes 256 changes within one second as a burst that may have lost others
and lists the folder again (`src/Passenger.App/Workspace/WatchedTree.cs`). `FileSystemWatcherSet` hands every `Error` of a native watcher to
the supervisor as a watcher failure, which replaces the watcher and reconciles, and nothing detects the silent drop.

Done when a Linux and a macOS run of the `Integration` category shows the test passing, or shows the platform raising
no error and the supervisor then checks the existence of its root itself, and an exhausted inotify limit reaches the owner as a failure
that names the setting and how to raise it, and a burst of changes on macOS that may have lost others triggers a reconciliation.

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

### PROVIDER-71 - Keep the tracked version of a document from wrapping
**P3 · design**

`LanguageServerFeatureProviderOptions.InitialDocumentVersion` accepts every value up to `int.MaxValue`, and each change of a
document adds 1 to its tracked version in `TrackedDocumentState`, so a document that starts near `int.MaxValue` wraps to a
negative version after a few changes. The version fences of the diagnostics and the semantic tokens then reject every payload of
that document. The change either gives the option an upper bound that leaves room for the changes of a session, or makes the
tracked version saturate or fail closed at `int.MaxValue`.

Done when a document that starts at the largest accepted initial version keeps a version that never decreases across more
changes than a session can send, or the option rejects a value that leaves too little room.

### PROVIDER-72 - List a document that is tracked only for a request
**P3 · design**

A request about a file the host has not opened, such as a hover, mirrors that file to the server until its request lease and the
idle trim release it. While it is mirrored, `DiagnosticsSource` treats it as tracked: a published payload takes the tracked path,
and a workspace report for it is skipped, so the file leaves the workspace set although the documents say that only the host
opening a document removes it. The host never opened the file, so it lists the file's diagnostics nowhere. The change decides
tracked by the host's open lease and not by the tracker holding a record, which the tracker has no query for today.

Done when a test sends a request about an unopened file that a workspace report lists, and the file stays in
`GetWorkspaceDiagnostics` until the host opens it.

### PROVIDER-73 - Return a closed document to the workspace set without waiting for the next answer
**P3 · design**

A document that the host opens leaves the workspace set with its result id, and the workspace pull sends no id for it from then on.
When the host closes the document, it returns with the next answer of the pull, which a server that holds the request open sends
when something changes in the workspace. A server that does not treat the close as a change keeps the document out of the list until
the next change elsewhere. The change restarts the pull when a document that the workspace pull listed is closed, so the request
that goes out carries no id for it and the server answers with a full report at once.

Done when a test closes a document that an earlier pull listed, with a server that holds the request open, and the document is listed
again without any other change.

### PROVIDER-74 - Keep the label of a server request and its typed method in step
**P3 · design**

Each of the `ServerRequest.Create` calls of the provider names an `LspMethodNames` constant for the log lines of the runner, beside the
typed method of `LanguageServerClientExtensions` that already sends that constant. A pair that drifts, such as a copy of a provider with the
wrong constant, labels the log lines of the runner wrongly and breaks nothing else. The typed methods are named `Request{Name}Async` for the
constant they send, so a guard can read each call and the body of its method and fail on a pair that differs, or the label can come from the
method name.

Done when a copy of a provider with the wrong constant fails a test, and a call site names its method once.

## Nickelony.Lsp.Lua

## Nickelony.Lsp.Roslyn

### ROSLYN-3 - Roslyn project contexts for a multi-targeted file
**P3 · feature**

A file of a project with several target frameworks belongs to one project for each target, and the Roslyn server answers a request for it
under the context that it picked. The server lists the contexts with the request `textDocument/_vs_getProjectContexts`, and a client names
the chosen one in the `_vs_projectContext` member of the document identifier of every later request. The profile sends neither, so a host
cannot show which target a file is analyzed under or switch it. Passenger does both (`ProjectContextsAsync` in
`src/Passenger.Lsp/RoslynSession.cs`, and the switcher in `src/Passenger.App/MainWindow.TargetFramework.cs`). The list could go out through
`LanguageServerFeatureProvider.SendDocumentRequestAsync` with a typed wrapper in the Roslyn package. Carrying the chosen context needs a
seam in the provider, because `TextDocumentIdentifier` holds the URI only and the pipeline builds the identifier of each request; a hook of
the profile that adds members to the identifier would be additive.

Done when a document of a multi-targeted project lists its contexts, a chosen context reaches the hover, completion and diagnostic requests of
that document, and the Roslyn guide states how a host switches it, checked by a live test against a server.

### ROSLYN-34 - Put the caret inside the documentation skeleton
**P3 · feature**

The Roslyn server writes the documentation comment skeleton after `///` as a snippet and marks the inside of `<summary>` with `$0`.
`RoslynOnTypeFormattingProvider` writes the text without its tab stops, because the `Lsp` packages reach no snippet expander and the
on-type formatting contract answers plain edits, so the caret stays where the apply step leaves it, not inside the summary as in Visual
Studio Code. An on-type answer that carries the snippet flag, applied through the commit path of the completion bindings that expands
snippets and places the caret, would give the editor the tab stops. The contract change is additive: a sibling interface or an optional
member of the answer.

Done when typing `///` above a method in the Roslyn sample leaves the caret inside the summary, and the language features guide states
how a provider answers a snippet edit after a typed character.

### ROSLYN-35 - Razor files through the Roslyn server, with their HTML on an HTML server
**P3 · feature**

The Roslyn server hosts Razor when it starts with Razor's extension, as the C# extension of Visual Studio Code starts it. Razor then answers
the C# and the components of a `.razor` or `.cshtml` file, and leaves the markup to the client: it sends each open file's HTML with the C#
blanked out (`razor/updateHtml`), so offsets stay the file's own, and forwards its HTML questions (completion, completion resolve, hover and
others) for the client to answer. The Roslyn package does neither, so a host shows a Razor file with C# answers only. Passenger keeps each
file's HTML as a virtual document on an HTML language server (`vscode-html-language-server`) and relays each forwarded question to it, which
also answers the CSS of a `<style>` and the JavaScript of a `<script>` (`src/Passenger.Lsp/RazorHtml.cs`, the Razor handlers in
`LanguageServer.cs`, `IsRazor` in `RoslynSession.cs`). Our version would start the server with Razor's extension, send
`razor/documentClosed` on close, and serve Razor's messages by method name with a relay to a second server for the same file.

Done when a Razor sample file shows C# completion inside `@code`, HTML completion in its markup and CSS hover inside a `<style>`, and a host
without an HTML server keeps Razor's own answers, checked by a live test against a server.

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
without `contents`. The server capabilities that the client reads are internal to `Nickelony.Lsp.Client`, so the
server package models the initialize result that it writes.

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

### CORE-36 - Match a CRLF line break as one unit in a find regular expression
**P3 · design**

A find regular expression runs over the text as it is stored, so on CRLF text `\n` matches the LF of a line break
alone, and `.` and a class such as `\s` match its CR. A match can then start or end between the CR and the LF, and a
replacement leaves a lone CR or LF: replacing `\n` with a space turns `a\r\nb` into `a\r b`. The anchoring `$` of
`FindReplaceOperations.BuildPattern` and of the search of `Nickelony.Toolkit.FileSearch` already skips that position.

Done when both regular-expression builders keep a match from starting or ending between a CR and an LF and let `\n`
match a whole CRLF, with the cases added to the shared table of `TestLineAnchors` and a test in the find controller
and in the search of a folder.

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

### WS-71 - Local history of every saved and outside-changed version of a file
**P4 · feature · trigger-gated**

No package keeps an earlier version of a file once a save or a write from outside replaces it: the document store holds the current text of
an open document, `Toolkit.AtomicFiles` replaces a file in place, and an undo stack ends with its document. A local history keeps each
version that a save, an outside change, a delete or a move replaced. The text of a version is stored once by its hash, so equal
versions share it. The history is pruned by days of activity, where a pause of twelve hours counts for nothing and so a holiday keeps what
came before it, and by a size. It is safe for two processes that keep the history of one folder, which append to one change log and write a
blob once. Passenger's `LocalHistory` is the worked example (`src/Passenger.App/History/LocalHistory.cs`): compressed blobs under the state of
the folder, one line per event in a change log, and labels for the events of a test run or a checkout. The state folder would come from
`Toolkit.WorkspaceState`, and the writes from `Toolkit.AtomicFiles`.

Done when a saved file and an outside-changed file each leave a version that a host can list and read back, two processes on one folder keep
one history without a lost or a repeated line, and a pruned history keeps the days of activity that its options name.

### EDITOR-214 - Text transforms and camel-hump word movement
**P3 · feature**

`LineEditPlanner` plans the line commands (`DuplicateUp`, `DuplicateDown`, `MoveUp`, `MoveDown`, `Join`, `Delete`), and the remarks of
`LineEditKind` already expect more, such as sorting lines. No editor feature transforms the selected text: sort the lines ascending or
descending, reverse them, remove duplicate lines, trim trailing whitespace, convert to upper case, lower case, title case, camelCase,
snake_case or kebab-case, and swap two characters or two words, which Sublime Text, Rider, Visual Studio Code and Notepad++ offer. Each
transform is an engine-free planner in `Nickelony.CodeKit.Editor` that returns `TextEdit` values over a selection, so both bindings and the
agent commands share it. The case conversions split an identifier at hump and separator boundaries with the one rule that the word movement
uses. Movement by hump (`fooBarBaz` stops after `foo` and after `Bar`) is separate from the Ctrl+Left and Ctrl+Right of the engine, because
`IdentifierOperations` knows the characters of an identifier but not its hump boundaries. A caret handler per engine moves, extends the
selection and deletes by hump when the host enables it.

Done when each transform has a planner with tests over empty, single-line, multi-line and CRLF selections, a command per transform runs in
both bindings as one undo step, and the hump movement stops at the boundaries of `fooBarBaz`, `FOO_BAR` and `HTMLParser` in both bindings.

### EDITOR-215 - Highlight invisible and confusable characters
**P3 · feature**

Nothing in the repository looks for characters that make source read differently from how it compiles: bidirectional control characters
(U+202A to U+202E and U+2066 to U+2069, the characters of the "Trojan Source" attack), zero-width and other invisible characters (U+200B,
U+200C, U+200D, U+2060, and U+FEFF inside a line), a no-break space where a space was meant, and letters of another script that look like Latin
ones. Visual Studio Code, GitHub and Rider draw them as a visible box and name them in a hover. A scanner in `Nickelony.CodeKit.Editor` returns
the ranges of a text with their kind, as `CommentOperations.EnumerateComments` returns comment spans, and a renderer per engine draws a box or
a replacement glyph over each range, with a hover that names the code point. Options enable each kind on its own and can leave out comments or
strings. Confusable detection needs a table from letters to the Latin letters they imitate, which the package carries as data from the Unicode
confusables list.

Done when a file with one character of each kind shows a marker and a hover in both bindings, the scanner has tests for each kind and for text
with none, and a host option turns a kind off.

### EDITOR-216 - List the TODO, FIXME and HACK comments of a workspace
**P4 · feature**

Visual Studio's Task List, the TODO tool window of Rider and the Todo Tree extension of Visual Studio Code list the comments that carry a marker
word. The pieces exist and nothing joins them: `CommentOperations.EnumerateComments` finds the comment spans of a text for a `CommentSyntax`,
`FileSearchOperations` walks the files of a folder and reads the unsaved text of open documents in place of the disk, and `ProblemTracker`
groups entries by source, project and file with counts and keeps them on their text through edits. A scanner takes a marker table (word,
severity, and whether a colon or an author is required) and a `CommentSyntax` per file extension, and reports a marker only inside a comment, so
a `TODO` in a string is no marker. A source feeds the entries to `ProblemTracker` under a `Source` of their own, so the problems list shows or
hides them as a group. An open document is scanned again when it changes, and a closed file when the file watcher reports it.

Done when the sample lists the markers of its workspace beside its problems, a `TODO` inside a string does not appear, an edit moves or removes
its entry, and hiding the source removes the group.

### EDITOR-217 - Jump to the previous and next change inside an editor
**P4 · feature**

`DiffPanel.GoToNextChange` and `GoToPreviousChange` move the caret between hunks, and `MergePanel.GoToNextConflict` between conflicts, but in a
plain editor nothing moves between changes. `UnsavedChangesTracker` marks the lines inserted or modified against a saved text for the
`ChangeMarkerMargin` and the overview ruler, and `BookmarkTracker` answers `GetNextBookmarkLine`; no member finds the next marked line of an
`ILineStatusSource`. An engine-free helper over `GetMarkedLineNumbers()` (sorted ascending) returns the first line of the next or previous run
of marked lines, with an option to wrap, and a caret command per engine uses it, so it works for the unsaved changes and for any other line
status source.

Done when the sample moves the caret to the next and the previous changed line of an edited document in both bindings, wraps when the option
is on, and does nothing in a document with no change.

### EDITOR-218 - A named output channel model
**P4 · feature**

`OutputLinkScanner` turns the lines of output into links, and the Output tab of the sample keeps the end of its text and is fed by
`SampleOutputLogger`, which is an `ILogger`. No library type models several named channels, as the Output panel of Visual Studio Code does for
a language server, a task and the host itself. An `OutputChannel` has a name, a bounded buffer (by lines and by characters), a level on each
line, a thread-safe append, and a `Changed` event with the appended range; an `OutputChannels` registry creates or finds a channel by name and
lists them. An `ILogger` provider writes into a channel, and a language server's standard error and trace lines go to a channel named after the
server. A lookless output panel per engine has a channel selector, a level filter, a follow-the-end toggle that pauses when the person scrolls
up, a clear command, and links through the scanner.

Done when the sample shows a channel for the host and one for each language server session, a level filter hides the lines below it, the
follow toggle pauses on a scroll up and resumes at the end, and a channel never holds more than its bound.

### WS-72 - Compare a document with its saved text, the clipboard or a file, and compare two folders
**P4 · feature**

`DiffPanel` shows two texts and takes the original as text the host sets, and `UnsavedChangesTracker` follows an `ISavedTextSource` for the
gutter marks. The sample's `file.compareWithSaved` command opens a dialog of its own, so the choice of what a document is compared with is host
code, and no library type names a comparison source. A source has a label and an asynchronous read of its text, with cases for the saved text
of a document, the clipboard text, a file the host chooses and a revision text the host supplies. A command that takes a source opens the diff
panel in a tab or a window with both sides labeled. A folder comparison model pairs the files of two roots by relative path through
`FileTreeWalker`, with its ignore filters, classifies each pair as identical, different, left only or right only (size and time first, then the
content through `LineDiffer`), reports progress and cancels, and a `TreeList` shows the result and opens the diff of a pair.

Done when the sample compares a document with its saved text, the clipboard and another file through one command in both bindings, each side
carries its label, and two folders with a changed, an added and a removed file list those pairs and open the diff of the changed one.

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

### EDITOR-162 - Let a long row of an inline review block scroll into view
**P4 · feature · trigger-gated**

`ReviewBlockGenerator` draws the rows of a block in a zero-width canvas, so the block adds no width to the line it stands on and
the text of that line does not move. A removed or proposed line that is wider than the viewport therefore adds nothing to the
horizontal scroll extent, and the part beyond the viewport stays out of reach unless another line of the document scrolls the
editor that far. The extent follows the width of the visual line, so a wider tint cannot reach it. The shapes are to wrap a long
row over several row heights, or to give the line a width that the block alone accounts for.

Done when a row that is wider than the viewport has its whole text reachable, covered by a test on both engines.

### EDITOR-163 - Rescan the brackets of an edit without reading the whole document
**P3 · perf · measurement-gated**

`BracketPairColorizer` copies `TextDocument.Text` and runs `BracketOperations.Scan` over all of it on each edit while pair
coloring or match highlighting is on. `BracketScanBenchmarks` puts one scan at 2.4 ms and 513 KB for 197,000 characters and at
11.9 ms and 2,049 KB for a megabyte, on the UI thread. The colorizer's `MaxTextLength` default of 200,000 bounds that cost; a
host that raises it pays it per keystroke. The shape is to keep the token list with a checkpoint at the start of some lines
whose scanner state is plain code (the state needs the open-bracket stack), rescan from the checkpoint before the first
changed offset, and stop where the new state equals the old one at the same line, shifting the later tokens by the edit's
length difference. `CommentScanner` is a `ref struct` over one span, so the checkpoint needs its state exposed.

Done when an edit in the middle of a megabyte document costs time in proportion to the edited lines plus the later tokens'
shift, covered by a test that compares the incremental tokens with `BracketOperations.Scan` after random edits, and
`MaxTextLength` can rise without a per-keystroke cost that grows with the document.

### EDITOR-206 - Record the jumps of the definition navigation in the navigation history
**P2 · feature**

`CodeEditorDefinitionExtensions` and `TextAreaNavigationExtensions.AttachPointerNavigation` move the caret to a definition, a type
definition, a declaration or an implementation, or hands the location in another document to the host's callback, and no path tells
a `NavigationHistory`. A host records the jump itself, as `SampleNavigation` does: it calls `NavigationHistory.BeginJump` with the
place the caret leaves before it navigates and completes the step once the caret moved or the callback reported that it showed the
document. The shape is an optional history and origin on each entry point, so a host that passes the history once gets every jump,
and a request that finds no location leaves the history as it was.

Done when each go-to entry point and the pointer navigation of both bindings completes a jump step through an optional history,
and a test on both engines pins the recorded jump and the unchanged history for a request with no location.

### EDITOR-196 - Take the pointer and typed-text factories over the editor contract
**P3 · design**

`CodeEditor` carries the text, the caret, the selection, the scroll, the events of those and the edit target, so the factories
that read only those take it. The factories that read the pointer or the typed text still take the engine control, because
the contract has no event for either: `HoverControllerFactory`, `CompletionControllerFactory`, `SignatureHelpControllerFactory`,
`DocumentLinkControllerFactory`, `FormattingServiceExtensions.AttachOnTypeFormatting`,
`TextAreaNavigationExtensions.AttachPointerNavigation` and `AutoClosingService`. The shape is a neutral pointer event (the
offset under the pointer, the modifiers and the button) and a typed-text event as virtual members of `CodeEditor` with default
implementations, so a derived class written before them still compiles, and the engine mapping of a point to an offset stays in
the adapter. Each controller factory then moves to `Nickelony.CodeKit.LanguageFeatures.Controllers`, and the factory of each
binding goes.

Done when each factory listed takes a `CodeEditor` and lives in an engine-free package, the observation of a typed character and
the pointer-to-offset mapping exist once in the adapter of each binding, and the shared binding tests reach the factories through
`GetCodeEditor()`.

### EDITOR-208 - Build the inline widget host
**P3 · feature**

No control can sit between the lines of an editor and take input. `ReviewBlockGenerator` (the rows of a pending change) and `CodeLensGenerator`
each reserve space with a `VisualLineElementGenerator` whose `InlineObjectElement` holds a canvas taller than its line and sets a baseline
offset, so the rows draw above or below the text of the line they belong to. Each fixes its height when it builds the element, neither is built
to hold a control that takes the keyboard or changes its height, and the reservation is written twice. Visual Studio Code calls the general
form a view zone, and peek and an inline prompt for a model are built on it.

The host has an engine-free zone model and a host per engine. The model, in `Nickelony.CodeKit.Editor`, holds the zones: an anchor on a document
line that follows edits (as `CodeLensGenerator` anchors its lenses with a `TextSegmentCollection`), above or below the line, a fixed height or a
request to size to the content, and a `Changed` event. The host of each engine places the control of a zone in the text view, reserves its
height in the visual line, keeps it in place through scrolling, wrapping and edits above it, and hands the keyboard between the control and the
caret: a key moves into the zone and Escape returns to the line. The height reservation and the scroll are measured on each engine before the
model is fixed, because the view takes the height of a visual line from its content when it lays the line out, so a zone that grows has to make
the view lay its line out again. Peek (EDITOR-210) and the inline prompt of EDITOR-221 are the first consumers, and the work decides whether
`ReviewBlockGenerator` and `CodeLensGenerator` move onto the host or stay.

Done when the sample opens a zone that holds a text box below a line in both bindings, the zone keeps its line through edits above it, scrolls
with it and grows when its content grows, a key moves the keyboard into the zone and Escape returns it to the line, the zone adds no line to
the document, and the guide states whether the two generators moved onto the host.

### EDITOR-209 - Preview a workspace edit before it applies
**P3 · feature**

A rename, a code action or a file move returns a `WorkspaceEdit`, and `WorkspaceEditApplier` applies it whole or not at all, with no view that
shows a person what it would change first. `ChangeReviewPanel` is the nearest view, but it reviews whole-document proposals (a `ChangeProposal`
carries the complete new text of a document) as hunks in a flat list, so it shows neither a created, renamed or deleted file nor the edits as
the server grouped them. A preview view shows the edit as a tree of files (a `TreeList`) with the edits of each file beneath it, groups the
edits under the label of their change annotation, puts a check box on each file and each edit, and shows the selected file in a `DiffPanel`
with the checked edits applied. Apply builds a `WorkspaceEdit` from what stayed checked and applies it through `WorkspaceEditApplier`, so its
undo and its failure reporting are those of any other workspace edit.

The view reads change annotations (a label, a description and `needsConfirmation`). The protocol layer parses them into
`WorkspaceEditChangeAnnotationPayload`, and the edit model has to keep them on each edit, with a host hook that decides whether an edit that
needs confirmation applies. The preview is the surface that hook shows: an edit that needs confirmation opens it, and an edit that does not
applies at once. The control is lookless per engine, over the tree list and the diff panel that exist.

Done when a rename of the sample that changes several files opens the preview in both bindings, unchecking an edit or a file leaves its text
unchanged after Apply while the rest applies, a created or renamed file shows as a row, and Cancel changes nothing.

### EDITOR-212 - Import a Visual Studio Code color theme
**P3 · feature**

A host builds each theme by hand: `TextMateTokenTheme` takes its rules in code (scope, foreground, font style), and the sample derives its editor
colors, popup colors and Markdown colors from one palette record (`SampleTheme`). No code reads a theme file, so a host cannot offer the themes
people already have. A Visual Studio Code theme is one JSON file with comments (JSONC), an optional `include` of a base theme, and the maps
`colors` (workbench and editor keys such as `editor.background`, `editorLineNumber.foreground` and `editor.selectionBackground`), `tokenColors`
(TextMate scope selectors with `foreground` and `fontStyle`) and `semanticTokenColors` (token types and modifiers). A loader in a new neutral
package, `Nickelony.CodeKit.Themes`, reads the file, resolves the include, and returns a `TextMateTokenTheme` for the token colors, a style
set for the semantic tokens that a host gives its `ISemanticTokenStyleResolver`, and the editor colors mapped onto the theme resource keys of
the editor surfaces, so `ThemeCatalog<TTheme>` lists imported themes beside built-in ones. A key with no counterpart is ignored and logged once
for the file, and a malformed file fails with the position of the error. The mapping of `colors` needs the keys that the restyle of the editor
surfaces defines, so the work follows that restyle.

Done when a dark and a light theme file load in the sample and restyle the text, the selection, the line numbers, the semantic tokens and the
popups in both bindings, and a theme with an `include` resolves the base theme first.

### EDITOR-219 - A color picker popup for document colors
**P4 · feature**

`DocumentColorGenerator` draws a swatch beside each color that a provider lists, and a click raises `ColorActivated` with the `DocumentColor`.
`IColorPresentationProvider` turns a color back into text, and the sample answers the click with a quick pick of the presentations
(`ColorPresentationQuickPickProvider`), so no ready surface lets a person choose a color. A lookless popup per engine anchors to the swatch and
holds a saturation and value square, hue and alpha sliders, a hex field, and the list of presentations that the provider returns for the
chosen color. Each change replaces the text of the color range in one undo group, and Escape restores the text the popup opened on. The
color-space conversions are engine-free, beside `RgbaColor`.

Done when a click on a swatch in the sample opens the popup in both bindings, a drag changes the text of the color live, one undo reverts the
whole session, and Escape restores the original text.

### EDITOR-220 - A grouped-locations results control with next and previous result
**P3 · feature**

References, search results, workspace symbols and problems each have a model (`ReferenceLocation`, `FileSearchResult`, `ProblemTracker` with its
groups), and the sample draws each in a panel of its own (`SamplePanels`, `SampleReferenceSearch`). No library control shows grouped locations,
and the only next and previous navigation is `DiffPanel.GoToNextChange` and the sample's `GoToNextProblem`. A neutral model holds the groups and
entries (document URI, range, preview text with the match span, a group key and a count) that any of those sources produces, and a result
cursor with `MoveNext` and `MovePrevious` that wraps, names the current entry and raises `Changed`, so the control and the commands that step
through results share one position. A lookless control per engine over `TreeList` shows the file groups with counts, the preview with the match
highlighted, and opens a location on Enter or a click.

Done when the sample shows its references and its search results in the control in both bindings, next and previous result move through the
entries across files and wrap, and the current entry stays when the list refreshes with the same location.

### EDITOR-221 - A prompt composer and an inline chat prompt
**P3 · feature**

`ChatTranscript` and `ChatTranscriptView` show a conversation, with streamed Markdown, tool calls and code blocks, and a `ChangeProposal` with
`InlineReviewPresenter` shows a proposed change inside the editor with accept and reject, but nothing takes the prompt. A composer model
holds the text, the attachments (a file, the selection, the diagnostics of a document, a symbol), `@` mentions that providers resolve (files,
workspace symbols, open documents), slash commands from a list the host registers, the history of earlier prompts, and `Submitted` and
`Canceled` events. The package calls no model, and the host answers a submit by appending to the transcript. A lookless composer control per
engine puts a text editor under the transcript and opens the completion popup for `@` and `/`. The inline form anchors the same composer in an
inline widget (EDITOR-208) over the selection, and the host's answer arrives as a `ChangeProposal` that the inline review accepts or rejects.

Done when the sample submits a prompt with an attachment and a slash command from the composer under the transcript, an inline prompt over a
selection shows a returned change in the inline review, and neither path calls a model from the library.

## Nickelony.CodeKit.LanguageFeatures and Nickelony.CodeKit.LanguageFeatures.Controllers

### EDITOR-207 - Offer the choices of a snippet placeholder
**P3 · feature**

A choice placeholder (`${1|one,two,three|}`) inserts its first choice, and the snippet session offers no list of the
others, because `SnippetPlaceholder.Choices` reaches no popup. Visual Studio Code opens a completion list of the
choices when Tab lands on the stop, and the pick replaces the stop's text and its mirrors. The completion popup of
the bindings could list them, so the work follows the lookless restyle of that popup.

Done when Tab onto a choice stop in the sample lists its choices in both bindings, a pick replaces the stop and its
mirrors in one undo step, and Escape keeps the first choice.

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

### INTEL-52 - The remaining language features of LSP 3.17
**P4 · feature · trigger-gated**

`textDocument/moniker` and the `notebookDocument/*` synchronization have no
host that asks for them. Each takes the additive form of the entries above. Add one when a host or an adopted server needs
it.

### INTEL-53 - Name the document version that a pushed diagnostics set was computed for
**P3 · correctness**

`DiagnosticsController` shows a pushed set and raises `Changed`, but neither it nor `IDiagnosticsSource` says which text the producer
analyzed. The sample stamps `editor.getDiagnostics` with the version of its document store at the moment of the delivery, so a set that a
server computed for the text before an edit, delivered after the host applied the edit and before the provider mirrored it to the server,
is stamped with the version of the edit and reads as its answer. `DiagnosticsSource` already drops a payload whose `version` is older than
the mirrored one, which leaves only that window. Thread the producer's version through `DiagnosticsUpdatedEventArgs`,
`DiagnosticsController.Current` and the version a pull read, as additive members, and stamp the answer with it; until then the stamp can run
ahead of the text a set describes by the edits that the provider has not mirrored yet.

### INTEL-54 - Refresh an open code-action menu in place
**P4 Â· feature**

With `RefreshesOpenMenu`, a newer set of actions closes the open menu and opens a new one at the same anchor. The close of the
menu returns the keyboard focus to the element that had it before the menu opened, the new menu then takes it, and the new menu
starts on its first item whichever action the user had highlighted.

Replace the items of the open `ContextMenu` instead, so the focus never leaves the menu and the highlighted action stays when the
refreshed set still holds an action of the same title. A WPF context menu focuses the first item only as it opens, and an Avalonia
one does after its popup shows, so the replacement has to give a focused item back explicitly in each engine.

Done when a refresh moves no keyboard focus to the editor, keeps the highlighted action by title, and a test on each engine covers both.

### EDITOR-210 - Peek a definition, references or implementations in place
**P3 · feature**

Go to definition, declaration and implementation leave the place of the caret: `CodeEditorDefinitionExtensions` moves the caret, or hands a location
in another document to the host's callback, and a host shows the references that `IReferenceProvider` returns in a panel of its own. No view
shows a target without leaving. A peek opens an inline widget (EDITOR-208) below the line with the locations of the request as a list and
the text of the selected location beside it, in an editor that is a view of that document through the view coordinator, as the second editor of a split group is, so an
edit made inside the peek is an edit of the document and the language features of the document follow it. Enter or a double click promotes the
location to a tab, and Escape closes the peek and returns the caret to the line. An engine-free peek session in
`Nickelony.CodeKit.LanguageFeatures.Controllers` holds the request, the locations and the selected one, and the controller factories of both
bindings open it for a definition, a reference or an implementation.

Done when a peek of a definition and a peek of the references of the sample open in both bindings, an edit in the peek changes the document and
its other views, Enter promotes the location to a tab, and Escape closes the peek with the caret where it was.

### EDITOR-211 - Announce editor events to a screen reader and cue them by sound
**P3 · feature**

The rows of the tree list, the message box overlay and the Markdown links have automation peers, but nothing announces what the editor features
do. A completion list that opens, the item the selection moves to, a diagnostic under the caret, a code action that becomes available and a
search match ("3 of 12") change the screen and say nothing, because no seam carries a spoken message. Visual Studio Code and Visual Studio
announce these and play audio cues, such as a tone for an error on the caret line and a chime for a finished task. `MessageBoxPresenter` plays a
system sound on WPF; the editor features play none. The names and roles of the popups themselves are a separate change of the popups, and this
entry is the announcer and the cues.

A small engine-free seam, `IAnnouncer.Announce(message, priority)`, lives in a Toolkit leaf that an application with no editor uses for its own
status messages. A second seam, `IAudioCue`, plays named cues (error on the line, warning, folded region, task finished) that the host enables or
disables. Each engine implements the announcer: WPF raises a UI Automation notification through the window's peer
(`AutomationPeer.RaiseNotificationEvent`), and Avalonia uses a live region, which is checked against a real screen reader on Windows before it
ships. The controllers take an optional announcer and report their events through it, so a host with none sees no change.

Done when, with Narrator on Windows, the opening of the completion list, its selection, a diagnostic at the caret, the availability of a code
action and a find match are spoken in both samples, each cue plays only while enabled, and a host with no announcer sees no change.

### EDITOR-213 - Offer the quick fixes of a diagnostic in its hover
**P3 · feature**

The hover over a diagnostic shows its message: `HoverPresenter` takes the hover and the diagnostic under the pointer and a host callback that
builds the content. The code actions of that diagnostic are offered by the code action margin and menu, so a person who reads the message
reaches its fix only by moving the caret there. Visual Studio Code, Visual Studio and Rider put a "Quick Fix..." link in the hover. A
`CodeActionRequest` already carries the diagnostics as context and a kind filter, so the hover can ask the code action provider for the
`quickfix` actions of the diagnostic's range, show the title of the preferred action and a link that opens the code action menu at the
diagnostic, and apply an action through the path the menu uses. The request runs after the hover is shown and fills in the link when it
answers, so the hover never waits for the server.

Done when hovering an unused `using` in the sample shows the message and a quick fix link, the link opens the code action menu for that
diagnostic and applying an action changes the text, and a diagnostic with no fix shows no link.

### EDITOR-222 - Next-edit suggestions beyond the caret
**P4 · feature**

Inline completion shows ghost text at the caret: an `InlineCompletionItem` holds one text and one replacement range, and the controller
steps through the items with `ShowNext` and `ShowPrevious` and accepts a word at a time with `AcceptNextWord`. It has no way to suggest an edit
away from the caret, such as the second place a rename or a changed signature needs. Visual Studio Code and Visual Studio offer that as a
next-edit suggestion: an arrow in the margin and a diff preview of the edit, Tab jumps to it and Tab again accepts it. A provider seam returns
a list of `TextEdit` values with the line to jump to, a presenter shows the edit as struck text and ghost text at its place (with the
inline widget of EDITOR-208 for a large edit), and the controller owns the jump, the accept and the dismiss, so a host with a model backs the
provider and a host without one sees no change.

Done when a provider of the sample suggests an edit two lines below the caret in both bindings, Tab jumps to it, a second Tab applies it in one
undo step, and typing elsewhere dismisses the suggestion.

### EDITOR-223 - Spell checking of comments and strings
**P3 · feature**

The repository has no spell checking. The seams for it exist: `IDiagnosticsProvider` returns diagnostics for a document snapshot,
`ICodeActionProvider` offers fixes for a range, and `CommentOperations.EnumerateComments` returns the comment spans of a text for a
`CommentSyntax`. A new package, `Nickelony.CodeKit.SpellChecking`, holds an `ISpellChecker` seam (`IsCorrect(word, culture)` and
`Suggest(word, culture, limit)`), a word splitter that cuts at hump and separator boundaries and skips URLs, numbers, hexadecimal literals and
words under a minimum length, a diagnostics provider that checks comments and string literals (identifiers only by option) at information
severity under the source `spell`, and a code action provider that offers the suggestions, "Add to dictionary" and "Ignore". The package ships
no dictionary: the host passes a checker over a Hunspell dictionary or the Windows spell checking service, and a user dictionary goes through a
store the host supplies. The scan of string literals needs a public string-literal scan beside the comment scan, because `StringLiteralScanner`
is internal.

Done when a misspelled word in a comment of the sample shows an information squiggle in both bindings, its code action replaces the word with
a suggestion in one undo step, "Add to dictionary" silences it for the next check, and a host with no checker sees no change.

## Nickelony.Toolkit.QuickPick and Nickelony.Toolkit.QuickPick.Files

### CORE-30 - Bound the score matrix of a very long label
**P3 · perf**

A label of several thousand characters costs a score matrix that grows to `FuzzyMatcher.MaxCellCount` cells,
rented from the shared array pool for each candidate that holds the query as a subsequence. The ranker already
scores each candidate once and sorts only the best candidates, so only such labels remain expensive. A lower matrix
bound or a label length cap in the ranker would limit the cost, and no benchmark in the repository measures a list
of long labels.

Done when a benchmark over long labels decides whether a bound or a cap lands, with the parity suites unchanged.

## Nickelony.Toolkit.Commands and Nickelony.Toolkit.Commands.Mcp

### AGENT-17 - Serve MCP resources and prompts from the agent bridge
**P3 · feature**

`CommandMcpSession` advertises the tools capability only (its `ServerCapabilities` holds `Tools` with `ListChanged` off) and registers a
list-tools and a call-tool handler. The tools `list_commands`, `describe_command`, `run_command` and `query_command` reach everything the
application can do, including what the sample's query commands answer (`editor.getContext`, `editor.getDiagnostics`,
`editor.getDocumentSymbols`, `editor.openDocument`), but a client that attaches context to a conversation by itself can offer none of it, because
none of it is a resource. MCP resources let a client list and read the open documents (a URI each), the diagnostics of a document and its
outline, and subscribe to a change; MCP prompts are named templates with arguments, such as "explain the selection", that a client shows as
slash commands. `CommandMcpServerOptions` takes an optional resource source and an optional prompt source, and the bridge advertises each
capability only while its source is set. `Nickelony.CodeKit.Editor.Commands` can supply the editor resources, because the Toolkit part must not
reference CodeKit. A resource read reaches only what the host exposes, as `query_command` reaches only the commands a rule of the host exposes.
A change in the list of resources or prompts raises the list-changed notice of that capability. The tools capability needs none, because a
command is a row of `list_commands` and not a tool, so a catalog that changes changes no tool list.

Done when an MCP client lists and reads the open documents and the diagnostics of the sample as resources, receives an updated notice when a
subscribed document changes, lists the prompts and gets one with its arguments, and a bridge with neither source still advertises the tools
capability alone.

### COMMANDS-1 - Record and replay a sequence of commands as a macro
**P3 · feature**

The commands guide names the macro recorder as a consumer of `CommandRunner.Ran`, which is raised once for each run with the
`CommandRunRequest`, a text form that prints and parses back, and the `CommandRunResult`. No type records. A recorder subscribes to `Ran`,
keeps the requests of the runs that completed, and leaves out the commands that a macro must not hold: its own start and stop, the commands of
kind `Interactive`, and the ones a host marks. A macro is a named list of recorded requests. A player runs them in order through `RunAsync`,
stops at the first run that does not complete unless told to go on, repeats a count of times or until a run fails, and reports where it
stopped. A macro saves and loads as one line of the text form for each request, so a host keeps it in its settings. Typed characters raise no
run, so a recording holds typing only once the editor offers a command that inserts text or the recorder reads the text-entered events of the
engine; that choice belongs to the work.

Done when the sample records a few commands, replays them once and ten times, a macro round-trips through its text form, and a failed run stops
the replay and names the command.

## Nickelony.Toolkit.KeyBindings

### KEYS-35 - Add a tier to the dispatcher chain at run time
**P3 · feature**

`KeyBindingDispatcherChain` takes its dispatchers once, in its constructor, so a plugin that wants a chord while
its own state holds, and the host's command on the same chord otherwise, cannot join the chain after it is built.
A tier whose command cannot run lets the stroke fall through, so a tier of the plugin's own catalog gives it the
chord without a conflict. The chain is a sealed class, so `Add` returning a handle that removes the tier is
additive. The order of a plugin tier against the host's tiers needs one stated rule, such as host tiers first.

Done when a tier added at run time takes a chord whose host tier cannot run, its removal restores the host's
command, and the guide states the order rule.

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

## Nickelony.Toolkit.AtomicFiles

### ATOMIC-2 - Stage the content under the access control of the destination on Windows
**P3 · platform**

On Windows the writer stages the content in a file that takes the access control of its directory, and `File.Replace`
merges the access control of the old file into it only at the publish. A destination whose access control removes
an entry that the directory grants therefore has its new content readable through that entry from the first byte
staged until the publish, and with `ignoreMetadataErrors` a merge that fails publishes the file that way. The
guide states the second half and not the staging window. A Unix-like system creates the staged file with the mode of
the destination, so the window exists on Windows only.

Done when a test on Windows shows that the staged file carries the security descriptor of the destination before
the first byte is written, or the guide states the window and the host action that closes it.

## Nickelony.Toolkit.Subprocess

### PROC-9 - Confirm the child guard of Linux and macOS
**P2 · platform**

No Linux or macOS run has executed the watchdog of `PlatformChildProcessGuard.WithWatchdog`. Its script ran
only under the POSIX shell of Git for Windows, where the start time of the child is read from `/proc/<pid>/stat`,
compared before every check, and the signals of a terminal and a process group are ignored. The start time field of
`/proc/<pid>/stat` on Linux, the `ps -o lstart=` output on macOS, whose resolution is a second, the signals that the
host and the watchdog receive together under `kill -- -<pgid>`, and the kill of the tree on a system whose `pgrep`
lists the children, are written against the documented behavior of those systems.

Done when the `PosixChildProcessGuardTests` pass on the Linux leg and on macOS, and a drive on each shows the
start time of one process stable across lookups, the watchdog alive after a hang-up, interrupt, terminate and quit
signal to its group, and the child ended after the host is killed. The tests that need a Linux or macOS system are the
ones with an `OSCondition` for them.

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

## Nickelony.Toolkit.TextFiles

### UTF-17 - Read and write UTF-32 text files
**P4 · feature**

`TextFileCodec.Decode` fails with a `DecoderFallbackException` on a UTF-32 byte-order mark, and `TextEncoding` rejects the UTF-32 and UTF-7 code
pages, so a UTF-32 file never opens as text. The failure is safe, because the bytes are never read as another encoding, but a host with
such a file has no way to read it. Accepting UTF-32 adds `TextEncoding` members and breaks nothing, but the mark `FF FE 00 00` is also the
UTF-16 little-endian mark followed by U+0000, which the codec rejects today, so the change decides that ambiguity and states it. Passenger reads UTF-32 by its mark only and never as a candidate for a file without one
(`src/Passenger.Text/FileEncoding.cs`).

Done when a UTF-32 file with a mark in either byte order decodes and writes back byte for byte, a file without a mark never decodes as
UTF-32, and the codec documents which reading a UTF-16 mark followed by U+0000 gets.

### UTF-18 - Detect the encoding of a file without a byte-order mark from its bytes
**P4 · feature**

`TextFileCodec.Decode` takes the encoding from a byte-order mark, and for a file without one it tries an ordered list of candidates, so the
first candidate that decodes wins. A single-byte code page decodes nearly every byte string, so a Windows-1251 file read with Windows-1252 listed first
decodes without an error and shows the wrong letters: the order of the list decides, not the bytes. The package carries no detector. A detector
scores the candidates from the bytes: a valid UTF-8 sequence of several bytes is strong evidence for UTF-8, the double-byte structure of a CJK
code page is checked for validity, and a single-byte code page is scored from letter and pair frequencies of its languages, in the manner of
Mozilla's universalchardet or ICU. It returns the candidates ranked with a confidence, the codec takes its candidate order from it, and the
options name the code pages the host allows and the confidence below which the host's fallback applies. The strict decode stays the default
when no detector is given.

Done when sample files without a mark in Windows-1251, Windows-1252, Shift-JIS and GBK each decode as their own encoding from a candidate list
that holds all four, an ambiguous short text reports a low confidence, and a call with no detector behaves as it does now.

## Nickelony.Toolkit.TreeList, Nickelony.Toolkit.TreeList.Files and the window packages

### TREELIST-7 - Confirm the file explorer on Linux and macOS
**P2 · platform**

No Linux or macOS run has executed the file explorer. The name rules of `FileNamePolicy` for Linux and macOS, the watcher echo on
inotify and FSEvents, the drag out of the tree to the file manager and the drop of files into it from the file manager, and the cut
flag that `TreeListFileClipboard` writes and reads for the GNOME and KDE file managers, are written against the documented behavior of
those systems and exercised on a Windows disk only. The same holds for the reads of the pointer that the drag preview uses, `CGEventGetLocation`
on macOS and `XQueryPointer` under X11, and for the preview that native Wayland draws inside the window of the list.

Done when the Files tests pass on the Linux leg, and a drive of the Avalonia sample on Linux and on macOS shows the drags within
the tree, between two trees, from the file manager and to it, and a cut, copy and paste between the tree and the file manager, and
shows the drag preview following the pointer outside the window on macOS and under X11 and inside the window on native Wayland.

The explorer watches its folders through `FileTreeSource`, which reloads everything and starts a new watcher after a native error and raises
`WatcherFailed`. Two failures of the native watchers need a check there too, as PROVIDER-59 describes. A Linux user whose inotify watches
are used up gets a watcher error that does not say how to raise the limit. On macOS the FSEvents queue drops changes without an error when
a few hundred arrive within a second, so the tree stays stale and nothing detects it. Passenger names `fs.inotify.max_user_watches` and the
command that raises it (`src/Passenger.Workspace/FolderWatching.cs`), and lists the folders again after 256 changes within one second
(`src/Passenger.App/Workspace/WatchedTree.cs`).

Done when a drive on Linux with the inotify limit set low shows the failure naming the setting, and a drive on macOS that writes a few hundred
files at once shows the tree listing them.

### TREELIST-8 - Follow a move that replaces a file, and copy unsaved text, in the document-store bridge
**P4 · feature**

`DocumentWritableFileTreeFileSystem` re-keys and closes the documents of a move and a delete, but a move that replaces an item is plain
disk work. The document of the moved file stays under its old path with no file, and the document of the replaced file waits for the
reload of a changed file. A copy of a file with an open document reads the disk, so the copy lacks the unsaved text. Close the document
of the replaced item and re-key the moved one, as the resource operations of a language-server edit do, and let a copy take the unsaved
text of its source.

Done when a move that replaces a file leaves one document at the new path and none at the old one, and a copy of a file with unsaved text
holds that text.

### TREELIST-10 - Let a screen reader announce the focused row of the Avalonia list
**P4 · platform**

The Avalonia list keeps the input focus on itself, so UI Automation names the list as the focused element and a screen reader hears of a
row through its selection only. Avalonia 12 names as the focused element the peer of the control that holds the input focus
(`WindowBaseAutomationPeer.GetFocus`), forwards no change of `HasKeyboardFocus` to UI Automation, and gives a peer no member that raises
a focus change, so no peer can offer the focused row. Moving the input focus onto the element of the focused row would, at the cost of a
focus model in which those elements are reused as the list scrolls. Decide that model, or wait for a focus hook in Avalonia.

Done when moving the focus with the arrow keys in the Avalonia sample raises a UI Automation focus change that names the row.

### TREELIST-11 - Compact folders for any tree
**P4 · design**

`FileTreeSource` folds a chain of single-folder rows into one compact row inside the file package. A projection option on the
controller would give any source the same row, such as a namespace chain in a symbol tree. Decide the projection contract, and
move the folding behind it. Additive: a controller option, and the file source keeps its own folding until the projection serves it.

Done when a symbol tree folds a chain of namespaces with no code of its own, and the file tree keeps its rows.

### TREELIST-12 - Confirm the high-contrast look of the tree list on a high-contrast desktop
**P3 · platform**

The WPF list gets its high-contrast look from `Themes/Classic.xaml`, which reads `SystemColors`, and the Avalonia list from a fixed
`HighContrast` palette. Neither was seen under a real high-contrast theme. A selected row of a list without the keyboard focus reads
`ControlColor`, which can equal the window color in a black high-contrast theme and leave the row without a fill, and the outlines of an
error and a warning of the rename box read `WindowText` and `GrayText`. The drop indicator and the drag preview read the keys of
`DragDropResourceKeys`: the WPF `Classic.xaml` gives the line and the outline the `HotTrack` color, the fill a translucent `HotTrack`, the
hint `Highlight` and `HighlightText`, and the preview `Window` and `WindowText` with a frame, and the Avalonia `HighContrast` entries are
fixed colors that follow the same mapping.

Done when a drive of the WPF sample under a high-contrast Windows theme, and of the Avalonia sample under the same theme, shows the
rows, the selection with and without the focus, the focused row, the rename box with an error and a warning, the filter box with no
match, and a drag with its line, highlight, hint and preview, each readable, and the mapping is changed where one is not.

## Nickelony.Toolkit.MessageBox and Nickelony.Toolkit.Theming.Avalonia

### MSGBOX-2 - Let an Avalonia single-view host name the owner of a message box
**P3 · api**

`MessageBoxWindow.ShowAsync` takes a `Window?` owner. An application with a single-view lifetime has no `Window`, so it passes
`null` and the box finds the main view through the lifetime. A host that shows several views, or a browser page with more than
one top level, cannot name the one the overlay belongs to. Take a `TopLevel?` instead of the `Window?` in the Avalonia overloads,
which a `Window` call still satisfies, and let the overlay of an owner that is no window use the same overlay layer.

Done when a single-view test passes a view as the owner and the overlay appears in that view, and this entry is deleted.

### THEMING-1 - Follow a change of the contrast preference while the application runs
**P4 · api**

`ThemeVariantResolver.Resolve` reads the contrast preference once, so a host assigns the variant again by hand when
`PlatformSettings.ColorValuesChanged` is raised. Offer a small helper that subscribes to the event and assigns the resolved variant
to `RequestedThemeVariant`, with the requested variant of the host as its input, so no host repeats the subscription. Additive: a
new method on the resolver or a sibling type.

Done when a headless test raises the event and sees the application take the `HighContrast` variant and leave it, and this entry
is deleted.

## New Toolkit packages without an editor

### NOTIFY-1 - A notification center
**P3 · feature**

The library has a modal `MessageBox`, the one-line status of the sample, and hooks that hand a language server's messages to the host
(`LanguageServerClientHooks.ShowMessage`, `ShowMessageRequest` with its actions, and `Progress`), and no surface that keeps a message after it
shows. A leaf package, `Nickelony.Toolkit.Notifications`, holds a center of notifications: each has a severity, a message, an optional detail,
actions, a source, an optional `OperationHandle` of `Nickelony.Toolkit.Operations` for progress, a de-duplication key and a timeout. The center
raises, updates and dismisses them, keeps a bounded history, has a do-not-disturb state, and remembers "do not show again" by key through a
store the host supplies. Its `Changed` event is marshaled to the UI thread as the operation tracker's is. A lookless control per engine shows a
stack of toasts in the overlay layer of the owner window, as `MessageBoxOverlay` does, and a list of the history. A bridge from the client
hooks to the center raises one notification per server message and one with progress per work-done progress token.

Done when a server message, a message with actions, and a progress notification show in the toast stack of both samples, a repeated message
with one key shows once, a dismissed notification stays in the history, and "do not show again" survives a restart.

### CLIPBOARD-1 - A clipboard history ring with a paste-from-history command
**P4 · feature**

Visual Studio, Rider, Sublime Text and Notepad++ keep the recent copies and list them on a key. The clipboard code of the repository handles
files only (`IFileClipboard`, `FileClipboardService`), and the editors use the copy, cut and paste of the engine. A leaf package,
`Nickelony.Toolkit.ClipboardHistory`, holds a bounded ring of the text the application copied (by count and by total characters), drops an entry
equal to the newest, labels each entry with its source such as a document name, and skips text that the clipboard marks as excluded from history
(on Windows the `ExcludeClipboardContentFromMonitorProcessing` format, which password managers set). It records the copies the application makes
through its own copy and cut commands and listens to no system-wide clipboard. A "Paste from history" command lists the ring in the quick pick
(`Nickelony.Toolkit.QuickPick`) and pastes the chosen entry through the paste path of the editor as one undo step.

Done when copying three selections in the sample lists them newest first on the command, choosing the second pastes it, an equal repeat adds
no entry, and the ring never holds more than its bounds.

### STATUS-1 - A status item model and a lookless status bar
**P4 · feature**

The status bar exists only in the samples: `SampleStatusBar` reports a one-line message and signals that the items may have changed, and each
sample head builds its own bar. A leaf package holds the model, which names no editor: a `StatusItem` has an id, text, tooltip, alignment (left
or right), a priority that orders it, a visibility, a severity that tints it, and an optional command id that a click runs through
`CommandRunner`. A `StatusBarModel` adds, updates and removes items and raises `Changed` marshaled to the UI thread. Sources over the editor,
in a CodeKit package, feed items from the caret and selection of the active editor, its indentation and language, the encoding and line
terminator of its document, and the counts of `ProblemTracker.TotalCounts`. A lookless status bar control per engine renders the model.

Done when both samples draw their bar from the model, a click on the line and column item runs its command, the problem counts change with the
diagnostics, and an item that a host adds or removes appears or goes without a restart.

## Test explorer family

### TESTS-1 - A test explorer model
**P4 · feature**

Visual Studio Code, Visual Studio, Rider and Fleet show tests as a tree with run and debug actions, result marks in the gutter, and a failure
message that carries a diff and a stack. No package models it. It is a family of its own beside the debug adapter family, because a debug
profile of a test needs that family. The model holds test items (an id, a label, a document URI and range, tags and children that resolve
on demand), run profiles (run, debug, coverage), and a run with a state for each item (queued, running, passed, failed, errored, skipped), a
duration and messages (text, expected and actual text for a diff, a location, and a stack of frames). A source seam, which a host implements
for its test framework, discovers the items and runs a selection, and a host that runs `dotnet test` or a runner of its own does it through
`Nickelony.Toolkit.Subprocess`. The views are built from parts that exist: a `TreeList` of the items with state icons, `ILineStatusSource`
margins for the gutter marks of a test method, `DiffPanel` for expected against actual, `OutputLinkScanner` for the frames of a stack, and
`ProblemTracker` for failures that show as problems.

Done when a sample source lists a tree of tests, a run of one item or a selection updates the tree and the gutter marks live, a failed item
shows its message with a diff and its stack frames navigate, and the debug profile is offered only when a debug adapter is present.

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

### V2-11 - A plugin host package
**P4 · design**

A host that offers plugins needs a manifest (id, version, the range of this library it supports, activation events
and the contributions), discovery from folders, an `AssemblyLoadContext` per plugin that shares the Toolkit, CodeKit
and Lsp assemblies from the default context, activation on first use, and a context whose registry calls each
return a handle, so deactivating a plugin removes all it added. WPF and Avalonia types keep a collectible load
context alive, so a plugin is removed by a restart, or runs out of process over JSON-RPC. The registries take
contributions additively once the catalog event is typed; a contributor tag on `CommandDescriptor` lets a host
deny plugin commands to agents.

Done when a sample plugin folder adds a command, a key binding and a localized title to both samples, and
removing it removes them after a restart.
