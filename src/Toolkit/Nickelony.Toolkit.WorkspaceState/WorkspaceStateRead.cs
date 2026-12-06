namespace Nickelony.Toolkit.WorkspaceState;

/// <summary>Classifies how a read of a state file ended.</summary>
/// <remarks>
/// A read never changes the file, so every member leaves the file as it was. The enum can grow, so a host that switches over it
/// keeps a default branch and treats a member it does not know as <see cref="Failed"/>.
/// </remarks>
public enum WorkspaceStateReadOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The file was read and, for a typed read, decoded to a document.</summary>
	Read = 1,

	/// <summary>The file does not exist, so the workspace holds no such state yet.</summary>
	Missing = 2,

	/// <summary>The file exists but could not be read.</summary>
	/// <remarks>
	/// <see cref="WorkspaceStateReadResult{T}.Exception"/> is an I/O or access failure, or the error of a file past the size
	/// bound of <see cref="WorkspaceStateStore.ReadAsync(string, CancellationToken)"/>. The file may be fine, so a host does
	/// not reset it on this outcome.
	/// </remarks>
	Failed = 3,

	/// <summary>The token was canceled before the read finished.</summary>
	Canceled = 4,

	/// <summary>
	/// The file was read, but it is not valid JSON for the requested document or holds the JSON value <c>null</c>.
	/// </summary>
	/// <remarks>
	/// <see cref="WorkspaceStateReadResult{T}.Exception"/> is the <see cref="System.Text.Json.JsonException"/>. The file is
	/// damaged or was written in a form this version does not know, such as by another version of the host, so a host that
	/// resets state starts here. A read of the bytes never ends this way, because it decodes nothing.
	/// </remarks>
	Undecodable = 5,
}

/// <summary>Contains the outcome of a read of a state file and, when it succeeded, the content.</summary>
/// <typeparam name="T">The content: the bytes of the file, or the document that a typed read decoded.</typeparam>
/// <param name="Outcome">How the read ended.</param>
/// <param name="Value">
/// The content of the file; <see langword="default"/> unless <paramref name="Outcome"/>
/// is <see cref="WorkspaceStateReadOutcome.Read"/>.
/// </param>
/// <param name="Exception">
/// The error that ended a <see cref="WorkspaceStateReadOutcome.Failed"/> or <see cref="WorkspaceStateReadOutcome.Undecodable"/> read.
/// </param>
public sealed record WorkspaceStateReadResult<T>(WorkspaceStateReadOutcome Outcome, T? Value = default, Exception? Exception = null);
