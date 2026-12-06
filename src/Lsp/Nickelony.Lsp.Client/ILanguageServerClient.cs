using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>Defines the connection and capability surface a host uses to run and talk to a language server.</summary>
/// <remarks>
/// The threading, restart, failure-classification, and disposal contract is described end to end in the repository's
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ConsumerIntegration.md">consumer integration guide</see>.
/// In brief: the capability read is a lock-free
/// immutable snapshot that reads <see cref="NegotiatedServerCapabilities.None"/> until the capabilities are negotiated;
/// the client never restarts itself; and a connection failure raises <see cref="ConnectionUnavailable"/> so the host
/// restarts through <see cref="EnsureStartedAsync"/> and re-synchronizes workspace state.
/// Members added after 1.0 arrive only as default interface members, so a decorator that forwards the members it knows
/// keeps compiling.
/// </remarks>
public interface ILanguageServerClient : IDisposable, IAsyncDisposable
{
	/// <summary>Whether the language server finished initialization and can accept requests.</summary>
	bool IsReady { get; }

	/// <summary>The current connection generation for the active language-server session.</summary>
	/// <remarks>
	/// The value is <c>0</c> when no connection session is active. A session whose connection was marked unhealthy
	/// keeps its generation until it is detached, so callers can fence stale work against the invalidated generation.
	/// </remarks>
	long ConnectionGeneration { get; }

	/// <summary>
	/// The capabilities the language server negotiated for the current session, as one immutable snapshot.
	/// </summary>
	/// <remarks>
	/// The snapshot reads <see cref="NegotiatedServerCapabilities.None"/> until initialization completes successfully,
	/// and again after the active connection is detached or becomes unavailable. A read hands out the whole snapshot,
	/// so a caller that combines several of its members, such as a feature flag with the semantic-token legend,
	/// never mixes two connection generations. Read it once per decision, and read it again after a connection restart.
	/// </remarks>
	NegotiatedServerCapabilities NegotiatedCapabilities { get; }

	/// <summary>The workspace folders the client hosts, as one immutable snapshot with a version.</summary>
	/// <remarks>
	/// The snapshot starts as the folders the client was created with and changes
	/// only through <see cref="AddWorkspaceFolderAsync"/> and <see cref="RemoveWorkspaceFolderAsync"/>.
	/// A server that restarts is told the folders as they stand then.
	/// </remarks>
	WorkspaceFoldersSnapshot WorkspaceFolders { get; }

	/// <summary>Raised after a workspace folder joined or left, and before the server is told.</summary>
	/// <remarks>
	/// The active client is the sender, and handlers run synchronously on the thread that changed the folders,
	/// so a handler returns promptly and starts its work in the background. A handler that throws is logged
	/// and the later handlers still run.
	/// </remarks>
	event EventHandler<WorkspaceFoldersChangedEventArgs>? WorkspaceFoldersChanged;

	/// <summary>Raised when the server publishes diagnostics for a document URI.</summary>
	/// <remarks>
	/// Each subscribed handler runs independently on the thread pool. The active client is the sender,
	/// and each handler receives the same immutable payload, whose entries are read-only.
	/// Diagnostics coalesce per document URI, and the LSP version field is not used for routing; see
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ClientGuide.md#server-events">the client guide</see>.
	/// The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ConsumerIntegration.md">consumer integration guide</see>
	/// has the shared delivery contract.
	/// </remarks>
	event EventHandler<DiagnosticsPublishedEventArgs>? DiagnosticsPublished;

	/// <summary>Raised when the server asks the client to request a feature again.</summary>
	/// <remarks>
	/// <para>
	/// Each subscribed handler runs independently on the thread pool. The active client is the sender, and the event
	/// carries the one feature that the request named, so a server that asks about several features raises the event
	/// once for each. Repeated pending requests for one feature may coalesce while a handler is still busy.
	/// </para>
	/// <para>
	/// A dynamic registration of a feature that the event names raises it as well, so a host asks
	/// again with the capability that now stands.
	/// </para>
	/// </remarks>
	event EventHandler<ServerRefreshRequestedEventArgs>? ServerRefreshRequested;

