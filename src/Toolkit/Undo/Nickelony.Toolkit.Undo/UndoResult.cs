namespace Nickelony.Toolkit.Undo;

/// <summary>What an undo or a redo did.</summary>
/// <param name="Outcome">How it ended.</param>
/// <param name="Description">
/// The description of the step that was applied, refused or dropped, or <see langword="null"/> when none was waiting.
/// </param>
/// <param name="Message">Why it did not apply, or <see langword="null"/>.</param>
public sealed record UndoResult(UndoOutcome Outcome, string? Description, string? Message)
{
	/// <summary>
	/// The step that was applied, refused or dropped, as the history that received the call shows it, or
	/// <see langword="null"/> when none was waiting.
	/// </summary>
	/// <remarks>
	/// The revert of a group answers none, because what an open group holds is no step of a history yet.
	/// </remarks>
	public UndoStep? Step { get; init; }

	/// <summary>
	/// The step or the change in progress that lies in the way of <see cref="Step"/>, when that is why the call was refused.
	/// </summary>
	/// <remarks>
	/// <see cref="UndoStep.History"/> says where it lies, and a host undoes it first when its author agrees.
	/// </remarks>
	public UndoStep? BlockingStep { get; init; }

	/// <summary>The exception that ended the run, when the outcome is <see cref="UndoOutcome.Failed"/>.</summary>
	public Exception? Exception { get; init; }
}
