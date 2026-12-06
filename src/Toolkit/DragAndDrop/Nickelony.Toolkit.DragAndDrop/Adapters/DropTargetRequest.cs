using System.Collections;

namespace Nickelony.Toolkit.DragAndDrop.Adapters;

/// <summary>
/// The complete input of one pointer event over a target: what the drag carries, where it is and what the control
/// found there.
/// </summary>
/// <param name="Payload">What the drag carries.</param>
/// <param name="Position">Where the drop lands.</param>
/// <param name="Modifiers">The modifier keys held down.</param>
/// <param name="AllowedEffects">The effects that the operating system allows.</param>
/// <remarks>
/// A request is built for every pointer event, so it is a value type that the coordinator
/// takes by <see langword="in"/>. The coordinator turns it into the <see cref="DropRequest"/> of the policy
/// only when the position, the modifiers or the session changed.
/// </remarks>
public readonly record struct DropTargetRequest(DragPayload Payload, DropPosition Position, InputModifiers Modifiers, TransferEffects AllowedEffects)
{
	/// <summary>The horizontal position of the pointer relative to the target.</summary>
	public double PointerX { get; init; }

	/// <summary>The vertical position of the pointer relative to the target.</summary>
	public double PointerY { get; init; }

	/// <summary>
	/// The step the target scrolls on each tick of its frame timer,
	/// which <see cref="AutoScrollCalculator.GetStep"/> computes.
	/// </summary>
	public double AutoScrollStep { get; init; }

	/// <summary>
	/// The item that <see cref="DropPosition.TargetKey"/> names, or <see langword="null"/> over the top level.
	/// </summary>
	public object? TargetItem { get; init; }

	/// <summary>The list that receives the items, or <see langword="null"/> when the target holds none.</summary>
	public IList? TargetList { get; init; }

	/// <summary>
	/// The index in <see cref="TargetList"/> before the removal of the moved items where the drop lands, or -1.
	/// </summary>
	public int InsertIndex { get; init; } = -1;

	/// <summary>Whether the items come from the control that they are dropped on.</summary>
	public bool IsFromTarget { get; init; }

	/// <summary>Builds the request that the policy sees.</summary>
	/// <param name="allowedEffects">The effects that both the source and the operating system allow.</param>
	/// <param name="options">The options of the target, which the policy reads for the copy and link keys.</param>
	internal DropRequest ToDropRequest(TransferEffects allowedEffects, DragOptions options)
	{
		return new DropRequest(Payload, Position, Modifiers, allowedEffects)
		{
			Options = options,
			PointerX = PointerX,
			PointerY = PointerY,
			TargetItem = TargetItem,
			TargetList = TargetList,
			InsertIndex = InsertIndex,
			IsFromTarget = IsFromTarget,
		};
	}
}