	/// <summary>
	/// Raised after a dynamic registration or unregistration changed <see cref="NegotiatedCapabilities"/>.
	/// </summary>
	/// <remarks>
	/// Each subscribed handler runs independently on the thread pool
	/// and reads <see cref="NegotiatedCapabilities"/> for the set that stands then. The active client is the sender,
	/// and the event carries <see cref="System.EventArgs.Empty"/>. Repeated changes may coalesce while a handler
	/// is still busy. A new connection generation raises nothing for the capabilities its initialize response states.
	/// The event fires only while <see cref="LanguageServerClientOptions.HonorDynamicRegistration"/> is
	/// <see langword="true"/>, which defaults to <see langword="false"/>, because a client that does not honor
	/// registrations never changes the snapshot after initialization.
	/// </remarks>
	event EventHandler? NegotiatedCapabilitiesChanged;

	/// <summary>Raised when the active ready connection becomes unavailable.</summary>
	/// <remarks>
	/// <para>
	/// The active client is the sender, and the event identifies the connection generation that was active immediately
	/// before the loss. Stale connection generations do not raise this event. Handlers run synchronously on the thread
	/// that reports the loss.
	/// </para>
	/// <para>
	/// The reported generation is already invalidated. Diagnostics payloads queued before the invalidation are dropped
	/// when their generation stops accepting server messages, but a delivery whose handlers are already running
	/// can still complete.
	/// </para>
	/// <para>
	/// Do not call <see cref="IDisposable.Dispose"/> or block on <see cref="IAsyncDisposable.DisposeAsync"/>
	/// from a handler, because teardown awaits the JSON-RPC completion task that reports the loss
	/// on the disconnect path, so the synchronous wait would spend the disposal timeout before teardown can continue.
	/// </para>
	/// </remarks>
	event EventHandler<ConnectionUnavailableEventArgs>? ConnectionUnavailable;

	/// <summary>
	/// Reports a ready client at once, and otherwise starts the language-server process,
	/// completes the LSP initialization handshake, and replaces any session that was marked unhealthy.
	/// </summary>
	/// <param name="cancellationToken">A token that can cancel startup.</param>
	/// <returns>
	/// A ready result when the client is ready. Otherwise, a result that is not ready and carries the exception
	/// of the attempt this call ran, or none when no exception ended the call, such as when disposal ended it.
	/// </returns>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> is canceled before startup completes, whether the caller is waiting
	/// for another start or running its own.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The client has been disposed.</exception>
	/// <remarks>
	/// <para>
	/// A start runs on the thread that calls this member until it first waits, and on a thread-pool thread after that, so
	/// the payload factories of <see cref="LanguageServerClientOptions"/> and the transport of the client assume neither.
	/// </para>
	/// <para>
	/// Concurrent calls take turns. A caller that waited behind a start that succeeded gets
	/// a ready result. A caller that waited behind a failed start makes its own attempt and gets that attempt's result,
	/// so it never reports the failure of another caller's attempt.
	/// </para>
	/// <para>
	/// A failed start reports its cause in <see cref="LanguageServerStartupResult.Exception"/> and does not throw it. The cause is
	/// the exception of the transport for a launch or connect failure (<see cref="System.ComponentModel.Win32Exception"/>,
	/// <see cref="InvalidOperationException"/>, <see cref="System.Net.Sockets.SocketException"/>, or the
	/// <see cref="TimeoutException"/> of the listen bound of a TCP transport that starts the server);
	/// a <see cref="LanguageServerConnectionUnavailableException"/> for a server that exits, or a connection that is lost,
	/// during startup, which names the exit code when the client could read it;
	/// a <see cref="LanguageServerResponseErrorException"/> for an error answer to <c>initialize</c>; and
	/// a <see cref="TimeoutException"/> when the server does not answer <c>initialize</c> within
	/// <see cref="LanguageServerClientOptions.InitializeRequestTimeout"/>.
	/// </para>
	/// </remarks>
	Task<LanguageServerStartupResult> EnsureStartedAsync(CancellationToken cancellationToken);

	/// <summary>Ends the current connection and leaves the client able to start another one.</summary>
	/// <param name="cancellationToken">A token that can cancel the wait for a start that is running.</param>
	/// <returns>A task that completes when the connection is released.</returns>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> is canceled while the call waits for a start that is running.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The client has been disposed.</exception>
	/// <remarks>
	/// <para>
	/// The connection ends the way disposal ends it: the <c>shutdown</c> request
	/// and the <c>exit</c> notification go out, a process that stays is terminated, and the streams are released.
	/// A session that was marked unhealthy is ended too, which a start would otherwise do when it replaces the session.
	/// <see cref="ConnectionUnavailable"/> is raised when the connection was ready,
	/// and <see cref="NegotiatedCapabilities"/> reads <see cref="NegotiatedServerCapabilities.None"/> afterwards.
	/// </para>
	/// <para>
	/// A call without a connection completes at once. A call takes its turn with the starts, so it never ends
	/// the session of a start that is running. The next <see cref="EnsureStartedAsync"/> opens a new connection
	/// with the next connection generation.
	/// </para>
	/// </remarks>
	Task StopAsync(CancellationToken cancellationToken);

