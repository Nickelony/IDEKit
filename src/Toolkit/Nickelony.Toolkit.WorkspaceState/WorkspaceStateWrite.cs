namespace Nickelony.Toolkit.WorkspaceState;

/// <summary>Classifies how a write or an update of a state file ended.</summary>
/// <remarks>
/// The enum can grow, so a host that switches over it keeps a default branch and treats a member it does not know as
/// <see cref="Failed"/>.
/// </remarks>
public enum WorkspaceStateWriteOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The file holds the complete new content.</summary>
	Written = 1,

	/// <summary>
	/// An update changed nothing: it declined to change the document, or what it produced equals the content
	/// of the file, so nothing was published.
	/// </summary>
	Unchanged = 2,

	/// <summary>The file was not written, and <see cref="WorkspaceStateWriteResult.Exception"/> says why.</summary>
	/// <remarks>
	/// The file holds the content it held before. An update fails this way when the file exists but could not be read, and
	/// then leaves it untouched. Content past the size bound of
	/// <see cref="WorkspaceStateStore.WriteAsync(string, ReadOnlyMemory{byte}, CancellationToken)"/> fails this way too, with an
	/// <see cref="IOException"/>, and nothing is published.
	/// </remarks>
	Failed = 3,

	/// <summary>The token was canceled before the file was touched.</summary>
	Canceled = 4,

	/// <summary>
	/// The publish raised an error that does not say whether it took effect, so a read tells what the file holds.
	/// </summary>
	/// <remarks>
	/// When the replace removed the old file and the new content could not be moved onto it, the store keeps
	/// the content beside the file as <c>{name}.recovered</c>. A read of a missing file reads it instead, so a later
	/// save starts from the entries that it holds and removes it.
	/// </remarks>
	PublishStateUnknown = 5,

	/// <summary>
	/// An update found a file that was read but is not valid JSON for the document or holds the JSON value <c>null</c>, so
	/// the callback did not run.
	/// </summary>
	/// <remarks>
	/// <see cref="WorkspaceStateWriteResult.Exception"/> is the <see cref="System.Text.Json.JsonException"/>, and the file
	/// stays as it was. A host that resets damaged state writes the file with
	/// <see cref="WorkspaceStateStore.WriteAsync(string, ReadOnlyMemory{byte}, CancellationToken)"/>. A write never ends this
	/// way, because it reads nothing.
	/// </remarks>
	Undecodable = 6,
}

/// <summary>Contains the outcome of a write or an update of a state file.</summary>
/// <param name="Outcome">How the write ended.</param>
/// <param name="Exception">
/// The error that ended a <see cref="WorkspaceStateWriteOutcome.Failed"/>, <see cref="WorkspaceStateWriteOutcome.Undecodable"/>
/// or <see cref="WorkspaceStateWriteOutcome.PublishStateUnknown"/> write; the message of an unknown publish names
/// the file that holds the new content.
/// </param>
public sealed record WorkspaceStateWriteResult(WorkspaceStateWriteOutcome Outcome, Exception? Exception = null)
{
	/// <summary>
	/// Whether the write or the update did what it was asked to: the outcome
	/// is <see cref="WorkspaceStateWriteOutcome.Written"/>, which published the new content,
	/// or <see cref="WorkspaceStateWriteOutcome.Unchanged"/>, which found nothing to publish.
	/// </summary>
	public bool Succeeded => Outcome is WorkspaceStateWriteOutcome.Written or WorkspaceStateWriteOutcome.Unchanged;
}
