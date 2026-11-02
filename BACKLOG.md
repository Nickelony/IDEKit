# Backlog

Open work only, one entry per GitHub issue. The heading is the title, the bold line is the label set, the body is the issue.

Every open entry is additive under the [evolution policy](docs/ArchitectureGuide.md#evolution-after-publication), so it can
land in a minor release after publication. An entry whose work needs a breaking change lands before publication, or names
the additive form, such as an overload, an init-only option or a sibling interface.

## Repository, packaging and process

### REPO-1 - Confirm the Linux leg and widen it
**P2 · platform**

The `linux` job of `.github/workflows/build.yml` builds the test projects of Client, Lua, Provider.Abstractions,
Provider, Roslyn, Protocol, LocalPaths, FileWatching, Commands, Commands.Mcp and Documents on `ubuntu-latest`, and
runs every one of them except Roslyn, whose suites run on the Windows job. The suites were read for Windows
assumptions, such as drive-letter paths and sharing violations, but no Linux runner has executed them, so only a
push can show that the job passes. A macOS leg does not exist yet. `docs/CommandsGuide.md` says that a relay exits
when every connection is in use, which holds for a Windows pipe; a Unix socket queues the connection, so a ninth relay
there may wait for a session instead, and `AnAgentBeyondTheLimit_WaitsUntilASessionEnds` runs on Windows only for that
reason.

Done when the `linux` job passes on a push and the guide states what a ninth relay does on Unix.

### REPO-9 - Work the runs past the documentation aims down
**P3 · docs**

`DocumentationReportTests` reports the runs past the AGENTS.md aims without failing. The runs left to work down
are in these Markdown files: `docs/ClientGuide.md`, `docs/EditorGuide.md`, `docs/EditorUsageGuide.md`,
`docs/KeyBindingContextDesign.md`, `docs/LuaGuide.md`, `docs/FuzzyMatchingGuide.md`, `docs/ProviderAuthoring.md`,
`docs/ProviderGuide.md`, `docs/RoslynGuide.md`, `docs/RoslynProviderDesign.md`, `README.md`, `samples/README.md`,
`tests/TestSupport/README.md`, `CONVENTIONS.md`, `REVIEWING.md` and `BACKLOG.md`; and in the `///` and `//`
comments of the source files, the `shared/docs` fragments and one project file, which the detailed report lists
per file.

Work them down in a dedicated pass, or when a doc is next touched: split a run where the split reads better, and
move a fact to the guide that owns it. Never cut a fact to meet an aim. A member doc that restates its owning
guide belongs to the same pass: move the duplicated detail to the guide and leave a one-line consequence plus a
link, because the `///` aim is a guide, not a rule.

Done when every run that the detailed guard report still lists past an aim is one that a split would make
harder to read.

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
published, so they cannot be checked before then. The install lines of the package READMEs and of
docs/ConsumerIntegration.md carry `--prerelease` while the version has a suffix, because `dotnet add package`
finds no stable version of a prerelease-only package.

Done when the nuget.org badge links resolve after publication, and the install lines drop `--prerelease` at the
first stable version.

### REPO-14 - Repack the local feed and spot-check before publication
**P1 · process**

Publication waits for two things: the solution is clean, and the owner has visually spot-checked the packages.
Repack the feed from the settled tree, and delete the previous `.nupkg` and `.snupkg` files first. A
same-version package already in the feed or the global packages folder is reused, so a repack over an old
package can publish stale content. The spot-check comes after the repack.

Done when the feed holds one fresh package set built from the settled tree, and the owner has checked it.

### REPO-17 - Settle the members the block-body rules disagree on
**P4 · hygiene**

Some members oscillate between `ZA0040` (a wrapped expression body wants a block) and `ZA0041` (a one-line
block wants an expression body), because the block fits on one line where the expression body does not, so
neither code fix is stable. `ConnectionState` and `NavigationLocation` hold some of them, and the build reports
each.

Done when the build reports no `ZA0040` or `ZA0041`.

### REPO-23 - One link and define scheme for the small adapters
**P4 · refactor**

`shared/KeyBindings` is linked file by file while `shared/QuickPick` is linked by a wildcard, and the Avalonia adapters set
`AVALONIAKEYBINDINGS` and `AVALONIAQUICKPICK` by hand while `AVALONIAEDIT` follows from `EditorEngine` in
`Directory.Build.targets`. A contributor who adds a third adapter group copies whichever project they open first. Derive the
adapter define from one property, as `EditorEngine` does, and link each shared home by wildcard.

Done when no adapter project defines its toolkit symbol by hand and every shared home is linked by a wildcard.

### REPO-24 - Split `ProjectReferenceGuardTests` by concern
**P4 · test**

`ProjectReferenceGuardTests` holds the reference tiers, the readme diagram, the import map, the build targets and the project
naming, so a failure name does not say which rule broke. Split it into one guard class per concern.

Done when each guard class checks one concern and its name says which.

### REPO-26 - Tighten when a shared file takes a seam
**P4 · docs**

Step 3 of the sharing order in `docs/EditorSharingGuide.md` admits a seam for a single divergence that needs no private state,
which overlaps step 2, so `HoverSeam` and `PointerNavigationSeam` hold one member each. State two triggers instead: a subscription
whose event or delegate type differs per engine, or a divergence at three or more sites.

Done when the guide states the triggers and each seam in the bindings meets one of them or is folded into its caller.

### REPO-27 - Two client and provider tests that fail under full-run load
**P4 · test hygiene**

`DocumentOperations_ConcurrentOpenUpdateCloseOnDistinctDocuments_StayConsistent` in `Nickelony.Lsp.Provider.Tests` and
`DiagnosticsCoalescer_DoesNotCoalesceNonFileUrisThatDifferOnlyByCase` in `Nickelony.Lsp.Client.Tests` fail now and
then in a full run and pass alone, so each failure costs a rerun before it can be judged.

Done when a full run on a loaded machine repeats both tests with no failure, or each failure is traced to a defect and
fixed.

### REPO-28 - Give every package README the same header
**P4 · docs**

Eighteen package READMEs open with a summary line and the NuGet, license and .NET badges, and nineteen open with a
prose paragraph instead: the neutral `CodeKit` packages (`Documents`, `Documents.Views`, `Editor`, `LanguageFeatures`,
`LanguageFeatures.Controllers`, `Markdown`, `TextMate`), the eight `CodeKit` editor bindings, the three `KeyBindings`
packages and `Subprocess`. A reader of the NuGet page sees two shapes for the same kind of file.

Give the nineteen the header the others carry: the bold summary, the three badges, then the paragraph that says what
the package does. Keep the existing prose and move no fact.

Done when every package README below `src/` starts with the same summary line and badge block, which a
`RepositoryReadmeGuardTests` check keeps.

### REPO-29 - Give each role word in use a row of the vocabulary table
**P4 · docs**

`VocabularyReportTests` lists the last words of product types that the vocabulary table of `CONVENTIONS.md` does not
name, and some rows that exist cover more than they say:

- `Offer` ends `CodeActionOffer` and `WorkspaceSymbolOffer`, which pair a server payload with the connection generation
  that offered it, and `View`, `Characters` and `Query` end public contracts and records (`IDocumentView`,
  `ICompletionTriggerCharacters`, `LineColumnQuery`), so each of the four takes a row.
- `Signals`, `Restoration` and `Replay` end the internal provider types `DocumentSignals`, `IWorkspaceWatchRestoration`
  and `IDocumentRestartReplay`, so each takes a row, or the type takes the name of its concept.
- The Dispatcher and Descriptor rows join jobs that differ, and the Conversion row does not say when a conversion takes
  the `Protocol` stem, as `ProtocolRangeConversion` does and `CompletionContextConversion` does not.
- The Set row gives `DocumentReplacementChangeSet` as its example, but that type records the changes an applier made and
  is not a collection that its owner acts on.
- N9 keeps `...Capability` for a server capability record, yet `SemanticTokensLegendCapability` and
  `SemanticTokensFullCapability` are parts of one, and `WorkspaceEditResponse`, `SignatureHelpResponse` and
  `DocumentDiagnosticReportResponse` sit inside other payloads, so the rule names neither case.
- N4 reserves the `Sample` prefix for types that wire a library feature into the sample host, yet the data of the sample
  (`SampleFunction`, `SampleLocation`, `SamplePane`, `SampleSettings`, `SampleExplorerNode`, `SampleCommandIds`) carries
  it, so N4 says which name such data takes.

Done when each word above has a row or a concept name, and N4 and N9 name their cases.

### REPO-30 - Write the rules that CONVENTIONS and REVIEWING leave open
**P4 · docs**

Each gap below is a case that the tree shows and no rule decides:

- C7 lists the outcome and the `ObjectDisposedException` of a disposed owner, but `Nickelony.Lsp.Client` throws
  `LanguageServerConnectionUnavailableException` when a request finds its connection gone, so C7 names the client.
- No rule says how an operation reports that its caller canceled it, by an `OperationCanceledException`, by a `Canceled`
  outcome or by a `bool`, or whether C6 covers the `bool` form.
- P1 names a document's identity `DocumentId` and a value that is a file-system path `FilePath`, while `FileChange.Path`
  of the file watcher is neither, so P1 says what a watcher's path is.
- C9 gives the request, result and outcome of one operation a file, yet `FileWatcherStartOutcome` and its result,
  `DocumentCloseOutcome` and `DocumentCloseResult`, and `DocumentReplacementOutcome` and `DocumentReplacementResult` sit
  in files of their own, so those pairs merge or C9 narrows.
- C10 names the partial files by contract and by engine half, but the order of the sharing steps is written in
  `docs/EditorSharingGuide.md` alone and the aim for conditional blocks in a shared file is read by `StructureReportTests`
  alone, so each becomes a rule or goes.
- T1 names a constructor as the place of an injected seam, yet `TextEditorNavigationExtensions.TryMoveCaretToPointerPosition`
  takes a resolver delegate as a static method, so T1 names static methods too.
- T2 sets no size at which a suite splits, though `AutoClosingServiceTests` is one very large file, and it names three
  suite shapes where the tree also has `...ContractTests`, `...EnumValueStabilityTests` and `...ParityTests`.
- The verdict table of `REVIEWING.md` makes a false sentence on a page **Needs work**, while its release section files
  every Low finding in `BACKLOG.md`, so a Low false sentence has two fates.

Done when each gap above is a rule, a row or a deletion, and the guards that read `CONVENTIONS.md` pass.

### REPO-31 - Name the internal types that their role word misreads
**P4 · naming**

An internal rename breaks no host and ships in any release. These internal types carry a role word whose row says
something else:

- `DocumentChangeRange` in the provider's tracking folder holds a range and the new text, so it is an edit and takes the
  name `DocumentChangeEdit`.
- `IServerPayloadRefresher.AnnounceRenamed`, which `DiagnosticsSource` and `SemanticTokensSource` implement, raises the
  update event with the cached payload of a renamed document, so it takes the `Raise` verb of the member table.
- `FailedSessionDispatcher` in the client disposes the failed sessions one at a time, and no Dispatcher row says so, so it
  takes the name of that disposal.
- `RequestedDocumentNormalizer` in the provider's pipeline writes the identifier of the request into a parsed response and
  returns no canonical form, so it takes a Replacer name.
- `ConnectionSessionSupervisor` in the client detaches the session that failed and hands it to the disposal, but the
  Supervisor row says that it replaces failed children, so the type is renamed or the row widens.
- `QuickPickPreviewTracker` holds one provider and one item key, and the sample's `CodeScopeTracker` keeps the open comment
  at each line start, so each takes a name for its job or the Tracker row widens.

Done when no type above carries a role word that its row contradicts, and the guides that name a renamed type follow.

### REPO-32 - Put each test in the folder and under the name of the type it tests
**P4 · test hygiene**

- `TextEditingIntegrationTests` and `AutoClosingIntegrationTests` drive several types, so T2 gives them the
  `ScenarioTests` ending.
- `Nickelony.CodeKit.Markdown.Tests` keeps its suites flat while the source keeps `Model/` and `Planning/` folders;
  mirror them.
- `TestPaths.cs` has one copy in `Lsp.Client.Tests`, one in `Lsp.Protocol.Tests`, one in `tests/Lsp/TestSupport` and one
  in `Toolkit.FileWatching.Tests`; keep the shared one that T4 names.
- The `ReloadHooks_*` tests of `DocumentViewCoordinatorTests.Publication.cs` test `DocumentViewReloadHooksFactory`; move
  them to a suite of that type.
- `AvaloniaTestHostTests` tests a test-support type inside the Avalonia editor test project; move it to the project that
  owns the type, or delete it.
- `StubQuickPickProvider` and `ScriptedQuickPickProvider` overlap, and so do `FakeKeyBindingOverrideStore` and
  `RecordingOverrideStore`; keep one of each in the nearest shared `TestSupport` folder.
- `MarkdownRendererTests.Helpers.cs` and `CompletionPresenterWindowTests.Host.cs` keep helpers in test partials in both
  bindings, where T2 sends support code to `TestSupport`.
- `Nickelony.Lsp.Client.Tests.csproj` writes the `bin\$(Configuration)` folder of the FakeServer by hand; read the output
  of the project reference instead.
- `NavigationLocationTests.Equals_FilePathCase_IsOrdinal` names a file path where the type compares a `DocumentId`; rename
  it.
- `LineStatusSourceContractTests`, `BookmarkStoreContractTests`, `ChangeNotificationSourceContractTests` and
  `IndentationPolicyContractTests` run against a double declared in the test, so they prove nothing about a product type;
  make each an abstract suite that the product implementations inherit, or delete it.
- `OpenTabDescriptor` has no suite of its own for its guards and its unsaved-icon key.
- The `LanguageServerFeatureProvider{Aspect}Tests` suites sit at the root of `Provider.Tests` while the other suites sit in
  folders, and several suites there are very large (`WorkspaceChangeForwarderTests`,
  `LanguageServerFeatureProviderLifecycleTests`, `DocumentOperationSchedulerTests`); move the aspect suites to aspect
  folders and split the large ones into `{Type}Tests.{Aspect}.cs`.

Done when each suite and helper above sits where its type sits, the layout guards of `Nickelony.Repository.Tests` pass,
and the contract suites test product types.

### REPO-33 - Make the repository guards read what they claim to check
**P4 · test hygiene**

- `VocabularyReportTests` has no failing assertion, so a new last word that the vocabulary table lacks passes; fail on a
  word that is neither in the table nor on an allow-list with its reason.
- `PublicTypeBoundGuardTests` counts a type line of a baseline by the absence of a space; count by shape, with no ` -> ` and
  no `(`, so a member line cannot count as a type.
- `SliceGuardTests.LspFoldersNameASliceOfTextEditorOrLanguageFeaturesOrAreListed` reads the provider, the language packages
  and the protocol package and not `Nickelony.Lsp.Provider.Abstractions`, so its `Failures` folder is unchecked.
- `TestClassGuardTests` matches a base class by its simple name, so a class of that name in another project can excuse an
  open test class; match by the qualified name that the guard computes already.
- `TestOrganizationGuardTests` keys its allow-list of test vocabulary by the path of a file, so a second type in an
  allowed file goes unchecked; key by path and type.
- No guard reads the target frameworks of the packages, the test half of C11, the `!` sites of C12 or the files that hold
  more than one top-level type under C9; add one for each, with the allow-list rows that today's tree needs.

Done when each guard above fails on a planted violation and passes on the tree.

### REPO-34 - Document the release steps and decide the external dependency ranges
**P4 · docs**

- No page lists the steps of a release: the version, the move of each `PublicAPI.Unshipped.txt` into its shipped file,
  the repack of the feed and the spot-check. Write them on one page of `docs/`.
- The guard of `PinProjectReferenceVersions` reads the build target and never a package, so the exact in-repo range of a
  packed package is unproven. Pack one package in a test and read the dependency ranges of its nuspec.
- The packages state a floor-only range for `TextMateSharp`, `Markdig` and `Avalonia`, so a restore may pick a later major
  whose types differ. Decide a bounded range for each before the first release, because narrowing a range later turns away
  the hosts that already took a newer major.
- `PackageProjectUrl` names the repository and no package metadata links the documentation site. Link the site, and run
  `.github/workflows/docs.yml` on a change of `icons/**`, which `docs/docfx.json` copies, and of `Directory.Build.props`.

Done when the release page exists, a test reads the ranges of a packed package, each external range is decided and
stated once, and the package metadata links the site.

### REPO-35 - Add the pointers, checklists and sub-headings that the guides lack
**P4 · docs**

- `docs/EditorLanguageFeaturesGuide.md` keeps its host wiring under one heading that holds a quarter of the page; give each
  feature its own sub-heading.
- `docs/ConsumerIntegration.md` never names `DocumentSynchronizer`, the type that mirrors the tracked documents to the
  server; link `docs/DocumentViewsGuide.md` where the host connects them.
- `docs/EditorBindingGuide.md` says that most shared files port as they are, but the `#if AVALONIAEDIT` header takes two
  values, so a third engine needs a third header; say that and list the steps of a third engine.
- `docs/ProviderAuthoring.md` lists the payload, the parser and the provider of a new feature and not the aggregate member,
  the composition or the baseline, and it has no checklist of what a new package touches: the `HostAgnosticPackageNames`
  list, the README diagram, the import map of `docs/ConsumerIntegration.md`, `FolderCycleGuardTests` and the rows of
  `PublicSurfaceGuardTests`.
- `docs/LanguageServerInternals.md` gives the folder order of the provider and none for the client; add the client's.
- `docs/DocumentViewsGuide.md` does not say when to use `TextEditorWorkspaceEditExtensions.ApplyDocumentEdits` and when
  `WorkspaceEditApplier`; add the choice rule.
- `RangeReplacementRequest` is internal and uses no engine type, yet it sits under `shared/Editor`, and
  `docs/EditorSharingGuide.md` is silent on it; say why it stays there.
- `docs/EditorUsageGuide.md` shows no `global using` block for a host.
- The READMEs of `Nickelony.CodeKit.LanguageFeatures.Wpf` and `.Avalonia` call `CreateCompletionProvider()`, which no page
  defines; show one recipe from an editor to the Lua or Roslyn provider, and let the READMEs link it.
- The remarks of `FileWatchSupervisorSpecification` do not say that it carries two factories beside the inputs of one
  root.

Done when each page above holds its sentence or section and the Repository guards pass.

### REPO-36 - One cancel-and-absorb helper and one stop sequence
**P4 · refactor**

- `ClientLifetime`, `FileWatcher`, `StoreLifetime`, `LatestRequestGate`, `KeyedLatestRequestGate` and `LatestUpdateTracker`
  each cancel a token source and absorb what a throwing callback or a disposed source raises, with a copy of their own,
  and `ProviderLifetime.Signal` absorbs nothing, so a throwing callback stops `LanguageServerFeatureProvider.DisposeCore`
  before its later steps.
- `StoreTeardown` and `CoordinatorTeardown` write the same stop sequence, which `StopGate` can hold once.
- `DirectoryOperationRunner` completes its operation after the release of its reservations, without the nested `finally`
  that `AdmittedOperationRunner` uses, so a release that throws skips the completion.
- `WorkspaceChangeForwarder` keeps an admission count, a drain and a deferred disposal for its own gate
  (`ForwardingGateDisposals`) where a stop flag would do.

Move the cancel-and-absorb step into one helper of `Nickelony.Toolkit.AsyncCoordination` that the other packages take
(CLIENT-39 settles whether the client references that package), and give `DisposeCore` a guard for each step.

Done when one helper holds the cancel-and-absorb step, a test shows that a throwing cancellation callback does not skip a
later step of the provider's disposal, a release that throws does not skip the completion in the directory runner, and the
lifetime and teardown suites pass unchanged.

## Nickelony.Lsp.Client

### CLIENT-1 - Host seams for show-document, telemetry and dynamic registration
**P3 · feature**

`LanguageServerClientHooks` surfaces `window/showMessage`, `window/showMessageRequest`, `$/progress` and
`workspace/applyEdit`. The client logs `telemetry/event` at debug level, does not handle `window/showDocument` (a
server sees an unknown method), and ignores `client/registerCapability` and `client/unregisterCapability`, so a server that
opens a document in the editor, a host that forwards telemetry and a server that registers a capability dynamically get
nothing from the client. Add `ShowDocument` and `TelemetryEvent` hooks to the existing ones, with the same defaults
(the logger for telemetry, a failure answer for show-document), as new init-only members of `LanguageServerClientHooks`
and `LanguageServerFeatureProviderHooks`, plus an option to honor dynamic registration.

Done when a host receives `window/showDocument` and `telemetry/event` through the hooks, and a registered capability reaches
`NegotiatedCapabilities`, covered by client tests.

### CLIENT-2 - Workspace folder mutation
**P2 · feature**

The folder set is fixed at construction and `workspace/didChangeWorkspaceFolders` is never sent. Add an
explicit folder-change API that updates the snapshot and notifies the server, keeping the fixed-set mode
documented. The provider must add and remove watch supervisors in the same change, because it creates watch
supervisors and snapshots per construction-time root.

Done when adding or removing a folder sends `workspace/didChangeWorkspaceFolders` and updates the watch
supervisors, covered by a client test.

### CLIENT-3 - Per-resource configuration
**P2 · feature**

`workspace/configuration` answers every item from the single global settings snapshot, and the item model does
not carry `scopeUri`. Add a resource-aware provider overload with the global snapshot as fallback and
`scopeUri` preserved.

Done when a configuration item with a `scopeUri` is answered from that resource's settings, covered by a
client test.

### CLIENT-4 - Protocol optional-member retention
**P2 · feature**

Not modeled yet: completion `labelDetails` and `insertTextMode`; a typed signature-help `activeParameter`; the
`codeAction/resolve` request (the client reads only the `resolveProvider` flag),
`codeActionProvider.codeActionKinds`, `CodeActionContext.only` and `triggerKind`; and a typed document-change
union. Each lands as a new member or a new type on top of the existing tolerant readers: the typed
`activeParameter` is a new init-only member beside the raw `JsonElement` `ActiveParameter` of
`SignatureHelpResponse` and `SignatureInformationPayload`, which keep their type, and the union is a set of
new types beside `WorkspaceDocumentChangePayload`, which keeps its members. Decide model-versus-document per
field when a consumer needs it (LuaLS and the Roslyn language server are the supported servers today).

Done when each field above is modeled as a new member or type, or is listed as unmodeled in the limitation
list of `docs/ClientGuide.md`.

### CLIENT-8 - Initialize payload extension seam
**P2 · feature**

The payload stays closed to `locale`, `clientInfo`, `trace` and extra members. Add an
`InitializeParametersProvider`-style hook plus optional `Locale`/`ClientInfo` options when a host needs them.
`InitializeParamsBuilder` builds the `InitializeParams` record, so the hook joins it and the record gains the members.

Done when a host can supply initialize parameters through a hook, covered by a client test.

### CLIENT-12 - Remaining host-flavored knobs
**P3 · feature · trigger-gated**

The watcher timing constants (250 ms, 2 s, 3 attempts and a 64 KiB buffer) are private to
`FileWatcher` in the FileWatching package. Workspace folder display names are derived from the path, and
the document version policy is internal and starts at 1. Promote each when a host needs it.

### CLIENT-14 - Per-client path identity policy
**P3 · feature · trigger-gated**

The provider compares document paths through `LanguageServerFeatureProviderOptions.PathComparison`, but the
client keys its diagnostics payloads and normalizes its `initialize` roots with the path rules, which
read their case default from the operating system once per process. `LocalPath.NormalizeRoots` and
`LocalPathComparisonPolicy` already take an explicit policy, so the gap is a per-client policy that the client
honors as the provider does. It lands when a multi-client or case-sensitive-volume host appears.

### CLIENT-15 - Client test debt
**P4 · test · parked**

The client suite has no tests for null-parameter notification framing or store-level concurrency. Most client
tests install a session through a white-box helper and reach the collaborators through the internal composition of
the client (the connection state, the session supervisor, the server-message router and the start gate), which
bypasses the public start path.

Done when the client suite tests null-parameter notification framing and store-level concurrency, and the
tests that install a session by hand start through a scripted transport instead.

### CLIENT-16 - Diagnostics delivery measurement
**P3 · perf · measurement-gated**

Whole-set diagnostic materialization per drain cycle is unmeasured at large workspace sizes. Profile a 10k-diagnostic burst before choosing
between incremental delivery and batching.

Done when a profile of a 10k-diagnostic burst decides between incremental delivery and batching.

### CLIENT-18 - `textDocumentSync` options modeling
**P3 · feature**

`openClose`, `save`, `willSave` and `willSaveWaitUntil` are parsed away; the Provider sends `didOpen`/`didClose`
regardless, and nothing in the `Lsp` packages sends `didSave`. Implement when a server actually depends on it; the gap is
listed in the limitation list of `docs/ClientGuide.md`.

A host reaches the Provider only through `IDocumentSynchronizationTarget`, whose members open, update, rename and close a
document, and the Provider turns each call into an open, change or close notification. No call tells the Provider that a file
was written, so a `didSave` has no path to the server. The additive form is a separate interface beside
`IDocumentSynchronizationTarget` with a save member, which the Provider implements and a host calls after it writes the file:
a member added to the existing interface breaks every implementer. The Provider sends the notification only when the
server's `save` option asks for it, which needs the options modeled first.

Done when a server that requests save notifications receives `textDocument/didSave`, covered by a client test.

### CLIENT-25 - Semantic-token deltas
**P3 · feature**

Implement client-side delta-edit application for semantic tokens. The client never requests deltas today, so
the request path and the capability surface for them come with it.

Done when the client requests semantic-token deltas and applies the returned edits, covered by a test.

### CLIENT-27 - Typed per-feature request facade
**P3 · feature**

Add a typed per-feature request facade on `LanguageServerClient` for the subset `Provider` uses and for a
protocol-only host, as new members beside the untyped
`SendRequestAsync<TResult>(string method, object parameters, ...)`. The untyped path and the public
`LspMethodNames` constants stay as the escape hatch for a request the facade does not model, as
vscode-languageclient keeps `sendRequest(method, params)`.

Done when `Provider` sends its requests through the facade, covered by a client test, and the untyped
`SendRequestAsync` keeps its signature.

### CLIENT-28 - Split `WindowsJobObject`
**P3 · platform**

Move the internal `WindowsJobObject` out of the neutral `Client` package into a
`Nickelony.Lsp.Client.Windows` (or shared platform) package. Client keeps its default kill-on-close
guard on Windows, so the new package is an implementation detail that Client depends on, and a host sees the
same guard without referencing it.

Done when the Client package compiles without `WindowsJobObject`, the Windows-only type ships in a separate
package that Client references, and the Windows default guard is unchanged, covered by the client suite.

### CLIENT-32 - `System.Text.Json` source generation
**P3 · perf**

Adopt source generation for the built-in payload types and converters (trimming/AOT + startup).
`LspSerialization` builds every serializer option set of the protocol messages, so a generated context joins
the options there.

Done when the built-in payload types serialize through a source-generated `JsonSerializerContext`, covered by
the client suite.

### CLIENT-36 - Non-Windows child-process lifetime guard
**P3 · platform**

The default `IChildProcessLifetimeGuard` is a kill-on-close job object on Windows and a documented no-op on
every other platform, so on Linux and macOS only the graceful shutdown handshake and the forced teardown stop
the server, and a host crash can strand it. Add an opt-in POSIX guard (a `prctl(PR_SET_PDEATHSIG)` launcher on
Linux, a process-group equivalent on macOS), or a new member that exposes which guarantee applies so a host
knows when to supply its own guard. Either lands on `StdioLanguageServerTransportOptions`, which holds the launch
settings of the stdio transport, and the default guard of each platform stays as it is.

Done when the opt-in POSIX guard ships with a test on each platform it covers, or the guarantee each platform
gives is exposed on the stdio transport's options, and the default guard is unchanged.

### CLIENT-37 - `TimeProvider` for the request timeout
**P4 · feature**

`RequestAttemptRunner` (Provider) reads `LanguageServerFeatureProviderOptions.RequestTimeout` and calls
`CancelAfter`. Inject `TimeProvider` the way `FileChangeDebouncer` does.

Done when a test drives a request timeout with a fake `TimeProvider` without real waiting.

### CLIENT-38 - Parse completion `itemDefaults` once per list
**P4 · perf**

`CompletionResponseJsonConverter` applies a list's `itemDefaults` once for each item
(`ApplyCompletionItemDefaults`, called from `DeserializeItems`), so a large completion list repeats the
defaults read for every entry. Read the defaults once per list.

Done when a large completion list is deserialized with one defaults read, covered by a test.

### CLIENT-39 - One copy of the disposal claim
**P4 · internals**

`ClientLifetime` and `ProviderLifetime` each keep a disposed flag, a cancellation token source and a completion
source that claim a teardown for the first caller. `docs/LanguageServerInternals.md` and the remarks of `ClientLifetime` give
the reason for two copies as the Client package referencing no `Nickelony.Toolkit.AsyncCoordination`, yet the Client
already references `Nickelony.Toolkit.LocalPaths`, so the family rule does not forbid the reference.

Move the shared flag and completion source to `Nickelony.Toolkit.AsyncCoordination` and let both lifetimes use
them, or state the behavioral difference between the two (who runs the teardown, who releases the token source) as the
only reason for two copies. `ClientRpcTarget` writes its own try and catch blocks around the host callbacks for the same
reason, where `CallbackContainment` of that package would serve.

Done when the claim of a disposal has one implementation, or the guide and both remarks name a behavioral difference
and no reference rule, and `ClientRpcTarget` contains its host callbacks through `CallbackContainment` or states why it
does not.

### CLIENT-40 - A `localhost` file URI becomes a UNC path on Windows
**P3 · bug**

`DocumentUriConversion.TryGetLocalPath` documents the `localhost` authority as local on every platform, but
`NormalizeLocalPath` tests the authority only when `supportsUncAuthority` is `false`, which is every platform but
Windows. On Windows `file://localhost/c:/a.lua` therefore converts to `\\localhost\c:\a.lua`, a UNC path that names no
local file, so the host cannot open a location the server sends in that form. The test of the `localhost` case runs with
`supportsUncAuthority: false` only. The same conversion also turns any other remote authority into a UNC path with no
screen and no opt-out, which `docs/ConsumerIntegration.md` states as a host duty.

Treat the empty and `localhost` authorities as local on Windows as well, and add an option on the client that rejects
a remote authority for a host that wants none. Additive.

Done when a test converts `file://localhost/c:/a.lua` and `file://LOCALHOST/c:/a.lua` to `c:\a.lua` with the Windows
policy, and a test shows the option rejecting `file://server/share/a.lua`.

### CLIENT-45 - Bound the server text that the client reads and logs
**P3 · bug**

The client trusts the size of what a server sends. `StandardErrorReader` reads standard error with `ReadLineAsync`, so a
server that writes no line break grows one string without limit, and the `Content-Length` frame of the JSON-RPC stream
has no cap. `ClientRpcTarget.LogServerMessage`, `MarkdownHyperlinkActivator` and `CodeActionController` write
server-supplied text to the log whole. The threat model of `docs/ConsumerIntegration.md` covers the paths a server names
and none of this.

Add init-only options for the longest line of standard error, the largest frame and the longest server text in a log line,
each defaulting to no bound, so a host that wants a bound opts in. A session that exceeds the first two ends with a
failure that names the bound and never truncates in silence. Additive.

Done when a test with a server that writes an over-long line and an over-large frame ends the session with that failure,
a logged server message past its bound is cut, and the guide states the options.

### CLIENT-46 - Client and protocol internals that differ for no reason
**P4 · refactor**

- `ServerMessageRouter` holds a run of one-line forwarders to the dispatcher, the coalescer and the subscriber sets, and
  `LanguageServerClient` keeps a second path to the same subscribers; move the subscriber sets to a collaborator, so the
  router only routes.
- `ConnectionSessionFactory` has `Configure` and `Start` beside `Create`, where the Factory row creates through `Create`
  or `Create{Product}`; name the two for the step they perform.
- `ApplyWorkspaceEditParams.cs` also declares `ApplyWorkspaceEditResponse`, which is no nested part of the params; give it
  a file of its own.

Done when each item above is done and the client and protocol suites pass unchanged.

## Nickelony.Lsp.Provider

### PROVIDER-5 - Deferred-close move bound
**P3 · bug**

`FollowRenamedDocumentCloseAsync` follows at most four move hops, so a pathological storm of moves can leave a
deferred close pending until a later release/open/close/trim touches the newest path. Consider a record-bound
close intent if a host reports it.

Done when a test moves a document past the follow limit during one release, and its deferred close completes
on a later release, open, close or trim.

### PROVIDER-9 - Forwarder constructor bundling
**P3 · refactor · trigger-gated**

`WorkspaceChangeForwarder` takes five constructor parameters and the public `FileWatcher` constructor six. Named
arguments keep call sites readable, so bundle a constructor's parameters into a context record only when a seventh
parameter appears or a second consumer needs the same bundle. The forwarder is internal, so its constructor changes
freely; `FileWatcher` keeps its six-parameter constructor and gains an overload that takes the record, which carries the
seventh value.

Done when a constructor past that point takes one context record and its suites pass.

### PROVIDER-13 - Generation fence for watch-supervisor snapshot captures
**P3 · perf · trigger-gated**

The initial and recovery captures run on the thread pool, outside the watch-supervisor lock, but no generation
check gates their results. A fence is the next step if a stale-capture report or a measured recovery latency
justifies it.

### PROVIDER-14 - Nested-root ownership index
**P3 · perf · trigger-gated**

Forwarding and snapshot application resolve the owning scope by scanning every root per path. A prefix index would keep that flat per path
if host configurations grow many roots.

### PROVIDER-15 - Cross-package helper consolidation
**P3 · refactor · trigger-gated**

Event-raising policy exists in Provider (`ProviderEvents`) and Client (`SequentialSignalSubscriberSet`);
background-task observation exists in Provider (`ProviderContext.ObserveBackgroundTask`) and in Client (its own
`BackgroundTaskObserver`). Consolidation waits for a shared neutral home, and for a fourth consumer in either
package.

### PROVIDER-18 - Document-identity redesign
**P3 · feature · trigger-gated**

Document identity is the normalized absolute local path plus the platform case policy. Virtual/untitled/remote
documents and case-sensitive volumes on case-insensitive hosts are unrepresentable. Trigger: the first host
that needs one of those identities, or a case-policy incident. The work spans the `Lsp` packages (Client + Provider +
language packages), and the new identities come as new members and types beside the local-path identity, so a
document identified by its local path keeps that identity and its behavior.

### PROVIDER-19 - Provider feature gaps
**P3 · feature**

Server diagnostics for never-opened documents are dropped. The missing `textDocument/didSave` is the client gap in
CLIENT-18. Revisit when a provider needs them (the Lua provider documents the current boundary). Delivering
diagnostics for a never-opened document changes what a host receives, so it is an opt-in option of
`LanguageServerFeatureProviderOptions` whose default keeps dropping them.

### PROVIDER-27 - Opt-in debounce of the per-change semantic-token refresh and diagnostics pull
**P2 · perf**

`SemanticTokensSource` and `DiagnosticsSource` each start one server round-trip
per synchronized keystroke, and the next keystroke cancels a request still in flight. On a 1,642-line Lua file
LuaLS answers a full semantic-token request in about 100 ms, so at a 100 ms typing gap up to 15 of 20 requests
are computed and thrown away, and at 30 ms almost all of them; Roslyn's diagnostics pull on an 825-line file
behaves the same. Add an opt-in trailing debounce of the two refresh triggers, not of `didChange`, as a
`LanguageServerFeatureProviderOptions` member whose default keeps today's immediate refresh. The measurement
suggests about 150 ms.

Done when the option exists, a test shows a burst under the option starting one request per feature, and the
default sends one per keystroke as today.

### PROVIDER-29 - Bound the diagnostics fan-out allocations
**P4 · perf**

`PerDocumentRequestCoordinator.RunForOpenDocumentsAsync`, which the semantic-token and diagnostics fan-outs
share, allocates a `Task[]` plus a `SemaphoreSlim` per call; `Parallel.ForEachAsync` would remove both.

Done when the fan-out uses `Parallel.ForEachAsync` and the provider suites pass.

### PROVIDER-35 - Store-wide idle-document counter for `TrimIdleDocuments`
**P4 · perf**

Lets the trim early-out in O(1) on the idle count instead of enumerating every tracked document on each request release when the total
exceeds the cap.

Done when `TrimIdleDocuments` reads an idle count instead of enumerating every document, covered by a test.

### PROVIDER-36 - Limit the snapshot SHA-256 fingerprint to recovery captures
**P4 · perf**

`FileSnapshotEntry.ContentFingerprint` holds the first eight bytes of a SHA-256 hash, and the snapshot delta
compares whole entries, so the fingerprint is part of every comparison
(`FileSnapshotWalker.ComputeFileContentFingerprint`). Move the fingerprint out of the per-change delta, which then
compares timestamp and length and falls back to them when no fingerprint is present. This is an accuracy and cost
trade-off: files over 16 KiB are hashed from an 8 KiB head sample and an 8 KiB tail sample (`FingerprintSampleLength`), so
a same-length rewrite that changes only the middle of such a file can go unseen within one file-system timestamp tick.
A weaker comparison changes which rewrites a host sees, so the cheaper delta is an opt-in option of the tracker, taken
through a new constructor overload, and the default keeps today's comparison.

A timestamp-and-length comparison is sound only when the captured and applied entries stay comparable. An
entry the apply path stored without a fingerprint compares unequal to a later full capture of unchanged
content, which reports a spurious `didChangeWatchedFiles`. The delta must therefore keep the two kinds
comparable, either by reusing verified hashes or by giving each path a capture generation
alongside its fingerprint.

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

### PROVIDER-43 - Signal-based absence proofs and a concurrent-delivery fake
**P3 · test**

The framework suite in `Provider.Tests` proves an absence (no restart, no notification, no event) by waiting
`TestPolling.AbsenceWindow`, which cannot observe an absence without a bound. Convert those waits to
signal-based observation once the provider exposes a quiescence seam (a document-scheduler or fake-server
seam), which does not exist yet; the watcher, semantic-token and disposal absence checks need a
completion-signal design first. The fakes raise their events synchronously on the calling thread, so a test
cannot observe coalesced delivery at the provider layer; a concurrent-delivery fake would make it provable.

Done when the watcher, semantic-token and disposal absence tests observe a signal instead of
`TestPolling.AbsenceWindow`, and a concurrent-delivery fake proves coalesced delivery at the provider layer.

### PROVIDER-48 - The resolve flow and the priority ranking of the completion slice
**P3 · refactor · trigger-gated**

`CompletionProvider` is the only provider that sends a second request: `ResolveCompletionItemAsync` and its
tracked-snapshot check are most of the file and use `RequestRunner` and `ProviderContext`, while the other providers use
the pipeline only. `CompletionResponseParser` also ranks priorities (`ComputePriorityRanks`, `GetPrioritySortKey`).

Move the resolve flow to a collaborator when a second resolve-like request appears, and the ranking to its own type
when the parser next grows.

Done when the provider only answers the completion request and the parser only parses.

### PROVIDER-50 - One home for the connection readiness rule
**P3 · refactor**

`ProviderLifecycleCoordinator.IsConnectionReady` and the private `IsStartReady` both state that the provider's startup
flag is set and the client is ready. They read the two in opposite orders, and `IsConnectionReady` also checks disposal
and a missing client, so a change to the rule has to be made in both places (K3).

Write `IsConnectionReady` over the member that the start path reads, and settle the order of the two reads once.

Done when one member states the readiness rule, a test pins the order of the reads or shows that the order is free, and
the coordinator tests pass unchanged.

### PROVIDER-51 - A distinct outcome for a document change committed locally
**P3 · refactor**

`DocumentSynchronizer` reports `DocumentMirrorOutcome.Failed` for a change it committed to the tracked state while the
server was unavailable, so `OpenDocumentAsync` and the request path react to "not skipped" instead of naming the case.
Add a `CommittedLocally` member and let each caller state its reaction to it.

Done when a local commit reports its own outcome, each caller handles it by name, and a test pins the outcome of a change
made while the provider is unavailable.

### PROVIDER-52 - Direct suites for the attempt runner and the location normalizer
**P3 · test**

`RequestAttemptRunner` and `RequestedDocumentNormalizer` are reached only through `RequestRunnerTests` and the feature
provider tests, so their own rules have no test that names them: the rejection codes, a `JsonException`, an
`ObjectDisposedException` while the provider is disposing against one while it is live, the `Once` and `Repeatable`
policies, and each normalizer overload against a request path.

Done when each type has a suite in the mirrored test folder that pins those rules.

### PROVIDER-54 - One meaning for "slot" in the provider docs
**P4 · docs**

The provider comments and `docs/LanguageServerInternals.md` use "slot" in about 85 places for at least four things: a
document's operation lane, a node of that lane (which `OperationLaneTracker` calls a node), a registration of
`LatestUpdateTracker`, a `PayloadSlot`, and a channel position of `DrainWorker`. Read each sentence and give each concept
one word, keeping "slot" for at most one of them.

Done when "slot" names one concept across the provider package and its guide.

### PROVIDER-55 - Provider internals that share a name with a document-store type
**P4 · naming**

Five internal types of `Nickelony.Lsp.Provider` carry the name of a type with another meaning in
`Nickelony.CodeKit.Documents` or `Nickelony.CodeKit.Documents.Views`: `DocumentSnapshot`, `DocumentTracker`,
`DocumentRenameOutcome`, `DocumentRenameResult` and `DocumentSynchronizer`. A reader of a stack trace, a log line or a
search result cannot tell which package a name belongs to.

Rename those provider types with a prefix that names what they mirror, for example `Server` or `Mirrored`
(`MirroredDocumentSnapshot`), and update the provider guides and tests that name them.

Done when no internal type of `Nickelony.Lsp.Provider` shares a simple name with a type of `Nickelony.CodeKit.Documents`
or `Nickelony.CodeKit.Documents.Views`.

### PROVIDER-56 - Provider internals that differ for no reason
**P4 · refactor**

- `ProviderComposition` builds the feature providers in several constructor shapes (the pipeline alone, the pipeline with
  the options, the context with the runner and the lifecycle, a logger); settle on one shape for the providers that differ
  only in what they take.
- `ProviderComposition` passes `ClientAccessor: () => client` to the workspace owner although the client never changes;
  pass the client.
- `DocumentOperationScheduler` writes the tail of each lane that `OperationLaneTracker` owns and asserts the shared lock
  in debug builds only; let the tracker change its lanes.
- `StartupFailure` and `WorkspaceFileWatchFailure` in `Provider.Abstractions` validate their code, message and exception
  alike; share one internal helper, because a shared base type would break both public types.
- `GlobalUsings.cs` of the provider holds namespaces that `RequestedDocumentNormalizer` and `FormattingProvider` repeat as
  local usings; drop the repeats, and state in S12 whether a file may repeat a global using.

Done when each item above is done and the provider suites pass unchanged.

### PROVIDER-57 - Direct suites for the workspace-symbol slice, the contract list and the disposal callbacks
**P4 · test**

- `Provider.Tests/WorkspaceSymbols` holds two suites over the feature provider and none for `WorkspaceSymbolResponseParser`,
  `WorkspaceSymbolProvider` or `WorkspaceSymbolOffer`; add one for each.
- `LanguageServerFeatureProviderContractTests` lists the contracts that the aggregate inherits without
  `IWorkspaceSymbolProvider`, and `Equality_ComparesEveryFlag` of the capabilities suite compares the flags and not the
  trigger-character lists; add both.
- No test makes a cancellation callback throw during `LanguageServerFeatureProvider.DisposeCore`; add it with the guard
  that REPO-36 gives each step.

Done when each suite and case above exists and fails with its guarded behavior removed.

### PROVIDER-58 - A declarative configuration-file rule on the profile
**P3 · feature**

`LanguageServerProfileHooks.IsConfigurationPath` is a required delegate, so each language package writes the file-name
test as code, and the Lua package compares names under `LocalPathComparisonPolicy.ForCurrentPlatform` instead of the
`PathComparison` of the provider's options. Add an optional init-only property of `LanguageServerProfile` that names the
configuration files and takes the comparison from the provider, and keep the hook for a rule that code must decide.
Additive.

Done when a profile with the declarative rule makes the client push its settings on a change of a named file under the
comparison of the provider's options, and the Lua profile uses it.

## Nickelony.Lsp.Lua

### LUA-1 - Workspace-edit resource operations
**P3 · feature**

`WorkspaceEdit` (Nickelony.CodeKit.LanguageFeatures) represents text edits only, so a rename edit that carries
file create, rename or delete operations is dropped whole. `docs/LuaGuide.md` lists the limitation, and code
actions drop only the affected action. If a host needs resource operations end to end, extend the edit model
with new members beside the text edits, and return such an edit only to a host that opts in, because a host
that applies only text edits would otherwise miss the file operations; without the option the edit is still
dropped.

Done when a rename whose server edit creates, renames or deletes a file returns that operation to a host that
opts in, and is still dropped for one that does not, covered by a Lua test.

### LUA-2 - Library-authored UI copy
**P3 · feature · trigger-gated**

The default startup-failure messages of the provider and the `Unknown Lua diagnostic.` fallback are
English strings authored by the library and surfaced through its events and diagnostics. Carry structured
failure data (or host-supplied copy) when a host needs to localize or restyle them.

### LUA-16 - Align the Lua and Roslyn handshake builders and their tests
**P4 · test hygiene**

- `LuaHandshakePayloadTests`, `LuaDiagnosticMappingPolicyTests`, `RoslynHandshakePayloadTests`,
  `RoslynDiagnosticMappingPolicyTests` and `RoslynProfilePullDiagnosticsTests` are named for types that do not exist, and
  most handshake tests pin the baseline capabilities that the provider builds for every language. Keep only what a language
  adds, move the baseline to `Provider.Tests`, and name each suite for the type or the factory it tests.
- The two diagnostic-mapping suites each carry a `MapAsync` helper; share it.
- `Nickelony.Lsp.Lua.Tests.csproj` references `System.Diagnostics.DiagnosticSource`, which no Lua test uses, and the two
  language test projects differ in the doubles they link.
- `InitializationOptionsBuilder.Build()` of the Lua package takes no input where its Roslyn namesake takes the server
  options; inline it, or say why it is a builder.

Done when each item above is done and the Lua and Roslyn suites pass with the same coverage.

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

### ABS-2 - Formatting options extension
**P3 · feature**

`FormattingOptions` carries the same options as the wire payload (`TabSize`, `InsertSpaces`). Adding LSP's
`trimTrailingWhitespace`/`insertFinalNewline`/`trimFinalNewlines` needs the Client payload and a server that
consumes them. They come as new init-only properties of `FormattingOptions` and `FormattingOptionsPayload`.

### ABS-3 - Rename validation seam
**P3 · feature**

The contract returns `null` for an invalid replacement name and documents blank names as invalid. A
prepare-rename step (validate and fetch the placeholder before the host prompts) is worth adding only when a
host UX requires it, as an `IRenameProvider` member with a default implementation or on a sibling interface,
so an existing provider compiles unchanged.

### ABS-5 - Capability flag for completion
**P3 · feature**

The `LanguageServerFeatureProviderCapabilities` snapshot carries no completion flag (the client's
`SupportsCompletionResolve` covers only resolve), so a host cannot pre-disable completion UI, and an
unsupported call costs a round trip and returns the fallback. Add a completion flag to the snapshot if a host
needs it, as a new init-only property. The always-attempt policy itself is intentional and stays.

### ABS-6 - Measure the full-text-per-request hand-off
**P3 · perf · measurement-gated**

Every request carries the authoritative document text. Measure the copy cost for large documents before
considering any snapshot/version alternative. The request records keep `string DocumentText`, so a snapshot
alternative would be a new init-only property beside it.

Done when a measurement of the copy cost on a large document decides whether a snapshot alternative is needed.

## Nickelony.Lsp.Server

### SERVER-1 - A language server over the editor contracts
**P3 · feature**

`Nickelony.Lsp.Server` references `Nickelony.Lsp.Protocol` and not `Nickelony.Lsp.Client`. It could implement the same
`Nickelony.CodeKit.LanguageFeatures` contracts an in-process provider does, so one provider serves a host's editor and
VS Code. The protocol converters were built for reading, and nothing tests their output, so a server that writes the
messages needs that coverage first.

Done when a provider written against the contracts answers both an in-process editor and an LSP client over stdio, and
tests write each message type that the server sends and compare the JSON.

## Nickelony.CodeKit.Text and Nickelony.CodeKit.Editor

### CORE-1 - `IncrementalLineStateCache` span-based transition delegate
**P3 · perf · blocked**

Every transitioned line materializes a `string` for the `Func<string, TState, TState>` delegate. A one-off
measurement, not reproducible in the repository (CORE-5 would make it so), found that a full scan allocates
~2.8 B per char (~1.4x the document's UTF-16 size) in per-line substrings: 11.4 MB and 5.5-6.7 ms over 100,000
lines. An offset-only walk allocates nothing. A constructor overload that takes a `ReadOnlySpan<char>`-based
transition delegate, beside the string one that stays, would remove the allocations. It is blocked on CORE-7:
it needs an `ITextSnapshot` span/text accessor, and the AvalonEdit `TextDocumentSnapshot` cannot answer one
without materializing the whole document.

Done when a span-delegate constructor overload exists beside the unchanged string one, and a test shows that a
full scan through it allocates no per-line string.

### CORE-2 - Stateful backward search for `FindReplaceOperations`
**P3 · perf**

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

### CORE-6 - Comment-spacing policy
**P3 · feature · trigger-gated**

`LineCommentPlanner` fixes the "+1 space / remove one space" convention. Add an `insertSpace`-style option (VS Code parity) only when a
host needs non-default spacing; a model-only knob would be unproduced surface today.

### CORE-7 - Snapshot span access + resolver typing path
**P3 · perf · measurement-gated**

A span accessor on `ITextSnapshot` and a clamped caret threaded through the auto-closing resolver are the
hot-path items. `TextDocumentSnapshot` cannot answer a span without materializing the whole document text, so
the change needs a profile (and a per-implementation strategy) before promotion; it would otherwise regress
first-keystroke cost on large files. The accessor takes a default implementation over `GetText`, or goes on a
sibling interface a snapshot opts into, so an existing implementer compiles unchanged.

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

### CORE-16 - Bookmark sidecar cross-process coordination
**P3 · feature · trigger-gated**

Two processes saving one sidecar file are not coordinated. A save that finds the destination held open without
sharing fails, and otherwise the last save wins. A lock file would coordinate editing across processes; defer
it until a host asks for it. A lock file changes what a save writes and when it fails, so it is an opt-in
`BookmarkSidecarStore` option whose default keeps today's saves.

### CORE-18 - Text `ReadOnlySpan<char>` identifier overload
**P3 · perf · trigger-gated**

Add the span overload when the host expansion loop grows or profiling justifies it.

### CORE-24 - Dedicated-thread `IUiDispatcher`
**P3 · feature**

A console host or a test host that drives a library controller or `ProjectDiagnosticsSource` writes its own `IUiDispatcher` over a
background thread: a queue, a thread-affinity check and a timer that posts to the queue. The engine adapters cover the editors only.
Add one public implementation to `Nickelony.Toolkit.AsyncCoordination.Threading` that owns a thread, runs the posted work and the scheduled callbacks on
it, and stops with `Dispose`. Additive: no contract changes.

Done when a test posts, schedules and cancels a schedule on it, a call from another thread fails `VerifyAccess`, and disposal stops the
thread and rejects later posts the way the contract allows.

### CORE-28 - An `IUiDispatcher` for the toolkit dispatchers, without the editor packages
**P3 · feature**

The adapter from a WPF `Dispatcher` to `IUiDispatcher` ships inside the editor binding, so a host that takes
`Nickelony.Toolkit.Commands` and `Nickelony.Toolkit.Commands.Mcp` but has no code editor writes its own. A level editor did, to put the
handlers of an agent on its UI thread. Add one public adapter for WPF and one for Avalonia to a package that needs only
`Nickelony.Toolkit.AsyncCoordination` and the toolkit, and let the editor bindings use it so the code lives once. Additive.

Done when a test runs a command through a `CommandRunner` with each adapter on a thread that pumps its dispatcher, the handler runs
on that thread, a posted callback keeps its priority, and the editor bindings carry no copy.

## Nickelony.CodeKit.Documents, Nickelony.CodeKit.Documents.Views and Nickelony.Toolkit.QuickPick.Files

### WS-2 - Windows/macOS alias canonicalization
**P3 · feature**

8.3 short names, trailing dots or spaces, and NFC/NFD spellings still produce a second tracked document for one file. Documented as
spelling-based identity with host responsibility for canonicalization; an optional alias normalization profile would ride a future
path-policy seam.

### WS-4 - Async local file-system I/O
**P3 · perf · watch**

`LocalDocumentFileSystem` uses synchronous `System.IO` probes (`File.Exists`, `Directory.Exists`,
`File.Move`) inside task-returning members; on slow network shares this can block pool threads. Revisit when a
host targets remote shares. `File.Move` has no async counterpart, so the pass moves the blocking calls off the
caller's thread inside the same members, and the seam keeps its signatures and results.

### WS-5 - Real permission-denied integration test
**P3 · test**

Unit coverage simulates `UnauthorizedAccessException` on the read paths and descendant captures. A Windows ACL-based integration test
(deny-read directory) would validate the `AccessDenied` mapping against a real file system; environment-dependent, so it lands with a CI job
that can arrange denied access.

Done when a CI job arranges a denied directory and the `AccessDenied` mapping test passes there.

### WS-8 - Save-as validation order
**P3 · perf**

`SaveAsAsync` captures and hashes the source (and the destination for a second path) before
`WriteReplacementAsync` encodes the content, so unencodable content pays two whole-file hashes before
`InvalidEncoding`. Reorder only together with an encode-once refactor of the write path; the current order is
pinned by `SaveAs_UnencodableContent_ReportsInvalidEncoding`.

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

### WS-18 - Workspace enumeration API
**P3 · feature**

`IDocumentReader.GetSnapshotsUnderDirectory` enumerates documents only under one directory. Add a
member that returns every tracked document when a host flow needs it (close-all, multi-volume workspaces). The
member takes a default implementation on `IDocumentReader`, or goes on a sibling interface, so an
existing implementer compiles unchanged.

### WS-23 - View-issue reason vocabulary
**P3 · decision**

A `DocumentViewSynchronizationIssue` carries the failure a view reported, but a view blocked purely
by state (pending edits or a conflict) reports no failure, so a host cannot distinguish the two blocking
reasons without probing the view itself. A reason vocabulary would touch every reporting site, and the host
owns the views. It would be a new member of the issue beside `Failure`, which keeps its meaning.

### WS-24 - Per-view dispatch affinity
**P3 · feature**

The coordinator takes one `IUiDispatcher`, so a multi-window host whose views live on several UI threads must run one
coordinator per store and thread (the constructor remarks document that the dispatcher hosts every thread-affinity
decision and that one coordinator coordinates one store). An additive overload that asks a dispatcher per view can be
considered if such a host adopts the package.

### WS-26 - Remaining peer-copy allocations
**P4 · perf**

`ViewTracker.GetPeers` still copies for each phase of delete, directory delete and directory rename (blocking
check, guard capture, sweep, report). Capture once per operation if a hot host profile shows it.

### WS-27 - View enumeration API
**P3 · feature**

There is no way to ask the coordinator which views are attached to a document (`GetAttachedViews(documentId)`
/ `IsViewRegistered(view)`); only the internal `ViewTracker` answers it. Add it when a multi-window host
needs it, as `IDocumentViewCoordinator` members with default implementations or on a sibling interface, so an
existing implementer compiles unchanged.

### WS-29 - Async-capable view contract
**P3 · feature**

Add a `Task`-returning member set, or an `IDocumentViewAsync` sibling interface, so a host whose editor applies snapshots
asynchronously need not block inside a dispatched action. Additive.

### WS-30 - Cheaper file stamps
**P3 · perf**

Introduce an mtime+size fast path for `FileStamp` with the SHA-256 hash as the disambiguator. No
public-surface change; the hash is retained because it detects a rewrite that keeps the previous last-write
time. A hash-free mode with documented weaker conflict detection would also spare hosts a decorator, but it
needs an answer for `ReplacementStateUnknown` classification when the content hash is absent.

### WS-36 - `DocumentViewCoordinator` view-id reuse
**P4 · perf**

Reuse the registration state so a `ViewIdReader.Read` call does not re-compose the view id; requires threading
registration state through `ViewTracker.GetPeers`, `GetPeersByDocumentKey` and `GetRegisteredViews`, plus
`ViewSnapshotPair` and the failure collectors.

### WS-47 - Move the attached-document queue out of `ViewTracker`
**P3 · refactor**

`ViewTracker` tracks the views by instance, view id and document, and it also keeps the attached documents and queues their changes,
because a registration and the change it causes must be ordered under one lock. Move the attached-document entries and the change queue to
an internal collaborator that the tracker calls under the same lock, so each type does one job and the queue order stays the operation order.

Done when `ViewTracker` holds no attached-document state, and the attached-document tests pass unchanged.

### WS-48 - Release a tracked document
**P2 · feature**

`IDocumentStore` opens a document on demand and has no member that stops tracking it, so a document that
`WorkspaceEditApplier` opened for an edit, because no view showed it, stays tracked with its text in memory until the store
is disposed. A host that applies many edits grows the store with every document they touched. Add a release that stops
tracking a document no view is attached to, and that refuses a document with unsaved changes through its outcome. A host
can implement the interface, so the release is a sibling interface that `DocumentStore` implements, and the
applier releases only through a store that implements it.

Done when a document an apply opened can be released, a release of an attached or a dirty document is refused with its
own outcome, and each case has a test.

### WS-49 - Commit the unattached documents an apply changed
**P3 · feature**

An edit that `WorkspaceEditApplier` applies to a document no view shows leaves the change in the store and nowhere a user
sees it, so every host saves those documents itself, as the sample's `SampleDocuments.ApplyEditAsync` does. Add an
option of `WorkspaceEditApplierOptions` that commits each unattached document the apply changed, and a member of
`WorkspaceEditApplyResult` that lists the documents it committed, apart from the ones it changed.

Done when the option commits only the unattached documents the apply changed, the result names them, a failed commit is
reported without undoing the other replacements, and each case has a test.

### WS-50 - Find in files
**P3 · feature**

A Find in Files panel needs a workspace search: a literal or regular-expression query with case and whole-word
options, include and exclude globs, the unsaved text of open documents in place of the disk, results streamed per
file with the line, the character and a preview, a bound on the files and the matches, cancellation, and a replace
that applies through the view coordinator as one change per file (reviewable through AGENT-2 when that exists).
Agents bring their own search, so this serves the user's panel.

Done when a test searches a folder with an unsaved open document, an excluded folder and a binary file, streams the
results, cancels a long search, and replaces across two files, and a live drive of both sample heads searches the
sample folder.

### WS-51 - Honor `.gitignore` in the quick-open file list
**P3 · feature**

The file list leaves out the folders and files that `ExcludeGlobs` names and nothing else, so a folder that a repository ignores, such as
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

The file list reads the local disk through `Directory.Enumerate` and a `FileWatcher`, while the document store reads through
`IDocumentFileSystem`. A host with a virtual or remote file system lists nothing. `IDocumentFileSystem` has no enumeration or watch
member and a host implements it, and `Nickelony.Toolkit.QuickPick.Files` may not reference `Nickelony.CodeKit.Documents`. So define
enumeration and watching as interfaces in a package both can take, such as a `Toolkit` leaf, which a host's `IDocumentFileSystem`
implementation also implements. Let the provider take one through an init-only property of `FileQuickPickOptions`, use it for the
enumeration, the existence checks and the watcher, and keep the local disk as the default.

Done when a test lists, follows and opens files of an in-memory `IDocumentFileSystem`, and the default behavior is unchanged.

### WS-55 - One watch supervisor for the quick-open file list
**P3 · refactor**

`RootFolderWatchSupervisor` starts a watcher per root, replaces one that failed and reconciles by walking the root again,
which is the job of the public `FileWatchSupervisor`, with a different retry rule. Build the file list on
`FileWatchSupervisor` with a reconcile that walks the root, or state on the type why the list needs its own retry on the
next query.

Done when the file list uses `FileWatchSupervisor` or the type states the reason, and the quick-pick tests pass.

### WS-56 - An editor-backed document view in each binding
**P3 · feature**

Every host writes the same `TextEditor`-backed subclass of `DocumentTextViewBase`: `IsReadOnly`, `Text`,
`ReplaceContent`, and `TextChanged` forwarded to `HandleTextChanged`, as the samples' `SampleDocumentView` does. Ship
it once per binding, which needs a binding package that references `Documents.Views`; the tier rules of the architecture
guide decide whether that is an optional adapter package or a folder of the binding.

Done when both bindings ship the view under the tier rules, the samples use it, and the shared editor test tree pins a
typed edit, a replacement and the read-only state.

### WS-60 - Run the file-link tests of the document store
**P3 · test**

`LocalDocumentFileSystemTests.Links.cs` writes onto and moves a file symlink, and those tests skip where the process
may not create a link, so no run has executed them. The `linux` job runs the Documents suite, and a Linux runner may
create links, so its first run is the first that can pass or fail them. If `File.Replace` follows a symlink at its
destination on Windows, the write test fails there, and the sentence of `docs/DocumentStoreGuide.md` that says writes
do not follow symlinks needs a platform qualifier.

Done when a run that may create links passes those tests, and a test fails if a file write or a file move follows the
link.

### WS-61 - An atomic file writer outside the document store
**P3 · feature**

`AtomicFileWriter` in `Nickelony.CodeKit.Documents` flushes a staged file to the device and publishes it with a
replace or a move, so the destination is always whole. TombLib's `Prj2Writer` and `Wad2Writer` delete the original and
then move a `.tmp` file in, so a crash between the two leaves no file under that name. The writer is internal, so it can
move into a `Nickelony.Toolkit.*` package that Documents references with no break, but it needs a result type free of
`FileStamp` first. `SidecarLineFile` in `Nickelony.CodeKit.Editor` stages the bookmark sidecar in a temporary file and moves
it into place with its own code, a second copy of the same publish that the Toolkit package should serve. Additive.

Done when an application with no code editor can write a file through the Toolkit package, `Nickelony.CodeKit.Documents`
and the bookmark sidecar use it, and a test shows that a write which fails before the publish leaves the old file whole.

### WS-63 - Split the large collaborators of the document store and group its folder
**P4 · refactor**

- `DocumentPersister` holds the reload flow beside the save flow, and `DocumentRelocator` holds the delete beside the rename
  and the save-as; extract a `DocumentReloader` and a `DocumentDeleter`.
- `DocumentReplacementApplier.ApplyCoreAsync` and `DirectoryOperationRunner.RenameAsync` each run every step of every target
  in one method; extract the step of one target.
- The `Store/` folder keeps its collaborators flat; group them in internal sub-folders, which S1 lets keep the namespace.
- `DocumentStoreTestHooks` carries `IsStateLockHeldByCurrentThread`, a state probe, on the hook type, where T1 allows an
  internal read-only state property of the store.
- `FileStampReader` and `FileSnapshotWalker.TryCreateEntry` of the file-watching package both read the stamp of a file; keep
  one, or state why they differ (WS-30 covers speed only).

Done when each item above is done and the store suites pass unchanged.

### WS-64 - Group the collaborators of the view coordinator and give its dispatch delegate a name
**P4 · refactor**

- `Nickelony.CodeKit.Documents.Views` keeps a few files in a `Collaborators/` folder at its root and most of its
  collaborators in `Coordination/Collaborators/`; merge the two folders, or name them so they tell apart.
- `Func<Action, Task>`, the delegate that runs a view action on the dispatcher, is passed to the collaborators of
  `DocumentViewCoordinator` that run a view action; give it an internal type, such as `ViewActionDispatcher`.

Done when each item above is done and the view suites pass unchanged.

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

## Nickelony.CodeKit editor bindings (Wpf and Avalonia)

### EDITOR-1 - Code-action document text copy
**P2 · perf**

`CodeActionSelection` carries a document snapshot, so a settled request whose builder reads no text copies
nothing. A builder that builds a `CodeActionRequest` reads the text with `GetText`, which copies the whole
document once per settled request because `CodeActionRequest.DocumentText` is a string. A one-off measurement
on a real `TextDocument`, not reproducible in the repository, puts the copy at ~2x the UTF-16 size (24.4 MB
and 7.0 ms over 100,000 lines). Negligible below ~1 MB. `CodeActionRequest` keeps `string DocumentText`; a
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

### EDITOR-8 - Eager bookmark-anchor release on document swap
**P4 · bug · trigger-gated**

Stale anchors keep the previous document alive until the next mutation; reads stay side-effect free by design and `IsBoundToCurrentDocument`
guards persistence. An explicit rebind or a swap notification lands with the first host that swaps documents without mutating bookmarks.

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

### EDITOR-19 - Semantic-token model revision
**P3 · feature · trigger-gated**

`SemanticTokensColorizer` anchors a set to the document when it is applied, so a set that a source computed for
text older than the document paints at its offsets in the newer text until the next set. It also clips
multi-line tokens to their start line and needs `Rebuild()` after theme changes. A set that carries the document
version it was computed for would let the colorizer map it through the edits since, as VS Code's
`ModelSemanticColoring` does, and paint-time style resolution behind an opt-in option would make the rebuild
unnecessary while `Rebuild()` stays callable. The additive form of the version is a sibling interface of
`ISemanticTokensSource` that a source implements to name the version, plus a new event-args type or an optional
init-only property on `SemanticTokensUpdatedEventArgs`; the colorizer reads the sibling with a type test. Adopt when a source can name the version of its tokens, or when a
multi-line-token or theme-switch complaint arrives.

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
the platform's terminator, and the view then publishes the style of the text. Add a binding call that makes the editor use a given
style for the line breaks it inserts into a text with no terminator, by replacing the inserted terminator inside the undo step of
the Enter or the paste, and state how long it lasts with the editor.

Done when Enter and a paste in an empty document insert the chosen terminator in both bindings as one undo step, covered by a test
in the shared editor test tree.

### EDITOR-133 - An overview ruler beside the vertical scrollbar
**P3 · feature**

A host sees diagnostics, unsaved changes, bookmarks and search hits only for the lines on screen. Add an overview ruler that
draws a mark for each marked line over the height of the whole document and a band for the viewport, and scrolls the editor on
a click or a drag through `EditingSeam.SetScrollOffset`. The ruler reads its marks from `ILineStatusSource`, so the change and
bookmark trackers feed it unchanged, and diagnostics and find results each need an adapter onto that contract. The line to
pixel mapping comes from the engine's `TextView` (the visual top of a document line over the document height), so folding and
word wrap need no rule of their own. Keep the mapping and the mark merge engine-free in a shared body, with a thin drawing half
per binding, as the line-status margins are built. Neither engine has a right-hand margin collection, so the item decides
between a control the host places beside the editor and a template that puts it next to the scrollbar, and states the choice.

Done when both bindings ship the ruler with a mark color per source, the samples show it, and a test in the shared editor
test tree pins the line to pixel mapping with a folded region and the scroll a click produces.

### EDITOR-134 - A code minimap on the overview ruler
**P4 · feature**

VS Code's minimap draws the document in miniature so a reader can spot its shape and jump to a region. Add it as an option of
the overview ruler of EDITOR-133: an engine-free model turns each line into colored runs, and each binding paints them into
a cached `WriteableBitmap` and repaints only the lines an edit or a retokenization touches. The TextMate colorizer colors only
the visible lines, so the colors come from the tokens of the session's internal TextMate model for every line, and a document
without a grammar paints its text in one color. State the cost bound on the option: the paint is incremental, and a document
past a stated line count paints uncolored blocks.

Done when both bindings paint the minimap with TextMate colors, an edit repaints only the lines it touched, and a test pins
the run model and the incremental repaint.

### EDITOR-135 - A find controller and a find bar
**P3 · feature**

`Editor.FindReplace` matches a `SearchQuery` over a string, and everything above that is host code: the samples'
`SampleSearch` writes next and previous with wrap-around, the match highlights, the "n of m" counter and replace-current
by hand. Its replace-all swaps the whole text, which drops anchors and bookmarks and leaves a coarse undo step.

- **Controller.** Add an engine-free find controller that holds the query, the scope (the document or the selection), the
  current match and the counter, and does next and previous with wrap, replace-current, and replace-all as one change of
  one edit per match (C15). It reuses `RegexCache`, so typing does not recompile the pattern.
- **Bindings.** Each binding gets a renderer that highlights every match and marks the current one, and a skinnable find
  bar with one body under `shared/Editor/`. The item decides between that bar and a skin of the engines' own
  `SearchPanel`, which ignores the query model and the theme, and states the choice.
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
presenter's `Margin`, set `OpensOnLeftClick` to `false` and never call `TryOpenMenu`, but the margin then
reports no click: the host hit-tests the margin to learn which line was pressed and draws its own popup from
`Actions` (the editor language-features guide documents `Actions`). When a second consumer needs a different
popup, add a menu interface that the presenter takes through a new option, with today's `ContextMenu` as the
default, and a new margin event that reports the pressed indicator line.

### EDITOR-28 - Wide rendered content is clipped
**P3 · design**

The viewer disables horizontal scrolling by design (the plain-text fallback relies on it to honor the theme
width), so a table wider than the theme limit - or an unbreakable run WPF cannot wrap - is clipped with no way
to scroll to it. Evaluate a strategy (table column caps, cell-level wrapping, or a horizontal scrollbar)
before hosts render arbitrary wide content. Each changes what a host sees, so the chosen one is an opt-in
`MarkdownRenderOptions` member whose default keeps today's clipping.

### EDITOR-29 - Optional document cache
**P4 · perf**

Every entry point re-parses and re-builds the document. Hosts that re-render identical content could benefit from a small bounded cache
keyed by content identity plus theme and options identity. Measure first.

### EDITOR-30 - Interactive-content keyboard verification
**P4 · test**

The suite pins that `AllowContentInteraction` makes the viewer selectable/focusable and openable hyperlinks focusable; actual Enter
activation and tab order come from WPF's hyperlink behavior and should be verified visually when a document-style host adopts the option.

Done when Enter activation and tab order are verified on a document-style host.

### EDITOR-33 - Keyboard access for embedded code blocks
**P4 · feature**

Embedded blocks are never focusable, so keyboard copy is unavailable; the host presents its own editor through `CreateCodeBlockEditor`. Add
an opt-in only with a concrete host requirement.

### EDITOR-34 - Highlighting-name scan
**P4 · perf**

`FindDefinitionByName` linear-scans the registered definitions for definitions AvalonEdit's case-sensitive name lookup misses. Negligible
per code block; add a cache only if a host renders many unresolved-language blocks and measures the cost.

### EDITOR-35 - Line-height fallback probe
**P4 · test**

`GetEditorLineHeight` falls back when `TextView.DefaultLineHeight` is not usable: on WPF it measures a
`FormattedText`, and AvaloniaEdit uses a font-size ratio. The fallback is defensive and has no test because
the engine always reports a positive height. Verify or simplify when a measurement-related issue next
surfaces.

Done when a test covers the fallback, or the fallback is removed.

### EDITOR-37 - Per-block rendering resilience
**P3 · bug**

`MarkdownRenderer.CreateContent` and `CreateContentTree` catch a rendering failure for the whole document in
the shared render pipeline and replace it with plain text, so one unsupported or throwing node costs the
entire tooltip. When a host reports content that degrades, add per-block rendering with a per-block fallback
as an opt-in `MarkdownRenderOptions` member whose default keeps the whole-document fallback, or report a
structured failure through a new member; `CreateContent` and `CreateContentTree` keep their results.

Done when a host that opts in keeps the blocks around a throwing node, and a host that does not still gets the
plain-text fallback, covered by a test.

### EDITOR-38 - Inline-code selection fidelity
**P3 · bug**

Inline code renders as an `InlineUIContainer` (a chip), so it sits outside the document's text range: with
`AllowContentInteraction` enabled, select-all and copy omit inline-code text and the selection skips over the
chip. The alternative (a styled `Run`, as Markdig.Wpf uses) trades the chip for selectable text, which changes
what a host sees, so it is an opt-in `MarkdownRenderOptions` member whose default keeps the chip; revisit when
an interaction-enabled host reports the gap.

Done when the opt-in member renders inline code as selectable text that copy includes, and the default still
renders the chip, covered by a test.

### EDITOR-39 - Code-block pre-measure cost
**P4 · perf**

`MarkdownCodeBlockFactory.CreateCodeBlockElement` lays out the editor's text view at creation to pin the
clamped height, and a single extremely long wrapped line is fully formatted by that measure. Measure lazily,
keeping the clamped height a host sees, if a host feeds pathological single-line code; a cap on the measured
height changes that height, so it would be an opt-in option whose default keeps today's measure.

### EDITOR-41 - Page-scroll wheel mode coverage
**P4 · test**

`MarkdownScrollChaining.WheelStep.FromDelta` classification is unit-tested, but real page-mode scrolling depends on the machine's
`SystemParameters.WheelScrollLines = -1` setting and cannot be automated here. Re-verify manually before shipping a wheel-behavior change.

### EDITOR-44 - Snapshot through a document snapshot plus line ranges
**P3 · perf**

The line list keeps a full copy of every line text so the tokenizer thread never reads the UI-thread document; the established
AvaloniaEdit.TextMate integration stores per-line ranges and reads text through `TextDocument.CreateSnapshot()`, avoiding the extra full
copy at the cost of per-read allocations. Worth revisiting only if a host reports snapshot memory pressure on very large documents.

### EDITOR-47 - Viewport-priority tokenization
**P3 · perf**

Coloring follows the model's background pass in document order, so a region scrolled into view can stay base-styled until the pass reaches
it. Prioritizing the viewport needs a scheduler change in TextMateSharp (`ForceTokenization` must not race the tokenizer thread); revisit if
a host reports visible latency on large freshly opened documents.

### EDITOR-48 - One derived-typeface cache for the TextMate and semantic-token colorizers
**P3 · refactor**

`TextMateTypefaceCache` (the TextMate binding packages) and `DerivedTypefaceCache` (the LanguageFeatures binding packages) are two internal
copies of one cache of the typeface that a style's bold and italic settings derive from a base typeface, because a shipped package reads no
other package's internals. Make it one public type next to `TextRunStyleApplier` in `Nickelony.CodeKit.Editor.Wpf.Rendering` and
`Nickelony.CodeKit.Editor.Avalonia.Rendering`, with a direct test, and delete both copies.

Done when one cache serves both colorizers and neither internal copy remains.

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
`TextDecorations.Underline` and `Cursors.Hand`/`Cursors.Arrow`, and derives `Focusable` from
`AllowContentInteraction` alone.

Done when the link underline, cursor and focusability are `MarkdownRenderOptions` members, with today's values
as the defaults.

### EDITOR-59 - Enable Markdown task lists and footnotes
**P3 · feature**

The narrow Markdig pipeline renders task-list items and footnotes as literal text. Enabling the extensions
changes what a host sees, so each is an opt-in `MarkdownRenderOptions` member whose default keeps today's
literal text.

Done when a Markdown test shows task-list items and footnotes rendered with the options set, and as literal
text without them.

### EDITOR-60 - Lighter Markdown code-block presenter
**P4 · perf · watch**

`MarkdownCodeBlockFactory` instantiates a full AvalonEdit `TextEditor` per code block inside a non-virtualized
`BlockUIContainer`; consider lazy materialization, which keeps the editor a host receives, or a lighter
presenter, which changes it and is therefore an opt-in option whose default keeps the editor.

### EDITOR-62 - Diagnostics underline geometry options
**P3 · feature**

`DiagnosticsRenderer` fixes the squiggle shape and the severity-to-shape mapping; expose geometry/amplitude
(or a per-severity shape delegate) as new options whose defaults draw today's shapes, while keeping the pens
themable.

### EDITOR-64 - Single palette seam for sample visuals
**P3 · refactor**

`BookmarkMargin`, `ChangeMarkerMargin`, and `DiagnosticsRenderer` ship sample brushes as defaults; add one documented palette seam so a
theme host overrides once.

Done when one documented palette type overrides the sample brushes of each visual that uses them.

### EDITOR-67 - Expose Markdown block-layout geometry as theme members
**P3 · feature**

`MarkdownLayout` (the block measurements both emitters read) and `MarkdownCodeBlockFactory` hard-code the
corner radius, border, quote-bar thickness, list indent, and table/inline-code padding; surface the most
opinionated ones on `MarkdownRenderTheme`, which both bindings share, so a host can restyle the content
without forking the emitter.

### EDITOR-68 - Non-activating completion popup via a WPF `Popup`/`ToolTip` host
**P3 · refactor**

`CompletionWindowInterop` hooks `WM_MOUSEACTIVATE` and the controller manually routes list clicks; a
`Popup`-hosted (non-activating) list would remove both the interop and the click handler. It would also
replace the `CompletionWindow` that the public `CompletionPresenterHooks.ConfigureWindow` hands to a host, so
it is an opt-in presenter beside today's window, which stays the default.

Done when a host that opts into the `Popup` presenter gets a non-activating list without the interop, and a
host that does not still receives the `CompletionWindow` through `ConfigureWindow`.

### EDITOR-69 - TextMate typeface cache key robustness
**P4 · perf · watch**

`TextMateTypefaceCache` keys on the base typeface and the bold and italic flags. Key on the `(FontFamily,
Style, Weight, Stretch)` tuple if AvalonEdit ever returns fresh instances per paint (add a regression assert).

### EDITOR-72 - Completion window sizing by real measurement
**P2 · refactor**

The default values of `CompletionWindowOptions` (the horizontal chrome, the maximum height, and the icon and
detail widths) size the completion window. Measuring the real item containers (or size-to-content) would let
template, font and DPI changes adapt without a constant change, but it would replace the public
`CompletionWindowOptions` defaults, so it is an opt-in sizing mode beside today's. The current sizing
(`CompletionWindowSizing.MeasureRequiredWidth`) is a template-profile policy with replacement seams, and it
stays the default.

Done when a host that selects the measured mode gets a window sized from its item containers, and the default
sizing is unchanged, covered by a test.

### EDITOR-77 - `BookmarkTracker` O(n^2) restore + per-toggle allocation
**P3 · perf**

Replace the per-line linear `FindBookmarkAnchor` with a single pass/sorted set, and drop the per-toggle `HashSet<int>` allocation in
`PruneInvalidAnchors`.

### EDITOR-79 - `DocumentLineStateCache` incremental line map
**P3 · perf · watch**

Avoid re-splitting snapshot text by maintaining an incremental line map (as `UnsavedChangesTracker` does). The materialization cost (a
snapshot line read forces a full text copy once per recomputing burst) is documented on the type and pinned with a deletion-burst test, but
the incremental line map stays open here.

### EDITOR-81 - Remaining test-coverage residuals
**P4 · test hygiene**

Still unexercised: the scroll-bar press (needs a templated editor) and the off-thread affinity guards of the
members of `CompletionPresenter`.

### EDITOR-83 - Markdown link accessibility
**P3 · feature**

`MarkdownLinkElement` is a plain `TextBlock` with no automation peer, so screen readers see text, not a link;
the WPF sibling uses a `Hyperlink`, which exposes a link role. Add an automation role/peer, or document the
limitation.

Done when `MarkdownLinkElement` exposes a link automation role, covered by a test.

### EDITOR-89 - Unify the two TextMate cache eviction policies
**P4 · refactor**

`TextMateTypefaceCache` clears wholesale at its 64-entry bound, while `TextMateScopeResolver` trims to a
low-water mark under a 4096-entry bound. Unify the two, or document why they differ. The resolver's trim
evicts in dictionary enumeration order, so the evicted set is not deterministic; make eviction deterministic
only if a consumer needs it. The bounds become configurable only when a consumer needs configurable limits.

### EDITOR-97 - Code-block editors in the tab order
**P4 · feature**

The AvaloniaEdit viewer sets `IsTabStop` from `AllowContentInteraction`
(`src/CodeKit/Avalonia/Nickelony.CodeKit.Markdown.Avalonia/MarkdownRenderer.cs`), but the code-block editors
never take a tab stop. `MarkdownCodeBlockFactory` (`shared/Editor.Markdown/MarkdownCodeBlockFactory.Common.cs`) sets
`IsTabStop = false` on the editor and its text area. Decide whether a host needs code-block editors in the tab
order; if it does, add an option on `MarkdownRenderOptions`.

### EDITOR-103 - Avoid the per-probe `TextSegment` allocation in `AutoClosingService.IsRangeEditable`
**P3 · perf**

A `TextSegment` is allocated per probe; reuse one or probe without materializing a segment.

### EDITOR-110 - Re-enable the completion tooltip when AvaloniaEdit exposes it
**P3 · feature · trigger-gated**

The Avalonia binding builds no tooltip pipeline, because AvaloniaEdit's completion window publishes no tooltip member; the window shows an item's
`Description` in its own tooltip, so an Avalonia host sees a Markdown documentation as raw text. When the engine
exposes one, add to the Avalonia binding what the WPF binding declares for it, so that the Markdown renders there too: `CompletionTooltipPresenter`, `CompletionTooltipTheme`,
`CompletionTooltipResolver`, the `TooltipTheme` option, the `ConfigureTooltip`, `ResolveDescriptionAsync` and `BuildMarkdownContent` hooks, and
`CompletionPresenter.IsTooltipSupported`, and drop their rows from the parity allow-list. The presenter shows a Markdown documentation of the
default adapter as the element that `BuildMarkdownContent` builds, as the WPF presenter does, and it does so in the selection change that
follows the engine's own handler, so the raw Markdown is never drawn. Without a `ResolveDescriptionAsync` hook it also resolves the selected
item of the default adapter through the item's own resolve callback, and it builds the element once per documentation. The `CompletionPresenter` engine halves already
route every tooltip call through partial methods that the Avalonia half leaves empty.

AvalonEdit has the same constraint for its own tooltip, which is shared through the
`CompletionTooltipPresenter` remarks. When AvalonEdit exposes its tooltip publicly or upstream a public
details member, add a single-owner design in which the presenter owns the content, as an opt-in option:
`Description` keeps its value unless a host opts in, and only then is it `null` while a resolver is
configured.

Done when the Avalonia binding shows a completion tooltip through the members above, a Markdown documentation
renders as the built element in it, and the opt-in single-owner mode leaves `Description` unchanged for a
host that does not select it, covered in both bindings.

### EDITOR-114 - Cover the WPF press handler with a hit position
**P4 · test**

`LineStatusIconMarginBase.OnMouseLeftButtonDown` takes the click position from `e.GetPosition(this)`, and a
synthetic `MouseButtonEventArgs` reports the physical cursor instead of a chosen point, so no WPF test presses
a hosted margin over a line: the handler's `Handled` result is untested when a line resolves, both when the
click action handles the press and when it does not, while the click path itself is covered through
`TryHandleClickAt`. The AvaloniaEdit suites cover the handler because the event carries the position. Move
the real cursor over a topmost host window and send the press, without a test hook in product code.

Done when a WPF test presses the left button over a line of a hosted margin and asserts that the event is
handled, and that a press the click action declines stays unhandled.

### EDITOR-138 - Group the binding `Completion/` folder as Controllers does
**P4 · refactor**

The `Completion/` folder of each language-features binding holds about twenty files flat, while `LanguageFeatures.Controllers`
keeps its commit and snippet files in the `Commit/` and `Snippets/` subfolders of its `Completion/` folder. Mirror those
subfolders as internal-only folders of the bindings.

Done when the binding's commit and snippet files sit in the subfolders that Controllers names.

### EDITOR-139 - A hover popup the pointer can enter, and a pointer anchor
**P3 · feature**

The hover popup closes when the pointer leaves the text area and does not track the pointer over itself, and
`HoverPresenter` anchors it below the line of the hover range, not at the pointer. A host whose hovers hold links or
text to select must replace the presenter. Add init-only members to `HoverPresentationOptions`, one that keeps the popup
open while the pointer is over it and one that anchors it at the pointer, both defaulting to today's behavior. A drive of
both sample heads decides first whether moving the pointer onto the popup counts as leaving the text area.

Done when a drive of both sample heads moves the pointer from a hover target onto the popup and reads it, the popup
closes once the pointer leaves both, and a test pins each default.

### EDITOR-140 - UI Automation names for the Avalonia menu items
**P3 · feature**

A drive of the Avalonia sample that read the window through UI Automation found the menu items without a name, while
the palette rows carry one (`Title, Category, Shortcut`). A screen reader and a drive tool cannot tell the items apart.
The sample builds each menu header as an `AccessText`, which is the first suspect; the cause has not been confirmed. The
code-action menu of the binding uses the standard `MenuItem` container and needs the same check.

Done when a test reads the automation name of each menu item of the Avalonia sample and of a code-action menu, and the
name is the caption without its access key.

### EDITOR-142 - Line-status and icon internals of the bindings
**P4 · refactor**

- `LineStatusInvalidationGate` is described as owning the change-source subscription and the coalesced invalidation state
  machine, which K6 reads as two jobs; split the subscription from the state machine, or describe the one job.
- `LineStatusMarginBase.GetEffectiveMarginWidth` reads `GetArrangedWidth()` twice; read it once into a local.
- `DiagnosticsGeometrySeam` carries the squiggle geometry across the bindings, while `BookmarkMargin` in both bindings and
  the Avalonia `CodeActionMargin` each build their own icon geometry in a private `CreateIconGeometry`; take the icon
  geometry through a seam too, or say why each stays.

Done when each item above is done, the binding parity guards pass, and the line-status suites pass unchanged.

### EDITOR-143 - The sample host: split the workbench and name its types for their concepts
**P4 · refactor**

- `SampleWorkbench` is one very large file beside a partial for the agent commands; split the rest by the contract it
  serves, as C10 says.
- `SampleDocumentView`, `SampleMarkdownPreview` and `SampleTrashFileSystem` implement library contracts, so N4 names each
  for its concept.
- `SampleLineStatus` calls `SetBaseline` after each save, and `SampleDocuments.ObserveReloads` tells the editors when disk
  text replaced theirs, so every host that shows change markers writes the same wiring. Add a way for the unsaved-changes
  tracker to follow the saved text of a document snapshot, and use it in the sample. Additive.
- The Markdown content-model types are public for a host with its own emitter, yet no sample has one, so their rows in
  `PublicSurfaceGuardTests` stand on a scenario alone; add a sample emitter, or re-justify the rows.

Done when each item above is done and the sample suites pass unchanged.

### EDITOR-144 - The placeholder text of a Markdown image is an option
**P4 · feature**

`MarkdownDocumentModelBuilder` uses the literal `image` as the text of an image that has no URL, so a host cannot localize
or restyle it. Add an init-only member of the render options that holds the text and defaults to `image`. Additive.

Done when a test renders an image with no URL under the default and under the option.

## Nickelony.CodeKit.LanguageFeatures and Nickelony.CodeKit.LanguageFeatures.Controllers

### INTEL-1 - Snippet parser linearization
**P3 · perf**

`SnippetExpander` has a quadratic worst case: a run of unterminated `${` before a trailing `}` rescans the
suffix (`AppendExpanded`, `FindConstructEnd`, `AppendUnclosable`), and sparse same-range close braces need a
memoized "no `}` to the right" boundary. Fold the scans into one stack-based scan-and-emit pass, keeping
`Expand`'s signature and behavior and the documented LSP snippet subset.

Done when a benchmark or test with an adversarial unterminated-`${` input shows the expander's cost grows
linearly with the input length.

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
into a read-only snapshot). An internal ownership-taking path would remove one array copy per group.

### INTEL-12 - `CompletionItemKind.FromIdentifier` allocation
**P3 · perf · measurement-gated**

An unknown identifier allocates a fresh instance per call; the equality-based design makes this harmless, but a parse-heavy provider could
intern non-well-known results if profiling justifies it.

### INTEL-13 - Snippet grammar consolidation
**P3 · refactor**

The expander is a deliberately bounded, tolerant subset, pinned by corpus tests. Reusing an established parser
(or extending the subset to mirrors and variable resolution) lands only when a host needs more than the
documented grammar. A construct outside the subset expands literally today, so a wider grammar is an opt-in
overload of `Expand` whose existing form keeps the documented subset.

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

Done when a test parses each known trigger name through `FromIdentifier` and gets the same trigger back.

### INTEL-21 - Optional fuzzy completion scoring
**P3 · feature**

`CompletionFilter.FilterByWord` keeps an item only when its `FilterText` contains the typed word as a
case-insensitive substring, so a server that ranks by fuzzy match, such as LuaLS, loses the items that hold the word
only as a subsequence. A host can pass its own `CompletionItemFilter` to the kernel, but the editor list may filter the
same items again against `ICompletionData.Text`, and no public option reaches that second filter. Keep the substring
filter as the default, add `CompletionFilter.FilterByFuzzyWord` over `Nickelony.Toolkit.FuzzyMatching`, which the Controllers
package already references, and state the pairing in the language-features guide. Read the engines' list filter
first: if it drops the items the kernel kept, add an init-only window option that leaves the narrowing to the kernel.

Done when a test shows the fuzzy filter keeping a subsequence match that the default drops, a binding test shows the
window keeping that item, and the guide shows the pair.

### INTEL-23 - `CompletionItem` ordering helpers
**P3 · feature**

Add optional comparer helpers that derive ordering from `SortText`, so a host cannot let `Priority` drift from it. Additive.

Done when a comparer derives ordering from `SortText`, covered by a test.

### INTEL-28 - Snippet placeholders through `AdjustInsertion`
**P3 · feature**

A host whose `CompletionItemAdapterHooks.AdjustInsertion` changes the text of a snippet gets a plain-text commit and
no tabstop navigation, because the snippet path runs only while the adjusted text equals the expansion's text:
the placeholder ranges describe the text the hook received (the Snippet commits section of the
language-features guide). A host that indents the continuation lines of a multi-line snippet there loses the
tabstops of every such snippet. Let a `CompletionInsertion` carry the placeholders remapped to the adjusted text,
so a host that rewrites the text keeps the navigation. Additive: an insertion without placeholders keeps the
current rule.

Done when an `AdjustInsertion` that indents a multi-line snippet and returns the remapped placeholders commits a
snippet whose tabstops Tab steps through, covered by a test in both bindings.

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
feature, and nothing renders one. Add an engine-free `IInlineCompletionProvider` (a request with the document text,
the caret and a trigger kind; items with an insert text and a range), the LSP `textDocument/inlineCompletion`
request in the client and the provider, a controller that asks after a typing pause, cancels on the next keystroke
and drops an answer for text that has moved on, and a presenter per binding that draws the text without changing the
document, accepts it in one undo step (Tab, or Ctrl+Right for one word), and steps between alternatives. An open
completion window takes Tab first. The additive form of the provider side is a sibling interface that
`LanguageServerFeatureProvider` also implements, read with a type test, and not a new base of
`ILanguageServerFeatureProvider`.

Done when the controller is tested without UI (debounce, supersession, a stale answer dropped), the presenter is
tested in both bindings (draw, accept, accept a word, dismiss, undo), a fake server answers
`textDocument/inlineCompletion`, and a live drive of both sample heads shows a suggestion from a scripted provider.

### INTEL-32 - Symbol modes: the symbol at the caret and streamed workspace results
**P3 · feature**

The `@` mode of VS Code starts with the symbol that contains the caret active, and `DocumentSymbolQuickPickProvider` starts with the first
symbol active. The server answers `workspace/symbol` in its response alone, because the request carries no partial-result token, so a large
workspace shows nothing until the list is complete. Let a provider name the key of the item that starts active, through a default
interface member of `IQuickPickProvider` that names none, and let the controller honor it for the first answer of a session. Handle
`$/progress` of partial workspace symbols in the client, and let a provider report the symbols that arrived so far to the quick pick,
which lists them before the final answer, through a sibling interface of `IWorkspaceSymbolProvider` that a provider opts into.

Done when a test starts `@` on the symbol that contains the caret, a fake server streams partial results that list before the final answer,
and a live drive of both sample heads shows both.

### INTEL-33 - Tags and the deprecated flag of workspace symbols
**P3 · feature**

The client capability for `workspace/symbol` advertises no `tagSupport`, `WorkspaceSymbol` carries no tags, and the quick pick draws no
deprecated symbol struck through, as VS Code does. Advertise `tagSupport` with `SymbolTag.Deprecated`, read the tags and the `deprecated`
flag of `SymbolInformation` into a `bool IsDeprecated` of `WorkspaceSymbol`, and strike the label through in both quick-pick windows through
a flag of `QuickPickItem`. Additive.

Done when a test lists a deprecated symbol from a captured Roslyn answer for a method that carries `[Obsolete]`, the item carries the flag,
and the window of each binding draws the label struck through.

### INTEL-34 - An engine-free merge of the workspace symbols of several providers
**P3 · feature**

`WorkspaceSymbolQuickPickProvider` asks the providers in parallel, drops the duplicates, merges in provider order and contains a failing
provider, and a consumer without a quick pick, such as the workspace-symbols command of AGENT-3, would repeat that. Move the asking, the merge, the
duplicate rule and the containment into an engine-free type below the quick pick in `Nickelony.CodeKit.LanguageFeatures` that implements
`IWorkspaceSymbolProvider` over a list of providers, and let the quick-pick provider call it. Additive.

Done when the tests of the merge, the duplicate rule, the order and the containment run against that type without a quick pick, and the
quick-pick tests keep passing over it.

### INTEL-35 - Workspace symbols while a server loads its projects
**P3 · feature**

A workspace search starts a stopped server and waits for its initialization, but Roslyn answers `workspace/symbol`
with an empty list until it has loaded its projects, so the first search shows "No matching workspace symbols" for
several seconds and finds the symbol only after another keystroke. Show the quick pick's busy state while the server
reports work-done progress for its load, and ask again when that progress ends. Additive.

Done when a fake server that reports load progress and answers empty until it ends makes the `#` mode show busy, then
the symbols without another keystroke, and a drive against Roslyn shows the same.

### INTEL-36 - Plan snippet placeholders once
**P4 · refactor**

`CompletionSnippetBuilder` decides which placeholders are separate and which occurrence is each index's target, and these
engine-free decisions compile in shared binding source once per engine. Move them into a planner under
`Controllers.Completion.Snippets`, so a binding only emits the engine's snippet elements from the plan.

Done when the planner is tested once in `LanguageFeatures.Controllers.Tests` and the builder only emits elements.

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

### INTEL-41 - Hover and signature help: keep the decisions in the controller and let a host build less
**P3 · refactor**

- `SignatureHelpControllerFactory` decides in a private method which typed character opens or refreshes the popup, where
  `CompletionController.HandleCharacterTyped` holds the same kind of decision for completion; add `HandleCharacterTyped` to
  `SignatureHelpController`, so a binding only forwards the engine event. Additive.
- `HoverControllerFactory` copies `HoverControllerHooks` member by member to add the context version; give the hooks type
  an internal copy method that the factory calls.
- A host builds `HoverDecision` from five properties by hand, as `SampleHover.BuildDecision` does; add a factory for the
  common case of asking the provider at an offset with the diagnostic as the fallback. Additive.
- `HoverPointerOptions.RestDelay` is read once, when the factory creates the pointer source; read it at each rest, or say
  that a change after creation has no effect.
- The init accessor of `RestDelay` names `value` in its exception where the sibling options name the property; use
  `nameof(RestDelay)`.

Done when each item above is done, a test pins the typed-character decision of the signature-help controller without an
editor, and the hover and signature-help suites pass unchanged.

## Nickelony.Toolkit.QuickPick and Nickelony.Toolkit.QuickPick.Files

### CORE-25 - Go to line: negative lines and the `,` and `#` separators
**P3 · feature**

The go to line of VS Code counts a negative line from the end of the document (`-1` is the last line) and accepts `12,5` and `12#5` beside
`12:5`. `LineColumnQuery.TryParse` reads digits and the colon only, so each of those texts lists the hint instead of a position, and
`FileQuickPickProvider` splits `file.cs:12` on the colon alone. `TryParse` documents a sign as no position and `Line` as at
least zero, so it stays as it is: add a parse entry beside it whose result carries the from-end flag as an init-only property, and let the
go to line and quick-open providers call it. Keep the clamps: a negative line past the start clamps to the first line.

Done when the new parse entry reads `-3` as the third line from the end, `12,5` and `12#5` as line 12, column 5, `TryParse` still answers
`false` for `-3`, a test pins the clamps of each form, and the go to line mode previews each form in a sample drive.

### CORE-26 - An "open to the side" accept
**P3 · feature**

The quick open of VS Code opens a result beside the current editor with Ctrl+Enter. `QuickPickAcceptRequest` carries the item and the typed
text, and the controller and the presenter know one way to accept, so a host cannot tell the two apart. Add an accept flag that the presenter
sets from Ctrl+Enter and the request carries to the provider, and let the files provider pass it to the open callback. Additive.

Done when a presenter test in each binding presses Ctrl+Enter and the provider sees the flag, the sample opens the file in its second group,
and a live drive of both sample heads does it.

### CORE-27 - Quick-pick internals: group the trackers, take the matcher through a seam and normalize one path
**P4 · refactor**

- `QuickPickPreviewTracker` and `QuickPickRecentTracker` sit at the root of the package beside its public types; move them
  to a `Tracking/` folder, which S2 lets keep the namespace.
- `QuickPickRanker` creates a `FuzzyMatcher` for each query; add an optional member of the quick pick's options that
  supplies another matcher, and keep `FuzzyMatcher` as the default. Additive.
- `FileQuickPickProvider` calls `Path.GetFullPath` on a rooted id itself; route it through `LocalPath.Normalize`, the one
  home of path normalization, and keep its catch for an id that is not a path.

Done when each item above is done, a test supplies a matcher and sees it ranked, and the quick-pick suites pass unchanged.

## Nickelony.Toolkit.KeyBindings

### KEYS-3 - Runtime reload of externally edited overrides
**P3 · feature**

The rebuild is private, so a host that watches its settings document must reconstruct the service (losing `BindingsChanged` subscribers) or
replay `ResetAll`-plus-`Apply`. Add a `Reload()` that re-reads `IKeyBindingOverrideStore.Load()`, validates, publishes atomically and
raises the event.

Done when `Reload()` re-reads the store, publishes atomically and raises `BindingsChanged`, covered by a test.

### KEYS-4 - Additive binding helpers
**P3 · feature**

`Apply` replaces the whole binding set, so "add one shortcut" and "remove one shortcut" are read-modify-write in the host. Add
`AddBinding`/`RemoveBinding` helpers (or a diff-accepting overload) once a remap UI needs them.

### KEYS-5 - WPF keystroke capture helper
**P3 · feature**

VS Code-style "define keybinding" capture (ignore modifier-only/repeat/IME, Escape cancels, live draft chord) is host UI. Provide a tested
WPF helper or a documented recipe when the first remap surface is built.

### KEYS-10 - KeyBindingOutcome.Conflict owner data
**P3 · feature**

A remap surface cannot name the command that owns a colliding chord from the outcome alone. This is fixable additively (a richer `Validate`
overload returning a record, or an `out` owner parameter), so it is no breaking-change risk and waits for the remap UI.

### KEYS-12 - Host-supplied typed-text alias set
**P3 · feature**

`KeyStroke.TryParse` / `KeyChord.TryParse` accept a fixed alias set (`win`, `cmd`, `command`, `super`, `windows`, `meta`); allow a host to
add or remove aliases without a package change once a shortcut editor needs it.

### KEYS-13 - Prefix-lookup trie for very large catalogs
**P4 · perf**

A prefix probe is a frozen-set hit, but `BindingClaimRules.HasPrefixRelationship` scans every bound chord per
proposed binding; a trie would make it O(key length). Measure before changing.

### KEYS-14 - Avalonia AltGr filtering
**P3 · feature · blocked**

The Avalonia adapter offers no AltGr filter. The filter needs a check of how Avalonia reports the left Ctrl
and right Alt pair that Windows sends; that check has not been made. A filter changes which strokes reach the
dispatcher, so it is an opt-in option of the adapter whose default keeps today's strokes.

Done when the check is made and, for a host that opts in, an AltGr press dispatches no Ctrl+Alt stroke,
covered by a test.

### KEYS-17 - Allocation-free dispatch
**P4 · perf**

`KeyBindingDispatcher.Dispatch` builds a `KeyChord` for every stroke. The `KeyChord` constructor validates the
strokes for repeats in O(n^2) and copies them, and the pending-chord repeat check is an O(n) `Contains`.
Measure before changing a path this small.

### KEYS-18 - A lighter `Validate` dry run
**P4 · perf**

A proposal builds a full candidate snapshot and rebuilds the whole map set to answer a question; a structural pre-check could short-circuit
the common "the chord is free" case.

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
`KeyBindingDispatcher.PendingContext` (it is `internal`); expose it (or a chain-friendly accessor) when a host needs a different
policy.

### KEYS-29 - A `when`-expression subset (or several bindings per `(context, chord)`)
**P3 · feature**

The single active context token cannot express two commands on one chord under different independent
conditions; `docs/KeyBindingContextDesign.md` records the rejected alternatives. Additive design work.

### KEYS-30 - Opt-in no-op suppression for `Apply`
**P3 · feature**

`Apply` writes an override entry and raises `BindingsChanged` even when the proposed set equals the current bindings, so a host feeding a
binding loop thrashes the settings document; add an option/overload that skips the store call when the candidate set is unchanged.

Done when `Apply` with the option set does not raise `BindingsChanged` for an unchanged binding set, covered
by a test.

### KEYS-31 - A `TryCreate`-style service factory
**P3 · feature**

A loaded document that cannot be applied throws `InvalidOperationException` from the constructor, and the key
bindings guide tells a host to catch it and rebuild from an empty document; a factory returning the failure
detail (or the outcome) would remove the catch-and-retry recipe.

Done when a factory returns the failure detail for a document that cannot be applied, covered by a test.

### KEYS-35 - `WithDisplayText` incremental recompute
**P3 · perf**

Carry the previous snapshot's texts forward and recompute only the changed command. Measurement-gated.

### KEYS-36 - Avoid boxing `ImmutableArray<KeyChord>` in `GetBindings`
**P3 · perf**

`GetBindings` returns the published `ImmutableArray<KeyChord>` as an `IReadOnlyList<KeyChord>`, which boxes
the struct on every call. Store the list view in the published map when the map is built, so each call returns
it without a box. Measure a hot caller first.

### KEYS-41 - Print a chord as its strokes
**P4 · feature**

`KeyStroke` is a record struct with a readable `ToString`, but `KeyChord` prints its type name in the debugger and in a log
line that formats it. A changed `ToString` is output that a host can observe, so it is not additive. Give `KeyChord` a
`[DebuggerDisplay]` that shows its strokes and a `ToDisplayString()` that renders them with the neutral display
formatter, as `Control+K, S`, and leave `ToString` as it is.

Done when `ToDisplayString()` returns the strokes of a chord and a `[DebuggerDisplay]` names it, pinned by a test.

### KEYS-44 - Chords that repeat a stroke
**P4 · feature**

VS Code binds chords such as `Ctrl+K Ctrl+K`, but `KeyChord` and `KeyBindingDispatcher.Dispatch` reject a chord that repeats a
stroke. Decide whether a host needs it; then support it or state the rule and its reason on `KeyChord`.

Done when `KeyChord` either accepts a repeated stroke, covered by a dispatch test, or documents why it refuses one.

### KEYS-47 - Tell the sample user when `keybindings.json` is rejected
**P3 · feature**

The samples start with the default bindings when the key-binding service rejects `keybindings.json`, and log it to an
`ILogger` that neither sample host passes, so the user sees nothing, and the first rebinding overwrites the hand-edited
file. Show the rejection in the window's status line, and leave the file alone until the user rebinds on purpose.

Done when a sample window test sees the status line after a rejected file.

### KEYS-48 - Split `KeyBindingMapBuilder.Build`
**P4 · refactor**

`KeyBindingMapBuilder.Build` indexes the override entries, resolves the bindings of each command, claims the chords and
checks the prefix relations in one long method. Split it into steps that each read as one sentence (K6) and that a test can
reach one at a time, as `FindShadowedAlwaysActiveCommands` already is.

Done when no step of the build needs a screen to read and `KeyBindingMapBuilderTests` pass unchanged.

## Nickelony.Toolkit.Subprocess

### PROC-1 - Descendant lifetime binding
**P3 · feature**

A detached descendant can outlive a run and hold the redirected pipes (the capture is bounded; the descendant
remains). Bind the child tree to the runner with the Windows `WindowsJobObject`/`PlatformChildProcessGuard`
seam (the in-repo precedent) plus a POSIX process-group story if a host needs a guaranteed reap. A reaped
child tree changes what a run does, so the binding is an opt-in option whose default keeps today's behavior.

Done when a grandchild process started by a run with the option set ends with that run, and a run without it
is unchanged, covered by a test on Windows.

### PROC-2 - Captured-output policy
**P3 · feature**

Captured output is unbounded unless `ProcessRunnerOptions.MaxCapturedCharactersPerStream` is set, and the
default leaves it unset. The capture has no streaming or callback seam, so a host cannot read output while the
process runs. Add a streaming or callback seam when a host runs tools with unpredictable output volume. A
streaming seam changes what a run does, so it is an opt-in option whose default keeps today's capture.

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

## Nickelony.Toolkit.LocalPaths

### PATH-1 - The on-disk casing of a path
**P3 · feature**

`PathResolver` in NG_Scripter.NET finds the real casing of a path, so a path written on Windows opens on a
case-sensitive file system. The spelling named wins, then the ordinal-first match, a missing segment keeps its casing,
and one resolver lists each folder once. Port it beside `LocalPath`, which stays free of disk access, with its tests.
`FileListTracker` in `Nickelony.Toolkit.QuickPick.Files` takes it up, because its `ToSpellingOnDisk` returns the first
match in listing order. `HaveSameFileName` and `EnumerateFilesInsensitive` of NG_Scripter.NET stay behind, because the
base library covers them. Additive.

Done when the resolver and its ported tests run in the LocalPaths test project, a test resolves a path written in
another casing to its spelling on disk, and `FileListTracker` picks the entry that the resolver picks.

### PATH-2 - `Normalize` accepts a stream name that its remarks reject
**P3 · bug**

`LocalPath.Normalize` documents a `NotSupportedException` for "a colon that is not part of a volume identifier", but
it ends in `Path.GetFullPath`, which on .NET 8 accepts `c:\a.lua:stream` on Windows, so the alternate data stream of a
file normalizes to a path of its own. A reserved device name such as `c:\CON` is accepted too. A path that a language
server names through a file URI reaches `Normalize` in `DocumentUriConversion`, so both pass as ordinary local paths.

Reject a colon after the volume identifier in `LocalPathRules.Normalize` on Windows, with a test per spelling. The remarks
promise that exception already, so this brings the code to its contract and ships as a fix. A reserved device name is not
in that contract, so it is rejected only behind an opt-in option, or left to the host. The signature does not change.

Done when a test pins that `c:\a.lua:stream` throws `NotSupportedException` on Windows, and the remarks and the
`docs/ConsumerIntegration.md` threat model say what the code rejects.

## Nickelony.Toolkit.FuzzyMatching

### FUZZY-1 - A typo-tolerant matcher
**P3 · feature**

Tomb Editor's `Levenshtein.DistanceSubstring` finds the best approximate occurrence of a query inside a longer string:
a start after whitespace costs 0, a start inside a word costs 1, and the end is free. `FuzzyMatcher` needs each typed
character in order, so this fills a real gap, and it replaces two copies in Tomb Editor. Port it with those costs
unchanged, because a different cost shifts a threshold such as `< 2`. Additive.

Done when tests pin a cost of 0 for a start after whitespace, 1 for a start inside a word and a free end, and a query
with a typo matches where `FuzzyMatcher` does not.

## Nickelony.Toolkit.Localization

### LOC-1 - A localization package that reports its own defects
**P3 · feature**

Tomb Editor's localization (`Localizer`, `LocalizeExtension`, `ILocalizationService` and `LocalizationService` in
`TombLib.WPF`, 570 lines) becomes `Nickelony.Toolkit.Localization` with `.Wpf` and `.Avalonia` adapters. Only
`LocalizeExtension` touches WPF. Nothing is fixed in Tomb Editor before the port, so the findings below wait for it.

