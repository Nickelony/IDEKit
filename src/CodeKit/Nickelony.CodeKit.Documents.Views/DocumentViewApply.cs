using Nickelony.CodeKit.Documents.Failures;

namespace Nickelony.CodeKit.Documents.Views;

/// <summary>Contains the outcome of a view acknowledging an applied document mutation.</summary>
/// <param name="Outcome">The acknowledgment outcome.</param>
/// <param name="Failure">Explains a failed acknowledgment, when one occurred.</param>
/// <remarks>
/// Any outcome other than <see cref="DocumentViewApplyOutcome.Applied"/> leaves the view unsynchronized, so the coordinator records
/// the failure and keeps that state until a later refresh or acknowledgment succeeds.
/// </remarks>
public sealed record DocumentViewApplyResult(DocumentViewApplyOutcome Outcome, DocumentOperationFailure? Failure = null);

/// <summary>Describes the outcome of a view acknowledging an applied document mutation.</summary>
public enum DocumentViewApplyOutcome
{
	/// <summary>The view adopted the applied document state and is synchronized.</summary>
	Applied,

	/// <summary>The view could not adopt the applied state and is unsynchronized.</summary>
	Failed,
}
