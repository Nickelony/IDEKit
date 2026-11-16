#if AVALONIA
namespace Nickelony.CodeKit.Editor.Avalonia.Editing;

#else
namespace Nickelony.CodeKit.Editor.Wpf.Editing;

#endif // AVALONIA

/// <summary>
/// The descriptor that the editing code of the binding gives the undo groups it opens, so a recorder of the undo stack
/// can tell them apart.
/// </summary>
public sealed class UndoGroupDescriptor
{
	private readonly string _name;

	private UndoGroupDescriptor(string name) => _name = name;

	/// <summary>
	/// The descriptor of a group that continues the undo step of the input before it, such as the conversion of a typed
	/// line terminator.
	/// </summary>
	/// <remarks>
	/// The engine joins such a group to the previous one, so the changes that the group makes undo together
	/// with that step. A recorder reads <c>UndoStack.LastGroupDescriptor</c> while an update runs and joins the entry
	/// it records to the previous entry when the value is this object.
	/// </remarks>
	public static UndoGroupDescriptor Continuation { get; } = new("Continuation");

	/// <inheritdoc/>
	public override string ToString() => _name;
}
