using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Validation;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextDiff;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Views;

/// <summary>
/// Keeps the text of one editor in step with a document, so a host implements only reading, replacing and locking
/// the text.
/// </summary>
/// <remarks>
/// <para>
/// The editor holds pending edits while its text
/// differs from the last snapshot the view acknowledged, and a derived view calls <see cref="HandleTextChanged"/>
/// after each change of that text. The coordinator calls every member on <see cref="Dispatcher"/>,
/// and every member returns a completed task. A call to a view on the thread of the coordinator's
/// own step is therefore synchronous, and a call to a view on another dispatcher completes later. The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsLifecycleGuide.md#views-on-their-own-dispatcher">document views lifecycle guide</see>
/// describes the windows that this leaves.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// A publication carries the line terminator style of its text, so converting the terminators of the editor needs
/// no call of the host.
/// </description>
/// </item>
/// <item>
/// <description>
/// A text without a line terminator carries the style of the file text the view last saw, so a terminator that is typed
/// and undone leaves the document clean.
/// </description>
/// </item>
/// <item>
/// <description>
/// A <see cref="ReplaceText"/> or <see cref="IsReadOnly"/> that throws turns into the failed or unavailable outcome
/// of the call, with the exception attached. A <see cref="ReadText"/> that throws propagates to the caller.
/// </description>
/// </item>
/// </list>
/// </remarks>
public abstract class DocumentTextViewBase : IDocumentDeleteLeaseView, IDocumentPublishingView, IDocumentDispatcherView, ISavedTextSource, IDisposable
{
	private const string NoDocumentMessage = "The view has no open document.";

	private readonly DispatcherDebouncer? _publishDebouncer;
	private readonly bool _publishesOnEachChange;
	private readonly DocumentTextViewConflictPolicy _conflictPolicy;
	private readonly PublicationGate _publication = new();
	private readonly HeldTypingTracker _held = new();
	private readonly DeleteLeaseCounter _leases;

	private DocumentSnapshot? _synchronized;
	private DocumentKey? _savedDocumentKey;
	private long _savedVersion;
	private LineTerminatorStyle? _savedLineTerminatorStyle;
	private bool _wasDirty;
	private volatile bool _wasPending;

	// The text the view synchronized before the conflicting change, against which the typed change is measured until the conflict ends.
	private string? _conflictBaseText;

	private bool _isReplacing;
	private bool _isDisposed;

	/// <param name="viewId">The stable identifier of the view, which the coordinator reports in its results.</param>
	/// <param name="dispatcher">
	/// The dispatcher of the thread that owns the editor, which runs a debounced publication and every call
	/// of the coordinator that does not run on that thread already.
	/// </param>
	/// <param name="publishDebounceDelay">
	/// How long
	/// the text must stay unchanged before the view publishes it; <see cref="TimeSpan.Zero"/> publishes on each change,
	/// and <see langword="null"/> publishes only when the coordinator asks
	/// through <see cref="PublishPendingEditsAsync"/>.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="viewId"/> or <paramref name="dispatcher"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="publishDebounceDelay"/> is negative.</exception>
	/// <remarks>
	/// A view built this way leaves a conflict to the host, as <see cref="DocumentTextViewConflictPolicy.Raise"/> says.
	/// </remarks>
	protected DocumentTextViewBase(string viewId, IUiDispatcher dispatcher, TimeSpan? publishDebounceDelay)
		: this(
			viewId,
			dispatcher,
			publishDebounceDelay is { } delay ? NumericValidation.ValidateNonNegative(delay, nameof(publishDebounceDelay)) : null,
			DocumentTextViewConflictPolicy.Raise
		) { }

	/// <param name="viewId">The stable identifier of the view, which the coordinator reports in its results.</param>
	/// <param name="dispatcher">
	/// The dispatcher of the thread that owns the editor, which runs a debounced publication and every call
	/// of the coordinator that does not run on that thread already.
	/// </param>
	/// <param name="options">
	/// The publication delay and the conflict policy of the view; <see cref="DocumentTextViewOptions.Default"/>
	/// publishes only when the coordinator asks and leaves a conflict to the host.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="viewId"/>, <paramref name="dispatcher"/> or <paramref name="options"/> is
	/// <see langword="null"/>.
	/// </exception>
	protected DocumentTextViewBase(string viewId, IUiDispatcher dispatcher, DocumentTextViewOptions options)
		: this(
			viewId,
			dispatcher,
			(options ?? throw new ArgumentNullException(nameof(options))).PublishDebounceDelay,
			options.ConflictPolicy
		) { }

