# LanguageServer client wire guide

The [client guide](ClientGuide.md) covers the rest of the client. This page owns the protocol wire shapes, the
bounds on server output, the hang report, the malformed-payload tolerance, and the client's limitations.

## Protocol wire shapes

Every LSP DTO and its `JsonConverter` lives in the `Nickelony.Lsp.Protocol` package, one folder per feature, in
the `Nickelony.Lsp.Protocol` namespace. A host that drives a provider imports
`Nickelony.Lsp.Client` only; protocol-level code, such as a custom request sent through
`SendRequestAsync`, imports the wire namespace as well.

The wire model is the contract between the client and the provider framework, and it is a package of its own, so code
that reads or writes the same messages takes it without taking the client. The converters are internal.
`LspSerialization` is the public entry point that builds the serializer options: `ForMessages` reads every message of
the server and writes the requests of the host, and `ForPayloads` writes an object that a host builds.
`JsonElementReader` is the public helper that reads one member of a raw JSON element. The server capabilities and the
initialize response that the handshake reads are internal to `Nickelony.Lsp.Client`, because no host receives them: a
host reads the negotiated result through `NegotiatedServerCapabilities`, and a new option of a feature never changes a
public type. The conventions:

- A wire type takes the specification's name as its stem and one suffix:
  - `<Feature>Params` names the parameters of a request or notification.
  - `<Feature>Response` names what a request returns when no other structure carries it.
  - `...Capability` names the value of a `ServerCapabilities` member, an internal type of the client.
  - `...Payload` names any other structure, including a part of a capability (`SemanticTokensLegendPayload`) and a
    structure that a request returns and another structure also carries.
- Every enum, the identifier structures (`TextDocumentIdentifier`) and the specification's root names
  (`ServerCapabilities`, `WorkspaceFolder`) keep the bare specification name. In the suffixed names,
  `Reference` is the find-references request (`ReferenceParams`), not a .NET reference.
- A name the specification gives too generically to read alone takes its slice: `CapabilityRegistrationParams`
  for `RegistrationParams` and `WorkspaceConfigurationParams` for `ConfigurationParams`. `WindowMessageParams`
  serves `window/showMessage` and `window/logMessage`, which share one structure, and a capability record takes
  the name of the `ServerCapabilities` member that advertises it (`CompletionProviderCapability`).
- The references and formatting results are not a `<Feature>Response`: they are bare arrays of
  `LocationPayload` and `TextEditPayload`.
- A result that another structure carries too is a `...Payload`, not a `...Response`:
  - `DocumentDiagnosticReportPayload` is also the type of the `RelatedDocuments` entries of a report.
  - `SignatureHelpPayload` is also the embedded `activeSignatureHelp` of `SignatureHelpContextPayload`, the `context`
    of `SignatureHelpParams`.
  - `WorkspaceEditPayload` is also the `edit` of a code action and of `ApplyWorkspaceEditParams`.
- A wire type's shape follows what the type must guarantee:
  - A `readonly record struct` is the default for requests, params, positions, ranges, identifiers, and flat
    payloads. `default` is a harmless empty value there. A payload that a server sends keeps a member the
    specification requires nullable, so a missing one does not fail a whole response, while the params that a host
    builds for a request keep their required members non-nullable.
  - A `sealed record` is a type that a struct could not keep honest. `default` would skip a validated or non-null
    member (`DefinitionTargetPayload`, `SymbolLocationPayload`, `MarkupContentPayload`), a non-null collection
    the constructor copies (`WorkspaceDocumentChangePayload`), or state beyond the members
    (`PublishDiagnosticsParams.IsMalformed`).
  - A payload with many members, most of them optional, is a `sealed record` as well (`CompletionItemPayload`,
    `DiagnosticPayload`, `CodeActionPayload`, `DocumentSymbolPayload`), and so is a response root whose `null`
    result the client reports as a failure instead of reading it as an empty value.
  - A `readonly record struct` whose every member is nullable by design may copy its collections in its
    constructor, because `default` (every member `null`) is the valid empty value: `WorkspaceEditPayload`.
  - A `sealed class` is a response root that a converter builds around a list or a few optional members
    (`CompletionResponse`, `DefinitionResponse`, `HoverResponse`).
  - A union is an `abstract record` with one `sealed record` per case (`CompletionTextEditPayload`). A union whose
    cases carry no discriminator may be read into one flat record instead (`InlineValuePayload`,
    `DefinitionTargetPayload`, `WorkspaceSymbolPayload`).
