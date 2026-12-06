using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Editing;

/// <summary>Represents the text edits for one document.</summary>
/// <remarks>
/// The constructor copies the supplied edits into an immutable snapshot. Record equality compares
/// the spelling of the document URI, the version and the edits element-wise rather than by collection reference,
/// so two independently constructed snapshots with equal values are equal. Equality visits every edit, so a host
/// that compares a large edit set repeatedly should store the result instead of comparing again.
/// </remarks>
public sealed record TextDocumentEdit : WorkspaceChange
{
	private readonly DocumentUri _documentUri;
	private readonly IReadOnlyList<TextEdit> _textEdits;

	/// <param name="documentUri">The URI of the document to update.</param>
	/// <param name="textEdits">The edits to apply.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="textEdits"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="textEdits"/> contains a <see langword="null"/> element.
	/// </exception>
	public TextDocumentEdit(DocumentUri documentUri, IReadOnlyList<TextEdit> textEdits)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(textEdits);

		_documentUri = documentUri;
		_textEdits = CollectionSnapshots.Capture(textEdits, "text edits", nameof(textEdits));
	}

	/// <summary>The URI of the document to update.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// A <c>with</c> expression assigns it, and copies every other member of the edit.
	/// </remarks>
	public DocumentUri DocumentUri
	{
		get => _documentUri;
		init => _documentUri = value ?? throw new ArgumentNullException(nameof(value));
	}

	/// <summary>The immutable snapshot of edits to apply to the document.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">An assigned element is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// Every range addresses the text that the edits were computed for, none of them is applied before another, and
	/// overlapping edits reject the batch (see <see cref="TextEditConversion"/>).
	/// </para>
	/// <para>
	/// A <c>with</c> expression assigns it, and the edit copies the list, so a later change to the caller's list does not
	/// reach it.
	/// </para>
	/// </remarks>
	public IReadOnlyList<TextEdit> TextEdits
	{
		get => _textEdits;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			_textEdits = CollectionSnapshots.Capture(value, "text edits", nameof(value));
		}
	}

	/// <summary>
	/// The version of the document text the edits address, in the numbering the host gave that text
	/// when it synchronized it, or <see langword="null"/> when the edit states none.
	/// </summary>
	/// <remarks>
	/// A provider that answers for the text of a <see cref="Synchronization.IDocumentSynchronizationTarget"/> states
	/// the version the host passed for the text the edits were computed for. An applier that tracks versions applies
	/// the edits only to that version of the document. The version is <see langword="null"/> for a document the host
	/// passes no versions for, such as a file that is not open, so the edits apply to whatever text the document holds.
	/// For a document the host does number, a text that the host passed no version for, or one older
	/// than the provider remembers, has no version to state, so the edit carries <see cref="UnknownVersion"/>,
	/// which no text holds, and an applier that checks versions refuses it.
	/// </remarks>
	public long? Version { get; init; }

	/// <summary>
	/// The version that an edit states for a text of a numbered document whose version the provider does not know,
	/// which no text holds.
	/// </summary>
	/// <remarks>
	/// A host that implements <see cref="Synchronization.IDocumentSynchronizationTarget"/> rejects it as a document
	/// version, and a host that applies an edit tests <see cref="Version"/> against it to tell a text it cannot name
	/// from a document that moved on. The value is the lowest <see langword="long"/>, and a property carries it
	/// because a constant would be copied into the host that was compiled against it.
	/// </remarks>
	public static long UnknownVersion => long.MinValue;

	/// <summary>
	/// Determines whether the supplied document edit has the same spelling of the document URI, the same version
	/// and the same edits.
	/// </summary>
	/// <param name="other">The document edit to compare with.</param>
	/// <returns><see langword="true"/> when the values are equal; otherwise, <see langword="false"/>.</returns>
	public bool Equals(TextDocumentEdit? other)
	{
		if (other is null)
			return false;

		if (ReferenceEquals(this, other))
			return true;

		if (
			!string.Equals(DocumentUri.ToString(), other.DocumentUri.ToString(), StringComparison.Ordinal)
			|| Version != other.Version
			|| TextEdits.Count != other.TextEdits.Count
		)
		{
			return false;
		}

		for (int i = 0; i < TextEdits.Count; i++)
		{
			if (!TextEdits[i].Equals(other.TextEdits[i]))
				return false;
		}

		return true;
	}

	/// <summary>Serves as the hash function for <see cref="TextDocumentEdit"/>.</summary>
	/// <returns>A hash code over the spelling of the document URI, the version and the edits.</returns>
	public override int GetHashCode()
	{
		var hashCode = new HashCode();

		hashCode.Add(DocumentUri.ToString(), StringComparer.Ordinal);
		hashCode.Add(Version);

		for (int i = 0; i < TextEdits.Count; i++)
			hashCode.Add(TextEdits[i]);

		return hashCode.ToHashCode();
	}
}
