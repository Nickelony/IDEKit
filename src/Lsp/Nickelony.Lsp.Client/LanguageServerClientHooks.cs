using System.Text.Json;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>The delegates through which a host receives the server messages that the client does not surface by itself.</summary>
/// <remarks>
/// <para>
/// Every hook is optional, and the client answers a message
/// whose hook is unset as the <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ClientGuide.md#host-hooks">client guide</see> lists.
/// A hook that is set also enables the client capability it needs, <c>window.workDoneProgress</c> for <see cref="Progress"/>
/// and <c>workspace.applyEdit</c> for <see cref="ApplyWorkspaceEdit"/>, so a server sends those messages only to a client that handles them.
/// </para>
/// <para>
/// <see cref="ShowMessage"/>, <see cref="LogTrace"/> and <see cref="Progress"/> run one at a time on a thread-pool thread,
/// in the order the server sent the messages, so they must return promptly: a later server message waits for them, while the answers to the host's
/// own requests do not. <see cref="ShowMessageRequest"/> and <see cref="ApplyWorkspaceEdit"/> return a task, so no server message waits for them.
/// </para>
/// <para>
/// <see cref="ShowMessageRequest"/> is reentrant: a call can start before an earlier one returns, because a host shows each message
/// on its own. <see cref="ApplyWorkspaceEdit"/> calls run one at a time in the order the server sent the requests, because two edits applied
/// at once can interleave on one document. A hook that throws is logged and answers as an unset hook does.
/// </para>
/// </remarks>
public sealed class LanguageServerClientHooks
{
	/// <summary>Receives a <c>window/showMessage</c> notification, or <see langword="null"/> to log it.</summary>
	public Action<WindowMessageParams>? ShowMessage { get; init; }

	/// <summary>
	/// Answers a <c>window/showMessageRequest</c> request with the action the user chose,
	/// or <see langword="null"/> when the user chose none; a <see langword="null"/> hook logs the message and answers <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// An answer whose title matches none of the actions the server offered counts as no choice, because the server accepts only one of its own.
	/// </remarks>
	public Func<ShowMessageRequestParams, CancellationToken, Task<MessageActionItemPayload?>>? ShowMessageRequest { get; init; }

	/// <summary>Receives a <c>$/logTrace</c> notification, or <see langword="null"/> to log it at debug level.</summary>
	/// <remarks>
	/// A server sends the notifications only while its trace level is above <see cref="TraceValue.Off"/>, which the host sets
	/// through <see cref="LanguageServerClientOptions.Trace"/> and <see cref="ILanguageServerClient.SetTraceAsync"/>.
	/// </remarks>
	public Action<LogTraceParams>? LogTrace { get; init; }

	/// <summary>Receives a <c>$/progress</c> notification that carries a work-done report, or <see langword="null"/> to drop it.</summary>
	public Action<ProgressParams>? Progress { get; init; }

	/// <summary>
	/// Answers a <c>workspace/applyEdit</c> request with whether the host applied the edit, or <see langword="null"/> to answer that it did not.
	/// </summary>
	/// <remarks>
	/// The edit can name any file the user can write, whatever the workspace roots are, so a host that confines the server to its workspace
	/// refuses an edit outside it. A hook that throws is logged, and the server is told only what an unset hook tells it: that the client
	/// did not apply the edit. The hook runs while later edits wait, so it must not wait on a server request whose answer
	/// needs another <c>workspace/applyEdit</c>, such as <c>workspace/executeCommand</c> sent from the hook; such a wait holds until the server
	/// cancels the request, the connection ends or the client is disposed.
	/// </remarks>
	public Func<ApplyWorkspaceEditParams, CancellationToken, Task<ApplyWorkspaceEditResponse>>? ApplyWorkspaceEdit { get; init; }

	/// <summary>
	/// Answers a <c>window/showDocument</c> request with whether the host showed the document, or <see langword="null"/> to leave
	/// the request unhandled.
	/// </summary>
	/// <remarks>
	/// A set hook advertises <c>window.showDocument</c>, so a server sends the request only to a client that answers it; without the hook
	/// the client advertises no support and a server that sends the request anyway sees an unknown method. The request names a file,
	/// another resource or, with <c>external</c>, a URI for an external program such as a web browser, so a host that confines the server refuses
	/// a URI it does not open. A hook that throws is logged and answered as a document that was not shown.
	/// </remarks>
	public Func<ShowDocumentParams, CancellationToken, Task<bool>>? ShowDocument { get; init; }

	/// <summary>Receives the payload of a <c>telemetry/event</c> notification, or <see langword="null"/> to log it at debug level.</summary>
	/// <remarks>
	/// The payload is any JSON value the server chose, so a host forwards it to its telemetry sink and trusts none of its content. The hook runs
	/// one at a time on a thread-pool thread in the order the server sent the notifications, and a hook that throws is logged.
	/// </remarks>
	public Action<JsonElement>? TelemetryEvent { get; init; }
}
