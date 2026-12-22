namespace Nickelony.Toolkit.Undo;

/// <summary>What one call asks a history to undo or to redo.</summary>
/// <param name="History">The history that received the call.</param>
/// <param name="IsRedo"><see langword="true"/> for a redo; <see langword="false"/> for an undo.</param>
internal sealed record UndoRunRequest(UndoHistory History, bool IsRedo)
{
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
	/// ran already.
	/// </summary>
	internal UndoNode? ChooseLocked()
	{
		if (Step is null)
			return History.List.Choose(IsRedo, Author);

		return Step.Node is { IsListed: true } node && node.IsDone != IsRedo ? node : null;
	}
}
