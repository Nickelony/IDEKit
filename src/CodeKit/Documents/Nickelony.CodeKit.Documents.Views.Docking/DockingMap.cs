using Nickelony.CodeKit.Documents.Views.Layout;

namespace Nickelony.CodeKit.Documents.Views.Docking;

/// <summary>
/// Pairs the objects of a docking library with the groups, tabs and areas of an editor layout, by reference.
/// </summary>
/// <remarks>
/// <para>
/// A library names its panes, documents and windows by objects, and an object it creates for a drop
/// has an id of its own, so the map never matches by id. A pane pairs with one group, a document with one tab
/// and a window with one floating area, and binding an object again replaces the pair it stood in. The main area
/// has no window object. The synchronizer drops the pairs of a closed tab and of a group or an area that left
/// the layout before each pass.
/// </para>
/// </remarks>
public sealed class DockingMap
{
	private readonly Dictionary<object, EditorGroup> _groups = new(ReferenceEqualityComparer.Instance);
	private readonly Dictionary<object, EditorTab> _tabs = new(ReferenceEqualityComparer.Instance);
	private readonly Dictionary<object, EditorArea> _areas = new(ReferenceEqualityComparer.Instance);

	/// <summary>Finds the library object that stands for a group.</summary>
	/// <param name="group">The group to look up.</param>
	/// <returns>The pane, or <see langword="null"/> while the library has none for the group.</returns>
	public object? KeyOf(EditorGroup group)
	{
		ArgumentNullException.ThrowIfNull(group);
		return FindKey(_groups, group);
	}

	/// <summary>Finds the library object that stands for a tab.</summary>
	/// <param name="tab">The tab to look up.</param>
	/// <returns>The document, or <see langword="null"/> while the library has none for the tab.</returns>
	public object? KeyOf(EditorTab tab)
	{
		ArgumentNullException.ThrowIfNull(tab);
		return FindKey(_tabs, tab);
	}

	/// <summary>Finds the library object that stands for a floating area.</summary>
	/// <param name="area">The area to look up.</param>
	/// <returns>The window, or <see langword="null"/> while the library has none for the area.</returns>
	public object? KeyOf(EditorArea area)
	{
		ArgumentNullException.ThrowIfNull(area);
		return FindKey(_areas, area);
	}

	/// <summary>Finds the group that a library pane stands for.</summary>
	/// <param name="key">The pane.</param>
	/// <returns>The group, or <see langword="null"/> for a pane that no group is bound to.</returns>
	public EditorGroup? GroupOf(object? key) => key is not null && _groups.TryGetValue(key, out EditorGroup? group) ? group : null;

	/// <summary>Finds the tab that a library document stands for.</summary>
	/// <param name="key">The document.</param>
	/// <returns>The tab, or <see langword="null"/> for a document that no tab is bound to.</returns>
	public EditorTab? TabOf(object? key) => key is not null && _tabs.TryGetValue(key, out EditorTab? tab) ? tab : null;

	/// <summary>Finds the floating area that a library window stands for.</summary>
	/// <param name="key">The window.</param>
	/// <returns>The area, or <see langword="null"/> for a window that no area is bound to.</returns>
	public EditorArea? AreaOf(object? key) => key is not null && _areas.TryGetValue(key, out EditorArea? area) ? area : null;

	/// <summary>Pairs a group with a library pane.</summary>
	/// <param name="group">The group.</param>
	/// <param name="key">The pane, which no other group stands for afterward.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="group"/> or <paramref name="key"/> is <see langword="null"/>.
	/// </exception>
	public void Bind(EditorGroup group, object key)
	{
		ArgumentNullException.ThrowIfNull(group);
		ArgumentNullException.ThrowIfNull(key);

		Bind(_groups, group, key);
	}

	/// <summary>Pairs a tab with a library document.</summary>
	/// <param name="tab">The tab.</param>
	/// <param name="key">The document, which no other tab stands for afterward.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="tab"/> or <paramref name="key"/> is <see langword="null"/>.
	/// </exception>
	public void Bind(EditorTab tab, object key)
	{
		ArgumentNullException.ThrowIfNull(tab);
		ArgumentNullException.ThrowIfNull(key);

		Bind(_tabs, tab, key);
	}

	/// <summary>Pairs a floating area with a library window.</summary>
	/// <param name="area">The area.</param>
	/// <param name="key">The window, which no other area stands for afterward.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="area"/> or <paramref name="key"/> is <see langword="null"/>.
	/// </exception>
	public void Bind(EditorArea area, object key)
	{
		ArgumentNullException.ThrowIfNull(area);
		ArgumentNullException.ThrowIfNull(key);

		Bind(_areas, area, key);
	}

	/// <summary>
	/// Drops every pair, which an adapter does when its library replaced the whole arrangement
	/// and so none of the objects it knew is shown.
	/// </summary>
	/// <remarks>
	/// The next reconcile then finds every group and floating area without a library object,
	/// and keeps each at its place in the layout instead of reading the missing object as a close.
	/// </remarks>
	public void Clear()
	{
		_groups.Clear();
		_tabs.Clear();
		_areas.Clear();
	}

	// Drops the pair that a library object stands in, whatever it stands for.
	internal void Release(object? key)
	{
		if (key is null)
			return;

		_ = _groups.Remove(key);
		_ = _tabs.Remove(key);
		_ = _areas.Remove(key);
	}

	// Drops what the layout lost: a closed tab, a group that left, and a floating area that closed.
	internal void Prune(EditorLayout layout)
	{
		HashSet<EditorGroup> groups = [.. layout.Groups];
		HashSet<EditorArea> areas = [.. layout.FloatingAreas];

		foreach (object key in _tabs.Where(static pair => !pair.Value.IsOpen).Select(static pair => pair.Key).ToArray())
			_ = _tabs.Remove(key);

		foreach (object key in _groups.Where(pair => !groups.Contains(pair.Value)).Select(static pair => pair.Key).ToArray())
			_ = _groups.Remove(key);

		foreach (object key in _areas.Where(pair => !areas.Contains(pair.Value)).Select(static pair => pair.Key).ToArray())
			_ = _areas.Remove(key);
	}

	// Drops every pair whose library object is not among the keys that the library shows.
	internal void ReleaseExcept(HashSet<object> shownKeys)
	{
		foreach (object key in _groups.Keys.Concat(_tabs.Keys).Concat(_areas.Keys).Where(key => !shownKeys.Contains(key)).ToArray())
			Release(key);
	}

	private static object? FindKey<TElement>(Dictionary<object, TElement> pairs, TElement element)
		where TElement : class
	{
		foreach ((object key, TElement bound) in pairs)
		{
			if (ReferenceEquals(bound, element))
				return key;
		}

		return null;
	}

	private static void Bind<TElement>(Dictionary<object, TElement> pairs, TElement element, object key)
		where TElement : class
	{
		if (FindKey(pairs, element) is { } previous)
			_ = pairs.Remove(previous);

		pairs[key] = element;
	}
}
