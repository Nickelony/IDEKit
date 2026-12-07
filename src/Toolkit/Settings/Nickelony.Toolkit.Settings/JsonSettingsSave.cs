using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.Toolkit.Settings;

/// <summary>How the save of a settings file ended.</summary>
/// <remarks>
/// The enum can grow as the store learns another way to end a save, so a host that switches over it keeps a default branch.
/// </remarks>
public enum JsonSettingsSaveOutcome
{
	/// <summary>No operation returns this value; a result built without an outcome reads as unknown.</summary>
	Unknown = 0,

	/// <summary>The file holds the new document.</summary>
	Saved = 1,

	/// <summary>
	/// The store holds a rejected file, so the save wrote nothing and the file is as the user left it.
	/// </summary>
	Rejected = 2,

	/// <summary>The token canceled the save before the file was replaced, so the file holds the old document.</summary>
	Canceled = 3,

	/// <summary>The write failed, so the file is as it was and the store keeps the old document.</summary>
	/// <remarks>
	/// A write whose final replace raised an error of unknown effect ends as <see cref="Failed"/> when the store reads the
	/// file back and finds the old bytes; only a file that cannot be read back, or that holds neither document, ends as
	/// <see cref="PublishStateUnknown"/>.
	/// </remarks>
	Failed = 4,

	/// <summary>
	/// The file changed since the store last read or wrote it, so the save wrote nothing and left the file
	/// as the other writer left it.
	/// </summary>
	/// <remarks>
	/// The store reloads the file, holds what it read, and raises <c>Changed</c>, so the caller applies its edit
	/// to the reloaded document and saves again, or calls <c>Update</c> again. A reload that the token canceled raises
	/// nothing and keeps <see cref="JsonSettingsStore{T}.Current"/> as it was.
	/// </remarks>
	Conflict = 5,

	/// <summary>
	/// The file changed after the store last read or wrote it, and the save wrote the merge of the document
	/// with the file, as <see cref="JsonSettingsConflictPolicy.Merge"/> says.
	/// </summary>
	/// <remarks>
	/// The store holds the merged document and raises <c>Changed</c> with it, so the caller reads
	/// <see cref="JsonSettingsStore{T}.Current"/> and not the document it passed.
	/// </remarks>
	Merged = 6,

	/// <summary>
	/// The final replace of the file raised an error that does not say whether it took effect, and the store read the
	/// file back and could not tell which document it holds; the store keeps the old document.
	/// </summary>
	/// <remarks>
	/// A file that holds the new bytes ends the save as <see cref="Saved"/> (or <see cref="Merged"/>), and one that holds
	/// the old bytes ends it as <see cref="Failed"/>, so this outcome means the read-back failed or another writer replaced
	/// the file. The next save ends as <see cref="Conflict"/>, or merges under <see cref="JsonSettingsConflictPolicy.Merge"/>,
	/// when the file did change.
	/// <see cref="JsonSettingsSaveResult.Exception"/> names the error, as
	/// <see cref="AtomicWriteOutcome.PublishStateUnknown"/> describes it.
	/// </remarks>
	PublishStateUnknown = 7,
}

/// <summary>How a save ended, and why when it did not save.</summary>
/// <param name="Outcome">How the save ended.</param>
/// <param name="RejectionReason">
/// Why the file is rejected: the outcome is <see cref="JsonSettingsSaveOutcome.Rejected"/>,
/// or it is <see cref="JsonSettingsSaveOutcome.Conflict"/> and the changed file cannot be read
/// as the document; otherwise, <see langword="null"/>.
/// </param>
/// <param name="Exception">
/// The exception of a write that ended as <see cref="JsonSettingsSaveOutcome.Failed"/> or
/// <see cref="JsonSettingsSaveOutcome.PublishStateUnknown"/>, or of the unreadable file that ended a conflict; otherwise,
/// <see langword="null"/>.
/// </param>
public sealed record JsonSettingsSaveResult(JsonSettingsSaveOutcome Outcome, string? RejectionReason = null, Exception? Exception = null);
