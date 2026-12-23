namespace Nickelony.Toolkit.Undo;

/// <summary>
/// What the rules decided for a step, or for the changes of an open group, while code of the host uses the entries.
/// </summary>
/// <remarks>
/// A run and a merge use entries outside the lock, so a step they use can neither leave nor join before they are done. A
/// rule that ends the step meanwhile notes its loss here, and <see cref="UndoLedger"/> acts on it as soon as the use ends.
/// </remarks>
internal sealed class UndoPin
{
	/// <summary>Why the step leaves if the document holds its changes when the use ends.</summary>
	internal UndoLoss? IfDone { get; private set; }

	/// <summary>Why the step leaves if its changes are taken back when the use ends.</summary>
	internal UndoLoss? IfUndone { get; private set; }

	/// <summary>
	/// Notes a loss, of which the first cause stays. The end of a redo says nothing about a step that is done. A discard says
	/// nothing about the discarded step once it is undone, but it ends a step under that one either way: the document keeps
	/// the change over it, so nobody may run it again.
	/// </summary>
	internal void Lose(UndoLoss loss)
	{
		if (loss.Kind != UndoDropKind.RedoEnded)
			IfDone = IfDone?.Then(loss) ?? loss;

		if (loss.Kind != UndoDropKind.Discarded || !loss.IsOwn)
			IfUndone = IfUndone?.Then(loss) ?? loss;
	}

	/// <summary>Whether a history will name what ended the step, once the use ends.</summary>
	internal bool Names(UndoStepList list) =>
		IfDone?.BarrierDescriptions.GetValueOrDefault(list) is not null || IfUndone?.BarrierDescriptions.GetValueOrDefault(list) is not null;

	/// <summary>
	/// Notes that something else ended a history since, so a loss from before does not bring its own text back.
	/// </summary>
	internal void EndAt(UndoStepList list, string? description)
	{
		IfDone = IfDone?.At([list], description);
		IfUndone = IfUndone?.At([list], description);
	}
}
