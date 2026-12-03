namespace Nickelony.Toolkit.OperationTracking;

/// <summary>
/// Carries the operation that began, reported progress or ended to the subscribers
/// of <see cref="OperationTracker.OperationChanged"/>.
/// </summary>
public sealed class OperationChangedEventArgs : EventArgs
{
	/// <summary>Creates the arguments for one change of an operation.</summary>
	/// <param name="operation">The operation after the change.</param>
	/// <exception cref="ArgumentNullException"><paramref name="operation"/> is <see langword="null"/>.</exception>
	public OperationChangedEventArgs(OperationSnapshot operation)
	{
		ArgumentNullException.ThrowIfNull(operation);
		Operation = operation;
	}

	/// <summary>
	/// The operation after the change; a state other than <see cref="OperationState.Running"/> is the last change
	/// it reports.
	/// </summary>
	public OperationSnapshot Operation { get; }
}
