using System.Text.Json;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>
/// The delegates through which a host receives the server messages that the client does not surface by itself.
/// </summary>
/// <remarks>
/// <para>
/// Every hook is optional, and an unset hook answers
/// as the <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ClientGuide.md#host-hooks">client guide</see>
/// lists. A set hook enables the capability it needs, <c>window.workDoneProgress</c> for <see cref="Progress"/>
/// or <c>workspace.applyEdit</c> for <see cref="ApplyWorkspaceEditAsync"/>, so a server sends them only to a client
/// that handles them.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// <see cref="ShowMessage"/>, <see cref="LogTrace"/> and <see cref="Progress"/> run one at a time, in server order,
/// on a thread-pool thread, so they must return promptly: a later server message waits for them, but not the answers
/// to the host's own requests.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="ShowMessageRequestAsync"/>, <see cref="ApplyWorkspaceEditAsync"/> and <see cref="ShowDocumentAsync"/> return
/// a task, so no server message waits for them. Each starts on a thread-pool thread, so a host that touches its UI posts
/// to it. <see cref="ShowMessageRequestAsync"/> calls may overlap, because a host shows each message on its own,
/// and <see cref="ShowDocumentAsync"/> calls may overlap, because a host shows each document on its own.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="ApplyWorkspaceEditAsync"/> calls run one at a time across every connection, in arrival order,
/// because two edits applied at once can interleave on one document.
/// </description>
/// </item>
/// <item><description>A hook that throws is logged and answers as an unset hook does.</description></item>
/// </list>
/// </remarks>
public sealed class LanguageServerClientHooks
{
	private IReadOnlyDictionary<string, Func<JsonElement, CancellationToken, Task<JsonElement?>>>? _serverMessageHandlers;

	/// <summary>Receives a <c>window/showMessage</c> notification, or <see langword="null"/> to log it.</summary>
	public Action<WindowMessageParams>? ShowMessage { get; init; }

	/// <summary>
	/// Answers a <c>window/showMessageRequest</c> request with the action the user chose,
	/// or <see langword="null"/> when the user chose none; a <see langword="null"/> hook logs the message
	/// and answers <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// An answer whose title matches none of the actions the server offered counts as no choice, because the server
	/// accepts only one of its own. The token is canceled when the server cancels the request, the client is disposed
	/// or the session that sent the request ends. The hook never sees a request without message text, which is
	/// answered as no choice, so a host does not repeat the check.
	/// </remarks>
	public Func<ShowMessageRequestParams, CancellationToken, Task<MessageActionItemPayload?>>? ShowMessageRequestAsync { get; init; }

	/// <summary>
	/// Receives a <c>$/logTrace</c> notification, or <see langword="null"/> to log it at debug level.
	/// </summary>
	/// <remarks>
	/// A server sends the notifications only while its trace level is above <see cref="TraceValue.Off"/>,
	/// which the host sets through <see cref="LanguageServerClientOptions.Trace"/>
	/// and <see cref="ILanguageServerClient.SetTraceAsync"/>.
	/// </remarks>
	public Action<LogTraceParams>? LogTrace { get; init; }

	/// <summary>
	/// Receives a <c>$/progress</c> notification that carries a work-done report, or <see langword="null"/> to drop it.
	/// </summary>
	public Action<ProgressParams>? Progress { get; init; }

	/// <summary>
	/// Answers a <c>workspace/applyEdit</c> request with whether the host applied the edit; when the hook is
	/// <see langword="null"/>, the client answers that it did not.
	/// </summary>
	/// <remarks>
	/// The edit can name any file the user can write, whatever the workspace roots are, so a host that confines
	/// the server to its workspace refuses an edit outside it. A hook that throws is logged, and the server is told
	/// only what an unset hook tells it: that the client did not apply the edit. The hook runs while later edits wait,
	/// so it must not wait on a server request whose answer needs another <c>workspace/applyEdit</c>,
	/// such as <c>workspace/executeCommand</c> sent from the hook; such a wait holds until the server
	/// cancels the request, the connection ends or the client is disposed.
	/// </remarks>
	public Func<ApplyWorkspaceEditParams, CancellationToken, Task<ApplyWorkspaceEditResponse>>? ApplyWorkspaceEditAsync { get; init; }

	/// <summary>
	/// Answers a <c>window/showDocument</c> request with whether the host showed the document; when the hook is
	/// <see langword="null"/>, the client answers that it did not.
	/// </summary>
	/// <remarks>
	/// A set hook advertises <c>window.showDocument</c>, so a server sends the request
	/// only to a client that answers it; without the hook the client advertises no support, and a server that sends
	/// the request anyway is answered that the document was not shown. The request names a file, another resource or,
	/// with <c>external</c>, a URI for an external program such as a web browser, so a host that confines the server
	/// refuses a URI it does not open. A hook that throws is logged and answered as a document that was not shown.
	/// The token is canceled when the server cancels the request, the client is disposed or the session that sent
	/// the request ends. Calls may overlap, because a host shows each document on its own. The hook never sees a request
	/// without a URI, which is answered as not shown, so a host does not repeat the check.
	/// </remarks>
	public Func<ShowDocumentParams, CancellationToken, Task<bool>>? ShowDocumentAsync { get; init; }

	/// <summary>
	/// Receives the payload of a <c>telemetry/event</c> notification, or <see langword="null"/> to log
	/// it at debug level.
	/// </summary>
	/// <remarks>
	/// The payload is any JSON value the server chose, so a host forwards it to its telemetry
	/// sink and trusts none of its content. The hook runs one at a time on a thread-pool thread in the order the server
	/// sent the notifications, and a hook that throws is logged.
	/// </remarks>
	public Action<JsonElement>? TelemetryEvent { get; init; }

	/// <summary>
	/// Answers the requests and receives the notifications that the server sends under a method name the client
	/// does not handle itself, keyed by that name; <see langword="null"/> means none.
	/// </summary>
	/// <exception cref="ArgumentException">
	/// A key is empty or whitespace-only, starts with <c>rpc.</c> or names a method
	/// the client answers itself, or a handler is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The dictionary is copied on assignment. Each handler receives the raw <c>params</c>, which is a JSON <c>null</c>
	/// when the message has none, and returns the result; a <see langword="null"/> result answers JSON <c>null</c>.
	/// The server drops the result of a notification, so one handler serves both. Extension messages of servers
	/// such as Razor, ESLint or Godot go through here, and a request with no handler gets <c>MethodNotFound</c>.
	/// </para>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// A handler runs on a thread-pool thread and may overlap another call, so a host that needs their order
	/// queues them.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The token is canceled when the server cancels the request, the client is disposed or the session ends.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A handler that throws is logged, and the server hears <c>InternalError</c> without the exception text.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A message from a connection that accepts no server messages is dropped and answered with <see langword="null"/>.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	public IReadOnlyDictionary<string, Func<JsonElement, CancellationToken, Task<JsonElement?>>>? ServerMessageHandlers
	{
		get => _serverMessageHandlers;
		init => _serverMessageHandlers = value is null ? null : ServerMessageHandlerValidation.Validate(value, nameof(ServerMessageHandlers));
	}
}