The design is sound and close to common practice, so the port keeps it: per-language folders with JSON files as
namespaces match i18next, keys scoped by type match `IStringLocalizer<T>`, and `{Localize Title}` is about as short as
a key gets.

A static check of the real `Localizer.cs` found that 70 of the 1,064 lookups it can check do not resolve, and the
silent fallback hides them:

- 43 fail because `Localizer` trims `Window`, `View`, `Page` or `Dialog` from the second key segment, while nine JSON
  sections keep that suffix. `TombLib.GeometryIOSettingsWindow.SwapXYAxes` returns `SwapXYAxes` and not
  `Swap X / Y axes`. Those sections hold 260 strings that no key can reach, 158 of them in `MainWindow`.
- 18 name keys that do not exist, such as `~Generic.Browse` and `~Common.Close`. They read correctly in English only
  because the fallback shows the last key segment, so they would never be translated.
- 9 lack their file prefix: `~LevelSettings.ColumnFlipUV` should be `~TombEditor.LevelSettings.ColumnFlipUV`.

The view-model tests mock the service, so they cannot see any of this. The port must:

- Report a missing key, and ship a key check that compares the keys in use against the files. A throwaway check took
  about 60 lines.
- Use class names as written, trimming only `ViewModel`, and drop the suffix rule that caused the defect.
- Replace the 57 `WithKeysFor(this)` calls with a scope taken from the type, as `IStringLocalizer<T>` does, and
  implement that interface. `WithKeysFor` changes its own instance today, which is safe only because the service is
  transient.
