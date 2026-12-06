using Nickelony.CodeKit.LanguageFeatures.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Formatting;

/// <summary>Computes the edits that format a document, without applying them.</summary>
/// <remarks>
/// Implementations must be safe to call from any thread and must not touch UI state.
/// Implementations reject a <see langword="null"/> request with <see cref="ArgumentNullException"/>, and the call
/// observes the supplied cancellation token. A synchronous whole-document text transform that needs no provider round
/// trip implements <c>IDocumentFormatter</c> in <c>Nickelony.CodeKit.Editor</c> instead, and a host adapts one contract
/// to the other. A formatting answer can address only the document of its request, so the three formatting contracts
/// answer the list of edits and no document identifiers.
/// Members added after 1.0 arrive as default interface members, so a provider that the host wrote keeps compiling.
/// </remarks>
public interface IFormattingProvider
{
	/// <summary>Returns the edits that format the requested document.</summary>
	/// <param name="request">The document and formatting options.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The edits to apply, which address the requested document and its text; an empty list when the document needs
	/// no change; or <see langword="null"/> when formatting is unsupported or the provider has no answer.
	/// </returns>
	Task<IReadOnlyList<TextEdit>?> GetFormattingEditsAsync(FormattingRequest request, CancellationToken cancellationToken = default);
}
