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

	internal EditorGroup(EditorLayout owner, string id, EditorArea area)
	{
		Owner = owner;
		Id = id;
		Area = area;
		IsLive = true;
		Tabs = new ReadOnlyCollection<EditorTab>(_tabs);
		RecentTabs = new ReadOnlyCollection<EditorTab>(_recent);
	}

	/// <summary>The name of the group within its layout, which a restore keeps and which no other group of the layout has.</summary>
	/// <remarks>
	/// The layout assigns an opaque text when it creates the group, so a host stores the id and never reads a meaning from it.
	/// </remarks>
	public string Id { get; }

	/// <summary>The area that holds the group; a group that left the layout keeps the area it left.</summary>
	public EditorArea Area { get; internal set; }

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

	// False once the group left the layout, which an operation that names the group rejects.
	internal bool IsLive { get; set; }

	internal List<EditorTab> TabList => _tabs;

	internal List<EditorTab> RecentList => _recent;
}
