namespace Nickelony.Lsp.Provider;

/// <summary>
/// Sends the server-specific requests about a document that a language package defines, through the provider that
/// serves the document.
/// </summary>
/// <remarks>
/// <para>
/// <c>LanguageServerFeatureProvider</c> implements the interface, so a language package that sends an extension
/// request takes the interface in its constructor and a test hands it a fake, instead of holding the sealed class.
/// The interface lives in this package, not in <c>Nickelony.Lsp.Provider.Abstractions</c>, because
/// <see cref="DocumentRequest{TResult}"/> carries the types of the client.
/// </para>
/// <para>
/// Members added after 1.0 arrive only as default interface members, so an implementation keeps compiling.
/// </para>
/// </remarks>
public interface IDocumentRequestTarget
{
	/// <summary>
	/// Sends a server-specific request about a document, such as an extension that the language server defines.
	/// </summary>
	/// <typeparam name="TResult">The type of the parsed answer.</typeparam>
	/// <param name="request">
	/// The method, the document and the delegates that build the parameters and parse the answer.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The answer that <see cref="DocumentRequest{TResult}.ParseResponse"/> parsed, or its fallback value.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is canceled.</exception>
	/// <remarks>
	/// The request takes the path of the built-in requests: it starts a stopped server, synchronizes the document
	/// before it sends, waits its turn on the document's lane and runs under the request timeout
	/// and the restart policy. A document whose scheme the profile does not serve returns the fallback value.
	/// </remarks>
	Task<TResult> SendDocumentRequestAsync<TResult>(DocumentRequest<TResult> request, CancellationToken cancellationToken = default);
}
