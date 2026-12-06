# Provider framework guide

This guide is the reference for the public surface and conventions of `Nickelony.Lsp.Provider`, the
language-neutral framework of the `Nickelony.Lsp` family. It owns the option type, the host hooks, the
behavior that every provider shares, and the framework's limitations.

The recipe for implementing a provider is in the [provider recipe](ProviderAuthoringRecipeGuide.md). The
machinery behind the provider is in the [provider internals guide](ProviderInternals.md). The host-facing
lifecycle, threading, and disposal contract is in the [consumer integration guide](ConsumerIntegration.md).

## Position

The framework supplies the lifecycle, document synchronization, workspace watching, semantic-token, and
pull-diagnostics machinery that a language package builds on. A language package therefore ships only its
profile instead of re-implementing the orchestration.

The package sits on `Nickelony.Lsp.Provider.Abstractions`, which holds the editor-facing contracts, and on
`Nickelony.Lsp.Client`, which holds the LSP client and the shared primitives. It also references the
`Nickelony.CodeKit.LanguageFeatures` model that the language packages implement against.

`Nickelony.CodeKit.Text` is referenced directly for the text primitives that the document machinery needs. The
document tracker computes incremental edits through `TextIncrementalEditCalculator` and converts their ranges
with `TextLineMap.GetPositionRange`. The semantic-token decoder resolves line and character coordinates
through the same line map.

