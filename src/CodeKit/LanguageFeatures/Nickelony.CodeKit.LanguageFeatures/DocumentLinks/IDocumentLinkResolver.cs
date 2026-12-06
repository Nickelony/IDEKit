namespace Nickelony.CodeKit.LanguageFeatures.DocumentLinks;

/// <summary>Resolves the target of a link that a provider listed without one.</summary>
/// <remarks>
/// A provider implements this contract beside <see cref="IDocumentLinkProvider"/> when it lists
/// links cheaply and computes their targets on demand, as a language server does for <c>documentLink/resolve</c>.
/// The host that opens a link calls it for the one link the user chose, never for every listed link,
/// and only when <see cref="DocumentLink.Target"/> is <see langword="null"/>. The host starts the call on the UI thread.
/// An implementation is safe to call from any thread, does not block the caller's thread and does not touch UI state.
/// Members added after 1.0 arrive as default interface members, so a resolver that the host wrote keeps compiling.
/// </remarks>
public interface IDocumentLinkResolver
{
	/// <summary>Resolves the supplied link into one that carries the target the provider computes for it.</summary>
	/// <param name="link">A link that this provider listed.</param>
	/// <param name="cancellationToken">A token that can cancel the resolution.</param>
	/// <returns>
	/// The resolved link, or <paramref name="link"/> unchanged when the provider
	/// cannot resolve it: the link already has a target, is not one of its own, or the resolution failed.
	/// The result is never <see langword="null"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="link"/> is <see langword="null"/>.</exception>
	Task<DocumentLink> ResolveAsync(DocumentLink link, CancellationToken cancellationToken = default);
}
