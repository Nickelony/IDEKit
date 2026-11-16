namespace Nickelony.CodeKit.LanguageFeatures.CodeLenses;

/// <summary>Completes the command of a lens that a provider listed without one.</summary>
/// <remarks>
/// A provider implements this contract beside <see cref="ICodeLensProvider"/> when it lists lenses
/// cheaply and computes their commands on demand, as a language server does for <c>codeLens/resolve</c>. The host calls
/// it for each lens it shows, because a lens without a command has no text.
/// </remarks>
public interface ICodeLensResolver
{
	/// <summary>Resolves the supplied lens into one that carries the command the provider computes for it.</summary>
	/// <param name="lens">A lens that this provider listed.</param>
	/// <param name="cancellationToken">A token that can cancel the resolution.</param>
	/// <returns>
	/// The resolved lens, or <paramref name="lens"/> unchanged when the provider
	/// cannot resolve it: the lens already has a command, is not one of its own, or the resolution failed.
	/// The result is never <see langword="null"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="lens"/> is <see langword="null"/>.</exception>
	Task<CodeLens> ResolveAsync(CodeLens lens, CancellationToken cancellationToken = default);
}