	/// <summary>
	/// Marks one specific connection generation unhealthy only when it is still the active generation.
	/// </summary>
	/// <param name="connectionGeneration">The observed connection generation to invalidate.</param>
	/// <returns>
	/// <see langword="true"/> when the observed generation was still active
	/// and was marked unhealthy; otherwise, <see langword="false"/>.
	/// </returns>
	bool TryMarkConnectionUnhealthy(long connectionGeneration);

	/// <summary>
	/// Marks one specific connection generation unhealthy, like <see cref="TryMarkConnectionUnhealthy"/>,
	/// and records that the server stopped answering.
	/// </summary>
	/// <param name="connectionGeneration">The observed connection generation to invalidate.</param>
	/// <returns>
	/// <see langword="true"/> when the observed generation was still active
	/// and was marked unhealthy; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// <para>
	/// The restart that follows ends the session without the <c>shutdown</c> request, the <c>exit</c> notification
	/// and their waits, and terminates the server process at once, so a caller queued behind the restart does not wait
	/// out the shutdown budget of a server that cannot answer. A server that stopped reading its standard input
	/// also frees the sends that wait on a full pipe once the process ends.
	/// </para>
	/// <para>
	/// A server that still answers the <see cref="LanguageServerClientOptions.ResponsivenessProbe"/>, which is
	/// <see cref="ResponsivenessProbe.UnknownRequest"/> unless the host sets another or <see langword="null"/>,
	/// finishes the graceful sequence. Use <see cref="TryMarkConnectionUnhealthy"/> for a failure
	/// that does not show the server hung.
	/// </para>
	/// </remarks>
	bool TryMarkConnectionUnresponsive(long connectionGeneration);

	/// <summary>Sends a JSON-RPC notification to the language server.</summary>
	/// <param name="method">The LSP method name.</param>
	/// <param name="parameters">
	/// The notification payload, or <see langword="null"/> to send the notification without parameters.
	/// </param>
	/// <param name="cancellationToken">
	/// A token that can cancel waiting for local dispatch; a notification already handed to the connection
	/// may still be sent.
	/// </param>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> is canceled before local dispatch completes.
	/// </exception>
	/// <exception cref="ArgumentException"><paramref name="method"/> is empty or whitespace-only.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="method"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">
	/// The client was already disposed before the send started; a disposal that interrupts an in-flight send
	/// is reported as <see cref="LanguageServerConnectionUnavailableException"/> instead.
	/// </exception>
	/// <exception cref="LanguageServerConnectionUnavailableException">
	/// No ready connection is available, such as before <see cref="EnsureStartedAsync"/> completes
	/// or after the connection was marked unhealthy, or the notification fails on an unusable connection.
	/// </exception>
	/// <remarks>
	/// A failure on a live session marks the connection unhealthy and raises <see cref="ConnectionUnavailable"/>.
	/// A failure with no ready session raises nothing, because it has nothing to invalidate.
	/// </remarks>
	Task SendNotificationAsync(string method, object? parameters, CancellationToken cancellationToken);

