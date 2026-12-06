namespace Nickelony.CodeKit.LanguageFeatures.CodeLenses;

/// <summary>Lists the lines of text that the current document shows above its declarations.</summary>
/// <remarks>
/// Implementations must be safe to call from any thread and must not touch UI state.
/// Implementations reject a <see langword="null"/> request with <see cref="ArgumentNullException"/>, and the call
/// observes the supplied cancellation token. The ranges of an answer address the text of the request.
/// Members added after 1.0 arrive as default interface members, so a provider that the host wrote keeps compiling.
/// </remarks>
public interface ICodeLensProvider
{
	/// <summary>Returns the lenses of the requested document.</summary>
	/// <param name="request">The current document.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The lenses in the order the provider found them, an empty list
	/// when the document has none, or <see langword="null"/> when the provider has no answer, such as a server
	/// that did not respond, so the lenses on show stay.
	/// </returns>
	Task<IReadOnlyList<CodeLens>?> GetCodeLensesAsync(CodeLensRequest request, CancellationToken cancellationToken = default);
}
