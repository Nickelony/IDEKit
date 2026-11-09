# Provider framework guide

This guide is the reference for the public surface and conventions of `Nickelony.Lsp.Provider`, the
language-neutral framework of the `Nickelony.Lsp` family. It owns the option type, the
[workspace](ArchitectureGuide.md#workspace)-watching rules, the framework's limitations, and its naming and
slice conventions.

The recipe for implementing a provider is in the [provider authoring guide](ProviderAuthoring.md); the
machinery behind the provider is in the [LanguageServer internals guide](LanguageServerInternals.md); the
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
providers. Its rules are in the [internals guide](LanguageServerInternals.md#response-mapping).

## Options

`LanguageServerFeatureProviderOptions` carries the framework tunables, and each member documents its default
and its supported range. A host starts from `LanguageServerFeatureProviderOptions.Default` and overrides with
a `with` expression; each property validates its value when it is assigned and throws
`ArgumentOutOfRangeException` for one outside its supported range.

`PathComparison` is the one comparison under which the provider decides that two paths are one document: the
tracked documents, the per-document lanes and request keys, the pending closes, and the workspace
change buffers all take it from the options. A host with a case-sensitive store sets
`LocalPathComparisonPolicy.CaseSensitive`, because the platform default is an operating-system assumption, not
a probe of the volume. The provider hands the value to the client it creates, which rejects duplicate workspace roots
and coalesces its diagnostics payloads under it. A host that builds the client itself sets
`LanguageServerClientOptions.PathComparison` to the same value.

`FileUriAuthority` decides what a server's `file://server/share/...` URI becomes. The default `LocalOnly` drops the
definition, reference, workspace symbol or edit target that names it, so a host never receives a path on another
machine, and a host whose workspace sits on a network share sets `AllowRemote`, which turns the URI into a UNC path
on Windows. The [threat model](ConsumerIntegration.md#threat-model-of-the-language-server-side) says why `LocalOnly`
is the default.

`ServerOutput` holds the bounds on the lines, frames and log text that the server of the client can make it buffer
or log. The provider hands it to the client it creates, cuts the server text that its own log lines carry, such as
the title of a code action, at the same log-text bound, and the
[client guide](ClientGuide.md#bounds-on-server-output) owns the rules.

`RefreshDebounceDelay` is how long the provider waits after the last change of a document before it requests the
semantic tokens and pulls the diagnostics of that document. A burst of edits then starts one request per feature,
where each request in the middle of the burst would be superseded by the next edit before the server answered it.
An open, a restart replay, a rename and a refresh request from the server start at once, and `didChange` never
waits. A host that wants a request at every change sets the delay to zero, and
[the debouncer](LanguageServerInternals.md#documentrefreshdebouncer) owns the rules.

## Host hooks

`LanguageServerFeatureProviderHooks` carries the delegates for the messages a server sends besides the answers to
requests: a message to show, a question with actions, work-done progress and an edit that the server asks the host
to apply. The provider constructor takes them before the options, and they apply to the client the provider
creates. The provider hands the host the shared models (`WindowMessage`, `WorkDoneProgress`, `WorkspaceEdit`)
instead of the wire payloads, and a hook that the host leaves unset keeps the client's default and does not
advertise the capability. The
[consumer integration guide](ConsumerIntegration.md#server-messages) shows the host side.

## Document synchronization

`LanguageServerFeatureProvider` is the `IDocumentSynchronizationTarget` of its server, so its document members
mirror a document to the server, and a host pairs every open with one close because an open holds a lease. The
[lease semantics](ProviderAuthoring.md#document-lease-semantics) of the authoring guide own the rules.

A host that writes a file calls `SaveDocument` after the write, so a server that asked for `textDocument/didSave`
learns of it. An editor host that keeps its documents in a `DocumentViewCoordinator` does not call these members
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
- **A code-action request sends the diagnostics it names in `CodeActionRequest.Diagnostics`, whatever the cache
  holds.** A request that names none sends the cached diagnostics that intersect its range, so a server's
  diagnostic quick fixes stay reachable.
  - The cached diagnostics describe the content of the last publish. When the document changed after it, the
    context stays empty until the next publish, because the cached positions would describe different text.

## Internal machinery

The document tracker with its snapshots, leases, and records, the per-document operation scheduler, and the
change forwarding to the server are internal framework machinery, not surface: a language package builds on the
provider, and only `FileWatchSpecification` crosses the package boundary, as the profile member that names the
files to watch.

The watching engine is the `Nickelony.Toolkit.FileWatching` package; the [file watching guide](FileWatchingGuide.md)
owns its debounce, retry and recovery rules. The provider supplies the default engine, forwards the changes it
dispatches, and reports an unrecoverable watcher failure through `WorkspaceFileWatchFailed`, whose payload
`Provider.Abstractions` carries because the provider contract raises the event. The framework's tests
substitute the engine, and the tracked-snapshot engine with it, through two factory parameters of the
provider's internal constructor.

## Limitations

- `FileWatcher` uses one `FileSystemWatcher` per `IncludeSubdirectories` value with a fixed-size buffer.
- A filter supports the runtime's simple wildcards only: `*` matches zero or more characters and `?`
  matches exactly one. The watcher and the snapshot walk both match in managed code and read `*.*` as `*`,
  so they select the same files.
- A watch specification rejects empty or whitespace-only filters, directory aliases (`.` and `..`), rooted
  patterns, and patterns containing directory separators.
- A watcher can lose changes: a dispatch that keeps failing stops it, and disposal drops undelivered changes.
  Recovery is a replacement watcher whose missed changes are reconciled through the workspace snapshot, and the
  retry policy is in the [internals guide](LanguageServerInternals.md#workspace-watching).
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

## Naming and slice placement

The file-watching package names the change pipeline with the `FileChange*` noun (`FileChangeBatch`,
`FileChangeDebouncer`, `FileChangeCoalescer`), its native watcher `FileWatcher*` and its supervision and failure
`FileWatch*`.

The protocol side of this package uses `WorkspaceChange*` (`WorkspaceChangeForwarder`, `WorkspaceChangeDispatcher`);
document ownership uses `*Lease*`; and "reference" is reserved for LSP code navigation. Wire DTOs follow the
`*Response`/`*Payload` rule.

The package uses one flat namespace (`Nickelony.Lsp.Provider`); folders express slice ownership
only. A feature folder (`Completion/`, `Hover/`, `Navigation/` and so on) holds the internal provider of that
feature, its response parser, and its converters, and `Markup/` and `Ranges/` hold only the rules several
features share.

The provider's cross-cutting partials sit at the project root, `Session/` holds the context and the services that
every collaborator shares, and the role folders that the slice guard lists keep role names. `ParsedDiagnostics`
and the `DiagnosticEntry` it holds live in `Diagnostics/`; the document tracker caches them through a
`PayloadSlot` that the diagnostics slice declares. A file keeps one top-level type, except where
[rule C9](https://github.com/Nickelony/Toolkit/blob/main/CONVENTIONS.md#contracts-and-shapes) lets a type
share its file with the enum or record that describes one of its members, as `WindowMessage` does with
`WindowMessageKind`. The [internals guide](LanguageServerInternals.md#provider-folder-order) lists the direction in
which the folders depend on each other.
