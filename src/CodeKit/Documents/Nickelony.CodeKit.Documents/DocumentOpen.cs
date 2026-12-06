using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents;

/// <summary>Describes the outcome of opening or loading a document.</summary>
/// <remarks>
/// <see cref="AlreadyOpen"/> means the existing tracked snapshot was returned without another load.
/// The set can grow in a minor release, so a host that switches over it keeps a default branch,
/// and a member it does not know counts as not done.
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
/// open or save. Options are not re-applied when the path is already tracked.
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
	/// Chooses the candidate encodings for one existing file from its path and the bytes that a read returned;
	/// defaults to <see langword="null"/>, which uses <see cref="NoBomEncodings"/> for every file.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The function receives a <see cref="DocumentEncodingContext"/> and returns the candidates for that read,
	/// as <see cref="NoBomEncodings"/> lists them, or <see langword="null"/> to use <see cref="NoBomEncodings"/>.
	/// It runs outside the store lock, on the thread that completes the read, and must not call the store.
	/// Reads of different documents call it at the same time, so it must be safe to call from several threads.
	/// </para>
	/// <para>
	/// It runs for an existing file only: a missing path has no bytes, so <see cref="NewFileFormat"/> decides,
	/// and so does a file system that returns decoded content. A byte-order mark decides the encoding
	/// whatever the returned candidates are.
	/// </para>
	/// <para>
	/// The document keeps the function. A reload that names no encoding and a conflict
	/// resolution that adopts the disk call it again with the bytes they read, so a file that another program
	/// rewrites in another encoding decodes with the candidates that suit it. Those reads also accept
	/// the no-BOM encoding that the document last decoded or wrote, after the other candidates, so the store reads
	/// back what it wrote. A reload that names an encoding, and a save or a save-as that persists another encoding
	/// without a byte-order mark, make that encoding the only candidate and end its use.
	/// </para>
	/// <para>
	/// That guarantee holds only while the document is open. A later open of the file, including the opens of
	/// the draft restorer, the workspace edit applier and the history tracker with the options of a session, calls the
	/// function with the bytes that the store wrote, and a function that returns <see langword="null"/> for them
	/// leaves <see cref="NoBomEncodings"/> in charge. <see cref="NoBomEncodings"/> must therefore list every encoding
	/// that the function can return for a file that the store reopens, or the reopen fails with the
	/// <c>InvalidEncoding</c> failure code once a character outside the other candidates was typed.
	/// </para>
	/// <para>
	/// A list that is empty or names an encoding twice fails the operation, and so does a function that throws,
	/// with the code of that operation's failed read: <c>LoadFailed</c> for an open, <c>ReadFailed</c> for a reload
	/// or a conflict resolution. An <see cref="OperationCanceledException"/> cancels the operation instead.
	/// </para>
	/// </remarks>
	public Func<DocumentEncodingContext, IReadOnlyList<TextEncoding>?>? SelectNoBomEncodings { get; init; }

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

	private static ReadOnlyCollection<TextEncoding> ValidateNoBomEncodings(IReadOnlyList<TextEncoding> value, string parameterName = nameof(NoBomEncodings))
	{
		TextFileCodec.ValidateNoBomEncodings(value, parameterName);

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
public sealed record DocumentOpenResult(DocumentOpenOutcome Outcome, DocumentSnapshot? Snapshot, DocumentOperationFailure? Failure = null)
{
	/// <summary>
	/// Whether the document is tracked after the call: it was opened (<see cref="DocumentOpenOutcome.Opened"/>) or was already
	/// open (<see cref="DocumentOpenOutcome.AlreadyOpen"/>), and the snapshot is set.
	/// </summary>
	[MemberNotNullWhen(true, nameof(Snapshot))]
	public bool Succeeded => Outcome is DocumentOpenOutcome.Opened or DocumentOpenOutcome.AlreadyOpen;
}
