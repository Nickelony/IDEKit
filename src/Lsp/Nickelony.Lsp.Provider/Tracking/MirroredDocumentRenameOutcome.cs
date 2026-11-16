namespace Nickelony.Lsp.Provider;

/// <summary>Describes the outcome of a tracked-document rename.</summary>
internal enum MirroredDocumentRenameOutcome
{
	/// <summary>The URIs identify the same document, so no URI changed and no request mirrors the call.</summary>
	DocumentsEquivalent = 0,

	/// <summary>The source document was not tracked, so no URI changed and no request mirrors the call.</summary>
	SourceUntracked = 1,

	/// <summary>
	/// The destination document was already tracked, so no URI changed and no request mirrors the call.
	/// </summary>
	DestinationTracked = 2,

	/// <summary>
	/// The rename landed; the carried request mirrors it to the server as a close/open pair when the server copy
	/// was open.
	/// </summary>
	Renamed = 3,
}
