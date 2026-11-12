using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>Holds the subscribers of the client's server-message events and delivers each message to the subscribers of its kind.</summary>
/// <remarks>
/// Each kind of message has its own sequential subscriber set, so a subscriber sees one callback at a time and a handler that throws is logged
/// without stopping the later subscribers. Completing the set drops the deliveries that have not started, while a handler that already started runs
/// to completion.
/// </remarks>
internal sealed class ServerMessageSubscriberSet
{
	private static readonly ServerRefreshKinds[] s_refreshKinds = [ServerRefreshKinds.InlayHints, ServerRefreshKinds.CodeLenses, ServerRefreshKinds.InlineValues];

	private readonly SequentialDiagnosticsSubscriberSet<EventHandler<DiagnosticsPublishedEventArgs>> _diagnosticsPublishedSubscribers;

	private readonly SequentialSignalSubscriberSet<EventHandler> _semanticTokensRefreshSubscribers;
	private readonly SequentialSignalSubscriberSet<EventHandler> _diagnosticRefreshSubscribers;

	private readonly SequentialSignalSubscriberSet<EventHandler<ServerRefreshRequestedEventArgs>>[] _serverRefreshSubscribers;
	private readonly SequentialSignalSubscriberSet<EventHandler> _negotiatedCapabilitiesChangedSubscribers;

	/// <param name="eventSender">The sender reported to diagnostics and refresh subscribers.</param>
	/// <param name="documentKeyComparer">The identity under which diagnostics payloads are for one document.</param>
	/// <param name="testHooks">The test-only hooks, or <see cref="LanguageServerClientTestHooks.None"/> for production.</param>
	/// <param name="logger">The logger that receives the failures of subscriber handlers.</param>
	internal ServerMessageSubscriberSet(
		object eventSender,
		IEqualityComparer<DiagnosticsDocumentKey> documentKeyComparer,
		LanguageServerClientTestHooks testHooks,
		ILogger logger
	)
	{
		_diagnosticsPublishedSubscribers = new(
			invokeHandler: (handler, parameters) => handler(eventSender, new DiagnosticsPublishedEventArgs(parameters)),
			logHandlerFailure: exception => logger.LogWarning(exception, "Diagnostics handler threw; later subscribers will still be notified."),
			documentKeyComparer,
			testHooks
		);

		_semanticTokensRefreshSubscribers = new(
			handler => handler(eventSender, EventArgs.Empty),
			exception => logger.LogWarning(exception, "Semantic tokens refresh request handler threw; later subscribers will still be notified.")
		);

		_diagnosticRefreshSubscribers = new(
			handler => handler(eventSender, EventArgs.Empty),
			exception => logger.LogWarning(exception, "Diagnostic refresh request handler threw; later subscribers will still be notified.")
		);

		// One set for each feature, so a handler receives one callback for each feature the server asked about and each callback names its feature.
		_serverRefreshSubscribers =
		[
			.. s_refreshKinds.Select(kind =>
				new SequentialSignalSubscriberSet<EventHandler<ServerRefreshRequestedEventArgs>>(
					handler => handler(eventSender, new ServerRefreshRequestedEventArgs(kind)),
					exception => logger.LogWarning(exception, "Server refresh request handler threw; later subscribers will still be notified.")
				)
			),
		];

		_negotiatedCapabilitiesChangedSubscribers = new(
			handler => handler(eventSender, EventArgs.Empty),
			exception => logger.LogWarning(exception, "Negotiated capabilities handler threw; later subscribers will still be notified.")
		);

		PartialResults = new PartialResultTracker(logger);
	}

	/// <summary>The subscribers of the partial results that the server streams under a token, which the handlers receive inline.</summary>
	internal PartialResultTracker PartialResults { get; }

	/// <summary>Whether every subscription has finished draining.</summary>
	/// <remarks>
	/// A subscriber set that was completed, or a subscriber that was removed, stops reporting a handler that is still running, so a test waits
	/// an absence window for such a handler. It is an internal state property that tests read to wait for quiescence; production code never branches
	/// on it.
	/// </remarks>
	internal bool IsIdle =>
		_diagnosticsPublishedSubscribers.IsIdle
		&& _semanticTokensRefreshSubscribers.IsIdle
		&& _diagnosticRefreshSubscribers.IsIdle
		&& _serverRefreshSubscribers.All(static subscribers => subscribers.IsIdle)
		&& _negotiatedCapabilitiesChangedSubscribers.IsIdle;

	/// <summary>Adds one subscriber to the sequential diagnostics-dispatch set.</summary>
	/// <param name="handler">The subscriber to add.</param>
	internal void AddDiagnosticsSubscriber(EventHandler<DiagnosticsPublishedEventArgs>? handler) => _diagnosticsPublishedSubscribers.Add(handler);

	/// <summary>Removes one subscriber from the sequential diagnostics-dispatch set.</summary>
	/// <param name="handler">The subscriber to remove.</param>
	internal void RemoveDiagnosticsSubscriber(EventHandler<DiagnosticsPublishedEventArgs>? handler) =>
		_diagnosticsPublishedSubscribers.Remove(handler);

