using Nickelony.CodeKit.Documents.Views.Layout;

namespace Nickelony.CodeKit.Documents.Views.Docking;

/// <summary>
/// What a docking library shows, or what an editor layout wants it to show, as records that name no library type.
/// </summary>
/// <remarks>
/// <para>
/// A snapshot of the library carries the library's objects in the <c>Key</c> members and leaves
/// the layout members <see langword="null"/>. A snapshot of the layout carries the groups, tabs and areas, and the keys
/// of the objects the library already has for them, so a target that realizes it creates an object for each element
/// whose key is <see langword="null"/> and binds it in the <see cref="DockingMap"/>.
/// </para>
/// </remarks>
public sealed record DockingSnapshot
{
	/// <summary>The main area.</summary>
	public DockingAreaSnapshot Main { get; init; } = new();

	/// <summary>
	/// The floating windows, in no order that the synchronizer relies on, because it pairs a window with its area
	/// by key.
	/// </summary>
	public IReadOnlyList<DockingAreaSnapshot> Floating { get; init; } = [];

	/// <summary>
	/// The pane that has the focus, or <see langword="null"/> while none has it, such as while a panel does.
	/// </summary>
	public object? ActivePaneKey { get; init; }

	/// <summary>
	/// The active group of the layout, which a target focuses even when the library has no pane
	/// for it yet; a snapshot of the library leaves it <see langword="null"/>.
	/// </summary>
	public EditorGroup? ActiveGroup { get; init; }

	/// <summary>The pane that last had the focus, or <see langword="null"/> while none ever had it.</summary>
	/// <remarks>
	/// While a panel has the focus, this pane is the active one of the library, so a change of the active group
	/// of the layout reaches it. A library that reports neither pane has no opinion about the active group.
	/// </remarks>
	public object? LastActivePaneKey { get; init; }

	// Compares a snapshot of the layout with a snapshot of the library: when they match, nothing needs realizing. A library that reports no focused
	// pane and no earlier one has no opinion about the active group, and while a panel has the focus the pane that last had it is the active one.
	internal bool Matches(DockingSnapshot shown)
	{
		object? active = shown.ActivePaneKey ?? shown.LastActivePaneKey;

		if (active is not null && !ReferenceEquals(ActivePaneKey, active))
			return false;

		if (!Main.Matches(shown.Main) || Floating.Count != shown.Floating.Count)
			return false;

		foreach (DockingAreaSnapshot area in Floating)
		{
			DockingAreaSnapshot? other = area.Key is null
				? null
				: shown.Floating.FirstOrDefault(candidate => ReferenceEquals(candidate.Key, area.Key));

			if (other is null || !area.Matches(other))
				return false;
		}

		return true;
	}
}
