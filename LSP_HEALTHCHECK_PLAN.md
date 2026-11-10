# Lsp health check plan

The items of the 2026-11-09 Lsp health check (`overhaul` at `1b5ec844`, rated 8.4/10) that land before 1.0. Each finding
id (`PC`, `PR`, `CL`, `PF`, `XC`, and the report's `A`, `N`, `K`, `T`, `P` ids) is the health check's; the evidence is
in `temp/healthcheck-lsp/REPORT.md` and the slice notes beside it. An item is here because it holds the release, changes
public surface that is free to change only before 1.0, or is quick hygiene that leaves the code objectively cleaner.
Everything else is in [Rejected](#rejected), with the reason.

## How it runs

- The batches run in order, one Sonnet implementer per batch, on branch `overhaul`, because two builds of one tree
  collide. The implementer commits each item on its own after the build and the tests that cover it pass. Nothing is
  pushed.
- An Opus reviewer reads the diff of batch 1 after batch 1, and the diff of batches 2 and 3 after batch 3. It answers
  whether each item landed, helps, regresses nothing, and updated every doc and comment it made wrong. The coordinator
  checks each review finding against the code before a fix agent applies it, and an Opus follow-up review reads only the
  fix diffs.
- Nobody runs `format.ps1`. `stanza-format` may run on one touched file at a time, as AGENTS.md allows, and the hand-back
  names each file it reformatted. The build stays at 0 warnings and 0 errors with the Stanza analyzers on.
- A change to the public surface updates `PublicAPI.Unshipped.txt` in the same commit.
- Tick an item when it is committed and verified; a review fix gets a `Status:` line under its item.

## Decisions

- **D1.** A send that a cancellation aborts on a live connection leaves the server's copy open with unknown content, so
  the tracker marks the record "content unknown" instead of closed. The next synchronization sends a full-text
  `didChange`, which is legal under both sync kinds and correct whether or not the canceled change arrived, and a close
  still sends `didClose`. A connection boundary or a disposal keeps the invalidation that reopens the document, because
  the new session never saw it. Rejected: letting open and close skip a running update, because a request's own
  cancellation reaches the same catch (PC1).
- **D2.** The number form of `textDocumentSync` with kind Full or Incremental means open/close and save without text, as
  vscode-languageclient reads it; kind None means none of them (PR-1).
- **D3.** `LanguageServerStartupResult.NotReady` means only that disposal ended the call. A server that exits during
  startup returns `Failed` with a `LanguageServerConnectionUnavailableException` that names the exit code, so the result
  does not depend on whether the exit came before or after the `initialize` request (CL1).
- **D4.** A `-32800` error that the server sends for a request the caller did not cancel is a rejection: the client throws
  `LanguageServerRequestRejectedException` with that code, as the provider's request runner expects. The fix lands only
  if a scripted-server test shows the current code surfaces an `OperationCanceledException` (CL2).
- **D5.** The delegates of `LanguageServerProfileHooks` take the names of the client options they feed:
  `SettingsFactory`, `InitializationOptionsFactory` and `SessionStartNotificationsFactory`, as the `...Factory` row of the
  CONVENTIONS vocabulary names a delegate that builds the settings document of a session. None is `required`, because
  each has a valid default (K1, N3).
- **D6.** `ServerOutputOptions` becomes `LanguageServerOutputOptions` (N10: a public type about the server keeps the
  prefix). The surrogate-safe cut of logged server text has two homes, the fewest the package graph allows, because no
  package is referenced by both `Lsp.Client` and the CodeKit packages: a public helper in `Nickelony.CodeKit.Text`, the
  lowest package that `CodeKit.Markdown`, `CodeKit.LanguageFeatures.Controllers` and `Lsp.Provider` reference, and the
  internal copy in `Lsp.Client`. Both write the same `[cut: N characters]` note. `Provider/Logging` and the two CodeKit
  copies are deleted (A1, N2). Rejected: a `shared/` home, because source is linked only between UI-toolkit twins and a
  cross-family link would tie the families together; a public member on the options, because CodeKit.Text is the
  natural home of a text helper.
- **D7.** A client hook that throws answers exactly as an unset hook does, which is what the docs promise; the code is
  brought to the docs. `ApplyWorkspaceEdit` calls are serialized in arrival order, because two edits applied at once
  can interleave on one document. `ShowMessage` and `ShowMessageRequest` are documented as reentrant, because a host
  shows each message on its own (C16, CL3, CL6).
- **D8.** The Protocol payload attributes are the one write shape. A hand-written writer stays only where the attribute
  shape cannot express the wire shape, and a test then pins the written JSON (A5).
- **D9.** `docs/LanguageServerInternals.md` splits at its two sections into `docs/ClientInternals.md` and
  `docs/ProviderInternals.md`; the test-seam and shared-source sections go with the package they describe, or stay in
  one page that the other links. Maintainer material leaves the host guides (XC8, XC9).

## Batch 1 - Correctness

- [x] **1.1 (PC1, T1, PC6)** Apply D1 in `MirroredDocumentSynchronizer`, `TrackedSynchronization` and the tracker. Rewrite
  `CanceledRunningUpdate_ReopensTheDocumentOnTheNextSynchronization` to assert no second `didOpen` and a full-text
  `didChange`, and add a test that closes the last lease while an update is running and asserts the `didClose`. Update
  the provider internals page and the comments of the catch.
  Status: review fix R1-4 applied in the batch 3 review-fix commit (an open is sent without the cancellation token).
- [x] **1.2 (PR-1)** Apply D2 in `TextDocumentSyncCapabilityJsonConverter.ReadNumber`, update the number-form test rows
  and the `SupportsDidSave` bullet of `docs/ClientGuide.md`.
  Status: review fix R1-6 applied in the batch 3 review-fix commit (the `OpenClose` remark).
- [x] **1.3 (CL1, CL7, T4)** Apply D3 in `StartupCoordinator`. Assert the exception in `StartupCoordinatorTests` and in
  the real-process test, and correct `LanguageServerInternals.md` on when a failed startup session is disposed.
  Status: review fixes R1-1..R1-3 applied in the batch 3 review-fix commit.
- [x] **1.4 (CL2)** Add a fake-server test that answers a request with `-32800` while the caller's token is not
  canceled. If the client throws `OperationCanceledException`, apply D4; either way the test stays.
  Status: review fix R1-5 applied in the batch 3 review-fix commit.
- [x] **1.5 (T2)** `PerDocumentRequestCoordinator` waits its retry delays on the composition's `TimeProvider`, and its
  tests advance a fake time instead of sleeping.
- [x] **1.6 (T3)** The disconnect-in-flight tests of `LanguageServerClientTests.ConnectionEvents` assert
  `LanguageServerConnectionUnavailableException` exactly.
  Status: review fix R1-7 applied in the batch 3 review-fix commit.

## Batch 2 - Public surface, duplicates and structure

- [x] **2.1 (K1, N3)** Apply D5 to `LanguageServerProfileHooks` and every producer (Lua, Roslyn, samples, tests), the
  baselines and the guides that name the hooks (`LuaGuide`, `ProviderAuthoring`, `ProviderGuide`).
- [x] **2.2 (N2, A1)** Apply D6. Add the public helper to `Nickelony.CodeKit.Text` with a direct test and its baseline
  lines; point the provider parsers, `CodeActionController` and `MarkdownHyperlinkActivator` at it; delete
  `Provider/Logging`, the two CodeKit copies, their tests and the `Provider/Logging` slice-guard row; align the
  Client copy's note; update `ClientGuide`, the internals page and any CodeKit guide that describes the cut.
  Status: the limit property is `TextTruncator.MaxLoggedCharacters`, because `Truncate` has no default bound.
- [x] **2.3 (K5)** Delete `DefinitionResponse.FirstTarget` and the forwarding parameterless constructors of
  `CodeActionResponse`, `DocumentSymbolResponse` and `WorkspaceSymbolResponse`; make `LanguageServerConnectionException`
  abstract with protected constructors.
- [x] **2.4 (A4)** Move `ProgressParamsParser` into Protocol as the converter of `ProgressParams` in `Window/`, with its
  tests.
- [x] **2.5 (A5, PR-3, PR-4, PR-6)** Apply D8 to `CodeActionResponseJsonConverter` and
  `DocumentSymbolResponseJsonConverter`; merge the two identical provider-capability converters; replace the
  `JsonDocument` built only to skip a value with `reader.Skip()`; delete the two unreachable null-URI checks; mark
  `WorkspaceConfigurationItemPayload.IsMalformed` `[JsonIgnore]`. Add a full-JSON test of a `CodeActionPayload` written
  for `codeAction/resolve`.
- [x] **2.6 (A2)** Extract the resolve skeleton of `CodeActionProvider`, `CompletionItemResolver` and
  `WorkspaceSymbolProvider` (generation check, send, re-check, cancellation passes, other faults logged and the item
  returned unresolved) into one internal helper in `Pipeline/`.
- [x] **2.7 (N1, P2)** Rename `SignatureHelpPayloadParser` to `SignatureHelpResponseParser`. Completion and code actions
  reuse the line map of the requested document instead of building their own, and the resolve factory captures it.
  `TrackedDocumentState` drops the oldest version directly instead of rebuilding a list once past 64 versions.
- [x] **2.8 (K3, CL3, CL6, CL8)** `ClientLifetime.ThrowIfDisposed(DisposedAccessPolicy)` replaces the `throwIfDisposed`
  delegate. Apply D7 in `ClientRpcTarget` with a test per hook. Document the `Win32Exception` of
  `StdioLanguageServerTransport.ConnectAsync`.
  Status: a request that waited at the workspace-edit gate checks its connection again once it holds the gate.
  Status: the `ApplyWorkspaceEdit` hook remarks and the client guide say that the hook must not wait on a server request that needs another edit.
- [x] **2.9 (S7, XC5, XC6, XC7)** Move the six framing files of `Client/Connection` to `Connection/Framing/` and list the
  folder in `FolderCycleGuardTests`. Move `LanguageServerClientTestHooks` to `Client/Session/`, and
  `LanguageServerFeatureProviderRefreshDebounceTests` to `Mirroring/`. Move the `LanguageServerClientTests` partials into
  the test folders they exercise (the XC7 table in the report).

## Batch 3 - Docs

- [x] **3.1 (PF6, PF8)** `docs/LuaGuide.md`: the fixed settings live in the settings document that
  `SettingsFactory` builds; the full-only semantic tokens are the client's rule for every server. Move the
  provider-neutral feature notes (severity fallback, blank rename name, formatting `null`, code-action context) to the
  provider guide, so a Roslyn host finds them too.
- [x] **3.2 (PF7, PC8, PR-9)** Correct the false comments: `MarkupContentParser`, `SignatureHelpContextConversion`,
  `WorkspaceChangeDispatcher`, `TextDocumentSyncKind`; mark `LspMethodNames.Hello` as a nonstandard notification the
  client ignores.
- [x] **3.3 (K4)** Add the provider's after-disposal fallbacks to the exceptions of CONVENTIONS C7.
- [x] **3.4 (PC7, XC8, XC9, PF10)** Apply D9. Delete the "Internal machinery" and "Naming and slice placement"
  sections of `ProviderGuide.md` after moving any fact only they hold; keep one sentence and a link for the watcher
  limitations that `FileWatchingGuide.md` owns, and one home for the retry policy; cut the Roslyn readme bullets that
  repeat its guide to their consequence and a link. Update `docs/toc.yml` and every link to the old page.
  Status: the client and provider internals pages, the feature behavior section and the added file-watching paragraphs wrap at 110 columns.
- [x] **3.5 (PC9, PC10, PR-8, PF9, CL9, CL10)** Lean pass: delete the summaries that restate a member name
  (`ProviderComposition`, the Protocol payloads the report names) and the duplicate `<param>`s; restate the settings
  split in `RoslynProviderDesign.md` without history; remove the census in `ClientComposition` and the Provider readme,
  and say that any request or open starts the server; `JsonNode?` in the client readme example.

## Closing

- [x] **4.1** File the rejected items that carry a trigger in `BACKLOG.md` (see the table), delete any entry this plan
  closed, and run the full gate: `dotnet build .\Nickelony.slnx --no-incremental` and `dotnet test .\Nickelony.slnx`.
  Status: filed CLIENT-49 to CLIENT-51, PROVIDER-61, V2-10 and the SERVER-1 writer shapes, and updated CLIENT-37; the
  plan closed no entry. Full gate at `7f774b81`: build 0 warnings, 0 errors; 15,410 passed, 0 failed, 57 skipped in
  46 assemblies. The two commits after it touch comments and Markdown only; Provider build and guards green.
- [x] **4.2 (PC2)** The restart replay also reopens a record that only a request lease holds, so a request that retries
  after a connection boundary finds its document open on the new connection.
  Status: `TrackedDocumentSet.MarkAllClosedForRestart` returns every leased record and `ReopenAfterRestart`
  reopens it while any lease remains; the replay refreshes only a record an open lease holds. Deferred
  closes, concurrent request leases and disposal during the retry are pinned by
  `LanguageServerFeatureProviderRequestLeaseRestartTests`. Its rename test pins only the open and close
  bookkeeping under the new path, because the retry still sends the old URI, which `PROVIDER-62` files.
  `PROVIDER-61` is deleted from `BACKLOG.md`. The host's first open lease on a record whose server copy is
  open and holds the same text, such as a record a request mirrored, sends nothing, and the commit names the
  document so that the synchronizer announces it as an open and the features refresh. A second open lease
  and a request-only open signal nothing. `docs/ProviderInternals.md` gives the reason for the request-only
  replay once, and the repository guards skip `TestResults`. The review of these fixes is applied: the
  refresh condition reads the same in every doc, the synchronizer outcome is named for what it announces,
  and a provider test pins a host open that lands while the replay is pending.

## Rejected

| Finding | Reason |
| --- | --- |
| PR-2 writers that produce shapes the spec does not allow (Hover array, boolean providers, dropped `resolveProvider`), and T5 | Only a server writes these, and none ships; file under SERVER-1 with the Hover test. |
| A3 one parse-context record for the parsers | Borderline: named arguments read fine; revisit when a parser needs another value. |
| `Protocol/Capabilities` split into feature folders | Churn: the folder is the handshake and registration, and its guard row says why. |
| P1 `JsonDocument` per range, P4 case-insensitive property fallback | Not measured; file P1 with "measure a 5,000-item completion list" as the trigger. P4 changes tolerance. |
| P3 repeated `LocalPath.Normalize` per keystroke | Microseconds per keystroke. |
| Drop `DiagnosticsCoalescer` | Concurrency refactor with two drain loops and teardown stages; not quick. File it. |
| One style for `ConnectionUnavailable`, settings parsed once, `ConnectionSession` stream fields | Borderline; no reader or host gains. |
| Faster restart of a hung server | A design change to the teardown budget; file it. |
| A blank failure message suppresses `StartupFailed` | Documented on `LanguageServerProfile`; a host that wants the event sets a message. |
| `WorkspaceChangeForwardingFailure.Code` read only by tests | Internal and borderline. |
| Completion resolve callback into `ParseItem` | Two small allocations per item, unmeasured. |
| One type for both `SymbolInformation.location` readers | The spec has two shapes: a workspace symbol's location may carry only a URI. |
| Tolerant capability reading, merging the two skip loops | Edge input; borderline. |
| Mirrored vs Tracked naming, `LaneNode` underscore fields, `ILanguageServerCapabilitiesSource` | Churn. |
| Merging the one-file feature folders | W8 makes each one a slice name. |
| `CallOrderTracker` folded into the lanes | 2.0 idea. |