	private DocumentTextViewBase(
		string viewId,
		IUiDispatcher dispatcher,
		TimeSpan? validatedPublishDebounceDelay,
		DocumentTextViewConflictPolicy conflictPolicy
	)
	{
		ArgumentNullException.ThrowIfNull(viewId);
		ArgumentNullException.ThrowIfNull(dispatcher);

		ViewId = viewId;
		Dispatcher = dispatcher;
		_conflictPolicy = conflictPolicy;

		_leases = new DeleteLeaseCounter(() => IsReadOnly, value => IsReadOnly = value);

		if (validatedPublishDebounceDelay is not { } delay)
			return;

		if (delay == TimeSpan.Zero)
			_publishesOnEachChange = true;
		else
			_publishDebouncer = new DispatcherDebouncer(delay, dispatcher);
	}

	/// <inheritdoc/>
	public event EventHandler<ApplyRequestedEventArgs>? ApplyRequested;

	/// <inheritdoc/>
	public event EventHandler? Edited;

	/// <summary>
	/// Raised after <see cref="IsDirty"/> changed, so a tab can show whether the document has unsaved changes.
	/// </summary>
	/// <remarks>
	/// The view raises it on the dispatcher thread of the view, because the coordinator calls its members there and a
	/// derived view calls <see cref="HandleTextChanged"/> there, so a handler that updates a tab needs no marshaling.
	/// </remarks>
	public event EventHandler? DirtyChanged;

	/// <inheritdoc/>
	public event EventHandler? SavedTextChanged;

	/// <summary>
	/// Raised after <see cref="HasConflict"/> changed, so the host can offer <see cref="KeepViewText"/>
	/// and <see cref="TakeStoreText"/>.
	/// </summary>
	/// <remarks>
	/// The view raises it inside the coordinator's acknowledgment, which a UI dispatcher runs inline on its thread,
	/// so a handler posts its resolution. A view whose <see cref="DocumentTextViewOptions.ConflictPolicy"/> is not
	/// <see cref="DocumentTextViewConflictPolicy.Raise"/> never raises it.
	/// </remarks>
	public event EventHandler? ConflictChanged;

	/// <summary>
	/// Raised after an identity change gave the document another <see cref="DocumentUri"/>, so the host can follow
	/// the rename.
	/// </summary>
	/// <remarks>
	/// The view raises it inside the coordinator's acknowledgment, so a handler that attaches or detaches views posts
	/// that work.
	/// </remarks>
	public event EventHandler? DocumentRenamed;

	/// <inheritdoc/>
	public string ViewId { get; }

	/// <inheritdoc/>
	public IUiDispatcher Dispatcher { get; }

	/// <inheritdoc/>
	/// <remarks>
	/// The text is that of the last snapshot the view synchronized to that had no unsaved changes,
	/// because the store's snapshot holds the current text of the document. A view opened on a document
	/// with unsaved changes has no saved text until a snapshot without them arrives, such as the one of the next save.
	/// <see cref="SavedTextChanged"/> follows the first such snapshot and each one with a newer saved version,
	/// which a save, a reload from disk and a rename produce, and it follows <see cref="CloseAsync"/>,
	/// which clears the text.
	/// </remarks>
	public ITextSnapshot? SavedText { get; private set; }

	/// <inheritdoc/>
	public DocumentKey? DocumentKey => _synchronized?.DocumentKey;

	/// <inheritdoc/>
	public bool HasPendingEdits => _synchronized is not null && !string.Equals(ReadText(), SynchronizedText, StringComparison.Ordinal);

