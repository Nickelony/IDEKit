using Nickelony.Toolkit.Undo;

namespace Nickelony.Samples;

/// <summary>
/// Remembers the step of a history that the last undo refused because newer steps
/// of another history cover it, which is the only state in which the two ways around the refusal, cutting the step
/// and discarding it, apply.
/// </summary>
/// <remarks>
/// The tracker reports a cover only by refusing the undo, so the sample learns of it from that refusal.
/// The memory holds while the refused history keeps the steps it had and the covering history keeps
/// at least the steps it had, and ends when either one changes in another way, so the menu stops offering the two items
/// once the cover is gone.
/// </remarks>
internal sealed class SampleBlockedStep
{
	private (UndoHistory History, int Depth, string? Newest, UndoHistory Blocker, int BlockerDepth)? _blocked;

	/// <param name="tracker">
	/// Reports each undo that ends, which includes the refusals of the keys and the menus.
	/// </param>
	internal SampleBlockedStep(UndoTracker tracker) => tracker.RunCompleted += (_, e) => Remember(e);

	/// <summary>Raised after an undo ended, when the cover of the newest step may have changed.</summary>
	internal event EventHandler? Changed;

	/// <summary>
	/// Returns why the newest step of a history is not covered, or <see langword="null"/> when a refused undo
	/// covers it.
	/// </summary>
	/// <param name="history">The history that has the focus, or <see langword="null"/> when none has.</param>
	internal string? FindNotBlockedReason(UndoHistory? history)
	{
		if (history is not { CanUndo: true })
			return "There is no step to undo";

		return IsBlocked(history) ? null : "No newer step of another file covers the newest step";
	}

	private bool IsBlocked(UndoHistory history)
	{
		return _blocked is { } blocked
			&& blocked.History == history
			&& history.UndoDescriptions.Count == blocked.Depth
			&& history.NextUndoDescription == blocked.Newest
			&& blocked.Blocker.UndoDescriptions.Count >= blocked.BlockerDepth;
	}

	private void Remember(RunCompletedEventArgs run)
	{
		if (run.IsRedo)
			return;

		if (run.Result is { Outcome: UndoOutcome.Refused, BlockingHistory: { } blocker })
			_blocked = (run.History, run.History.UndoDescriptions.Count, run.History.NextUndoDescription, blocker, blocker.UndoDescriptions.Count);
		else
			_blocked = null;

		Changed?.Invoke(this, EventArgs.Empty);
	}
}
