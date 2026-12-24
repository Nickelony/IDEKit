namespace Nickelony.Toolkit.Undo;

/// <summary>What an undo or a redo did.</summary>
/// <param name="Outcome">How it ended.</param>
/// <param name="Description">
/// The description of the step that was applied, refused or dropped, or <see langword="null"/> when none was waiting or
/// the call was canceled before it chose one, as it does once no other run is in its way.
/// </param>
/// <param name="Message">Why it did not apply, or <see langword="null"/>.</param>
public sealed record UndoResult(UndoOutcome Outcome, string? Description, string? Message)
{
	/// <summary>
	/// The step that was applied, refused or dropped, as the history that received the call shows it, or
	/// <see langword="null"/> where <see cref="Description"/> is.
	/// </summary>
	/// <remarks>
	/// The revert of a group answers none, because what an open group holds is no step of a history yet.
	/// </remarks>
	public UndoStep? Step { get; init; }

	/// <summary>
	/// The step or the change in progress that has to go first, when something in the way of <see cref="Step"/> is why the
	/// call was refused.
	/// </summary>
	/// <remarks>
	/// Nothing lies in the way of this step itself, so <see cref="UndoStep.History"/> can run it at once when its author
	/// agrees, and a host that hands over what each refusal names always comes to <see cref="Step"/>.
	/// <see cref="UndoStep.IsInProgress"/> tells the change that only its own end takes out of the way.
	/// </remarks>
	public UndoStep? BlockingStep { get; init; }

	/// <summary>The exception that ended the run, when the outcome is <see cref="UndoOutcome.Failed"/>.</summary>
	public Exception? Exception { get; init; }
}
