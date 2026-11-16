using System.Collections.Concurrent;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Produces a language-server session's semantic tokens by refreshing each document after it synchronizes
/// and when the server asks.
/// </summary>
/// <remarks>
/// A refresh decodes the full token stream
/// with the legend of the connection generation that negotiated it. It stores the tokens for the text the request
/// was issued against, also after the document moved on, when the host numbered that text, and it states that number
/// with the tokens.
/// </remarks>
internal sealed class SemanticTokensSource : ISemanticTokensSource, IServerPayloadRefresher
{
	private readonly ProviderContext _context;
	private readonly RequestRunner _requestRunner;
	private readonly DocumentOperationScheduler _scheduler;
	private readonly ProviderEvents _events;

	// The last token stream the server answered for each document, with the result id that the next delta request names as its previous result.
	private readonly ConcurrentDictionary<DocumentUri, TokenStream> _streams;

	// The highest document version whose full or delta result the tracker adopted, which a range result must not overwrite.
	private readonly ConcurrentDictionary<DocumentUri, int> _fullVersions;

	/// <param name="context">The client, the tracked documents and the logger the provider shares.</param>
	/// <param name="requestRunner">
	/// The runner that sends each refresh request under the timeout and restart policy.
	/// </param>
	/// <param name="scheduler">The scheduler whose active context a detached refresh must not inherit.</param>
	/// <param name="events">The events that raise <see cref="SemanticTokensUpdated"/>.</param>
	internal SemanticTokensSource(ProviderContext context, RequestRunner requestRunner, DocumentOperationScheduler scheduler, ProviderEvents events)
	{
		_context = context;
		_requestRunner = requestRunner;
		_scheduler = scheduler;
		_events = events;
		_streams = new ConcurrentDictionary<DocumentUri, TokenStream>(context.Options.DocumentIdentity.Comparer);
		_fullVersions = new ConcurrentDictionary<DocumentUri, int>(context.Options.DocumentIdentity.Comparer);

		RangeRequests = new PerDocumentRequestCoordinator(
			documents: context.Documents,
			disposal: context.Disposal,
			maxConcurrentRequests: PerDocumentRequestCoordinator.DefaultMaxConcurrentRequests,
			requestKind: "semantic tokens range",
			cachedNoun: "tokens",
			providerDisplayName: context.ProviderDisplayName,
			options: context.Options,
			timeProvider: context.TimeProvider,
			logger: context.Logger
		);

		Requests = new PerDocumentRequestCoordinator(
			documents: context.Documents,
			disposal: context.Disposal,
			maxConcurrentRequests: PerDocumentRequestCoordinator.DefaultMaxConcurrentRequests,
			requestKind: "semantic tokens",
			cachedNoun: "tokens",
			providerDisplayName: context.ProviderDisplayName,
			options: context.Options,
			timeProvider: context.TimeProvider,
			logger: context.Logger
		);
	}

	/// <inheritdoc/>
	public event EventHandler<SemanticTokensUpdatedEventArgs>? SemanticTokensUpdated
	{
		add => _events.SemanticTokensUpdated += value;
		remove => _events.SemanticTokensUpdated -= value;
	}

	/// <summary>The runner of the per-document refreshes, for tests that drive its admission.</summary>
	internal PerDocumentRequestCoordinator Requests { get; }

	/// <summary>
	/// The coordinator of the range requests, apart from <see cref="Requests"/> so a range request never cancels
	/// a refresh of the whole document.
	/// </summary>
	internal PerDocumentRequestCoordinator RangeRequests { get; }

	/// <inheritdoc/>
	public SemanticTokensSnapshot GetSemanticTokens(DocumentUri documentUri)
	{
		if (_context.Disposal.IsDisposed)
			return SemanticTokensSnapshot.Empty;

		if (!_context.AcceptsDocument(documentUri, "Semantic-token read"))
			return SemanticTokensSnapshot.Empty;

		return _context.Documents.GetSemanticTokens(documentUri);
	}

	/// <inheritdoc/>
	public void Trigger(MirroredDocumentSnapshot document)
	{
		_scheduler.RunDetachedFromActiveContext(() =>
			_context.ObserveBackgroundTask(RefreshAsync(document, CancellationToken.None), "Semantic tokens refresh")
		);
	}

