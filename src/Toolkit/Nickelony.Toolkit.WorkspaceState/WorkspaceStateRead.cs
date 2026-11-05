namespace Nickelony.Toolkit.WorkspaceState;

/// <summary>Classifies how a read of a state file ended.</summary>
/// <remarks>
/// A read never changes the file, so every member leaves the file as it was.
/// </remarks>
public enum WorkspaceStateReadOutcome
{
	/// <summary>No outcome was recorded; a default-constructed result does not describe a completed read.</summary>
	Unknown = 0,

	/// <summary>The file was read and, for a typed read, decoded to a document.</summary>
	Read,

	/// <summary>The file does not exist, so the workspace holds no such state yet.</summary>
	Missing,

	/// <summary>
	/// The file exists, but it could not be read or does not decode to the requested document, for example because another version of the host wrote
	/// it in a form this one does not know.
	/// </summary>
	Failed,

	/// <summary>The token was canceled before the read finished.</summary>
	Canceled,
}

/// <summary>Contains the outcome of a read of a state file and, when it succeeded, the content.</summary>
/// <typeparam name="T">The content: the bytes of the file, or the document that a typed read decoded.</typeparam>
/// <param name="Outcome">How the read ended.</param>
/// <param name="Value">
/// The content of the file; <see langword="default"/> unless <paramref name="Outcome"/> is <see cref="WorkspaceStateReadOutcome.Read"/>.
/// </param>
/// <param name="Exception">The error that ended a <see cref="WorkspaceStateReadOutcome.Failed"/> read.</param>
public sealed record WorkspaceStateReadResult<T>(WorkspaceStateReadOutcome Outcome, T? Value = default, Exception? Exception = null);
