namespace Nickelony.Toolkit.TreeList;

/// <summary>What the pointer is doing over a tree during a drag, as an adapter draws it.</summary>
public sealed record TreeListDragState
{
	/// <summary>The state of a tree that no drag is over.</summary>
	public static TreeListDragState Idle { get; } = new();

	/// <summary>Whether a drag is over the tree.</summary>
	public bool IsOver { get; init; }

	/// <summary>Whether a drop at the pointer would be accepted.</summary>
	public bool IsAccepted { get; init; }

	/// <summary>The single effect a drop at the pointer would have.</summary>
	public TransferEffects Effect { get; init; }

	/// <summary>What to draw to show where the drop lands.</summary>
	public DropIndicatorKind Indicator { get; init; }

	/// <summary>
	/// The row of the indicator: the line is drawn at its top edge, or at its bottom edge when <see cref="IsIndicatorBelow"/> is set.
	/// </summary>
	public int IndicatorRowIndex { get; init; } = -1;

	/// <summary>Whether a <see cref="DropIndicatorKind.Line"/> sits at the bottom edge of its row.</summary>
	public bool IsIndicatorBelow { get; init; }

	/// <summary>The depth at which the dropped items would appear, which the adapter turns into the indent of a line.</summary>
	public int IndicatorLevel { get; init; }

	/// <summary>The number of rows a <see cref="DropIndicatorKind.Subtree"/> highlights, starting at the indicator row.</summary>
	public int IndicatorRowCount { get; init; }

	/// <summary>The text beside the pointer, such as the hint of the policy or the reason a drop is refused, or <see langword="null"/>.</summary>
	public string? Text { get; init; }

	/// <summary>
	/// The distance the adapter scrolls on each tick of its frame timer, negative upward; zero when the pointer is away from the edges.
	/// </summary>
	public double AutoScrollStep { get; init; }
}