	/// <summary>
	/// Refreshes the tokens of every open document after the server invalidated its cached token colors.
	/// </summary>
	/// <param name="sender">The client that raised the event.</param>
	/// <param name="e">The event arguments.</param>
	/// <remarks>
	/// A server sends <c>workspace/semanticTokens/refresh</c> when a change invalidates its cached token colors.
	/// The fan-out mirrors the document-sync trigger but starts from the open-document snapshot.
	/// </remarks>
	public void HandleRefreshRequested(object? sender, EventArgs e) =>
		_context.ObserveBackgroundTask(RefreshTrackedAsync(CancellationToken.None), "Semantic tokens refresh");

	/// <summary>
	/// Raises <see cref="SemanticTokensUpdated"/> with the tokens cached for a document that is renamed to a new URI.
	/// </summary>
	/// <param name="documentUri">The URI the document is renamed to.</param>
	public void RaiseUpdatedForRename(DocumentUri documentUri)
	{
		SemanticTokensSnapshot cached = _context.Documents.GetSemanticTokens(documentUri);
		_events.RaiseSemanticTokensUpdated(_context.Documents.GetHostDocumentUri(documentUri), cached.Tokens, cached.Version);
	}

	/// <summary>Cancels the in-flight refresh for one document.</summary>
	/// <param name="documentUri">The document.</param>
	public void Cancel(DocumentUri documentUri)
	{
		_streams.TryRemove(documentUri, out _);
		_fullVersions.TryRemove(documentUri, out _);

		RangeRequests.Cancel(documentUri);
		Requests.Cancel(documentUri);
	}

	/// <summary>Cancels every in-flight refresh.</summary>
	public void CancelAll()
	{
		_streams.Clear();
		_fullVersions.Clear();

		RangeRequests.CancelAll();
		Requests.CancelAll();
	}

