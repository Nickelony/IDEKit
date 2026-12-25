namespace Nickelony.Toolkit.Undo;

/// <summary>Tells the history that an entry refused to run before it changed anything.</summary>
/// <remarks>
/// An entry throws it from <see cref="IUndoEntry.UndoAsync"/> or <see cref="IUndoEntry.RedoAsync"/> when the state it
/// needs is not there and no change was made. The entries of the step that ran before it run back, so the run ends as
/// <see cref="UndoOutcome.Refused"/> with no barrier, and an entry that is obsolete counts as one whose check said so.
/// The history believes the entry, so one that changed something and throws this leaves a state that no step describes.
/// An exception thrown after a change is a failure, whatever its type.
/// </remarks>
public sealed class UndoRefusedException : Exception
{
	/// <summary>
	/// Creates the exception for an entry's refusal, which ends as <paramref name="readiness"/> says.
	/// </summary>
	/// <param name="readiness">
	/// How the refusal ends: a blocked entry stays in the history, and an obsolete one leaves its step, whose other entries go
	/// on.
	/// </param>
	/// <exception cref="ArgumentException">
	/// <paramref name="readiness"/> is <see cref="UndoReadinessKind.Ready"/>, which refuses nothing.
	/// </exception>
	public UndoRefusedException(UndoReadiness readiness)
		: base(readiness.Reason)
	{
		if (readiness.Kind == UndoReadinessKind.Ready)
			throw new ArgumentException("A ready entry refuses nothing.", nameof(readiness));

		Readiness = readiness;
	}

	/// <summary>How the refusal ends, and why the entry refused.</summary>
	public UndoReadiness Readiness { get; }
}