- Honor the `~` rule in `LocalizationService`, which its interface documents and its code ignores.
- Take from the host what `Localizer` hard-codes: the five preloaded file names, the folder beside the executing
  assembly, and the suffixes.
- Turn the singleton with a private constructor into an instance, with a default that the markup extension reads.
- Flatten the JSON into a dictionary at load, which removes the lock and the file reads inside an indexer getter.
- Add a fallback language, with standard tags such as `pt-BR` falling back to `pt` and `en`, in place of `EN`.
- Report a broken file, which `LoadJsonFile` swallows.
- Add plurals by CLDR rules and named placeholders, because Polish has several plural forms and `{0} items`,
  `camera(s)` and paired single and multiple keys do not translate. A bad placeholder in a translated string must not
  throw at run time.
- Remove the one-binding `MultiBinding` and the commented-out hotkey code from `LocalizeExtension`.

English is the only language this system has loaded, and nothing switches the language at run time, so a
pseudo-language test proves switching, fallback and layout before the API is called stable. TombIDE's older XML system
holds real Polish strings to test with. Tomb Editor takes 838 markup uses in 62 XAML files, mostly by changing a
namespace.

Done when a test of the key check fails on a key that does not resolve, a missing key is reported, `pt-BR` falls back
to `pt` and then `en`, a Polish plural selects its form by the CLDR rules, a bad placeholder does not throw, and a
pseudo-language run switches the language and keeps the layout in both adapters.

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
and the diagnostics of the active document. A call per binding captures it from a `TextEditor` on the dispatcher
thread, and a debounced change event fires when the active document, the selection or the set of open documents
changes. It is data only, with no transport and no agent types.

