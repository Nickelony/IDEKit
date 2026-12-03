namespace Nickelony.Toolkit.OperationTracking;

/// <summary>An immutable copy of one operation at one moment: what a progress surface shows.</summary>
/// <param name="Id">The identifier of the operation, unique in its tracker.</param>
/// <param name="Title">The title the operation began with.</param>
/// <param name="State">Where the operation stands.</param>
/// <param name="IsCancelable">
/// Whether <see cref="OperationTracker.RequestCancel"/> can ask the operation to stop.
/// </param>
/// <param name="Fraction">
/// The fraction done, from 0 to 1, or <see langword="null"/> while the amount of work is unknown.
/// </param>
/// <param name="Message">
/// The latest status line the operation reported, the reason of a failure for a failed operation,
/// or <see langword="null"/>.
/// </param>
public sealed record OperationSnapshot(
	long Id,
	string Title,
	OperationState State,
	bool IsCancelable,
	double? Fraction = null,
	string? Message = null
);
