namespace Nickelony.CodeKit.LanguageFeatures.CodeLenses;

/// <summary>Completes the text and the command of a lens that a provider listed without text.</summary>
/// <remarks>
/// A provider implements this contract beside <see cref="ICodeLensProvider"/> when it lists lenses
/// cheaply and computes their text and commands on demand, as a language server does for <c>codeLens/resolve</c>.
/// The host calls it for each lens it shows whose <see cref="CodeLens.Title"/> is <see langword="null"/>, because a lens
/// without a title has no text to show. A lens that has a title comes back unchanged.
/// An implementation is called from several threads at once: the controller of a text area resolves different lenses
/// on thread-pool threads, up to <c>CodeLensControllerOptions.MaxConcurrentResolves</c> at a time, and resolves the
/// lens that the user runs from the UI thread. It is safe to call from any thread, does not block the caller's thread
/// and does not touch UI state, as <see cref="ICodeLensProvider"/> requires.
/// Members added after 1.0 arrive as default interface members, so a resolver that the host wrote keeps compiling.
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