Done when a test captures the snapshot in both bindings (a selection across lines, two open documents with one
unsaved, diagnostics present) and the change event fires once per settled change.

### AGENT-2 - Review a proposed or external change
**P3 · feature**

An agent either writes files on disk or proposes a change for the user to accept, and both need one review: a diff
per file between the text the user last had and the new text, shown inline in the editor (removed lines as a
read-only block, added lines highlighted), with keep and undo per hunk and per file, and an undo of everything the
change touched. Add an engine-free change set (per file: the base text, the proposed text, and the hunks that
`LineDiffer` and `TextIncrementalEditCalculator` compute), a presenter per binding that renders it on an open editor,
and a path that applies or reverts a hunk through the view coordinator in one undo step. An external write to an
open document with no unsaved changes becomes a reviewable change against the text before the reload; a document
with unsaved changes keeps the existing conflict path.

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

### AGENT-5 - Sample commands that answer only in a panel
**P3 · consistency**

A command returns data, but many sample commands report through the status line or a list of the window, so a caller
with no screen reads only `Completed`. `find.inFiles` takes its search from a window and answers nothing, and
`find.all`, `find.replaceAll`, `edit.trimWhitespace`, `edit.format` and `file.revert` do not say what they changed. Give
each one its target as arguments and its result as an answer.

