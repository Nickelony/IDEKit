namespace Nickelony.Toolkit.Undo;

/// <summary>
/// What the rules decided for a step, or for the changes of an open group, while code of the host uses the entries.
/// </summary>
/// <remarks>
/// A run and a merge use entries outside the lock, so a step they use can neither leave nor join before they are done. A
/// rule that ends the step meanwhile notes its loss here, and <see cref="UndoTimeline"/> acts on it as soon as the use
/// ends.
/// </remarks>
internal sealed class UndoPin
{
	/// <summary>Why the step leaves if the document holds its changes when the use ends.</summary>
	internal UndoLoss? IfDone { get; private set; }

	/// <summary>Why the step leaves if its changes are taken back when the use ends.</summary>
	internal UndoLoss? IfUndone { get; private set; }

	/// <summary>
	/// Notes a loss, of which the first one stays. The end of a redo says nothing about a step that is done, and a discard
	/// says nothing about one that is undone.
	/// </summary>
	internal void Lose(UndoLoss loss)
	{
		if (loss.Kind != UndoDropKind.RedoEnded)
			IfDone ??= loss;

		if (loss.Kind != UndoDropKind.Discarded)
			IfUndone ??= loss;
	}

	/// <summary>Forgets what ended the redo before the undo itself began, because the redo starts with that undo.</summary>
	internal void ForgetRedo() => IfUndone = null;
}
