namespace Nickelony.Lsp.Provider;

/// <summary>
/// Sends a document-scoped language-server request through the provider's synchronization,
/// capability gate and fallback policy.
/// </summary>
/// <remarks>
/// Each request-and-response feature builds a <see cref="DocumentRequestDescriptor{TResponse, TResult}"/> and hands
/// it to this pipeline, so a feature reads none of the provider's lifecycle or synchronization state.
/// </remarks>
internal interface IDocumentRequestPipeline
{
	/// <summary>
	/// Synchronizes the document, sends <paramref name="request"/>, and releases the temporary request lease.
	/// </summary>
	/// <typeparam name="TResponse">The response payload type.</typeparam>
	/// <typeparam name="TResult">The parsed result type.</typeparam>
	/// <param name="documentUri">
	/// The URI of the document, which the pipeline ignores unless it is a <c>file</c> URI.
	/// </param>
	/// <param name="documentText">The current document content.</param>
	/// <param name="request">The description of the request to issue.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>The parsed result, or the descriptor's fallback value.</returns>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> is canceled. The temporary request lease is still released
	/// before the exception propagates.
	/// </exception>
	/// <remarks>
	/// The capability gate runs before the document is synchronized,
	/// so an unsupported request is neither synchronized nor temporarily tracked. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ProviderInternals.md#provider-composition">provider composition</see>
	/// section of the internals guide describes the gate, the outcome classification and the caller-supplied delegates.
	/// </remarks>
	Task<TResult> SendAsync<TResponse, TResult>(
		DocumentUri documentUri,
		string documentText,
		DocumentRequestDescriptor<TResponse, TResult> request,
		CancellationToken cancellationToken
	);
}