The client package carries no editor dependency, so the code that converts protocol payloads into editor
models lives in this package, in the response parsers beside the internal feature providers. The [request internals
page](ProviderRequestsInternals.md#response-mapping) owns its rules.

## Options

`LanguageServerFeatureProviderOptions` carries the framework tunables, and each member documents its default
and its supported range. A host starts from `LanguageServerFeatureProviderOptions.Default` and overrides with
a `with` expression. A property with a supported range validates its value when it is assigned, and it throws
`ArgumentOutOfRangeException` for a value outside that range.

`IdentityPolicy` is the one `DocumentIdentityPolicy` under which the provider decides that two spellings of
a document URI are one document. The tracked documents, the per-document lanes and request keys, the pending
closes, and the held refreshes all take its `Comparer`. The workspace watchers and change buffers take its
`DefaultPathComparison`.

A host with a case-sensitive store sets `DefaultPathComparison` to `LocalPathComparisonPolicy.CaseSensitive`, or
declares the volume in `VolumePathComparisons`, because the platform default (case-insensitive on Windows and macOS, ordinal
elsewhere) is an operating-system assumption, not a probe of the volume. A case-only rename is a rename
exactly where the volume that holds the file is case-sensitive.

The provider hands the same instance to the client it creates, and the client rejects duplicate workspace
roots and coalesces its diagnostics payloads under it. A host that builds the client itself sets
`LanguageServerClientOptions.IdentityPolicy` to that instance.

`FileUriAuthority` decides what a server's `file://server/share/...` URI becomes. The default `LocalOnly`
drops the definition, reference, workspace symbol, or edit target that names it, so a host never receives a
path on another machine. A host whose workspace sits on a network share sets `AllowRemote`, which turns the
URI into a UNC path on Windows. The [threat
model](ConsumerIntegration.md#threat-model-of-the-language-server-side) says why `LocalOnly` is the default.

`ServerOutput` holds the bounds on the lines, frames, and log text that the language server can make the
client buffer or log. The provider hands it to the client it creates. It also cuts the server text that its
own log lines carry, such as the title of a code action, at the same log-text bound. The [client
wire guide](ClientWireGuide.md#bounds-on-server-output) owns the rules.

`InitializeRequestTimeout`, `ShutdownRequestTimeout` and `DisposeWaitTimeout` are the lifecycle budgets of the client
that the provider creates (20, 3 and 5 seconds by default). They apply only to a client that the provider creates, and the
members of `LanguageServerClientOptions` of the same names describe what each bounds.

`HangReport` tunes the report that the client logs when a request waits for the server's answer, and the
provider hands it to the client it creates. The provider restarts a server after consecutive request timeouts,
which is usually sooner than the 30 seconds of the report's default threshold, so the client also logs the waiting
requests when it ends such a session. The [client wire guide](ClientWireGuide.md#hang-report) owns the rules.

`Locale` and `ClientInfo` name the language of the user interface and the host application in the
`initialize` request, and the provider hands both to the client it creates. A server may localize its messages
by the locale and log the name of the application. A host that sets neither sends neither.

`Trace` is the trace level the server starts with, and the provider hands it to the client it creates. The
server's trace messages reach `LanguageServerFeatureProviderHooks.LogTrace`. `SetTraceAsync` changes the level
of a running server, and a restart starts the new session with the level set last.

`ReportWorkspaceDiagnostics` makes the provider report the diagnostics of documents the host never opened,
such as the other files of the workspace, whether the server publishes them or answers `workspace/diagnostic`.
The default drops them. The reports arrive through `WorkspaceDiagnosticsChanged` and `GetWorkspaceDiagnostics`
of `IWorkspaceDiagnosticsSource`. They are keyed by the `DocumentUri` the server sent, with the line and
character it gave, because the provider reads no file. A document that the host opens leaves that set and
reports through `IDiagnosticsSource`. The [document internals
page](ProviderDocumentsInternals.md#diagnostics-for-documents-nothing-tracks) owns the rules.

`ApplyResourceOperations` tells the server that the host creates, renames, and deletes files as part of an
edit. Without it, an edit that holds a file operation is dropped whole, so a rename or code action yields no
edit. With it, the edit lists the operations in `WorkspaceEdit.Changes` beside the text edits, in the order to
apply them. A host that sets it applies the edit with `WorkspaceEditApplier`, as the
[file operations in an edit](DocumentViewsEditsGuide.md#file-operations-in-an-edit) section describes.

`ConfirmAnnotatedEdits` tells the server that the host asks the user before it applies an edit whose change
annotations ask for that. With it, the provider advertises `changeAnnotationSupport`, grouped on the label,
and the edits it returns keep each annotation in `TextEdit.Annotation` and `ResourceOperation.Annotation`. A
host that sets it also sets `WorkspaceEditApplierOptions.ConfirmAnnotatedEditAsync`, because an applier with
no such hook refuses an edit that needs confirmation. The [edits that need confirmation](DocumentViewsEditsGuide.md#edits-that-need-confirmation) section describes that path.

`FileWatching`, a `FileWatcherOptions`, sets the debounce, the retry limit, and the buffer size of the watcher
that follows each workspace root, as the [file-watching guide](FileWatchingGuide.md) describes.
`GetWorkspaceFolderName` names the folder of a root in the workspace folders that the client advertises. The
default is the last segment of the path. `InitialDocumentVersion` is the version a document gets when the
provider first mirrors it to the server.

`RefreshDebounceDelay` is how long the provider waits after the last change of a document before it requests
the semantic tokens and pulls that document's diagnostics. A burst of edits then starts one request per
feature, not one per edit, because each request in the middle of the burst would be superseded by the next
edit before the server answered it. An open, a restart replay, a rename, and a refresh request from the server
start at once, and `didChange` never waits. A host that wants a request at every change sets the delay to
zero. The [debouncer](ProviderRequestsInternals.md#documentrefreshdebouncer) owns the rules.

The lifecycle limits are options too. After `MaxConsecutiveStartupFailures` startup failures in a row, or
`MaxServerRestarts` restarts in `ServerRestartWindow`, the provider stays failed until `RestartServerAsync`
starts the server again or the provider is recreated. `RestartServerAsync` and `SetTraceAsync` belong to
`ILanguageServerLifecycleTarget`, so a host that holds only the `ILanguageServerFeatureProvider` interface reaches them
by testing for it.

## Host hooks

`LanguageServerFeatureProviderHooks` carries the delegates for the messages that a server sends besides the
answers to requests: a message to show, a question with actions, work-done progress, and an edit that the
server asks the host to apply. The provider constructor takes the hooks before the options, and they apply to
the client that the provider creates.

The provider hands the host the shared models (`WindowMessage`, `WorkDoneProgress`, and `WorkspaceEdit`)
instead of the wire payloads. A hook that the host leaves unset keeps the client's default, and it does not
advertise the capability.

`ServerMessageHandlers` is the exception. An extension message has no shared model, so its handlers take the raw
parameters, as the [client guide](ClientGuide.md#host-hooks) describes. The [consumer integration
guide](ConsumerIntegration.md#server-messages) shows the host side.

## Document synchronization

`LanguageServerFeatureProvider` is the `IDocumentSynchronizationTarget` of its server, so its document members
mirror a document to the server. A host pairs every open with one close, because an open holds a lease. The
[authoring guide](ProviderAuthoring.md#document-lease-semantics) owns the lease rules.

The provider serves the documents whose URI scheme `LanguageServerProfile.DocumentSchemes` lists, `file` by
default. A call about any other document is a no-op or answers its fallback. A document that is no file, such
as an untitled one, reaches the server under its own URI. A rename is a close of the old URI and an open of
the new one. The [document internals page](ProviderDocumentsInternals.md#schemes-and-the-server-selector) owns
the rules.

A host that creates, renames, or deletes a file wraps the operation in the `RunFileOperationAsync` extension
of `IFileOperationTarget`. That call asks the server for its edit, applies the edit through the host, runs the
operation, and tells the server, as the [provider authoring guide](ProviderAuthoring.md) describes.

A host that writes a file calls `WillSaveDocumentAsync` of `IWillSaveTarget` before the write, and it applies
the edit that the call returns. It calls `MarkDocumentSaved` after the write, so a server that asked for
`textDocument/willSaveWaitUntil` and one that asked for `textDocument/didSave` learn of the save.

An editor host that keeps its documents in a `DocumentViewCoordinator` hands the provider to a
`DocumentSynchronizer`. The synchronizer opens each document once, however many views show it, and it reports
each commit as a save. The [mirroring documents to a language
server](DocumentViewsEditsGuide.md#mirroring-documents-to-a-language-server) section describes it. The
synchronizer sends no will-save, so that host calls `WillSaveDocumentAsync` itself before it writes the file.

## Several servers on one document

A document can have more than one language server: a language service next to a linter, or a server for the
code of a file next to one for its markup. `CompositeLanguageServerFeatureProvider` is an
`ILanguageServerFeatureProvider` over an ordered list of such providers, so it goes where a provider goes:

```csharp
using var provider = new CompositeLanguageServerFeatureProvider([roslyn, linter]);

formatting.AttachOnTypeFormatting(editor, documentUri, provider, optionsFactory);
```

**The controllers keep one provider each.** Every controller and service of an editor binding takes one
contract per feature, and the composite is that contract, so merging the answers of several servers needs no
controller change and no second copy of the merge rules in each binding. A host that gives each feature its
own provider, as the
[sample](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Language/SampleLanguageFeatures.cs)
does, passes the composite wherever it passed that provider.

Other shapes were weighed and left out. A controller that takes a list of providers changes the contract of
every controller and repeats the merge rules in each binding. One `LanguageServerFeatureProvider` over several
clients breaks what the provider holds per server: the startup state, the restart budget, the capability
snapshot, and the request timeouts.

### Routing

A member answers a request when it serves the document and offers the feature:

- **It serves the document** when the `Serves` rule of `CompositeLanguageServerFeatureProviderOptions` says so
  for the member and the document's URI. Without the rule, every member serves every document, which suits two
  servers of one file.
- **A rule can filter by language.** A workspace that holds several languages passes a rule such as the file
  extension, so a server never receives a document of another one. A member that serves a document sees its
  whole text.
- **It offers the feature** unless it is available and its capabilities list no support for it. A member that
  is not available yet is asked, because the request starts it.
- **A typed character** causes a request for completion, signature help, or on-type formatting. Such a request
  goes only to the members whose capabilities list the character, and to a member that is not available yet.
- **A member answers the fallback** of a feature that its server does not advertise, so a server that leaves a
  feature unanswered hides nothing of the other's. A single provider attempts hover, definition, completion,
  and signature help whatever its server advertises.
- **A member that throws** is logged through the optional logger and counts as its fallback. Only the
  cancellation of the caller's token ends the call, as it ends the call of one provider.

### Merging

| Feature | The answer |
| --- | --- |
| Completion items, code actions, document symbols, workspace symbols | The answers of the members, in member order. |
| Inlay hints, code lenses, document colors, inline values | The same, and `null` when no member answered. |
| Inline completions | The same, and a suggestion with the same text, snippet flag and range that two members answer appears once. |
| References, implementations, document highlights, folding ranges | The same, and an entry that two members both answer appears once. |
| Document links | The same, and a link with the same range and target that two members answer appears once. A link without a target stays, because it resolves through its member. |
| Diagnostics, diagnostics of unopened documents | The diagnostics of the members, in member order. |
| Hover | The contents of the members that answered, joined, with the range of the first. The text of a plain-text hover is escaped when another member's hover is Markdown. |
| Definition, type definition, declaration, signature help, selection ranges, rename, formatting, range formatting, on-type formatting, semantic tokens, linked editing, the items that prepare a call or type hierarchy | The answer of the first member that has one, in member order. |
| Prepare rename | The first member that finds the name renameable, otherwise the first answer that is not unsupported. |
| Color presentations, hierarchy expansions | The member that listed the color or the item. |
| Will-save and will-run file operation edits | The edits of the members, as one edit that lists them in member order. |
| Document synchronization, did-run file operations | Every member that serves the document. A member that throws is logged, and the later members are told anyway. |
| Workspace folders | Every member is told. The outcome is `Applied` when a member applied the change, else `Canceled` when a member saw the canceled token, else `Unchanged` when a member held the folder already or held no such folder, else `Unavailable`. A member that throws the cancellation of the caller counts as canceled, and one that throws otherwise counts as unavailable. A path that is blank or relative throws before any member is told. |
| Restart, trace level | Every member that implements `ILanguageServerLifecycleTarget` is told at once, and a member that does not is left alone. A restart is ready when at least one member took the call and every member that took it is ready afterwards (so it also restarts the healthy members); a member that throws counts as not ready, and a composite with no such member, or a disposed one, is not ready. A trace level reaches every such member, and a member that throws is logged while the others are told anyway. |
| Workspace symbol readiness | Loading while a member is, and the wait ends when every member is ready. |
| Capabilities | The union of the members, and the provider is available when a member is. |

- **An item keeps its owner.** A completion item resolves through its own callback. A code action and its
  command belong to the member that offered them. The composite resolves and runs them through that member,
  and asks the members in order for a command it did not offer.
- **A hint, lens, link, or symbol resolves through its owner.** An inlay hint, a code lens, a document link,
  and a workspace symbol resolve through the member that listed them. A hierarchy item belongs to the member
  that listed it, and the composite expands it through that member.
- **A color keeps its member.** The composite remembers the member of each color range of a document until the
  document closes, so a presentation comes from the member that listed the color. A color request that ends
  after the document closed remembers nothing.
- **A request about an unlisted item** goes to the members in order.
- **The edits of one document address the same text.** Each member computes its edit against the text it was
  given. The host that applies the merged edit checks the edits of one document together, so edits that
  overlap fail there and never apply half.
- **The events are the members' events** with the composite as sender. `DiagnosticsChanged` carries the
  diagnostics of every member for the document, not only those of the member that raised it, so a handler
  needs no second read.
- **A merged diagnostics set states the oldest version.** `DiagnosticsChanged` states the oldest version that
  the members state, because the merged set describes the oldest text.
- **`WorkspaceDiagnosticsChanged` works the same way.** It carries the lists of every member that serves the
  document.
- **The composite owns its members** and disposes them with itself. It owns them only once its constructor returns:
  a constructor that throws, for a `null` entry or a duplicate, disposes none, so the caller disposes the members.
- **The composite implements every resolver of its items.** A host passes the composite to the controller and
  never picks a member. An item that no member listed goes to the members in order until one resolves it.

### Embedded languages

A file that mixes languages, such as Razor markup with script and VB.NET regions, needs a server per language
that sees only its own regions. The composite does not map regions. A member that serves a document sees all
of its text, and the composite translates no position.

This package ships no router. A rule that picks members by position inside a document, and maps positions in
and out, can plug into the composite without a change to any public member that exists. Its shape is this:

- **The members stay plain providers.** The server of a region serves a virtual document, which is the file
  with the other regions blanked and has a URI of its own. A member holds it as it holds any document, so the
  provider contract needs no change.
- **The rule is a router.** A router interface takes the URI and a position or range of the file, and it
  answers the members that see it. Each answer carries its virtual document and the mapping of positions
  between that document and the file.
- **The options gain a property.** The router joins `CompositeLanguageServerFeatureProviderOptions` as an
  init-only property beside `Serves`, so a host that sets none compiles and behaves as before. `Serves` still
  narrows the documents first.
- **Routing is one step.** The composite picks the members of every request in one place, from the document
  and the feature, and the router adds the position. A request about a position goes to the members whose
  region holds it, so the merge rules above hold per region.
- **The mapping stays at the edge of the composite.** The composite sends each member the synchronization
  calls of its virtual document, and it rewrites each request to the member's document and position.
- **The answers map back to the file.** The composite maps diagnostic ranges, locations, edits, completion
  replace ranges, and semantic tokens, which join by position.
- **The file's diagnostics come from the composite.** `GetDiagnostics` and `DiagnosticsChanged` already answer
  for the file and not for a member, so a host sees the diagnostics of the file whatever the members raise.
- **The controllers see the same contract.** The composite stays the one provider of each feature, so no
  controller or binding changes.

The region map, the virtual documents, and the position mapping belong to the router, which a host or a
language package supplies.

## Feature behavior

These rules hold for every language package, whichever server answers.

- **A diagnostic without a severity reads as an error.** An unknown severity reads as a warning, because the
  protocol defines no default. A diagnostic message is trimmed, and a blank one becomes the profile's
  `DiagnosticMappingPolicy.UnknownMessage`.
- **A diagnostic carries the tags, the related locations, and the documentation link that the server sent.**
  The client advertises `tagSupport` for both tags, `relatedInformation`, and `codeDescriptionSupport` for
  push and pull diagnostics alike.
- **A related location takes its document's URI when it names the diagnostic's own document.** One that cannot
  be read is dropped alone, and a `codeDescription.href` that is no absolute URI leaves no link.
- **A profile can mark deprecated codes.** `DiagnosticMappingPolicy.DeprecatedCodes` lists the codes of a
  server that reports a deprecated symbol without the deprecated tag, and the provider adds the tag for them.
- **A rename with a blank new name is `Rejected` without a request.** The result of a rename tells why there is no edit: a
  server's rejection is `Rejected` with its message, and an edit with file operations that the host did not ask for is
  `FileOperationsWithheld`.
- **Formatting returns the server's edits as a list of `TextEdit`.** They address the document of the request, so they
  name no document. An empty list says that the document needs no change, and `null` says that the server does not format or
  gave no answer.
- **A code-action request sends the diagnostics it names in `CodeActionRequest.Diagnostics`, whatever the
  cache holds.** A request that names none sends the cached diagnostics that intersect its range, so a
  server's diagnostic quick fixes stay reachable.
  - The cached diagnostics describe the content of the last publish. When the document changed after it, the
    context stays empty until the next publish, because the cached positions would describe different text.

## Limitations

- The watching limits belong to the engine. The [file watching guide](FileWatchingGuide.md) owns the filter
  grammar, the `FileSystemWatcher` buffers, the retry policy, and what a watcher can lose.
- A recoverable forwarding failure replays the whole batch, so a settings push that reached the server before
  the failure is sent again. The repeat is safe because `workspace/didChangeConfiguration` and
  `workspace/didChangeWatchedFiles` are idempotent, and per-notification progress would need a new forwarding
  callback surface.
- An `IOException` thrown by `ILanguageServerClient.EnsureStartedAsync` marks the connection unavailable
  without a generation check. `LanguageServerClient` reports a startup failure by returning a result that is
  not ready and never throws one, so only a custom client reaches that path.
- Hover reads its response through the tolerant `HoverResponseJsonConverter`, but rename reads
  `WorkspaceEditPayload` without a root converter. A workspace-edit shape that the strict payload type rejects
  therefore yields the fallback `null`. A tolerant root converter waits for a real server that sends such a
  shape.
