using System.Text;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Completion;

/// <summary>Describes a completion request against an immutable document snapshot.</summary>
/// <remarks>
/// The shared completion contract addresses the caret by zero-based
/// offset and leaves line and character conversion at the provider boundary. A provider that needs additional
/// contextual state resolves it from <see cref="DocumentText"/> and <see cref="CaretOffset"/> itself, so the request
/// carries no language-specific fields. A request built over an <see cref="ITextSnapshot"/> copies
/// the text only when <see cref="DocumentText"/> is read, so a provider that reads ranges from <see cref="Snapshot"/>
/// pays for no document-sized copy. Hashing and describing a request read the length of its text and never the text,
/// so a host that caches by request copies no snapshot.
/// </remarks>
public sealed record CompletionRequest
{
	private string? _documentText;
	private CompletionContext _context = CompletionContext.Invoked;

	/// <param name="documentUri">The URI of the document the text belongs to. A local provider may ignore it.</param>
	/// <param name="documentText">The current document snapshot text.</param>
	/// <param name="caretOffset">The zero-based UTF-16 caret offset within <paramref name="documentText"/>.</param>
	/// <param name="context">
	/// The reason the completion request was triggered, or <see langword="null"/> when the caller
	/// does not specify one; <see cref="CompletionContext.Invoked"/> is used in that case.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="documentText"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="caretOffset"/> is negative or greater than the length of <paramref name="documentText"/>.
	/// </exception>
	public CompletionRequest(DocumentUri documentUri, string documentText, int caretOffset, CompletionContext? context = null)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(documentText);

		TextOffsetValidation.ValidateOffset(documentText, offset: caretOffset, parameterName: nameof(caretOffset), offsetDescription: "caret");

		DocumentUri = documentUri;
		_documentText = documentText;

		CaretOffset = caretOffset;
		Context = context ?? CompletionContext.Invoked;
	}

	/// <param name="documentUri">
	/// The URI of the document the snapshot belongs to. A local provider may ignore it.
	/// </param>
	/// <param name="snapshot">The immutable snapshot the request describes.</param>
	/// <param name="caretOffset">The zero-based UTF-16 caret offset within <paramref name="snapshot"/>.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="snapshot"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="caretOffset"/> is negative or greater than the text length of <paramref name="snapshot"/>.
	/// </exception>
	public CompletionRequest(DocumentUri documentUri, ITextSnapshot snapshot, int caretOffset)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(snapshot);

		TextOffsetValidation.ValidateOffset(
			textLength: snapshot.TextLength,
			offset: caretOffset,
			parameterName: nameof(caretOffset),
			offsetDescription: "caret"
		);

		DocumentUri = documentUri;
		Snapshot = snapshot;
		CaretOffset = caretOffset;
	}

	/// <summary>The URI of the document the text belongs to.</summary>
	public DocumentUri DocumentUri { get; }

	/// <summary>
	/// The current document snapshot text; a request built over a snapshot copies it on the first read.
	/// </summary>
	public string DocumentText => _documentText ??= Snapshot is { } snapshot ? snapshot.GetText(0, snapshot.TextLength) : string.Empty;

	/// <summary>
	/// The snapshot the request was built over, or <see langword="null"/> for a request built over text.
	/// </summary>
	public ITextSnapshot? Snapshot { get; }

	/// <summary>The zero-based UTF-16 caret offset within <see cref="DocumentText"/>.</summary>
	public int CaretOffset { get; }

	/// <summary>
	/// The reason the completion request was triggered; <see cref="CompletionContext.Invoked"/> when the caller
	/// did not specify one.
	/// </summary>
	public CompletionContext Context
	{
		get => _context;
		init => _context = value ?? CompletionContext.Invoked;
	}

	// The length is known without a copy of a snapshot, so the comparison and the hash start from it.
	private int TextLength => _documentText?.Length ?? Snapshot?.TextLength ?? 0;

	/// <summary>Determines whether another request names the same document, caret, trigger and text.</summary>
	/// <param name="other">The request to compare with.</param>
	/// <returns>
	/// <see langword="true"/> when the requests agree on <see cref="DocumentUri"/>, <see cref="CaretOffset"/>,
	/// <see cref="Context"/> and <see cref="DocumentText"/>.
	/// </returns>
	/// <remarks>
	/// Two requests over the same snapshot agree on the text, and two texts of different lengths differ,
	/// so neither case copies a snapshot.
	/// </remarks>
	public bool Equals(CompletionRequest? other)
	{
		if (other is null || CaretOffset != other.CaretOffset || !Equals(DocumentUri, other.DocumentUri) || !Equals(Context, other.Context))
			return false;

		if (Snapshot is not null && ReferenceEquals(Snapshot, other.Snapshot))
			return true;

		return TextLength == other.TextLength && string.Equals(DocumentText, other.DocumentText, StringComparison.Ordinal);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The hash reads the length of the text and not the text, so it copies no snapshot.
	/// </remarks>
	public override int GetHashCode() => HashCode.Combine(value1: DocumentUri, value2: CaretOffset, value3: Context, value4: TextLength);

	// The text of a document is neither short nor harmless in a log line, and reading it copies a snapshot, so the description holds its length.
	private bool PrintMembers(StringBuilder builder)
	{
		builder.Append("DocumentUri = ").Append(DocumentUri).Append(", CaretOffset = ").Append(CaretOffset);
		builder.Append(", Context = ").Append(Context).Append(", TextLength = ").Append(TextLength);

		return true;
	}
}
