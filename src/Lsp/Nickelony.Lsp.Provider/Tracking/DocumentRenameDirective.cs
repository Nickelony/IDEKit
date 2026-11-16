namespace Nickelony.Lsp.Provider;

/// <summary>
/// Describes a tracked-document rename that may need to be mirrored to the language server as closes and an open.
/// </summary>
/// <param name="PreviousDocument">
/// The tracked snapshot before the rename when the server copy was open; otherwise, <see langword="null"/>.
/// </param>
/// <param name="RenamedDocument">The renamed tracked document snapshot.</param>
/// <param name="ReopenServerDocument">Whether the renamed document is opened on the server after the closes.</param>
/// <param name="ReplacedDocument">
/// The snapshot of the destination record the rename replaced when the server held it open and the server must close
/// it before the rename's open; otherwise, <see langword="null"/>.
/// </param>
/// <param name="MergedIntoDestination">
/// Whether the renamed document is the destination record itself, which took over the leases of the source.
/// </param>
internal readonly record struct DocumentRenameDirective(
	MirroredDocumentSnapshot? PreviousDocument,
	MirroredDocumentSnapshot RenamedDocument,
	bool ReopenServerDocument,
	MirroredDocumentSnapshot? ReplacedDocument = null,
	bool MergedIntoDestination = false
)
{
	/// <summary>Whether the rename sends the server anything.</summary>
	internal bool SendsToServer => PreviousDocument is not null || ReplacedDocument is not null || ReopenServerDocument;
}
