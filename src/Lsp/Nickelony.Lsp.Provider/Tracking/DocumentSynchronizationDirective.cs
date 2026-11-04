namespace Nickelony.Lsp.Provider;

/// <summary>Value-type carrier for an in-flight document synchronization directive.</summary>
/// <param name="Kind">The synchronization action to perform.</param>
/// <param name="Document">The document snapshot to synchronize.</param>
/// <param name="ChangeEdit">The replaced range and the replacement text of the incremental change, when the synchronization is incremental.</param>
/// <remarks>
/// <para>
/// A <see cref="DocumentSynchronizationKind.Change"/> directive with a <see langword="null"/> <see cref="ChangeEdit"/> means the caller opted
/// out of the incremental diff computation (<c>includeChangeRange: false</c>) and must send the full document content instead.
/// </para>
/// <para>
/// A <see cref="DocumentSynchronizationKind.Close"/> directive carries only the snapshot whose server copy should be closed;
/// its <see cref="ChangeEdit"/> is always <see langword="null"/>.
/// </para>
/// </remarks>
internal readonly record struct DocumentSynchronizationDirective(
	DocumentSynchronizationKind Kind,
	MirroredDocumentSnapshot Document,
	DocumentChangeEdit? ChangeEdit = null
);
