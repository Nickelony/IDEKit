namespace Nickelony.CodeKit.LanguageFeatures.Hierarchy;

/// <summary>Answers the call hierarchy of a symbol, one level per request.</summary>
/// <remarks>
/// Implementations must be safe to call from any thread and must not touch UI state.
/// Implementations reject a <see langword="null"/> argument with <see cref="ArgumentNullException"/>, and each call
/// observes the supplied cancellation token. A host prepares the items at a symbol once and expands an item
/// when the user opens it, so a provider never computes more than the level it is asked for.
/// Members added after 1.0 arrive as default interface members, so a provider that the host wrote keeps compiling.
/// </remarks>
public interface ICallHierarchyProvider
{
	/// <summary>Returns the items for the symbol at the requested offset.</summary>
	/// <param name="request">The current document and the symbol offset.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The items in provider order, or an empty list when the offset is on no function.
	/// The result is never <see langword="null"/>: a provider with no answer, such as no server or a rejected or
	/// unsupported request, also answers an empty list.
	/// </returns>
	Task<IReadOnlyList<HierarchyItem>> PrepareCallHierarchyAsync(HierarchyRequest request, CancellationToken cancellationToken = default);

	/// <summary>Returns the callers of an item that this provider prepared or listed.</summary>
	/// <param name="item">The item to list the callers of.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The callers, an empty list when nothing calls the item, or <see langword="null"/> when the provider
	/// has no answer, such as a server that did not respond, so a host can ask again.
	/// </returns>
	Task<IReadOnlyList<HierarchyCall>?> GetIncomingCallsAsync(HierarchyItem item, CancellationToken cancellationToken = default);

	/// <summary>Returns the callees of an item that this provider prepared or listed.</summary>
	/// <param name="item">The item to list the callees of.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The callees, an empty list when the item calls nothing, or <see langword="null"/> when the provider
	/// has no answer, such as a server that did not respond, so a host can ask again.
	/// </returns>
	Task<IReadOnlyList<HierarchyCall>?> GetOutgoingCallsAsync(HierarchyItem item, CancellationToken cancellationToken = default);
}
