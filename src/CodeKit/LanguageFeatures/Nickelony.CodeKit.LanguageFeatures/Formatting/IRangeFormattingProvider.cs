using Nickelony.CodeKit.LanguageFeatures.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Formatting;

/// <summary>Computes the edits that format a range of a document, without applying them.</summary>
/// <remarks>
/// The rules of <see cref="IFormattingProvider"/> apply: an implementation is safe to call from any thread,
/// touches no UI state, rejects a <see langword="null"/> request with <see cref="ArgumentNullException"/> and observes
/// the cancellation token.
/// Members added after 1.0 arrive as default interface members, so a provider that the host wrote keeps compiling.
/// </remarks>
public interface IRangeFormattingProvider
{
	/// <summary>Returns the edits that format the requested range.</summary>
	/// <param name="request">The document, the range and the formatting options.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The edits to apply, which address the requested document and its text; an empty list when the range needs
	/// no change; or <see langword="null"/> when range formatting is unsupported or the provider has no answer.
	/// </returns>
	Task<IReadOnlyList<TextEdit>?> GetRangeFormattingEditsAsync(RangeFormattingRequest request, CancellationToken cancellationToken = default);
}
