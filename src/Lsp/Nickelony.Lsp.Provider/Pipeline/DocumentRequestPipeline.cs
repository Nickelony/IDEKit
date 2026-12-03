using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Runs a document-scoped request through startup, the capability gate,
/// document synchronization and the request runner.
/// </summary>
/// <param name="context">The client and the helpers every provider collaborator shares.</param>
/// <param name="requestRunner">The runner that sends each request under the timeout and restart policy.</param>
/// <param name="lifecycle">The coordinator that starts the connection and reports a missing client.</param>
/// <param name="synchronizer">The synchronizer that mirrors the requested document to the server.</param>
/// <param name="releaseRunner">
/// The runner that releases the request's lease and completes the close it deferred.
/// </param>
internal sealed class DocumentRequestPipeline(
	ProviderContext context,
	RequestRunner requestRunner,
	ProviderLifecycleCoordinator lifecycle,
	MirroredDocumentSynchronizer synchronizer,
	DocumentRequestReleaseRunner releaseRunner
) : IDocumentRequestPipeline
{
	/// <inheritdoc/>
	public async Task<TResult> SendAsync<TResponse, TResult>(
		DocumentUri documentUri,
		string documentText,
		DocumentRequestDescriptor<TResponse, TResult> request,
		CancellationToken cancellationToken
	)
	{
		cancellationToken.ThrowIfCancellationRequested();

		ILanguageServerClient? client = context.Client;

		if (client is null)
		{
			lifecycle.ReportClientUnavailableFailure();
			return request.FallbackValue;
		}

		if (!context.AcceptsDocument(documentUri, "Request"))
			return request.FallbackValue;

		// Tracks the temporary request lease this request acquired, so the release below never consumes a
		// lease owned by a concurrent request and still finds the record when it is renamed meanwhile.
		var requestLease = new DocumentRequestLease();

		try
		{
			if (!await lifecycle.TryEnsureStartedForOperationAsync(cancellationToken).ConfigureAwait(false))
				return request.FallbackValue;

			// The session that the document is synchronized on, read before the synchronization: a session that replaces it before the send
			// does not hold the document, so the runner treats the change as a connection boundary.
			long synchronizedGeneration = client.ConnectionGeneration;

			// Evaluate the capability gate before synchronizing: synchronizing a document for a request the
			// server can never answer would send avoidable open/close traffic for idle documents. A null gate
			// means the request is always attempted; hover, definition, completion and signature help have no gate.
			if (request.SupportsRequest is { } supportsRequest && !supportsRequest(client))
				return request.GetUnsupportedValue is { } getUnsupportedValue ? getUnsupportedValue(client) : request.FallbackValue;

			// Keep post-edit refresh owned by UpdateDocument so request-driven synchronization does not
			// issue an additional refresh for every language-feature request.
			if (
				!await synchronizer
					.SynchronizeForRequestAsync(documentUri, content: documentText, requestLease, cancellationToken)
					.ConfigureAwait(false)
			)
			{
				return request.FallbackValue;
			}

			// Dispatch the request against the URI the server holds the document under, which is the spelling of the first open:
			// the host may spell the document differently by now, for example after a rename that only changes its case.

			// The outcome is classified instead of the response value: a non-nullable struct response never compares equal to
			// null, so a null check would silently parse a default value instead of returning the fallback value.
			DocumentUri serverDocumentUri = requestLease.CurrentDocumentUri ?? documentUri;
			var document = new RequestedDocument(serverDocumentUri, documentText, context.LineTerminatorOperations);

			// The document that the latest attempt addressed, which the response is parsed against.
			RequestedDocument answeredDocument = document;

			// A document-scoped request has no offset and sends the default position, which its parameter builder ignores.
			PositionPayload position = ProtocolPositionConversion.ToProtocolPosition(
				request.Offset is { } offset ? document.LineMap.GetPosition(offset) : default
			);

			// The document is synchronized once, and the runner's retry after a connection boundary does not synchronize it
			// again: the request lease makes the restart that the retry waits for reopen the document on the new connection.

			// A rename that lands meanwhile moves that record to its new URI, which the replay of the restart reopens even when
			// the rename came after the replay took its snapshots, so the retry is built again under the current URI.
			(bool succeeded, TResponse? response) = await requestRunner
				.SendOutcomeAsync(
					request: request.BuildRequest(new TextDocumentIdentifier(serverDocumentUri.ToString()), position, document),
					cancellationToken,

					buildRetry: () =>
					{
						DocumentUri currentUri = requestLease.CurrentDocumentUri ?? documentUri;
						answeredDocument = new RequestedDocument(currentUri, documentText, context.LineTerminatorOperations);

						return request.BuildRequest(new TextDocumentIdentifier(currentUri.ToString()), position, answeredDocument);
					},

					synchronizedGeneration
				)
				.ConfigureAwait(false);

			if (!succeeded || response is null)
				return request.FallbackValue;

			return request.ParseResponse(response, answeredDocument);
		}
		finally
		{
			// Release only the lease this request actually acquired, and release it by identity: releasing
			// unconditionally can consume a concurrent request's lease, while a URI-keyed release would miss
			// the record when it is renamed while the request was in flight.
			if (requestLease.IsAcquired)
				await releaseRunner.ReleaseAsync(requestLease, cancellationToken).ConfigureAwait(false);
		}
	}
}