	/// <summary>Adds a workspace folder and tells a server that asked for the notification.</summary>
	/// <param name="folderPath">The absolute path of the folder to add.</param>
	/// <param name="cancellationToken">
	/// A token that can cancel the wait for the change gate. Once the folder joined, the token is no longer observed.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the folder joined; <see langword="false"/> when the client already hosted it.
	/// </returns>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> is canceled while the call waits for the change gate, before the change applies.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="folderPath"/> is empty, whitespace-only or relative.
	/// </exception>
	/// <exception cref="ArgumentNullException"><paramref name="folderPath"/> is <see langword="null"/>.</exception>
	/// <exception cref="NotSupportedException">The path uses a form the host cannot normalize.</exception>
	/// <exception cref="PathTooLongException">The path exceeds the host path-length limit.</exception>
	/// <exception cref="ObjectDisposedException">The client was already disposed before the call started.</exception>
	/// <remarks>
	/// <para>
	/// The folder joins <see cref="WorkspaceFolders"/> first, then <see cref="WorkspaceFoldersChanged"/> is raised,
	/// then a ready connection to a server that wants <c>workspace/didChangeWorkspaceFolders</c>
	/// receives the notification. A client with no ready connection sends nothing, and the next <c>initialize</c>
	/// request carries the folders as they stand. A connection that fails while the notification goes out does not undo
	/// the change for the same reason.
	/// </para>
	/// <para>
	/// A folder that joined is always told to the server, whatever the token does afterwards, because a later change
	/// sends only its own difference. The call returns <see langword="true"/> then, and a handler of
	/// <see cref="WorkspaceFoldersChanged"/> that cancels the token changes nothing about it.
	/// </para>
	/// <para>
	/// Two roots are one folder when the document identity
	/// of <see cref="LanguageServerClientOptions.IdentityPolicy"/> treats their paths as one. Calls take turns,
	/// so the server hears of the changes in the order they applied.
	/// </para>
	/// <para>
	/// The result is a <see cref="bool"/>, and the call throws for a token that ends the wait, because the client has
	/// no state in which the change is unavailable: a disposed client throws instead. A provider reports the same
	/// calls as an outcome, since it can also be without a server.
	/// </para>
	/// </remarks>
	Task<bool> AddWorkspaceFolderAsync(string folderPath, CancellationToken cancellationToken);

	/// <summary>Removes a workspace folder and tells a server that asked for the notification.</summary>
	/// <param name="folderPath">The absolute path of the folder to remove.</param>
	/// <param name="cancellationToken">
	/// A token that can cancel the wait for the change gate. Once the folder left, the token is no longer observed.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the folder left; <see langword="false"/> when the client hosted no such folder.
	/// </returns>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> is canceled while the call waits for the change gate, before the change applies.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="folderPath"/> is empty, whitespace-only or relative.
	/// </exception>
	/// <exception cref="ArgumentNullException"><paramref name="folderPath"/> is <see langword="null"/>.</exception>
	/// <exception cref="NotSupportedException">The path uses a form the host cannot normalize.</exception>
	/// <exception cref="PathTooLongException">The path exceeds the host path-length limit.</exception>
	/// <exception cref="ObjectDisposedException">The client was already disposed before the call started.</exception>
	/// <remarks>
	/// The change otherwise behaves as <see cref="AddWorkspaceFolderAsync"/> describes.
	/// </remarks>
	Task<bool> RemoveWorkspaceFolderAsync(string folderPath, CancellationToken cancellationToken);

	/// <summary>
	/// Sets the trace level of the language server, now and for every session the client starts afterwards.
	/// </summary>
	/// <param name="value">The trace level the server reports at.</param>
	/// <param name="cancellationToken">
	/// A token that can cancel waiting for local dispatch; a notification already handed to the connection
	/// may still be sent.
	/// </param>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> is canceled before local dispatch completes.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The client was already disposed before the call started.</exception>
	/// <exception cref="LanguageServerConnectionUnavailableException">
	/// The connection was ready when the call started and failed before the notification went out; the level is kept
	/// for the next session.
	/// </exception>
	/// <remarks>
	/// A client with no ready connection keeps the level for its next
	/// initialize request and sends nothing, and a session that is starting sends a level set after its initialize
	/// request once it is ready. A ready connection receives a <c>$/setTrace</c> notification, and the server answers
	/// with <c>$/logTrace</c> messages that reach <see cref="LanguageServerClientHooks.LogTrace"/>.
	/// </remarks>
	Task SetTraceAsync(TraceValue value, CancellationToken cancellationToken);

	/// <summary>
	/// Reads the host's current settings and pushes them to the language server
	/// in a <c>workspace/didChangeConfiguration</c> notification.
	/// </summary>
	/// <param name="cancellationToken">
	/// A token that can cancel waiting for local dispatch; a notification already handed to the connection
	/// may still be sent.
	/// </param>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> is canceled before local dispatch completes.
	/// </exception>
	/// <exception cref="ObjectDisposedException">
	/// The client was already disposed before the send started; a disposal that interrupts an in-flight send
	/// is reported as <see cref="LanguageServerConnectionUnavailableException"/> instead.
	/// </exception>
	/// <exception cref="LanguageServerConnectionUnavailableException">
	/// No ready connection is available, or the notification fails because the connection is unusable,
	/// exactly as for <see cref="SendNotificationAsync"/>.
	/// </exception>
	/// <remarks>
	/// The settings come from the same source that answers the server's <c>workspace/configuration</c> requests,
	/// so the push and the pull always agree. A fault in that source is logged and no notification is sent.
	/// </remarks>
	Task PushSettingsAsync(CancellationToken cancellationToken);

