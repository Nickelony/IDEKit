using System.Collections.ObjectModel;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents;

/// <summary>Describes the outcome of opening or loading a document.</summary>
/// <remarks>
/// <see cref="AlreadyOpen"/> means the existing tracked snapshot was returned without another load.
/// </remarks>
public enum DocumentOpenOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>
	/// The document was loaded from disk, or created as a new empty document when the path does not exist.
	/// </summary>
	Opened = 1,

	/// <summary>The path is tracked, and its snapshot was returned without a reload.</summary>
	AlreadyOpen = 2,

	/// <summary>The path is <see langword="null"/>, blank, relative, or cannot be normalized.</summary>
	InvalidPath = 3,

	/// <summary>
	/// The path does not exist and the open options did not allow creating a new document
	/// (<see cref="DocumentOpenOptions.CreateIfMissing"/> is <see langword="false"/>).
	/// </summary>
	NotFound = 4,

	/// <summary>The path exists as a folder, not a file.</summary>
	/// <remarks>
	/// A folder cannot be tracked as a document: every later write or delete through the store would fail for it.
	/// </remarks>
	IsDirectory = 5,

	/// <summary>The load failed, and the result's failure says why.</summary>
	LoadFailed = 6,

	/// <summary>
	/// The operation was canceled, either by the caller's token or by the disposal of the store while the call
	/// was in flight.
	/// </summary>
	Canceled = 7,
}

/// <summary>Specifies format defaults used when opening or creating a document.</summary>
/// <remarks>
/// The candidate list and the new-file format are validated where they are set, by an object
/// initializer or a <see langword="with"/> expression. An empty or duplicated candidate list, or a new-file format
/// that asks for a byte-order mark its encoding has none of, is an argument error rather than a failure at the first
/// open or commit. Options are not re-applied when the path is already tracked.
/// </remarks>
public sealed record DocumentOpenOptions
{
	private static readonly TextEncoding[] s_defaultNoBomEncodings = [TextEncoding.Utf8];

	private static readonly TextFileFormat s_defaultNewFileFormat = new(TextEncoding.Utf8, HasBom: false, LineTerminatorStyle.Lf);

	private readonly IReadOnlyList<TextEncoding> _noBomEncodings = ValidateNoBomEncodings(s_defaultNoBomEncodings);

	private readonly TextFileFormat _newFileFormat = s_defaultNewFileFormat;

	/// <summary>
	/// The default open options: UTF-8 for a file without a byte-order mark, and a new document
	/// in UTF-8 without one, with LF line terminators.
	/// </summary>
	public static DocumentOpenOptions Default { get; } = new();

	/// <summary>
	/// The candidate encodings, in order of preference, for an existing file without a byte-order mark;
	/// defaults to <see cref="TextEncoding.Utf8"/>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The list is empty or lists an encoding twice.</exception>
	/// <remarks>
	/// The first candidate that decodes the file strictly wins, and the document records it in its format;
	/// the open fails with the <c>InvalidEncoding</c> failure code when none does. The library supplies
	/// only the presets of <see cref="TextEncoding"/>, so a host that wants another code page
	/// lists it here. The property holds a read-only copy of the list that was set.
	/// </remarks>
	public IReadOnlyList<TextEncoding> NoBomEncodings
	{
		get => _noBomEncodings;
		init => _noBomEncodings = ValidateNoBomEncodings(value ?? throw new ArgumentNullException(nameof(NoBomEncodings)));
	}

