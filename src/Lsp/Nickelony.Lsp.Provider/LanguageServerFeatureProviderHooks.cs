using System.Text.Json;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// The delegates through which a host receives the messages that a language server sends it besides the answers
/// to its requests.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>Every hook is optional, and the hooks apply only to a client that the provider creates.</description>
/// </item>
/// <item>
/// <description>
/// Without <see cref="ShowMessage"/> and <see cref="ShowMessageRequestAsync"/> the provider logs
/// a server message at the level of its kind, without <see cref="LogTrace"/> it logs a trace message at debug level,
/// without <see cref="Progress"/> it drops the progress reports, and without <see cref="ApplyWorkspaceEditAsync"/>
/// it answers that it did not apply an edit.
/// </description>
/// </item>
/// <item>
/// <description>
/// A hook that is set also enables the client capability it needs, so a server sends progress and edits only to a host
/// that handles them.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="ShowMessage"/>, <see cref="LogTrace"/> and <see cref="Progress"/> run one at a time
/// on a thread-pool thread, in the order the server sent the messages, so they return promptly: a later server message
/// waits for them, while the answers to the host's own requests do not. A host that touches its UI posts to it.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="ShowMessageRequestAsync"/>, <see cref="ApplyWorkspaceEditAsync"/> and <see cref="ShowDocumentAsync"/> return
/// a task, so no server message waits for them and they may take as long as the answer needs. Each starts on a thread-pool
/// thread, so a host that touches its UI awaits the UI thread inside them.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="ShowMessageRequestAsync"/> and <see cref="ShowDocumentAsync"/> are reentrant: a call can start before
/// an earlier one returns, because a host shows each message and each document on its own.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="ApplyWorkspaceEditAsync"/> calls run one at a time in the order the server sent the requests,
/// because two edits applied at once can interleave on one document.
/// </description>
/// </item>
/// <item><description>A hook that throws is logged and answers as an unset hook does.</description></item>
/// </list>
/// </remarks>
public sealed class LanguageServerFeatureProviderHooks
{
	/// <summary>
	/// Receives a message that the server asks the host to show, or <see langword="null"/> to log it.
	/// </summary>
	public Action<WindowMessage>? ShowMessage { get; init; }

	/// <summary>
	/// Answers a message that offers actions with the title of the chosen action,
	/// or <see langword="null"/> when the user chose none.
	/// </summary>
	/// <remarks>
	/// A <see langword="null"/> hook logs the message and answers that the user chose none. A title that names
	/// none of the message's actions counts as no choice.
	/// </remarks>
	public Func<WindowMessage, CancellationToken, Task<string?>>? ShowMessageRequestAsync { get; init; }

	/// <summary>Receives a progress report of the server, or <see langword="null"/> to drop it.</summary>
	public Action<WorkDoneProgress>? Progress { get; init; }

	/// <summary>Receives a trace message of the server, or <see langword="null"/> to log it at debug level.</summary>
	/// <remarks>
	/// A server sends trace messages only while its level is above <see cref="ServerTraceMode.Off"/>,
	/// which the host sets through <see cref="LanguageServerFeatureProviderOptions.Trace"/>
	/// and <c>LanguageServerFeatureProvider.SetTraceAsync</c>.
	/// </remarks>
	public Action<ServerTraceMessage>? LogTrace { get; init; }

	/// <summary>
	/// Applies an edit that the server asks the host to apply, and answers whether it did, or is <see langword="null"/>
	/// to answer that it did not.
	/// </summary>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The edit names its documents by URI: a file,
	/// or a document that is no file only when the provider tracks it. A host that tracks its documents applies
	/// the edit with <c>WorkspaceEditApplier</c>. The edit states no version of its documents, so the applier plans
	/// it against the text they hold.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// An edit that the shared model cannot represent is answered
	/// as not applied without reaching the hook. That includes an edit that creates, renames or deletes a file
	/// unless <see cref="LanguageServerFeatureProviderOptions.ApplyResourceOperations"/> is set.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The edit can name any file the user can write, whatever the workspace roots are, so a host that confines
	/// the server to its workspace refuses an edit outside it.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A hook that throws is logged, and the server is told only what an unset hook tells it: that the host
	/// did not apply the edit.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The hook runs while later edits wait, so it must not wait on a server request whose answer
	/// needs another <c>workspace/applyEdit</c>, such as <c>workspace/executeCommand</c> sent from the hook.
	/// Such a wait holds until the server cancels the request, the connection ends or the provider is disposed.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	public Func<WorkspaceEdit, CancellationToken, Task<bool>>? ApplyWorkspaceEditAsync { get; init; }

	/// <summary>
	/// Shows a document or resource that the server asks the host to show, and answers whether it did; when the hook is
	/// <see langword="null"/>, the client answers that it did not.
	/// </summary>
	/// <remarks>
	/// A set hook advertises <c>window.showDocument</c> to the server; without it the client advertises no support.
	/// A request without a URI is answered as not shown without reaching the hook. The URI can name any file
	/// the user can open, or with <see cref="ShowDocumentRequest.IsExternal"/> an address for an external program,
	/// so a host that confines the server refuses a URI it does not open. A host that opens a tab for the document
	/// opens one only for a <see cref="ShowDocumentRequest.DocumentUri"/> with a <see cref="DocumentUri.LocalPath"/>,
	/// and passes <see cref="ShowDocumentRequest.Selection"/> to its editor. A hook that throws is logged and answered
	/// as not shown.
	/// </remarks>
	public Func<ShowDocumentRequest, CancellationToken, Task<bool>>? ShowDocumentAsync { get; init; }

	/// <summary>
	/// Receives the payload of a telemetry event of the server, or <see langword="null"/> to log it at debug level.
	/// </summary>
	/// <remarks>
	/// The payload is any JSON value the server chose, so a host forwards it to its telemetry
	/// sink and trusts none of its content. The hook runs one at a time on a thread-pool thread in the order the server
	/// sent the events, and a hook that throws is logged.
	/// </remarks>
	public Action<JsonElement>? TelemetryEvent { get; init; }

	/// <summary>
	/// Answers the requests, and receives the notifications, that the server sends under a method name the client
	/// does not handle, keyed by that name; <see langword="null"/> means none.
	/// </summary>
	/// <remarks>
	/// The members of <see cref="LanguageServerClientHooks.ServerMessageHandlers"/> apply unchanged: the handler
	/// receives the raw parameters and returns the result, the extension messages of a server such as Razor or ESLint
	/// go through here, and a request whose method has no handler gets the JSON-RPC error <c>MethodNotFound</c>.
	/// </remarks>
	public IReadOnlyDictionary<string, Func<JsonElement, CancellationToken, Task<JsonElement?>>>? ServerMessageHandlers { get; init; }
}
