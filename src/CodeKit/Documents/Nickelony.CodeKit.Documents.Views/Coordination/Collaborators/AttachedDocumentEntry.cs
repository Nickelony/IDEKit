using Nickelony.CodeKit.Documents;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>
/// Tracks one document that has an attached view: how many views it has and the newest snapshot the coordinator saw.
/// </summary>
/// <remarks>
/// Instances are only read and written under the tracker lock.
/// </remarks>
internal sealed class AttachedDocumentEntry(DocumentSnapshot snapshot)
{
	internal int ViewCount { get; set; } = 1;
	internal DocumentSnapshot Snapshot { get; set; } = snapshot;

	/// <summary>
	/// Whose typing the publication put into the text, or <see langword="null"/> when no publication made the text.
	/// </summary>
	internal DocumentTypingContext? Typing { get; set; }
}
