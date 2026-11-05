namespace Nickelony.Toolkit.WorkspaceState;

/// <summary>Classifies how a write or an update of a state file ended.</summary>
public enum WorkspaceStateWriteOutcome
{
	/// <summary>No outcome was recorded; a default-constructed result does not describe a completed write.</summary>
	Unknown = 0,

	/// <summary>The file holds the complete new content.</summary>
	Written,

	/// <summary>
	/// An update changed nothing: it declined to change the document, or what it produced equals the content of the file, so nothing was published.
	/// </summary>
	Unchanged,

	/// <summary>
	/// The file was not written, and <see cref="WorkspaceStateWriteResult.Exception"/> says why. An update fails this way when the file exists
	/// but does not decode, and then leaves it untouched. Otherwise the file holds the content it held before.
	/// </summary>
	Failed,

	/// <summary>The token was canceled before the file was touched.</summary>
	Canceled,

	/// <summary>
	/// The publish raised an error that does not say whether it took effect, so a read tells what the file holds. When the replace removed the old
	/// file and the new content could not be moved onto it, the store keeps the content beside the file as <c>{name}.recovered</c>, and a read
	/// of a missing file reads it instead, so a later save starts from the entries that it holds and removes it.
	/// </summary>
	PublishStateUnknown,
}

/// <summary>Contains the outcome of a write or an update of a state file.</summary>
/// <param name="Outcome">How the write ended.</param>
/// <param name="Exception">
/// The error that ended a <see cref="WorkspaceStateWriteOutcome.Failed"/> or <see cref="WorkspaceStateWriteOutcome.PublishStateUnknown"/> write;
/// the message of an unknown publish names the file that holds the new content.
/// </param>
public sealed record WorkspaceStateWriteResult(WorkspaceStateWriteOutcome Outcome, Exception? Exception = null);
