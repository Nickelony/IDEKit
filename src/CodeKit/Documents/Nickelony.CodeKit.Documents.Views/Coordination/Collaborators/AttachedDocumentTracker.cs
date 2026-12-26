using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Documents;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>
/// Tracks the documents that have an attached view, and queues the changes of those documents in the order
/// the operations made them.
/// </summary>
/// <remarks>
/// <para>
/// The tracker has no lock of its own. The view tracker passes the lock that orders the registrations,
/// every member requires the caller to hold it, and a debug build asserts that. A change is queued under the lock
/// that changes the registrations, so the queue order is the operation order.
/// </para>
/// <para>
/// A document is keyed by its document key, which a rename keeps. The attachment that first uses a key queues its open,
/// and the detachment of its last attachment queues its close, so the queue holds one open, then the content changes,
/// renames and saves, then one close for each attachment of a document. A snapshot changes an attached document
/// only when its version is newer than the tracked one, so a late operation cannot move the document backwards.
/// </para>
/// </remarks>
internal sealed class AttachedDocumentTracker
{
	private readonly object _syncRoot;
	private readonly Dictionary<DocumentKey, AttachedDocumentEntry> _documents = [];
	private readonly Queue<AttachedDocumentChangedEventArgs> _pendingChanges = new();

	/// <param name="syncRoot">The coordinator's lock, held by the caller of every member.</param>
	internal AttachedDocumentTracker(object syncRoot) => _syncRoot = syncRoot;

	/// <summary>
	/// Hears of each change as it is queued, under the lock and in the flow of the operation that made it. Another
	/// operation can raise the change.
	/// </summary>
	internal Action<AttachedDocumentChangedEventArgs>? ChangeQueued { get; set; }

	/// <summary>Determines whether a change waits to be raised.</summary>
	internal bool HasPendingChanges
	{
		get
		{
			AssertLockHeld();
			return _pendingChanges.Count > 0;
		}
	}

	/// <summary>Returns the newest snapshot the tracker holds of each attached document.</summary>
	internal DocumentSnapshot[] GetSnapshots()
	{
		AssertLockHeld();
		return [.. _documents.Values.Select(document => document.Snapshot)];
	}

	/// <summary>
	/// Counts one more view for the document of a snapshot, and queues the open of a document the tracker did not hold.
	/// </summary>
	/// <param name="snapshot">The snapshot of the document the view opened.</param>
	internal void Attach(DocumentSnapshot snapshot)
	{
		AssertLockHeld();

		if (_documents.TryGetValue(snapshot.DocumentKey, out AttachedDocumentEntry? document))
		{
			document.ViewCount++;
			Advance(document, snapshot);

			return;
		}

		_documents.Add(snapshot.DocumentKey, new AttachedDocumentEntry(snapshot));
		Queue(new AttachedDocumentChangedEventArgs(AttachedDocumentChangeKind.Opened, snapshot, oldDocumentUri: null));
	}

	/// <summary>Counts one view fewer for a document, and queues the close of a document that has none left.</summary>
	/// <param name="documentKey">The key of the document the view was attached to.</param>
	internal void Detach(DocumentKey documentKey)
	{
		AssertLockHeld();

		if (!_documents.TryGetValue(documentKey, out AttachedDocumentEntry? document) || --document.ViewCount > 0)
			return;

		_documents.Remove(documentKey);
		Queue(new AttachedDocumentChangedEventArgs(AttachedDocumentChangeKind.Closed, document.Snapshot, oldDocumentUri: null));
	}

	/// <summary>
	/// Moves an attached document to a snapshot an operation produced, and queues its content change or its rename.
	/// </summary>
	/// <param name="snapshot">A snapshot the store returned.</param>
	/// <remarks>
	/// A snapshot of a document without an attached view, or one that is not newer
	/// than the tracked one, changes nothing.
	/// </remarks>
	internal void Observe(DocumentSnapshot snapshot)
	{
		AssertLockHeld();

		if (_documents.TryGetValue(snapshot.DocumentKey, out AttachedDocumentEntry? document))
			Advance(document, snapshot);
	}