	/// <inheritdoc/>
	/// <remarks>
	/// The view reports a conflict when it moves onto text another writer
	/// changed while it held pending edits, and a line hunk of each change overlaps with different lines.
	/// The typed text then stays pending and unpublished until <see cref="KeepViewText"/>, <see cref="TakeStoreText"/>,
	/// an adopted snapshot such as a discard, or <see cref="CloseAsync"/> ends the conflict. A view whose
	/// <see cref="DocumentTextViewOptions.ConflictPolicy"/> is not <see cref="DocumentTextViewConflictPolicy.Raise"/>
	/// settles each conflicting region itself, so it never reports a conflict. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsGuide.md#merging-another-writers-change">document views guide</see>
	/// owns the merge rule.
	/// </remarks>
	public bool HasConflict => _conflictBaseText is not null;

	/// <summary>The URI of the document the view shows, or <see langword="null"/> while it shows none.</summary>
	public DocumentUri? DocumentUri => _synchronized?.DocumentUri;

	/// <summary>
	/// Whether the document has unsaved changes: the editor text differs from the file, as typed or as published.
	/// </summary>
	public bool IsDirty => HasPendingEdits || _synchronized?.IsDirty == true;

	/// <summary>
	/// Tells who types and in which undo group, or <see langword="null"/> while no recorder of the view needs it.
	/// </summary>
	internal Func<DocumentTypingContext>? TypingResolver { get; set; }

	/// <summary>
	/// Whether the view held typing back after the last change of its text or its snapshot, which any thread can read.
	/// </summary>
	/// <remarks>Typing in a conflict does not count, because no publication takes it.</remarks>
	internal bool HoldsTypingBack => _wasPending && !HasConflict;

	/// <summary>The text of the last snapshot the view acknowledged.</summary>
	internal string SynchronizedText { get; private set; } = string.Empty;

	/// <summary>
	/// Whether the view shows a text of the store and no typing beside it, which any thread can read.
	/// </summary>
	internal bool ShowsOnly(string text) => !_wasPending && string.Equals(SynchronizedText, text, StringComparison.Ordinal);

	/// <summary>Whether the editor refuses typing.</summary>
	/// <remarks>
	/// The first delete lease sets it, and the release of the last one restores the value it had.
	/// </remarks>
	protected abstract bool IsReadOnly { get; set; }

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The view is disposed.</exception>
	public ValueTask<DocumentViewOpenResult> OpenAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(snapshot);
		ObjectDisposedException.ThrowIf(_isDisposed, this);

