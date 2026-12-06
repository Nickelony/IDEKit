namespace Nickelony.CodeKit.Editor.FindReplace;

/// <summary>The recent texts of a find box or a replace box, newest first, bounded to a count.</summary>
/// <remarks>
/// <list type="bullet">
/// <item><description>A text that is already held moves to the front instead of being held twice; the comparison is ordinal.</description></item>
/// <item><description>A blank text is never held.</description></item>
/// <item><description>The oldest texts drop out when the count passes <see cref="MaxItems"/>.</description></item>
/// <item>
/// <description>
/// A host shares one history among its bars and keeps it: it fills the history with <see cref="Restore"/> and saves
/// <see cref="Items"/> when <see cref="Changed"/> is raised.
/// </description>
/// </item>
/// <item>
/// <description>
/// The type is not thread-safe. <see cref="Changed"/> is raised synchronously on the thread that called <see cref="Add"/>,
/// <see cref="Restore"/> or <see cref="Clear"/>, so a history that several bars share is used on one thread.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class FindHistory
{
	private readonly List<string> _items = [];

	/// <summary>Creates an empty history that holds <see cref="DefaultMaxItems"/> texts.</summary>
	public FindHistory()
		: this(DefaultMaxItems) { }

	/// <summary>Creates an empty history.</summary>
	/// <param name="maxItems">The most texts that the history holds.</param>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="maxItems"/> is less than one.</exception>
	public FindHistory(int maxItems)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(maxItems, 1);

		MaxItems = maxItems;
	}

	/// <summary>The number of texts that a history holds unless its creator chose another count.</summary>
	public static int DefaultMaxItems { get; } = 20;

	/// <summary>Raised after the held texts changed.</summary>
	/// <remarks>
	/// The event is raised synchronously on the thread that called <see cref="Add"/>, <see cref="Restore"/> or
	/// <see cref="Clear"/>.
	/// </remarks>
	public event EventHandler? Changed;

	/// <summary>The most texts that the history holds.</summary>
	public int MaxItems { get; }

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

		if (_items.Count > MaxItems)
			_items.RemoveRange(MaxItems, _items.Count - MaxItems);

		Changed?.Invoke(this, EventArgs.Empty);

		return true;
	}

	/// <summary>Replaces the held texts, for a host that restores what it saved.</summary>
	/// <param name="items">The texts, newest first; blank and repeated texts and the texts past MaxItems are left out.</param>
	/// <exception cref="ArgumentNullException"><paramref name="items"/> is <see langword="null"/>.</exception>
	/// <remarks><see cref="Changed"/> is raised when the held texts differ from the ones before.</remarks>
	public void Restore(IEnumerable<string> items)
	{
		ArgumentNullException.ThrowIfNull(items);

		List<string> restored = [.. items.Where(static item => !string.IsNullOrWhiteSpace(item)).Distinct(StringComparer.Ordinal).Take(MaxItems)];

		if (restored.SequenceEqual(_items, StringComparer.Ordinal))
			return;

		_items.Clear();
		_items.AddRange(restored);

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
