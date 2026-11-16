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
	/// The save merges the document with the file, property by property, and keeps a property the document
	/// does not know in the file.
	/// </summary>
	/// <remarks>
	/// The save ends as <see cref="JsonDocumentSaveOutcome.Merged"/> when it took
	/// something from a changed file, and as <see cref="JsonDocumentSaveOutcome.Saved"/> over an unchanged file.
	/// It still ends as <see cref="JsonDocumentSaveOutcome.Conflict"/> when the file cannot be read, holds a value
	/// the document cannot take, or is replaced by another writer on every attempt of the merge.
	/// </remarks>
	Merge = 1,
}
