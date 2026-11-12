using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Routes the diagnostics payloads, refresh requests and partial results that the server sends to the subscribers
/// of <see cref="ILanguageServerClient"/>.
/// </summary>
/// <remarks>
/// Diagnostics flow through the diagnostics coalescer,
/// which keeps the newest payload per document, into the server-message dispatcher, which also delivers the refresh requests; both are observed
/// background loops whose unexpected termination marks the connection unhealthy rather than recreating locally. The recovery model is documented
/// in the <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ClientInternals.md">client internals guide</see>.
/// </remarks>
internal sealed class ServerMessageRouter
{
	private readonly BackgroundTaskObserver _backgroundTaskObserver;
	private readonly ServerMessageSubscriberSet _subscribers;

	// Guards the start and restart of the background loops.
	private readonly object _backgroundLoopSyncRoot = new();

	private Task _diagnosticsCoalescerTask = Task.CompletedTask;
	private Task _serverMessageDispatcherTask = Task.CompletedTask;

	/// <param name="subscribers">The subscribers that the dispatcher delivers each message to.</param>
	/// <param name="canAcceptServerMessagesForGeneration">Reports whether a connection generation still accepts server messages.</param>
	/// <param name="documentKeyComparer">The identity under which diagnostics payloads are for one document, in every stage of the router.</param>
	/// <param name="backgroundTaskObserver">Observes the background loops, so a loop that ends while the client is active is reported.</param>
	/// <param name="lifetimeToken">Signals client disposal to the loops.</param>
	internal ServerMessageRouter(
		ServerMessageSubscriberSet subscribers,
		Func<long, bool> canAcceptServerMessagesForGeneration,
		IEqualityComparer<DiagnosticsDocumentKey> documentKeyComparer,
		BackgroundTaskObserver backgroundTaskObserver,
		CancellationToken lifetimeToken
	)
	{
		_subscribers = subscribers;
		_backgroundTaskObserver = backgroundTaskObserver;

		ServerMessageDispatcher = new ServerMessageDispatcher(
			canAcceptServerMessagesForGeneration,
			invokeSemanticTokensRefreshRequested: subscribers.InvokeSemanticTokensRefreshRequested,
			invokeDiagnosticRefreshRequested: subscribers.InvokeDiagnosticRefreshRequested,
			invokeServerRefreshRequested: subscribers.InvokeServerRefreshRequested,
			invokeNegotiatedCapabilitiesChanged: subscribers.InvokeNegotiatedCapabilitiesChanged,
			invokeDiagnosticsPublished: subscribers.InvokeDiagnosticsPublished,
			documentKeyComparer,
			lifetimeToken
		);

		DiagnosticsCoalescer = new DiagnosticsCoalescer(
			canAcceptServerMessagesForGeneration,
			forward: ServerMessageDispatcher.QueueDiagnostics,
			documentKeyComparer,
			lifetimeToken
		);
	}

	/// <summary>
	/// The coalescer that keeps the newest diagnostics payload per document and hands the deliverable ones to the server-message dispatcher.
	/// </summary>
	internal DiagnosticsCoalescer DiagnosticsCoalescer { get; }

	/// <summary>The dispatcher that delivers refresh requests and diagnostics to the subscribers.</summary>
	internal ServerMessageDispatcher ServerMessageDispatcher { get; }

	/// <summary>The subscribers of the partial results that the server streams under a token.</summary>
	internal PartialResultTracker PartialResults => _subscribers.PartialResults;

	/// <summary>The tracked background server-message dispatcher task.</summary>
	internal Task ServerMessageDispatcherTask
	{
		get => Volatile.Read(ref _serverMessageDispatcherTask);
		set => Volatile.Write(ref _serverMessageDispatcherTask, value);
	}

	/// <summary>The tracked background diagnostics coalescer task.</summary>
	internal Task DiagnosticsCoalescerTask
	{
		get => Volatile.Read(ref _diagnosticsCoalescerTask);
		set => Volatile.Write(ref _diagnosticsCoalescerTask, value);
	}

