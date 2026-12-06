namespace Nickelony.CodeKit.LanguageFeatures.InlayHints;

/// <summary>Completes the tooltip of a hint that a provider listed without one.</summary>
/// <remarks>
/// A provider implements this contract beside <see cref="IInlayHintProvider"/> when it lists hints cheaply and computes
/// their details on demand, as a language server does for <c>inlayHint/resolve</c>. The host that shows a tooltip calls
/// it for the one hint the user pointed at, never for every listed hint.
/// Members added after 1.0 arrive as default interface members, so a resolver that the host wrote keeps compiling.
/// </remarks>
public interface IInlayHintResolver
{
	/// <summary>Resolves the supplied hint into one that carries the details the provider computes for it.</summary>
	/// <param name="hint">A hint that this provider listed.</param>
	/// <param name="cancellationToken">A token that can cancel the resolution.</param>
	/// <returns>
	/// The resolved hint, or <paramref name="hint"/> unchanged
	/// when the provider cannot resolve it: the hint is not one of its own, or the resolution failed.
	/// The result is never <see langword="null"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="hint"/> is <see langword="null"/>.</exception>
	Task<InlayHint> ResolveAsync(InlayHint hint, CancellationToken cancellationToken = default);
}
