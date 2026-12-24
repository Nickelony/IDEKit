namespace Nickelony.Toolkit.Undo;

/// <summary>
/// The places that the changes of a step touched in one history, each with its first and its last change, so a rule finds
/// what overlaps a change without a walk over a step that can hold thousands.
/// </summary>
internal sealed class UndoPlaceIndex
{
	private readonly UndoStepList _list;

	// In the order of the paths, which puts everything that a path covers right behind it.
	private readonly (string Path, long First, long Last)[] _touched;

	/// <param name="list">The history.</param>
	/// <param name="changes">The changes of the step in this history.</param>
	internal UndoPlaceIndex(UndoStepList list, IEnumerable<UndoChange> changes)
	{
		_list = list;

		_touched =
		[
			.. changes
				.SelectMany(change => change.Places.PathsOrRoot.Select(path => (Path: path, change.First, change.Last)))
				.GroupBy(touched => touched.Path)
				.Select(same => (same.Key, same.Min(touched => touched.First), same.Max(touched => touched.Last)))
				.OrderBy(touched => touched.Key, UndoPlaces.Order),
		];
	}

	/// <summary>Whether a change at one of the places came before a number.</summary>
	internal bool HasBefore(UndoPlaces places, long number) => places.PathsOrRoot.Any(path => Overlaps(path, number, isAfter: false));

	/// <summary>Whether a change at one of the places came after a number.</summary>
	internal bool HasAfter(UndoPlaces places, long number) => places.PathsOrRoot.Any(path => Overlaps(path, number, isAfter: true));

	/// <summary>Whether a change came later than one of another step at an overlapping place.</summary>
	internal bool LiesOver(UndoPlaceIndex other) => _touched.Length <= other._touched.Length
		? _touched.Any(mine => other.Overlaps(mine.Path, mine.Last, isAfter: false))
		: other._touched.Any(theirs => Overlaps(theirs.Path, theirs.First, isAfter: true));

	/// <summary>
	/// Whether a place that the path covers, or one that covers the path, has a change before or after a number.
	/// </summary>
	private bool Overlaps(string path, long number, bool isAfter)
	{
		if (path.Length > 0 && IsHit(Find(string.Empty)))
			return true;

		for (int end = path.IndexOf(UndoPlaces.Separator); end >= 0; end = path.IndexOf(UndoPlaces.Separator, end + 1))
		{
			if (IsHit(Find(path.AsSpan(0, end))))
				return true;
		}

		int index = Find(path);

		for (index = index < 0 ? ~index : index; index < _touched.Length && UndoPlaces.Covers(path, _touched[index].Path); index++)
		{
			if (IsHit(index))
				return true;
		}

		return false;

		bool IsHit(int index)
		{
			_list.Questions++;
			return index >= 0 && (isAfter ? _touched[index].Last > number : _touched[index].First < number);
		}
	}

	/// <summary>Finds a path, or the complement of the index at which it would be.</summary>
	private int Find(ReadOnlySpan<char> path)
	{
		int low = 0;
		int high = _touched.Length - 1;

		while (low <= high)
		{
			int middle = low + ((high - low) / 2);
			int order = UndoPlaces.Compare(_touched[middle].Path, path);

			if (order == 0)
				return middle;

			if (order < 0)
				low = middle + 1;
			else
				high = middle - 1;
		}

		return ~low;
	}
}
