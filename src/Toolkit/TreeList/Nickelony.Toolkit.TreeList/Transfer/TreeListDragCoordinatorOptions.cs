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
	/// <summary>The options with every default value.</summary>
	public static TreeListDragCoordinatorOptions Default { get; } = new();

	/// <summary>How the rows of the tree accept a drop; defaults to <see cref="DropZonePolicy.Sorted"/>.</summary>
	public DropZonePolicy ZonePolicy { get; init; } = DropZonePolicy.Sorted;

	/// <summary>
	/// The keys that turn a move into a copy or a link, the pause before a hovered container expands, the label of a
	/// drag of several items and the texts of a refusal; defaults to <see cref="DragOptions.Default"/>.
	/// </summary>
	public DragOptions Drag { get; init; } = DragOptions.Default;
}
