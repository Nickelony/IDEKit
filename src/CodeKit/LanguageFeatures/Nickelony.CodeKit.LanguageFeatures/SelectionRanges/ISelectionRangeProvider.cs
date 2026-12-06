using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.SelectionRanges;

/// <summary>Finds the chain of syntax ranges that enclose an offset of the current document.</summary>
/// <remarks>
/// Implementations must be safe to call from any thread and must not touch UI state.
/// Implementations reject a <see langword="null"/> request with <see cref="ArgumentNullException"/>, and the call
/// observes the supplied cancellation token. The ranges of an answer address the text of the request.
/// Members added after 1.0 arrive as default interface members, so a provider that the host wrote keeps compiling.
/// </remarks>
public interface ISelectionRangeProvider
{
	/// <summary>Returns the ranges that enclose the requested offset, from the innermost outward.</summary>
	/// <param name="request">The current document and the offset.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The chain, in which each range holds the one before it, or an empty list when the provider has no range
	/// for the offset. A provider with no answer, such as no server or a rejected or unsupported request, also answers
	/// an empty list.
	/// </returns>
	Task<IReadOnlyList<TextRange>> GetSelectionRangesAsync(SelectionRangeRequest request, CancellationToken cancellationToken = default);
}
