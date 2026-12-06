namespace Nickelony.Toolkit.TreeList;

/// <summary>
/// A source that can name the ancestors of a key, so the controller can reveal an item that is not on screen yet.
/// </summary>
/// <typeparam name="TKey">The type of the key of an item.</typeparam>
/// <remarks>
/// A controller whose source implements this contract expands the ancestors of the items it selects by key,
/// so the item that a creation, a rename or a drop brought in shows even when it sits in a folder that was collapsed
/// or did not exist before.
/// Members added after 1.0 arrive as default interface members, so a source that the host wrote keeps compiling.
/// </remarks>
public interface ITreeListAncestorSource<TKey>
	where TKey : notnull
{
	/// <summary>Returns the keys of the ancestors of an item, from the top of the tree down to its parent.</summary>
	/// <param name="key">The key of the item.</param>
	/// <returns>
	/// The keys of the ancestors; a key that names no row, such as the folders inside a compact row, is ignored.
	/// </returns>
	IReadOnlyList<TKey> GetAncestorKeys(TKey key);
}
