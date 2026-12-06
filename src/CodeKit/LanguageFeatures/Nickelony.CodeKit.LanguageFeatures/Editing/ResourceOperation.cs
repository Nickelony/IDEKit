using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Editing;

/// <summary>
/// Represents a step of a <see cref="WorkspaceEdit"/> that creates, renames or deletes a file or folder.
/// </summary>
/// <remarks>
/// An operation names its resources by URI, and a record compares them by the spelling of the URI,
/// with its options and its annotation. The options of each case decide whether an existing or a missing target
/// changes the step, skips it, or fails it.
/// </remarks>
public abstract record ResourceOperation : WorkspaceChange
{
	private protected ResourceOperation() { }

	/// <summary>
	/// The annotation that says why the server makes the change, or <see langword="null"/> when the operation has none.
	/// </summary>
	public ChangeAnnotation? Annotation { get; init; }

	private protected static bool SameSpelling(DocumentUri first, DocumentUri second) =>
		string.Equals(first.ToString(), second.ToString(), StringComparison.Ordinal);

	private protected static int SpellingHash(DocumentUri documentUri) => StringComparer.Ordinal.GetHashCode(documentUri.ToString());
}

/// <summary>Creates an empty file.</summary>
/// <remarks>
/// When the target exists as a file, <see cref="Overwrite"/> empties it and <see cref="IgnoreIfExists"/>
/// leaves it as it is; <see cref="Overwrite"/> wins when both are set, and with neither the step fails.
/// A target that is a folder fails the step.
/// </remarks>
public sealed record CreateFile : ResourceOperation
{
	private readonly DocumentUri _documentUri;

	/// <param name="documentUri">The URI of the file to create.</param>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	public CreateFile(DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		_documentUri = documentUri;
	}

	/// <summary>The URI of the file to create.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// A <c>with</c> expression assigns it, and copies every other member of the operation.
	/// </remarks>
	public DocumentUri DocumentUri
	{
		get => _documentUri;
		init => _documentUri = value ?? throw new ArgumentNullException(nameof(value));
	}

	/// <summary>Whether an existing file is emptied.</summary>
	public bool Overwrite { get; init; }

	/// <summary>Whether an existing file is left as it is.</summary>
	public bool IgnoreIfExists { get; init; }

	/// <summary>Determines whether the supplied operation names the same file and has the same options.</summary>
	/// <param name="other">The operation to compare with.</param>
	/// <returns><see langword="true"/> when the values are equal; otherwise, <see langword="false"/>.</returns>
	public bool Equals(CreateFile? other)
	{
		return other is not null
			&& SameSpelling(DocumentUri, other.DocumentUri)
			&& Overwrite == other.Overwrite
			&& IgnoreIfExists == other.IgnoreIfExists
			&& Equals(Annotation, other.Annotation);
	}

	/// <summary>Serves as the hash function for <see cref="CreateFile"/>.</summary>
	/// <returns>A hash code over the spelling of the URI and the options.</returns>
	public override int GetHashCode() =>
		HashCode.Combine(value1: SpellingHash(DocumentUri), value2: Overwrite, value3: IgnoreIfExists, value4: Annotation);
}

/// <summary>Renames or moves a file or folder.</summary>
/// <remarks>
/// When the destination exists, <see cref="Overwrite"/> replaces it and <see cref="IgnoreIfExists"/>
/// leaves both resources as they are; <see cref="Overwrite"/> wins when both are set, and with neither the step fails.
/// A folder is not replaced.
/// </remarks>
public sealed record RenameFile : ResourceOperation
{
	private readonly DocumentUri _oldDocumentUri;
	private readonly DocumentUri _newDocumentUri;

	/// <param name="oldDocumentUri">The URI of the resource before the rename.</param>
	/// <param name="newDocumentUri">The URI of the resource after the rename.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="oldDocumentUri"/> or <paramref name="newDocumentUri"/> is <see langword="null"/>.
	/// </exception>
	public RenameFile(DocumentUri oldDocumentUri, DocumentUri newDocumentUri)
	{
		ArgumentNullException.ThrowIfNull(oldDocumentUri);
		ArgumentNullException.ThrowIfNull(newDocumentUri);

		_oldDocumentUri = oldDocumentUri;
		_newDocumentUri = newDocumentUri;
	}

