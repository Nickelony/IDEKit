namespace Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;

/// <summary>Provides the document symbols (outline entries) for a document.</summary>
/// <remarks>
/// Implementations must be safe to call from any thread:
/// the request is an immutable snapshot and no UI state may be touched. The request carries the complete document text,
/// and the call observes the supplied cancellation token. A <see langword="null"/> request is rejected
/// with <see cref="ArgumentNullException"/>.
/// Members added after 1.0 arrive as default interface members, so a provider that the host wrote keeps compiling.
/// </remarks>
public interface IDocumentSymbolProvider
{
	/// <summary>Returns the document symbols for the supplied request.</summary>
	/// <param name="request">The document-symbol request.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The document symbols in provider order, an empty list when the document has no symbols, or
	/// <see langword="null"/> when the provider has no answer (no server, the capability missing, a rejected, failed or
	/// timed-out request), so a host keeps the symbols it shows.
	/// </returns>
	Task<IReadOnlyList<DocumentSymbol>?> GetDocumentSymbolsAsync(DocumentSymbolRequest request, CancellationToken cancellationToken = default);
}
