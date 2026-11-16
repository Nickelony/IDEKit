using Nickelony.Toolkit.AsyncCoordination.Requests;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Coordinates the background requests of a push-model feature per document: a newer request for a document supersedes
/// the previous one.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A refresh of every open document runs the per-document requests concurrently up to a fixed bound, so a session
/// with many open documents sends no unbounded burst and no round trip waits behind another one. Each fan-out call
/// creates its own concurrency bound.
/// </description>
/// </item>
/// <item>
/// <description>
/// A request that fails keeps the feature's cached payload: the last known result is a better fallback
/// than clearing the document until the next success. <see cref="BackgroundFailurePolicy"/> classifies the failure
/// against the owner's disposal, which closes the coordinator through <see cref="CancelAll"/>; that call cancels
/// every request without waiting for it and rejects later ones.
/// </description>
/// </item>
/// <item>
/// <description>
/// A request that ends without settling its document runs again after a short wait while the document keeps the version
/// it was requested for, once for each wait in <see cref="RetryDelays"/>. The request ends this way when the server
/// rejected it (a server cancels a pending request with <c>ContentModified</c> when any workspace file changes),
/// or when the semantic-token legend changed under it. Without the retry, nothing would ask
/// again until the document changes, and the cached payload would keep describing older text.
/// </description>
/// </item>
/// <item>
/// <description>
/// A request that timed out, or that the server answered with nothing, is final and is not retried.
/// A retry of a timed-out request waits as long for a server that is slow, and it would add another timeout
/// to the streak toward the restart threshold.
/// </description>
/// </item>
/// </list>
/// </remarks>
internal sealed class PerDocumentRequestCoordinator
{
	/// <summary>
	/// The number of per-document requests that run at once in one fan-out unless the owner picks another bound.
	/// </summary>
	/// <remarks>
	/// A session with many open documents must not send its whole burst on every refresh request.
	/// The bound stays internal: the framework's own refresh triggers drive the fan-out, and no option exposes it.
	/// </remarks>
	internal const int DefaultMaxConcurrentRequests = 4;

	/// <summary>The waits before each retry of a request that ended without settling its document.</summary>
	/// <remarks>
	/// The waits grow, so a server that keeps rejecting the request while another document changes is asked
	/// a few times only.
	/// </remarks>
	internal static IReadOnlyList<TimeSpan> RetryDelays { get; } =
	[TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(300), TimeSpan.FromMilliseconds(900)];

	private readonly KeyedLatestRequestGate<DocumentUri> _gate;

	private readonly MirroredDocumentTracker _documents;

	private readonly ProviderLifetime _disposal;

	private readonly int _maxConcurrentRequests;

	private readonly string _requestKind;
	private readonly string _cachedNoun;

	private readonly string _providerDisplayName;

	private readonly TimeProvider _timeProvider;

	private readonly ILogger _logger;

	internal PerDocumentRequestCoordinator(
		MirroredDocumentTracker documents,
		ProviderLifetime disposal,
		int maxConcurrentRequests,
		string requestKind,
		string cachedNoun,
		string providerDisplayName,
		LanguageServerFeatureProviderOptions options,
		TimeProvider timeProvider,
		ILogger logger
	)
	{
		_gate = new KeyedLatestRequestGate<DocumentUri>(LanguageServerFeatureProviderOptions.DocumentIdentityOf(options).Comparer);
		_documents = documents;
		_disposal = disposal;
		_maxConcurrentRequests = maxConcurrentRequests;
		_requestKind = requestKind;
		_cachedNoun = cachedNoun;
		_providerDisplayName = providerDisplayName;
		_timeProvider = timeProvider;
		_logger = logger;
	}

	/// <summary>
	/// Runs the request for every open document, concurrently up to the bound, and completes when every request
	/// has settled.
	/// </summary>
	/// <param name="requestAsync">
	/// Runs one document's request with the token that supersession and disposal cancel.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the fan-out.</param>
	/// <remarks>
	/// A document that closed while its request waited for the bound is skipped, so no request runs and no result
	/// is stored for a path that is not tracked.
	/// </remarks>
	internal async Task RunForOpenDocumentsAsync(
		Func<MirroredDocumentSnapshot, CancellationToken, Task> requestAsync,
		CancellationToken cancellationToken
	)
	{
		IReadOnlyList<MirroredDocumentSnapshot> documents = _documents.GetOpenDocuments();

		using var concurrencyGate = new SemaphoreSlim(_maxConcurrentRequests);
		var runs = new Task[documents.Count];

		for (int i = 0; i < documents.Count; i++)
			runs[i] = RunWithinBoundAsync(document: documents[i], concurrencyGate, requestAsync, cancellationToken);

		await Task.WhenAll(runs).ConfigureAwait(false);
	}

