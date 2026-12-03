namespace Nickelony.Lsp.Provider;

/// <summary>
/// Executes language-server requests with a timeout, a connection-generation fence and one retry
/// after a connection boundary.
/// </summary>
/// <remarks>
/// A collaborator internal to the provider framework:
/// the feature providers and sources send their requests through it by way of <see cref="ProviderContext"/>.
/// A request that can change state on the server is sent once, without a timeout or a retry,
/// and a timeout counts toward the restart threshold of the connection. The full policy and its rationale live in the
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ProviderRequestsInternals.md">provider request internals page</see>.
/// </remarks>
internal sealed class RequestRunner
{
	private readonly ILanguageServerClient? _client;
	private readonly string _workspaceRootFolderPathsDisplayText;
	private readonly ILogger _logger;
	private readonly ProviderLifetime _disposal;
	private readonly Func<CancellationToken, Task<bool>> _ensureConnectionStartedAsync;

	private readonly RequestAttemptRunner _attempts;

	/// <param name="context">The collaborators and values the runner is built from.</param>
	internal RequestRunner(RequestRunnerContext context)
	{
		_workspaceRootFolderPathsDisplayText = context.WorkspaceRootFolderPathsDisplayText;
		_client = context.Client;
		_disposal = context.Disposal;
		_ensureConnectionStartedAsync = context.EnsureConnectionStartedAsync;

		_attempts = new RequestAttemptRunner(
			workspaceRootFolderPathsDisplayText: context.WorkspaceRootFolderPathsDisplayText,
			requestTimeout: context.Options.RequestTimeout,
			disposal: context.Disposal,
			timeouts: context.Timeouts,
			logger: context.Logger,
			timeProvider: context.TimeProvider ?? TimeProvider.System
		);

		_logger = context.Logger;
	}

	/// <summary>
	/// Sends a language-server request with timeout tracking and a single retry when the active connection changes
	/// or becomes unavailable.
	/// </summary>
	/// <returns>
	/// The response, or <paramref name="fallbackValue"/> when no client is configured,
	/// the request times out, the provider is disposed also during the send, the connection stays unavailable
	/// after the retry, the server rejects the request, or its payload cannot be processed.
	/// </returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is canceled.</exception>
	internal async Task<TResponse> SendAsync<TResponse>(
		ServerRequest<TResponse> request,
		TResponse fallbackValue,
		CancellationToken cancellationToken
	)
	{
		(bool succeeded, TResponse? response) = await SendOutcomeAsync(request, cancellationToken).ConfigureAwait(false);
		return succeeded ? response! : fallbackValue;
	}

	/// <summary>
	/// Sends a language-server request and reports whether a response was received, so the framework can tell a real
	/// response apart from the documented fallback value without inspecting the response type.
	/// </summary>
	/// <returns>
	/// <see langword="true"/> with the response
	/// when the server answered; otherwise, <see langword="false"/> with the default value
	/// when no response was received. The distinction is required for response types that are non-nullable structs,
	/// for which a <see langword="null"/> check cannot detect a fallback.
	/// </returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is canceled.</exception>
	/// <remarks>
	/// <see cref="SendAsync{TResponse}(ServerRequest{TResponse}, TResponse, CancellationToken)"/> collapses
	/// each outcome into the supplied fallback value, and this outcome path lets the provider
	/// framework itself tell a real response apart from that fallback. The failure classification is identical.
	/// <paramref name="synchronizedGeneration"/> is the connection generation that the request's document
	/// was synchronized on. A request that finds another generation current treats it as a connection boundary,
	/// because the session that holds the document is gone: it does not send on the new session, and takes the single
	/// retry after the connection restart instead.
	/// </remarks>
	internal async Task<(bool Succeeded, TResponse? Response)> SendOutcomeAsync<TResponse>(
		ServerRequest<TResponse> request,
		CancellationToken cancellationToken,
		Func<ServerRequest<TResponse>>? buildRetry = null,
		long? synchronizedGeneration = null
	)
	{
		RequestAttemptResult<TResponse> result = await SendCoreAsync(
				request,
				policy: RequestSendPolicy.Repeatable,
				cancellationToken,
				buildRetry,
				synchronizedGeneration
			)
			.ConfigureAwait(false);

		return (result.Outcome == RequestAttemptOutcome.Succeeded, result.Response);
	}

	/// <summary>
	/// Sends a language-server request and reports how it settled, so a background refresh can tell a request that ran
	/// out of time from one that the server rejected.
	/// </summary>
	/// <returns>
	/// The response with <see cref="RequestAttemptOutcome.Succeeded"/>
	/// when the server answered, <see cref="RequestAttemptOutcome.TimedOut"/> when the request ran out of its time,
	/// and <see cref="RequestAttemptOutcome.Fallback"/> for every other failure.
	/// </returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is canceled.</exception>
	internal Task<RequestAttemptResult<TResponse>> SendClassifiedAsync<TResponse>(
		ServerRequest<TResponse> request,
		CancellationToken cancellationToken
	)
	{
		return SendCoreAsync(request, policy: RequestSendPolicy.Repeatable, cancellationToken);
	}

