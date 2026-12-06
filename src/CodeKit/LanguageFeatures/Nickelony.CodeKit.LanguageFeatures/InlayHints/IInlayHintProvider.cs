namespace Nickelony.CodeKit.LanguageFeatures.InlayHints;

/// <summary>Lists the labels that a range of the current document shows between its characters.</summary>
/// <remarks>
/// Implementations must be safe to call from any thread and must not touch UI state.
/// Implementations reject a <see langword="null"/> request with <see cref="ArgumentNullException"/>, and the call
/// observes the supplied cancellation token. The offsets of an answer address the text of the request.
/// Members added after 1.0 arrive as default interface members, so a provider that the host wrote keeps compiling.
/// </remarks>
public interface IInlayHintProvider
{
	/// <summary>Returns the hints of the requested range.</summary>
	/// <param name="request">The current document and the range to list.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The hints in the order the provider found them, an empty list
	/// when the range has none, or <see langword="null"/> when the provider has no answer, such as a server
	/// that did not respond, so the hints on show stay.
	/// </returns>
	Task<IReadOnlyList<InlayHint>?> GetInlayHintsAsync(InlayHintRequest request, CancellationToken cancellationToken = default);
}
