namespace Nickelony.Toolkit.Undo;

/// <summary>Carries what happened to one step of a history.</summary>
public sealed class StepChangedEventArgs : EventArgs
{
	/// <summary>Creates the arguments for one step that changed.</summary>
	/// <param name="step">The step.</param>
	/// <param name="kind">What happened to it.</param>
	/// <exception cref="ArgumentNullException"><paramref name="step"/> is <see langword="null"/>.</exception>
	public StepChangedEventArgs(UndoStep step, UndoStepChangeKind kind)
	{
		ArgumentNullException.ThrowIfNull(step);

		Step = step;
		Kind = kind;
	}

	/// <summary>The step, as the history that raised the event shows it.</summary>
	public UndoStep Step { get; }

	/// <summary>What happened to the step.</summary>
	public UndoStepChangeKind Kind { get; }

	/// <summary>
	/// Why the step left the history, or <see langword="null"/> when <see cref="Kind"/> is no
	/// <see cref="UndoStepChangeKind.Dropped"/>.
	/// </summary>
	/// <remarks>
	/// A step that leaves because another one left carries the reason of that one.
	/// </remarks>
	public UndoDropKind? DropKind { get; init; }

	/// <summary>
	/// The author whose undo or redo caused the change, or <see langword="null"/> when no call that names an author did.
	/// </summary>
	/// <remarks>
	/// It tells who took a step back, as <see cref="UndoStep.Authors"/> tells who made it. A call of
	/// <see cref="UndoHistory.UndoAsync(CancellationToken)"/> names no author, and neither does one for the author that has
	/// no name, so a host that tells the two apart gives that author a name.
	/// </remarks>
	public string? RequestedBy { get; init; }
}
