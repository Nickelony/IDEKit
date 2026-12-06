namespace Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;

/// <summary>Finds the occurrences of the symbol at the caret in the current document.</summary>
/// <remarks>
/// Implementations must be safe to call from any thread and must not touch UI state.
/// Implementations reject a <see langword="null"/> request with <see cref="ArgumentNullException"/>, and the call
/// observes the supplied cancellation token. The ranges of an answer address the text of the request.
/// Members added after 1.0 arrive as default interface members, so a provider that the host wrote keeps compiling.
/// </remarks>
public interface IDocumentHighlightProvider
{
	/// <summary>Returns the occurrences of the symbol at the requested offset.</summary>
	/// <param name="request">The current document and the caret offset.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The occurrences in the order the provider found them, or an empty list when the caret rests on no symbol
	/// or the provider has none.
	/// </returns>
	Task<IReadOnlyList<DocumentHighlight>> GetDocumentHighlightsAsync(
		DocumentHighlightRequest request,
		CancellationToken cancellationToken = default
	);
}
