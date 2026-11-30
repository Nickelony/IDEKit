using Nickelony.Toolkit.Windowing;

namespace Nickelony.CodeKit.Documents.Views.Layout;

/// <summary>
/// A root arrangement of groups with a place of its own: the area a host draws in its window, or a floating window
/// of groups.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="EditorLayout.MainArea"/> is the one the host draws in its window, and it always holds a group.
/// A floating area is a window that holds a group or a split of groups, and it leaves the layout when it loses
/// its last group. <see cref="Bounds"/> and <see cref="IsMaximized"/> belong to floating areas, because the host places
/// its own window itself.
/// </para>
/// </remarks>
public sealed class EditorArea
{
	private WindowBounds? _bounds;
	private bool _isMaximized;

	internal EditorArea(EditorLayout owner, string id, bool isFloating, Func<EditorArea, EditorLayoutNode> createRoot)
	{
		Owner = owner;
		Id = id;
		IsFloating = isFloating;
		IsLive = true;
		Root = createRoot(this);
	}

	/// <summary>
	/// The name of the area within its layout, which a restore keeps and which no other area of the layout has.
	/// </summary>
	/// <remarks>
	/// The layout assigns an opaque text when it creates the area, so a host stores the id and never reads a meaning
	/// from it.
	/// </remarks>
	public string Id { get; internal set; }

	/// <summary>The arrangement of the area: one group, or the split that holds every group.</summary>
	public EditorLayoutNode Root { get; internal set; }

	/// <summary>
	/// Every group of the area, from the first child of each split to the last, which is left to right and top
	/// to bottom.
	/// </summary>
	/// <remarks>
	/// An area that left the layout lists none, though <see cref="Root"/> still names the group it held, which may live
	/// on in another area.
	/// </remarks>
	public IReadOnlyList<EditorGroup> Groups => IsLive ? [.. EditorTree.EnumerateGroups(Root)] : [];

	/// <summary>Whether the area is a window of its own, as opposed to <see cref="EditorLayout.MainArea"/>.</summary>
	public bool IsFloating { get; }

	/// <summary>
	/// Where the window of a floating area stands, in the pixels of the virtual desktop,
	/// or <see langword="null"/> while no place is chosen.
	/// </summary>
	/// <exception cref="InvalidOperationException">The area is the main area, which has no bounds.</exception>
	/// <remarks>
	/// <para>
	/// Setting a value that differs raises <see cref="EditorLayout.Changed"/>.
	/// </para>
	/// <para>
	/// A host that tracks a window sets it when a move ends.
	/// </para>
	/// <para>
	/// A saved layout then reopens the window where the user left it.
	/// </para>
	/// <para>
	/// A restored value is fitted to the screens that exist with <see cref="WindowFitPlanner"/>.
	/// </para>
	/// </remarks>
	public WindowBounds? Bounds
	{
		get => _bounds;
		set
		{
			RequireFloating();

			if (_bounds == value)
				return;

			_bounds = value;
			Owner.NotifyAreaChanged(this);
		}
	}

	/// <summary>Whether the window of a floating area is maximized.</summary>
	/// <exception cref="InvalidOperationException">
	/// The area is the main area, which is never maximized by the layout.
	/// </exception>
	/// <remarks>
	/// Setting a value that differs raises <see cref="EditorLayout.Changed"/>.
	/// </remarks>
	public bool IsMaximized
	{
		get => _isMaximized;
		set
		{
			RequireFloating();

			if (_isMaximized == value)
				return;

			_isMaximized = value;
			Owner.NotifyAreaChanged(this);
		}
	}

	/// <summary>
	/// The host's object for the area, such as the window that shows it; the layout never reads it and a restore leaves
	/// it <see langword="null"/>.
	/// </summary>
	public object? Tag { get; set; }

	internal EditorLayout Owner { get; }

	// False once the area left the layout.
	internal bool IsLive { get; set; }

	internal void SetPlace(WindowBounds? bounds, bool isMaximized)
	{
		_bounds = bounds;
		_isMaximized = isMaximized;
	}

	private void RequireFloating()
	{
		if (!IsFloating)
			throw new InvalidOperationException("The main area is the host's window, so the layout keeps no bounds for it.");
	}
}
