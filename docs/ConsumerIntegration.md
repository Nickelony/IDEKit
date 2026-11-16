# Consumer integration guide

This guide is the single host-facing source of the lifecycle, threading, and disposal contract a host
follows when consuming a provider package; the package READMEs and the XML documentation summarize it and
link here.

The contract is the same for every language provider, so the `Nickelony.Lsp.Lua` sample
below stands in for `Nickelony.Lsp.Roslyn` (or any future provider): construct the provider, subscribe to callbacks before opening documents, drive the
document lifecycle, and dispose it. Install the Lua package with `dotnet add package Nickelony.Lsp.Lua --prerelease`.

Implementing a language provider rather than consuming one starts with the
[provider authoring guide](ProviderAuthoring.md). [`SampleLanguageServers`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/LanguageServers/SampleLanguageServers.cs)
creates the Lua and Roslyn profiles and a provider over each for a running editor.

## Construction and disposal

Construct the provider during host setup, subscribe to callbacks before opening documents, and dispose it
during host shutdown. The provider owns its underlying client and watcher. Disposal is idempotent and
closes callback admission before releasing those resources; synchronous `Dispose` blocks on the one shared
teardown while `DisposeAsync` awaits it, so neither form can tear the provider down twice or skip it.

To drive a host-managed client instead of launching a server, use the provider's `Create` factory (for
example `LanguageServerFeatureProvider.Create(LuaLanguageServerProfileFactory.Create(), workspaceRootFolderPaths, client)`);
it takes a supplied `ILanguageServerClient` and transfers ownership of it to the provider. A host that needs
only a process setting, such as an environment variable, an extra argument or the working directory, keeps the
provider-created client and overrides the profile's `Launch` instead:
`profile with { Launch = profile.Launch with { EnvironmentVariables = variables } }`.

```csharp
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.Lsp.Lua;
using Nickelony.Lsp.Provider;

// The host supplies workspaceRoot, luaLanguageServerPath, logger, documentUri, the document texts, caretOffset and
// token, and the handlers OnDiagnosticsUpdated and OnSemanticTokensUpdated.
var provider = new LanguageServerFeatureProvider(
    LuaLanguageServerProfileFactory.Create(),
    workspaceRootFolderPaths: [workspaceRoot],
    serverExecutablePath: luaLanguageServerPath,
    logger: logger);

try
{
    provider.DiagnosticsUpdated += OnDiagnosticsUpdated;
    provider.SemanticTokensUpdated += OnSemanticTokensUpdated;

    provider.OpenDocument(documentUri, initialText);

    IReadOnlyList<CompletionItem> items =
        await provider.GetCompletionItemsAsync(
            new CompletionRequest(documentUri, initialText, caretOffset),
            cancellationToken: token);

    provider.UpdateDocument(documentUri, currentText);
    provider.CloseDocument(documentUri);
}
finally
{
    provider.Dispose();
}
```

Subscribe and unsubscribe symmetrically when a host owns a longer-lived provider. After
disposal begins, no new provider callback is admitted; a callback already in progress may
finish. The teardown waits for a running diagnostics or semantic-token handler, because those run on the client's
server-message dispatcher, until the `DisposeWaitTimeout` budget of the client ends, so a handler that disposes the
provider posts the disposal to another thread.

## Events and UI-thread marshaling

Diagnostics, semantic-token, capability, startup-failure, and workspace-file-watcher callbacks
may arrive on background threads. The provider raises each event synchronously on the thread that
reports the change, which can hold the provider's internal startup lock, so a handler must return
promptly and must not synchronously wait on a provider operation.

A handler can also run on the caller's thread, inside the call. The first request or document call starts the
server process before it returns, and a start that fails raises `CapabilitiesChanged` and `StartupFailed` there.

The handlers of one invocation run serially, and a failing handler does not prevent later subscribers
from running. Two invocations of one event can overlap on different threads, so a handler that shares state
guards it. Marshal to the editor UI dispatcher before touching controls, and treat each payload as
an owned immutable snapshot.

Each payload event follows the .NET event pattern (the provider is the sender) and carries one `EventArgs`
(for example `eventArgs.DocumentUri`, `eventArgs.Diagnostics`, or `eventArgs.Failure`).

```csharp
provider.DiagnosticsUpdated += (_, eventArgs) =>
{
    editorDispatcher.Post(() => errorList.Replace(eventArgs.DocumentUri, eventArgs.Diagnostics));
};
```

