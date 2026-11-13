using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.DragDrop;

/// <summary>What a target puts before its policy when the pointer is over it: the payload, the place and the keys held down.</summary>
/// <param name="Payload">What the drag carries.</param>
/// <param name="Position">Where the drop lands.</param>
/// <param name="Modifiers">The modifier keys held down.</param>
/// <param name="AllowedEffects">The effects that both the source and the operating system allow.</param>
/// <remarks>
/// The coordinator builds a request only when the position, the modifiers or the session changed, so a policy is asked once for each place.
/// The record compares <see cref="TargetList"/> by reference.
/// </remarks>
public sealed record DropRequest(DragPayload Payload, DropPosition Position, InputModifiers Modifiers, TransferEffects AllowedEffects)
{
	/// <summary>The horizontal position of the pointer relative to the target, in device-independent units.</summary>
	public double PointerX { get; init; }

	/// <summary>The vertical position of the pointer relative to the target, in device-independent units.</summary>
	public double PointerY { get; init; }

	/// <summary>The item that <see cref="DropPosition.TargetKey"/> names, or <see langword="null"/> over the top level.</summary>
	public object? TargetItem { get; init; }

	/// <summary>The list that receives the items, or <see langword="null"/> when the target holds none.</summary>
	public IList? TargetList { get; init; }

	/// <summary>The index in <see cref="TargetList"/> before the removal of the moved items where the drop lands, or -1.</summary>
	public int InsertIndex { get; init; } = -1;

	/// <summary>Whether the items come from the control that they are dropped on.</summary>
	public bool IsSameTarget { get; init; }

	/// <summary>Gets the target item when it is of a type.</summary>
	/// <typeparam name="TItem">The type of the item the caller expects.</typeparam>
	/// <param name="item">The target item when the call returns <see langword="true"/>.</param>
	/// <returns><see langword="true"/> when the target item is of the type; otherwise, <see langword="false"/>.</returns>
	public bool TryGetTargetItem<TItem>([NotNullWhen(true)] out TItem? item)
	{
		if (TargetItem is TItem typed)
		{
			item = typed;
			return true;
		}

		item = default;
		return false;
	}
}
