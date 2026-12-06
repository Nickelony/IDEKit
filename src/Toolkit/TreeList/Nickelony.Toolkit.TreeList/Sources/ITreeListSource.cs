namespace Nickelony.Toolkit.TreeList;

/// <summary>Supplies the items of a tree list: the roots, the children of an item and the changes of both.</summary>
/// <typeparam name="TItem">The type of the items.</typeparam>
/// <typeparam name="TKey">The type of the key that identifies an item for as long as it exists.</typeparam>
/// <remarks>
/// <para>
/// The host owns the data and the controller never changes it. A flat list is a source whose items have no children.
/// The key of an item must be unique in the whole tree and stable across reloads, because the expand state,
/// the selection and the current row are kept by key.
/// </para>
/// <para>
/// A source raises <see cref="ItemsChanged"/> after its data changed, on any thread, and the controller applies
/// the change on its own thread.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so a source that the host wrote keeps compiling.
/// </para>
/// </remarks>
public interface ITreeListSource<TItem, TKey>
	where TKey : notnull
{
	/// <summary>The comparer of the keys; a file source supplies the path comparison of its volume.</summary>
	IEqualityComparer<TKey> KeyComparer { get; }

	/// <summary>Raised after the items changed.</summary>
	event EventHandler<ItemsChangedEventArgs<TKey>>? ItemsChanged;

	/// <summary>Returns the key of an item.</summary>
	/// <param name="item">The item.</param>
	TKey GetKey(TItem item);

	/// <summary>Returns the items at the top level.</summary>
	IReadOnlyList<TItem> GetRoots();

	/// <summary>
	/// Tells whether an item can have children, so its row shows an expander before the children load.
	/// </summary>
	/// <param name="item">The item.</param>
	bool HasChildren(TItem item);

	/// <summary>Returns the children of an item without waiting, for a source that holds them already.</summary>
	/// <param name="item">The item.</param>
	/// <param name="children">The children when the call returns <see langword="true"/>.</param>
	/// <returns>
	/// <see langword="true"/> when the children are at hand; otherwise, <see langword="false"/> and the controller
	/// awaits <see cref="GetChildrenAsync"/>.
	/// </returns>
	bool TryGetChildren(TItem item, out IReadOnlyList<TItem> children);

	/// <summary>Returns the children of an item, which may take a while.</summary>
	/// <param name="item">The item.</param>
	/// <param name="cancellationToken">A token that can cancel the load.</param>
	ValueTask<IReadOnlyList<TItem>> GetChildrenAsync(TItem item, CancellationToken cancellationToken);
}
