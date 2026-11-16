namespace Nickelony.Lsp.Provider;

/// <summary>Describes the outcome of a tracked-document rename.</summary>
internal enum MirroredDocumentRenameOutcome
{
	/// <summary>The URIs identify the same document, so no URI changed and no request mirrors the call.</summary>
	DocumentsEquivalent = 0,

	/// <summary>The source document was not tracked, so no URI changed and no request mirrors the call.</summary>
	SourceUntracked = 1,

	/// <summary>
	/// The destination was tracked without an open lease, so its record is gone and the renamed record took its place.
	/// </summary>
	DestinationReplaced = 2,

	/// <summary>
	/// The rename landed; the carried request mirrors it to the server as a close/open pair when the server copy
	/// was open.
	/// </summary>
	Renamed = 3,

	/// <summary>
	/// The destination was tracked with an open lease, so it keeps its record, takes the open leases of the source
	/// and the content of the rename, and the source record is gone.
	/// </summary>
	DestinationMerged = 4,
}