- A required member that a type validates is validated in its initializer and in its constructor, so a
  `with` expression cannot bypass the check.
- The DTOs and converters are maintained by hand against the LSP specification, because no protocol package
  supplies this subset without an unwanted dependency.
- No type here references a shared editor model; a new bridge between an LSP payload and an editor payload
  belongs to `Nickelony.Lsp.Provider`.
- The semantic-token wire shapes are wire-only: the raw `int[]` stream and the response payloads live in
  the `SemanticTokens` folder of `Nickelony.Lsp.Protocol`, and the decoded offset-based `SemanticToken` model lives in
  `Nickelony.CodeKit.LanguageFeatures`.
- `MarkupContentPayload` types every markup member, and a markup payload always writes back as `MarkupContent`.
  - A documentation member reads the protocol's `string | MarkupContent`, where a bare string is plain text.
  - `HoverResponse.Contents` is a list of them that reads `MarkupContent`, `MarkedString` and `MarkedString[]`,
    where a bare string is Markdown and a `{ language, value }` code block becomes a fenced Markdown block.
- A signature-help parameter's `label` is a `SignatureHelpParameterLabelPayload`: the label text, or the offsets of
  the label inside the signature label.
- A signature-help `activeParameter` is a `SignatureHelpActiveParameterPayload`: absent, an explicit `null` (no
  parameter is active) or an index as sent. The states stay apart because an absent value on a signature
  defers to the response's value, and `null` does not.
- Public payload collections are `IReadOnlyList<T>`, and a few serializer DTOs keep an array member instead,
  such as `SemanticTokensResponse.Data`. `WorkspaceConfigurationParams.Items` stays an array because its
  converter is declared for `WorkspaceConfigurationItemPayload[]`. Retyping it as `IReadOnlyList<T>` would
  bypass the converter that keeps each `workspace/configuration` entry at its request position.

### Wire names that differ from the specification

A wire type keeps the specification's name as its stem. These types take another stem, because the specification
name is too generic to read alone, one record serves several specification structures, or the specification
names no structure for the shape:

| Wire type | Specification | Why the stem differs |
| --- | --- | --- |
| `CapabilityRegistrationParams`, `CapabilityUnregistrationParams`, `CapabilityRegistrationPayload`, `CapabilityUnregistrationPayload` | `RegistrationParams`, `UnregistrationParams`, `Registration`, `Unregistration` | the slice prefix makes the name readable alone |
| `WorkspaceConfigurationParams`, `WorkspaceConfigurationItemPayload` | `ConfigurationParams`, `ConfigurationItem` | the slice prefix |
| `CodeActionDisabledPayload` | the `disabled` member of `CodeAction` | the specification names no structure for it |
| `WindowMessageParams` | `ShowMessageParams`, `LogMessageParams` | one record serves `window/showMessage` and `window/logMessage` |
| `CompletionRangeTextEditPayload` | `TextEdit` | the completion item's classic edit; `TextEditPayload` is the plain edit |
| `CompletionInsertReplaceTextEditPayload` | `InsertReplaceEdit` | the slice prefix |
| `DefinitionTargetPayload` | `Location`, `LocationLink` | one record reads both shapes |
| `SymbolLocationPayload` | the `location` of `SymbolInformation` | the specification names no structure for it |
| `WorkspaceSymbolLocationPayload` | the `location` of `WorkspaceSymbol`, a `Location` or a bare `{ uri }` | the specification names no structure for it |
| `WorkspaceSymbolPayload`, `WorkspaceSymbolResponse` | `SymbolInformation` and `WorkspaceSymbol`, and the array of either | one record reads both entry shapes, and the response root reads both arrays |
| `WorkspaceDocumentChangePayload` | `TextDocumentEdit`, `CreateFile`, `RenameFile`, `DeleteFile` | one flat record reads the entries of `documentChanges`, and its `Kind` tells the resource operations from a text-document edit |
| `ClientInfoPayload` | the `clientInfo` of `InitializeParams` | the specification names no structure for it |
| `WorkspaceResourceOperationOptionsPayload` | `CreateFileOptions`, `RenameFileOptions`, `DeleteFileOptions` | one record for the options of the three operations |
| `WorkspaceEditChangeAnnotationPayload` | `ChangeAnnotation` | the slice prefix |
| `SignatureHelpParameterLabelPayload` | the `label` of `ParameterInformation` | the specification names no structure for the string or offsets union |
| `SignatureHelpActiveParameterPayload` | the `activeParameter` of `SignatureHelp` and `SignatureInformation` | the specification names no structure for the value, which is a `uinteger` or `null` |
| `ApplyWorkspaceEditResponse` | `ApplyWorkspaceEditResult` | `Response` is the suffix of what a request returns |
| `LinkedEditingRangesResponse` | `LinkedEditingRanges` | `Response` is the suffix of what a request returns, and `LinkedEditingRanges` is the name of the editor model |
| `WorkDoneProgressPayload` | the `WorkDoneProgressBegin`, `WorkDoneProgressReport` and `WorkDoneProgressEnd` values of `$/progress` | one record serves the three reports, told apart by `Kind` |

