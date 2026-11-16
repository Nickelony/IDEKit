using Nickelony.CodeKit.Documents;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>Maps the outcomes and the open result of the document store onto the coordinator's vocabulary.</summary>
/// <remarks>
/// Every named store outcome is mapped explicitly. The store outcomes can grow, and a release maps each member it adds,
/// so a value the conversion does not map, Unknown included, means that the store implementation returned an unexpected
/// value or that the packages differ in version. Mapping it to a failure outcome would hide that, so the conversion
/// throws instead.
/// </remarks>
internal static class DocumentViewOutcomeConversion
{
	/// <summary>Maps the result of a store open onto the coordinator's open result.</summary>
	/// <param name="openResult">The result the store reported.</param>
	/// <returns>
	/// The result that wraps <paramref name="openResult"/>, with its snapshot for an opened or already-open document
	/// and its failure otherwise.
	/// </returns>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The outcome of <paramref name="openResult"/> is a value the conversion does not map,
	/// <see cref="DocumentOpenOutcome.Unknown"/> included.
	/// </exception>
	internal static DocumentViewCoordinatorOpenResult ToOpenResult(DocumentOpenResult openResult)
	{
		return openResult.Outcome switch
		{
			DocumentOpenOutcome.Opened => new(DocumentViewCoordinatorOpenOutcome.Opened, openResult.Snapshot, StoreResult: openResult),
			DocumentOpenOutcome.AlreadyOpen => new(DocumentViewCoordinatorOpenOutcome.AlreadyOpen, openResult.Snapshot, StoreResult: openResult),
			_ => new(Outcome: ToOpenOutcome(openResult.Outcome), Snapshot: null, Failure: openResult.Failure, StoreResult: openResult),
		};
	}

	/// <summary>Maps the outcome of a store open onto the coordinator's open outcome.</summary>
	/// <param name="outcome">The outcome the store reported.</param>
	/// <returns>The coordinator outcome with the same meaning.</returns>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="outcome"/> is a value the conversion does not map,
	/// <see cref="DocumentOpenOutcome.Unknown"/> included.
	/// </exception>
	internal static DocumentViewCoordinatorOpenOutcome ToOpenOutcome(DocumentOpenOutcome outcome)
	{
		return outcome switch
		{
			DocumentOpenOutcome.Opened => DocumentViewCoordinatorOpenOutcome.Opened,
			DocumentOpenOutcome.AlreadyOpen => DocumentViewCoordinatorOpenOutcome.AlreadyOpen,
			DocumentOpenOutcome.InvalidPath => DocumentViewCoordinatorOpenOutcome.InvalidPath,
			DocumentOpenOutcome.NotFound => DocumentViewCoordinatorOpenOutcome.NotFound,
			DocumentOpenOutcome.IsDirectory => DocumentViewCoordinatorOpenOutcome.IsDirectory,
			DocumentOpenOutcome.LoadFailed => DocumentViewCoordinatorOpenOutcome.LoadFailed,
			DocumentOpenOutcome.Canceled => DocumentViewCoordinatorOpenOutcome.Canceled,
			_ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "The store returned an unmapped open outcome."),
		};
	}
}
