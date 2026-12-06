namespace Nickelony.CodeKit.LanguageFeatures.InlineValues;

/// <summary>Lists the values that a stopped debugger holds for the source of a range of the current document.</summary>
/// <remarks>
/// Implementations must be safe to call from any thread and must not touch UI state.
/// Implementations reject a <see langword="null"/> request with <see cref="ArgumentNullException"/>, and the call
/// observes the supplied cancellation token. The offsets of an answer address the text of the request.
/// Members added after 1.0 arrive as default interface members, so a provider that the host wrote keeps compiling.
/// </remarks>
public interface IInlineValueProvider
{
	/// <summary>Returns the values of the requested range.</summary>
	/// <param name="request">The current document, the range to list, and the stopped debugger.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The values in the order the provider found them, an empty list
	/// when the range has none, or <see langword="null"/> when the provider has no answer, such as a server
	/// that did not respond, so the values on show stay.
	/// </returns>
	Task<IReadOnlyList<InlineValue>?> GetInlineValuesAsync(InlineValueRequest request, CancellationToken cancellationToken = default);
}
