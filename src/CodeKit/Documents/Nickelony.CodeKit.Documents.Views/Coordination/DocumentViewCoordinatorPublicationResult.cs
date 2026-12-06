using Nickelony.CodeKit.Documents;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>Contains the outcome of having the views of a document publish their pending edits.</summary>
/// <param name="ViewSynchronization">
/// Whether a view still holds pending edits, a conflict or a failed synchronization afterwards,
/// or <see cref="DocumentViewSynchronizationOutcome.Canceled"/> when the caller canceled the publication.
/// </param>
/// <param name="Snapshot">
/// The snapshot the final check of the views read, so an operation that follows addresses the text they published.
/// A <see langword="null"/> snapshot means one of three things: the store does not track the document
/// (<see cref="IsTracked"/> is <see langword="false"/>), the caller canceled the publication
/// (<see cref="ViewSynchronization"/> is <see cref="DocumentViewSynchronizationOutcome.Canceled"/>), or a view blocks.
/// </param>
public sealed record DocumentViewCoordinatorPublicationResult(
	DocumentViewSynchronizationResult ViewSynchronization,
	DocumentSnapshot? Snapshot = null
)
{
	/// <summary>
	/// Whether the store tracked the document when the views were checked; <see langword="false"/> only for a document
	/// that the store does not track, as one that closed meanwhile.
	/// </summary>
	/// <remarks>
	/// A publication that the caller canceled, or that a view blocked, reports <see langword="true"/>, because it did
	/// not look: a blocked publication never reads the store. A <see langword="false"/> value comes with a
	/// <see langword="null"/> <see cref="Snapshot"/>.
	/// </remarks>
	public bool IsTracked { get; init; } = true;

	/// <summary>
	/// Whether a view still holds pending edits, a conflict or a failed synchronization afterwards,
	/// or a canceled publication; never <see langword="null"/>.
	/// </summary>
	public DocumentViewSynchronizationResult ViewSynchronization { get; init; } =
		ViewSynchronization ?? throw new ArgumentNullException(nameof(ViewSynchronization));
}
