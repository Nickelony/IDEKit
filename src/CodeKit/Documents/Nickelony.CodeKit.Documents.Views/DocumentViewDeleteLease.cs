using Nickelony.CodeKit.Documents.Failures;

namespace Nickelony.CodeKit.Documents.Views;

/// <summary>Contains the outcome of acquiring or releasing a view delete lease.</summary>
/// <param name="Outcome">The lease outcome.</param>
/// <param name="Failure">Explains a failed lease operation, when one occurred.</param>
/// <remarks>
/// <see cref="Failure"/> is populated when the view could not change its lease state.
/// </remarks>
public sealed record DocumentViewDeleteLeaseResult(DocumentViewDeleteLeaseOutcome Outcome, DocumentOperationFailure? Failure = null);

/// <summary>Describes the outcome of a view delete-lease operation.</summary>
/// <remarks>
/// The enum can grow as a lease operation learns another way to end, so a host that switches over it keeps a default
/// branch.
/// </remarks>
public enum DocumentViewDeleteLeaseOutcome
{
	/// <summary>No outcome was recorded; a view never returns it, and the coordinator treats it as a failure.</summary>
	Unknown = 0,

	/// <summary>The view acquired the lease.</summary>
	Acquired = 1,

	/// <summary>The view released the lease, or held none to release.</summary>
	Released = 2,

	/// <summary>The view could not change its lease state.</summary>
	Failed = 3,
}
