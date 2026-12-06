namespace Nickelony.CodeKit.LanguageFeatures.InlineCompletions;

/// <summary>Suggests the text that would follow the caret, which an editor shows as faded text after it.</summary>
/// <remarks>
/// Implementations must be safe to call from any thread and must not touch UI state.
/// Implementations reject a <see langword="null"/> request with <see cref="ArgumentNullException"/>, and the call
/// observes the supplied cancellation token. The offsets of an answer address the text of the request.
/// Members added after 1.0 arrive as default interface members, so a provider that the host wrote keeps compiling.
/// </remarks>
public interface IInlineCompletionProvider
{
	/// <summary>Returns the suggestions for the caret of the request.</summary>
	/// <param name="request">The current document, the caret and the reason for the request.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The suggestions in the order the provider prefers them, an empty list
	/// when it has none, or <see langword="null"/> when the provider has no answer, such as a server
	/// that did not respond.
	/// </returns>
	Task<IReadOnlyList<InlineCompletionItem>?> GetInlineCompletionsAsync(
		InlineCompletionRequest request,
		CancellationToken cancellationToken = default
	);
}
