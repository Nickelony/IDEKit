using Nickelony.CodeKit.Documents;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>Provides one change of a document that has an attached view.</summary>
public sealed class AttachedDocumentChangedEventArgs : EventArgs
{
	/// <param name="kind">The kind of change.</param>
	/// <param name="snapshot">The snapshot of the document after the change.</param>
	/// <param name="oldDocumentUri">
	/// The URI the document had before a rename, or <see langword="null"/> for any other change.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="oldDocumentUri"/> is <see langword="null"/> for a rename, or set for another change.
	/// </exception>
	public AttachedDocumentChangedEventArgs(AttachedDocumentChangeKind kind, DocumentSnapshot snapshot, DocumentUri? oldDocumentUri)
	{
		ArgumentNullException.ThrowIfNull(snapshot);

		if (kind == AttachedDocumentChangeKind.Renamed != (oldDocumentUri is not null))
			throw new ArgumentException("A rename names the old document URI, and no other change does.", nameof(oldDocumentUri));

		Kind = kind;
		Snapshot = snapshot;
		OldDocumentUri = oldDocumentUri;
	}

	/// <summary>
	/// The kind of change that the event reports, as <see cref="AttachedDocumentChangeKind"/> classifies it.
	/// </summary>
	public AttachedDocumentChangeKind Kind { get; }

	/// <summary>
	/// The snapshot of the document after the change; a close carries the last snapshot the coordinator saw.
	/// </summary>
	public DocumentSnapshot Snapshot { get; }

	/// <summary>The URI the document had before a rename, or <see langword="null"/> for any other change.</summary>
	public DocumentUri? OldDocumentUri { get; }

	/// <summary>
	/// Whether this is no change but the end of a save that reports none, which only the undo histories hear of: the
	/// file held the text already, or the document changed while the file was written.
	/// </summary>
	internal bool IsQuietSave { get; init; }
}
