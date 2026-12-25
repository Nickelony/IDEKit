using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.LanguageFeatures.Editing;

namespace Nickelony.CodeKit.Documents.Views.Editing;

/// <summary>Contains the outcome of one file operation of a workspace edit.</summary>
/// <param name="Operation">The operation that ran.</param>
/// <param name="Outcome">How the operation ended.</param>
/// <param name="Failure">
/// Explains a <see cref="ResourceOperationOutcome.Failed"/> operation; otherwise, <see langword="null"/>.
/// </param>
public sealed record ResourceOperationResult(ResourceOperation Operation, ResourceOperationOutcome Outcome, DocumentOperationFailure? Failure = null)
{
	/// <summary>
	/// The snapshot of the file before a delete or an overwriting rename removed it, or an overwriting create emptied it,
	/// which the undo of the edit writes back; <see langword="null"/> when there was no file.
	/// </summary>
	internal DocumentSnapshot? Previous { get; init; }

	/// <summary>Whether a rename or a delete found a folder.</summary>
	internal bool IsFolder { get; init; }

	/// <summary>
	/// The folders that the operation made above its target, the outermost first, which stay when the operation then fails.
	/// </summary>
	internal IReadOnlyList<string> MadeFolders { get; init; } = [];
}

/// <summary>Describes how one file operation of a workspace edit ended.</summary>
/// <remarks>
/// The enum can grow as a workspace edit learns another way for a file operation to end, so a host that switches over
/// it keeps a default branch.
/// </remarks>
public enum ResourceOperationOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The operation changed the file system, or the file system already held the state it asks for.</summary>
	Applied = 1,

	/// <summary>
	/// The operation left the file system as it was because its options
	/// ask for that: an existing target with <c>IgnoreIfExists</c>, or a missing one with <c>IgnoreIfNotExists</c>.
	/// </summary>
	Ignored = 2,

	/// <summary>The operation did not complete, so the edit stopped before its later steps.</summary>
	Failed = 3,
}