	/// <summary>Runs one document's request, superseding the previous request for the same document.</summary>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is canceled.</exception>
	/// <remarks>
	/// The <paramref name="requestAsync"/> delegate sends the request and applies its result, observing the token
	/// that supersession and disposal cancel. It returns <see langword="false"/> when the server rejected the request,
	/// so the request runs again. A newer request, a closed document and disposal cancel a request
	/// without the caller's token, and the request then returns quietly. Any other failure is logged and leaves
	/// the cached payload in place.
	/// </remarks>
	internal async Task RunAsync(
		MirroredDocumentSnapshot document,
		Func<CancellationToken, Task<bool>> requestAsync,
		CancellationToken cancellationToken
	)
	{
		using KeyedRequestLease<DocumentUri> lease = _gate.Begin(document.DocumentUri, cancellationToken);

		try
		{
			for (int retry = 0; !await requestAsync(lease.CancellationToken).ConfigureAwait(false) && retry < RetryDelays.Count; retry++)
			{
				await Task.Delay(RetryDelays[retry], _timeProvider, lease.CancellationToken).ConfigureAwait(false);

				// A changed or closed document has its own request coming, which supersedes this one.
				if (_documents.GetDocumentSnapshot(document.DocumentUri)?.Version != document.Version)
					return;
			}
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			// Provider-owned cancellation: a newer request superseded this one, the document closed, or the
			// provider was disposed; a request timeout surfaces as the fallback of RequestRunner, not as this
			// exception. The request returns quietly and keeps the cached payload either way.
		}
		catch (OperationCanceledException)
		{
			// Caller-owned cancellation rethrows without reaching the warning path below.
			throw;
		}
		catch (Exception exception)
		{
			LogRoundTripFailure(exception, document.DocumentUri);
		}
	}

	/// <summary>Cancels the in-flight request for one document, if any.</summary>
	/// <param name="documentUri">The document.</param>
	internal void Cancel(DocumentUri documentUri) => _gate.Cancel(documentUri);

	/// <summary>Closes admission and cancels every in-flight request.</summary>
	internal void CancelAll() => _gate.Close();

	private async Task RunWithinBoundAsync(
		MirroredDocumentSnapshot document,
		SemaphoreSlim concurrencyGate,
		Func<MirroredDocumentSnapshot, CancellationToken, Task> requestAsync,
		CancellationToken cancellationToken
	)
	{
		await concurrencyGate.WaitAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			// The fan-out snapshotted the open documents before acquiring the bound; a document that closed
			// while this request waited must not be queried, and its result must not be stored for a path that
			// is not tracked.
			if (!_documents.IsTracked(document.DocumentUri))
				return;

			await requestAsync(document, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			concurrencyGate.Release();
		}
	}

	/// <summary>
	/// Logs a failed request round trip at the level that <see cref="BackgroundFailurePolicy"/> gives it.
	/// </summary>
	/// <remarks>
	/// Caller-owned cancellation and provider-owned cancellation are classified before this method runs.
	/// <see cref="RequestRunner"/> turns a connection failure, a server rejection, a timeout and an unprocessable
	/// response into its fallback value, and it absorbs a torn-down client only while the provider is disposing,
	/// so a client disposed under a live provider is among the failures that arrive here.
	/// </remarks>
	private void LogRoundTripFailure(Exception exception, DocumentUri documentUri)
	{
		if (BackgroundFailurePolicy.LevelOf(exception, _disposal) is not { } level)
			return;

		_logger.Log(
			level,
			exception,
			"{DisplayName} {RequestKind} request failed for '{DocumentUri}'; keeping the previously cached {CachedNoun}.",
			_providerDisplayName,
			_requestKind,
			documentUri,
			_cachedNoun
		);
	}
}
