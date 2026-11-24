namespace Nickelony.CodeKit.Editor.FindReplace;

/// <summary>The recent texts of a find box or a replace box, newest first, bounded to a count.</summary>
/// <remarks>
/// <list type="bullet">
/// <item><description>A text that is already held moves to the front instead of being held twice; the comparison is ordinal.</description></item>
/// <item><description>A blank text is never held.</description></item>
/// <item><description>The oldest texts drop out when the count passes <see cref="Capacity"/>.</description></item>
/// <item>
/// <description>
/// A host shares one history among its bars and keeps it: it fills the history with <see cref="Load"/> and saves
/// <see cref="Items"/> when <see cref="Changed"/> is raised.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class FindHistory
{
	private readonly List<string> _items = [];

	/// <summary>Creates an empty history that holds <see cref="DefaultCapacity"/> texts.</summary>
	public FindHistory()
		: this(DefaultCapacity) { }

	/// <summary>Creates an empty history.</summary>
	/// <param name="capacity">The most texts that the history holds.</param>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> is less than one.</exception>
	public FindHistory(int capacity)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);

		Capacity = capacity;
	}

	/// <summary>The number of texts that a history holds unless its creator chose another count.</summary>
	public static int DefaultCapacity { get; } = 20;

	/// <summary>Raised after the held texts changed.</summary>
	public event EventHandler? Changed;

	/// <summary>The most texts that the history holds.</summary>
	public int Capacity { get; }

	/// <summary>The held texts, newest first.</summary>
	public IReadOnlyList<string> Items => _items;

	/// <summary>Holds a text as the newest one.</summary>
	/// <param name="text">The text; a blank text is ignored.</param>
	/// <returns><see langword="true"/> when the held texts changed; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	public bool Add(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		if (string.IsNullOrWhiteSpace(text) || (_items.Count > 0 && string.Equals(_items[0], text, StringComparison.Ordinal)))
			return false;

		_items.Remove(text);
		_items.Insert(0, text);

		if (_items.Count > Capacity)
			_items.RemoveRange(Capacity, _items.Count - Capacity);

		Changed?.Invoke(this, EventArgs.Empty);

		return true;
	}

	/// <summary>Replaces the held texts, for a host that restores what it saved.</summary>
	/// <param name="items">The texts, newest first; blank and repeated texts and the texts past the capacity are left out.</param>
	/// <exception cref="ArgumentNullException"><paramref name="items"/> is <see langword="null"/>.</exception>
	/// <remarks><see cref="Changed"/> is raised when the held texts differ from the ones before.</remarks>
	public void Load(IEnumerable<string> items)
	{
		ArgumentNullException.ThrowIfNull(items);

		List<string> loaded = [.. items.Where(static item => !string.IsNullOrWhiteSpace(item)).Distinct(StringComparer.Ordinal).Take(Capacity)];

		if (loaded.SequenceEqual(_items, StringComparer.Ordinal))
			return;

		_items.Clear();
		_items.AddRange(loaded);

		Changed?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>Forgets every text.</summary>
	public void Clear()
	{
		if (_items.Count == 0)
			return;

		_items.Clear();

		Changed?.Invoke(this, EventArgs.Empty);
	}
}
