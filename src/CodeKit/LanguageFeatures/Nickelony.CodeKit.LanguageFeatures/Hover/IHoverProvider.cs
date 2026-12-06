namespace Nickelony.CodeKit.LanguageFeatures.Hover;

/// <summary>Resolves hover content from the current document context.</summary>
/// <remarks>
/// Implementations must be safe to call from any thread: the request is an immutable
/// snapshot and no UI state may be touched. Implementations must reject a <see langword="null"/>
/// request with <see cref="ArgumentNullException"/>, and the call observes the supplied cancellation token.
/// Members added after 1.0 arrive as default interface members, so a provider that the host wrote keeps compiling.
/// </remarks>
public interface IHoverProvider
{
	/// <summary>Returns the hover information for the supplied request.</summary>
	/// <param name="request">The current document and hover-position request.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>The resolved hover information, or <see langword="null"/> when none is available.</returns>
	Task<HoverInformation?> GetHoverAsync(HoverRequest request, CancellationToken cancellationToken = default);
}