Done when a test of the sample reads the matches of `find.inFiles` from its answer with no window open, and no action
of the sample's agent catalog leaves a failure only in the status line.

### AGENT-6 - Sample rename of a dotted name
**P3 · bug**

`IdentifierRenameProvider` matches the whole dotted name at the caret in one document, so renaming `shout` in
`function util.shout(text)` writes `function yell(text)`, and a call in another open document keeps the old name. Its
answer, `{"documents":1}`, does not show either result. Rename the segment at the caret, and look in every open
document of the sample language.

Done when a test renames `shout` in that declaration, the qualifier stays, and the call in a second open document
follows.

### AGENT-7 - Lua over the command catalog
**P3 · feature**

Generate Lua bindings for the commands of a catalog, and add a `run_script` tool to the bridge so an agent can batch
edits in one call. It changes no command: a script runs each command through the runner. Tomb Editor has no Lua
runtime in any project file today.

Done when a test runs a script that calls two commands of a catalog through the runner and returns the answer of the
second, and each of the two calls raises `Ran`.

### AGENT-8 - The answer of a command, and several commands, in one description
**P3 · feature**

`describe_command` returns the schema of the arguments and nothing about the answer, so an agent learns the shape of a
result only by running the command, and it reads ten commands in ten calls. Add a `ResultSchema` to `CommandDescriptor`,
generated from the result type as `ParameterSchema` is, with a `result` member in the `describe_command` answer, and let
the tool take several ids. Additive.

