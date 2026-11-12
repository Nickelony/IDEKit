using System.Collections.Concurrent;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Delivers the coalesced refresh requests, capability-change notices and diagnostics payloads to the subscriber sets, one round at a time.
/// </summary>
/// <remarks>
/// A round delivers the pending semantic-token refresh, then the pending diagnostic refresh, then the pending refreshes of the inlay hints,
/// the code lenses and the inline values, then the pending capability-change notice, then the pending diagnostics of every document,
/// and the dispatcher runs rounds until nothing is pending. Repeated refresh requests and notices collapse into one flag each, and a newer
/// diagnostics payload for a document replaces the queued one. A round snapshots the whole pending set, which keeps it race-free against concurrent
/// queue calls and stays cheap at the routing scale of one workspace.
/// </remarks>
internal sealed class ServerMessageDispatcher
{
	private readonly Func<long, bool> _canAcceptServerMessagesForGeneration;

	private readonly DrainWorker _worker;

	private readonly Action _invokeSemanticTokensRefreshRequested;
	private readonly Action _invokeDiagnosticRefreshRequested;

	private readonly Action<ServerRefreshKind> _invokeServerRefreshRequested;
	private readonly Action _invokeNegotiatedCapabilitiesChanged;

	private readonly Action<DiagnosticsDocumentKey, PublishDiagnosticsParams> _invokeDiagnosticsPublished;
	private readonly Action<DiagnosticsDocumentKey, QueuedDiagnostics> _deliverDiagnostics;

	private readonly ConcurrentDictionary<DiagnosticsDocumentKey, QueuedDiagnostics> _pendingDiagnostics;

	private int _pendingSemanticTokensRefresh;
	private int _pendingDiagnosticRefresh;
	private int _pendingServerRefresh;
	private int _pendingNegotiatedCapabilitiesChange;

	/// <param name="canAcceptServerMessagesForGeneration">Reports whether a connection generation still accepts server messages.</param>
	/// <param name="invokeSemanticTokensRefreshRequested">Delivers one semantic-token refresh request to the subscribers.</param>
	/// <param name="invokeDiagnosticRefreshRequested">Delivers one diagnostic refresh request to the subscribers.</param>
	/// <param name="invokeServerRefreshRequested">Delivers the refresh request of one named feature to the subscribers.</param>
	/// <param name="invokeNegotiatedCapabilitiesChanged">Delivers one notice of a changed capability set to the subscribers.</param>
	/// <param name="invokeDiagnosticsPublished">Delivers one diagnostics payload to the subscribers.</param>
	/// <param name="documentKeyComparer">The identity under which a newer payload replaces a queued one for the same document.</param>
	/// <param name="lifetimeToken">Signals client disposal to the dispatcher.</param>
	internal ServerMessageDispatcher(
		Func<long, bool> canAcceptServerMessagesForGeneration,
		Action invokeSemanticTokensRefreshRequested,
		Action invokeDiagnosticRefreshRequested,
		Action<ServerRefreshKind> invokeServerRefreshRequested,
		Action invokeNegotiatedCapabilitiesChanged,
		Action<DiagnosticsDocumentKey, PublishDiagnosticsParams> invokeDiagnosticsPublished,
		IEqualityComparer<DiagnosticsDocumentKey> documentKeyComparer,
		CancellationToken lifetimeToken
	)
	{
		_canAcceptServerMessagesForGeneration = canAcceptServerMessagesForGeneration;
		_pendingDiagnostics = new ConcurrentDictionary<DiagnosticsDocumentKey, QueuedDiagnostics>(documentKeyComparer);
		_worker = new DrainWorker(DeliverRounds, lifetimeToken);
		_invokeSemanticTokensRefreshRequested = invokeSemanticTokensRefreshRequested;
		_invokeDiagnosticRefreshRequested = invokeDiagnosticRefreshRequested;
		_invokeServerRefreshRequested = invokeServerRefreshRequested;
		_invokeNegotiatedCapabilitiesChanged = invokeNegotiatedCapabilitiesChanged;
		_invokeDiagnosticsPublished = invokeDiagnosticsPublished;
		_deliverDiagnostics = (documentKey, queuedDiagnostics) => _invokeDiagnosticsPublished(documentKey, queuedDiagnostics.Parameters);
	}

	/// <summary>
	/// Whether no server message is waiting and no round is in flight; tests read it through <see cref="ServerMessageRouter.IsDrained"/>.
	/// </summary>
	internal bool IsIdle =>
		_pendingDiagnostics.IsEmpty
		&& Volatile.Read(ref _pendingSemanticTokensRefresh) == 0
		&& Volatile.Read(ref _pendingDiagnosticRefresh) == 0
		&& Volatile.Read(ref _pendingServerRefresh) == 0
		&& Volatile.Read(ref _pendingNegotiatedCapabilitiesChange) == 0
		&& !_worker.HasPassInFlight;

	/// <summary>Queues a semantic tokens refresh request for background subscriber dispatch.</summary>
	internal void QueueSemanticTokensRefreshRequested()
	{
		// A refresh request queued after the signal channel completed has no dispatcher left to drain it; drop it
		// instead of retaining the pending flag for the remainder of the client's lifetime. The sibling
		// QueueDiagnosticRefreshRequested applies the same guard.
		if (_worker.IsCompleted)
			return;

		Interlocked.Exchange(ref _pendingSemanticTokensRefresh, 1);

		if (!_worker.TrySignal())
		{
			// The signal channel completed concurrently, so no dispatcher will drain the pending flag; clear it
			// instead of retaining it for the remainder of the client's lifetime.
			Interlocked.Exchange(ref _pendingSemanticTokensRefresh, 0);
		}
	}

