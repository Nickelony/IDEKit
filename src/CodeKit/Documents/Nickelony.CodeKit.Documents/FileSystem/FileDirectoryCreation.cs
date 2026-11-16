using Nickelony.CodeKit.Documents.Failures;

namespace Nickelony.CodeKit.Documents.FileSystem;

/// <summary>Describes the outcome of creating a directory.</summary>
public enum FileDirectoryCreationOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The directory did not exist before the operation and exists after it.</summary>
	Created = 1,

	/// <summary>The directory existed before the operation, so nothing changed.</summary>
	AlreadyExists = 2,

	/// <summary>
	/// The directory was not created because of an unexpected error, or because the path exists as a file.
	/// </summary>
	CreateFailed = 3,

	Canceled = 4,
}

/// <summary>Contains the outcome of creating a directory.</summary>
/// <param name="Outcome">The creation outcome.</param>
/// <param name="Failure">Explains a failed operation, when one occurred.</param>
public sealed record FileDirectoryCreationResult(FileDirectoryCreationOutcome Outcome, DocumentOperationFailure? Failure = null);
