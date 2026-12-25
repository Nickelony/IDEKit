namespace Nickelony.Toolkit.Undo;

/// <summary>
/// A time in which the host lets no undo, redo or revert run at some places of a history, which its disposal ends.
/// </summary>
/// <param name="list">The history.</param>
/// <param name="places">The places.</param>
/// <param name="description">What the host does meanwhile.</param>
/// <remarks>
/// It is no <see cref="UndoOpenChange"/>, because it changes nothing: whoever records, begins a group or a capture or saves
/// does not meet it.
/// </remarks>
internal sealed class UndoBlock(UndoStepList list, UndoPlaces places, string description) : IDisposable
{
	internal UndoStepList List => list;

	/// <summary>Whether the block holds a place of a step or of a part of one.</summary>
	internal bool Holds(UndoNode node) => node.IsOn(list) && node.StepIn(list).Places.Overlaps(places);

	/// <summary>Shows the block as a step that is still in progress, which nobody made.</summary>
	internal UndoStep ToStep() => new(list, node: null, description, [null], places);

	/// <summary>Ends the block, from any thread and any flow; a second call does nothing.</summary>
	public void Dispose() => list.History.Tracker.Unblock(this);
}