An editor that shows one document creates its controller with the binding's `DiagnosticsControllerFactory.Create`
instead, which underlines that document's diagnostics, takes only its updates on the editor's dispatcher, and shows
the current diagnostics first (see the [language-features guide](EditorLanguageFeaturesGuide.md#diagnostics)).

`CapabilitiesChanged` means that the host must reread `IsAvailable` and `Capabilities`; the event carries no
payload.

The
[`Capabilities`](https://github.com/Nickelony/Toolkit/blob/main/src/Lsp/Nickelony.Lsp.Provider.Abstractions/ILanguageServerCapabilitiesSource.cs)
snapshot reports the negotiated state of the current session, and every flag is `false` before the first
successful lazy start. A read returns the whole snapshot, so a host that combines several flags never reads half
of an update. Two snapshots compare equal when every flag and each trigger-character list match, so a host that kept
the last snapshot compares it with the reread one to skip work when nothing changed.

Do not make a flag check the only path to a request: issue the request when its documented fallback is
acceptable, or trigger startup through a lifecycle member such as `OpenDocument`, then reread `Capabilities`
after `CapabilitiesChanged`.

### Server messages

A server also sends messages that answer no request: a message to show, progress of its work, a question with
actions, and an edit that a command of its own produced. The host receives them through the optional
`LanguageServerFeatureProviderHooks` that it passes to the provider constructor:

```csharp
var hooks = new LanguageServerFeatureProviderHooks
{
    ShowMessage = message => statusBar.Post($"{message.Kind}: {message.Text}"),
    Progress = progress => statusBar.Post(progress.Title ?? progress.Message ?? progress.Token),
    ApplyWorkspaceEdit = async (edit, cancellationToken) => await ApplyOnUiThreadAsync(edit),
};

using var provider = new LanguageServerFeatureProvider(profile, [workspaceRoot], serverExecutablePath, hooks, logger: logger);
```

- An unset hook keeps the provider's default for its message: the logger receives a message, progress is dropped,
  and a server edit is answered as not applied.
- `LogTrace` receives the server's trace messages as a `ServerTraceMessage`, but the server sends them only while
  its trace level is above `Off`. `LanguageServerFeatureProviderOptions.Trace` sets the level the server starts
  with, and `LanguageServerFeatureProvider.SetTraceAsync` changes it later.
- A set hook also enables the client capability it needs, so the server sends progress, edits and show-document
  requests only to a host that handles them.
- `ShowMessage`, `LogTrace` and `Progress` run one at a time on a thread-pool thread, in the order the server sent the
  messages, so they return promptly and post to the UI: a later server message waits for them, while the answers
  to the host's own requests do not.
- `ShowMessageRequest`, `ApplyWorkspaceEdit` and `ShowDocument` return a task, so no server message waits for them,
  and they may take as long as the answer needs.
- `ShowDocument` receives a `ShowDocumentRequest`: the URI as the server sent it, the `DocumentUri` when it is one,
  whether it is for an external program such as a web browser, and the selection. A host that opens a tab for the
  document answers `true`; a host that confines the server refuses a URI it does not open. `TelemetryEvent` receives
  the JSON payload of each telemetry event.
- `ServerMessages` maps the method name of an extension message that the server sends, such as one of the Razor or ESLint
  servers, to a handler that receives the raw parameters and returns the result; the
  [client guide](ClientGuide.md#host-hooks) owns its rules.
- `ApplyWorkspaceEdit` receives a `WorkspaceEdit` that names its documents by `DocumentUri`, and a host that
  tracks its documents applies it with `WorkspaceEditApplier`. The edit states no document version, so the applier
  plans it against the text its documents hold.
- An edit with a file operation is answered as not applied without reaching the `ApplyWorkspaceEdit` hook unless
  `LanguageServerFeatureProviderOptions.ApplyResourceOperations` is set. A host that sets it receives the create, rename
  and delete steps in `WorkspaceEdit.Changes`, in the order the server sent them, and applies them with
  `WorkspaceEditApplier`. The option also advertises the operations and the `abort` failure handling to the server,
  so a host that sets it must stop at the first step that fails.
- A server that `LanguageServerFeatureProviderOptions.ConfirmAnnotatedEdits` told that annotations are welcome may mark
  the changes of its edit as needing confirmation. The annotations arrive in `TextEdit.Annotation` and
  `ResourceOperation.Annotation`, and `WorkspaceEditApplier` asks through `WorkspaceEditApplierOptions.ConfirmAnnotatedEditAsync`
  before it changes anything. A host answers the server that the edit was applied only when `WorkspaceEditApplyResult.Confirmation`
  is `NotRequired` or `Accepted`.
- A server's edit can name any file the user can write, whatever the workspace roots are, so a host that confines
  the server to its workspace refuses an edit outside it in the `ApplyWorkspaceEdit` hook.
- When the `ApplyWorkspaceEdit` hook throws, the server hears only that the host did not apply the edit.
- The hooks apply to a client that the provider creates. A host that builds its own `LanguageServerClient` passes
  its [client hooks](ClientGuide.md#host-hooks) to the constructor instead.

### Startup failure

`StartupFailed` reports a failed start, and `CapabilitiesChanged` fires when that failure changes the provider
state. A null or blank server path builds a provider with no client, so the first request, `OpenDocument` call or
`UpdateDocument` call reports a persistent failure. The provider does not check that the file exists, so a host that checks the path
first can report the problem itself.

A start that fails, such as one for a missing executable, is reported once as transient and once more as
persistent when the failure threshold is reached. `StartupFailure.Message` is provider-defined text, and
`IsPersistent` is `true` when the host must intervene, for example by recreating the provider with a valid path.
Branch on `StartupFailure.Code`, one of the `ProviderFailureCodes` values, and not on the message: a failed start is
`StartFailed`, a provider with no client is `ClientUnavailable`, and a server that started and died more often
than `MaxServerRestarts` allows within `ServerRestartWindow` is `RestartLimitReached`, which is persistent.
A host that offers a restart after a persistent failure calls `RestartServerAsync` on the provider: it ends the running session,
clears the restart budget and the count of failed starts, and starts the server again with the tracked documents opened on the new
session, so the provider is not recreated. The call returns whether the server is ready afterwards, and a failure of the new
start is reported again.
`Exception` holds the exception that the failed attempt raised, when there was one. A host that words the failure
itself reads `ServerDisplayName`, `LanguageDisplayName`, `IsPersistent` and `ConsecutiveFailures` instead of showing
the message, and it leaves the failure messages of the profile at their defaults, because a blank message suppresses
its report and the event with it. `WorkspaceFileWatchFailure` carries a code and an exception the same way.

```csharp
var provider = new LanguageServerFeatureProvider(
    LuaLanguageServerProfileFactory.Create(),
    workspaceRootFolderPaths: [workspaceRoot],
    serverExecutablePath: luaLanguageServerPath);

provider.StartupFailed += (_, eventArgs) =>
{
    StartupFailure failure = eventArgs.Failure;
    editorDispatcher.Post(() => statusBar.Show(failure.Message, failure.IsPersistent));
};

provider.CapabilitiesChanged += (_, _) =>
{
    editorDispatcher.Post(() => completionMenu.IsEnabled = provider.IsAvailable);
};
```

## Document leases and cancellation

Pair each `OpenDocument` call with one `CloseDocument` call, because an open holds a lease until its close and an
update holds none; the [document lease semantics](ProviderAuthoring.md#document-lease-semantics) own the rules. Call
`SaveDocument` after the host wrote the file, so a server that asked for `textDocument/didSave` learns of it.

A host that keeps its documents in a document store with attached views makes none of these calls itself: a
`DocumentSynchronizer` turns the changes of the tracked documents into them, because the provider is its
`IDocumentSynchronizationTarget`. The [document views guide](DocumentViewsGuide.md#mirroring-documents-to-a-language-server)
shows the wiring.

Each request record carries the `DocumentUri` of the document (a provider of `Nickelony.Lsp` serves the schemes of its
profile, `file` by default, and answers the fallback for any other) and the current document text, and each request method accepts a `CancellationToken`. The supplied text is authoritative for the call: the provider synchronizes its tracked
document to that content before issuing the request, so a request works even when no editor has the
document open.

A server names the document of every location and edit by its URI, and the path read back from the URI can
spell the requested document differently, for example with a lowercase drive letter. The provider therefore
names the requested document the way the request did: a definition there carries no document URI, and a
reference or an edit there carries the request's URI, so a host that compares URIs finds its own document.
Other documents carry the `file` URI of the normalized local path.

A `DiagnosticsUpdated` or `SemanticTokensUpdated` event names its document by the URI the host last opened
or renamed it with, so a diagnostics controller sees the server's pushes too.

```csharp
using var requestCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(2));

try
{
    var items = await provider.GetCompletionItemsAsync(
        new CompletionRequest(documentUri, editorText, caretOffset),
        cancellationToken: requestCancellation.Token);
}
catch (OperationCanceledException) when (requestCancellation.IsCancellationRequested)
{
    // The caller canceled; do not display this as an empty completion result or an error.
}
```

Caller cancellation propagates as `OperationCanceledException`. Provider disposal,
provider-enforced timeouts, internal connection failure, and unsupported capabilities use
the documented fallback value instead; they are not reported as caller cancellation.

## Using the client directly

A host that speaks LSP itself consumes `Nickelony.Lsp.Client.ILanguageServerClient` directly instead of
a provider. The threading, restart, failure-classification, and disposal rules below apply to that surface too; only
the shape differs.

- **Capability reads are lock-free snapshot reads.**
  - `NegotiatedCapabilities` (the [capability snapshot](ClientGuide.md#capability-negotiation)) may be read from
    any thread.
  - A read returns one published snapshot, so the flags and the semantic-token legend of one read belong to
    the same generation; read it again after `EnsureStartedAsync`.
  - A `Supports*` flag reads `false` while the capability is unnegotiated, so the surface does not
    distinguish an unknown capability from an unsupported one.
- **Sends are concurrent.**
  - `SendRequestAsync`, `SendNotificationAsync` and `PushSettingsAsync` may be called concurrently.
  - `EnsureStartedAsync` serializes concurrent startup attempts, and each caller gets the
    `LanguageServerStartupResult` of its own call. A caller that waited behind a start that succeeded gets a ready
    result, and one that waited behind a failed start makes its own attempt and reads that attempt's `Exception`.
- **The client never restarts itself.**
  - A connection failure marks the current connection unhealthy and raises `ConnectionUnavailable`
    (reporting the generation that was active immediately before the loss).
  - The host calls `EnsureStartedAsync` again and re-synchronizes workspace state, so restart policy,
    backoff, and workspace re-sync stay with the host.
  - Every start, a restart included, sends the notifications of
    `LanguageServerClientOptions.SessionStartNotificationsFactory` right after `initialized`, so a host does
    not resend them after a restart.
  - A caller that detects a failure on a captured generation invalidates it with
    `TryMarkConnectionUnhealthy` so it cannot invalidate a newer connection; a generation already
    reported by `ConnectionUnavailable` must not be invalidated again.
  - `StopAsync` ends the current connection with the shutdown sequence, raises `ConnectionUnavailable` for a ready one, and
    leaves the client able to start another; only disposal ends the client.
- **Connection failures are classified by one base type.**
  - Every failure caused by the connection not being usable derives from
    `LanguageServerConnectionException` (itself an `IOException`), so one `catch` covers "no ready
    session yet", "became unavailable", and "superseded".
  - A JSON-RPC error response makes `SendRequestAsync` throw `LanguageServerRequestRejectedException`,
    which carries the server's `ErrorCode`. It derives from `Exception`, not the connection base,
    because the connection stays usable, so the connection `catch` does not cover it.
  - A send that races disposal either throws `ObjectDisposedException` or surfaces as
    `LanguageServerConnectionUnavailableException` when the connection is torn down mid-send;
    `EnsureStartedAsync` returns a result that is not ready when disposal wins after its entry check.
- **Disposal and event delivery.**
  - `Dispose` and `DisposeAsync` share one teardown driven by a single `DisposeWaitTimeout` budget
    (later stages are skipped once it is exhausted); only the first caller performs it and every
    caller observes its completion.
  - Event delivery stops when teardown completes the server-message dispatcher and the subscriber sets:
    no new delivery starts, a queued-but-unstarted payload is dropped, and a handler already started
    runs to completion.
  - Each subscribed payload-event handler runs independently on the thread pool, and it must marshal to the
    thread its consumer requires.
  - Notifications for the same handler run one at a time, and repeated pending payloads may coalesce to the
    latest while it is busy. Different handlers may run concurrently, and a failing handler is isolated.
  - Server messages from an attached session are delivered even before the client reports `IsReady`; only
    detached or unhealthy sessions are fenced.
  - Unlike the payload events, `ConnectionUnavailable` handlers run synchronously on the thread that reports the
    loss.

## Threat model of the language-server side

A language server is a process that reads the workspace and answers with paths and edits, so the host decides which
workspace, which executable and which answers to trust. The agent bridge of `Nickelony.Toolkit.Commands.Mcp` has
[its own threat model](CommandsGuide.md#threat-model).

- **A workspace can supply code that runs.** Roslyn loads the projects it finds, and their analyzers and source
  generators run in the server, so the host passes only roots its user trusts and sets `MaxAutoLoadProjects` to `0`
  for the rest ([Roslyn trust](RoslynGuide.md#trust)).
- **A workspace can name a Lua plugin.** LuaLS can load a plugin that the workspace's `.luarc.json` names, and the
  package leaves that decision to LuaLS and the user ([Lua trust](LuaGuide.md#trust)). Neither package can tell
  whether a root is trusted, so the host asks its user before it passes the root.
- **The server executable is code the host picks.** `serverExecutablePath` becomes the file name of the process start
  as given, with no shell. A bare name is resolved by the operating system and the runtime, which search more than
  one place, among them `PATH` and the current directory of the process.
- **A bare executable name also sets the working directory.** A name with no directory part makes the current
  directory the working directory of the server unless the launch settings name one.
- **The provider checks almost nothing about the executable.** It rejects only a null or blank path and never checks
  that the file exists, who wrote it or what it is, so pass a fully qualified path that the host chose or its user
  installed, never one a workspace file names.
- **A server chooses how much it sends.** A frame, a line of standard error and a message to log have no length
  of their own, so the client bounds each one and ends the session of a server that passes the bound of a frame or
  a line.
- **A host raises a bound for a server that needs more.** The [client guide](ClientGuide.md#bounds-on-server-output)
  names the options.
- **A server names the files.** A `file://` URI with a remote authority, such as `file://server/share/a.lua`, can
  become the UNC path `\\server\share\a.lua` on Windows, and a UNC path can make Windows authenticate to the machine
  the server named.
- **The provider drops files on another machine.** `LanguageServerFeatureProviderOptions.FileUriAuthority` defaults to
  `FileUriAuthorityPolicy.LocalOnly`, so the provider drops a definition, reference, workspace symbol or edit target
  that names another machine, as VS Code blocks UNC hosts unless the user allows them.
- **A host on a network share allows remote authorities.** A host whose workspace sits on a network share sets
  `FileUriAuthorityPolicy.AllowRemote`, which turns such a URI into a UNC path on Windows and still rejects it on other
  platforms. The empty and `localhost` authorities are local under either policy.
- **`FileUriConversion.TryGetPath` takes a policy too.** It is `LocalOnly` unless a call passes the policy. It takes
  only text with the `file:` scheme, so a bare path returns `false`.
- **A stream or a device is rejected.** On Windows, `LocalPath.Normalize` throws `NotSupportedException` for a colon
  after the volume identifier (`a.lua:stream`) and for a path that the operating system resolves into the device
  namespace (`c:\NUL`).
- **A rejected URI is dropped.** `FileUriConversion.TryGetPath` returns `false` for such a URI, so the provider drops
  that location, symbol or edit as it drops any URI it cannot map.
- **Nothing else is screened.** The library keeps no list of reserved device names, because which names are devices
  depends on the Windows version: a name that the running version treats as an ordinary file name, such as `CON` on a
  recent one, reaches the host as a local path.
- **A navigated path touches a file when the host opens or edits it.** The host confines the server to its workspace
  by testing each path with `LocalPath.IsDirectoryOrDescendant` before it opens the path or applies an edit, as the
  [server messages](#server-messages) say for edits.

## Packages and imports by feature

No family has a meta-package. A host references the top package of the feature it uses, and NuGet brings the
packages below it. The first four rows are the common hosts: each names the packages a host references, and the
packages NuGet brings with them. The rows after them name every package and namespace by feature, and a host
imports the namespaces of the features it uses. `{Engine}` is `Wpf` for WPF or `Avalonia` for Avalonia.

| Feature | Packages | Namespaces a host imports |
| --- | --- | --- |
| A host with an editor and language features | `Nickelony.CodeKit.LanguageFeatures.{Engine}`; NuGet brings `Nickelony.CodeKit.Editor.{Engine}`, `Nickelony.CodeKit.LanguageFeatures.Controllers`, `Nickelony.CodeKit.Editor`, `Nickelony.CodeKit.LanguageFeatures`, `Nickelony.CodeKit.Text`, `Nickelony.Toolkit.QuickPick`, `Nickelony.Toolkit.FuzzyMatching`, `Nickelony.Toolkit.AsyncCoordination`, `Nickelony.Toolkit.AsyncCoordination.{Engine}`, `Nickelony.Toolkit.AtomicFiles`, `Nickelony.Toolkit.ColorSpaces`, `Nickelony.Toolkit.WorkspaceState`, `Nickelony.Toolkit.TextDiff`, `Nickelony.Toolkit.TextFiles`, `Nickelony.Toolkit.TextSearch`, `Nickelony.Toolkit.Theming.{Engine}` and `Nickelony.Toolkit.LocalPaths` | The rows for the editor, the language-feature contracts, the controllers and the presenters for one control, below |
| A host with an LSP client alone | `Nickelony.Lsp.Client`; NuGet brings `Nickelony.Lsp.Protocol`, `Nickelony.Toolkit.AsyncCoordination`, `Nickelony.Toolkit.LocalPaths`, `Nickelony.Toolkit.Subprocess` and `Nickelony.Toolkit.Subprocess.Windows` | `Nickelony.Lsp.Client`, `Nickelony.Lsp.Protocol` for protocol-level code, and `Nickelony.Toolkit.Subprocess` for a child-process lifetime guard of its own |
| A command palette in a WPF application with no code editor | `Nickelony.Toolkit.QuickPick.Commands` and `Nickelony.Toolkit.QuickPick.Wpf`, and `Nickelony.Toolkit.KeyBindings.Wpf` when the shortcuts come from key bindings; NuGet brings `Nickelony.Toolkit.QuickPick`, `Nickelony.Toolkit.Commands`, `Nickelony.Toolkit.KeyBindings`, `Nickelony.Toolkit.FuzzyMatching`, `Nickelony.Toolkit.Operations`, `Nickelony.Toolkit.AsyncCoordination`, `Nickelony.Toolkit.LocalPaths` and `Nickelony.Toolkit.Theming.Wpf` | `Nickelony.Toolkit.QuickPick.Commands`, `Nickelony.Toolkit.Commands`, `Nickelony.Toolkit.QuickPick`, `Nickelony.Toolkit.QuickPick.Wpf`, `Nickelony.Toolkit.KeyBindings` and `Nickelony.Toolkit.KeyBindings.Wpf` |
| A command palette in an Avalonia application with no code editor | `Nickelony.Toolkit.QuickPick.Commands` and `Nickelony.Toolkit.QuickPick.Avalonia`, and `Nickelony.Toolkit.KeyBindings.Avalonia` when the shortcuts come from key bindings; NuGet brings `Nickelony.Toolkit.QuickPick`, `Nickelony.Toolkit.Commands`, `Nickelony.Toolkit.KeyBindings`, `Nickelony.Toolkit.FuzzyMatching`, `Nickelony.Toolkit.Operations`, `Nickelony.Toolkit.AsyncCoordination`, `Nickelony.Toolkit.LocalPaths` and `Nickelony.Toolkit.Theming.Avalonia` | `Nickelony.Toolkit.QuickPick.Commands`, `Nickelony.Toolkit.Commands`, `Nickelony.Toolkit.QuickPick`, `Nickelony.Toolkit.QuickPick.Avalonia`, `Nickelony.Toolkit.KeyBindings` and `Nickelony.Toolkit.KeyBindings.Avalonia` |
| A document store | `Nickelony.CodeKit.Documents`; NuGet brings `Nickelony.CodeKit.Text`, `Nickelony.Toolkit.AsyncCoordination`, `Nickelony.Toolkit.AtomicFiles`, `Nickelony.Toolkit.FileWatching`, `Nickelony.Toolkit.LocalPaths`, `Nickelony.Toolkit.TextDiff` and `Nickelony.Toolkit.TextFiles` | `Nickelony.CodeKit.Documents`, `Nickelony.CodeKit.Documents.Drafts`, `Nickelony.CodeKit.Documents.Failures`, `Nickelony.CodeKit.Documents.FileSystem`, `Nickelony.CodeKit.Documents.Reloading` and `Nickelony.CodeKit.Documents.Replacement` |
| Text model, edit kernel, identifiers, diagnostic segments and argument checks | `Nickelony.CodeKit.Text`; NuGet brings `Nickelony.Toolkit.TextDiff` and `Nickelony.Toolkit.TextFiles` | `Nickelony.CodeKit.Text`, `Nickelony.CodeKit.Text.Editing`, `Nickelony.CodeKit.Text.Identifiers`, `Nickelony.CodeKit.Text.Diagnostics` and `Nickelony.CodeKit.Text.Validation` |
| A line diff with a word diff inside the changed lines, hunks to stage or revert, and a three-way merge with conflict decisions | `Nickelony.Toolkit.TextDiff` | `Nickelony.Toolkit.TextDiff` |
| The regular expression that a find text and its case, whole-word and regular-expression switches stand for, over LF and CRLF text | `Nickelony.Toolkit.TextSearch` | `Nickelony.Toolkit.TextSearch` |
| Programmatic edits, comments, comment scanning, auto-closing, diagnostic underline shapes, formatting, indentation, line commands, brackets, character marks, find and replace, and the languages of a file by the format of Visual Studio Code | `Nickelony.CodeKit.Editor` | `Nickelony.CodeKit.Editor.Editing`, `Nickelony.CodeKit.Editor.Comments`, `Nickelony.CodeKit.Editor.Scanning`, `Nickelony.CodeKit.Editor.AutoClosing`, `Nickelony.CodeKit.Editor.Diagnostics`, `Nickelony.CodeKit.Editor.Formatting`, `Nickelony.CodeKit.Editor.Indentation`, `Nickelony.CodeKit.Editor.LineEditing`, `Nickelony.CodeKit.Editor.Brackets`, `Nickelony.CodeKit.Editor.CharacterMarks`, `Nickelony.CodeKit.Editor.FindReplace`, `Nickelony.CodeKit.Editor.Languages` |
| Programmatic edits, comments, comment scanning, auto-closing, diagnostic underline shapes, formatting, indentation, line commands, brackets, character marks, find and replace, wheel zoom | `Nickelony.CodeKit.Editor` | `Nickelony.CodeKit.Editor.Editing`, `Nickelony.CodeKit.Editor.Comments`, `Nickelony.CodeKit.Editor.Scanning`, `Nickelony.CodeKit.Editor.AutoClosing`, `Nickelony.CodeKit.Editor.Diagnostics`, `Nickelony.CodeKit.Editor.Formatting`, `Nickelony.CodeKit.Editor.Indentation`, `Nickelony.CodeKit.Editor.LineEditing`, `Nickelony.CodeKit.Editor.Brackets`, `Nickelony.CodeKit.Editor.CharacterMarks`, `Nickelony.CodeKit.Editor.FindReplace`, `Nickelony.CodeKit.Editor.Zoom` |
| Bookmarks, line status, diff highlights, change notifications, regex highlighting rules, navigation locations, navigation history, the editor contract that the features take, overview ruler geometry, code minimap surfaces, the editor context snapshot that an agent reads | `Nickelony.CodeKit.Editor` | `Nickelony.CodeKit.Editor`, `Nickelony.CodeKit.Editor.Bookmarks`, `Nickelony.CodeKit.Editor.Context`, `Nickelony.CodeKit.Editor.Diff`, `Nickelony.CodeKit.Editor.LineStatus`, `Nickelony.CodeKit.Editor.Notifications`, `Nickelony.CodeKit.Editor.Overview`, `Nickelony.CodeKit.Editor.Highlighting`, `Nickelony.CodeKit.Editor.Navigation` |
| Bookmarks, line status, diff highlights, change notifications, regex highlighting rules, navigation locations, editor navigation targets, overview ruler geometry, code minimap surfaces, the editor context snapshot that an agent reads, a problems list with counts and a filter, links in the text of an output | `Nickelony.CodeKit.Editor` | `Nickelony.CodeKit.Editor.Bookmarks`, `Nickelony.CodeKit.Editor.Context`, `Nickelony.CodeKit.Editor.Diff`, `Nickelony.CodeKit.Editor.LineStatus`, `Nickelony.CodeKit.Editor.Notifications`, `Nickelony.CodeKit.Editor.Overview`, `Nickelony.CodeKit.Editor.Highlighting`, `Nickelony.CodeKit.Editor.Navigation`, `Nickelony.CodeKit.Editor.Problems`, `Nickelony.CodeKit.Editor.Output` |
| Fuzzy matching, word matching and approximate matching | `Nickelony.Toolkit.FuzzyMatching` | `Nickelony.Toolkit.FuzzyMatching` |
| A color value with hexadecimal parsing and formatting, luma and blending, the RGB, HSV and HSL models with an alpha channel and an intensity split | `Nickelony.Toolkit.ColorSpaces` | `Nickelony.Toolkit.ColorSpaces` |
| A catalog of named themes of any type, with aliases and a default | `Nickelony.Toolkit.Theming` | `Nickelony.Toolkit.Theming` |
| Latest-wins request gates, request lifetimes, debouncing, the stop gate, callback containment and the UI-dispatcher contract | `Nickelony.Toolkit.AsyncCoordination` | `Nickelony.Toolkit.AsyncCoordination.Requests`, `Nickelony.Toolkit.AsyncCoordination.Teardown`, `Nickelony.Toolkit.AsyncCoordination.Threading`, `Nickelony.Toolkit.AsyncCoordination.Callbacks` |
| The UI-dispatcher contract over the UI thread of WPF or Avalonia, for a host with no code editor | `Nickelony.Toolkit.AsyncCoordination.{Engine}`; NuGet brings `Nickelony.Toolkit.AsyncCoordination` | `Nickelony.Toolkit.AsyncCoordination.{Engine}` and `Nickelony.Toolkit.AsyncCoordination.Threading` |
| Local path normalization, comparison, on-disk casing and file-URI conversion | `Nickelony.Toolkit.LocalPaths` | `Nickelony.Toolkit.LocalPaths` |
| Writing a file so that a crash or a failed write leaves the old file or the complete new one, and naming the processes that hold a file when Windows refuses a move | `Nickelony.Toolkit.AtomicFiles` | `Nickelony.Toolkit.AtomicFiles` |
| Fitting the saved bounds of a window to the screens that exist now, asking for the attention of the user, and showing progress on its taskbar button | `Nickelony.Toolkit.Windowing.{Engine}`; NuGet brings `Nickelony.Toolkit.Windowing` | `Nickelony.Toolkit.Windowing.{Engine}` and `Nickelony.Toolkit.Windowing` |
| The progress of the running operations of a tracker on the taskbar button of a window | `Nickelony.Toolkit.Windowing.Operations` and `Nickelony.Toolkit.Windowing.{Engine}`; NuGet brings `Nickelony.Toolkit.Windowing`, `Nickelony.Toolkit.Operations` and `Nickelony.Toolkit.AsyncCoordination` | `Nickelony.Toolkit.Windowing.Operations`, `Nickelony.Toolkit.Windowing.{Engine}`, `Nickelony.Toolkit.Windowing` and `Nickelony.Toolkit.Operations` |
| Reading and writing a text file in the encoding it had, with its byte-order mark and an ANSI code-page fallback; the line terminators of a text; the `.editorconfig` settings of a file | `Nickelony.Toolkit.TextFiles` | `Nickelony.Toolkit.TextFiles` |
| The state of a project folder: where it lives, a key for each document, and named state files that are read and written whole | `Nickelony.Toolkit.WorkspaceState`; NuGet brings `Nickelony.Toolkit.AtomicFiles` and `Nickelony.Toolkit.LocalPaths` | `Nickelony.Toolkit.WorkspaceState` |
| The palettes of color slots, the texts and the swatch gesture kinds of a color picker, for a view model that references no UI framework | `Nickelony.Toolkit.ColorPicker`; NuGet brings `Nickelony.Toolkit.ColorSpaces` | `Nickelony.Toolkit.ColorPicker` |
| A color picker with a square, sliders, swatches, fields and a popup, in WPF or Avalonia | `Nickelony.Toolkit.ColorPicker.Wpf` or `Nickelony.Toolkit.ColorPicker.Avalonia`; NuGet brings `Nickelony.Toolkit.ColorPicker`, `Nickelony.Toolkit.ColorSpaces` and `Nickelony.Toolkit.Theming.Wpf` with the WPF package and `Nickelony.Toolkit.Theming.Avalonia` with the Avalonia one | `Nickelony.Toolkit.ColorPicker`, and `Nickelony.Toolkit.ColorPicker.Wpf` or `Nickelony.Toolkit.ColorPicker.Avalonia` |
| Quick pick, command palette and quick open | `Nickelony.Toolkit.QuickPick`, and `Nickelony.Toolkit.QuickPick.Wpf` or `Nickelony.Toolkit.QuickPick.Avalonia`, whose Avalonia package brings `Nickelony.Toolkit.Theming.Avalonia` and whose WPF package brings `Nickelony.Toolkit.Theming.Wpf`; `Nickelony.Toolkit.QuickPick.Files` for the file list, `Nickelony.Toolkit.QuickPick.Commands` for the command mode and `Nickelony.CodeKit.LanguageFeatures.Controllers` for the go to line, open editors and symbol modes | `Nickelony.Toolkit.QuickPick`, `Nickelony.Toolkit.QuickPick.Wpf` or `Nickelony.Toolkit.QuickPick.Avalonia`, `Nickelony.Toolkit.QuickPick.Files`, `Nickelony.Toolkit.QuickPick.Commands`, `Nickelony.CodeKit.LanguageFeatures.Controllers.Navigation`, `Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols` and `Nickelony.CodeKit.LanguageFeatures.Controllers.WorkspaceSymbols` |
| The commands that let an agent read the editor context, move around the open documents, read diagnostics, find symbols and propose a change | `Nickelony.CodeKit.Editor.Commands`; NuGet brings `Nickelony.CodeKit.Editor`, `Nickelony.CodeKit.LanguageFeatures`, `Nickelony.CodeKit.Text`, `Nickelony.Toolkit.AsyncCoordination`, `Nickelony.Toolkit.AtomicFiles`, `Nickelony.Toolkit.ColorSpaces`, `Nickelony.Toolkit.Commands`, `Nickelony.Toolkit.LocalPaths`, `Nickelony.Toolkit.Operations`, `Nickelony.Toolkit.TextDiff`, `Nickelony.Toolkit.TextFiles`, `Nickelony.Toolkit.TextSearch` and `Nickelony.Toolkit.WorkspaceState` | `Nickelony.CodeKit.Editor.Commands` and `Nickelony.CodeKit.Editor.Context` |
| The problems of a task, filed in the problems list of an editor | `Nickelony.CodeKit.Editor.Tasks`; NuGet brings `Nickelony.CodeKit.Editor`, `Nickelony.CodeKit.Text`, `Nickelony.Toolkit.AsyncCoordination`, `Nickelony.Toolkit.AtomicFiles`, `Nickelony.Toolkit.ColorSpaces`, `Nickelony.Toolkit.LocalPaths`, `Nickelony.Toolkit.Subprocess`, `Nickelony.Toolkit.Subprocess.Windows`, `Nickelony.Toolkit.Tasks`, `Nickelony.Toolkit.TextDiff`, `Nickelony.Toolkit.TextFiles`, `Nickelony.Toolkit.TextSearch` and `Nickelony.Toolkit.WorkspaceState` | `Nickelony.CodeKit.Editor.Tasks` and `Nickelony.CodeKit.Editor.Problems` |
| Editor services, margins and renderers for one control, and the adapter that gives the editor contract over its control | `Nickelony.CodeKit.Editor.{Engine}` | `Nickelony.CodeKit.Editor.{Engine}`, `Nickelony.CodeKit.Editor.{Engine}.AutoClosing`, `Nickelony.CodeKit.Editor.{Engine}.Bookmarks`, `Nickelony.CodeKit.Editor.{Engine}.Brackets`, `Nickelony.CodeKit.Editor.{Engine}.CharacterMarks`, `Nickelony.CodeKit.Editor.{Engine}.Diagnostics`, `Nickelony.CodeKit.Editor.{Engine}.Diff`, `Nickelony.CodeKit.Editor.{Engine}.Editing`, `Nickelony.CodeKit.Editor.{Engine}.FindReplace`, `Nickelony.CodeKit.Editor.{Engine}.Folding`, `Nickelony.CodeKit.Editor.{Engine}.Gutter`, `Nickelony.CodeKit.Editor.{Engine}.Highlighting`, `Nickelony.CodeKit.Editor.{Engine}.Indentation`, `Nickelony.CodeKit.Editor.{Engine}.LineStatus`, `Nickelony.CodeKit.Editor.{Engine}.Media`, `Nickelony.CodeKit.Editor.{Engine}.Navigation`, `Nickelony.CodeKit.Editor.{Engine}.Overview`, `Nickelony.CodeKit.Editor.{Engine}.Rendering`, `Nickelony.CodeKit.Editor.{Engine}.Text`, `Nickelony.CodeKit.Editor.{Engine}.Themes`, `Nickelony.CodeKit.Editor.{Engine}.Zoom` |
| Language-feature contracts and records | `Nickelony.CodeKit.LanguageFeatures` | `Nickelony.CodeKit.LanguageFeatures.Completion`, `Nickelony.CodeKit.LanguageFeatures.Hover`, `Nickelony.CodeKit.LanguageFeatures.InlayHints`, `Nickelony.CodeKit.LanguageFeatures.InlineCompletions`, `Nickelony.CodeKit.LanguageFeatures.Refresh`, `Nickelony.CodeKit.LanguageFeatures.SignatureHelp`, `Nickelony.CodeKit.LanguageFeatures.CodeActions`, `Nickelony.CodeKit.LanguageFeatures.CodeLenses`, `Nickelony.CodeKit.LanguageFeatures.Diagnostics`, `Nickelony.CodeKit.LanguageFeatures.DocumentHighlights`, `Nickelony.CodeKit.LanguageFeatures.DocumentLinks`, `Nickelony.CodeKit.LanguageFeatures.DocumentSymbols`, `Nickelony.CodeKit.LanguageFeatures.Editing`, `Nickelony.CodeKit.LanguageFeatures.Folding`, `Nickelony.CodeKit.LanguageFeatures.Formatting`, `Nickelony.CodeKit.LanguageFeatures.Hierarchy`, `Nickelony.CodeKit.LanguageFeatures.Markup`, `Nickelony.CodeKit.LanguageFeatures.Navigation`, `Nickelony.CodeKit.LanguageFeatures.Rename`, `Nickelony.CodeKit.LanguageFeatures.SelectionRanges`, `Nickelony.CodeKit.LanguageFeatures.SemanticTokens`, `Nickelony.CodeKit.LanguageFeatures.Synchronization`, `Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols`, `Nickelony.CodeKit.LanguageFeatures.DocumentColors`, `Nickelony.CodeKit.LanguageFeatures.LinkedEditing`, `Nickelony.CodeKit.LanguageFeatures.InlineValues` |
| Language-feature controllers, completion sessions and snippets, and the providers that answer a feature from the text with no language server | `Nickelony.CodeKit.LanguageFeatures.Controllers` | `Nickelony.CodeKit.LanguageFeatures.Controllers.Breadcrumbs`, `Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions`, `Nickelony.CodeKit.LanguageFeatures.Controllers.CodeLenses`, `Nickelony.CodeKit.LanguageFeatures.Controllers.Completion`, `Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Commit`, `Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets`, `Nickelony.CodeKit.LanguageFeatures.Controllers.Diagnostics`, `Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentHighlights`, `Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentLinks`, `Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols`, `Nickelony.CodeKit.LanguageFeatures.Controllers.Editing`, `Nickelony.CodeKit.LanguageFeatures.Controllers.Folding`, `Nickelony.CodeKit.LanguageFeatures.Controllers.Formatting`, `Nickelony.CodeKit.LanguageFeatures.Controllers.Hierarchy`, `Nickelony.CodeKit.LanguageFeatures.Controllers.Hover`, `Nickelony.CodeKit.LanguageFeatures.Controllers.InlayHints`, `Nickelony.CodeKit.LanguageFeatures.Controllers.InlineCompletions`, `Nickelony.CodeKit.LanguageFeatures.Controllers.Navigation`, `Nickelony.CodeKit.LanguageFeatures.Controllers.SelectionRanges`, `Nickelony.CodeKit.LanguageFeatures.Controllers.SemanticTokens`, `Nickelony.CodeKit.LanguageFeatures.Controllers.SignatureHelp`, `Nickelony.CodeKit.LanguageFeatures.Controllers.StickyScroll`, `Nickelony.CodeKit.LanguageFeatures.Controllers.WorkspaceSymbols`, `Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentColors`, `Nickelony.CodeKit.LanguageFeatures.Controllers.LinkedEditing`, `Nickelony.CodeKit.LanguageFeatures.Controllers.InlineValues` |
| Language-feature controllers and presenters for one control | `Nickelony.CodeKit.LanguageFeatures.{Engine}` | `Nickelony.CodeKit.LanguageFeatures.{Engine}.Breadcrumbs`, `Nickelony.CodeKit.LanguageFeatures.{Engine}.CodeActions`, `Nickelony.CodeKit.LanguageFeatures.{Engine}.CodeLenses`, `Nickelony.CodeKit.LanguageFeatures.{Engine}.Completion`, `Nickelony.CodeKit.LanguageFeatures.{Engine}.Diagnostics`, `Nickelony.CodeKit.LanguageFeatures.{Engine}.DocumentHighlights`, `Nickelony.CodeKit.LanguageFeatures.{Engine}.DocumentLinks`, `Nickelony.CodeKit.LanguageFeatures.{Engine}.Folding`, `Nickelony.CodeKit.LanguageFeatures.{Engine}.Formatting`, `Nickelony.CodeKit.LanguageFeatures.{Engine}.Hover`, `Nickelony.CodeKit.LanguageFeatures.{Engine}.InlayHints`, `Nickelony.CodeKit.LanguageFeatures.{Engine}.InlineCompletions`, `Nickelony.CodeKit.LanguageFeatures.{Engine}.Navigation`, `Nickelony.CodeKit.LanguageFeatures.{Engine}`, `Nickelony.CodeKit.LanguageFeatures.{Engine}.SemanticTokens`, `Nickelony.CodeKit.LanguageFeatures.{Engine}.SignatureHelp`, `Nickelony.CodeKit.LanguageFeatures.{Engine}.StickyScroll`, `Nickelony.CodeKit.LanguageFeatures.{Engine}.DocumentColors`, `Nickelony.CodeKit.LanguageFeatures.{Engine}.LinkedEditing`, `Nickelony.CodeKit.LanguageFeatures.{Engine}.InlineValues` |
| Markdown rendering, and a chat transcript whose answer streams | `Nickelony.CodeKit.Markdown`, `Nickelony.CodeKit.Markdown.{Engine}` | `Nickelony.CodeKit.Markdown`, `Nickelony.CodeKit.Markdown.Transcripts`, `Nickelony.CodeKit.Markdown.Model`, `Nickelony.CodeKit.Markdown.Planning`, `Nickelony.CodeKit.Markdown.{Engine}` |
| Converting the spans, changes and line positions of Roslyn to the text model and back | `Nickelony.CodeKit.Text.Roslyn` | `Nickelony.CodeKit.Text.Roslyn` |
| TextMate highlighting | `Nickelony.CodeKit.TextMate`, `Nickelony.CodeKit.TextMate.{Engine}` | `Nickelony.CodeKit.TextMate`, `Nickelony.CodeKit.TextMate.{Engine}` |
| Importing a color theme file of Visual Studio Code into the colors of the editor, the TextMate rules and the semantic token styles | `Nickelony.CodeKit.Themes`, with `Nickelony.CodeKit.Editor.{Engine}` to write the colors into the resources | `Nickelony.CodeKit.Themes`, `Nickelony.CodeKit.Editor.{Engine}.Themes` |
| A document store with attached views | `Nickelony.CodeKit.Documents`, `Nickelony.CodeKit.Documents.Views`, and `Nickelony.CodeKit.Documents.Views.{Engine}` for the editor view | `Nickelony.CodeKit.Documents`, `Nickelony.CodeKit.Documents.Views.Wpf`, `Nickelony.CodeKit.Documents.Views.Avalonia`, `Nickelony.CodeKit.Documents.Failures`, `Nickelony.CodeKit.Documents.FileSystem`, `Nickelony.CodeKit.Documents.Reloading`, `Nickelony.CodeKit.Documents.Replacement`, `Nickelony.CodeKit.Documents.Views`, `Nickelony.CodeKit.Documents.Views.Autosave`, `Nickelony.CodeKit.Documents.Views.Coordination`, `Nickelony.CodeKit.Documents.Views.Drafts`, `Nickelony.CodeKit.Documents.Views.Review`, `Nickelony.CodeKit.Documents.Views.Layout`, `Nickelony.CodeKit.Documents.Views.Editing`, `Nickelony.CodeKit.Documents.Views.History`, `Nickelony.CodeKit.Documents.Views.Synchronization` |
| A ready language package | `Nickelony.Lsp.Lua` or `Nickelony.Lsp.Roslyn`, with `Nickelony.Lsp.Provider.Abstractions` | `Nickelony.Lsp.Lua` or `Nickelony.Lsp.Roslyn`, `Nickelony.Lsp.Provider`, and `Nickelony.Lsp.Provider.Abstractions` |
| Protocol message types and serializer options, for a client or a server | `Nickelony.Lsp.Protocol` | `Nickelony.Lsp.Protocol` |
| Authoring a provider | `Nickelony.Lsp.Provider` | `Nickelony.Lsp.Provider` |
| Key bindings | `Nickelony.Toolkit.KeyBindings`, and `Nickelony.Toolkit.KeyBindings.Wpf` or `Nickelony.Toolkit.KeyBindings.Avalonia` | `Nickelony.Toolkit.KeyBindings`, and `Nickelony.Toolkit.KeyBindings.Wpf` or `Nickelony.Toolkit.KeyBindings.Avalonia`; `Nickelony.Toolkit.KeyBindings.OverrideEntries` for code that reads or edits the entries of an override document |
| Typed commands with JSON arguments, a parameter schema and a runner | `Nickelony.Toolkit.Commands` | `Nickelony.Toolkit.Commands` |
| Menus and toolbars of a command catalog | `Nickelony.Toolkit.Commands.Surface`, and `Nickelony.Toolkit.Commands.Surface.Wpf` or `Nickelony.Toolkit.Commands.Surface.Avalonia` for the controls | `Nickelony.Toolkit.Commands.Surface`, and `Nickelony.Toolkit.Commands.Surface.Wpf` or `Nickelony.Toolkit.Commands.Surface.Avalonia` |
| An application that a local AI agent drives | `Nickelony.Toolkit.Commands.Mcp`; NuGet brings `Nickelony.Toolkit.Commands`, `Nickelony.Toolkit.AsyncCoordination`, `Nickelony.Toolkit.Operations` and `Nickelony.Toolkit.UserPipes` | `Nickelony.Toolkit.Commands.Mcp` and `Nickelony.Toolkit.Commands` |
| An application whose agent batches commands in one call with a Lua script | `Nickelony.Toolkit.Commands.Mcp.Lua`; NuGet brings `Nickelony.Toolkit.Commands.Mcp`, `Nickelony.Toolkit.Commands`, `Nickelony.Toolkit.AsyncCoordination`, `Nickelony.Toolkit.Operations` and `Nickelony.Toolkit.UserPipes` | `Nickelony.Toolkit.Commands.Mcp.Lua` and `Nickelony.Toolkit.Commands.Mcp` |
| A message box with preset or custom buttons, in WPF or Avalonia, as a window or as an overlay in the owner window | `Nickelony.Toolkit.MessageBox`, and `Nickelony.Toolkit.MessageBox.Wpf` or `Nickelony.Toolkit.MessageBox.Avalonia`; NuGet brings `Nickelony.Toolkit.SpacedPanels.Wpf` and `Nickelony.Toolkit.Theming.Wpf` with the WPF package and `Nickelony.Toolkit.Theming.Avalonia` with the Avalonia one | `Nickelony.Toolkit.MessageBox`, and `Nickelony.Toolkit.MessageBox.Wpf` or `Nickelony.Toolkit.MessageBox.Avalonia` |
| The theme of the lookless controls (the [theming guide](ThemingGuide.md) lists the packages that hold one), the HighContrast variant of the Avalonia ones, and the source that resolves a theme resource for a drawn surface | `Nickelony.Toolkit.Theming.{Engine}` | `Nickelony.Toolkit.Theming.{Engine}` |
| WPF panels with the row, column and item spacing of Avalonia 12 | `Nickelony.Toolkit.SpacedPanels.Wpf` | `Nickelony.Toolkit.SpacedPanels.Wpf` |
| Drag and drop of the items of a list, a tree or any control: the session, the hub, the policies and the coordinators | `Nickelony.Toolkit.DragAndDrop` | `Nickelony.Toolkit.DragAndDrop`, and `Nickelony.Toolkit.DragAndDrop.Adapters` for code that adapts an engine or a control |
| The drag of the system, the reading of a drop, the drop line, the drop highlight, the drop hint and the preview that follows the pointer, in WPF or Avalonia | `Nickelony.Toolkit.DragAndDrop.Wpf` or `Nickelony.Toolkit.DragAndDrop.Avalonia`; NuGet brings `Nickelony.Toolkit.DragAndDrop`, and `Nickelony.Toolkit.Theming.Avalonia` with the Avalonia package | `Nickelony.Toolkit.DragAndDrop.Wpf` or `Nickelony.Toolkit.DragAndDrop.Avalonia` |
| A tree or list of any items with selection, inline rename and drag and drop | `Nickelony.Toolkit.TreeList`; NuGet brings `Nickelony.Toolkit.AsyncCoordination`, `Nickelony.Toolkit.DragAndDrop` and `Nickelony.Toolkit.FuzzyMatching` | `Nickelony.Toolkit.TreeList` and `Nickelony.Toolkit.DragAndDrop` |
| A tree or list on screen, with an inline rename box and drag and drop, in WPF or Avalonia | `Nickelony.Toolkit.TreeList`, and `Nickelony.Toolkit.TreeList.Wpf` or `Nickelony.Toolkit.TreeList.Avalonia` for the view; NuGet brings `Nickelony.Toolkit.AsyncCoordination`, `Nickelony.Toolkit.FuzzyMatching`, `Nickelony.Toolkit.DragAndDrop` and `Nickelony.Toolkit.DragAndDrop.Wpf` or `Nickelony.Toolkit.DragAndDrop.Avalonia`, and `Nickelony.Toolkit.Theming.Wpf` or `Nickelony.Toolkit.Theming.Avalonia` with the package of the engine | `Nickelony.Toolkit.TreeList`, `Nickelony.Toolkit.DragAndDrop`, and `Nickelony.Toolkit.TreeList.Wpf` or `Nickelony.Toolkit.TreeList.Avalonia` |
| Creating, renaming, moving, copying and deleting files with a plan first, name validation, conflicts, a trash and undo | `Nickelony.Toolkit.FileOperations`; NuGet brings `Nickelony.Toolkit.AsyncCoordination`, `Nickelony.Toolkit.FileEnumeration`, `Nickelony.Toolkit.LocalPaths` and `Nickelony.Toolkit.Undo` | `Nickelony.Toolkit.FileOperations` |
| A file explorer over a folder with compact folders, nesting, a watcher and drag and drop | `Nickelony.Toolkit.TreeList.Files`; NuGet brings `Nickelony.Toolkit.TreeList`, `Nickelony.Toolkit.AsyncCoordination`, `Nickelony.Toolkit.AtomicFiles`, `Nickelony.Toolkit.DragAndDrop`, `Nickelony.Toolkit.FileEnumeration`, `Nickelony.Toolkit.FileOperations`, `Nickelony.Toolkit.FileWatching`, `Nickelony.Toolkit.FuzzyMatching`, `Nickelony.Toolkit.LocalPaths` and `Nickelony.Toolkit.Undo` | `Nickelony.Toolkit.TreeList.Files`, `Nickelony.Toolkit.FileOperations` and `Nickelony.Toolkit.TreeList` |
| Floating windows and drop overlays for the editor layout, over a docking library | `Nickelony.CodeKit.Documents.Views.Docking`; NuGet brings `Nickelony.CodeKit.Documents`, `Nickelony.CodeKit.Documents.Views`, `Nickelony.CodeKit.LanguageFeatures`, `Nickelony.CodeKit.Text`, `Nickelony.Toolkit.AsyncCoordination`, `Nickelony.Toolkit.AtomicFiles`, `Nickelony.Toolkit.ColorSpaces`, `Nickelony.Toolkit.FileWatching`, `Nickelony.Toolkit.LocalPaths`, `Nickelony.Toolkit.TextDiff`, `Nickelony.Toolkit.TextFiles`, `Nickelony.Toolkit.Undo` and `Nickelony.Toolkit.Windowing` | `Nickelony.CodeKit.Documents.Views.Docking` |
| Floating windows, drop overlays and dockable panels for the editor layout in WPF, over AvalonDock | `Nickelony.CodeKit.Documents.Views.Docking.AvalonDock.Wpf`; NuGet brings `Nickelony.CodeKit.Documents`, `Nickelony.CodeKit.Documents.Views`, `Nickelony.CodeKit.Documents.Views.Docking`, `Nickelony.CodeKit.LanguageFeatures`, `Nickelony.CodeKit.Text`, `Nickelony.Toolkit.AsyncCoordination`, `Nickelony.Toolkit.AtomicFiles`, `Nickelony.Toolkit.ColorSpaces`, `Nickelony.Toolkit.FileWatching`, `Nickelony.Toolkit.LocalPaths`, `Nickelony.Toolkit.TextDiff`, `Nickelony.Toolkit.TextFiles`, `Nickelony.Toolkit.Undo`, `Nickelony.Toolkit.Windowing` and `Nickelony.Toolkit.Windowing.Wpf` | `Nickelony.CodeKit.Documents.Views.Docking.AvalonDock.Wpf` |
| Floating windows, drop overlays and dockable panels for the editor layout in Avalonia, over Dock | `Nickelony.CodeKit.Documents.Views.Docking.Dock.Avalonia`; NuGet brings `Nickelony.CodeKit.Documents`, `Nickelony.CodeKit.Documents.Views`, `Nickelony.CodeKit.Documents.Views.Docking`, `Nickelony.CodeKit.LanguageFeatures`, `Nickelony.CodeKit.Text`, `Nickelony.Toolkit.AsyncCoordination`, `Nickelony.Toolkit.AtomicFiles`, `Nickelony.Toolkit.ColorSpaces`, `Nickelony.Toolkit.FileWatching`, `Nickelony.Toolkit.LocalPaths`, `Nickelony.Toolkit.TextDiff`, `Nickelony.Toolkit.TextFiles`, `Nickelony.Toolkit.Undo`, `Nickelony.Toolkit.Windowing` and `Nickelony.Toolkit.Windowing.Avalonia` | `Nickelony.CodeKit.Documents.Views.Docking.Dock.Avalonia` |
| File operations whose renames and deletes follow the open documents of a store, and refuse to delete unsaved text | `Nickelony.CodeKit.Documents.Views.FileOperations`; NuGet brings `Nickelony.CodeKit.Documents`, `Nickelony.CodeKit.Documents.Views`, `Nickelony.CodeKit.LanguageFeatures`, `Nickelony.CodeKit.Text`, `Nickelony.Toolkit.AsyncCoordination`, `Nickelony.Toolkit.AtomicFiles`, `Nickelony.Toolkit.ColorSpaces`, `Nickelony.Toolkit.FileEnumeration`, `Nickelony.Toolkit.FileOperations`, `Nickelony.Toolkit.FileWatching`, `Nickelony.Toolkit.LocalPaths`, `Nickelony.Toolkit.TextDiff`, `Nickelony.Toolkit.TextFiles`, `Nickelony.Toolkit.Undo` and `Nickelony.Toolkit.Windowing` | `Nickelony.CodeKit.Documents.Views.FileOperations` and `Nickelony.Toolkit.FileOperations` |
| Localized strings with fallback languages, plural forms and a key check, and a `Localize` markup extension | `Nickelony.Toolkit.Localization`, and `Nickelony.Toolkit.Localization.Wpf` or `Nickelony.Toolkit.Localization.Avalonia` for the markup extension | `Nickelony.Toolkit.Localization`, and `Nickelony.Toolkit.Localization.Wpf` or `Nickelony.Toolkit.Localization.Avalonia` |
| A JSON settings file that is never overwritten when it cannot be read | `Nickelony.Toolkit.Settings`; NuGet brings `Nickelony.Toolkit.AsyncCoordination`, `Nickelony.Toolkit.AtomicFiles` and `Nickelony.Toolkit.LocalPaths` | `Nickelony.Toolkit.Settings` |
| The key-binding overrides in such a file | `Nickelony.Toolkit.Settings.KeyBindings`; NuGet brings `Nickelony.Toolkit.AsyncCoordination`, `Nickelony.Toolkit.AtomicFiles`, `Nickelony.Toolkit.KeyBindings`, `Nickelony.Toolkit.LocalPaths` and `Nickelony.Toolkit.Settings` | `Nickelony.Toolkit.Settings.KeyBindings` and `Nickelony.Toolkit.KeyBindings` |
| The recent items of a quick pick in such a file | `Nickelony.Toolkit.Settings.QuickPick`; NuGet brings `Nickelony.Toolkit.AsyncCoordination`, `Nickelony.Toolkit.AtomicFiles`, `Nickelony.Toolkit.FuzzyMatching`, `Nickelony.Toolkit.LocalPaths`, `Nickelony.Toolkit.QuickPick` and `Nickelony.Toolkit.Settings` | `Nickelony.Toolkit.Settings.QuickPick` and `Nickelony.Toolkit.QuickPick` |
| The title, progress and cancel request of the long operations an application runs | `Nickelony.Toolkit.Operations`; NuGet brings `Nickelony.Toolkit.AsyncCoordination` | `Nickelony.Toolkit.Operations` |
| Undo and redo with one history per context, groups for one user action, entries that span several histories and a saved point | `Nickelony.Toolkit.Undo`; NuGet brings `Nickelony.Toolkit.AsyncCoordination` | `Nickelony.Toolkit.Undo` |
| The undo and redo commands of a command runner over the active history, and one undo step for each command run | `Nickelony.Toolkit.Undo.Commands`; NuGet brings `Nickelony.Toolkit.AsyncCoordination`, `Nickelony.Toolkit.Commands`, `Nickelony.Toolkit.Operations` and `Nickelony.Toolkit.Undo` | `Nickelony.Toolkit.Undo.Commands`, `Nickelony.Toolkit.Commands` and `Nickelony.Toolkit.Undo` |
| A tool run as a task, with variables such as `${file}`, and the lines of its output read as problems | `Nickelony.Toolkit.Tasks`; NuGet brings `Nickelony.Toolkit.AsyncCoordination`, `Nickelony.Toolkit.LocalPaths`, `Nickelony.Toolkit.Subprocess` and `Nickelony.Toolkit.Subprocess.Windows` | `Nickelony.Toolkit.Tasks` |
| A single instance of a desktop application, which hands its command line to a second start, and a request that asks the running executables of an install to save and exit before an update | `Nickelony.Toolkit.SingleInstance`; NuGet brings `Nickelony.Toolkit.AsyncCoordination` and `Nickelony.Toolkit.UserPipes` | `Nickelony.Toolkit.SingleInstance` |
| A named pipe that only the current user can open | `Nickelony.Toolkit.UserPipes` | `Nickelony.Toolkit.UserPipes` |
| Associating a file extension with an application for the current user | `Nickelony.Toolkit.FileAssociation`; NuGet brings `Nickelony.Toolkit.Subprocess` and `Nickelony.Toolkit.Subprocess.Windows` | `Nickelony.Toolkit.FileAssociation` |
| Writing the icon of an application for Windows, macOS and Linux from one image, and replacing the icon of a Windows executable | `Nickelony.Toolkit.NativeIcons`; NuGet brings `Nickelony.Toolkit.AtomicFiles`, `Nickelony.Toolkit.Subprocess` and `Nickelony.Toolkit.Subprocess.Windows` | `Nickelony.Toolkit.NativeIcons` |
| Looking up the icon that the operating system shows for a file | `Nickelony.Toolkit.NativeIcons` | `Nickelony.Toolkit.NativeIcons.Host` |
| Watching workspace files | `Nickelony.Toolkit.FileWatching` | `Nickelony.Toolkit.FileWatching` |
| Listing the files below a folder and excluding some by gitignore-like globs | `Nickelony.Toolkit.FileEnumeration`; NuGet brings `Nickelony.Toolkit.LocalPaths` | `Nickelony.Toolkit.FileEnumeration` |
| Searching and replacing text in the files below a folder | `Nickelony.Toolkit.FileSearch`; NuGet brings `Nickelony.Toolkit.FileEnumeration`, `Nickelony.Toolkit.LocalPaths`, `Nickelony.Toolkit.TextFiles` and `Nickelony.Toolkit.TextSearch` | `Nickelony.Toolkit.FileSearch` |
| Running a process, and ending a child process with its parent | `Nickelony.Toolkit.Subprocess`; NuGet brings `Nickelony.Toolkit.Subprocess.Windows` | `Nickelony.Toolkit.Subprocess`, and `Nickelony.Toolkit.Subprocess.Windows` for a job object of its own |

The binding packages split their namespaces as finely as the neutral packages do, so a feature name imports
the same way in every tier. The cost is more `using` lines: wiring a language feature to one control imports
a contract namespace, a controllers namespace and a binding namespace for that feature, and a host that wants
fewer lines declares them once in a `global using` file.

## Package versions

The packages ship in lockstep and pin each other to an exact version, so a host upgrades every `Nickelony.*`
package it references to the same version in one step. Restore warns about a host that mixes versions
(NU1608), and a host that wants the mismatch to fail the restore lists NU1608 in its `WarningsAsErrors`.

## Testing a local build in a consumer

Restore a local package build into a consumer either into a private `RestorePackagesPath`, or with a version
number nothing has used yet. The order of the feed sources does not guard a restore: a same-version package in
another feed or in the global packages folder can win, so a consumer gate that reuses a version can report a
false pass or a false failure.
