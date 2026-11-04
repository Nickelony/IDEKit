namespace Nickelony.Lsp.Provider;

/// <summary>Describes the outcome of an explicit close call for a tracked document.</summary>
/// <remarks>
/// Only <see cref="Closed"/> can require a <see cref="DocumentSynchronizationKind.Close"/> notification to the server,
/// and only when <see cref="MirroredDocumentTracker.Close"/> also returns a closing snapshot.
/// </remarks>
internal enum DocumentCloseOutcome
{
	/// <summary>The document was not tracked; the close was a no-op.</summary>
	Untracked = 0,

	/// <summary>
	/// The close released the last lease, or cleaned up an idle record that held none; the tracked record was removed and the server copy
	/// can be closed.
	/// </summary>
	Closed = 1,

	/// <summary>The close released one host-open lease, but other host-open leases remain.</summary>
	StillOpen = 2,

	/// <summary>
	/// The close released the last host-open lease, but temporary request leases remain, so the tracked record is kept until the caller retries
	/// the close after the leases drain.
	/// </summary>
	BusyWithRequests = 3,
}

/// <summary>Reports what an explicit close did to a tracked document and the snapshot to close the server copy with.</summary>
/// <param name="Outcome">What the close did to the tracked record.</param>
/// <param name="ClosingDocument">
/// The closing snapshot when the outcome is <see cref="DocumentCloseOutcome.Closed"/> and the server copy is open,
/// or <see langword="null"/> otherwise.
/// </param>
/// <remarks>
/// A <see cref="DocumentCloseOutcome.Closed"/> outcome can carry a <see langword="null"/> document: the tracked record was removed, but the server
/// copy was not open (a restart had closed it locally), so no close notification is owed.
/// </remarks>
internal readonly record struct DocumentCloseResult(DocumentCloseOutcome Outcome, MirroredDocumentSnapshot? ClosingDocument);
