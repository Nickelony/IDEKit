using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.Undo;

namespace Nickelony.CodeKit.Documents.Views.History;

/// <summary>
/// Keeps one undo history for each document that a view shows, under the URI of the document, and follows the document
/// through its life.
/// </summary>
/// <remarks>
/// <para>
/// The histories live in <see cref="UndoTracker"/>, so the typing of an editor, a replacement of the store and a
/// command sit in one order. A host adds the histories of its other contexts, such as an explorer, to the same tracker.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// The class listens to the coordinator. A history follows the rename of its document, and it marks its saved point
/// when the document is saved, saved as, reloaded from disk or discarded. It has no saved point after a save during
/// which a person typed on, until the next save. A text that an undo or a redo puts back marks none, because the history
/// knows whether that state is the saved one.
/// </description>
/// </item>
/// <item>
/// <description>
/// When the last view of the document closes, the history drops the entries that sit on it alone,
/// because typing history belongs to the open document. An entry that spans several histories stays, as a text entry
/// that restores the text through the store, and the history stays with it.
/// </description>
/// </item>
/// <item>
/// <description>
/// A history keeps the text its document had when the last view closed. A document that opens again with other text,
/// because the file changed meanwhile, ends the history with a barrier that says so.
/// </description>
/// </item>
/// <item>
/// <description>
/// At most one recorder at a time owns the recording of a history, so a document with several views
/// is recorded once, by the view whose recorder joined first.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class DocumentHistoryTracker : IDisposable
{
	private readonly IDocumentViewCoordinator _coordinator;
	private readonly UndoHistoryOptions? _historyOptions;
	private readonly DocumentOpenOptions? _openOptions;
	private readonly Action<Exception>? _reportFault;
	private readonly object _syncRoot = new();
	private readonly Dictionary<UndoHistory, string> _lastTexts = [];
	private readonly Dictionary<UndoHistory, List<DocumentRecordingLease>> _recordings = [];
	private readonly HashSet<UndoHistory> _known = [];
	private readonly Dictionary<UndoHistory, DocumentKey> _documents = [];
	private readonly Dictionary<DocumentKey, UndoHistory> _historiesByDocument = [];
	private readonly HashSet<UndoHistory> _pending = [];

	// The changes of a text that edits and entries make now, and the one that the flow of the call makes.
	private readonly List<DocumentTextChange> _textChanges = [];
	private readonly AsyncLocal<DocumentTextChange?> _currentTextChange = new();

	// Two threads can learn of one move, so whoever follows it looks a history up and moves it under this lock, which is taken before the others.
	private readonly object _moveGate = new();
	private readonly ConcurrentQueue<UndoHistory> _newlyDisplaced = [];
	private readonly DocumentSavedPointTracker _savedPoints;

	// The entry of an undo or a redo that made a change of a document. Another operation can raise the change, also after the run ended, so the flow of
	// the handler does not tell it.
	private readonly ConditionalWeakTable<AttachedDocumentChangedEventArgs, IUndoEntry> _runningEntries = [];

	// The histories whose place went to the document of another file, each with the place that it gets back once that document leaves it. The newest is last.
	private readonly List<(UndoHistory History, DocumentUri Place)> _displaced = [];

	private bool _isDisposed;

	/// <param name="coordinator">
	/// The coordinator whose store holds the documents and whose views the histories follow.
	/// </param>
	/// <param name="historyOptions">
	/// The options of each history that is created, or <see langword="null"/> for the defaults.
	/// </param>
	/// <param name="openOptions">
	/// The options that open a file again when an entry undoes the text of a document that the store does not track,
	/// or <see langword="null"/> for <see cref="DocumentOpenOptions.Default"/>.
	/// </param>
	/// <param name="reportFault">
	/// Receives the exception of an entry whose disposal or merge threw, of a handler of
	/// <see cref="PendingChangesChanged"/>, or of a recorder that threw as the recording
	/// came to it, on the thread that ran it, which for a grant is the thread that released the recording,
	/// or <see langword="null"/> to ignore it.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="coordinator"/> is <see langword="null"/>.</exception>
	public DocumentHistoryTracker(
		IDocumentViewCoordinator coordinator,
		UndoHistoryOptions? historyOptions = null,
		DocumentOpenOptions? openOptions = null,
		Action<Exception>? reportFault = null
	)
	{
		ArgumentNullException.ThrowIfNull(coordinator);

		_coordinator = coordinator;
		_historyOptions = historyOptions;
		_openOptions = openOptions;
		_reportFault = reportFault;
		_savedPoints = new DocumentSavedPointTracker(coordinator, reportFault);

		UndoTracker = new UndoTracker(
			new UndoTrackerOptions { KeyComparer = new DocumentKeyComparer(coordinator.Documents.Options.IdentityPolicy.Comparer) },
			reportFault
		);

		coordinator.AttachedDocumentChanged += HandleAttachedDocumentChanged;
		coordinator.PathMoved += HandlePathMoved;

		if (coordinator is DocumentViewCoordinator own)
		{
			own.QuietSaveHandlers += HandleQuietSave;
			own.ChangeQueued += HandleChangeQueued;
		}

		foreach (DocumentSnapshot snapshot in coordinator.AttachedDocuments)
			_savedPoints.FollowOpen(GetOrCreateHistory(snapshot.DocumentUri), snapshot, isRunning: false);
	}

	/// <summary>
	/// Raised after the answer of <see cref="HasPendingChanges"/> changed for a history, so a toolbar can read again what it
	/// offers.
	/// </summary>
	/// <remarks>
	/// The history itself raises nothing when a view begins to hold typing back, because it learns of that typing only when
	/// the view publishes. A host with the undo commands of <c>Nickelony.Toolkit.Undo.Commands</c> calls
	/// <c>UndoCommandSet.RaiseCommandStateChanged</c> here. The tracker raises it where the coordinator raises
	/// <see cref="IDocumentViewCoordinator.AttachedDocumentChanged"/>, and it reports the exception of a handler.
	/// </remarks>
	public event EventHandler? PendingChangesChanged;

	/// <summary>
	/// Raised before the history of a document follows its first view, so an edit that keeps changes back records them
	/// before the typing and the saves of that view.
	/// </summary>
	internal event EventHandler? DocumentOpening;

	/// <summary>The tracker that holds the histories of the documents and of the other contexts of the host.</summary>
	public UndoTracker UndoTracker { get; }

	/// <summary>Finds the history of a document, or creates it.</summary>
	/// <param name="documentUri">
	/// The URI of the document; any spelling that the identity policy of the store treats as the same document
	/// finds it.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The instance is disposed.</exception>
	/// <remarks>
	/// The history of a document that has no file starts with no saved point, so it reports unsaved changes
	/// until the document is saved. Its <see cref="UndoHistory.DisplayName"/> is the name of the file or of the untitled
	/// document, which follows a rename unless the host chose another one.
	/// </remarks>
	public UndoHistory GetOrCreateHistory(DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ObjectDisposedException.ThrowIf(_isDisposed, this);

		(bool exists, UndoHistory history) = FollowMoves(() =>
		{
			FollowUnseenMoves(documentUri);
			return (UndoTracker.TryGetHistory(documentUri, out _), UndoTracker.GetOrCreateHistory(documentUri, _historyOptions));
		});

		if (!exists)
		{
			history.DisplayName = NameOf(documentUri);

			// A document with no file has no saved state to return to, so its history starts with no saved point.
			if (documentUri.LocalPath is null)
				history.MarkUnsaved();
		}

		lock (_syncRoot)
			_ = _known.Add(history);

		NoteDocument(documentUri);
		return history;
	}

	/// <summary>Finds the history of a document.</summary>
	/// <param name="documentUri">The URI of the document.</param>
	/// <param name="history">The history, or <see langword="null"/> when the document has none.</param>
	/// <returns><see langword="true"/> when a history exists; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	public bool TryGetHistory(DocumentUri documentUri, [NotNullWhen(true)] out UndoHistory? history)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		if (!_isDisposed)
			FollowMoves(() => FollowUnseenMoves(documentUri));

		return UndoTracker.TryGetHistory(documentUri, out history);
	}

	/// <summary>
	/// Undoes the newest entry of a history after the views of its document published what they hold back.
	/// </summary>
	/// <param name="history">The history to undo in.</param>
	/// <param name="cancellationToken">A token that can cancel the undo.</param>
	/// <returns>What the call did; it never throws for a token that was canceled.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="history"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Typing in a view that is not the recording one reaches the history only when the store refreshes
	/// the recording view, so a gesture publishes first and the undo then finds that typing as the newest entry.
	/// A fault of the publication is reported and the undo goes on.
	/// </remarks>
	public async ValueTask<UndoResult> UndoAsync(UndoHistory history, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(history);
		return await RunAfterPublicationAsync(history, history.UndoAsync, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Does the newest undone entry of a history again after the views of its document published what they hold back.
	/// </summary>
	/// <param name="history">The history to redo in.</param>
	/// <param name="cancellationToken">A token that can cancel the redo.</param>
	/// <returns>What the call did; it never throws for a token that was canceled.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="history"/> is <see langword="null"/>.</exception>
	public async ValueTask<UndoResult> RedoAsync(UndoHistory history, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(history);
		return await RunAfterPublicationAsync(history, history.RedoAsync, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Publishes what the views of the document of a history hold back, so the history knows all typing before a step of it
	/// is undone or redone.
	/// </summary>
	/// <param name="history">The history; one that belongs to no document has nothing to publish.</param>
	/// <param name="cancellationToken">A token that can cancel the publication.</param>
	/// <returns>A task that completes when the views published.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="history"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	/// <remarks>
	/// <see cref="UndoAsync"/> and <see cref="RedoAsync"/> call it themselves. A host calls it before it undoes in another way,
	/// such as for one author through <see cref="UndoHistory.ForAuthor"/>, and passes it to the undo commands of
	/// <c>Nickelony.Toolkit.Undo.Commands</c> as <c>UndoCommandOptions.PrepareAsync</c>, beside
	/// <see cref="HasPendingChanges"/>. A fault of the publication is reported and not thrown, so the undo goes on.
	/// </remarks>
	public async ValueTask PublishAsync(UndoHistory history, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(history);

		if (history.Key is not DocumentUri documentUri)
			return;

		try
		{
			_ = await PublishAndReadTextAsync(documentUri, cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			_reportFault?.Invoke(exception);
		}
	}

	/// <summary>
	/// Tells whether a view of the document of a history holds typing back that the history has no step of yet, which
	/// <see cref="PublishAsync"/> would record.
	/// </summary>
	/// <param name="history">The history; one that belongs to no document has nothing to publish.</param>
	/// <returns><see langword="true"/> when a view holds such typing back; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="history"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// A host passes it to the undo commands of <c>Nickelony.Toolkit.Undo.Commands</c> as
	/// <c>UndoCommandOptions.HasPendingChanges</c>, so a menu offers the undo of the first typing in a document at once.
	/// The key of an editor follows it too. <see cref="PendingChangesChanged"/> tells when the answer changed.
	/// </para>
	/// <para>
	/// The typing in the view that records the document is in the history already, and typing in a conflict waits for the
	/// host, so neither counts. A view of another window that does not derive from <see cref="DocumentTextViewBase"/>
	/// cannot be asked from here, so it counts as holding nothing.
	/// </para>
	/// </remarks>
	public bool HasPendingChanges(UndoHistory history)
	{
		ArgumentNullException.ThrowIfNull(history);

		if (history.Key is not DocumentUri documentUri)
			return false;

		IDocumentView? recorder;

		lock (_syncRoot)
			recorder = _recordings.TryGetValue(history, out List<DocumentRecordingLease>? line) && line.Count > 0 ? line[0].View : null;

		return _coordinator.GetAttachedViews(documentUri).Any(view => !ReferenceEquals(view, recorder) && _savedPoints.HoldsTypingBack(view));
	}

	/// <summary>Puts a recorder of an editor in the line of the recorders of a document.</summary>
	/// <param name="documentUri">
	/// The URI of the document that the editor shows; it may be the one from before a rename that the view has not heard of yet.
	/// </param>
	/// <param name="view">
	/// The view of the editor, whose typing is noted under its author while the view holds it back.
	/// </param>
	/// <param name="granted">
	/// Called with the text that the history entries left in the document when the recording comes
	/// to the recorder from another one. It runs on the thread that calls <see cref="DocumentRecordingLease.Release"/>,
	/// outside the lock of the tracker. An exception that it throws goes to the fault callback of the tracker
	/// and never reaches that call.
	/// </param>
	/// <param name="resolveAuthor">
	/// Tells who types in the view, called for every change of its text; defaults to <see langword="null"/>, which leaves
	/// the typing to the author that has no name.
	/// </param>
	/// <returns>The place in the line, which holds the recording when no other recorder does.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/>, <paramref name="view"/> or <paramref name="granted"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The instance is disposed.</exception>
	/// <remarks>
	/// At most one recorder at a time holds the recording of a history, so a document
	/// with several views is recorded once, by the view whose recorder joined first. The recorders of the editor
	/// bindings call this, and so does a host view with no editor engine, which records its changes with
	/// <see cref="DocumentRecordingLease.Record"/> only while <see cref="DocumentRecordingLease.IsRecording"/> is
	/// <see langword="true"/> and disposes the lease when it closes. A host whose editor has a binding leaves the
	/// recording to that recorder.
	/// </remarks>
	public DocumentRecordingLease JoinRecording(
		DocumentUri documentUri,
		IDocumentView view,
		Action<string?> granted,
		Func<string?>? resolveAuthor = null
	)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(view);
		ArgumentNullException.ThrowIfNull(granted);
		ObjectDisposedException.ThrowIf(_isDisposed, this);

		var recording = new DocumentRecordingLease(this, GetHistoryOf(view.DocumentKey, documentUri), view, granted, resolveAuthor);

		lock (_syncRoot)
		{
			if (!_recordings.TryGetValue(recording.History, out List<DocumentRecordingLease>? line))
				_recordings[recording.History] = line = [];

			line.Add(recording);
		}

		NotePending(recording.History);
		return recording;
	}

	/// <summary>
	/// Creates the entry that undoes and redoes a text change of a document by replacing its text through the store.
	/// </summary>
	/// <param name="history">
	/// The history of the document, which <see cref="GetOrCreateHistory"/> finds; the entry changes the document
	/// that this history belongs to when it runs.
	/// </param>
	/// <param name="description">The text of the change, such as "Rename symbol".</param>
	/// <param name="beforeText">The text of the document before the change.</param>
	/// <param name="afterText">The text of the document after the change.</param>
	/// <param name="author">
	/// Who made the change, or <see langword="null"/> for the author that has no name. An entry of a group belongs to the
	/// author of the group.
	/// </param>
	/// <returns>The entry, which the caller records in <paramref name="history"/>, in a group or outside one.</returns>
	/// <exception cref="ArgumentNullException">
	/// An argument other than <paramref name="author"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="description"/> or <paramref name="author"/> is empty or whitespace-only,
	/// or <paramref name="history"/> belongs to no document.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The entry checks that the text of the document
	/// is what the change left and answers blocked otherwise, and it restores no caret. A host uses it for a document
	/// that no editor engine records, and the recorder of an editor degrades its entries to it when the editor closes.
	/// A document that the store does not track, such as a file whose document the host closed, is opened from its file,
	/// written and saved, and closed again, as the entry of a workspace edit does for the files
	/// that no view shows.
	/// </para>
	/// <para>
	/// The entry follows the document through a rename and a save-as. A save-as leaves the old file behind,
	/// which is no longer the file of the document, so the entry never writes there.
	/// </para>
	/// </remarks>
	public IUndoEntry CreateTextEntry(UndoHistory history, string description, string beforeText, string afterText, string? author = null)
	{
		ArgumentNullException.ThrowIfNull(history);
		ArgumentException.ThrowIfNullOrWhiteSpace(description);

		ArgumentNullException.ThrowIfNull(beforeText);
		ArgumentNullException.ThrowIfNull(afterText);

		if (author is not null)
			ArgumentException.ThrowIfNullOrWhiteSpace(author);

		if (history.Key is not DocumentUri)
			throw new ArgumentException("The history belongs to no document.", nameof(history));

		return new DocumentTextUndoEntry(histories: this, history, description, beforeText, afterText, author);
	}

	/// <summary>
	/// Foresees that an entry sets the text of the document of a history, wherever the changes before it bring the document.
	/// </summary>
	/// <param name="files">What the changes before the entry leave.</param>
	/// <param name="history">The history of the document.</param>
	/// <param name="text">The text that the entry leaves in the document.</param>
	/// <returns>What the entry leaves.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="history"/> belongs to no document.</exception>
	/// <remarks>
	/// The checks of a step all run before its first entry does, so an entry that compares the text of a document has to know
	/// what the entries before it leave there. The entries of <see cref="CreateTextEntry"/> and of the editor bindings tell it.
	/// A host whose own entry changes the text of a document implements <see cref="IForeseeableFileChange"/> with a call of
	/// this method when the entry can stand in one group with these.
	/// </remarks>
	public FileForecast ForeseeText(FileForecast files, UndoHistory history, string text)
	{
		ArgumentNullException.ThrowIfNull(files);
		ArgumentNullException.ThrowIfNull(history);
		ArgumentNullException.ThrowIfNull(text);

		// The text of a document that the store does not track goes to its file, and the user saves that of a tracked one.
		return Follow(files, history) is { } document
			? files.AfterWrite(document.Path, text, isSaved: IsDisplaced(history) || !IsTracked(LocateDocument(history)))
			: files;
	}

	/// <summary>Publishes what every view of the document holds back, then reads its text.</summary>
	/// <param name="documentUri">The URI of the document.</param>
	/// <param name="cancellationToken">A token that can cancel the publication before the views' final check.</param>
	/// <returns>
	/// The text the store holds, or <see langword="null"/> when the store does not track the document or a view holds
	/// an edit it cannot publish.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> was canceled before the final check of the views, so the text may lack what
	/// they still hold back.
	/// </exception>
	public async ValueTask<string?> PublishAndReadTextAsync(DocumentUri documentUri, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		DocumentViewCoordinatorPublicationResult published = await _coordinator
			.PublishPendingEditsAsync(documentUri, cancellationToken)
			.ConfigureAwait(false);

		// A canceled publication says nothing about the views, so the text is not read as if they had nothing to publish.
		if (published.ViewSynchronization.Outcome == DocumentViewSynchronizationOutcome.Canceled)
			throw new OperationCanceledException(cancellationToken);

		return published.Snapshot?.Content;
	}

	// Replaces the text of a document through the store, so every view of it follows, and refuses when the store does not track it, a view blocks it
	// or it no longer holds the expected text: the entries that ran before in the same step can have waited, so their check of it is old.
	internal async ValueTask ReplaceTextAsync(DocumentUri documentUri, string expected, string text, CancellationToken cancellationToken = default)
	{
		if (!_coordinator.Documents.TryGetSnapshot(documentUri, out DocumentSnapshot? snapshot))
			throw new UndoRefusedException(NotOpen(documentUri));

		if (snapshot.Content != expected)
			throw new UndoRefusedException(UndoReadiness.Blocked($"The text of '{NameOf(documentUri)}' changed meanwhile."));

		// The token ends the call before the document changes. Once the store applied the text, a canceled token leaves the entry done.
		cancellationToken.ThrowIfCancellationRequested();

		var request = new DocumentReplaceRequest(snapshot.Identity, text, _savedPoints.FitFormat(snapshot, text));
		using DocumentTextChange change = BeginTextChange(documentUri, text);

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await _coordinator
			.ReplaceWhenFreeAsync(request, cancellationToken)
			.ConfigureAwait(false);

		if (replaced.StoreResult is { Outcome: DocumentMutationOutcome.Canceled })
			throw new OperationCanceledException(cancellationToken);

		if (replaced.StoreResult is not { Applied: true })
		{
			throw new UndoRefusedException(
				UndoReadiness.Blocked(
					$"The text of '{NameOf(documentUri)}' could not be replaced: {replaced.StoreResult?.Outcome.ToString() ?? "a view blocks it"}."
				)
			);
		}

		change.Complete();
	}

	/// <summary>
	/// Says why a text of a document that the store does not track cannot be replaced. One with a file was closed a moment
	/// ago, and the next call goes through the file.
	/// </summary>
	internal static UndoReadiness NotOpen(DocumentUri documentUri)
	{
		string reason = $"'{NameOf(documentUri)}' is not open in the store.";
		return documentUri.LocalPath is null ? UndoReadiness.Obsolete(reason) : UndoReadiness.Blocked(reason);
	}

	/// <summary>Begins a change of the text of a document, which the flow of the caller makes until it disposes the change.</summary>
	internal DocumentTextChange BeginTextChange(DocumentUri documentUri, string text)
	{
		_ = UndoTracker.TryGetHistory(documentUri, out UndoHistory? history);
		_ = _coordinator.Documents.TryGetSnapshot(documentUri, out DocumentSnapshot? before);

		var change = new DocumentTextChange(histories: this, documentUri, history, before, text);

		lock (_syncRoot)
			_textChanges.Add(change);

		return _currentTextChange.Value = change;
	}

	internal void EndTextChange(DocumentTextChange change)
	{
		lock (_syncRoot)
			_ = _textChanges.Remove(change);
	}

	// A recorder can record another document in the flow of the change, or this one after the change ended.
	internal void NoteRecorded(UndoHistory history)
	{
		lock (_syncRoot)
		{
			if (_currentTextChange.Value is { } change && change.History == history && _textChanges.Contains(change))
				change.IsRecorded = true;
		}
	}

	/// <summary>
	/// Whether the recorder of a document records a change of the store later, because its view held typing back when the text
	/// came and takes the change in with its next publication.
	/// </summary>
	internal bool IsRecordedLater(UndoHistory history, DocumentUri documentUri, string text)
	{
		IDocumentView? recorded;

		lock (_syncRoot)
			recorded = _recordings.TryGetValue(history, out List<DocumentRecordingLease>? line) && line.Count > 0 ? line[0].View : null;

		// A view whose document an earlier part of the edit deleted is closed and takes nothing in, although its recorder is still there.
		return recorded is DocumentTextViewBase view && !view.ShowsOnly(text) && _coordinator.GetAttachedViews(documentUri).Contains(view);
	}

	internal bool IsHolder(DocumentRecordingLease recording)
	{
		lock (_syncRoot)
		{
			return _recordings.TryGetValue(recording.History, out List<DocumentRecordingLease>? line)
				&& line.Count > 0
				&& ReferenceEquals(line[0], recording);
		}
	}

	// Takes a recorder out of the line of its document, and hands the recording to the next one when this recorder held it.
	internal void Release(DocumentRecordingLease recording, string? expectedText)
	{
		DocumentRecordingLease? next = null;

		lock (_syncRoot)
		{
			if (!_recordings.TryGetValue(recording.History, out List<DocumentRecordingLease>? line))
				return;

			int index = line.IndexOf(recording);

			if (index < 0)
				return;

			line.RemoveAt(index);

			if (line.Count == 0)
				_ = _recordings.Remove(recording.History);
			else if (index == 0)
				next = line[0];
		}

		if (next is not null)
			_ = CallbackContainment.TryRun(() => next.Grant(expectedText), exception => _reportFault?.Invoke(exception));

		// The typing that the next recorder held back is in the history now.
		NotePending(recording.History);
	}

	/// <summary>The histories of the documents that lie at or below a folder.</summary>
	internal IReadOnlyList<UndoHistory> GetHistoriesUnder(string folderPath)
	{
		LocalPathComparisonPolicy pathComparison = _coordinator.Documents.Options.IdentityPolicy.DefaultPathComparison;

		lock (_syncRoot)
		{
			return
			[
				.. _known.Where(history =>
					history.Key is DocumentUri { LocalPath: { } path } && LocalPath.IsFolderOrDescendant(path, folderPath, pathComparison)
				),
			];
		}
	}

	/// <summary>Finds where the document of a history is now, whatever name it had when an entry was recorded.</summary>
	/// <param name="history">The history of a document.</param>
	internal DocumentUri LocateDocument(UndoHistory history) => FollowMoves(() => Locate(history));

	private DocumentUri Locate(UndoHistory history)
	{
		if (history.Key is not DocumentUri documentUri)
			return FindPlace(history);

		DocumentKey document;

		lock (_syncRoot)
		{
			if (!_documents.TryGetValue(history, out document))
				return documentUri;
		}

		DocumentUriComparer comparer = _coordinator.Documents.Options.IdentityPolicy.Comparer;

		if (!_coordinator.Documents.TryGetSnapshot(document, out DocumentSnapshot? current) || comparer.Equals(current.DocumentUri, documentUri))
			return documentUri;

		FollowRename(documentUri, current.DocumentUri, UndoTracker.RunningEntry);

		return current.DocumentUri;
	}

	/// <summary>Tells what the entries that run before the checked one will leave of the files.</summary>
	/// <param name="isRedo">Whether the entries run for a redo.</param>
	internal FileForecast ForeseeFiles(bool isRedo) =>
		FileForecast.Of(UndoTracker.EntriesAhead, isRedo, _coordinator.Documents.Options.IdentityPolicy.DefaultPathComparison);

	/// <summary>Finds what the changes of a forecast will leave of the document of a history.</summary>
	/// <returns>
	/// The document, whose path is its URI when it has no file, or <see langword="null"/> when the changes leave it nowhere.
	/// </returns>
	internal ForeseenItem? Follow(FileForecast files, UndoHistory history)
	{
		DocumentUri documentUri = LocateDocument(history);
		ForeseenItem? item = files.Follow(documentUri.LocalPath ?? documentUri.ToString(), isLost: IsDisplaced(history));

		// What comes from the place of another history, such as one in a trash, is the file of that history.
		bool isOther =
			documentUri.LocalPath is not null
			&& item?.DiskPath is { } diskPath
			&& UndoTracker.TryGetHistory(DocumentUri.FromLocalPath(diskPath), out UndoHistory? owner)
			&& owner != history;

		return isOther ? null : item;
	}

	/// <summary>
	/// Whether the file of a history is gone and the document of another file has its place, so what lies there is not the
	/// file that the entries of the history know.
	/// </summary>
	internal bool IsDisplaced(UndoHistory history) => history.Key is not DocumentUri;

	/// <summary>Notes which document has the place of a history now, so a later move of it is followed.</summary>
	internal void NoteDocument(DocumentUri documentUri)
	{
		if (
			UndoTracker.TryGetHistory(documentUri, out UndoHistory? history)
			&& _coordinator.Documents.TryGetSnapshot(documentUri, out DocumentSnapshot? snapshot)
		)
		{
			Note(history, snapshot.DocumentKey);
		}
	}

	internal bool IsTracked(DocumentUri documentUri) => _coordinator.Documents.TryGetSnapshot(documentUri, out _);

	/// <summary>
	/// Creates the entry that undoes and redoes a text change of a document that the store does not track,
	/// through its file.
	/// </summary>
	internal IUndoEntry CreateFileTextEntry(string filePath, string description, string beforeText, string afterText)
	{
		return new WorkspaceFilesUndoEntry(
			coordinator: _coordinator,
			histories: this,
			openOptions: _openOptions,
			description,
			actions: [new TextChangeAction(filePath, BeforeContent: beforeText, AfterContent: afterText, BeforeFormat: null, AfterFormat: null, WasSaved: true)]
		);
	}

	/// <summary>
	/// Records the text that an entry of a history left in a document, which a view that opens the document later
	/// is compared with.
	/// </summary>
	internal void NoteText(DocumentUri documentUri, string text)
	{
		NoteDocument(documentUri);
		Remember(documentUri, text);
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;
		_coordinator.AttachedDocumentChanged -= HandleAttachedDocumentChanged;
		_coordinator.PathMoved -= HandlePathMoved;

		if (_coordinator is DocumentViewCoordinator own)
		{
			own.QuietSaveHandlers -= HandleQuietSave;
			own.ChangeQueued -= HandleChangeQueued;
		}
	}

	private void HandleChangeQueued(AttachedDocumentChangedEventArgs change)
	{
		if (UndoTracker.RunningEntry is { } entry)
			_runningEntries.Add(change, entry);
	}

	// The coordinator of a host queues nothing that the tracker hears of, so it raises its changes in the flow that makes them.
	private IUndoEntry? FindRunningEntry(AttachedDocumentChangedEventArgs change)
	{
		return _coordinator is not DocumentViewCoordinator ? UndoTracker.RunningEntry
			: _runningEntries.TryGetValue(change, out IUndoEntry? entry) ? entry
			: null;
	}

	private async ValueTask<UndoResult> RunAfterPublicationAsync(
		UndoHistory history,
		Func<CancellationToken, ValueTask<UndoResult>> runAsync,
		CancellationToken cancellationToken
	)
	{
		try
		{
			// An entry with no dispatcher runs on the thread of the caller, so the wait comes back to it.
			await PublishAsync(history, cancellationToken).ConfigureAwait(true);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return new UndoResult(UndoOutcome.Canceled, Description: null, "The operation was canceled.");
		}

		return await runAsync(cancellationToken).ConfigureAwait(false);
	}

	private void HandleAttachedDocumentChanged(object? sender, AttachedDocumentChangedEventArgs e)
	{
		if (_isDisposed)
			return;

		DocumentUri documentUri = e.Snapshot.DocumentUri;
		IUndoEntry? running = FindRunningEntry(e);

		switch (e.Kind)
		{
			case AttachedDocumentChangeKind.Opened:
				FollowOpen(documentUri, e.Snapshot, running);
				break;

			case AttachedDocumentChangeKind.ContentChanged:
			case AttachedDocumentChangeKind.Saved:
				Remember(documentUri, e.Snapshot.Content);
				FollowStore(documentUri, e.Snapshot, running);
				break;

			case AttachedDocumentChangeKind.Renamed:
				FollowMoves(() => FollowDocument(e.Snapshot, running));
				FollowStore(documentUri, e.Snapshot, running);
				break;

			case AttachedDocumentChangeKind.Closed:
				FollowClose(documentUri, e.Snapshot.Content, running);
				break;
		}

		// A view that holds typing back tells it with an edit notice, and that it holds none with a change of the content.
		if (UndoTracker.TryGetHistory(documentUri, out UndoHistory? history))
			NotePending(history);
	}

	// The document can have changed since, so the store tells what the file holds of it now.
	private void HandleQuietSave(object? sender, AttachedDocumentChangedEventArgs e)
	{
		if (!_isDisposed && _coordinator.Documents.TryGetSnapshot(e.Snapshot.DocumentKey, out DocumentSnapshot? current))
			FollowStore(current.DocumentUri, current, FindRunningEntry(e));
	}

	/// <summary>Raises <see cref="PendingChangesChanged"/> when the answer for a history is another one than before.</summary>
	internal void NotePending(UndoHistory history)
	{
		if (_isDisposed)
			return;

		bool isPending = HasPendingChanges(history);

		lock (_syncRoot)
		{
			if (!(isPending ? _pending.Add(history) : _pending.Remove(history)))
				return;
		}

		foreach (Delegate subscriber in PendingChangesChanged?.GetInvocationList() ?? [])
			_ = CallbackContainment.TryRun(() => ((EventHandler)subscriber)(this, EventArgs.Empty), exception => _reportFault?.Invoke(exception));
	}

	/// <summary>Follows what the store holds of a document now, for a step that came after the notice of the store.</summary>
	internal void FollowStore(DocumentUri documentUri)
	{
		if (_coordinator.Documents.TryGetSnapshot(documentUri, out DocumentSnapshot? snapshot))
			FollowStore(documentUri, snapshot, UndoTracker.RunningEntry);
	}

	// A document history follows the store, whose content comparison is the authority for a document: a clean snapshot holds the text
	// of the file, whichever way it got there, such as a save-as, a reload from disk or a discard.
	private void FollowStore(DocumentUri documentUri, DocumentSnapshot snapshot, IUndoEntry? running)
	{
		if (UndoTracker.TryGetHistory(documentUri, out UndoHistory? history))
			_savedPoints.Follow(history, snapshot, isRunning: running is not null);
	}

	private void FollowOpen(DocumentUri documentUri, DocumentSnapshot snapshot, IUndoEntry? running)
	{
		DocumentOpening?.Invoke(this, EventArgs.Empty);

		UndoHistory history = GetHistoryOf(snapshot.DocumentKey, documentUri);
		string opened = snapshot.Content;
		bool isKnown;

		// An edit or an entry can change the document while the view opens it, so the text that the store holds now counts beside the one it opened with.
		string content = _coordinator.Documents.TryGetSnapshot(snapshot.DocumentKey, out DocumentSnapshot? current) ? current.Content : opened;

		lock (_syncRoot)
		{
			isKnown = !_lastTexts.TryGetValue(history, out string? expected)
				|| expected == opened
				|| expected == content
				|| _textChanges.Exists(change => change.History == history && (change.Text == opened || change.Text == content));

			_lastTexts[history] = content;
		}

		Note(history, snapshot.DocumentKey);

		// A history that outlived the last view holds only spanning entries, and they restore text that the file does not hold.
		if (!isKnown && (history.CanUndo || history.CanRedo))
			history.RecordBarrier("the file changed while it was closed");

		_savedPoints.FollowOpen(history, snapshot, isRunning: running is not null);
	}

	private void Remember(DocumentUri documentUri, string content)
	{
		if (!UndoTracker.TryGetHistory(documentUri, out UndoHistory? history))
			return;

		lock (_syncRoot)
			_lastTexts[history] = content;
	}

	private void HandlePathMoved(object? sender, PathMovedEventArgs e)
	{
		if (_isDisposed)
			return;

		if (!e.IsFolder)
		{
			FollowMoves(() => FollowFile(DocumentUri.FromLocalPath(e.OldPath), DocumentUri.FromLocalPath(e.NewPath)));
			return;
		}

		LocalPathComparisonPolicy pathComparison = _coordinator.Documents.Options.IdentityPolicy.DefaultPathComparison;
		string oldFolder = LocalPath.Normalize(e.OldPath);
		string newFolder = LocalPath.Normalize(e.NewPath);

		// A history below the new path is the one of a file that is gone, so the file that came to its place with the folder counts too.
		IEnumerable<string> oldPaths = ListPlacesUnder(oldFolder)
			.Concat(ListPlacesUnder(newFolder).Select(path => LocalPath.Rebase(path, newFolder, oldFolder, pathComparison)))
			.Distinct(pathComparison.Comparer);

		foreach (string oldPath in oldPaths.ToList())
		{
			var newUri = DocumentUri.FromLocalPath(LocalPath.Rebase(oldPath, oldFolder, newFolder, pathComparison));
			FollowMoves(() => FollowFile(DocumentUri.FromLocalPath(oldPath), newUri));
		}
	}

	// The paths at or below a folder that a history has or waits for.
	private IReadOnlyList<string> ListPlacesUnder(string folderPath)
	{
		LocalPathComparisonPolicy pathComparison = _coordinator.Documents.Options.IdentityPolicy.DefaultPathComparison;

		lock (_syncRoot)
		{
			return
			[
				.. _known
					.Select(static history => (history.Key as DocumentUri ?? (history.Key as DisplacedKey)?.Place)?.LocalPath)
					.OfType<string>()
					.Where(path => LocalPath.IsFolderOrDescendant(path, folderPath, pathComparison)),
			];
		}
	}

	private void FollowMoves(Action follow)
	{
		_ = FollowMoves(() =>
		{
			follow();
			return true;
		});
	}

	// Follows moves as the only one, and raises what the removal of a history raises once the lock is free.
	private TResult FollowMoves<TResult>(Func<TResult> follow)
	{
		TResult result;

		lock (_moveGate)
			result = follow();

		while (!Monitor.IsEntered(_moveGate) && _newlyDisplaced.TryDequeue(out UndoHistory? displaced))
		{
			if (!IsDisplaced(displaced) || !TryForget(displaced))
				continue;

			lock (_syncRoot)
				_ = _displaced.RemoveAll(other => other.History == displaced);
		}

		return result;
	}

	private void FollowFile(DocumentUri oldDocumentUri, DocumentUri newDocumentUri)
	{
		// The document of the history there may have left the file with a save-as.
		if (UndoTracker.TryGetHistory(oldDocumentUri, out UndoHistory? present))
			_ = Locate(present);

		// The lookup followed the move already when the store tracks the document.
		if (
			!_coordinator.Documents.TryGetSnapshot(newDocumentUri, out DocumentSnapshot? moved)
			|| !UndoTracker.TryGetHistory(newDocumentUri, out UndoHistory? history)
			|| FindHistory(moved.DocumentKey) != history
		)
		{
			FollowRename(oldDocumentUri, newDocumentUri, UndoTracker.RunningEntry);
		}

		NoteDocument(newDocumentUri);
	}

	// A save-as gives a document another file, and the event of it can come after later moves, so the document counts where it is now.
	private void FollowDocument(DocumentSnapshot snapshot, IUndoEntry? running)
	{
		if (FindHistory(snapshot.DocumentKey) is not { Key: DocumentUri known })
			return;

		DocumentUri current = _coordinator.Documents.TryGetSnapshot(snapshot.DocumentKey, out DocumentSnapshot? latest)
			? latest.DocumentUri
			: snapshot.DocumentUri;

		if (!_coordinator.Documents.Options.IdentityPolicy.Comparer.Equals(known, current))
			FollowRename(known, current, running);
	}

	// A document that no view shows changes its file with a save-as without an event of the coordinator. The store keeps the key of a document through
	// it, so the key tells which history belongs to the document at a URI, and that the document of the history there went elsewhere.
	private void FollowUnseenMoves(DocumentUri documentUri)
	{
		if (UndoTracker.TryGetHistory(documentUri, out UndoHistory? present))
			_ = Locate(present);

		if (_coordinator.Documents.TryGetSnapshot(documentUri, out DocumentSnapshot? snapshot))
			FollowDocument(snapshot, UndoTracker.RunningEntry);
	}

	// The URI of a view or of an event can be older than a move of the document, so it counts only for a document that the store does not track.
	private UndoHistory GetHistoryOf(DocumentKey? key, DocumentUri documentUri)
	{
		if (key is not { } document || !_coordinator.Documents.TryGetSnapshot(document, out DocumentSnapshot? current))
			return GetOrCreateHistory(documentUri);

		return FindHistory(document) ?? GetOrCreateHistory(current.DocumentUri);
	}

	private UndoHistory? FindHistory(DocumentKey document)
	{
		lock (_syncRoot)
			return _historiesByDocument.GetValueOrDefault(document);
	}

	private void Note(UndoHistory history, DocumentKey document)
	{
		lock (_syncRoot)
		{
			ForgetDocument(history);

			_documents[history] = document;
			_historiesByDocument[document] = history;
		}
	}

	private void ForgetDocument(UndoHistory history)
	{
		if (_documents.Remove(history, out DocumentKey document) && _historiesByDocument.GetValueOrDefault(document) == history)
			_ = _historiesByDocument.Remove(document);
	}

	private void FollowRename(DocumentUri oldDocumentUri, DocumentUri newDocumentUri, IUndoEntry? running)
	{
		_ = UndoTracker.TryGetHistory(oldDocumentUri, out UndoHistory? history);

		if (
			UndoTracker.TryGetHistory(newDocumentUri, out UndoHistory? present)
			&& !ReferenceEquals(present, history)
			&& (history is not null || !IsOfRunningEdit(present, running))
		)
		{
			Displace(present, newDocumentUri);
		}

		if (history is not null)
		{
			UndoTracker.Rekey(history.Key, newDocumentUri);

			if (history.DisplayName == NameOf(oldDocumentUri))
				history.DisplayName = NameOf(newDocumentUri);
		}

		if (UndoTracker.TryGetHistory(oldDocumentUri, out _) || !TryGiveBack(oldDocumentUri))
			return;

		// The file that leaves the place gets a history of its own, so nobody takes it for the one that the place was given back to.
		if (history is null)
			_ = GetOrCreateHistory(newDocumentUri);
	}

	// The histories of an edit stand for each of its files at their places, so one of them takes in a file that has no history.
	private static bool IsOfRunningEdit(UndoHistory history, IUndoEntry? running) => running is WorkspaceFilesUndoEntry files && files.Histories.Contains(history);

	// The store moves a document only to a free place, so the file of the history there is gone. Its steps can still bring the file back once the place
	// is free again, such as after the undo of the move, so the history waits for that beside the keys of the documents.
	private void Displace(UndoHistory history, DocumentUri place)
	{
		lock (_syncRoot)
		{
			_displaced.Add((history, place));
			ForgetDocument(history);
		}

		UndoTracker.Rekey(place, new DisplacedKey(place));
		_newlyDisplaced.Enqueue(history);
	}

	/// <summary>Forgets a history that lost its place while an edit held it, unless it has steps.</summary>
	internal void NoteReleased(UndoHistory history)
	{
		if (!IsDisplaced(history))
			return;

		_newlyDisplaced.Enqueue(history);
		FollowMoves(static () => { });
	}

	private bool TryGiveBack(DocumentUri place)
	{
		UndoHistory? history;

		lock (_syncRoot)
		{
			int index = _displaced.FindLastIndex(displaced => _coordinator.Documents.Options.IdentityPolicy.Comparer.Equals(displaced.Place, place));

			if (index < 0)
				return false;

			history = _displaced[index].History;
			_displaced.RemoveAt(index);
		}

		UndoTracker.Rekey(history.Key, place);
		return true;
	}

	private DocumentUri FindPlace(UndoHistory history)
	{
		return history.Key is DisplacedKey displaced
			? displaced.Place
			: throw new ArgumentException("The history belongs to no document.", nameof(history));
	}

	/// <summary>The name that a user reads for a document: that of its file, or of the untitled document.</summary>
	internal static string NameOf(DocumentUri documentUri) =>
		documentUri.LocalPath is { } path ? Path.GetFileName(path) : Uri.UnescapeDataString(documentUri.ToString()[(documentUri.Scheme.Length + 1)..]);

	private void FollowClose(DocumentUri documentUri, string content, IUndoEntry? running)
	{
		if (!UndoTracker.TryGetHistory(documentUri, out UndoHistory? history))
			return;

		lock (_syncRoot)
			_lastTexts[history] = content;

		// An undo or a redo that deletes the file closes the document as well, and the steps around it bring the file back.
		if (running is null)
			history.ClearOwnEntries();

		_ = TryForget(history);
	}

	// Forgets a history that holds nothing, which a change of an open group counts against.
	private bool TryForget(UndoHistory history)
	{
		if (!UndoTracker.TryRemoveEmptyHistory(history.Key))
			return false;

		lock (_syncRoot)
		{
			_ = _lastTexts.Remove(history);
			_ = _recordings.Remove(history);
			_ = _known.Remove(history);
			ForgetDocument(history);
			_ = _pending.Remove(history);
		}

		_savedPoints.Forget(history);
		return true;
	}

	/// <summary>The key of a history while another document has its place; each one is a key of its own.</summary>
	private sealed class DisplacedKey(DocumentUri place)
	{
		internal DocumentUri Place => place;
	}

	private sealed class DocumentKeyComparer(IEqualityComparer<DocumentUri> documents) : IEqualityComparer<object>
	{
		/// <inheritdoc/>
		public new bool Equals(object? x, object? y) =>
			x is DocumentUri first && y is DocumentUri second ? documents.Equals(first, second) : EqualityComparer<object>.Default.Equals(x, y);

		/// <inheritdoc/>
		public int GetHashCode(object obj) => obj is DocumentUri uri ? documents.GetHashCode(uri) : EqualityComparer<object>.Default.GetHashCode(obj);
	}
}
