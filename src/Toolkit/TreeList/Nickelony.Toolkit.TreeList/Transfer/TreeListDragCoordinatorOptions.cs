namespace Nickelony.Toolkit.TreeList;

/// <summary>
/// Stores how a tree accepts a drag: the zones of a row, and the keys and the pause that the drag options hold.
/// </summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression;
/// each option validates itself when assigned.
/// </remarks>
public sealed record TreeListDragCoordinatorOptions
{
	/// <summary>The default options: sorted zones and the default <see cref="DragOptions"/>.</summary>
	public static TreeListDragCoordinatorOptions Default { get; } = new();

	/// <summary>How the rows of the tree accept a drop.</summary>
	public DropZonePolicy ZonePolicy { get; init; } = DropZonePolicy.Sorted;

	/// <summary>
	/// The keys that turn a move into a copy or a link, and the pause before a hovered container expands.
	/// </summary>
	public DragOptions Drag { get; init; } = DragOptions.Default;
}
