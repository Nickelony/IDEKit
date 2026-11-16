using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Rename;

/// <summary>
/// Describes what a rename would change, per document and per edit, for a host to show before it applies the edit.
/// </summary>
/// <remarks>
/// The model is built by <see cref="RenamePreviewBuilder"/> from the edit and the texts it addresses,
/// and it applies nothing.
/// </remarks>
public sealed record RenamePreview
{
	/// <param name="documents">The documents the rename changes, in the order of the edit.</param>
	/// <exception cref="ArgumentNullException"><paramref name="documents"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="documents"/> contains a <see langword="null"/> element.
	/// </exception>
	public RenamePreview(IReadOnlyList<RenamePreviewDocument> documents)
	{
		ArgumentNullException.ThrowIfNull(documents);

		Documents = CollectionSnapshots.Capture(documents, "documents", nameof(documents));
		ChangeCount = Documents.Sum(static document => document.Changes.Count);
	}

	/// <summary>The documents the rename changes, in the order of the edit.</summary>
	public IReadOnlyList<RenamePreviewDocument> Documents { get; }

	/// <summary>The number of changes over all documents.</summary>
	public int ChangeCount { get; }
}

/// <summary>Lists the changes a rename makes to one document.</summary>
public sealed record RenamePreviewDocument
{
	/// <param name="documentUri">The URI of the document.</param>
	/// <param name="changes">The changes, ordered by position.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="changes"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="changes"/> contains a <see langword="null"/> element.
	/// </exception>
	public RenamePreviewDocument(DocumentUri documentUri, IReadOnlyList<RenamePreviewChange> changes)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(changes);

		DocumentUri = documentUri;
		Changes = CollectionSnapshots.Capture(changes, "changes", nameof(changes));
	}

	/// <summary>The URI of the document.</summary>
	public DocumentUri DocumentUri { get; }

	/// <summary>The changes, ordered by position.</summary>
	public IReadOnlyList<RenamePreviewChange> Changes { get; }
}

/// <summary>Describes one edit of a rename together with the line it changes.</summary>
public sealed record RenamePreviewChange
{
	/// <param name="range">The range the edit replaces.</param>
	/// <param name="newText">The replacement text.</param>
	/// <exception cref="ArgumentNullException"><paramref name="newText"/> is <see langword="null"/>.</exception>
	public RenamePreviewChange(TextPositionRange range, string newText)
	{
		ArgumentNullException.ThrowIfNull(newText);

		Range = range;
		NewText = newText;
	}

	/// <summary>The range the edit replaces.</summary>
	public TextPositionRange Range { get; }

	/// <summary>The replacement text.</summary>
	public string NewText { get; }

	/// <summary>
	/// The text the edit replaces, or <see langword="null"/> when the text of the document was unavailable or the range
	/// is reversed.
	/// </summary>
	public string? OriginalText { get; init; }

	/// <summary>
	/// The line that holds the start of the range, without its terminator,
	/// or <see langword="null"/> when <see cref="OriginalText"/> is.
	/// </summary>
	public string? OriginalLine { get; init; }

	/// <summary>
	/// <see cref="OriginalLine"/> with this edit applied alone,
	/// or <see langword="null"/> when <see cref="OriginalText"/> is.
	/// </summary>
	/// <remarks>
	/// A range that spans several lines joins the start of its first line to the end of its last, and a replacement
	/// that holds line terminators makes the text span several lines.
	/// </remarks>
	public string? ResultLine { get; init; }
}
