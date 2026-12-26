using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.Toolkit.AsyncCoordination.Teardown;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>
/// Tracks the views attached to documents, by view instance, by view id and by document URI, and keeps the attached
/// documents they imply.
/// </summary>
/// <remarks>
/// The tracker shares the coordinator's lock and its stop gate, and admits a registration
/// under the same critical section that checks for a stop, so a view cannot register after the teardown
/// drained the tracker and keep a live subscription on a stopped coordinator. It never reads or invokes a view
/// member while it holds the lock: the view-keyed dictionary compares by reference, so a consumer type that overrides
/// value equality cannot make two distinct views collide. View ids are captured through the dispatcher at registration,
/// so a lookup by id never reads a view. The attached documents and their queued changes live
/// in an <see cref="AttachedDocumentTracker"/>, which the tracker calls under the lock that changes the registrations,
/// so the queue order is the operation order.
/// </remarks>
internal sealed class ViewTracker
{
	private readonly object _syncRoot;

	private readonly StopGate<Task> _stopGate;

	private readonly EventHandler<ApplyRequestedEventArgs> _onApplyRequested;
	private readonly EventHandler? _onViewEdited;

	private readonly Dictionary<IDocumentView, ViewEntry> _registrations = new(ReferenceEqualityComparer.Instance);
	private readonly Dictionary<IDocumentView, TaskCompletionSource> _attaching = new(ReferenceEqualityComparer.Instance);
	private readonly Dictionary<DocumentUri, List<IDocumentView>> _viewsByDocument;
	private readonly Dictionary<string, IDocumentView> _viewsByViewId = new(StringComparer.Ordinal);
	private readonly AttachedDocumentTracker _attachedDocuments;

	/// <param name="syncRoot">The coordinator's lock, which also orders the stop gate.</param>
	/// <param name="stopGate">
	/// The coordinator's stop gate, read under <paramref name="syncRoot"/>, which names the coordinator in the exception
	/// that rejects a registration after a stop began.
	/// </param>
	/// <param name="options">
	/// The document store options whose identity policy decides whether two document URIs name one document.
	/// </param>
	/// <param name="onApplyRequested">The handler that receives the apply requests of every registered view.</param>
	/// <param name="onViewEdited">
	/// The handler that receives the edit notices of every registered publishing view,
	/// or <see langword="null"/> for none.
	/// </param>
	internal ViewTracker(
		object syncRoot,
		StopGate<Task> stopGate,
		DocumentStoreOptions options,
		EventHandler<ApplyRequestedEventArgs> onApplyRequested,
		EventHandler? onViewEdited = null
	)
	{
		_syncRoot = syncRoot;
		_stopGate = stopGate;
		_onApplyRequested = onApplyRequested;
		_onViewEdited = onViewEdited;
		_viewsByDocument = new Dictionary<DocumentUri, List<IDocumentView>>(options.IdentityPolicy.Comparer);
		_attachedDocuments = new AttachedDocumentTracker(syncRoot);
	}

	/// <inheritdoc cref="AttachedDocumentTracker.ChangeQueued"/>
	internal Action<AttachedDocumentChangedEventArgs>? ChangeQueued
	{
		get => _attachedDocuments.ChangeQueued;
		set => _attachedDocuments.ChangeQueued = value;
	}

	/// <summary>Describes whether a view or a view id is already registered.</summary>
	internal enum Claim
	{
		/// <summary>Neither the view nor its id is registered.</summary>
		None,

		/// <summary>The view instance is registered.</summary>
		ViewRegistered,

		/// <summary>Another view holds the view id.</summary>
		ViewIdInUse,
	}

