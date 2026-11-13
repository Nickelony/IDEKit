# Provider framework guide

This guide is the reference for the public surface and conventions of `Nickelony.Lsp.Provider`, the
language-neutral framework of the `Nickelony.Lsp` family. It owns the option type, the host hooks, the behavior
that every provider shares, and the framework's limitations.

The recipe for implementing a provider is in the [provider authoring guide](ProviderAuthoring.md); the
machinery behind the provider is in the [provider internals guide](ProviderInternals.md); the
host-facing lifecycle, threading, and disposal contract is in the
[consumer integration guide](ConsumerIntegration.md).

## Position

The framework supplies the lifecycle, document synchronization, workspace watching, semantic-token, and
pull-diagnostics machinery a language package builds on, so a language package ships only its profile
instead of re-implementing the orchestration.

It sits on `Nickelony.Lsp.Provider.Abstractions` (the editor-facing contracts) and
`Nickelony.Lsp.Client` (the LSP client and shared primitives), and references the
`Nickelony.CodeKit.LanguageFeatures` model the language packages implement against.

`Nickelony.CodeKit.Text` is referenced directly for the text primitives the document machinery needs: the
document tracker computes incremental edits through `TextIncrementalEditCalculator` and converts their ranges
with `TextLineMap.GetPositionRange`, and the semantic-token decoder resolves line and character coordinates
through the line map. The client package carries no editor dependency, so the code that converts protocol
payloads into editor models lives in this package, in the response parsers beside the internal feature
providers. Its rules are in the [internals guide](ProviderInternals.md#response-mapping).

## Options

`LanguageServerFeatureProviderOptions` carries the framework tunables, and each member documents its default
and its supported range. A host starts from `LanguageServerFeatureProviderOptions.Default` and overrides with
a `with` expression; each property validates its value when it is assigned and throws
`ArgumentOutOfRangeException` for one outside its supported range.

`DocumentIdentity` is the one `DocumentIdentityPolicy` under which the provider decides that two spellings of a
document URI are one document: the tracked documents, the per-document lanes and request keys, the pending
closes and the held refreshes all take its `Comparer`, and the workspace watchers and change buffers take its
`FileDefault`. A host with a case-sensitive store sets `FileDefault` to `LocalPathComparisonPolicy.CaseSensitive`,
or declares the volume in `Volumes`, because the platform default is an operating-system assumption, not a probe
of the volume. A case-only rename is a rename exactly where the volume that holds the file is case-sensitive.
The provider hands the same instance to the client it creates, and the client rejects duplicate workspace roots
and coalesces its diagnostics payloads under it. A host that builds the client itself sets
`LanguageServerClientOptions.DocumentIdentity` to that instance.

`FileUriAuthority` decides what a server's `file://server/share/...` URI becomes. The default `LocalOnly` drops the
definition, reference, workspace symbol or edit target that names it, so a host never receives a path on another
machine, and a host whose workspace sits on a network share sets `AllowRemote`, which turns the URI into a UNC path
on Windows. The [threat model](ConsumerIntegration.md#threat-model-of-the-language-server-side) says why `LocalOnly`
is the default.

`ServerOutput` holds the bounds on the lines, frames and log text that the server of the client can make it buffer
or log. The provider hands it to the client it creates, cuts the server text that its own log lines carry, such as
the title of a code action, at the same log-text bound, and the
[client guide](ClientGuide.md#bounds-on-server-output) owns the rules.

`HangReport` tunes the report that the client logs when a request waits for the server's answer, and the provider
hands it to the client it creates. The provider restarts a server after consecutive request timeouts, which is
usually sooner than the 30 seconds of the report's default bound, so the client also logs the waiting requests when
it ends such a session. The [client guide](ClientGuide.md#hang-report) owns the rules.

`Locale` and `HostApplication` name the language of the user interface and the host application in
the `initialize` request, and the provider hands both to the client it creates. A server may localize its
messages by the locale and log the name of the application, and a host that sets neither sends neither.

`Trace` is the trace level the server starts with, and the provider hands it to the client it creates. The server's
trace messages reach `LanguageServerFeatureProviderHooks.LogTrace`, `SetTraceAsync` changes the level of a running
server, and a restart starts the new session with the level set last.

`ReportWorkspaceDiagnostics` makes the provider report the diagnostics of documents the host never opened, such as the
other files of the workspace, whether the server publishes them or answers `workspace/diagnostic`. The default drops
them. They arrive through
`WorkspaceDiagnosticsUpdated` and `GetWorkspaceDiagnostics` of `IWorkspaceDiagnosticsSource`, keyed by the `DocumentUri`
the server sent, with the line and character it gave, because the provider reads no file. A document the host opens
leaves that set and reports through `IDiagnosticsSource`. The [internals guide](ProviderInternals.md#diagnostics-for-documents-nothing-tracks)
owns the rules.

`ApplyResourceOperations` tells the server that the host creates, renames and deletes files as part of an edit. Without it a
rename or code action whose edit holds a file operation yields no edit, and with it the edit lists the operations in
`WorkspaceEdit.Changes` beside the text edits, in the order to apply them. A host that sets it applies the edit with
`WorkspaceEditApplier`, which the [document views guide](DocumentViewsGuide.md#file-operations-in-an-edit) describes.

`FileWatching` (a `FileWatcherOptions`) sets the debounce, the retry limit and the buffer size of the watcher that follows each
workspace root, as the [file-watching guide](FileWatchingGuide.md) describes. `WorkspaceFolderName` names the folder of a root in
the workspace folders that the client advertises, where the default is the last segment of the path, and `InitialDocumentVersion`
is the version a document gets when the provider first mirrors it to the server, where the default is 1.

`RefreshDebounceDelay` is how long the provider waits after the last change of a document before it requests the
semantic tokens and pulls the diagnostics of that document. A burst of edits then starts one request per feature,
where each request in the middle of the burst would be superseded by the next edit before the server answered it.
An open, a restart replay, a rename and a refresh request from the server start at once, and `didChange` never
waits. A host that wants a request at every change sets the delay to zero, and
[the debouncer](ProviderInternals.md#documentrefreshdebouncer) owns the rules.

## Host hooks

`LanguageServerFeatureProviderHooks` carries the delegates for the messages a server sends besides the answers to
requests: a message to show, a question with actions, work-done progress and an edit that the server asks the host
to apply. The provider constructor takes them before the options, and they apply to the client the provider
creates. The provider hands the host the shared models (`WindowMessage`, `WorkDoneProgress`, `WorkspaceEdit`)
instead of the wire payloads, and a hook that the host leaves unset keeps the client's default and does not
advertise the capability. `ServerMessages` is the exception: an extension message has no shared model, so its handlers
take the raw parameters, as the [client guide](ClientGuide.md#host-hooks) describes. The
[consumer integration guide](ConsumerIntegration.md#server-messages) shows the host side.

## Document synchronization

`LanguageServerFeatureProvider` is the `IDocumentSynchronizationTarget` of its server, so its document members
mirror a document to the server, and a host pairs every open with one close because an open holds a lease. The
[lease semantics](ProviderAuthoring.md#document-lease-semantics) of the authoring guide own the rules.

The provider serves the documents whose URI scheme `LanguageServerProfile.DocumentSchemes` lists, `file` by
default, and a call about any other document is a no-op or answers its fallback. A document that is no file,
such as an untitled one, reaches the server under its own URI, and a rename is a close of the old URI and an
open of the new one. The [internals guide](ProviderInternals.md#schemes-and-the-server-selector) owns the
rules.

A host that creates, renames or deletes a file wraps the operation in `RunFileOperationAsync` of `IFileOperationTarget`, which asks
the server for its edit, applies it through the host, runs the operation and tells the server, as the
[provider authoring guide](ProviderAuthoring.md) describes.

A host that writes a file calls `WillSaveDocumentAsync` of `IWillSaveTarget` before the write, applies the edit it returns,
and calls `SaveDocument` after the write, so a server that asked for `textDocument/willSaveWaitUntil` and one that asked
for `textDocument/didSave` learn of the save. An editor host that keeps its documents in a `DocumentViewCoordinator` does not call these members
itself: it hands the provider to a `DocumentSynchronizer`, which opens each document once however many views show
it and reports each commit as a save, as the
[document views guide](DocumentViewsGuide.md#mirroring-documents-to-a-language-server) describes.

## Feature behavior

These rules hold for every language package, whichever server answers.

- **A diagnostic without a severity reads as an error and an unknown severity as a warning**, because the
  protocol defines no default. A diagnostic message is trimmed, and a blank one becomes the profile's
  `DiagnosticMappingPolicy.UnknownMessage`.
- **A rename with a blank new name returns `null` without a request.**
- **Formatting returns the server's edits as one `WorkspaceEdit`, or `null` when the server returns none.**
- **A code-action request sends the diagnostics it names in `CodeActionRequest.Diagnostics`, whatever the
  cache holds.** A request that names none sends the cached diagnostics that intersect its range, so a
  server's diagnostic quick fixes stay reachable.
  - The cached diagnostics describe the content of the last publish. When the document changed after it, the
    context stays empty until the next publish, because the cached positions would describe different text.

## Limitations

- The watching limits belong to the engine: the [file watching guide](FileWatchingGuide.md) owns the filter
  grammar, the `FileSystemWatcher` buffers, the retry policy and what a watcher can lose.
- A recoverable forwarding failure replays the whole batch, so a settings push that reached the server before
  the failure is sent again. The repeat is safe because `workspace/didChangeConfiguration` and
  `workspace/didChangeWatchedFiles` are idempotent, and per-notification progress would need a new forwarding
  callback surface.
- An `IOException` thrown by `ILanguageServerClient.EnsureStartedAsync` marks the connection unavailable
  without a generation check. `LanguageServerClient` reports a startup failure by returning a result that is not
  ready and never throws one, so only a custom client reaches that path.
- Hover reads its response through the tolerant `HoverResponseJsonConverter`, but rename reads
  `WorkspaceEditPayload` without a root converter, so a workspace-edit shape that the strict payload type
  rejects yields the fallback `null`. A tolerant root converter waits for a real server that sends such a
  shape.
