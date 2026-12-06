namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>
/// What a drop does with the dragged items; a decision holds exactly one flag, an allowed set holds any.
/// </summary>
/// <remarks>
/// The adapters hand exactly one flag back to the operating system, because the system applies its own modifier rules
/// to a set of several. The set mirrors the three effects of the operating system and is closed.
/// </remarks>
[Flags]
public enum TransferEffects
{
	/// <summary>The drop is refused.</summary>
	None = 0,

	/// <summary>The items leave their source and arrive at the target.</summary>
	Move = 1,

	/// <summary>The items stay at the source and a copy arrives at the target.</summary>
	Copy = 2,

	/// <summary>The target refers to the items.</summary>
	Link = 4,
}