		return new ValueTask<DocumentViewOpenResult>(OpenCore(snapshot));
	}

	private DocumentViewOpenResult OpenCore(DocumentSnapshot snapshot)
	{
		if (_synchronized is not null)
			return new DocumentViewOpenResult(DocumentViewOpenOutcome.AlreadyOpen);

		if (Adopt(snapshot) is { } exception)
			return new DocumentViewOpenResult(DocumentViewOpenOutcome.Unavailable, Failure(DocumentViewOperationFailureCodes.OpenFailed, exception));

		return new DocumentViewOpenResult(DocumentViewOpenOutcome.Opened);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A view with no open document, or a disposed one, reports <see cref="DocumentViewRefreshOutcome.Failed"/>,
	/// and a snapshot older than the one the view holds is ignored
	/// and reports <see cref="DocumentViewRefreshOutcome.Refreshed"/>.
	/// </remarks>
	public ValueTask<DocumentViewRefreshResult> RefreshAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(snapshot);
		return new ValueTask<DocumentViewRefreshResult>(RefreshCore(snapshot));
	}

	private DocumentViewRefreshResult RefreshCore(DocumentSnapshot snapshot)
	{
		if (_isDisposed || _synchronized is null)
			return new DocumentViewRefreshResult(DocumentViewRefreshOutcome.Failed, NoDocument(DocumentViewOperationFailureCodes.ViewRefreshFailed));

		if (IsOlderThanHeld(snapshot))
			return new DocumentViewRefreshResult(DocumentViewRefreshOutcome.Refreshed);

		// The coordinator skips a view with pending edits, so this guards a race with a keystroke only.
		if (HasPendingEdits)
			return new DocumentViewRefreshResult(DocumentViewRefreshOutcome.MarkedStale);

		if (Adopt(snapshot) is { } exception)
		{
			return new DocumentViewRefreshResult(
				DocumentViewRefreshOutcome.Failed,
				Failure(DocumentViewOperationFailureCodes.ViewRefreshFailed, exception)
			);
		}

		return new DocumentViewRefreshResult(DocumentViewRefreshOutcome.Refreshed);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="change"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Text the user typed meanwhile stays pending against the renamed document, merged with a change
	/// another writer made meanwhile, as an overtaken publication is. A view with no open document,
	/// a disposed one, or one that shows a document other than <see cref="DocumentViewIdentityChange.OldDocumentKey"/>
	/// reports <see cref="DocumentViewIdentityOutcome.Failed"/>.
	/// </remarks>
	public ValueTask<DocumentViewIdentityResult> AcknowledgeIdentityAsync(
		DocumentViewIdentityChange change,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(change);
		return new ValueTask<DocumentViewIdentityResult>(AcknowledgeIdentityCore(change));
	}

	private DocumentViewIdentityResult AcknowledgeIdentityCore(DocumentViewIdentityChange change)
	{
		if (_isDisposed || _synchronized is null)
		{
			return new DocumentViewIdentityResult(
				DocumentViewIdentityOutcome.Failed,
				NoDocument(DocumentViewOperationFailureCodes.ViewIdentityUpdateFailed)
			);
		}

		// A rename keeps the document key, so a change from another key concerns a document this view no longer shows.
		if (_synchronized.DocumentKey != change.OldDocumentKey)
		{
			return new DocumentViewIdentityResult(
				DocumentViewIdentityOutcome.Failed,

				new DocumentOperationFailure(
					DocumentViewOperationFailureCodes.ViewIdentityUpdateFailed,
					"The view shows another document than the identity change concerns."
				)
			);
		}

		DocumentUri? oldDocumentUri = DocumentUri;

		Exception? failure = HasPendingEdits || HasConflict ? FollowAnotherWriter(change.Snapshot, publishes: false) : Adopt(change.Snapshot);

		if (failure is not null)
		{
			return new DocumentViewIdentityResult(
				DocumentViewIdentityOutcome.Failed,
				Failure(DocumentViewOperationFailureCodes.ViewIdentityUpdateFailed, failure)
			);
		}

		if (!string.Equals(oldDocumentUri?.ToString(), DocumentUri?.ToString(), StringComparison.Ordinal))
			DocumentRenamed?.Invoke(this, EventArgs.Empty);

		return new DocumentViewIdentityResult(DocumentViewIdentityOutcome.Updated);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="result"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The acknowledgment of the view's own publication moves the base of the edits to the snapshot
	/// of the result, and a publication held back meanwhile follows against the new base. When another writer changed
	/// the document first, the view merges its typed change into the newer text by line hunks and publishes the result,
	/// unless a hunk of each side overlaps with different lines, which <see cref="HasConflict"/> reports
	/// while the acknowledgment still counts as applied. An applied change that is not the view's own publication,
	/// such as a discard, replaces the editor text.
	/// </para>
	/// <para>
	/// A snapshot older than the one the view holds is ignored, and a view with no open document,
	/// or a disposed one, reports <see cref="DocumentViewApplyOutcome.Failed"/>.
	/// </para>
	/// </remarks>
	public ValueTask<DocumentViewApplyResult> AcknowledgeApplyAsync(DocumentMutationResult result, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(result);
		return new ValueTask<DocumentViewApplyResult>(AcknowledgeApplyCore(result));
	}

	private DocumentViewApplyResult AcknowledgeApplyCore(DocumentMutationResult result)
	{
		if (_isDisposed || _synchronized is null)
			return new DocumentViewApplyResult(DocumentViewApplyOutcome.Failed, NoDocument(DocumentViewOperationFailureCodes.ViewAcknowledgeFailed));

		bool applied = result.Applied && result.Snapshot is not null;
		bool isOwnPublication = _publication.Acknowledges(result, applied);
		bool isRepublishMarked = isOwnPublication && _publication.Complete();

		// The refusal of a publication for a document that moved away answers with the one that has its old place, which the view does not show.
		if (result.Snapshot is { } snapshot && !IsOlderThanHeld(snapshot) && (applied || snapshot.DocumentKey == _synchronized.DocumentKey))
		{
			if (applied && !isOwnPublication)
			{
				if (Adopt(snapshot) is { } exception)
				{
					return new DocumentViewApplyResult(
						DocumentViewApplyOutcome.Failed,
						Failure(DocumentViewOperationFailureCodes.ViewAcknowledgeFailed, exception)
					);
				}
			}
			else if (isOwnPublication && IsChangedByAnotherWriter(result, snapshot))
			{
				return FollowAnotherWriter(snapshot, publishes: true) is { } exception
					? new DocumentViewApplyResult(
						DocumentViewApplyOutcome.Failed,
						Failure(DocumentViewOperationFailureCodes.ViewAcknowledgeFailed, exception)
					)
					: new DocumentViewApplyResult(DocumentViewApplyOutcome.Applied);
			}
			else if (!(applied && isOwnPublication) && !string.Equals(snapshot.Content, SynchronizedText, StringComparison.Ordinal))
			{
				if (FollowAnotherWriter(snapshot, publishes: false) is { } exception)
				{
					return new DocumentViewApplyResult(
						DocumentViewApplyOutcome.Failed,
						Failure(DocumentViewOperationFailureCodes.ViewAcknowledgeFailed, exception)
					);
				}
			}
			else
			{
				Rebase(snapshot);
			}
		}

		// The republish raises inside this acknowledgment, so it runs last, after the view recorded the new base.
		if (isRepublishMarked)
			PublishPending();

		return applied ? new DocumentViewApplyResult(DocumentViewApplyOutcome.Applied) : StoreRejected(result);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// While an earlier publication awaits its acknowledgment, the view raises
	/// nothing and publishes again once that acknowledgment arrives, because both would carry the same base version.
	/// A view with a conflict raises nothing, and neither does a call after disposal, such as a debounced tick
	/// that fires late. The raise happens inside the call, which returns a completed task.
	/// </remarks>
	public ValueTask PublishPendingEditsAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		PublishPending();

		return ValueTask.CompletedTask;
	}

	private void PublishPending()
	{
		_publishDebouncer?.Cancel();

		if (HasConflict)
			return;

		if (HasPendingEdits)
			Publish();
		else
			_held.DropFinished();
	}

	/// <summary>Ends a conflict with the view's side of each conflicting region and publishes the result.</summary>
	/// <remarks>
	/// Call it on the dispatcher thread; a view without a conflict does nothing. Every hunk of either side
	/// that conflicts with none stays, so the other writer loses only its side of the conflicting regions.
	/// When the store changed again meanwhile, the publication is rejected, and the view merges
	/// or reports a conflict as it does for any other publication. A <see cref="ReplaceText"/> that throws propagates,
	/// and the conflict stays.
	/// </remarks>
	public void KeepViewText() => Resolve(keepsViewSide: true);

	/// <summary>Ends a conflict with the store's side of each conflicting region and publishes the result.</summary>
	/// <remarks>
	/// A host that lets
	/// the user decide offers it beside <see cref="KeepViewText"/> as the choice that accepts the other writer's text.
	/// Call it on the dispatcher thread; a view without a conflict does nothing. Every hunk of either side
	/// that conflicts with none stays, so the typed text loses only its side of the conflicting regions.
	/// A store that changed again meanwhile answers the publication with its newer snapshot, which the view merges.
	/// A <see cref="ReplaceText"/> that throws propagates, and the conflict stays.
	/// </remarks>
	public void TakeStoreText() => Resolve(keepsViewSide: false);

	/// <summary>
	/// Ends <paramref name="request"/> when it is the publication in flight, because its apply threw
	/// and no acknowledgment follows.
	/// </summary>
	/// <param name="request">The replacement whose apply threw.</param>
	/// <remarks>
	/// The text stays pending, so the next change or save publishes it again.
	/// </remarks>
	internal void EndLostPublication(DocumentReplaceRequest request)
	{
		if (_publication.IsInFlight(request))
			_ = _publication.Complete();
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The view forgets a publication that awaits its acknowledgment, a conflict and its <see cref="SavedText"/>,
	/// which raises <see cref="SavedTextChanged"/> when it had one, and retries a read-only restore that a lease
	/// release left pending.
	/// </remarks>
	public ValueTask CloseAsync(CancellationToken cancellationToken = default)
	{
		_publishDebouncer?.Cancel();
		_synchronized = null;
		_ = _publication.Complete();

		// A restore that fails again stays pending, and the next lease release retries it.
		_ = _leases.RetryRestore();

		RaiseDirtyChanged();
		SetConflict(null);
		ForgetSavedText();

		return ValueTask.CompletedTask;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The first acquisition saves <see cref="IsReadOnly"/> and sets it, and a nested acquisition only counts.
	/// A view with no open document, or a disposed one, reports a failure and leaves the editor alone.
	/// </remarks>
	public ValueTask<DocumentViewDeleteLeaseResult> AcquireDeleteLeaseAsync(CancellationToken cancellationToken = default)
	{
		if (_isDisposed)
			return new ValueTask<DocumentViewDeleteLeaseResult>(FailedLease("The view is disposed."));

		return new ValueTask<DocumentViewDeleteLeaseResult>(_synchronized is null ? FailedLease(NoDocumentMessage) : _leases.Acquire());
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The release of the last held lease restores <see cref="IsReadOnly"/>, also after a close, so a lease acquired
	/// before the close does not leave the editor read-only. A release counts down even when the restore throws,
	/// and the next release of the last held lease or <see cref="CloseAsync"/> retries the restore. A disposed view reports
	/// a failure.
	/// </remarks>
	public ValueTask<DocumentViewDeleteLeaseResult> ReleaseDeleteLeaseAsync(CancellationToken cancellationToken = default) =>
		new(_isDisposed ? FailedLease("The view is disposed.") : _leases.Release());

	/// <remarks>
	/// Call it on the dispatcher thread, because it cancels the debounced publication that the dispatcher runs.
	/// </remarks>
	public void Dispose()
	{
		Dispose(disposing: true);
		GC.SuppressFinalize(this);
	}

	/// <summary>Stops the debounced publication and forgets a publication that awaits its acknowledgment.</summary>
	/// <param name="disposing"><see langword="true"/> when <see cref="Dispose()"/> called it.</param>
	protected virtual void Dispose(bool disposing)
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		if (!disposing)
			return;

		_publishDebouncer?.Dispose();
		_ = _publication.Complete();
	}

	/// <summary>Returns the text the editor shows.</summary>
	protected abstract string ReadText();

	/// <summary>Makes <paramref name="text"/> the text the editor shows.</summary>
	/// <param name="text">
	/// The text of the snapshot the view adopts, or the typed text with another writer's change merged in.
	/// </param>
	/// <remarks>
	/// Replace only the runs of lines and the characters that differ,
	/// as <c>ReplaceText</c> of an editor binding does, so the caret, the selection and the scroll
	/// position outside them stay. The view ignores a <see cref="HandleTextChanged"/> call that the replacement raises.
	/// When it throws, the view keeps the snapshot it had unless the editor shows the new text anyway, so other editor
	/// text counts as pending edits.
	/// </remarks>
	protected abstract void ReplaceText(string text);

	/// <summary>
	/// Updates the dirty state after the editor text changed, and publishes the text when the publish delay asks
	/// for it.
	/// </summary>
	/// <remarks>
	/// A view that holds its text back raises <see cref="Edited"/> after each change. A call after disposal is ignored,
	/// because an editor can raise a change while it is torn down.
	/// </remarks>
	protected void HandleTextChanged()
	{
		if (_isDisposed || _isReplacing)
			return;

		_held.Note(TypingResolver?.Invoke(), ReadText());
		RaiseDirtyChanged();

		if (_publishesOnEachChange)
		{
			PublishPending();
		}
		else
		{
			if (_publishDebouncer is not null && HasPendingEdits)
				_publishDebouncer.Arm(PublishPending);

			Edited?.Invoke(this, EventArgs.Empty);
		}
	}

	private static DocumentOperationFailure Failure(string code, Exception exception) => new(code, exception.Message, exception);

	private static DocumentOperationFailure NoDocument(string code) => new(code, NoDocumentMessage);

	private static DocumentViewDeleteLeaseResult FailedLease(string message) =>
		new(DocumentViewDeleteLeaseOutcome.Failed, new DocumentOperationFailure(DocumentViewOperationFailureCodes.DeleteLeaseFailed, message));

	private static DocumentViewApplyResult StoreRejected(DocumentMutationResult result)
	{
		return new(
			DocumentViewApplyOutcome.Failed,
			new DocumentOperationFailure(DocumentViewOperationFailureCodes.ViewApplyFailed, $"The store answered {result.Outcome}.")
		);
	}

	private bool IsOlderThanHeld(DocumentSnapshot snapshot) =>
		_synchronized is { } held && held.DocumentKey == snapshot.DocumentKey && snapshot.Version < held.Version;

	// The store rejects a publication as stale when another writer changed the same document instance after the base the publication carries.
	private bool IsChangedByAnotherWriter(DocumentMutationResult result, DocumentSnapshot snapshot)
	{
		return result.Outcome == DocumentMutationOutcome.StaleVersion
			&& _synchronized is { } held
			&& held.DocumentKey == snapshot.DocumentKey
			&& snapshot.Version > held.Version;
	}

	// Moves the base of a view that holds pending edits onto a snapshot whose text another writer changed. The typed change
	// merges into it by line hunks (ThreeWayMerger). A merge shows the merged text and, when asked, publishes it. A
	// conflicting region keeps the typed text pending against the snapshot and opens a conflict, which keeps its base and
	// follows the newer store text that its resolution merges, unless the conflict policy settles the region with one side,
	// which then merges like any other change. Returns the exception of a replacement that threw, which keeps
	// the base the view had, so the next move merges again.
	private Exception? FollowAnotherWriter(DocumentSnapshot snapshot, bool publishes)
	{
		if (HasConflict)
		{
			Rebase(snapshot);
			return null;
		}

		// The earlier typists wrote into the text before the change of the other writer, so their texts cannot be published after it.
		_held.DropFinished();

		string typed = ReadText();

		if (string.Equals(typed, SynchronizedText, StringComparison.Ordinal) || string.Equals(typed, snapshot.Content, StringComparison.Ordinal))
			return Adopt(snapshot);

		if (string.Equals(snapshot.Content, SynchronizedText, StringComparison.Ordinal))
		{
			Rebase(snapshot);
		}
		else if (MergedText(ThreeWayMerger.Merge(baseText: SynchronizedText, currentText: typed, incomingText: snapshot.Content)) is { } merged)
		{
			// The editor replaces only the lines the other writer changed, so the caret stays where the typing put it.
			try
			{
				if (!string.Equals(merged, typed, StringComparison.Ordinal))
					SetText(merged);
			}
			catch (Exception exception)
			{
				return exception;
			}

			Rebase(snapshot);
		}
		else
		{
			string conflictBaseText = SynchronizedText;
			Rebase(snapshot);
			SetConflict(conflictBaseText);

			return null;
		}

		if (publishes)
			Publish();

		return null;
	}

	// The text of a merge that needs no decision of the host: a merge without conflicts, or one whose conflicts the policy of the view settles with
	// one side. A merge that the host decides returns null.
	private string? MergedText(MergeResult merge)
	{
		if (!merge.HasConflicts)
			return merge.GetText();

		return _conflictPolicy switch
		{
			DocumentTextViewConflictPolicy.KeepViewText => merge.DecideAll(MergeDecision.Current).GetText(),
			DocumentTextViewConflictPolicy.TakeStoreText => merge.DecideAll(MergeDecision.Incoming).GetText(),
			_ => null,
		};
	}

	// Ends a conflict with one side of each conflicting region, keeps every other hunk of both sides, and publishes the result.
	private void Resolve(bool keepsViewSide)
	{
		if (_isDisposed || _conflictBaseText is not { } conflictBaseText || _synchronized is not { } snapshot)
			return;

		string typed = ReadText();

		string resolved = ThreeWayMerger
			.Merge(baseText: conflictBaseText, currentText: typed, incomingText: snapshot.Content)
			.DecideAll(keepsViewSide ? MergeDecision.Current : MergeDecision.Incoming)
			.GetText();

		if (!string.Equals(resolved, typed, StringComparison.Ordinal))
			SetText(resolved);

		// A handler of the end of the conflict asks whether the view holds typing back, which the shown text tells.
		RaiseDirtyChanged();
		SetConflict(null);
		Publish();
	}

	// Raises the editor text against the synchronized snapshot, unless the view is disposed or an earlier publication awaits its acknowledgment.
	// A text that several people typed is raised once for each of them, so each has a step of their own in the undo history.
	// Every publication passes here, so a disposal during an earlier step of its path stops it.
	private void Publish()
	{
		bool isMoreHeld;

		do
		{
			if (_isDisposed || _synchronized is not { } snapshot || ApplyRequested is not { } handler || _publication.TryHoldBack())
				return;

			(string text, DocumentTypingContext? typing) = _held.TakeNext(ReadText());
			isMoreHeld = _held.HasFinished || !string.Equals(text, ReadText(), StringComparison.Ordinal);

			var request = new DocumentReplaceRequest(snapshot.Identity, text, WithStyleOf(text, snapshot.FileFormat));

			// An inline dispatcher acknowledges inside the raise, so the publication is recorded first.
			_publication.Record(request);
			handler(this, new ApplyRequestedEventArgs(request) { Typing = typing });
		} while (isMoreHeld && !HasConflict && HasPendingEdits);
	}

	// The line terminator style describes the text, so a publication carries the style of the text it publishes, and an edit
	// of the terminators needs no call of the host. A text without a line terminator has no style of its own, so it takes the
	// style of the file it was read from. Typing a terminator and undoing it then leaves the document clean, even when the
	// file has none. A view that never saw the file text keeps the style the document recorded.
	private TextFileFormat WithStyleOf(string text, TextFileFormat format)
	{
		LineTerminatorStyle detected = LineTerminatorDetector.Detect(text);

		if (detected == LineTerminatorStyle.None)
			detected = _savedLineTerminatorStyle ?? format.LineTerminatorStyle;

		return format with
		{
			LineTerminatorStyle = detected,
		};
	}

	// Sets the snapshot text, then records the snapshot, so a replacement that throws leaves the view on the snapshot it had. The view still
	// records it when the editor shows the snapshot text anyway, because that text is no pending edit. Returns the exception of a failed replacement.
	private Exception? Adopt(DocumentSnapshot snapshot)
	{
		try
		{
			SetText(snapshot.Content);
		}
		catch (Exception exception)
		{
			if (string.Equals(ReadText(), snapshot.Content, StringComparison.Ordinal))
			{
				Rebase(snapshot);
				SetConflict(null);
			}

			return exception;
		}

		Rebase(snapshot);
		SetConflict(null);

		return null;
	}

	// Replaces the editor text while the view ignores the change notifications the replacement raises.
	private void SetText(string text)
	{
		_held.DropFinished();
		_isReplacing = true;

		try
		{
			ReplaceText(text);
		}
		finally
		{
			_isReplacing = false;
		}
	}

	private void Rebase(DocumentSnapshot snapshot)
	{
		_synchronized = snapshot;
		SynchronizedText = snapshot.Content;

		RaiseDirtyChanged();
		FollowSavedText(snapshot);
	}

	// A snapshot without unsaved changes holds the text of the file, and a new saved version means the file was written or read again.
	private void FollowSavedText(DocumentSnapshot snapshot)
	{
		if (
			snapshot.IsDirty
			|| (SavedText is not null && snapshot.DocumentKey == _savedDocumentKey && snapshot.SavedVersion == _savedVersion)
		)
		{
			return;
		}

		SavedText = snapshot.Text;

		_savedDocumentKey = snapshot.DocumentKey;
		_savedVersion = snapshot.SavedVersion;
		_savedLineTerminatorStyle = snapshot.FileFormat.LineTerminatorStyle;

		SavedTextChanged?.Invoke(this, EventArgs.Empty);
	}

	// The saved text belongs to the document the view closes, so another document starts with none, whatever its saved version.
	private void ForgetSavedText()
	{
		if (SavedText is null)
			return;

		SavedText = null;

		_savedDocumentKey = null;
		_savedVersion = 0;
		_savedLineTerminatorStyle = null;

		SavedTextChanged?.Invoke(this, EventArgs.Empty);
	}

	private void RaiseDirtyChanged()
	{
		_wasPending = HasPendingEdits;
		bool isDirty = _wasPending || _synchronized?.IsDirty == true;

		if (isDirty == _wasDirty)
			return;

		_wasDirty = isDirty;
		DirtyChanged?.Invoke(this, EventArgs.Empty);
	}

	private void SetConflict(string? conflictBaseText)
	{
		bool hadConflict = HasConflict;
		_conflictBaseText = conflictBaseText;

		if (HasConflict != hadConflict)
			ConflictChanged?.Invoke(this, EventArgs.Empty);
	}
}
