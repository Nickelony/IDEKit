namespace Nickelony.Toolkit.TreeList;

/// <summary>
/// Stores how a tree accepts a drag: the zones of a row, the pause before a hovered container expands, and the keys that pick an effect.
/// </summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression; each option validates itself when assigned.
/// </remarks>
public sealed record TreeListDragCoordinatorOptions
{
	private readonly TimeSpan _autoExpandDelay = TimeSpan.FromMilliseconds(500.0);

	/// <summary>The default options: sorted zones, a 500-millisecond auto-expand delay, Control to copy and Control with Shift to link.</summary>
	public static TreeListDragCoordinatorOptions Default { get; } = new();

	/// <summary>How the rows of the tree accept a drop.</summary>
	public DropZonePolicy ZonePolicy { get; init; } = DropZonePolicy.Sorted;

	/// <summary>How long the pointer rests on a collapsed container before it expands.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not positive.</exception>
	public TimeSpan AutoExpandDelay
	{
		get => _autoExpandDelay;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero);
			_autoExpandDelay = value;
		}
	}

	/// <summary>The modifier that turns a move into a copy; the macOS adapters set it to the Alt key, which is Option there.</summary>
	public InputModifiers CopyModifier { get; init; } = InputModifiers.Control;

	/// <summary>The modifiers that turn a drop into a link.</summary>
	public InputModifiers LinkModifier { get; init; } = InputModifiers.Control | InputModifiers.Shift;
}
