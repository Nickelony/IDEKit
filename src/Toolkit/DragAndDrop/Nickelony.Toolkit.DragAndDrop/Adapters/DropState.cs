namespace Nickelony.Toolkit.DragAndDrop.Adapters;

/// <summary>What the pointer is doing over a target during a drag, as an adapter draws it.</summary>
public sealed record DropState
{
	/// <summary>The state of a target that no drag is over.</summary>
	public static DropState Idle { get; } = new();

	/// <summary>Whether a drag is over the target.</summary>
	public bool IsOver { get; init; }

	/// <summary>Whether a drop at the pointer would be accepted.</summary>
	public bool IsAccepted { get; init; }

	/// <summary>The single effect a drop at the pointer would have.</summary>
	public TransferEffects Effect { get; init; }

	/// <summary>What to draw to show where the drop lands.</summary>
	public DropIndicatorKind Indicator { get; init; }

	/// <summary>
	/// The index of the item of the indicator: the line is drawn at its start edge, or at its end edge
	/// when <see cref="IsIndicatorBelow"/> is set.
	/// </summary>
	public int IndicatorIndex { get; init; } = -1;

	/// <summary>Whether a <see cref="DropIndicatorKind.Line"/> sits at the end edge of its item.</summary>
	public bool IsIndicatorBelow { get; init; }

	/// <summary>
	/// The depth at which the dropped items would appear, which the adapter turns into the indent of a line.
	/// </summary>
	public int IndicatorLevel { get; init; }

	/// <summary>
	/// The number of items a <see cref="DropIndicatorKind.Subtree"/> highlights, starting at the indicator item.
	/// </summary>
	public int IndicatorCount { get; init; }

	/// <summary>
	/// The text beside the pointer, such as the hint of the policy or the reason a drop is refused,
	/// or <see langword="null"/>.
	/// </summary>
	public string? Hint { get; init; }

	/// <summary>
	/// The distance the adapter scrolls on each tick of its frame timer, negative toward the start;
	/// zero when the pointer is away from the edges.
	/// </summary>
	public double AutoScrollStep { get; init; }
}
