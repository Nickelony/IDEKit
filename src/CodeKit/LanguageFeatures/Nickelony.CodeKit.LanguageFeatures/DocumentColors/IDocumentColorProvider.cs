namespace Nickelony.CodeKit.LanguageFeatures.DocumentColors;

/// <summary>
/// Lists the pieces of text of a document that stand for a color, so a host can draw the color beside the text.
/// </summary>
/// <remarks>
/// Implementations must be safe to call from any thread and must not touch UI state.
/// Implementations reject a <see langword="null"/> request with <see cref="ArgumentNullException"/>, and the call
/// observes the supplied cancellation token. The ranges of an answer address the text of the request.
/// Members added after 1.0 arrive as default interface members, so a provider that the host wrote keeps compiling.
/// </remarks>
public interface IDocumentColorProvider
{
	/// <summary>Returns the colors of the document.</summary>
	/// <param name="request">The current document.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The colors in the order the provider found them, an empty list
	/// when the document has none, or <see langword="null"/> when the provider has no answer, such as a server
	/// that did not respond, so the colors on show stay.
	/// </returns>
	Task<IReadOnlyList<DocumentColor>?> GetDocumentColorsAsync(DocumentColorRequest request, CancellationToken cancellationToken = default);
}
