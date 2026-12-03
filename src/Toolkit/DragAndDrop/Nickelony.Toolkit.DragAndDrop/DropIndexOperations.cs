namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>Index arithmetic of a reorder inside one collection, done once so no host repeats the fix-up.</summary>
public static class DropIndexOperations
{
	/// <summary>
	/// Returns the index at which to insert the moved items after they were removed from the same collection.
	/// </summary>
	/// <param name="insertIndex">The index in the collection before the removal where the drop lands.</param>
	/// <param name="originIndexes">
	/// The indexes of the moved items in the collection before the removal, in any order.
	/// </param>
	/// <returns>
	/// The insertion index after the removal: <paramref name="insertIndex"/> less the number of moved items before it.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="originIndexes"/> is <see langword="null"/>.</exception>
	public static int GetInsertionIndex(int insertIndex, IEnumerable<int> originIndexes)
	{
		ArgumentNullException.ThrowIfNull(originIndexes);
		return insertIndex - originIndexes.Count(index => index < insertIndex);
	}

	/// <summary>
	/// Tells whether a reorder leaves the collection as it is: the moved items are adjacent and the drop lands
	/// inside or next to them.
	/// </summary>
	/// <param name="insertIndex">The index in the collection before the removal where the drop lands.</param>
	/// <param name="originIndexes">
	/// The indexes of the moved items in the collection before the removal, in any order.
	/// </param>
	/// <returns><see langword="true"/> when no item changes its place; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="originIndexes"/> is <see langword="null"/>.</exception>
	public static bool IsNoOp(int insertIndex, IEnumerable<int> originIndexes)
	{
		ArgumentNullException.ThrowIfNull(originIndexes);

		int[] sorted = [.. originIndexes.Order()];

		if (sorted.Length == 0)
			return true;

		bool adjacent = sorted[^1] - sorted[0] == sorted.Length - 1;
		return adjacent && insertIndex >= sorted[0] && insertIndex <= sorted[^1] + 1;
	}
}
