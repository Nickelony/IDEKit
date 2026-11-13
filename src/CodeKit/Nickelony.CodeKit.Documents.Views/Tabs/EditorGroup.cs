using System.Collections.ObjectModel;

namespace Nickelony.CodeKit.Documents.Views.Tabs;

/// <summary>One strip of tabs of an editor area, of which one tab is shown at a time.</summary>
/// <remarks>
/// The pinned tabs come first in <see cref="Tabs"/>. A group that holds a tab always has an <see cref="ActiveTab"/>, and the lists are live views,
/// so a handler that changes the layout while it reads them copies them first.
/// </remarks>
public sealed class EditorGroup : EditorLayoutNode
{
	private readonly List<EditorTab> _tabs = [];
	private readonly List<EditorTab> _recent = [];

	internal EditorGroup(EditorLayout owner)
	{
		Owner = owner;
		Tabs = new ReadOnlyCollection<EditorTab>(_tabs);
		RecentTabs = new ReadOnlyCollection<EditorTab>(_recent);
	}

	/// <summary>The tabs of the group in strip order, the pinned ones first.</summary>
	public IReadOnlyList<EditorTab> Tabs { get; }

	/// <summary>The tabs of the group from the one shown most recently to the one shown least recently, the active tab first.</summary>
	/// <remarks>
	/// A tab that was never shown stands after the ones that were, in the order the group received them.
	/// </remarks>
	public IReadOnlyList<EditorTab> RecentTabs { get; }

	/// <summary>The tab the group shows, or <see langword="null"/> while the group holds none.</summary>
	public EditorTab? ActiveTab { get; internal set; }

	/// <summary>How many tabs at the start of <see cref="Tabs"/> are pinned.</summary>
	public int PinnedCount => _tabs.Count(static tab => tab.IsPinned);

	/// <summary>
	/// Picks a tab by its place in the order of use, which a switch between recent tabs and the choice of the next tab after a close follow.
	/// </summary>
	/// <param name="step">
	/// A positive step counts from the active tab toward the older ones, so 1 is the tab shown before it, and a negative step counts
	/// from the oldest tab, so -1 is the one shown least recently. A step past either end wraps around.
	/// </param>
	/// <returns>The tab, or <see langword="null"/> when the group holds fewer than two tabs.</returns>
	public EditorTab? GetRecentTab(int step)
	{
		if (_recent.Count < 2)
			return null;

		int index = step >= 0 ? step % _recent.Count : _recent.Count + (step % _recent.Count);

		return _recent[index % _recent.Count];
	}

	internal EditorLayout Owner { get; }

	internal List<EditorTab> TabList => _tabs;

	internal List<EditorTab> RecentList => _recent;
}
