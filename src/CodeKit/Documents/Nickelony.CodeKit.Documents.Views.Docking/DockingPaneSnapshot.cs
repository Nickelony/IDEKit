using Nickelony.CodeKit.Documents.Views.Layout;

namespace Nickelony.CodeKit.Documents.Views.Docking;

/// <summary>One strip of documents, as a docking library shows it or as the editor layout wants it shown.</summary>
public sealed record DockingPaneSnapshot
{
	/// <summary>
	/// The library pane, or <see langword="null"/> while the library has none for <see cref="Group"/>.
	/// </summary>
	public object? Key { get; init; }

	/// <summary>
	/// The group of the layout that the pane shows; a snapshot of the library leaves it <see langword="null"/>.
	/// </summary>
	public EditorGroup? Group { get; init; }

	/// <summary>The documents in strip order.</summary>
	public IReadOnlyList<DockingTabSnapshot> Tabs { get; init; } = [];

	/// <summary>
	/// The place in <see cref="Tabs"/> of the document that the pane shows, or -1 while it shows none.
	/// </summary>
	public int ActiveIndex { get; init; } = -1;

	// Compares a snapshot of the layout with a snapshot of the library: the same pane, the same documents in the same order and the same shown one.
	internal bool Matches(DockingPaneSnapshot shown)
	{
		if (Key is null || !ReferenceEquals(Key, shown.Key) || Tabs.Count != shown.Tabs.Count || ActiveIndex != shown.ActiveIndex)
			return false;

		for (int i = 0; i < Tabs.Count; i++)
		{
			if (Tabs[i].Key is null || !ReferenceEquals(Tabs[i].Key, shown.Tabs[i].Key))
				return false;
		}

		return true;
	}
}
