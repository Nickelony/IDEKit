using Nickelony.CodeKit.Documents;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>Contains the outcome of having the views of a document publish their pending edits.</summary>
/// <param name="ViewSynchronization">
/// Whether a view still holds pending edits, a conflict or a failed synchronization afterwards,
/// or <see cref="DocumentViewSynchronizationOutcome.Canceled"/> when the caller canceled the publication.
/// </param>
/// <param name="Snapshot">
/// The snapshot the final check of the views read, so an operation that follows addresses the text they published;
/// <see langword="null"/> when a view blocks, the publication was canceled or the store does not track the document.
/// </param>
public sealed record DocumentViewCoordinatorPublicationResult(
	DocumentViewSynchronizationResult ViewSynchronization,
	DocumentSnapshot? Snapshot = null
)
{
	/// <summary>
	/// Whether a view still holds pending edits, a conflict or a failed synchronization afterwards, or a canceled publication;
	/// never <see langword="null"/>.
	/// </summary>
	public DocumentViewSynchronizationResult ViewSynchronization { get; init; } =
		ViewSynchronization ?? throw new ArgumentNullException(nameof(ViewSynchronization));
}
