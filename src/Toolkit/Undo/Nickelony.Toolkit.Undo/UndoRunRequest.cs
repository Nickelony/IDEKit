namespace Nickelony.Toolkit.Undo;

/// <summary>What one call asks a history to undo or to redo.</summary>
/// <param name="History">The history that received the call.</param>
/// <param name="IsRedo"><see langword="true"/> for a redo; <see langword="false"/> for an undo.</param>
internal sealed record UndoRunRequest(UndoHistory History, bool IsRedo)
{
	// The moment of the call, which asked for nothing that the lists took in later.
	private readonly long _asked = History.Tracker.ReadNumber();

	/// <summary>The step that the host chose, or <see langword="null"/> to run the next one.</summary>
	internal UndoStep? Step { get; init; }

	/// <summary>
	/// The author whose steps the call chooses from, or <see langword="null"/> when the call names no author.
	/// </summary>
	internal UndoAuthorKey? Author { get; init; }

	/// <summary>Whether only the part of the step that belongs to the history runs.</summary>
	internal bool IsHereOnly { get; init; }

	/// <summary>
	/// Finds the step that the call runs now, or <see langword="null"/> when none waits or the chosen one left the lists or
	/// ran already. A call that waited over a clear finds none, because it was made for the document before.
	/// </summary>
	internal UndoNode? ChooseLocked()
	{
		if (Step is null)
			return History.List.ClearedAt > _asked ? null : History.List.Choose(IsRedo, Author);

		return Step.Node is { IsListed: true } node && node.IsDone != IsRedo ? node : null;
	}

	/// <summary>Whether a step came to the lists or grew there after the call, which did not ask for that.</summary>
	internal bool IsOlderThan(UndoNode node) => node.HasGrownSince(_asked);
}
