namespace Nickelony.Toolkit.AsyncCoordination.Requests;

/// <summary>Describes how an admitted asynchronous request completed.</summary>
/// <remarks>
/// Every admitted request that reaches its classification point reports exactly one member.
/// An exception other than the compute delegate's <see cref="OperationCanceledException"/> propagates out of the run
/// instead of being reported as an outcome. The enum can grow as the gates learn another way to end a request, so a host that
/// switches over it keeps a default branch.
/// </remarks>
public enum RequestOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The request completed and its result was published.</summary>
	Completed = 1,

	/// <summary>
	/// Cancellation was observed at a checkpoint before the result could be published, so the compute delegate's
	/// result (if any) was discarded.
	/// </summary>
	/// <remarks>
	/// Covers a run whose token
	/// is canceled before its compute delegate runs, a delegate that throws <see cref="OperationCanceledException"/>,
	/// and a delegate that returns after cancellation was requested. A run that a newer request or an invalidation
	/// replaced reports <see cref="RequestOutcome.Superseded"/> instead. A run whose admission predicate rejected
	/// it also reports this member and runs no delegate. Cancellation is observed only at the run's checkpoints,
	/// so one that arrives while the publication callbacks run does not preempt publication and the run
	/// still reports <see cref="Completed"/>. The delegate is not still running when this is observed.
	/// </remarks>
	Canceled = 2,

	/// <summary>
	/// The request was replaced by a newer request or an owner invalidation before its result could be published.
	/// </summary>
	/// <remarks>
	/// Its compute delegate may have been canceled first or may never have started.
	/// </remarks>
	Superseded = 3,

	/// <summary>
	/// The request's compute delegate completed and the request is still the latest, but the host's <c>canApply</c>
	/// predicate rejected the result.
	/// </summary>
	/// <remarks>
	/// A host observes this when its state moved on while the work was in flight, for example a version
	/// the predicate compares.
	/// </remarks>
	RejectedByCurrentState = 4,
}