	/// <summary>The URI of the resource before the rename.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// A <c>with</c> expression assigns it, and copies every other member of the operation.
	/// </remarks>
	public DocumentUri OldDocumentUri
	{
		get => _oldDocumentUri;
		init => _oldDocumentUri = value ?? throw new ArgumentNullException(nameof(value));
	}

	/// <summary>The URI of the resource after the rename.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// A <c>with</c> expression assigns it, and copies every other member of the operation.
	/// </remarks>
	public DocumentUri NewDocumentUri
	{
		get => _newDocumentUri;
		init => _newDocumentUri = value ?? throw new ArgumentNullException(nameof(value));
	}

	/// <summary>Whether an existing destination file is replaced.</summary>
	public bool Overwrite { get; init; }

	/// <summary>Whether an existing destination leaves both resources as they are.</summary>
	public bool IgnoreIfExists { get; init; }

	/// <summary>Determines whether the supplied operation names the same resources and has the same options.</summary>
	/// <param name="other">The operation to compare with.</param>
	/// <returns><see langword="true"/> when the values are equal; otherwise, <see langword="false"/>.</returns>
	public bool Equals(RenameFile? other)
	{
		return other is not null
			&& SameSpelling(OldDocumentUri, other.OldDocumentUri)
			&& SameSpelling(NewDocumentUri, other.NewDocumentUri)
			&& Overwrite == other.Overwrite
			&& IgnoreIfExists == other.IgnoreIfExists
			&& Equals(Annotation, other.Annotation);
	}

	/// <summary>Serves as the hash function for <see cref="RenameFile"/>.</summary>
	/// <returns>A hash code over the spelling of both URIs and the options.</returns>
	public override int GetHashCode() =>
		HashCode.Combine(value1: SpellingHash(OldDocumentUri), value2: SpellingHash(NewDocumentUri), value3: Overwrite, value4: IgnoreIfExists, value5: Annotation);
}

/// <summary>Deletes a file or folder.</summary>
/// <remarks>
/// A folder is deleted only with <see cref="Recursive"/>, and the step fails without it. When the target is missing,
/// <see cref="IgnoreIfNotExists"/> skips the step; otherwise, the step fails.
/// </remarks>
public sealed record DeleteFile : ResourceOperation
{
	private readonly DocumentUri _documentUri;

	/// <param name="documentUri">The URI of the resource to delete.</param>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	public DeleteFile(DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		_documentUri = documentUri;
	}

	/// <summary>The URI of the resource to delete.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// A <c>with</c> expression assigns it, and copies every other member of the operation.
	/// </remarks>
	public DocumentUri DocumentUri
	{
		get => _documentUri;
		init => _documentUri = value ?? throw new ArgumentNullException(nameof(value));
	}

	/// <summary>Whether the content of a folder is deleted with it.</summary>
	public bool Recursive { get; init; }

	/// <summary>Whether a missing target skips the step instead of failing it.</summary>
	public bool IgnoreIfNotExists { get; init; }

	/// <summary>Determines whether the supplied operation names the same resource and has the same options.</summary>
	/// <param name="other">The operation to compare with.</param>
	/// <returns><see langword="true"/> when the values are equal; otherwise, <see langword="false"/>.</returns>
	public bool Equals(DeleteFile? other)
	{
		return other is not null
			&& SameSpelling(DocumentUri, other.DocumentUri)
			&& Recursive == other.Recursive
			&& IgnoreIfNotExists == other.IgnoreIfNotExists
			&& Equals(Annotation, other.Annotation);
	}

	/// <summary>Serves as the hash function for <see cref="DeleteFile"/>.</summary>
	/// <returns>A hash code over the spelling of the URI and the options.</returns>
	public override int GetHashCode() =>
		HashCode.Combine(value1: SpellingHash(DocumentUri), value2: Recursive, value3: IgnoreIfNotExists, value4: Annotation);
}