	/// <summary>Queues a diagnostic refresh request for background subscriber dispatch.</summary>
	internal void QueueDiagnosticRefreshRequested()
	{
		// A refresh request queued after the signal channel completed has no dispatcher left to drain it; drop it
		// instead of retaining the pending flag for the remainder of the client's lifetime. The sibling
		// QueueSemanticTokensRefreshRequested applies the same guard.
		if (_worker.IsCompleted)
			return;

		Interlocked.Exchange(ref _pendingDiagnosticRefresh, 1);

		if (!_worker.TrySignal())
		{
			// The signal channel completed concurrently, so no dispatcher will drain the pending flag; clear it
			// instead of retaining it for the remainder of the client's lifetime.
			Interlocked.Exchange(ref _pendingDiagnosticRefresh, 0);
		}
	}

	/// <summary>Queues the refresh request of a feature for background subscriber dispatch.</summary>
	/// <param name="kind">The feature the server asked the client to request again.</param>
	internal void QueueServerRefreshRequested(ServerRefreshKind kind)
	{
		// A refresh request queued after the signal channel completed has no dispatcher left to drain it, so it is dropped like the others.
		if (_worker.IsCompleted)
			return;

		Interlocked.Or(ref _pendingServerRefresh, 1 << (int)kind);

		if (!_worker.TrySignal())
			Interlocked.Exchange(ref _pendingServerRefresh, 0);
	}

	/// <summary>Queues the notice that a dynamic registration or unregistration changed the negotiated capabilities.</summary>
	internal void QueueNegotiatedCapabilitiesChanged()
	{
		// A notice queued after the signal channel completed has no dispatcher left to drain it, so it is dropped like a refresh request.
		if (_worker.IsCompleted)
			return;

		Interlocked.Exchange(ref _pendingNegotiatedCapabilitiesChange, 1);

		if (!_worker.TrySignal())
			Interlocked.Exchange(ref _pendingNegotiatedCapabilitiesChange, 0);
	}

	/// <summary>Queues a diagnostics payload for background subscriber dispatch.</summary>
	/// <param name="documentKey">The document identity that coalesces the payload.</param>
	/// <param name="parameters">
	/// The queued payload, including the connection generation that must still accept server messages when it is delivered.
	/// </param>
	internal void QueueDiagnostics(DiagnosticsDocumentKey documentKey, QueuedDiagnostics parameters)
	{
		// The diagnostics coalescer can forward a payload after this dispatcher completed; drop it like a refresh request instead of retaining it.
		if (_worker.IsCompleted)
			return;

		_pendingDiagnostics[documentKey] = parameters;

		if (!_worker.TrySignal())
		{
			// The signal channel completed concurrently, so no dispatcher will drain the payload; drop it with the pending flags.
			_pendingDiagnostics.TryRemove(documentKey, out _);
		}
	}

	/// <summary>Delivers queued server messages in rounds until the wake signal completes or the lifetime is canceled.</summary>
	internal Task RunAsync() => _worker.RunAsync();

	/// <summary>Completes the wake signal so the dispatcher finishes during disposal, and drops whatever is still queued.</summary>
	internal void Complete()
	{
		// Mark completion first so a concurrent raise becomes a no-op instead of queueing a server message that this
		// teardown will never deliver; then complete the wake signal and drop whatever is still queued.
		_worker.Complete();

		Interlocked.Exchange(ref _pendingSemanticTokensRefresh, 0);
		Interlocked.Exchange(ref _pendingDiagnosticRefresh, 0);
		Interlocked.Exchange(ref _pendingServerRefresh, 0);
		Interlocked.Exchange(ref _pendingNegotiatedCapabilitiesChange, 0);

		_pendingDiagnostics.Clear();
	}

	/// <summary>Delivers rounds of the pending server messages until a round finds nothing to deliver and nothing is pending.</summary>
	private void DeliverRounds()
	{
		while (true)
		{
			bool dispatchedMessages = false;

			if (Interlocked.Exchange(ref _pendingSemanticTokensRefresh, 0) != 0)
			{
				_invokeSemanticTokensRefreshRequested();
				dispatchedMessages = true;
			}

			if (Interlocked.Exchange(ref _pendingDiagnosticRefresh, 0) != 0)
			{
				_invokeDiagnosticRefreshRequested();
				dispatchedMessages = true;
			}

			if (Interlocked.Exchange(ref _pendingServerRefresh, 0) is var pendingKinds && pendingKinds != 0)
			{
				foreach (ServerRefreshKind kind in Enum.GetValues<ServerRefreshKind>())
				{
					if ((pendingKinds & (1 << (int)kind)) != 0)
						_invokeServerRefreshRequested(kind);
				}

				dispatchedMessages = true;
			}

			if (Interlocked.Exchange(ref _pendingNegotiatedCapabilitiesChange, 0) != 0)
			{
				_invokeNegotiatedCapabilitiesChanged();
				dispatchedMessages = true;
			}

			if (
				!_pendingDiagnostics.IsEmpty
				&& QueuedDiagnostics.DeliverPending(_pendingDiagnostics, _canAcceptServerMessagesForGeneration, _deliverDiagnostics)
			)
			{
				dispatchedMessages = true;
			}

			if (
				!dispatchedMessages
				&& Volatile.Read(ref _pendingSemanticTokensRefresh) == 0
				&& Volatile.Read(ref _pendingDiagnosticRefresh) == 0
				&& Volatile.Read(ref _pendingServerRefresh) == 0
				&& Volatile.Read(ref _pendingNegotiatedCapabilitiesChange) == 0
				&& _pendingDiagnostics.IsEmpty
			)
			{
				break;
			}
		}
	}
}