## Bounds on server output

A server decides how long its lines and its frames are, so `LanguageServerOutputOptions`, which
`LanguageServerClientOptions.ServerOutput` holds, bounds what the client buffers or logs for it:

| Option | Bounds | Past the bound |
| --- | --- | --- |
| `MaxStandardErrorLineCharacters` | One line of standard error | The session ends. |
| `MaxFrameBytes` | One frame of the protocol stream, header block and content together | The session ends. |
| `MaxLoggedTextCharacters` | The server text of one log line, in the client and in the provider that created it | The line is cut and states the length it cut. |

- Each option states its default, which is far above what the supported servers send, and `null` removes
  the bound.
- The client reads the header block of a frame as its bytes arrive and compares the announced size with the bound
  before it buffers the content, so a frame past the bound costs the header block and one read, not its content.
- A frame whose `Content-Length` header the client cannot compare with the bound also ends the session:
  - A value that is not digits, with optional spaces or tabs around them, such as a signed value, ends it.
  - A value with too many digits after its leading zeros ends it.
  - A `Content-Length` line longer than the client tracks ends it, and so does a second `Content-Length` line
    in one frame.
  - The message handler reads some of these forms differently from the client and could let a larger frame
    through, so the client lets through only the plain form: the name in any letter case, then digits with optional
    spaces or tabs around them.
- A session that a bound ends fails with a message that names the option and its value. The failure reaches the
  host in the error log, as the inner exception of each request the loss fails (a
  `LanguageServerConnectionUnavailableException`), and as the `Exception` of a start it ends.
- The client truncates no line and no frame in silence: it never answers a request with half of a frame, and it
  keeps no half of a line.
- The next startup attempt creates a new session, so a server that always exceeds a bound ends each one. A host
  that runs such a server raises the option, as the example of `LanguageServerOutputOptions` shows.
- A host that drives a provider sets the same bounds in `LanguageServerFeatureProviderOptions.ServerOutput`, which
  the provider hands to the client it creates.

## Hang report

A request that waits too long for the server's answer makes the client log one warning that names what happened
on the wire. `LanguageServerClientOptions.HangReport` (a `HangReportOptions`) tunes it:

- The client keeps the last `MaxRecentMessagesPerDirection` messages it sent and received on each session, and
  the requests of either side that have no answer yet. The default is 16 messages each way, and zero turns the
  report off.
- A request that has waited `RequestWaitThreshold` (30 seconds by default) makes the client log the waiting requests,
  with the time each has waited, and the kept messages, with the time since each. The entry is one log call.
- The report cuts each message at the smaller of `MaxMessageCharacters` and
  `ServerOutput.MaxLoggedTextCharacters`, and a cut message states its size in bytes.
- The client logs the same entry at once, whatever the threshold, when it ends a session while a request still waits:
  when the session is marked unresponsive, and when the teardown starts. A provider restarts a hung server after
  consecutive request timeouts, which is usually sooner than `RequestWaitThreshold`.
- A request is reported once. After the first entry, a session reports a request that waited past the threshold only
  when the server sent a message since, so a server that stopped answering produces one entry and not one per
  request, and a server that answers other requests does not hide one that stalls later.
- The client bounds the waiting requests it keeps for each side and drops the oldest beyond the bound, so a request
  that never gets an answer does not grow the session without limit.
- A `workspace/diagnostic` request is never kept as waiting, because a server may hold it open until it has a report,
  so a long pull is not a hang.
- The kept messages include the content of the documents that notifications carry, up to the cut, so a host that must
  keep such text out of its log sets `MaxRecentMessagesPerDirection` to zero.

## Malformed-payload tolerance

A malformed protocol payload follows a per-feature tolerance policy:

