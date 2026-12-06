namespace Nickelony.CodeKit.LanguageFeatures.CodeLenses;

/// <summary>Completes the text and the command of a lens that a provider listed without text.</summary>
/// <remarks>
/// A provider implements this contract beside <see cref="ICodeLensProvider"/> when it lists lenses
/// cheaply and computes their text and commands on demand, as a language server does for <c>codeLens/resolve</c>.
/// The host calls it for each lens it shows whose <see cref="CodeLens.Title"/> is <see langword="null"/>, because a lens
/// without a title has no text to show. A lens that has a title comes back unchanged.
/// </remarks>
public interface ICodeLensResolver
{
	/// <summary>Resolves the supplied lens into one that carries the title and the command the provider computes for it.</summary>
	/// <param name="lens">A lens that this provider listed.</param>
	/// <param name="cancellationToken">A token that can cancel the resolution.</param>
	/// <returns>
	/// The resolved lens, or <paramref name="lens"/> unchanged when the provider
	/// cannot resolve it: the lens already has a title, is not one of its own, or the resolution failed.
	/// The result is never <see langword="null"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="lens"/> is <see langword="null"/>.</exception>
	Task<CodeLens> ResolveAsync(CodeLens lens, CancellationToken cancellationToken = default);
}
