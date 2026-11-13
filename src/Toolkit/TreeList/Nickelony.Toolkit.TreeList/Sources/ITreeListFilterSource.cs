namespace Nickelony.Toolkit.TreeList;

/// <summary>
/// A source that finds the items matching a filter text across the whole tree, so the filter reaches folders that no row has opened.
/// </summary>
/// <typeparam name="TKey">The type of the key of an item.</typeparam>
/// <remarks>
/// <para>
/// A controller whose source implements this contract searches it each time the filter text changes, then loads the children of every ancestor
/// of a match without expanding it, and the rows of the matches appear as the loads finish. The expand state is untouched, so clearing the filter
/// shows the tree as it was. The filter keeps the rows whose label contains the text, as it does for any source, so the search needs to find
/// only the items that the controller has not loaded.
/// </para>
/// <para>
/// The search starts on the thread of the controller, so a source does its work on another thread.
/// </para>
/// </remarks>
public interface ITreeListFilterSource<TKey>
	where TKey : notnull
{
	/// <summary>Finds the items whose label contains a text, ignoring case.</summary>
	/// <param name="text">The filter text, which is not empty.</param>
	/// <param name="cancellationToken">A token that can cancel the search.</param>
	/// <returns>
	/// The matches; a source that limits how many it returns, because each match loads the folders above it, returns the best ones first.
	/// </returns>
	ValueTask<IReadOnlyList<TreeListFilterMatch<TKey>>> FindMatchesAsync(string text, CancellationToken cancellationToken);
}