	/// <summary>Sends a request that can change state on the server once, with no timeout.</summary>
	/// <returns>
	/// <see langword="true"/> with the response
	/// when the server answered; otherwise, <see langword="false"/> with the default value, also when a connection
	/// boundary ended the request.
	/// </returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is canceled.</exception>
	/// <remarks>
	/// Only the caller's token and the disposal of the provider
	/// cancel the request, and it never counts toward the restart threshold. A connection boundary ends the request
	/// instead of sending it again, because the server may already have acted on the first send.
	/// </remarks>
	internal async Task<(bool Succeeded, TResponse? Response)> SendOnceAsync<TResponse>(
		ServerRequest<TResponse> request,
		CancellationToken cancellationToken
	)
	{
		RequestAttemptResult<TResponse> result = await SendCoreAsync(request, policy: RequestSendPolicy.Once, cancellationToken)
			.ConfigureAwait(false);

		return (result.Outcome == RequestAttemptOutcome.Succeeded, result.Response);
	}

	private async Task<RequestAttemptResult<TResponse>> SendCoreAsync<TResponse>(
		ServerRequest<TResponse> request,
		RequestSendPolicy policy,
		CancellationToken cancellationToken,
		Func<ServerRequest<TResponse>>? buildRetry = null,
		long? synchronizedGeneration = null
	)
	{
		ILanguageServerClient? client = _client;

		if (client is null)
			return new(RequestAttemptOutcome.Fallback, default);

		cancellationToken.ThrowIfCancellationRequested();

		long connectionGeneration = client.ConnectionGeneration;

		RequestAttemptResult<TResponse> attempt;

		if (synchronizedGeneration is { } synchronized && synchronized != connectionGeneration)
		{
			_logger.LogDebug(
				"The language server request '{Method}' for workspace '{Workspace}' was synchronized on connection generation {SynchronizedGeneration}, which generation {Generation} replaced before the send; retrying once on the new connection.",
				request.Label,
				_workspaceRootFolderPathsDisplayText,
				synchronized,
				connectionGeneration
			);

			attempt = new(RequestAttemptOutcome.RetryConnection, default);
		}
		else
		{
			attempt = await _attempts
				.SendAsync(client, request, connectionGeneration, isRetry: false, policy, cancellationToken)
				.ConfigureAwait(false);
		}

		if (attempt.Outcome != RequestAttemptOutcome.RetryConnection)
			return attempt;

		// The connection was superseded underneath the request or reported unavailability; ensure the client is healthy
		// before the single retry attempt on the refreshed connection generation. The startup helper can surface the
		// same failure modes as a request attempt, so it is classified here exactly like the attempt above.
		cancellationToken.ThrowIfCancellationRequested();

		bool connectionStarted;

		try
		{
			connectionStarted = await _ensureConnectionStartedAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (OperationCanceledException) when (_disposal.IsDisposed)
		{
			return new(RequestAttemptOutcome.Fallback, default);
		}
		catch (OperationCanceledException)
		{
			_logger.LogDebug(
				"Preparing the connection for the retry of '{Method}' for workspace '{Workspace}' was canceled by an unowned cancellation source; returning the fallback value.",
				request.Label,
				_workspaceRootFolderPathsDisplayText
			);

			return new(RequestAttemptOutcome.Fallback, default);
		}
		catch (IOException exception)
		{
			_logger.LogDebug(
				exception,
				"The language server request '{Method}' for workspace '{Workspace}' could not prepare a ready connection for the retry attempt; returning the fallback value.",
				request.Label,
				_workspaceRootFolderPathsDisplayText
			);

			return new(RequestAttemptOutcome.Fallback, default);
		}
		catch (ObjectDisposedException)
		{
			// The client was disposed while the provider is still alive; surface the documented fallback value
			// instead of leaking a disposal exception from the retry path.
			return new(RequestAttemptOutcome.Fallback, default);
		}

		if (!connectionStarted)
			return new(RequestAttemptOutcome.Fallback, default);

		connectionGeneration = client.ConnectionGeneration;

		attempt = await _attempts
			.SendAsync(client, request: buildRetry?.Invoke() ?? request, connectionGeneration, isRetry: true, policy, cancellationToken)
			.ConfigureAwait(false);

		// A retry attempt that meets a second boundary settles as a fallback, so the runner never hands a retry request back.
		return attempt.Outcome == RequestAttemptOutcome.RetryConnection ? new(RequestAttemptOutcome.Fallback, default) : attempt;
	}
}
