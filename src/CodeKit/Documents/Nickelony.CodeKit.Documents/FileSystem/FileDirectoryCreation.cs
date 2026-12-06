using Nickelony.CodeKit.Documents.Failures;

namespace Nickelony.CodeKit.Documents.FileSystem;

/// <summary>Describes the outcome of creating a folder.</summary>
/// <remarks>
/// The set can grow in a minor release, so a host that switches over it keeps a default branch,
/// and a member it does not know counts as not done.
/// </remarks>
public enum FileDirectoryCreationOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The folder did not exist before the operation and exists after it.</summary>
	Created = 1,

	/// <summary>The folder existed before the operation, so nothing changed.</summary>
	AlreadyExists = 2,

	/// <summary>
	/// The folder was not created because of an unexpected error, or because the path exists as a file.
	/// </summary>
	CreateFailed = 3,

	/// <summary>The token was canceled before the folder was created.</summary>
	Canceled = 4,
}

/// <summary>Contains the outcome of creating a folder.</summary>
/// <param name="Outcome">The creation outcome.</param>
/// <param name="Failure">Explains a failed operation, when one occurred.</param>
public sealed record FileDirectoryCreationResult(FileDirectoryCreationOutcome Outcome, DocumentOperationFailure? Failure = null);
