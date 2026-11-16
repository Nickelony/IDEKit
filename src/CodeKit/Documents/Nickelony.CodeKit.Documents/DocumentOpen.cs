using System.Collections.ObjectModel;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Text;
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

	AlreadyOpen = 2,

	InvalidPath = 3,

	/// <summary>
	/// The path does not exist and the open options did not allow creating a new document
	/// (<see cref="DocumentOpenOptions.CreateIfMissing"/> is <see langword="false"/>).
	/// </summary>
	NotFound = 4,

	/// <summary>The path exists as a directory, not a file.</summary>
	/// <remarks>
	/// A directory cannot be tracked as a document: every later write or delete through the store would fail for it.
	/// </remarks>
	IsDirectory = 5,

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
	/// The open options a host uses when it has no more specific requirement: UTF-8 for a file
	/// without a byte-order mark, and a missing path opens as a new document in UTF-8 without a byte-order mark
	/// and with LF line terminators.
	/// </summary>
	public static DocumentOpenOptions Default { get; } = new();

	/// <summary>
	/// The candidate encodings, in order of preference, for an existing file that has no byte-order mark.
	/// The default is UTF-8.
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
	/// The format to use when the requested path does not exist. The default is UTF-8 without a byte-order mark
	/// and with LF line terminators.
	/// </summary>
	/// <exception cref="ArgumentException">
	/// The format asks for a byte-order mark that its encoding has none of.
	/// </exception>
	public TextFileFormat NewFileFormat
	{
		get => _newFileFormat;
		init => _newFileFormat = ValidateNewFileFormat(value);
	}

	/// <summary>
	/// <see langword="true"/> (the default) to open a missing path as a new empty document;
	/// <see langword="false"/> to report <see cref="DocumentOpenOutcome.NotFound"/> instead, which hosts that require
	/// an existing file (build tools, servers) use to surface a missing file as an error rather than as new content.
	/// </summary>
	public bool CreateIfMissing { get; init; } = true;

	private static ReadOnlyCollection<TextEncoding> ValidateNoBomEncodings(IReadOnlyList<TextEncoding> value)
	{
		TextFileCodec.ValidateCandidates(value, nameof(NoBomEncodings));

		TextEncoding[] copy = [.. value];
		return Array.AsReadOnly(copy);
	}

	private static TextFileFormat ValidateNewFileFormat(TextFileFormat value)
	{
		value.EnsureEncodable(nameof(NewFileFormat));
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
