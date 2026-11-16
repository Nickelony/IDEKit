namespace Nickelony.Toolkit.Settings;

/// <summary>What a save does when the file changed since the store last read or wrote it.</summary>
/// <remarks>
/// The policy decides what a load does with a file whose version
/// is newer than the store's: <see cref="Refuse"/> rejects it, because a save would drop what this build does not know,
/// and <see cref="Merge"/> reads it and keeps the rest on every save.
/// </remarks>
public enum JsonDocumentConflictPolicy
{
	/// <summary>
	/// The save writes nothing and ends as <see cref="JsonDocumentSaveOutcome.Conflict"/>, and the store reloads
	/// the file.
	/// </summary>
	Refuse = 0,

	/// <summary>
	/// The save merges the document with the file, property by property,
	/// and ends as <see cref="JsonDocumentSaveOutcome.Merged"/>; a property that the file holds and the document
	/// does not know stays in the file.
	/// </summary>
	Merge = 1,
}
