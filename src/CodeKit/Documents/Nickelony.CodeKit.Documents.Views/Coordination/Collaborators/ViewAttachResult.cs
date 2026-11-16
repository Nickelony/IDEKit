using Nickelony.CodeKit.Documents;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

// The state the attach path branches on after the dispatched registration step: the view's own open
// result, its id, and what the registration did.
internal readonly struct ViewAttachResult
{
	private ViewAttachResult(
		DocumentViewOpenResult? openResult,
		string? viewId,
		bool alreadyRegistered,
		bool closeDuplicateAttachment,
		ViewEntry? entry,
		DocumentSnapshot? snapshot,
		bool documentUntracked = false,
		bool viewOpened = false,
		bool isCanceled = false
	)
	{
		IsCanceled = isCanceled;
		OpenResult = openResult;
		ViewId = viewId;
		AlreadyRegistered = alreadyRegistered;
		CloseDuplicateAttachment = closeDuplicateAttachment;
		Entry = entry;
		Snapshot = snapshot;
		DocumentUntracked = documentUntracked;
		ViewOpened = viewOpened;
	}

	// The result of the view's own open, which is null exactly when the attach was not admitted or the document was untracked.
	internal DocumentViewOpenResult? OpenResult { get; }

	internal string? ViewId { get; }

	internal bool AlreadyRegistered { get; }

	internal bool CloseDuplicateAttachment { get; }

	// The store did not track the opened document instance at the registration.
	internal bool DocumentUntracked { get; }

	// The view opened before the registration found the document untracked, so the attach closes it.
	internal bool ViewOpened { get; }

	// The entry this attach created, which is null unless the view was registered.
	internal ViewEntry? Entry { get; }

	// The snapshot the view opened with, which is null unless the view was registered.
	internal DocumentSnapshot? Snapshot { get; }

	internal bool Registered => Entry is not null;

	// The caller canceled its token while the attach waited for the view; the attach has already closed the view, or never opened it.
	internal bool IsCanceled { get; }

	internal static ViewAttachResult Canceled()
	{
		return new(
			openResult: null,
			viewId: null,
			alreadyRegistered: false,
			closeDuplicateAttachment: false,
			entry: null,
			snapshot: null,
			isCanceled: true
		);
	}

	// The view was already registered, so its open never ran.
	internal static ViewAttachResult NotAdmitted() =>
		new(openResult: null, viewId: null, alreadyRegistered: true, closeDuplicateAttachment: false, entry: null, snapshot: null);

	// The store stopped tracking the opened document instance before the registration. The view was not opened unless its open completed later.
	internal static ViewAttachResult Untracked(bool viewOpened)
	{
		return new(
			openResult: null,
			viewId: null,
			alreadyRegistered: false,
			closeDuplicateAttachment: false,
			entry: null,
			snapshot: null,
			documentUntracked: true,
			viewOpened
		);
	}

	// The view opened but the attach stops before registration, because the view rejected the document or reported no usable id.
	internal static ViewAttachResult Unregistered(DocumentViewOpenResult openResult, string? viewId) =>
		new(openResult, viewId, alreadyRegistered: false, closeDuplicateAttachment: false, entry: null, snapshot: null);

	// The view opened, and the same instance or the same id was registered meanwhile.
	internal static ViewAttachResult Duplicate(DocumentViewOpenResult openResult, string viewId, bool closeDuplicateAttachment) =>
		new(openResult, viewId, alreadyRegistered: true, closeDuplicateAttachment, entry: null, snapshot: null);

	internal static ViewAttachResult Created(DocumentViewOpenResult openResult, string viewId, ViewEntry entry, DocumentSnapshot snapshot) =>
		new(openResult, viewId, alreadyRegistered: false, closeDuplicateAttachment: false, entry, snapshot);
}