	/// <summary>
	/// Subscribes a handler to the partial results that the server streams under a token
	/// in <c>$/progress</c> notifications.
	/// </summary>
	/// <typeparam name="TResult">
	/// The type that each partial result reads as, such as the response type of the request that carried the token.
	/// </typeparam>
	/// <param name="partialResultToken">
	/// The partial-result token that the request carries. Subscribe before the request goes out, so no result
	/// is missed.
	/// </param>
	/// <param name="handler">Receives each partial result, in the order the server sent them.</param>
	/// <returns>A handle whose disposal ends the subscription; dispose it when the request ends.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="partialResultToken"/> is empty or whitespace-only.
	/// </exception>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="partialResultToken"/> or <paramref name="handler"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">A subscription of the token is still active.</exception>
	/// <exception cref="ObjectDisposedException">The client was already disposed before the call started.</exception>
	/// <remarks>
	/// <para>
	/// The handler runs inline on the thread that reads the server's messages, so it must return promptly:
	/// a later server message waits for it. The client reads each message before the next, so the handler
	/// has every partial result that the server sent before the response that completes the request.
	/// </para>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// A handler that throws is logged, and a value that does not read as <typeparamref name="TResult"/> is logged
	/// and dropped.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A notification of a token without a subscriber is ignored, as the client ignores a progress report
	/// without a hook.
	/// </description>
	/// </item>
	/// </list>
	/// <para>
	/// A server that streams partial results answers the request with an empty result, so the caller combines
	/// the handler's results with the response. A server that ignores the token answers the whole result and sends
	/// no notification.
	/// </para>
	/// </remarks>
	IDisposable SubscribePartialResults<TResult>(string partialResultToken, Action<TResult> handler);

	/// <summary>Sends a JSON-RPC request to the language server and waits for a typed response payload.</summary>
	/// <typeparam name="TResult">The typed response payload to deserialize.</typeparam>
	/// <param name="method">The LSP method name.</param>
	/// <param name="parameters">
	/// The request payload, or <see langword="null"/> to send the request without parameters.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The typed payload. A JSON <c>null</c> answer reads as <see langword="default"/> of <typeparamref name="TResult"/>,
	/// so pass a nullable <typeparamref name="TResult"/> for a request the server may answer with <c>null</c>; a
	/// non-nullable value type, such as <see cref="int"/>, cannot read it and throws <see cref="System.Text.Json.JsonException"/>.
	/// </returns>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> is canceled before the request completes.
	/// </exception>
	/// <exception cref="ArgumentException"><paramref name="method"/> is empty or whitespace-only.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="method"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">
	/// The client was already disposed before the send started; a disposal that interrupts an in-flight send
	/// is reported as <see cref="LanguageServerConnectionUnavailableException"/> instead.
	/// </exception>
	/// <exception cref="LanguageServerConnectionUnavailableException">
	/// No ready connection is available, such as before <see cref="EnsureStartedAsync"/> completes
	/// or after the connection was marked unhealthy, or the request fails on an unusable connection.
	/// </exception>
	/// <exception cref="System.Text.Json.JsonException">
	/// The answer does not read as <typeparamref name="TResult"/>, or <paramref name="parameters"/> do not serialize;
	/// the connection stays ready.
	/// </exception>
	/// <exception cref="LanguageServerResponseErrorException">
	/// The server answered with a JSON-RPC error response, such as <see cref="LspErrorCodes.RequestCancelled"/> (<c>-32800</c>)
	/// for a request the caller did not cancel. The connection stays ready, so the caller can map the rejection
	/// to a fallback value.
	/// </exception>
	/// <exception cref="LanguageServerConnectionSupersededException">
	/// The connection was superseded or marked unhealthy after the response completed, so the completed result
	/// or rejection is discarded.
	/// </exception>
	/// <remarks>
	/// The client applies no default request timeout;
	/// callers own timeout and retry policy through the supplied <paramref name="cancellationToken"/>.
	/// A failure on a live session marks the connection unhealthy and raises <see cref="ConnectionUnavailable"/>,
	/// and a failure with no ready session raises nothing, as for <see cref="SendNotificationAsync"/>.
	/// A rejection that arrives after the connection was superseded is reported
	/// as <see cref="LanguageServerConnectionSupersededException"/> instead.
	/// </remarks>
	Task<TResult> SendRequestAsync<TResult>(string method, object? parameters, CancellationToken cancellationToken);
}