Done when a test describes a typed command and reads a `result` schema that matches the type, a command without a
result has no `result` member, and a call with two ids answers both, with an unknown id answering `NotFound` and not
hiding the other.

### AGENT-9 - Failures that tell the caller what to do
**P3 · feature**

A handler that rejects an argument after it bound, such as a room id that does not exist, can only throw, and the runner
ends the run as `Failed`, which reads as a defect of the host. Let a handler-side exception end a run as
`InvalidArguments` with its message as the reason, as `CommandUnavailableException` does for `Unavailable`. A new exception
type does it, so a handler that throws any other exception still ends as `Failed`.

The bridge refuses a preset with "Run that command", because the descriptor does not expose the command that the preset
fills in. Add a public `CommandDescriptor.PresetTargetId`, `null` for a command that is not a preset, and name the id in
the refusal. Additive.

Done when a test ends a run as `InvalidArguments` from inside a handler, and a bridge test reads the id of the target
command in the refusal of a preset.

### AGENT-10 - A bridge event for a connected agent
**P3 · feature**

`CommandMcpServer` raises no event, so a host cannot show that an agent is attached or tell the user when one connects
or leaves. The audit trail of the runs is `CommandRunner.Ran`. Add an event of the server for a session that opens and
for one that ends, and say in its documentation on which thread it runs. Additive.

