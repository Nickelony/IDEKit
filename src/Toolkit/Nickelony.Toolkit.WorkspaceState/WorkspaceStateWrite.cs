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
	/// The file was not written, and <see cref="WorkspaceStateWriteResult.Exception"/> says why. An update fails this way when the file exists but
	/// does not decode, and then leaves it untouched. Otherwise the file holds the content it held before, except after a publish that raised an
	/// error of unknown effect, where a read tells what it holds.
	/// </summary>
	Failed,

	/// <summary>The token was canceled before the file was touched.</summary>
	Canceled,
}

/// <summary>Contains the outcome of a write or an update of a state file.</summary>
/// <param name="Outcome">How the write ended.</param>
/// <param name="Exception">The error that ended a <see cref="WorkspaceStateWriteOutcome.Failed"/> write.</param>
public sealed record WorkspaceStateWriteResult(WorkspaceStateWriteOutcome Outcome, Exception? Exception = null);
