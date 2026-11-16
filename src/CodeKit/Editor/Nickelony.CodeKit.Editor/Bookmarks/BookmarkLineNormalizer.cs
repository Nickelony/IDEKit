namespace Nickelony.CodeKit.Editor.Bookmarks;

/// <summary>
/// Reduces the line numbers of a bookmark set to the form that a store persists: distinct, ascending,
/// each at or above one.
/// </summary>
internal static class BookmarkLineNormalizer
{
	/// <summary>Normalizes the one-based line numbers of a set.</summary>
	/// <param name="lineNumbers">The line numbers to normalize; the enumeration is read once.</param>
	/// <returns>
	/// The distinct line numbers at or above one in ascending order,
	/// which is empty for an empty input. A non-empty input that holds no number at or above one is a caller bug,
	/// and the result is <see langword="null"/>, so a store neither deletes nor overwrites what it holds.
	/// </returns>
	internal static int[]? Normalize(IEnumerable<int> lineNumbers)
	{
		var distinctLines = new SortedSet<int>();
		bool hasInput = false;

		foreach (int lineNumber in lineNumbers)
		{
			hasInput = true;

			if (lineNumber >= 1)
				distinctLines.Add(lineNumber);
		}

		return distinctLines.Count == 0 && hasInput ? null : [.. distinctLines];
	}
}