Done when a test connects and disconnects an MCP client and reads one event for each.

### AGENT-11 - `JsonTypeInfo` overloads for native AOT
**P4 · feature**

The schema and the argument binding of `CommandDescriptor.Create` read the argument and result types by reflection, which
native AOT trims. Add overloads that take a `JsonTypeInfo<TArguments>` and a `JsonTypeInfo<TResult>` from a
source-generated context. Additive.

Done when a test creates and runs a command through a source-generated context, and its schema equals the one that the
reflection overload produces for the same type.

### AGENT-12 - A read-only `query_command` tool
**P3 · decision**

An MCP client approves a tool as a whole, so a host cannot let an agent run a `Query` without letting it run an
`Action`: both go through `run_command`. A separate read-only `query_command` tool, annotated as read-only, would allow
the first apart from the second. It changes the fixed set of three tools that the bridge offers, so the owner decides
it.

Done when the owner has decided; if the tool is added, an MCP client test lists it as read-only, runs a `Query`
through it, and sees an `Action` refused.

### AGENT-13 - A bound on the bytes of an attachment
**P3 · feature**

`CommandMcpToolResultFactory` copies each attachment of a run into the answer whole, and the library bounds
nothing. A host that attaches a large image sends it, and the model services refuse an image above a few megabytes,
so every host has to bound its own bytes, as the viewport capture of Tomb Editor does. Add a limit to
`CommandMcpServerOptions` with a default, and answer a run that attaches more with a tool error that names the
limit. Additive.

Done when a test attaches more bytes than the limit and reads the tool error, and attaches fewer and reads the
block.

### AGENT-14 - Progress of a long-running command
**P3 · feature**

A command that runs long, such as the compile of a large level in Tomb Editor, answers only when it ends. The agent
and the person who watches see no sign that it works, and an MCP client may give up on a call that stays silent.
Let a handler report progress through `CommandContext`, and send it to the client as an MCP progress notification
when the request carries a progress token. Additive.

Done when a test runs a handler that reports three steps through the relay and reads three notifications before the
answer.

### AGENT-15 - Name the arguments of a command when one is unknown
**P3 · feature**

A run that sends a member the arguments record lacks ends as `InvalidArguments` with the wording of the serializer.
That text names the .NET type of the host, such as `TombEditor.Features.LevelBuilding.ListItemsArguments`, and
says nothing of the members the command takes. An agent that guesses a name, as `name` for `filter`, cannot fix
the call from it, and one of them gave up instead of describing the command. Rewrite the message for an unknown
member so that it says the command has no such argument and lists the names it takes, and leave the type out.
Additive.

Done when a test sends an unknown member to a command that takes three arguments and reads a message that names each
of them and no type.