# Provider authoring guide

This guide shows how to add a language to the `Nickelony.Lsp` family. It is the provider-side counterpart of
the host-facing [consumer integration guide](ConsumerIntegration.md). It owns the package shape, the traps and
the server constraints. The numbered steps belong to the recipe:

- The [provider recipe](ProviderAuthoringRecipeGuide.md) owns the numbered steps that build a language profile
  and the provider that runs it.

A language package ships a factory that returns a `LanguageServerProfile` from `Nickelony.Lsp.Provider`: the
identifiers, watch patterns, handshake payloads and rules of one language server. The host hands the profile
to the sealed `LanguageServerFeatureProvider`, which implements every feature. The LuaLS-backed
`Nickelony.Lsp.Lua` is the verified reference implementation.

When several languages share one server binary, one factory serves them all and a language selector carries
what differs. `Nickelony.Lsp.Roslyn` serves C# and Visual Basic this way. See [Sharing a server across
languages](#sharing-a-server-across-languages).

## Package shape

A language package sits on the framework packages:

- `Nickelony.Lsp.Provider` is the provider framework, with these parts:
  - The provider is the sealed `LanguageServerFeatureProvider`. It implements the aggregate interface
    (`ILanguageServerFeatureProvider`, in `Provider.Abstractions`), which inherits the language-feature
    contracts and sources and the document synchronization target (`IDocumentSynchronizationTarget`).
  - The authoring surface is what a language package builds: `LanguageServerProfile` with its
    `FileWatchSpecification` list and `LanguageServerProfileHooks`, the `DiagnosticMappingPolicy`,
    and the `LanguageServerClientCapabilitiesOptions` with its capability deltas.
  - The tunables are the provider options (`LanguageServerFeatureProviderOptions`).
  - The internal [response mapping](ProviderRequestsInternals.md#response-mapping), document tracking,
    semantic-token decoding, forwarding, snapshot tracking, scheduling, lifecycle, synchronization, watching,
    and request machinery sit behind the provider.
- `Nickelony.Lsp.Provider.Abstractions` holds the editor-facing contracts: the provider interface
  (`ILanguageServerFeatureProvider`), the capability snapshot (`LanguageServerFeatureProviderCapabilities` and
  its source `ILanguageServerCapabilitiesSource`), the startup-failure and watcher-failure payloads, and the
  lifecycle rules that a provider honors. The feature contracts that it inherits live in
  `Nickelony.CodeKit.LanguageFeatures`.
- `Nickelony.Lsp.Client` holds the LSP connection: process launch and JSON-RPC hosting, the initialize
  handshake and the capability snapshot.
- `Nickelony.Lsp.Protocol` holds the protocol payloads, one folder per feature, and the serializer options
  that read and write them.

### What a language package owns

`Provider.Abstractions` and `Provider` depend on the `CodeKit` packages for the editor models. `Client` and
`Protocol` deliberately reference no `CodeKit` package and not `Provider.Abstractions`. The code that converts
protocol payloads into editor models therefore lives in `Provider`, which bridges them. A language package
references the framework and owns these parts:

- The profile factory is one public static class that returns a `LanguageServerProfile`. It sets the language
  identifier, the display names, the watch specifications, the diagnostic mapping policy (when its rules differ from
  `DiagnosticMappingPolicy.Default`), the client capabilities, the launch settings (`Launch`), the responsiveness probe
  (`ResponsivenessProbe`, when it needs another request than the default) and the hooks. It leaves `DocumentSchemes` at `file` unless its server handles a
  document that is no file.
- The hooks cover the configuration-file rule, the settings document, and the initialization options. They
  also cover, optionally, the notifications sent on each session start (`SessionStartNotificationsFactory`),
  the actions that a server leaves to the client to interpret (`ClientCodeActionsFactory`), and the completion
  edits that it leaves to the client (`ClientCompletionEditFactory`). Each hook has a default, so the profile
  sets only the hooks that its language has. `LanguageServerProfileHooks.Default` fits a language that has
  none of them.
- The profile sets the startup-failure messages only when its wording differs from the defaults, which the
  profile builds from the display names.
- The package declares the option type (Lua: `LuaLanguageServerOptions`; Roslyn:
  `RoslynLanguageServerOptions`). It feeds the option values into the hooks, the launch settings and the
  workspace conventions, such as the watched file patterns and the configuration-file refresh rule.
- It adds no response mapping and no member to the provider. The framework supplies the standard feature
  request-and-parse.

### Public surface

- A language package keeps everything beyond its factory and option type internal. The Lua package's public
  surface is the factory (`LuaLanguageServerProfileFactory`) and the language option type
  (`LuaLanguageServerOptions`). The Roslyn package adds the language selector (`RoslynLanguage`) to its
  factory and option type.
- The framework tracks documents and caches the diagnostics and semantic-token payloads of the server itself.
  A language package therefore needs no tracker and declares no state type.
- Every other member of the provider is internal or private. The collaborators and the request pipeline serve
  the framework's own tests, and the rest is implementation, so a language package never reaches them. An
  `InternalsVisibleTo` grant names only a test assembly ([architecture
  guide](ArchitectureGuide.md#internals)).
- Keep a new language package that small, and raise members to public only when a host needs them.

### What a new package touches

A new language package is a project below `src/Lsp/` with a test project, a readme, both `PublicAPI` baselines
and an entry in `Nickelony.slnx`. The build and the guards of `tests/Nickelony.Repository.Tests` keep these in
step with it:

- `Directory.Build.targets` guards the package by its name, which ends in neither `.Wpf` nor `.Avalonia`. The
  build therefore refuses a UI-framework reference in it, with no list to edit.
- The dependency diagram of the root `README.md` gets a line for the package, and the import map of the
  [package import map](ConsumerIntegrationImportMap.md#packages-and-imports-by-feature) gets a row.
- `ProjectReferenceGuardTests` lists what a language package may reference, so a reference outside that list
  is a decision made there. The package needs no row of its own.
- `FolderCycleGuardTests` lists a package whose source sits at the package root, as the Lua package's does.
- `PublicSurfaceGuardTests` gives a public type that no other library or sample names a row, with the reason
  it stays public.

### Sharing a server across languages

When several languages share one server binary, one factory serves them all. It takes a language selector (for
Roslyn, the `RoslynLanguage` enum) and maps it to an internal descriptor. The descriptor holds the language's
identity (the language identifier and the display name) and its own source and project watch patterns. The
factory composes those patterns with the shared build inputs, which are declared once. It builds every
language-neutral value (the handshake, the server arguments, the settings and the diagnostic mapping) for all
of the languages.

One provider instance serves one language-server session. A profile for a server of several languages sets
`LanguageIdsByExtension`. That opens each document with the language identifier of its file extension, and it
falls back to `LanguageId` for any other extension. A workspace that mixes the languages therefore runs one
provider and one server process.

Use this shape when one server binary serves several languages, as `Nickelony.Lsp.Roslyn` does for C# and
Visual Basic ([Roslyn guide](RoslynGuide.md#position)). Use the standalone shape above when the server *is*
the language.

Consequences to plan for:

- The selector is a closed set, because the server serves a fixed set of languages. A host therefore cannot
  declare a language that the server would not analyze. The descriptor is internal, and a test that needs
  another identifier reaches the factory overload that takes it.
- The default failure messages name the server and the language apart. A profile whose server name already
  holds the language sets its failure messages itself.

## Traps

### Path normalization contract

- Normalize every host-supplied path at the public boundary with `LocalPath.TryNormalize`. An unusable path,
  which includes a relative one, is a no-op or an empty result, never a throw. Work with normalized paths
  internally, as dictionary keys, for routing and for comparisons.
- Convert to protocol URIs with `FileUriConversion.FromPath(normalizedPath)`, and convert back with
  `FileUriConversion.TryGetPath`. The latter rejects a remote authority unless the call passes
  `FileUriAuthorityPolicy.AllowRemote`.
- The framework compares documents through `LanguageServerFeatureProviderOptions.IdentityPolicy`, whose
  `DefaultPathComparison` defaults to `LocalPathComparisonPolicy.ForCurrentPlatform`. Windows and macOS are
  case-insensitive under that default. A language package compares the file-name parts that it matches itself,
  such as extensions, with the platform policy (`Comparer` for dictionary keys, `Comparison` for string
  operations).
- A document is identified by its `DocumentUri` end to end. There is no document-to-root routing layer. Roots
  only shape the initialize payload and the watch supervisors.
- A case-only rename refers to the same document under a case-insensitive document identity. The provider must
  treat it as a no-op instead of closing and reopening the document.

### Zero-based coordinates and UTF-16

The provider requests carry document offsets, and the request pipeline maps them to positions with the
document's `TextLineMap`. The [language features
guide](LanguageFeaturesGuide.md#text-and-position-conventions) defines those conventions. LSP fixes protocol
characters to UTF-16 code units, and the client never negotiates another encoding.

- `TextLineMap` clamps out-of-document coordinates instead of failing. The framework's range mapping, by
  contrast, rejects a negative or reversed protocol range.
- A negative offset, or one past the end of the document, is clamped to the document when the request pipeline
  maps it to a position.
- A reversed range cannot be converted, so drop it, along with its containing edit or entry, rather than
  guessing. Keep the protocol numeric accessible, so that the mapping layer chooses the fallback.

### Snapshot ownership

- Every payload that a provider publishes or caches is an owned immutable snapshot, detached from internal
  state. Consumers must never observe a later mutation through an earlier event.
- Tracked documents are content plus version. Caches are version-fenced, so a payload parsed against an older
  snapshot cannot overwrite newer state.
- Diagnostics for never-synchronized documents are dropped, because without tracked content the server ranges
  cannot be mapped.

### Threading and disposal

- Callbacks may arrive on background threads, so a handler never assumes the UI thread.
- The dispose token source is deliberately never disposed by the provider. Request paths may still link
  timeout tokens against it during disposal, and linking the token of a disposed source throws
  `ObjectDisposedException` instead of surfacing the documented fallback value.

### Hook fault containment

- The framework contains the profile delegates that it calls around its own work, which are the
  configuration-path probe and the word rule of the diagnostic mapping policy. A fault is logged as contained,
  and the operation still reports its documented result.
- The client contains a fault of its settings factory in the same way. The push is skipped and logged, so the
  watched-files notification still goes out.
- Failure text comes from the profile. The profile supplies the startup-failure and client-unavailable messages,
  which default to sentences built from the display names. A language package sets them when its wording
  carries installation instructions or product names.
- The watcher-failure message is host-neutral framework copy. The framework authors it, and a host localizes
  it by mapping the message at its own presentation layer.

### Lazy startup and capability flags

- The startup state object owns the state transitions, the failure counters and the connection generation
  fencing that makes stale connection events harmless. Transitions are ignored once disposal starts, and the
  disposed state is terminal.
- Capability values are valid for one connection generation. Read them through the client, never cache them
  across restarts, and raise `CapabilitiesChanged` whenever a restart or a connection loss may have changed
  them. Hosts re-read `IsAvailable` and `Capabilities` on that event.
- `IsAvailable` is a projection of four facts: a ready session, a provider that is not disposing, a ready
  client, and a successful startup.

### Generation invariants

The startup state, the client's connection state and the request runner each fence their state by connection
generation, as the [client](ClientInternals.md) and [provider](ProviderInternals.md) internals guides
describe. A change to one keeps the shared rule: act on a generation only after observing that it is still the
current one, and never let an event for generation N affect generation N+1.

### Request dispatch and timeout policy

- Feature requests go through the shared request runner and the document-request pipeline. The pipeline runs
  these steps in order:
  1. Ensure the connection is started, because capability values exist only after the initialize handshake.
  2. Check the capability gate.
  3. Synchronize the document, which also acquires the temporary request lease.
  4. Send with the per-request timeout.
  5. Parse, and release the lease in `finally` when this request acquired one, so that caller cancellation
    cannot leak it.
- The release is bound to the record itself (`DocumentRequestLease`), so a rename that relocates the record
  cannot strand the lease.
- An unsupported request therefore produces no document traffic at all.
- Caller cancellation is the only `OperationCanceledException` that escapes to the caller. The provider
  rethrows it when the caller's token fired. Provider disposal, provider timeouts, internal connection
  failure, server rejections and unsupported capabilities produce the documented fallback value instead.
- Each request runs under `RequestTimeout`. `RequestTimeoutRestartThreshold` consecutive timeouts mark the
  connection unhealthy, so the next request restarts it. A server answer, a server rejection, an unprocessable
  response and a successful start each reset that count.
- The [options](ProviderGuide.md#options) state the defaults, and the setting for a server that legitimately
  exceeds the timeout while it indexes a workspace.
- `MaxServerRestarts` counts the starts that follow a server that exited or lost its connection. A second
  count of the same limit holds the timeout-driven restarts, so a server that stays slow ends in the failed
  state with a `RestartLimitReached` report.

> [!WARNING]
> Timeout-driven restarts are a deliberate fail-safe for an unresponsive server, and they deviate from mainstream language-server clients. They end the session without the graceful shutdown unless the profile's responsiveness probe is answered.

### Document lease semantics

- One `OpenDocument` call acquires one open lease. Pair each with one `CloseDocument` call, so repeated opens
  require repeated closes. `UpdateDocument` acquires no lease.
- Request paths acquire a temporary request lease and release it after completion.
- Idle documents beyond the cap (`LanguageServerFeatureProviderOptions.MaxTrackedIdleDocuments`, in the
  [options](ProviderGuide.md#options)) are trimmed with a `didClose` each time a request releases its lease.
  Documents held by an open lease are never trimmed.
- A close deferred because a request lease was still active completes when that lease is released.
- A restart reopens the documents that only a request lease holds as well, so the one retry of a request finds
  its document open on the new connection.
- Forward `didClose` only when a server session is running. Starting a server merely to close a document is
  wasteful, and it can race disposal.
- Closes run in the document's own lane and recheck the tracked state. A close that arrives during a restart
  replay therefore still closes a document that the replay reopened, instead of leaving a phantom server-open
  copy.
- The calls on one document reach its lane in the order that the host made them, also while an earlier call
  waits for the connection to start. A close made after an open therefore closes the document that the open
  opened.
- An open ends the updates of its document that still wait for the connection. A rename ends them for the old
  document of the rename. A close does not end them. Each update that the host made before a close reaches the
  server before the close does, so the update cannot recreate the record that the close removes.
- A rename takes the place of a call on both of its documents. It therefore applies after every earlier call
  on either document, also while one of them waits for the connection to start.
- A save reaches the server after every change that the host made before it. A call on another document never
  waits for it.

### Test strategy

- Unit slices fake `ILanguageServerClient` for captured notifications and scripted request answers. They grant
  a provider package's internals to its own test project with `InternalsVisibleTo`, and they pin handshake
  factories with payload tests and parsers with raw-JSON tests per feature.
- The Lua tests have an opt-in `Integration/` suite that drives the real server executable. It reports
  inconclusive when none is configured. Reserve it for emission questions that the fake cannot answer.
- A host or a package fakes or decorates the whole `ILanguageServerFeatureProvider` contract by deriving from
  `LanguageServerFeatureProviderBase`, which answers the documented fallback of every member (not available, no
  capabilities, an empty list or `null` for a request, no event). The subclass overrides the features it serves and
  raises an event through the protected `Raise` member of that event.

## Server compatibility constraints

The client makes fixed choices that a candidate language server must fit:

- The server process working directory defaults to the executable's folder. Set `WorkingDirectory` on
  the profile's `Launch` to pin another folder, such as the workspace root.
- Positions are zero-based UTF-16 code units. See [Zero-based coordinates and
  UTF-16](#zero-based-coordinates-and-utf-16).
- Diagnostics arrive by push and, when the server advertises it, by pull. The framework consumes
  `textDocument/publishDiagnostics` when the server pushes. It also runs a `textDocument/diagnostic` pull loop
  when the server advertises `diagnosticProvider` (`NegotiatedCapabilities.SupportsPullDiagnostics`). Both
  delivery models feed the same diagnostic mapping and `DiagnosticsChanged` event.
- Dynamic registration is opt-in through `LanguageServerFeatureProviderOptions.HonorDynamicRegistration`
  ([client guide](ClientGuide.md#dynamic-registration)). The workspace folders that can change at run time are
  in the [client guide](ClientGuide.md#workspace-folders).