	/// <summary>Whether the router has delivered every queued payload: both loops are idle and every subscription has finished draining.</summary>
	/// <remarks>
	/// The diagnostics coalescer is read before the server-message dispatcher and the subscribers, because a payload moves from the first
	/// to the second to the third: reading in the opposite order could miss a payload that moves between two reads. It is an internal state property
	/// that tests read to wait for quiescence; production code never branches on it.
	/// </remarks>
	internal bool IsDrained => DiagnosticsCoalescer.IsIdle && ServerMessageDispatcher.IsIdle && _subscribers.IsIdle;

	/// <summary>Queues a diagnostics payload for later publication on the diagnostics coalescer.</summary>
	/// <param name="connectionGeneration">The connection generation that published the diagnostics.</param>
	/// <param name="parameters">The diagnostics payload.</param>
	internal void QueueDiagnosticsPublished(long connectionGeneration, PublishDiagnosticsParams parameters) =>
		DiagnosticsCoalescer.Queue(connectionGeneration, parameters);

	/// <summary>Queues a semantic tokens refresh request for background subscriber dispatch.</summary>
	internal void QueueSemanticTokensRefreshRequested() => ServerMessageDispatcher.QueueSemanticTokensRefreshRequested();

	/// <summary>Queues a diagnostic refresh request for background subscriber dispatch.</summary>
	internal void QueueDiagnosticRefreshRequested() => ServerMessageDispatcher.QueueDiagnosticRefreshRequested();

	/// <summary>Queues the refresh request of a feature for background subscriber dispatch.</summary>
	/// <param name="kind">The feature the server asked the client to request again.</param>
	internal void QueueServerRefreshRequested(ServerRefreshKinds kind) => ServerMessageDispatcher.QueueServerRefreshRequested(kind);

	/// <summary>Queues the notice that the negotiated capabilities changed for background subscriber dispatch.</summary>
	internal void QueueNegotiatedCapabilitiesChanged() => ServerMessageDispatcher.QueueNegotiatedCapabilitiesChanged();

	/// <summary>Ensures the server-message dispatcher is running for the current client instance.</summary>
	/// <remarks>
	/// Completed or faulted loops are recreated so a connection restart can recover server-message delivery.
	/// </remarks>
	internal void EnsureServerMessageDispatcherRunning() => EnsureLoopsRunning(includeDiagnosticsCoalescer: false);

	/// <summary>Ensures the server-message dispatcher and the diagnostics coalescer are running for the current client instance.</summary>
	/// <remarks>
	/// Completed or faulted loops are recreated so a connection restart can recover server-message delivery.
	/// </remarks>
	internal void EnsureServerMessageAndDiagnosticsLoopsRunning() => EnsureLoopsRunning(includeDiagnosticsCoalescer: true);

	/// <summary>Completes the wake signals so the background loops finish during disposal, and drops what is still queued.</summary>
	internal void CompleteSignalChannels()
	{
		ServerMessageDispatcher.Complete();
		DiagnosticsCoalescer.Complete();
	}

	/// <summary>
	/// Ensures the server-message dispatcher and, optionally, the diagnostics coalescer are running for the current client instance.
	/// </summary>
	/// <param name="includeDiagnosticsCoalescer">Whether the diagnostics coalescer should also be ensured.</param>
	/// <remarks>
	/// Completed or faulted loops are recreated so a connection restart can recover server-message delivery.
	/// </remarks>
	private void EnsureLoopsRunning(bool includeDiagnosticsCoalescer)
	{
		lock (_backgroundLoopSyncRoot)
		{
			if (_serverMessageDispatcherTask.IsCompleted)
			{
				_backgroundTaskObserver.ForgetLoop(_serverMessageDispatcherTask);

				_serverMessageDispatcherTask = _backgroundTaskObserver.StartObservedLoop(
					ServerMessageDispatcher.RunAsync,
					"server-message dispatcher"
				);
			}

			if (includeDiagnosticsCoalescer && _diagnosticsCoalescerTask.IsCompleted)
			{
				_backgroundTaskObserver.ForgetLoop(_diagnosticsCoalescerTask);
				_diagnosticsCoalescerTask = _backgroundTaskObserver.StartObservedLoop(DiagnosticsCoalescer.RunAsync, "diagnostics coalescer");
			}
		}
	}
}
