using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Failures;

/// <summary>Lists the stable failure codes produced by document operations.</summary>
/// <remarks>
/// <see cref="DocumentOperationFailure.Code"/> carries one of these values for store failures. A custom file-system
/// implementation reports its own failures with the codes that describe its operation, reusing these spellings
/// where they fit. The set is open: the library raises only the codes listed here, but a later release can add one
/// and a failure that a host builds can carry a code of its own, so a host that branches on a code keeps a default
/// branch. <see cref="DocumentOperationFailure.FromException"/> applies the rule that the store uses to classify an exception.
/// </remarks>
public static class DocumentOperationFailureCodes
{
	/// <summary>The document could not be loaded from disk when it was opened.</summary>
	public const string LoadFailed = "LoadFailed";

	/// <summary>The write did not complete; the failure's message says why.</summary>
	public const string WriteFailed = "WriteFailed";

	/// <summary>The document could not be read from disk during a reload or conflict resolution.</summary>
	public const string ReadFailed = "ReadFailed";

	/// <summary>A path exists as a folder where the operation requires a file.</summary>
	public const string IsDirectory = "IsDirectory";

	/// <summary>A path exists as a file where the operation requires a folder.</summary>
	public const string NotDirectory = "NotDirectory";

	/// <summary>The disk file changed in a way that conflicts with the caller's expectation.</summary>
	public const string ExternalFileConflict = "ExternalFileConflict";

	/// <summary>The file content is not valid for the selected encoding.</summary>
	/// <remarks>
	/// A decode failure and an encode failure both report this code with the failing operation's own outcome, so a host
	/// can distinguish an encoding problem from an I/O problem.
	/// </remarks>
	public const string InvalidEncoding = "InvalidEncoding";

	/// <summary>The file is binary, so no text encoding decodes it.</summary>
	/// <remarks>
	/// An open, a reload and a conflict resolution report it when <see cref="TextFileCodec.LooksBinary"/> takes
	/// the bytes for a binary file, and nothing is tracked or changed. The store has no document for bytes, so a host
	/// that shows a binary file opens it with its own viewer.
	/// </remarks>
	public const string BinaryFile = "BinaryFile";

	/// <summary>The move did not complete; the failure's message says why.</summary>
	public const string MoveFailed = "MoveFailed";

	/// <summary>
	/// The move failed and its final state could not be established; for example, a case-only move whose rollback move
	/// also failed.
	/// </summary>
	public const string MoveStateUnknown = "MoveStateUnknown";

	/// <summary>The delete did not complete; the failure's message says why.</summary>
	public const string DeleteFailed = "DeleteFailed";

	/// <summary>
	/// A folder could not be created for a reason other than a permission failure or a file at the path.
	/// </summary>
	public const string CreateDirectoryFailed = "CreateDirectoryFailed";

	/// <summary>
	/// A file or folder could not be accessed because of a permission failure, reported by the read, write, move,
	/// and delete paths in place of the generic failure code.
	/// </summary>
	public const string AccessDenied = "AccessDenied";

	/// <summary>A move or save-as destination already exists.</summary>
	public const string DestinationExists = "DestinationExists";

	/// <summary>The replacement may have completed, but its final state could not be established.</summary>
	public const string ReplacementStateUnknown = "ReplacementStateUnknown";

	/// <summary>The operation was canceled.</summary>
	public const string Canceled = "Canceled";

	/// <summary>
	/// A reload asked for an encoding, but the file system returned decoded content, so there are no bytes to decode.
	/// </summary>
	/// <remarks>
	/// A custom file system that decodes inside its read must return the bytes for a document to be reopened
	/// with an encoding.
	/// </remarks>
	public const string EncodingNotApplicable = "EncodingNotApplicable";

	/// <summary>
	/// The process cannot resolve an encoding that the operation needs, typically because no code-page provider
	/// is registered.
	/// </summary>
	/// <remarks>
	/// An open, a reload, a conflict resolution and a save report it in place of <see cref="InvalidEncoding"/>
	/// when the encoding cannot be resolved at all. Registering the provider recovers, because nothing is cached
	/// for the failure.
	/// </remarks>
	public const string EncodingUnavailable = "EncodingUnavailable";
}
