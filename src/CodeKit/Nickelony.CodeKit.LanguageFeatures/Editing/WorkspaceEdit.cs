using System.Collections.ObjectModel;

namespace Nickelony.CodeKit.LanguageFeatures.Editing;

/// <summary>Represents the text edits and the file operations that a language server asks the host to apply.</summary>
/// <remarks>
/// The constructor copies the changes into an immutable snapshot, and record equality compares them element-wise, including each document's edits.
/// <see cref="Changes"/> lists the steps in the order they apply. A provider returns a <see cref="ResourceOperation"/>
/// only to a host that opted in, and fails a result that carries one for any other host closed - for example by returning <see langword="null"/>
/// from the rename request - rather than applying a partial edit.
/// </remarks>
public sealed record WorkspaceEdit
{
	private readonly ReadOnlyCollection<TextDocumentEdit> _documentEdits;

	/// <param name="changes">
	/// The steps in the order they apply; a <see cref="TextDocumentEdit"/> list converts to the parameter, so an edit of text alone passes
	/// its documents.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="changes"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="changes"/> contains a <see langword="null"/> element.</exception>
	public WorkspaceEdit(IReadOnlyList<WorkspaceChange> changes)
	{
		ArgumentNullException.ThrowIfNull(changes);

		Changes = CollectionSnapshots.Capture(changes, "changes", nameof(changes));
		_documentEdits = Array.AsReadOnly([.. Changes.OfType<TextDocumentEdit>()]);
		HasResourceOperations = Changes.Any(static change => change is ResourceOperation);
	}

	/// <summary>The immutable snapshot of the steps, in the order they apply.</summary>
	public IReadOnlyList<WorkspaceChange> Changes { get; }

	/// <summary>The text edits grouped by document, in the order of <see cref="Changes"/>, without the file operations.</summary>
	public IReadOnlyList<TextDocumentEdit> DocumentEdits => _documentEdits;

	/// <summary>Whether <see cref="Changes"/> holds a file operation.</summary>
	public bool HasResourceOperations { get; }

	/// <summary>Indicates whether applying this edit set can change a document or a file.</summary>
	/// <remarks>
	/// <see langword="true"/> when at least one edit inserts replacement text or covers a non-empty range, or when a file operation is present;
	/// a no-op edit (empty replacement text over an empty range) does not count, but a reversed range without replacement text still counts.
	/// The check reports edit presence, not the resulting document state, and recomputes on each read rather than caching.
	/// </remarks>
	public bool HasChanges
	{
		get
		{
			if (HasResourceOperations)
				return true;

			for (int i = 0; i < _documentEdits.Count; i++)
			{
				IReadOnlyList<TextEdit> textEdits = _documentEdits[i].TextEdits;

				for (int j = 0; j < textEdits.Count; j++)
				{
					if (ChangesDocument(textEdits[j]))
						return true;
				}
			}

			return false;
		}
	}

	/// <summary>Determines whether the supplied workspace edit contains the same steps.</summary>
	/// <param name="other">The workspace edit to compare with.</param>
	/// <returns><see langword="true"/> when the values are equal; otherwise, <see langword="false"/>.</returns>
	public bool Equals(WorkspaceEdit? other)
	{
		if (other is null)
			return false;

		if (ReferenceEquals(this, other))
			return true;

		if (Changes.Count != other.Changes.Count)
			return false;

		for (int i = 0; i < Changes.Count; i++)
		{
			if (!Changes[i].Equals(other.Changes[i]))
				return false;
		}

		return true;
	}

	/// <summary>Serves as the hash function for <see cref="WorkspaceEdit"/>.</summary>
	/// <returns>A hash code over the steps.</returns>
	public override int GetHashCode()
	{
		var hashCode = new HashCode();

		for (int i = 0; i < Changes.Count; i++)
			hashCode.Add(Changes[i]);

		return hashCode.ToHashCode();
	}

	private static bool ChangesDocument(TextEdit textEdit) => textEdit.NewText.Length > 0 || !textEdit.Range.IsEmpty;
}
