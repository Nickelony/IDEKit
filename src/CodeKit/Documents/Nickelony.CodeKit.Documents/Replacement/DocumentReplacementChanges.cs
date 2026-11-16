namespace Nickelony.CodeKit.Documents.Replacement;

/// <summary>Represents the non-atomic before-and-after changes of a workspace-edit application.</summary>
/// <remarks>
/// The changes are captured after the fact and provide no rollback or all-target atomicity; persisting or rolling
/// back the recorded changes is the host's responsibility.
/// </remarks>
public sealed class DocumentReplacementChanges
{
	/// <summary>Creates the changes, which hold a copy of the per-document changes.</summary>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentChanges"/> is <see langword="null"/>.
	/// </exception>
	public DocumentReplacementChanges(IReadOnlyList<DocumentReplacementChange> documentChanges)
	{
		ArgumentNullException.ThrowIfNull(documentChanges);
		DocumentChanges = Array.AsReadOnly([.. documentChanges]);
	}

	/// <summary>The per-document changes that the application captured.</summary>
	/// <remarks>
	/// The caller-provided collection is copied into owned read-only storage, so later caller mutations cannot leak
	/// into the changes.
	/// </remarks>
	public IReadOnlyList<DocumentReplacementChange> DocumentChanges { get; }

	/// <summary>Whether any change was captured.</summary>
	public bool HasChanges => DocumentChanges.Count > 0;
}
