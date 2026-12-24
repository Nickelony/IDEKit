namespace Nickelony.Toolkit.Undo;

/// <summary>
/// The places that a change in progress holds in one history. It grows with every record of a group, and every call of others
/// asks it, so neither walks over the thousands of places that a long group holds.
/// </summary>
internal sealed class UndoPlaceSet
{
	private readonly HashSet<string> _paths = [];

	// The paths with every path that covers one of them, up to the empty one, which stands for everything.
	private readonly HashSet<string> _covers = [];

	internal void Add(UndoPlaces places)
	{
		foreach (string path in places.PathsOrRoot)
		{
			if (_paths.Add(path))
				_covers.UnionWith(ListCovers(path));
		}
	}

	/// <summary>Whether one of the places covers a place of the set or lies below one.</summary>
	internal bool Overlaps(UndoPlaces places) =>
		places.PathsOrRoot.Any(path => _covers.Contains(path) || ListCovers(path).Any(_paths.Contains));

	/// <summary>Lists a path and every path that covers it.</summary>
	private static IEnumerable<string> ListCovers(string path)
	{
		yield return path;

		for (int end = path.LastIndexOf(UndoPlaces.Separator); end > 0; end = path.LastIndexOf(UndoPlaces.Separator, end - 1))
			yield return path[..end];

		if (path.Length > 0)
			yield return string.Empty;
	}
}