| Payload | Tolerance |
|---|---|
| Malformed list entries | skipped with a warning, except `workspace/configuration` request items, which keep their position as a placeholder answered with `null`, selection range chains, which keep their position as an empty chain, and the `data` stream of a semantic-token answer (full, range or delta) and the `edits` of a delta, which are read as sent: a malformed entry fails the answer, and after a failed delta `Nickelony.Lsp.Provider` drops its stored stream and asks for the full set |
| Pull-diagnostics full-report `items` | one malformed diagnostic is skipped with a warning, matching push diagnostics; a non-array `items` root is rejected instead of degrading to an empty report |
| Edit-bearing collections (`documentChanges`, `changes`, `additionalTextEdits`) | a non-array root is rejected instead of degrading to an empty edit list |
| `publishDiagnostics` that cannot be read as well-formed | dropped at the RPC target so it can never clear stored diagnostics (`PublishDiagnosticsParams.IsMalformed` marks a payload a host deserializes directly) |
| Hover response with a malformed optional `range` | contents kept, range dropped |
| Hover `contents` element that is not markup | skipped with a warning; the other elements are kept |
| Documentation member that is neither a string nor a markup object | read as absent with a warning; the item or signature is kept |
| Parameter `label` that is neither a string nor a pair of integers | read as the empty label, so the parameter keeps its position |
| Definition target without a usable absolute URI | skipped; the definition reader is deliberately stricter than its sibling readers because a target is dereferenced to open a document |
| Response nested deeper than the base parser reads, such as a selection range chain or a tree of document symbols | read in full, up to the depth limit of the options from `LspSerialization.ForMessages`; a selection range chain is read in a loop, and a document symbol tree drops the children below a level that the stack of the reading thread cannot hold |
| Request, notification or error nested deeper than the base parser reads | the frame is dropped with a warning and the connection stays open |

## Limitations

### Identity and workspace