	/// <summary>Reports the result of one registration.</summary>
	internal readonly struct RegisterResult
	{
		private RegisterResult(ViewEntry? entry, bool closeDuplicateAttachment)
		{
			Entry = entry;
			CloseDuplicateAttachment = closeDuplicateAttachment;
		}

		/// <summary>
		/// The new entry, which is <see langword="null"/> exactly when the view or its id was already registered.
		/// </summary>
		internal ViewEntry? Entry { get; }

		/// <summary>Whether the view instance or its id was already registered.</summary>
		internal bool AlreadyRegistered => Entry is null;

		/// <summary>
		/// Whether a different view instance duplicated an existing view id, so the caller closes the new attachment.
		/// </summary>
		/// <remarks>
		/// A second open of the same instance must not close the registration that the first call created.
		/// </remarks>
		internal bool CloseDuplicateAttachment { get; }

		/// <summary>Reports a view that was registered as <paramref name="entry"/>.</summary>
		internal static RegisterResult Created(ViewEntry entry) => new(entry, closeDuplicateAttachment: false);

		/// <summary>
		/// Reports a second registration of the same view instance, which leaves the first registration alone.
		/// </summary>
		internal static RegisterResult SameView() => new(entry: null, closeDuplicateAttachment: false);

		/// <summary>Reports a different view instance that reported an id another view holds.</summary>
		internal static RegisterResult DuplicateViewId() => new(entry: null, closeDuplicateAttachment: true);
	}

	/// <summary>
	/// Determines whether a view or a view id is registered, by the instance and the id the view reported.
	/// </summary>
	/// <param name="view">The view instance.</param>
	/// <param name="viewId">The id the view reported.</param>
	internal Claim FindClaim(IDocumentView view, string viewId)
	{
		lock (_syncRoot)
		{
			if (_registrations.ContainsKey(view))
				return Claim.ViewRegistered;

			return _viewsByViewId.ContainsKey(viewId) ? Claim.ViewIdInUse : Claim.None;
		}
	}

	/// <summary>Describes whether an attach may open a view.</summary>
	internal enum AttachClaimKind
	{
		/// <summary>
		/// The caller holds the claim and may open the view, and it ends the claim with <see cref="EndAttach"/>.
		/// </summary>
		Granted,

		/// <summary>The view instance is registered.</summary>
		ViewRegistered,

		/// <summary>Another attach is opening the view instance.</summary>
		AttachInFlight,
	}

