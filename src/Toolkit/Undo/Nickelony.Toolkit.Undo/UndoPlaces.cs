namespace Nickelony.Toolkit.Undo;

/// <summary>Names what a step changes, so a history can tell which steps depend on each other.</summary>
/// <remarks>
/// <para>
/// A place is a path of names, such as <c>rooms/3/geometry</c>, and it covers everything below it, so a change of
/// <c>rooms/3</c> overlaps every change in room 3. Two steps whose places do not overlap can be undone in either order.
/// </para>
/// <para>
/// The places are a promise: the undo, the redo and the checks of an entry read and write only what its places name. An
/// entry that names nothing changes <see cref="Everything"/>, which is safe and makes it depend on every other step.
/// </para>
/// <para>
/// A change that only uses a thing names a place of its own below it, such as <c>textures/grass/used-by/room3</c>, and
/// whoever changes or removes the thing names <c>textures/grass</c>. The thing then stays while a step uses it, and two that
/// use it do not wait for each other.
/// </para>
/// <para>
/// A place names an identity and not a position. An undo that also writes a position, such as an index in a list or a slot
/// that another object can take, names the list or the slot as well.
/// </para>
/// <para>
/// The names compare as ordinal strings, so a host whose names ignore case folds them before it names a place.
/// </para>
/// </remarks>
public sealed class UndoPlaces
{
	private const char Separator = '/';

	private static readonly Comparer<string> s_order = Comparer<string>.Create(Compare);

	// In the order of the comparer below, which puts every path right behind the path that covers it, and without a path that another one covers.
	private readonly string[] _paths;

	private UndoPlaces(string[] paths)
	{
		_paths = paths;
		Paths = Array.AsReadOnly(paths);
	}

	/// <summary>The places of a change that can touch anything, which overlap all others.</summary>
	public static UndoPlaces Everything { get; } = new([]);

	/// <summary>Whether the places are <see cref="Everything"/>.</summary>
	public bool IsEverything => _paths.Length == 0;

	/// <summary>
	/// The paths, each without the ones that another path covers; empty for <see cref="Everything"/>.
	/// </summary>
	public IReadOnlyList<string> Paths { get; }

	/// <summary>Creates the places of a change that touches some paths and what is below them.</summary>
	/// <param name="paths">The paths, whose names a slash separates, such as <c>rooms/3/geometry</c>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="paths"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="paths"/> is empty, or a path is <see langword="null"/>, empty or whitespace-only, or has an empty
	/// name between, before or behind its slashes.
	/// </exception>
	public static UndoPlaces Of(params string[] paths)
	{
		ArgumentNullException.ThrowIfNull(paths);

		if (paths.Length == 0)
			throw new ArgumentException("A change with no place would depend on nothing. Everything names all places.", nameof(paths));

		foreach (string path in paths)
		{
			if (string.IsNullOrWhiteSpace(path) || path.Split(Separator).Any(string.IsNullOrEmpty))
				throw new ArgumentException($"'{path}' is no path of names that a slash separates.", nameof(paths));
		}

		return Normalize(paths);
	}

	/// <summary>Returns the paths with a comma between them, or <c>Everything</c>.</summary>
	public override string ToString() => IsEverything ? nameof(Everything) : string.Join(", ", _paths);

	/// <summary>Creates the places that one or more changes touch together.</summary>
	internal static UndoPlaces Union(IReadOnlyList<UndoPlaces> places)
	{
		if (places.Count == 1)
			return places[0];

		return places.Any(one => one.IsEverything) ? Everything : Normalize(places.SelectMany(one => one._paths));
	}

	/// <summary>Whether a place of one covers a place of the other.</summary>
	internal bool Overlaps(UndoPlaces other)
	{
		if (IsEverything || other.IsEverything)
			return true;

		int mine = 0;
		int theirs = 0;

		// Both sides are sorted and what a path covers follows it, so the smaller of two paths that do not cover each other meets nothing later.
		while (mine < _paths.Length && theirs < other._paths.Length)
		{
			string left = _paths[mine];
			string right = other._paths[theirs];

			if (Covers(left, right) || Covers(right, left))
				return true;

			if (Compare(left, right) < 0)
				mine++;
			else
				theirs++;
		}

		return false;
	}

	/// <summary>Whether these places hold all of the others.</summary>
	internal bool Covers(UndoPlaces other) =>
		IsEverything || (!other.IsEverything && other._paths.All(path => _paths.Any(mine => Covers(mine, path))));

	private static UndoPlaces Normalize(IEnumerable<string> paths)
	{
		List<string> kept = [];

		foreach (string path in paths.Order(s_order))
		{
			if (kept.Count == 0 || !Covers(kept[^1], path))
				kept.Add(path);
		}

		return new UndoPlaces([.. kept]);
	}

	private static bool Covers(string path, string other) =>
		other.StartsWith(path, StringComparison.Ordinal) && (other.Length == path.Length || other[path.Length] == Separator);

	/// <summary>
	/// Compares two paths as ordinal strings in which the slash comes before every other character, so nothing sorts
	/// between a path and what it covers.
	/// </summary>
	private static int Compare(string? left, string? right)
	{
		ReadOnlySpan<char> first = left;
		ReadOnlySpan<char> second = right;

		int common = first.CommonPrefixLength(second);

		if (common == first.Length || common == second.Length)
			return first.Length.CompareTo(second.Length);

		return Rank(first[common]).CompareTo(Rank(second[common]));
	}

	private static int Rank(char character) => character == Separator ? -1 : character;
}
