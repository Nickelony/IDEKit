namespace Nickelony.CodeKit.LanguageFeatures.DocumentColors;

/// <summary>Lists the ways to write a color in place of the text that stands for it.</summary>
/// <remarks>
/// A provider implements this contract beside <see cref="IDocumentColorProvider"/>
/// when it can write a color back, as a language server does for <c>textDocument/colorPresentation</c>,
/// or a host passes it separately as <c>DocumentColorControllerOptions.PresentationProvider</c>.
/// A host calls it when the user picks a color or chooses to rewrite one, never for every listed color.
/// Implementations must be safe to call from any thread and must not touch UI state, reject a <see langword="null"/>
/// request with <see cref="ArgumentNullException"/>, and observe the supplied cancellation token.
/// The edits of an answer address the text of the request.
/// Members added after 1.0 arrive as default interface members, so a provider that the host wrote keeps compiling.
/// </remarks>
public interface IColorPresentationProvider
{
	/// <summary>Returns the presentations of the requested color.</summary>
	/// <param name="request">
	/// The current document, the range of the text that stands for the color and the color to write.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The presentations in the order the provider prefers, or an empty list when the provider can write the color
	/// no way.
	/// </returns>
	Task<IReadOnlyList<ColorPresentation>> GetColorPresentationsAsync(
		ColorPresentationRequest request,
		CancellationToken cancellationToken = default
	);
}
