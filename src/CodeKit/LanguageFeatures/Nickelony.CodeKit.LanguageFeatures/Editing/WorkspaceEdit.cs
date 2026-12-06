using System.Collections.ObjectModel;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Editing;

/// <summary>Represents the text edits and the file operations that a language server asks the host to apply.</summary>
/// <remarks>
/// The constructor copies the changes into an immutable snapshot, and record equality compares them element-wise,
/// including each document's edits. <see cref="Changes"/> lists the steps in the order they apply.
/// A provider returns a <see cref="ResourceOperation"/> only to a host that opted in, and fails a result that carries
/// one for any other host closed - for example by answering
/// <see cref="Rename.RenameOutcome.FileOperationsWithheld"/> from the rename request - rather than applying a partial
/// edit.
/// </remarks>
public sealed record WorkspaceEdit
{
	private readonly ReadOnlyCollection<TextDocumentEdit> _documentEdits;
	private readonly ReadOnlyCollection<ChangeAnnotationGroup> _annotationGroups;

	/// <param name="changes">
	/// The steps in the order they apply; a <see cref="TextDocumentEdit"/> list converts to the parameter, so an edit
	/// of text alone passes its documents.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="changes"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="changes"/> contains a <see langword="null"/> element.
	/// </exception>
	public WorkspaceEdit(IReadOnlyList<WorkspaceChange> changes)
	{
		ArgumentNullException.ThrowIfNull(changes);

		Changes = CollectionSnapshots.Capture(changes, "changes", nameof(changes));
		_documentEdits = Array.AsReadOnly([.. Changes.OfType<TextDocumentEdit>()]);
		HasResourceOperations = Changes.Any(static change => change is ResourceOperation);
		_annotationGroups = GroupAnnotations(Changes);
	}

	/// <summary>Creates an edit of one document that holds the given text edits as its only step.</summary>
	/// <param name="documentUri">The URI of the document to update.</param>
	/// <param name="textEdits">The edits to apply to it.</param>
	/// <returns>An edit whose <see cref="Changes"/> is one <see cref="TextDocumentEdit"/> of the document.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="textEdits"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="textEdits"/> contains a <see langword="null"/> element.
	/// </exception>
	public static WorkspaceEdit ForDocument(DocumentUri documentUri, IReadOnlyList<TextEdit> textEdits) =>
		new([new TextDocumentEdit(documentUri, textEdits)]);

	/// <summary>The immutable snapshot of the steps, in the order they apply.</summary>
	public IReadOnlyList<WorkspaceChange> Changes { get; }

	/// <summary>
	/// The text edits in the order of <see cref="Changes"/>, one entry for each <see cref="TextDocumentEdit"/>, without the file operations;
	/// a document can appear in several entries.
	/// </summary>
	public IReadOnlyList<TextDocumentEdit> DocumentEdits => _documentEdits;

	/// <summary>Whether <see cref="Changes"/> holds a file operation.</summary>
	public bool HasResourceOperations { get; }

	/// <summary>
	/// The annotated changes grouped by the label of their annotation, in the order the first change
	/// of each label appears.
	/// </summary>
	/// <remarks>
	/// Empty for an edit that no annotation describes. A host that previews the edit lists one node for each group,
	/// with the documents it touches.
	/// </remarks>
	public IReadOnlyList<ChangeAnnotationGroup> AnnotationGroups => _annotationGroups;

	/// <summary>Whether an annotation of the edit asks the user to confirm it before it is applied.</summary>
	public bool NeedsConfirmation => _annotationGroups.Any(static group => group.NeedsConfirmation);

	/// <summary>Whether applying this edit set can change a document or a file.</summary>
	/// <remarks>
	/// <see langword="true"/> when at least one edit inserts replacement text or covers a non-empty range,
	/// or when a file operation is present; a no-op edit (empty replacement text over an empty range)
	/// does not count, but a reversed range without replacement text still counts. The check reports edit presence,
	/// not the resulting document state, and recomputes on each read rather than caching.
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

	private static ReadOnlyCollection<ChangeAnnotationGroup> GroupAnnotations(IReadOnlyList<WorkspaceChange> changes)
	{
		var groups = new Dictionary<string, GroupBuilder>(StringComparer.Ordinal);
		var order = new List<string>();

		void Add(ChangeAnnotation? annotation, params DocumentUri[] documentUris)
		{
			if (annotation is null)
				return;

			if (!groups.TryGetValue(annotation.Label, out GroupBuilder? group))
			{
				group = new GroupBuilder();
				groups[annotation.Label] = group;
				order.Add(annotation.Label);
			}

			group.Add(annotation, documentUris);
		}

		foreach (WorkspaceChange change in changes)
		{
			switch (change)
			{
				case TextDocumentEdit documentEdit:
					foreach (TextEdit textEdit in documentEdit.TextEdits)
						Add(textEdit.Annotation, documentEdit.DocumentUri);

					break;

				case CreateFile create:
					Add(create.Annotation, create.DocumentUri);
					break;

				case DeleteFile delete:
					Add(delete.Annotation, delete.DocumentUri);
					break;

				case RenameFile rename:
					Add(rename.Annotation, rename.OldDocumentUri, rename.NewDocumentUri);
					break;
			}
		}

		return order.Count == 0
			? CollectionSnapshots.Empty<ChangeAnnotationGroup>()
			: Array.AsReadOnly([.. order.Select(label => groups[label].Build(label))]);
	}

	private sealed class GroupBuilder
	{
		private readonly List<string> _descriptions = [];
		private readonly List<DocumentUri> _documentUris = [];

		private bool _needsConfirmation;

		internal void Add(ChangeAnnotation annotation, DocumentUri[] documentUris)
		{
			_needsConfirmation |= annotation.NeedsConfirmation;

			if (annotation.Description is { Length: > 0 } description && !_descriptions.Contains(description, StringComparer.Ordinal))
				_descriptions.Add(description);

			foreach (DocumentUri documentUri in documentUris)
			{
				if (!_documentUris.Contains(documentUri))
					_documentUris.Add(documentUri);
			}
		}

		internal ChangeAnnotationGroup Build(string label)
		{
			return new(
				label,
				Descriptions: Array.AsReadOnly([.. _descriptions]),
				NeedsConfirmation: _needsConfirmation,
				DocumentUris: Array.AsReadOnly([.. _documentUris])
			);
		}
	}
}