- **Document identity follows `IdentityPolicy`.** `LanguageServerClientOptions.IdentityPolicy`, a
  `DocumentIdentityPolicy` of `Nickelony.Toolkit.LocalPaths`, decides whether two workspace roots are duplicates and
  whether two diagnostics payloads are for one document. The [local paths guide](LocalPathsGuide.md#document-identity)
  owns the rules.
  - It defaults to the platform rule (case-insensitive on Windows and macOS, ordinal elsewhere) with no
    declared volume, which is an assumption and not a probe of the volume. A host on a case-sensitive volume
    therefore declares the volume in `VolumePathComparisons` or sets `DefaultPathComparison` to
    `LocalPathComparisonPolicy.CaseSensitive`.
  - A provider hands the client the `IdentityPolicy` of its own options, and a host that builds the client itself
    gives the client and the provider the same `DocumentIdentityPolicy` instance.
- **Workspace folders start as the list the constructor takes.** Each entry is validated: null, empty,
  whitespace-only, and relative entries are rejected, and so are duplicates, by normalized-path identity. Every entry
  is advertised through `workspace/workspaceFolders`, with the first as the primary `rootUri`. A host that never calls
  the [folder members](ClientGuide.md#workspace-folders) keeps that list for the life of the client.
- **An empty list models a folderless session.** The list is valid, and `rootUri` and `workspaceFolders` are sent
  as `null`. The client answers a `workspace/workspaceFolders` request of such a session with `null` as well.
- **Positions are UTF-16 code units.** The client advertises `general.positionEncodings: ["utf-16"]` and fails
  the startup when a server selects another encoding.

### Synchronization and registration

- **Text-document synchronization is required by default.** `RequireTextDocumentSynchronization` rejects servers
  that advertise neither full nor incremental `textDocumentSync`; set it to `false` to accept such servers. A server
  that advertises no `textDocumentSync` is then sent no `didOpen` and no `didClose`.
- **Dynamic registration is opt-in.** Without `HonorDynamicRegistration` the RPC target logs and ignores
  `client/registerCapability` and `client/unregisterCapability`, and the `initialize` payload sets
  `dynamicRegistration` to `false` (see [Dynamic registration](ClientGuide.md#dynamic-registration)).
- **The client sends no document notification itself.** The `willSave` and `willSaveWaitUntil` options of
  `textDocumentSync` read into `NegotiatedCapabilities.SupportsWillSave` and `SupportsWillSaveWaitUntil`, and
  `Nickelony.Lsp.Provider` sends the notification and the request only when the host reports a save in progress
  through `IWillSaveTarget`. It sends `didOpen`/`didClose` unless the server's `openClose` option is `false`, and
  `didSave` only for a server that asks for it through `save` or through a `textDocumentSync` number other than `0`.
- **Pull diagnostics is modeled at the wire level only.** The client ships the `textDocument/diagnostic` and
  `workspace/diagnostic` request payloads, the full and unchanged report shapes, and raises
  `ServerRefreshRequested` with the `Diagnostics` kind. `NegotiatedCapabilities.SupportsWorkspaceDiagnostics`
  reports the `workspaceDiagnostics` option of `diagnosticProvider`, also when a registration states it. The
  request-and-apply loop that refreshes a host's diagnostics cache lives in `Nickelony.Lsp.Provider`, which runs it for a
  server that advertises `diagnosticProvider` and pulls each source by its `identifier`.
- **The `Lua` provider consumes push diagnostics only.** Its client capabilities advertise no pull support, and
  `textDocument/publishDiagnostics` is its only delivery model.

### Requests and files

- **The file operations are read, not sent.** The `workspace.fileOperations` options of the server read into
  `NegotiatedCapabilities.FileOperations`, one filter list per operation, and an empty list means the server
  asked for nothing of that operation. `Nickelony.Lsp.Provider` sends the requests and the notifications when
  the host reports a file operation through `IFileOperationTarget`. The client does not honor dynamic
  registration of file operations.
- **The interface sends generically, and extension methods type it.** `ILanguageServerClient` exposes
  `SendRequestAsync<TResult>`/`SendNotificationAsync` plus the records of `Nickelony.Lsp.Protocol`. The
  extension methods of `LanguageServerClientExtensions`, such as `RequestHoverAsync`, pair a method name with
  its parameter and result types and forward to `SendRequestAsync<TResult>`, so a fake or a decorator of the
  interface sees the same call.
- **An extension method is named for the method it sends.** `Request{Name}Async` names the `LspMethodNames`
  constant it sends, so its number is the specification's (`RequestDocumentSymbolAsync`,
  `RequestReferencesAsync`). A request that no extension method models goes through the generic member.
- **A request or notification with no parameters carries no `params` member.** One sent with `null` parameters
  or an empty list, such as `shutdown` and `exit`, carries none, because a strict server rejects a `params`
  member for a method that takes none.
- **A host sends only the client-to-server methods.** `LspMethodNames` holds the method strings that the two
  members above take. The client sends the lifecycle methods and handles every server-to-client method itself.
- **An error code has a name.** `LspErrorCodes` holds the JSON-RPC and LSP codes that a rejection carries in
  `LanguageServerResponseErrorException.ErrorCode`. A server may answer with a code of its own, so a host that
  branches on the code keeps a branch for every other value.
- **Completion snippets stay raw.** The client forwards `insertTextFormat`, `insertTextMode` and the snippet text
  untouched, so tabstop expansion and indentation stay the consuming host's commit-time concern.
- **`workspace/configuration` request items are answered from the global settings snapshot unless the host
  supplies per-resource settings.** An item that names a `scopeUri` is answered from `ResourceSettingsFactory`
  when it returns settings for that resource, and from the global snapshot when it returns `null`, throws, or
  is not set. Without a settings factory the client answers from an empty snapshot and pushes an empty
  `workspace/didChangeConfiguration` payload.

### Lifecycle

- **Child-process lifetime binding uses a Windows job object.** On other platforms the default guard is a
  no-op, so the client relies on the graceful `shutdown`/`exit` teardown, which waits a short grace period for
  the process to exit on its own after `exit` before forcing termination.
- **A restart is `EnsureStartedAsync` again, and `StopAsync` is the orderly stop.** After the connection was
  marked unhealthy, `EnsureStartedAsync` replaces the session (the documented restart contract). `StopAsync`
  ends the connection with the shutdown sequence and leaves the client able to start another, while disposal
  ends the client for good.
- **`ConnectionUnavailable` reports only the lost generation.** A runtime connection loss exposes no cause. A
  startup failure is the `Exception` of the `LanguageServerStartupResult` that `EnsureStartedAsync` returns to the
  caller whose attempt failed. A server that exits during startup, before or after the `initialize` request, fails with
  a `LanguageServerConnectionUnavailableException` that names the exit code when the client could read it. An error
  answer to `initialize` is a `LanguageServerResponseErrorException` with its code and message, and a server that does
  not answer within `InitializeRequestTimeout` is a `TimeoutException`. A launch or connect failure keeps the exception
  of the transport. Only disposal ends a call with a result that is not ready and carries no `Exception`.
- **`EnsureStartedAsync` requires a cancellation token.** No overload without one exists.
