namespace Nickelony.CodeKit.LanguageFeatures.LinkedEditing;

/// <summary>Finds the ranges of the current document that change together with the range at the caret.</summary>
/// <remarks>
/// Implementations must be safe to call from any thread and must not touch UI state.
/// Implementations reject a <see langword="null"/> request with <see cref="ArgumentNullException"/>, and the call
/// observes the supplied cancellation token. The ranges of an answer address the text of the request.
/// </remarks>
public interface ILinkedEditingRangeProvider
{
	/// <summary>Returns the ranges that change together with the one at the requested offset.</summary>
	/// <param name="request">The current document and the caret offset.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The ranges, or <see langword="null"/> when the caret rests in no range that links, or the provider
	/// has no answer.
	/// </returns>
	Task<LinkedEditingRanges?> GetLinkedEditingRangesAsync(LinkedEditingRangeRequest request, CancellationToken cancellationToken = default);
}