	/// <summary>
	/// Chooses the candidate encodings for one existing file from the bytes that the open has read; defaults to
	/// <see langword="null"/>, which uses <see cref="NoBomEncodings"/> for every file.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The function receives the bytes of the read that the decode uses, so the host decides without a second read. It
	/// returns the candidates for that file, as <see cref="NoBomEncodings"/> lists them, or <see langword="null"/> to
	/// keep <see cref="NoBomEncodings"/>. A list that is empty or names an encoding twice fails the open with the
	/// <c>LoadFailed</c> failure code, and so does a function that throws.
	/// </para>
	/// <para>
	/// The function runs outside the store lock, on the thread that completes the read, and must not call the
	/// store. It runs for an existing file only: a missing path has no bytes, so <see cref="NewFileFormat"/> decides, and
	/// so does a file system that returns decoded content. It sees every existing file, including one that starts with a
	/// byte-order mark, which decides the encoding whatever the returned candidates are.
	/// </para>
	/// <para>
	/// The returned list is the document's candidate list afterwards, for a reload and a conflict resolution, as the
	/// value of <see cref="NoBomEncodings"/> is for a document opened without this function. A host that opens ASCII-only
	/// files as Windows-1252 and every other file as it does by default returns
	/// <c>Ascii.IsValid(bytes.Span) ? [TextEncoding.Windows1252] : null</c>. The document then records Windows-1252 for an
	/// ASCII-only file, so a character typed later saves in that code page, whereas a file with a byte-order mark or
	/// with non-ASCII UTF-8 text opens as it does without the function.
	/// </para>
	/// </remarks>
	public Func<ReadOnlyMemory<byte>, IReadOnlyList<TextEncoding>?>? SelectNoBomEncodings { get; init; }

	/// <summary>
	/// The format of a new document, for a requested path that does not exist; defaults to UTF-8 without a byte-order
	/// mark and with LF line terminators.
	/// </summary>
	/// <exception cref="ArgumentException">
	/// The format asks for a byte-order mark that its encoding has none of.
	/// </exception>
	public TextFileFormat NewFileFormat
	{
		get => _newFileFormat;
		init => _newFileFormat = ValidateNewFileFormat(value);
	}

	/// <summary>Whether a missing path opens as a new empty document; defaults to <see langword="true"/>.</summary>
	/// <remarks>
	/// A host that requires an existing file, such as a build tool or a server, sets it to <see langword="false"/>,
	/// so that a missing file reports <see cref="DocumentOpenOutcome.NotFound"/> instead of new content.
	/// </remarks>
	public bool CreateIfMissing { get; init; } = true;

	// Settles the candidates that decode one read: the list that SelectNoBomEncodings chose from the bytes of the read, or NoBomEncodings.
	internal IReadOnlyList<TextEncoding> ChooseNoBomEncodings(FileReadResult file)
	{
		if (SelectNoBomEncodings is not { } select || file.RawBytes is not { } bytes)
			return NoBomEncodings;

		IReadOnlyList<TextEncoding>? chosen = select(bytes);

		return chosen is null ? NoBomEncodings : ValidateNoBomEncodings(chosen, nameof(SelectNoBomEncodings));
	}

	private static ReadOnlyCollection<TextEncoding> ValidateNoBomEncodings(IReadOnlyList<TextEncoding> value, string parameterName = nameof(NoBomEncodings))
	{
		TextFileCodec.ValidateCandidates(value, parameterName);

		TextEncoding[] copy = [.. value];
		return Array.AsReadOnly(copy);
	}

	private static TextFileFormat ValidateNewFileFormat(TextFileFormat value)
	{
		TextFileCodec.ValidateBom(value.Encoding, value.HasBom, nameof(NewFileFormat));
		return value;
	}
}

/// <summary>Contains the outcome of opening or loading a document.</summary>
/// <param name="Outcome">The open outcome.</param>
/// <param name="Snapshot">The loaded or already-open snapshot; otherwise, <see langword="null"/>.</param>
/// <param name="Failure">Explains a load failure, when one occurred.</param>
/// <remarks>
/// Only <see cref="DocumentOpenOutcome.Opened"/> and <see cref="DocumentOpenOutcome.AlreadyOpen"/> carry a snapshot.
/// </remarks>
public sealed record DocumentOpenResult(DocumentOpenOutcome Outcome, DocumentSnapshot? Snapshot, DocumentOperationFailure? Failure = null);
