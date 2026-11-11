using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.Toolkit.Settings;

/// <summary>How the save of a settings file ended.</summary>
public enum JsonDocumentSaveOutcome
{
	/// <summary>No operation returns this value; a result built without an outcome reads as unknown.</summary>
	Unknown = 0,

	/// <summary>The file holds the new document.</summary>
	Saved = 1,

	/// <summary>The store holds a rejected file, so the save wrote nothing and the file is as the user left it.</summary>
	Rejected = 2,

	/// <summary>The token canceled the save before the file was replaced, so the file holds the old document.</summary>
	Canceled = 3,

	/// <summary>
	/// The write failed, so the store keeps the old document; the file holds the old one unless the final replace failed,
	/// as <see cref="AtomicWriteOutcome.PublishStateUnknown"/> says.
	/// </summary>
	Failed = 4,
}

/// <summary>How a save ended, and why when it did not save.</summary>
/// <param name="Outcome">How the save ended.</param>
/// <param name="RejectionReason">
/// Why the file is rejected, or <see langword="null"/> unless the outcome is <see cref="JsonDocumentSaveOutcome.Rejected"/>.
/// </param>
/// <param name="Exception">The exception of a failed write, or <see langword="null"/> when there was none.</param>
public sealed record JsonDocumentSaveResult(JsonDocumentSaveOutcome Outcome, string? RejectionReason = null, Exception? Exception = null);