	/// <summary>
	/// Claims the view instance for an attach that is about to open it, unless the coordinator is stopping,
	/// the view is registered or another attach opens it.
	/// </summary>
	/// <param name="view">The view instance.</param>
	/// <param name="attachInFlight">
	/// Receives the task that completes when the attach in flight ended,
	/// when <see cref="AttachClaimKind.AttachInFlight"/> is returned.
	/// </param>
	/// <exception cref="ObjectDisposedException">The coordinator began stopping.</exception>
	/// <remarks>
	/// The caller of a granted claim holds it until <see cref="EndAttach"/>, so a view whose open completes later
	/// is never opened twice at once.
	/// </remarks>
	internal AttachClaimKind ClaimAttach(IDocumentView view, out Task? attachInFlight)
	{
		lock (_syncRoot)
		{
			_stopGate.ThrowIfStopping();

			attachInFlight = null;

			if (_registrations.ContainsKey(view))
				return AttachClaimKind.ViewRegistered;

			if (_attaching.TryGetValue(view, out TaskCompletionSource? inFlight))
			{
				attachInFlight = inFlight.Task;
				return AttachClaimKind.AttachInFlight;
			}

			_attaching.Add(view, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));

			return AttachClaimKind.Granted;
		}
	}

	/// <summary>Ends the claim of a granted attach, so an attach that waited for it can proceed.</summary>
	/// <param name="view">The view instance.</param>
	internal void EndAttach(IDocumentView view)
	{
		TaskCompletionSource? claim;

		lock (_syncRoot)
			_attaching.Remove(view, out claim);

		claim?.TrySetResult();
	}

	/// <summary>Registers a view that opened a document, unless the view or its id is already registered.</summary>
	/// <param name="view">The view instance.</param>
	/// <param name="viewId">The id the view reported.</param>
	/// <param name="snapshot">The snapshot of the document the view opened.</param>
	/// <exception cref="ObjectDisposedException">The coordinator began stopping.</exception>
	internal RegisterResult Register(IDocumentView view, string viewId, DocumentSnapshot snapshot)
	{
		lock (_syncRoot)
		{
			_stopGate.ThrowIfStopping();

			bool sameInstance = _registrations.ContainsKey(view);
			bool alreadyRegistered = sameInstance || _viewsByViewId.ContainsKey(viewId);

			if (alreadyRegistered)
				return sameInstance ? RegisterResult.SameView() : RegisterResult.DuplicateViewId();

			var registration = new ViewEntry(
				viewId,
				documentUri: snapshot.DocumentUri,
				documentKey: snapshot.DocumentKey,
				version: snapshot.Version,
				savedVersion: snapshot.SavedVersion,
				forwarder: new ViewEventForwarder(_onApplyRequested, _onViewEdited)
			);

			_registrations.Add(view, registration);
			_viewsByViewId.Add(viewId, view);

			AddToDocument(snapshot.DocumentUri, view);
			_attachedDocuments.Attach(snapshot);

			return RegisterResult.Created(registration);
		}
	}

	/// <summary>Determines whether the view instance is registered.</summary>
	/// <param name="view">The view instance.</param>
	internal bool Contains(IDocumentView view)
	{
		lock (_syncRoot)
			return _registrations.ContainsKey(view);
	}

	/// <summary>Determines whether the view is registered and the coordinator is not stopping.</summary>
	/// <param name="view">The view instance.</param>
	internal bool IsRegisteredAndNotStopping(IDocumentView view)
	{
		lock (_syncRoot)
			return !_stopGate.IsStopping && _registrations.ContainsKey(view);
	}

	/// <summary>Determines whether the live registration of a view is the given one.</summary>
	/// <param name="view">The view instance.</param>
	/// <param name="registration">The registration an attach created.</param>
	internal bool IsCurrent(IDocumentView view, ViewEntry registration)
	{
		lock (_syncRoot)
			return _registrations.TryGetValue(view, out ViewEntry? current) && ReferenceEquals(current, registration);
	}

	/// <summary>
	/// Removes a view's registration and returns it, or <see langword="null"/> when the view was not registered.
	/// </summary>
	/// <param name="view">The view instance.</param>
	/// <remarks>
	/// The event subscription is not touched here: view accessors must not run while the lock is held.
	/// </remarks>
	internal ViewEntry? Remove(IDocumentView view)
	{
		lock (_syncRoot)
			return RemoveLocked(view);
	}

	/// <summary>Removes a view's registration only while it is the given registration instance.</summary>
	/// <param name="view">The view instance.</param>
	/// <param name="registration">The registration an attach created.</param>
	/// <returns><see langword="true"/> when the registration was removed; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// A rollback therefore cannot detach a registration that a concurrent re-attach created after this attach's
	/// own was replaced. The event subscription is not touched here: view accessors must not run while the lock
	/// is held.
	/// </remarks>
	internal bool RemoveIfCurrent(IDocumentView view, ViewEntry registration)
	{
		lock (_syncRoot)
		{
			if (!_registrations.TryGetValue(view, out ViewEntry? current) || !ReferenceEquals(current, registration))
				return false;

			return RemoveLocked(view) is not null;
		}
	}

	/// <summary>Snapshots the registered views; view members are not read.</summary>
	internal IDocumentView[] GetRegisteredViews()
	{
		lock (_syncRoot)
			return [.. _registrations.Keys];
	}

	/// <summary>Reads the document URI a registered view is attached to.</summary>
	/// <param name="view">The view instance.</param>
	/// <returns>The document URI, or <see langword="null"/> when the view is not registered.</returns>
	internal DocumentUri? GetDocumentUri(IDocumentView view)
	{
		lock (_syncRoot)
			return _registrations.TryGetValue(view, out ViewEntry? registration) ? registration.DocumentUri : null;
	}

	/// <summary>Reads the key of the document a registered view is attached to.</summary>
	/// <param name="view">The view instance.</param>
	/// <returns>The document key, or <see langword="null"/> when the view is not registered.</returns>
	internal DocumentKey? GetDocumentKey(IDocumentView view)
	{
		lock (_syncRoot)
			return _registrations.TryGetValue(view, out ViewEntry? registration) ? registration.DocumentKey : null;
	}

	/// <summary>Returns the views registered to a document, optionally without one of them.</summary>
	/// <param name="documentUri">The document URI.</param>
	/// <param name="sourceView">
	/// The view to leave out, or <see langword="null"/> to return every view of the document.
	/// </param>
	internal IDocumentView[] GetPeers(DocumentUri documentUri, IDocumentView? sourceView)
	{
		lock (_syncRoot)
		{
			if (!_viewsByDocument.TryGetValue(documentUri, out List<IDocumentView>? documentViews))
				return [];

			if (sourceView is null)
				return [.. documentViews];

			var peers = new IDocumentView[documentViews.Count];
			int count = 0;

			foreach (IDocumentView view in documentViews)
			{
				if (!ReferenceEquals(view, sourceView))
					peers[count++] = view;
			}

			if (count != peers.Length)
				Array.Resize(ref peers, count);

			return peers;
		}
	}

	/// <summary>Returns the views registered to the document with the given key.</summary>
	/// <param name="documentKey">The document key.</param>
	/// <remarks>
	/// The document key, not the document URI, identifies the document: after a rename or save-as vacates a URI,
	/// a concurrent open at that path registers a different document under the same URI, so peer matching by URI
	/// would rekey the unrelated view.
	/// </remarks>
	internal IDocumentView[] GetPeersByDocumentKey(DocumentKey documentKey)
	{
		lock (_syncRoot)
		{
			List<IDocumentView>? peers = null;

			foreach ((IDocumentView view, ViewEntry registration) in _registrations)
			{
				if (registration.DocumentKey != documentKey)
					continue;

				(peers ??= []).Add(view);
			}

			return peers is null ? [] : [.. peers];
		}
	}

	/// <summary>Determines whether a view is marked unsynchronized.</summary>
	/// <param name="view">The view instance.</param>
	internal bool IsMarkedUnsynchronized(IDocumentView view)
	{
		lock (_syncRoot)
			return _registrations.TryGetValue(view, out ViewEntry? registration) && registration.IsUnsynchronized;
	}

	/// <summary>Reads whether a view is marked unsynchronized, with the last failure recorded for it.</summary>
	/// <param name="view">The view instance.</param>
	/// <param name="failure">Receives the last recorded failure when the view is marked unsynchronized.</param>
	/// <returns>
	/// <see langword="true"/> when the view is registered
	/// and marked unsynchronized; otherwise, <see langword="false"/>.
	/// </returns>
	internal bool TryGetUnsynchronized(IDocumentView view, out DocumentOperationFailure? failure)
	{
		lock (_syncRoot)
		{
			if (_registrations.TryGetValue(view, out ViewEntry? registration) && registration.IsUnsynchronized)
			{
				failure = registration.LastFailure;
				return true;
			}

			failure = null;
			return false;
		}
	}

	/// <summary>
	/// Determines whether the snapshot a view last acknowledged is older than <paramref name="snapshot"/>.
	/// </summary>
	/// <param name="view">The view instance.</param>
	/// <param name="snapshot">The document snapshot to compare against.</param>
	/// <remarks>
	/// A save moves only the saved version, so a view at the current
	/// logical version is behind when its saved version differs, and the refresh hands it the clean snapshot.
	/// A snapshot of an older logical version never counts, so a late refresh cannot move a view backwards.
	/// Neither does one of another document, which can have left its name to the document of the view since.
	/// </remarks>
	internal bool IsBehind(IDocumentView view, DocumentSnapshot snapshot)
	{
		lock (_syncRoot)
		{
			return _registrations.TryGetValue(view, out ViewEntry? registration)
				&& registration.DocumentKey == snapshot.DocumentKey
				&& (
					registration.Version < snapshot.Version
					|| (registration.Version == snapshot.Version && registration.SavedVersion != snapshot.SavedVersion)
				);
		}
	}

	/// <summary>
	/// Determines whether the snapshot a view last acknowledged is newer than <paramref name="snapshot"/>, or of
	/// another document.
	/// </summary>
	/// <param name="view">The view instance.</param>
	/// <param name="snapshot">The document snapshot to compare against.</param>
	/// <remarks>
	/// An operation hands a view the snapshot it read from the store, and another operation can hand the view a newer
	/// one before that acknowledgment arrives. The view keeps its content then, so a late acknowledgment cannot move
	/// it back.
	/// </remarks>
	internal bool IsAhead(IDocumentView view, DocumentSnapshot snapshot)
	{
		lock (_syncRoot)
		{
			return _registrations.TryGetValue(view, out ViewEntry? registration)
				&& (registration.DocumentKey != snapshot.DocumentKey || registration.Version > snapshot.Version);
		}
	}

	/// <summary>Records the outcome of synchronizing a view.</summary>
	/// <param name="view">The view instance.</param>
	/// <param name="synchronized">Whether the view synchronized.</param>
	/// <param name="failure">The failure of an unsuccessful synchronization, or <see langword="null"/>.</param>
	/// <param name="snapshot">The snapshot the view synchronized to, or <see langword="null"/>.</param>
	/// <remarks>
	/// A detached view is not coordinated; recording state for it would leak until the coordinator stops.
	/// </remarks>
	internal void RecordResult(IDocumentView view, bool synchronized, DocumentOperationFailure? failure, DocumentSnapshot? snapshot)
	{
		lock (_syncRoot)
		{
			if (!_registrations.TryGetValue(view, out ViewEntry? registration))
				return;

			if (synchronized)
			{
				registration.IsUnsynchronized = false;
				registration.LastFailure = null;

				// The recorded version only advances: two interleaved refreshes can deliver an older
				// snapshot after a newer one, and moving the version backwards would make a later
				// IsBehind check report a current view as behind, so it is refreshed again.
				if (snapshot is not null && snapshot.Version >= registration.Version)
				{
					registration.Version = snapshot.Version;
					registration.SavedVersion = snapshot.SavedVersion;
				}
			}
			else
			{
				registration.IsUnsynchronized = true;

				// The recorded failure describes the current synchronization problem; a later failure
				// without detail keeps the last known reason instead of discarding it.
				if (failure is not null)
					registration.LastFailure = failure;
			}
		}
	}

	/// <summary>Marks a view unsynchronized and keeps the failure that explains it.</summary>
	/// <param name="view">The view instance.</param>
	/// <param name="failure">The failure, or <see langword="null"/> to keep the last known one.</param>
	/// <remarks>
	/// Detached views are not coordinated; tracking them would retain them until stop.
	/// </remarks>
	internal void RecordFailure(IDocumentView view, DocumentOperationFailure? failure = null)
	{
		lock (_syncRoot)
		{
			if (!_registrations.TryGetValue(view, out ViewEntry? registration))
				return;

			registration.IsUnsynchronized = true;

			// Keep the last known failure detail when a later failure has none.
			if (failure is not null)
				registration.LastFailure = failure;
		}
	}

	/// <summary>
	/// Moves a view's registration to the identity of the snapshot it acknowledged and clears its unsynchronized state.
	/// </summary>
	/// <param name="view">The view instance.</param>
	/// <param name="snapshot">The snapshot the view acknowledged.</param>
	/// <returns>
	/// <see langword="true"/> when the registration moved; otherwise, <see langword="false"/>, when the view
	/// is not registered, is registered to another document, or already follows a newer snapshot of the same document.
	/// </returns>
	/// <remarks>
	/// A successful identity acknowledgment makes the view current, exactly like a successful refresh.
	/// The previous document URI is read from the registration itself, so a stale caller-supplied id cannot leave
	/// the view in the vacated list or duplicate it in the new one. Two renames can overlap, and an acknowledgment
	/// of the older one can complete after the newer one, so an acknowledgment of the same document at a lower
	/// version leaves the registration alone. A rename keeps the document key, so a snapshot of another document
	/// never re-keys a registration: that view was attached elsewhere while the operation ran.
	/// </remarks>
	internal bool UpdateIdentity(IDocumentView view, DocumentSnapshot snapshot)
	{
		lock (_syncRoot)
		{
			if (!_registrations.TryGetValue(view, out ViewEntry? registration))
				return false;

			if (registration.DocumentKey != snapshot.DocumentKey || snapshot.Version < registration.Version)
				return false;

			DocumentUri oldDocumentUri = registration.DocumentUri;

			registration.DocumentUri = snapshot.DocumentUri;
			registration.Version = snapshot.Version;
			registration.SavedVersion = snapshot.SavedVersion;
			registration.IsUnsynchronized = false;
			registration.LastFailure = null;

			// A view that attached while a move ran attached its document under the old id, so its acknowledgment moves the attached document too.
			_attachedDocuments.Observe(snapshot);

			if (string.Equals(oldDocumentUri.ToString(), snapshot.DocumentUri.ToString(), StringComparison.Ordinal))
				return true;

			RemoveFromDocument(oldDocumentUri, view);
			AddToDocument(snapshot.DocumentUri, view);

			return true;
		}
	}

	/// <summary>
	/// Removes every registration and returns them, so the stop can close the views, and queues the close
	/// of every attached document.
	/// </summary>
	/// <remarks>
	/// Every collection that tracks a view is released: leaving any of them populated would retain every view
	/// after the teardown and leave the stopped state inconsistent.
	/// </remarks>
	internal KeyValuePair<IDocumentView, ViewEntry>[] Drain()
	{
		lock (_syncRoot)
		{
			KeyValuePair<IDocumentView, ViewEntry>[] registered = [.. _registrations];

			_registrations.Clear();
			_viewsByDocument.Clear();
			_viewsByViewId.Clear();

			_attachedDocuments.CloseAll();

			return registered;
		}
	}

	/// <summary>
	/// Returns the newest snapshot the tracker holds of each document that has at least one registered view.
	/// </summary>
	internal DocumentSnapshot[] GetAttachedDocuments()
	{
		lock (_syncRoot)
			return _attachedDocuments.GetSnapshots();
	}

	/// <summary>
	/// Moves an attached document to a snapshot an operation produced, and queues its content change or its rename.
	/// </summary>
	/// <param name="snapshot">
	/// A snapshot the store returned, or <see langword="null"/> when the operation returned none.
	/// </param>
	/// <remarks>
	/// A snapshot of a document without a registered view, or one that is not newer
	/// than the tracked one, changes nothing.
	/// </remarks>
	internal void ObserveSnapshot(DocumentSnapshot? snapshot)
	{
		if (snapshot is null)
			return;

		lock (_syncRoot)
			_attachedDocuments.Observe(snapshot);
	}

	/// <summary>
	/// Moves an attached document to a snapshot an operation produced after it wrote the logical text to the file,
	/// and queues the save.
	/// </summary>
	/// <param name="snapshot">
	/// A snapshot the store returned, or <see langword="null"/> when the operation returned none.
	/// </param>
	/// <param name="forcedWrite">
	/// Whether the operation wrote the file even though the saved version did not move, as a conflict resolution
	/// in favor of the logical text does.
	/// </param>
	/// <remarks>
	/// A save that wrote moves the saved version past the one the tracker holds, or brings a file into existence,
	/// whereas a save of a clean document writes nothing and queues no Saved change. A write that leaves unsaved changes,
	/// or whose snapshot is older than the tracked one, queues no Saved change either, because the file then holds a text
	/// other than the one the document carries.
	/// </remarks>
	internal void ObserveWrite(DocumentSnapshot? snapshot, bool forcedWrite)
	{
		if (snapshot is null)
			return;

		lock (_syncRoot)
			_attachedDocuments.ObserveWrite(snapshot, forcedWrite);
	}

	/// <summary>Notes whose typing a publication put into an attached document.</summary>
	/// <param name="snapshot">The snapshot that the publication made, which the tracker observed.</param>
	/// <param name="typing">The typing, or <see langword="null"/> when the view did not say.</param>
	internal void NoteTyping(DocumentSnapshot snapshot, DocumentTypingContext? typing)
	{
		lock (_syncRoot)
			_attachedDocuments.NoteTyping(snapshot, typing);
	}

	/// <summary>Finds whose typing the text of a snapshot holds.</summary>
	/// <param name="snapshot">The snapshot that a view takes over, or <see langword="null"/> for none.</param>
	/// <returns>The typing, or <see langword="null"/> when no publication made the text.</returns>
	internal DocumentTypingContext? FindTyping(DocumentSnapshot? snapshot)
	{
		if (snapshot is null)
			return null;

		lock (_syncRoot)
			return _attachedDocuments.FindTyping(snapshot);
	}

	/// <summary>Queues the notice that a registered view holds edits it has not published.</summary>
	/// <param name="view">The view that raised its edit event.</param>
	/// <remarks>
	/// A view that is not registered, such as one that detached after it raised the event, queues nothing.
	/// </remarks>
	internal void NoteEdited(IDocumentView view)
	{
		lock (_syncRoot)
		{
			if (_registrations.TryGetValue(view, out ViewEntry? registration))
				_attachedDocuments.NoteEdited(registration.DocumentKey);
		}
	}

	/// <summary>Determines whether a change waits to be raised.</summary>
	internal bool HasPendingChanges
	{
		get
		{
			lock (_syncRoot)
				return _attachedDocuments.HasPendingChanges;
		}
	}

	/// <summary>Takes the oldest change that waits to be raised.</summary>
	/// <param name="change">Receives the change, or <see langword="null"/> when none waits.</param>
	internal bool TryTakeChange([NotNullWhen(true)] out AttachedDocumentChangedEventArgs? change)
	{
		lock (_syncRoot)
			return _attachedDocuments.TryTakeChange(out change);
	}

	private ViewEntry? RemoveLocked(IDocumentView view)
	{
		if (!_registrations.Remove(view, out ViewEntry? registration))
			return null;

		_viewsByViewId.Remove(registration.ViewId);
		RemoveFromDocument(registration.DocumentUri, view);
		_attachedDocuments.Detach(registration.DocumentKey);

		return registration;
	}

	private void AddToDocument(DocumentUri documentUri, IDocumentView view)
	{
		if (!_viewsByDocument.TryGetValue(documentUri, out List<IDocumentView>? documentViews))
		{
			documentViews = [];
			_viewsByDocument.Add(documentUri, documentViews);
		}

		documentViews.Add(view);
	}

	private void RemoveFromDocument(DocumentUri documentUri, IDocumentView view)
	{
		if (!_viewsByDocument.TryGetValue(documentUri, out List<IDocumentView>? documentViews))
			return;

		// Removes by identity: Equals is a view member, and the lock must not invoke one.
		documentViews.RemoveAll(listed => ReferenceEquals(listed, view));

		if (documentViews.Count == 0)
			_viewsByDocument.Remove(documentUri);
	}
}