	/// <summary>Adds one subscriber to the sequential semantic-token refresh signal set.</summary>
	/// <param name="handler">The subscriber to add.</param>
	internal void AddSemanticTokensRefreshSubscriber(EventHandler? handler) => _semanticTokensRefreshSubscribers.Add(handler);

	/// <summary>Removes one subscriber from the sequential semantic-token refresh signal set.</summary>
	/// <param name="handler">The subscriber to remove.</param>
	internal void RemoveSemanticTokensRefreshSubscriber(EventHandler? handler) => _semanticTokensRefreshSubscribers.Remove(handler);

	/// <summary>Adds one subscriber to the sequential diagnostic refresh signal set.</summary>
	/// <param name="handler">The subscriber to add.</param>
	internal void AddDiagnosticRefreshSubscriber(EventHandler? handler) => _diagnosticRefreshSubscribers.Add(handler);

	/// <summary>Removes one subscriber from the sequential diagnostic refresh signal set.</summary>
	/// <param name="handler">The subscriber to remove.</param>
	internal void RemoveDiagnosticRefreshSubscriber(EventHandler? handler) => _diagnosticRefreshSubscribers.Remove(handler);

	/// <summary>Adds one subscriber to the sequential refresh signal set of every feature.</summary>
	/// <param name="handler">The subscriber to add.</param>
	internal void AddServerRefreshSubscriber(EventHandler<ServerRefreshRequestedEventArgs>? handler)
	{
		foreach (SequentialSignalSubscriberSet<EventHandler<ServerRefreshRequestedEventArgs>> subscribers in _serverRefreshSubscribers)
			subscribers.Add(handler);
	}

	/// <summary>Removes one subscriber from the sequential refresh signal set of every feature.</summary>
	/// <param name="handler">The subscriber to remove.</param>
	internal void RemoveServerRefreshSubscriber(EventHandler<ServerRefreshRequestedEventArgs>? handler)
	{
		foreach (SequentialSignalSubscriberSet<EventHandler<ServerRefreshRequestedEventArgs>> subscribers in _serverRefreshSubscribers)
			subscribers.Remove(handler);
	}

	/// <summary>Adds one subscriber to the sequential capability-change signal set.</summary>
	/// <param name="handler">The subscriber to add.</param>
	internal void AddNegotiatedCapabilitiesChangedSubscriber(EventHandler? handler) => _negotiatedCapabilitiesChangedSubscribers.Add(handler);

	/// <summary>Removes one subscriber from the sequential capability-change signal set.</summary>
	/// <param name="handler">The subscriber to remove.</param>
	internal void RemoveNegotiatedCapabilitiesChangedSubscriber(EventHandler? handler) => _negotiatedCapabilitiesChangedSubscribers.Remove(handler);

	/// <summary>Dispatches one capability-change signal to every current subscriber.</summary>
	internal void InvokeNegotiatedCapabilitiesChanged() => _negotiatedCapabilitiesChangedSubscribers.Dispatch();

	/// <summary>Dispatches one semantic tokens refresh signal to every current subscriber.</summary>
	internal void InvokeSemanticTokensRefreshRequested() => _semanticTokensRefreshSubscribers.Dispatch();

	/// <summary>Dispatches one diagnostic refresh signal to every current subscriber.</summary>
	internal void InvokeDiagnosticRefreshRequested() => _diagnosticRefreshSubscribers.Dispatch();

	/// <summary>Dispatches one refresh signal for each named feature to every current subscriber.</summary>
	/// <param name="kinds">The features the server asked about.</param>
	internal void InvokeServerRefreshRequested(ServerRefreshKinds kinds)
	{
		for (int i = 0; i < s_refreshKinds.Length; i++)
		{
			if ((kinds & s_refreshKinds[i]) != 0)
				_serverRefreshSubscribers[i].Dispatch();
		}
	}

	/// <summary>Dispatches one diagnostics payload to every current subscriber.</summary>
	/// <param name="documentKey">The document identity that coalesces repeated payloads per subscriber.</param>
	/// <param name="parameters">The diagnostics payload to dispatch.</param>
	internal void InvokeDiagnosticsPublished(DiagnosticsDocumentKey documentKey, PublishDiagnosticsParams parameters) =>
		_diagnosticsPublishedSubscribers.Dispatch(documentKey, parameters);

	/// <summary>Completes subscriber delivery, so a payload that is still queued for a subscriber is dropped instead of being delivered.</summary>
	/// <remarks>
	/// A handler that already started still runs to completion; only the queued-but-not-started payloads are dropped.
	/// </remarks>
	internal void Complete()
	{
		_diagnosticsPublishedSubscribers.Complete();
		_semanticTokensRefreshSubscribers.Complete();
		_diagnosticRefreshSubscribers.Complete();

		foreach (SequentialSignalSubscriberSet<EventHandler<ServerRefreshRequestedEventArgs>> subscribers in _serverRefreshSubscribers)
			subscribers.Complete();

		_negotiatedCapabilitiesChangedSubscribers.Complete();
	}
}