	/// <summary>
	/// Moves an attached document to a snapshot an operation produced after it wrote the logical text to the file,
	/// and queues the save.
	/// </summary>
	/// <param name="snapshot">A snapshot the store returned.</param>
	/// <param name="forcedWrite">
	/// Whether the operation wrote the file even though the saved version did not move, as a conflict resolution
	/// in favor of the logical text does.
	/// </param>
	/// <remarks>
	/// A save that wrote moves the saved version past the one the tracker holds, or brings a file into existence,
	/// whereas a save of a clean document writes nothing and queues no Saved change. A write that leaves unsaved changes,
	/// or whose snapshot is older than the tracked one, queues no Saved change either, because the file then holds a text
	/// other than the one the document carries. Those saves queue the quiet notice of
	/// <see cref="AttachedDocumentChangedEventArgs.IsQuietSave"/>.
	/// </remarks>
	internal void ObserveWrite(DocumentSnapshot snapshot, bool forcedWrite)
	{
		AssertLockHeld();

		if (!_documents.TryGetValue(snapshot.DocumentKey, out AttachedDocumentEntry? document))
			return;

		DocumentSnapshot previous = document.Snapshot;
		bool wroteFile = forcedWrite || snapshot.SavedVersion > previous.SavedVersion || (!previous.ExistsOnDisk && snapshot.ExistsOnDisk);

		Advance(document, snapshot);

		// A save moves the saved version and leaves the version of the text, so the observation above kept the older snapshot.
		if (!wroteFile || snapshot.IsDirty || snapshot.Version != document.Snapshot.Version)
		{
			Queue(
				new AttachedDocumentChangedEventArgs(AttachedDocumentChangeKind.Saved, snapshot, oldDocumentUri: null) { IsQuietSave = true }
			);

			return;
		}

		document.Snapshot = snapshot;
		Queue(new AttachedDocumentChangedEventArgs(AttachedDocumentChangeKind.Saved, snapshot, oldDocumentUri: null));
	}

	/// <summary>Notes whose typing the text of an attached document holds, until its text changes again.</summary>
	/// <param name="snapshot">The snapshot that the publication of the typing made.</param>
	/// <param name="typing">The typing, or <see langword="null"/> when the view did not say.</param>
	internal void NoteTyping(DocumentSnapshot snapshot, DocumentTypingContext? typing)
	{
		AssertLockHeld();

		if (_documents.TryGetValue(snapshot.DocumentKey, out AttachedDocumentEntry? document) && document.Snapshot.Version == snapshot.Version)
			document.Typing = typing;
	}

	/// <summary>Finds whose typing the text of a snapshot holds, which only the newest snapshot of a document tells.</summary>
	/// <param name="snapshot">The snapshot that a view takes over.</param>
	internal DocumentTypingContext? FindTyping(DocumentSnapshot snapshot)
	{
		AssertLockHeld();

		return _documents.TryGetValue(snapshot.DocumentKey, out AttachedDocumentEntry? document) && document.Snapshot.Version == snapshot.Version
			? document.Typing
			: null;
	}

	/// <summary>Queues the notice that a view of an attached document holds edits it has not published.</summary>
	/// <param name="documentKey">The key of the document the view is attached to.</param>
	internal void NoteEdited(DocumentKey documentKey)
	{
		AssertLockHeld();

		if (_documents.TryGetValue(documentKey, out AttachedDocumentEntry? document))
			Queue(new AttachedDocumentChangedEventArgs(AttachedDocumentChangeKind.Edited, document.Snapshot, oldDocumentUri: null));
	}

	/// <summary>Queues the close of every attached document and forgets them all.</summary>
	internal void CloseAll()
	{
		AssertLockHeld();

		foreach (AttachedDocumentEntry document in _documents.Values)
			Queue(new AttachedDocumentChangedEventArgs(AttachedDocumentChangeKind.Closed, document.Snapshot, oldDocumentUri: null));

		_documents.Clear();
	}

	/// <summary>Takes the oldest change that waits to be raised.</summary>
	/// <param name="change">Receives the change, or <see langword="null"/> when none waits.</param>
	internal bool TryTakeChange([NotNullWhen(true)] out AttachedDocumentChangedEventArgs? change)
	{
		AssertLockHeld();
		return _pendingChanges.TryDequeue(out change);
	}

	// The store raises the version of a document on every change of its text, its file format or its id, so the newest version always carries
	// each of them. A change of the file format alone is a content change with the same text, because a consumer that numbers the text by
	// version needs the new version.
	private void Advance(AttachedDocumentEntry document, DocumentSnapshot snapshot)
	{
		DocumentSnapshot previous = document.Snapshot;

		if (snapshot.Version <= previous.Version)
			return;

		document.Snapshot = snapshot;

		// A rename and a change of the file format leave the text, so it still holds the typing of whoever typed it.
		if (!string.Equals(previous.Content, snapshot.Content, StringComparison.Ordinal))
			document.Typing = null;

		if (!string.Equals(previous.DocumentUri.ToString(), snapshot.DocumentUri.ToString(), StringComparison.Ordinal))
			Queue(new AttachedDocumentChangedEventArgs(AttachedDocumentChangeKind.Renamed, snapshot, previous.DocumentUri));
		else if (previous.FileFormat != snapshot.FileFormat || !string.Equals(previous.Content, snapshot.Content, StringComparison.Ordinal))
			Queue(new AttachedDocumentChangedEventArgs(AttachedDocumentChangeKind.ContentChanged, snapshot, oldDocumentUri: null));
	}

	private void Queue(AttachedDocumentChangedEventArgs change)
	{
		ChangeQueued?.Invoke(change);
		_pendingChanges.Enqueue(change);
	}

	[Conditional("DEBUG")]
	private void AssertLockHeld() => Debug.Assert(Monitor.IsEntered(_syncRoot), "The caller must hold the coordinator's lock.");
}
