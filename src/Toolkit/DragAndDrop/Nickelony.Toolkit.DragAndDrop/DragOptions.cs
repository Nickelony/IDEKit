namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>
/// Stores how a target reads a drag: the keys that pick an effect and the pause before a hovered container expands.
/// </summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression;
/// each option validates itself when assigned.
/// </remarks>
public sealed record DragOptions
{
	private readonly TimeSpan _autoExpandDelay = TimeSpan.FromMilliseconds(500.0);

	/// <summary>
	/// The default options: a 500-millisecond auto-expand delay, Control to copy and Control with Shift to link,
	/// except that macOS copies with Alt, which is the Option key there.
	/// </summary>
	public static DragOptions Default { get; } = ForPlatform(OperatingSystem.IsMacOS());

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

	/// <summary>
	/// The modifier that turns a move into a copy; defaults to <see cref="InputModifiers.Control"/>,
	/// and to <see cref="InputModifiers.Alt"/> on macOS, where it is the Option key.
	/// </summary>
	public InputModifiers CopyModifier { get; init; } = InputModifiers.Control;

	/// <summary>The modifiers that turn a drop into a link.</summary>
	public InputModifiers LinkModifier { get; init; } = InputModifiers.Control | InputModifiers.Shift;

	internal static DragOptions ForPlatform(bool isMacOS) => isMacOS ? new DragOptions { CopyModifier = InputModifiers.Alt } : new DragOptions();
}
