namespace Nickelony.Toolkit.Undo;

/// <summary>Why steps leave the lists for good.</summary>
/// <param name="Kind">What the event of the history reports.</param>
/// <param name="Cause">
/// The same as a clause, such as "a history was cleared", which completes the "because" of a group that lost a change.
/// </param>
internal sealed record UndoLoss(UndoDropKind Kind, string Cause)
{
	/// <summary>
	/// Whether the steps leave without those that depend on them, because the document changed outside the history and only
	/// the checks of the remaining entries can tell what still holds.
	/// </summary>
	internal bool IsAlone { get; init; }

	/// <summary>
	/// What the histories of the step say where their lists then end, or <see langword="null"/> when they say nothing.
	/// </summary>
	internal string? BarrierDescription { get; init; }

	/// <summary>
	/// The loss for a change that the step only touched. It stays in the document for good, so it takes along what it lies
	/// over, even when the step itself left alone.
	/// </summary>
	internal UndoLoss ForOthers() => this with { IsAlone = false };
}