	private async Task RefreshTrackedAsync(CancellationToken cancellationToken)
	{
		if (_context.Disposal.IsDisposed || _context.Client is null || !SupportsSemanticTokens(_context.Client.NegotiatedCapabilities))
			return;

		await Requests.RunForOpenDocumentsAsync(RefreshAsync, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Refreshes the semantic tokens for a tracked document with a full request, superseding any in-flight request
	/// for the same document.
	/// </summary>
	/// <remarks>
	/// A failed round trip keeps the cached tokens: the last known token set is a better fallback than dropping
	/// the highlighting until the next successful refresh.
	/// </remarks>
	private async Task RefreshAsync(MirroredDocumentSnapshot document, CancellationToken cancellationToken)
	{
		if (_context.Client is not { } client)
			return;

		// This read skips a server that answers no semantic tokens before the gate supersedes an in-flight request; each attempt reads the
		// capabilities again, so its support check and its legend come from one read.
		NegotiatedServerCapabilities capabilities = client.NegotiatedCapabilities;

		if (!SupportsSemanticTokens(capabilities))
			return;

		await Requests
			.RunAsync(
				document,

				// Each attempt reads the capabilities again, so an attempt that follows a change of the legend decodes with the new one.
				effectiveToken =>
				{
					NegotiatedServerCapabilities current = client.NegotiatedCapabilities;

					return SupportsSemanticTokens(current)
						? RequestAndStoreAsync(document, client, capabilities: current, cancellationToken: effectiveToken)
						: Task.FromResult(true);
				},

				cancellationToken
			)
			.ConfigureAwait(false);
	}

	// Reports whether the document is settled: false when the server rejected the request or the legend changed under it, so the coordinator asks
	// again while the document keeps its version. A request that timed out, or that the server answered with nothing, is final.
	private async Task<bool> RequestAndStoreAsync(
		MirroredDocumentSnapshot document,
		ILanguageServerClient client,
		NegotiatedServerCapabilities capabilities,
		CancellationToken cancellationToken
	)
	{
		long connectionGeneration = client.ConnectionGeneration;

		(int[]? data, string? resultId, bool isFinal) = await RequestStreamAsync(document, capabilities, connectionGeneration, cancellationToken)
			.ConfigureAwait(false);

		if (_context.Disposal.IsDisposed || cancellationToken.IsCancellationRequested)
			return true;

		// RequestRunner retries once across a connection restart, so the response may come from a later generation than the
		// one that negotiated this legend.

		// A restart replays every tracked document, which refreshes its tokens, so a response is dropped and the document is
		// settled, instead of decoded with another generation's legend, unless the connection and the legend are still the
		// ones the request started from.

		// A legend that changed on the same connection has no restart replay behind it, so the document is asked again, and
		// the stored stream goes first because it was built under the old legend and a delta would merge edits into it.

		// A registration that leaves the legend alone changes neither, so it keeps the response.
		if (client.ConnectionGeneration != connectionGeneration)
			return true;

		if (!HasSameLegend(client, capabilities))
		{
			_ = _streams.TryRemove(document.DocumentUri, out _);
			return false;
		}

		if (data is null)
		{
			_context.Logger.LogDebug(
				"{DisplayName} semantic tokens response for '{DocumentUri}' did not contain a token stream; keeping the previously cached tokens.",
				_context.ProviderDisplayName,
				document.DocumentUri
			);

			return isFinal;
		}

		IReadOnlyList<SemanticToken> semanticTokens = SemanticTokensDecoder.Decode(
			data,
			content: document.Content,
			tokenTypes: capabilities.SemanticTokenTypes,
			tokenModifiers: capabilities.SemanticTokenModifiers,
			lineTerminators: _context.LineTerminatorOperations
		);

		// The stream and its result id are kept even when the tracker declines the tokens below: the next delta request names this result id,
		// and the server answers with edits to exactly this stream.
		RememberStream(documentUri: document.DocumentUri, connectionGeneration, resultId, data);

		// Store and announce the tokens of the tracked text, or of an earlier text that the host numbered, which the editor carries through the
		// typing since. Tokens of an earlier text that no number names would color the text now, and the newer version refreshes on its own.
		if (!_context.Documents.TryStoreSemanticTokens(document.DocumentUri, document.Version, semanticTokens))
			return true;

		_fullVersions.AddOrUpdate(document.DocumentUri, document.Version, (_, known) => Math.Max(known, document.Version));

		// Deliberate divergence from the diagnostics path: the version-fenced cache snapshots what it stores, so
		// the list raised here is the freshly decoded one rather than the stored instance, whereas the
		// diagnostics source raises the very snapshot the tracker adopts. Each is a stable read-only view
		// for a subscriber, and neither lets a later store mutate what was already raised.
		_events.RaiseSemanticTokensUpdated(
			document.HostDocumentUri,
			semanticTokens,
			_context.Documents.GetVersionNumber(document.DocumentUri, document.Version)
		);

		return true;
	}

	// A server that advertises full semantic tokens without a token-type legend cannot have its token stream decoded.
	private static bool SupportsSemanticTokens(NegotiatedServerCapabilities capabilities) =>
		capabilities.SupportsSemanticTokensFull && capabilities.SemanticTokenTypes.Count > 0;

	/// <summary>
	/// Asks the server for the token stream of a document, as a delta of the stream it holds when the server
	/// answers deltas.
	/// </summary>
	/// <param name="document">The tracked document snapshot.</param>
	/// <param name="capabilities">The negotiated capabilities the request starts from.</param>
	/// <param name="connectionGeneration">The connection generation the request starts on.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The complete token stream and its result id, or a <see langword="null"/> stream when the server
	/// answered nothing usable, and whether that answer is final.
	/// </returns>
	/// <remarks>
	/// A request that timed out, or that the server answered with nothing, is not asked again. A delta that fails drops
	/// the stored stream, so the retry asks for the full set.
	/// </remarks>
	private async Task<(int[]? Data, string? ResultId, bool IsFinal)> RequestStreamAsync(
		MirroredDocumentSnapshot document,
		NegotiatedServerCapabilities capabilities,
		long connectionGeneration,
		CancellationToken cancellationToken
	)
	{
		if (
			capabilities.SupportsSemanticTokensDelta
			&& _streams.TryGetValue(document.DocumentUri, out TokenStream? previous)
			&& previous.ConnectionGeneration == connectionGeneration
		)
		{
			RequestAttemptResult<SemanticTokensDeltaResponse?> delta = await _requestRunner
				.SendClassifiedAsync(
					ServerRequest.Create(
						LspMethodNames.SemanticTokensFullDelta,
						new SemanticTokensDeltaParams(new TextDocumentIdentifier(document.DocumentUri.ToString()), previous.ResultId),
						LanguageServerClientExtensions.RequestSemanticTokensFullDeltaAsync
					),

					cancellationToken
				)
				.ConfigureAwait(false);

			if (delta.Response is { } answer)
			{
				if (answer.Data is { } replacement)
					return ([.. replacement], answer.ResultId, true);

				if (answer.Edits is { } edits && TryApplyEdits(previous.Data, edits, out int[] merged))
					return (merged, answer.ResultId, true);
			}

			// A delta that the server rejected, answered nothing for, or sent edits for that do not fit the stored stream has no use, and the
			// stream it was computed against may be gone: the retry asks for the full set.
			_streams.TryRemove(new KeyValuePair<DocumentUri, TokenStream>(document.DocumentUri, previous));

			return (null, null, delta.Outcome == RequestAttemptOutcome.TimedOut);
		}

		RequestAttemptResult<SemanticTokensResponse?> full = await SendRequestAsync(document, cancellationToken).ConfigureAwait(false);

		return (full.Response?.Data, full.Response?.ResultId, IsFinalWithoutData(full));
	}

	private void RememberStream(DocumentUri documentUri, long connectionGeneration, string? resultId, int[] data)
	{
		// A server that gave no result id cannot be asked for a delta.
		if (string.IsNullOrEmpty(resultId))
			_streams.TryRemove(documentUri, out _);
		else
			_streams[documentUri] = new TokenStream(connectionGeneration, resultId, data);
	}

	/// <summary>Applies the edits of a delta to the previous token stream.</summary>
	/// <param name="previous">The stream the delta was computed against.</param>
	/// <param name="edits">The edits, whose starts and counts index <paramref name="previous"/>.</param>
	/// <param name="result">Receives the edited stream.</param>
	/// <returns>
	/// <see langword="true"/> when the edits are ordered,
	/// disjoint and inside the stream; otherwise, <see langword="false"/>, because an edit that does not fit means
	/// the server and the client disagree about the stream.
	/// </returns>
	internal static bool TryApplyEdits(int[] previous, IReadOnlyList<SemanticTokensEditPayload> edits, out int[] result)
	{
		var merged = new List<int>(previous.Length);
		int cursor = 0;

		foreach (SemanticTokensEditPayload edit in edits.OrderBy(static edit => edit.Start))
		{
			if (edit.Start < cursor || edit.DeleteCount < 0 || (long)edit.Start + edit.DeleteCount > previous.Length)
			{
				result = [];
				return false;
			}

			merged.AddRange(new ArraySegment<int>(previous, cursor, edit.Start - cursor));

			if (edit.Data is { } inserted)
				merged.AddRange(inserted);

			cursor = edit.Start + edit.DeleteCount;
		}

		merged.AddRange(new ArraySegment<int>(previous, cursor, previous.Length - cursor));
		result = [.. merged];

		return true;
	}

	/// <summary>
	/// Requests the tokens of one range of a tracked document, so the lines a reader sees color before the whole
	/// document does.
	/// </summary>
	/// <param name="documentUri">The document.</param>
	/// <param name="startOffset">The offset where the range starts, clamped to the document.</param>
	/// <param name="endOffset">The offset where the range ends, clamped to the document.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>A task that completes once the tokens were stored or the request was skipped.</returns>
	/// <remarks>
	/// A document that the provider does not track, a server that answers no range request,
	/// a token legend that is empty, and text whose full or delta result is held already skip the request.
	/// A range result never replaces the tokens of a full or delta result for the same version,
	/// because it covers less. It supersedes only an earlier range request of the same document.
	/// </remarks>
	internal async Task RequestRangeAsync(DocumentUri documentUri, int startOffset, int endOffset, CancellationToken cancellationToken)
	{
		if (
			_context.Disposal.IsDisposed
			|| _context.Client is not { } client
			|| !_context.AcceptsDocument(documentUri, "Semantic-token range request")
		)
		{
			return;
		}

		NegotiatedServerCapabilities capabilities = client.NegotiatedCapabilities;

		if (!capabilities.SupportsSemanticTokensRange || capabilities.SemanticTokenTypes.Count == 0)
			return;

		if (_context.Documents.GetDocumentSnapshot(documentUri) is not { } document || HoldsFullResult(document))
			return;

		await RangeRequests
			.RunAsync(
				document,

				// Each attempt reads the capabilities again, so an attempt that follows a change of the legend decodes with the new one.
				token =>
				{
					NegotiatedServerCapabilities current = client.NegotiatedCapabilities;

					return current.SupportsSemanticTokensRange && current.SemanticTokenTypes.Count > 0
						? RequestRangeAndStoreAsync(document, client, capabilities: current, startOffset, endOffset, cancellationToken: token)
						: Task.FromResult(true);
				},

				cancellationToken
			)
			.ConfigureAwait(false);
	}

	private async Task<bool> RequestRangeAndStoreAsync(
		MirroredDocumentSnapshot document,
		ILanguageServerClient client,
		NegotiatedServerCapabilities capabilities,
		int startOffset,
		int endOffset,
		CancellationToken cancellationToken
	)
	{
		long connectionGeneration = client.ConnectionGeneration;

		var requested = new RequestedDocument(document.DocumentUri, document.Content, _context.LineTerminatorOperations);

		int start = Math.Clamp(startOffset, 0, document.Content.Length);
		int end = Math.Clamp(endOffset, start, document.Content.Length);

		var range = new RangePayload(
			ProtocolPositionConversion.ToProtocolPosition(requested.LineMap.GetPosition(start)),
			ProtocolPositionConversion.ToProtocolPosition(requested.LineMap.GetPosition(end))
		);

		RequestAttemptResult<SemanticTokensResponse?> result = await _requestRunner
			.SendClassifiedAsync(
				ServerRequest.Create(
					LspMethodNames.SemanticTokensRange,
					new SemanticTokensRangeParams(new TextDocumentIdentifier(document.DocumentUri.ToString()), range),
					LanguageServerClientExtensions.RequestSemanticTokensRangeAsync
				),

				cancellationToken
			)
			.ConfigureAwait(false);

		if (_context.Disposal.IsDisposed || cancellationToken.IsCancellationRequested || client.ConnectionGeneration != connectionGeneration)
			return true;

		// The legend changed on the connection the request started on, which no restart replay follows, so the range is asked again.
		if (!HasSameLegend(client, capabilities))
			return false;

		if (result.Response?.Data is not { } data)
			return IsFinalWithoutData(result);

		// The tokens of a range cover less than the tokens of the document, so they never replace a result of the same or a newer version.
		if (HoldsFullResult(document))
			return true;

		IReadOnlyList<SemanticToken> semanticTokens = SemanticTokensDecoder.Decode(
			data,
			content: document.Content,
			tokenTypes: capabilities.SemanticTokenTypes,
			tokenModifiers: capabilities.SemanticTokenModifiers,
			lineTerminators: _context.LineTerminatorOperations
		);

		if (_context.Documents.TryStoreSemanticTokens(document.DocumentUri, document.Version, semanticTokens))
		{
			_events.RaiseSemanticTokensUpdated(
				document.HostDocumentUri,
				semanticTokens,
				_context.Documents.GetVersionNumber(document.DocumentUri, document.Version)
			);
		}

		return true;
	}

	// The legend numbers the types and modifiers of a token stream, so an answer is decoded only while the legend is the one the request
	// started from.
	private static bool HasSameLegend(ILanguageServerClient client, NegotiatedServerCapabilities started)
	{
		NegotiatedServerCapabilities current = client.NegotiatedCapabilities;

		return current.SemanticTokenTypes.SequenceEqual(started.SemanticTokenTypes)
			&& current.SemanticTokenModifiers.SequenceEqual(started.SemanticTokenModifiers);
	}

	// A request that timed out is not asked again, and neither is one that the server answered with JSON null, which is a complete answer.
	// An answer that is an object without a token stream, or a rejection, is asked again.
	private static bool IsFinalWithoutData(RequestAttemptResult<SemanticTokensResponse?> result) =>
		result.Outcome == RequestAttemptOutcome.TimedOut || (result.Outcome == RequestAttemptOutcome.Succeeded && result.Response is null);

	private bool HoldsFullResult(MirroredDocumentSnapshot document) =>
		_fullVersions.TryGetValue(document.DocumentUri, out int fullVersion) && fullVersion >= document.Version;

	private sealed record TokenStream(long ConnectionGeneration, string ResultId, int[] Data);

	private Task<RequestAttemptResult<SemanticTokensResponse?>> SendRequestAsync(
		MirroredDocumentSnapshot document,
		CancellationToken cancellationToken
	)
	{
		return _requestRunner.SendClassifiedAsync(
			ServerRequest.Create(
				LspMethodNames.SemanticTokensFull,
				new SemanticTokensParams(new TextDocumentIdentifier(document.DocumentUri.ToString())),
				LanguageServerClientExtensions.RequestSemanticTokensFullAsync
			),

			cancellationToken
		);
	}
}
