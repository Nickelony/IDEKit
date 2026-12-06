namespace Nickelony.CodeKit.LanguageFeatures.Hierarchy;

/// <summary>Answers the type hierarchy of a symbol, one level per request.</summary>
/// <remarks>
/// Implementations must be safe to call from any thread and must not touch UI state.
/// Implementations reject a <see langword="null"/> argument with <see cref="ArgumentNullException"/>, and each call
/// observes the supplied cancellation token. A host prepares the items at a symbol once and expands an item
/// when the user opens it, so a provider never computes more than the level it is asked for.
/// Members added after 1.0 arrive as default interface members, so a provider that the host wrote keeps compiling.
/// </remarks>
public interface ITypeHierarchyProvider
{
	/// <summary>Returns the items for the type at the requested offset.</summary>
	/// <param name="request">The current document and the symbol offset.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The items in provider order, or an empty list when the offset is on no type.
	/// The result is never <see langword="null"/>: a provider with no answer, such as no server or a rejected or
	/// unsupported request, also answers an empty list.
	/// </returns>
	Task<IReadOnlyList<HierarchyItem>> PrepareTypeHierarchyAsync(HierarchyRequest request, CancellationToken cancellationToken = default);

	/// <summary>Returns the types that an item extends or implements, that this provider prepared or listed.</summary>
	/// <param name="item">The item to list the supertypes of.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The supertypes, an empty list when the item has none, or <see langword="null"/> when the provider has no answer,
	/// such as a server that did not respond, so a host can ask again.
	/// </returns>
	Task<IReadOnlyList<HierarchyItem>?> GetSupertypesAsync(HierarchyItem item, CancellationToken cancellationToken = default);

	/// <summary>Returns the types that extend or implement an item that this provider prepared or listed.</summary>
	/// <param name="item">The item to list the subtypes of.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The subtypes, an empty list when the item has none, or <see langword="null"/> when the provider has no answer,
	/// such as a server that did not respond, so a host can ask again.
	/// </returns>
	Task<IReadOnlyList<HierarchyItem>?> GetSubtypesAsync(HierarchyItem item, CancellationToken cancellationToken = default);
}
