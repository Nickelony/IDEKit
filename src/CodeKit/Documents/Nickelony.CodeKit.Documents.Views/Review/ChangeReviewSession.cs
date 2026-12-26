using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextDiff;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Views.Review;

/// <summary>
/// Lets the user accept or reject the hunks of a change to one or more tracked documents, and applies the decisions.
/// </summary>
/// <remarks>
/// <para>
/// A change runs from a before text to an after text, and the hunks between them are the pending hunks. The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsHistoryGuide.md#reviewing-a-change">reviewing a change</see>
/// section covers what a hunk shows where typing and the change touch the same lines.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// A proposal is a change the document does not hold yet. Accepting a hunk replaces the document with its text
/// plus that hunk through <see cref="IDocumentViewCoordinator.ReplaceAsync"/>, so every view follows and an editor
/// records one undo step. Rejecting a hunk takes it out of the proposal and leaves the document alone.
/// </description>
/// </item>
/// <item>
/// <description>
/// An applied change, such as a write of another program to the file of an open document, is a change
/// the document holds already. Accepting a hunk leaves the document alone, and rejecting one replaces the document
/// with the earlier lines of that hunk in one undo step.
/// </description>
/// </item>
/// <item>
/// <description>
/// Every action first has the views publish their edits and compares the store's text
/// with the text the review last saw. A document that changed since then, because the user typed or undid a decision,
/// is diffed again. The action does nothing and reports <see cref="ChangeReviewOutcome.Rebased"/>, so a hunk
/// never lands on text it was not computed for.
/// </description>
/// </item>
/// <item>
/// <description>
/// The typed text carries into the other side of the change, so a hunk never removes a line the user typed.
/// </description>
/// </item>
/// <item><description>The actions run one at a time, and they are safe to call from any thread.</description></item>
/// <item>
/// <description>
/// A document that took another URI keeps its place in the review under the new one. A document that closed
/// leaves the review, and the action that notices it reports <see cref="ChangeReviewOutcome.DocumentClosed"/>
/// after the other documents took the action.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class ChangeReviewSession : IDisposable
{
	// A document can take another URI again while the session looks for its new one; a few attempts settle every realistic race.
	private const int MaxFollowAttempts = 3;

	private readonly IDocumentViewCoordinator _coordinator;
	private readonly DocumentUriComparer _comparer;
	private readonly SemaphoreSlim _gate = new(1, 1);
	private readonly CancellationTokenSource _disposal = new();
	private readonly List<ReviewedState> _states;

	private volatile IReadOnlyList<ChangeReviewDocument> _documents;
	private volatile bool _isDisposed;

	private ChangeReviewSession(IDocumentViewCoordinator coordinator, List<ReviewedState> states)
	{
		_coordinator = coordinator;
		_comparer = coordinator.Documents.Options.IdentityPolicy.Comparer;
		_states = states;
		_documents = [.. states.Select(state => state.ToDocument())];

		_coordinator.AttachedDocumentChanged += HandleAttachedDocumentChanged;
	}

	/// <summary>
	/// Raised after the text of a reviewed document changed without an action of this session, or the document took
	/// another URI or closed.
	/// </summary>
	/// <remarks>
	/// It is raised on the thread of the coordinator's dispatcher, so a host that shows the review
	/// calls <see cref="RefreshAsync"/>.
	/// </remarks>
	public event EventHandler<ReviewedDocumentChangedEventArgs>? ReviewedDocumentChanged;

	/// <summary>
	/// Raised, on the thread that ran the action, after an action changed what <see cref="Documents"/> reports,
	/// so every host that shows the review shows the new hunks.
	/// </summary>
	/// <remarks>
	/// The thread is any thread, so a handler that touches a control marshals itself.
	/// </remarks>
	public event EventHandler? DocumentsChanged;

	/// <summary>The reviewed documents in the order of the proposals, as they stand after the latest action.</summary>
	public IReadOnlyList<ChangeReviewDocument> Documents => _documents;

	/// <summary>Whether no document has a pending hunk.</summary>
	public bool IsResolved => _documents.All(document => document.IsResolved);

	/// <summary>Finds the state of one reviewed document.</summary>
	/// <param name="documentUri">The document to find, compared by the identity policy of the store.</param>
	/// <param name="document">The state of the document, as it stands after the latest action.</param>
	/// <returns>
	/// <see langword="true"/> when the review holds the document; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	public bool TryGetDocument(DocumentUri documentUri, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ChangeReviewDocument? document)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		document = _documents.FirstOrDefault(candidate => _comparer.Equals(candidate.DocumentUri, documentUri));
		return document is not null;
	}

	/// <summary>
	/// Finds a document of the review again from an earlier state of it, by the key that a rename keeps.
	/// </summary>
	/// <param name="earlier">A state of the document that <see cref="Documents"/> listed earlier.</param>
	/// <param name="current">The state of the document now, which names it by its current URI.</param>
	/// <returns>
	/// <see langword="true"/> when the review still holds the document; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="earlier"/> is <see langword="null"/>.</exception>
	public bool TryGetCurrent(ChangeReviewDocument earlier, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ChangeReviewDocument? current)
	{
		ArgumentNullException.ThrowIfNull(earlier);

		current = _documents.FirstOrDefault(candidate => candidate.DocumentKey == earlier.DocumentKey);
		return current is not null;
	}

	/// <summary>Starts a review of the proposals against the text the documents hold now.</summary>
	/// <param name="coordinator">
	/// The coordinator whose store holds the documents and whose views follow an accepted hunk.
	/// </param>
	/// <param name="proposals">The proposed text of each document; each document appears once.</param>
	/// <param name="cancellationToken">A token that can cancel the start.</param>
	/// <returns>
	/// The result, which holds the review, with the hunks between the text of each document and its proposal, or the
	/// state that stopped the start.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="coordinator"/> or <paramref name="proposals"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException"><paramref name="proposals"/> is empty or names a document twice.</exception>
	/// <remarks>
	/// The documents must be open, because a document that no view shows would take an accepted hunk
	/// where nobody sees it. A document that the store does not track, that no view shows, or that a view blocks, and a
	/// canceled token, end the start through its result, as every later action of the session does.
	/// </remarks>
	public static Task<ChangeReviewStartResult> StartAsync(
		IDocumentViewCoordinator coordinator,
		IEnumerable<ChangeProposal> proposals,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(coordinator);
		ArgumentNullException.ThrowIfNull(proposals);

		return StartCoreAsync(
			coordinator,
			documents: [.. proposals.Select(proposal => (proposal.DocumentUri, proposal.ProposedText))],
			isApplied: false,
			parameterName: nameof(proposals),
			cancellationToken
		);
	}

	/// <summary>Starts a review of changes the documents hold already, against the text they held before.</summary>
	/// <param name="coordinator">
	/// The coordinator whose store holds the documents and whose views follow a rejected hunk.
	/// </param>
	/// <param name="changes">The text before the change of each document; each document appears once.</param>
	/// <param name="cancellationToken">A token that can cancel the start.</param>
	/// <returns>
	/// The result, which holds the review, with the hunks between the text each document held before and the text it
	/// holds now, or the state that stopped the start.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="coordinator"/> or <paramref name="changes"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException"><paramref name="changes"/> is empty or names a document twice.</exception>
	/// <remarks>
	/// <para>
	/// The review takes the text the store holds when it starts as the after text, so a host
	/// starts it right after the change, such as from the reload hook of <see cref="DocumentViewReloadHooksFactory"/>.
	/// Accepting a hunk keeps it, and rejecting one gives the document the lines it held before, in one undo step
	/// that leaves the document with unsaved changes.
	/// </para>
	/// <para>
	/// The documents must be open, because a document that no view shows would take a rejected hunk
	/// where nobody sees it. A document that the store does not track, that no view shows, or that a view blocks, and a
	/// canceled token, end the start through its result, as every later action of the session does.
	/// </para>
	/// </remarks>
	public static Task<ChangeReviewStartResult> StartAppliedAsync(
		IDocumentViewCoordinator coordinator,
		IEnumerable<AppliedChange> changes,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(coordinator);
		ArgumentNullException.ThrowIfNull(changes);

		return StartCoreAsync(
			coordinator,
			documents: [.. changes.Select(change => (change.DocumentUri, change.BeforeText))],
			isApplied: true,
			parameterName: nameof(changes),
			cancellationToken
		);
	}

	/// <summary>Accepts one hunk, so the document holds its lines of the after text.</summary>
	/// <param name="documentUri">The reviewed document.</param>
	/// <param name="hunk">A pending hunk of <see cref="ChangeReviewDocument.Diff"/>, found by its line runs.</param>
	/// <param name="cancellationToken">A token that can cancel the action before it changes the document.</param>
	/// <returns>How the action ended.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="hunk"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The session was disposed.</exception>
	/// <remarks>
	/// A proposal replaces the document in one undo step, and an applied change leaves the document alone.
	/// </remarks>
	public Task<ChangeReviewResult> AcceptHunkAsync(DocumentUri documentUri, DiffHunk hunk, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(hunk);

		return RunAsync(
			async () =>
			{
				if (!TryFind(documentUri, out ReviewedState? state))
					return new ChangeReviewResult(ChangeReviewOutcome.DocumentNotFound, documentUri);

				if (state.IsEnded)
					return new ChangeReviewResult(ChangeReviewOutcome.DocumentClosed, state.DocumentUri);

				if (await SyncAsync(state, cancellationToken).ConfigureAwait(false) is { } stopped)
					return stopped;

				if (state.FindHunk(hunk) is not { } pending)
					return new ChangeReviewResult(ChangeReviewOutcome.HunkNotFound, state.DocumentUri);

				string before = state.Diff.GetStageEdit(pending).ApplyTo(state.Before);

				return await DecideAsync(state, before, after: state.After, accepted: 1, rejected: 0, cancellationToken).ConfigureAwait(false);
			},

			cancellationToken
		);
	}

	/// <summary>Rejects one hunk, so the document holds its lines of the before text.</summary>
	/// <param name="documentUri">The reviewed document.</param>
	/// <param name="hunk">A pending hunk of <see cref="ChangeReviewDocument.Diff"/>, found by its line runs.</param>
	/// <param name="cancellationToken">A token that can cancel the action before it changes the document.</param>
	/// <returns>How the action ended.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="hunk"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The session was disposed.</exception>
	/// <remarks>
	/// A proposal drops the hunk and leaves the document alone, and an applied change replaces the document
	/// in one undo step.
	/// </remarks>
	public Task<ChangeReviewResult> RejectHunkAsync(DocumentUri documentUri, DiffHunk hunk, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(hunk);

		return RunAsync(
			async () =>
			{
				if (!TryFind(documentUri, out ReviewedState? state))
					return new ChangeReviewResult(ChangeReviewOutcome.DocumentNotFound, documentUri);

				if (state.IsEnded)
					return new ChangeReviewResult(ChangeReviewOutcome.DocumentClosed, state.DocumentUri);

				if (await SyncAsync(state, cancellationToken).ConfigureAwait(false) is { } stopped)
					return stopped;

				if (state.FindHunk(hunk) is not { } pending)
					return new ChangeReviewResult(ChangeReviewOutcome.HunkNotFound, state.DocumentUri);

				string after = state.Diff.GetRevertEdit(pending).ApplyTo(state.After);

				return await DecideAsync(state, before: state.Before, after, accepted: 0, rejected: 1, cancellationToken).ConfigureAwait(false);
			},

			cancellationToken
		);
	}

	/// <summary>Accepts every pending hunk of the documents, each document in one undo step at most.</summary>
	/// <param name="cancellationToken">A token that can cancel the action before it changes the next document.</param>
	/// <returns>
	/// How the action ended. A document that stopped it keeps its pending hunks,
	/// and the documents before it keep the change they took. A document that closed is skipped, and the action reports
	/// <see cref="ChangeReviewOutcome.DocumentClosed"/> after the others took it.
	/// </returns>
	/// <exception cref="ObjectDisposedException">The session was disposed.</exception>
	public Task<ChangeReviewResult> AcceptAllAsync(CancellationToken cancellationToken = default)
	{
		return RunAsync(
			() =>
				ForEachDocumentAsync(
					(state, token) =>
						state.Diff.HasChanges
							? DecideAsync(
								state,
								before: state.After,
								after: state.After,
								accepted: state.Diff.Hunks.Count,
								rejected: 0,
								cancellationToken: token
							)
							: Task.FromResult(Complete()),

					cancellationToken
				),

			cancellationToken
		);
	}

	/// <summary>Rejects every pending hunk of the documents, each document in one undo step at most.</summary>
	/// <param name="cancellationToken">A token that can cancel the action before it changes the next document.</param>
	/// <returns>
	/// How the action ended. A document that stopped it keeps its pending hunks,
	/// and the documents before it keep the change they took. A document that closed is skipped, and the action reports
	/// <see cref="ChangeReviewOutcome.DocumentClosed"/> after the others took it.
	/// </returns>
	/// <exception cref="ObjectDisposedException">The session was disposed.</exception>
	public Task<ChangeReviewResult> RejectAllAsync(CancellationToken cancellationToken = default)
	{
		return RunAsync(
			() =>
				ForEachDocumentAsync(
					(state, token) =>
						state.Diff.HasChanges
							? DecideAsync(
								state,
								before: state.Before,
								after: state.Before,
								accepted: 0,
								rejected: state.Diff.Hunks.Count,
								cancellationToken: token
							)
							: Task.FromResult(Complete()),

					cancellationToken
				),

			cancellationToken
		);
	}

	/// <summary>
	/// Gives every document the text it held when the review started or last diffed it again, so the decisions
	/// that changed it are pending again.
	/// </summary>
	/// <param name="cancellationToken">A token that can cancel the action before it changes the next document.</param>
	/// <returns>
	/// How the action ended. A document that changed meanwhile is diffed again and keeps its text,
	/// so no change of the user is overwritten. A document that closed is skipped, and the action reports
	/// <see cref="ChangeReviewOutcome.DocumentClosed"/> after the others took it.
	/// </returns>
	/// <exception cref="ObjectDisposedException">The session was disposed.</exception>
	/// <remarks>
	/// The decisions that left the document alone stay, so a rejected hunk of a proposal stays rejected and an accepted
	/// hunk of an applied change stays accepted. Each document is restored in one undo step.
	/// </remarks>
	public Task<ChangeReviewResult> RestoreAsync(CancellationToken cancellationToken = default) =>
		RunAsync(() => ForEachDocumentAsync(RestoreDocumentAsync, cancellationToken), cancellationToken);

	/// <summary>
	/// Compares each document with the text the review addressed and diffs the ones that changed again.
	/// </summary>
	/// <param name="cancellationToken">A token that can cancel the action.</param>
	/// <returns>
	/// <see cref="ChangeReviewOutcome.DocumentClosed"/> when a document closed
	/// since the last action, otherwise <see cref="ChangeReviewOutcome.Rebased"/> when at least one document changed,
	/// and <see cref="ChangeReviewOutcome.Completed"/> when none did.
	/// </returns>
	/// <exception cref="ObjectDisposedException">The session was disposed.</exception>
	public Task<ChangeReviewResult> RefreshAsync(CancellationToken cancellationToken = default)
	{
		return RunAsync(
			async () =>
			{
				ChangeReviewResult? closed = null;
				ChangeReviewResult? rebased = null;

				foreach (ReviewedState state in _states.Where(state => !state.IsEnded))
				{
					ChangeReviewResult? stopped = await SyncAsync(state, cancellationToken).ConfigureAwait(false);

					switch (stopped?.Outcome)
					{
						case null:
							break;

						case ChangeReviewOutcome.DocumentClosed:
							closed ??= stopped;
							break;

						case ChangeReviewOutcome.Rebased:
							rebased ??= stopped;
							break;

						default:
							return stopped;
					}
				}

				return closed ?? rebased ?? Complete();
			},

			cancellationToken
		);
	}

	/// <summary>Stops watching the documents, which keep the hunks that were accepted.</summary>
	/// <remarks>
	/// The action that runs finishes, and an action that waits for it throws <see cref="ObjectDisposedException"/>.
	/// </remarks>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;
		_coordinator.AttachedDocumentChanged -= HandleAttachedDocumentChanged;

		// The gate stays usable, because the action that holds it releases it when it ends and a waiter that is canceled here leaves it alone.
		_disposal.Cancel();
	}

	private static async Task<ChangeReviewStartResult> StartCoreAsync(
		IDocumentViewCoordinator coordinator,
		(DocumentUri DocumentUri, string Other)[] documents,
		bool isApplied,
		string parameterName,
		CancellationToken cancellationToken
	)
	{
		if (documents.Length == 0)
			throw new ArgumentException("A review needs at least one document.", parameterName);

		DocumentUriComparer comparer = coordinator.Documents.Options.IdentityPolicy.Comparer;

		// The caller errors are found before any document is looked at, so a runtime state of an earlier document never hides one.
		var seen = new HashSet<DocumentUri>(comparer);

		foreach ((DocumentUri documentUri, _) in documents)
		{
			if (!seen.Add(documentUri))
				throw new ArgumentException($"The review names {documentUri} twice.", parameterName);
		}

		var states = new List<ReviewedState>(documents.Length);

		foreach ((DocumentUri documentUri, string other) in documents)
		{
			if (cancellationToken.IsCancellationRequested)
				return new ChangeReviewStartResult(ChangeReviewStartOutcome.Canceled, DocumentUri: documentUri);

			if (!coordinator.Documents.TryGetSnapshot(documentUri, out DocumentSnapshot? tracked))
				return new ChangeReviewStartResult(ChangeReviewStartOutcome.DocumentNotTracked, DocumentUri: documentUri);

			if (!coordinator.AttachedDocuments.Any(attached => attached.DocumentKey == tracked.DocumentKey))
				return new ChangeReviewStartResult(ChangeReviewStartOutcome.NoView, DocumentUri: documentUri);

			DocumentViewCoordinatorPublicationResult published = await coordinator
				.PublishPendingEditsAsync(tracked.DocumentUri, cancellationToken)
				.ConfigureAwait(false);

			if (published.ViewSynchronization.Outcome == DocumentViewSynchronizationOutcome.Canceled)
				return new ChangeReviewStartResult(ChangeReviewStartOutcome.Canceled, DocumentUri: documentUri);

			if (published.Snapshot is not { } snapshot)
			{
				return new ChangeReviewStartResult(
					published.IsTracked ? ChangeReviewStartOutcome.Blocked : ChangeReviewStartOutcome.DocumentNotTracked,
					DocumentUri: documentUri
				);
			}

			states.Add(new ReviewedState(documentUri, snapshot, other, isApplied));
		}

		return new ChangeReviewStartResult(ChangeReviewStartOutcome.Started, new ChangeReviewSession(coordinator, states));
	}

	private static ChangeReviewResult Complete() => new(ChangeReviewOutcome.Completed);

	private static bool IsAnotherDocument(ReviewedState state, DocumentViewCoordinatorPublicationResult published) =>
		published.Snapshot is { } snapshot && snapshot.DocumentKey != state.DocumentKey;

	// The URI the store tracks the document under now, or null when no tracked document has its key.
	private DocumentUri? FindRenamed(ReviewedState state)
	{
		foreach (DocumentSnapshot snapshot in _coordinator.Documents.GetSnapshots())
		{
			if (snapshot.DocumentKey == state.DocumentKey)
				return snapshot.DocumentUri;
		}

		return null;
	}

	private bool TryFind(DocumentUri documentUri, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ReviewedState? state)
	{
		state = _states.Find(candidate => _comparer.Equals(candidate.DocumentUri, documentUri));
		return state is not null;
	}

	private async Task<ChangeReviewResult> RunAsync(Func<Task<ChangeReviewResult>> actionAsync, CancellationToken cancellationToken)
	{
		ObjectDisposedException.ThrowIf(_isDisposed, this);

		// A disposal ends the wait for the gate, so an action that queued behind another one does not wait for good.
		using var waiting = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _disposal.Token);

		try
		{
			await _gate.WaitAsync(waiting.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			ObjectDisposedException.ThrowIf(_isDisposed, this);
			return new ChangeReviewResult(ChangeReviewOutcome.Canceled);
		}

		try
		{
			ObjectDisposedException.ThrowIf(_isDisposed, this);
			return await actionAsync().ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return new ChangeReviewResult(ChangeReviewOutcome.Canceled);
		}
		finally
		{
			IReadOnlyList<ChangeReviewDocument> previous = _documents;

			_documents = [.. _states.Where(state => !state.IsEnded).Select(state => state.ToDocument())];
			_gate.Release();

			if (!_isDisposed && !previous.SequenceEqual(_documents))
				DocumentsChanged?.Invoke(this, EventArgs.Empty);
		}
	}

	// Runs a step on every document that is still in the review, in order. A document that closed is skipped and reported once the others took
	// the step, and any other result that is not a success stops the action at that document.
	private async Task<ChangeReviewResult> ForEachDocumentAsync(
		Func<ReviewedState, CancellationToken, Task<ChangeReviewResult>> stepAsync,
		CancellationToken cancellationToken
	)
	{
		ChangeReviewResult? closed = null;

		foreach (ReviewedState state in _states.Where(state => !state.IsEnded))
		{
			ChangeReviewResult result =
				await SyncAsync(state, cancellationToken).ConfigureAwait(false) ?? await stepAsync(state, cancellationToken).ConfigureAwait(false);

			if (result.Outcome == ChangeReviewOutcome.DocumentClosed)
				closed ??= result;
			else if (!result.Succeeded)
				return result;
		}

		return closed ?? Complete();
	}

	private async Task<ChangeReviewResult> RestoreDocumentAsync(ReviewedState state, CancellationToken cancellationToken)
	{
		if (string.Equals(state.Current, state.Original, StringComparison.Ordinal))
			return Complete();

		ChangeReviewResult replaced = await ReplaceCurrentAsync(state, text: state.Original, cancellationToken).ConfigureAwait(false);

		if (replaced.Succeeded)
			state.ForgetChangingDecisions();

		return replaced;
	}

	// Has the views publish, then compares the store's text with the text the review addressed. Null means the document is as the review saw it.
	private async Task<ChangeReviewResult?> SyncAsync(ReviewedState state, CancellationToken cancellationToken)
	{
		DocumentViewCoordinatorPublicationResult published = await _coordinator
			.PublishPendingEditsAsync(state.DocumentUri, cancellationToken)
			.ConfigureAwait(false);

		// The store tracks no document of the review under the URI, because the document took another URI or closed, and another document may have
		// taken the old URI since. Its key tells the cases apart.
		for (int attempt = 0; attempt < MaxFollowAttempts && (!published.IsTracked || IsAnotherDocument(state, published)); attempt++)
		{
			DocumentUri? renamed = FindRenamed(state);

			if (renamed is null)
			{
				state.End();
				return new ChangeReviewResult(ChangeReviewOutcome.DocumentClosed, state.DocumentUri);
			}

			state.Follow(renamed);

			published = await _coordinator.PublishPendingEditsAsync(state.DocumentUri, cancellationToken).ConfigureAwait(false);
		}

		if (published.ViewSynchronization.Outcome == DocumentViewSynchronizationOutcome.Canceled)
			return new ChangeReviewResult(ChangeReviewOutcome.Canceled, state.DocumentUri);

		if (published.Snapshot is not { } snapshot)
		{
			bool blocked = published.ViewSynchronization.Outcome == DocumentViewSynchronizationOutcome.Blocked;
			return new ChangeReviewResult(blocked ? ChangeReviewOutcome.Blocked : ChangeReviewOutcome.Failed, state.DocumentUri);
		}

		// The review never takes the text of a document it did not start on.
		if (snapshot.DocumentKey != state.DocumentKey)
			return new ChangeReviewResult(ChangeReviewOutcome.Failed, state.DocumentUri);

		return state.Observe(snapshot) ? new ChangeReviewResult(ChangeReviewOutcome.Rebased, state.DocumentUri) : null;
	}

	// Gives the sides of the change their text after a decision. The document is replaced through the coordinator when the side it holds
	// changed, so a view follows and an editor records one undo step.
	private async Task<ChangeReviewResult> DecideAsync(
		ReviewedState state,
		string before,
		string after,
		int accepted,
		int rejected,
		CancellationToken cancellationToken
	)
	{
		string documentText = state.IsApplied ? after : before;

		if (!string.Equals(documentText, state.Current, StringComparison.Ordinal))
		{
			ChangeReviewResult replaced = await ReplaceCurrentAsync(state, documentText, cancellationToken).ConfigureAwait(false);

			if (!replaced.Succeeded)
				return replaced;
		}

		state.Settle(other: state.IsApplied ? before : after, accepted, rejected);

		return Complete();
	}

	// Replaces the document through the coordinator, so the views follow, and takes the stored text as the new current text.
	private async Task<ChangeReviewResult> ReplaceCurrentAsync(ReviewedState state, string text, CancellationToken cancellationToken)
	{
		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced;

		// A file whose text has no line terminator was read without a style, so that text gets none back and equals the file again.
		TextFileFormat format = state.Snapshot.ExistsOnDisk
			? state.Snapshot.FileFormat with { LineTerminatorStyle = LineTerminatorDetector.Detect(text) }
			: state.Snapshot.FileFormat.WithStyleOf(text);

		state.Writing = text;

		try
		{
			replaced = await _coordinator
				.ReplaceAsync(new DocumentReplaceRequest(state.Snapshot.Identity, text, format), cancellationToken)
				.ConfigureAwait(false);

			// The stored text becomes the current text before the write stops being the session's own, so no change event of the write reaches
			// the host as an outside change in between.
			if (replaced.StoreResult is { Outcome: DocumentMutationOutcome.Changed or DocumentMutationOutcome.Unchanged, Snapshot: { } stored })
			{
				state.Take(stored);
				return Complete();
			}
		}
		finally
		{
			state.Writing = null;
		}

		if (replaced.StoreResult is not { } result)
			return new ChangeReviewResult(ChangeReviewOutcome.Blocked, state.DocumentUri);

		return result.Outcome switch
		{
			// The document moved on, took another URI or closed between the check and the replacement, so the review looks at it again.
			DocumentMutationOutcome.StaleVersion or DocumentMutationOutcome.StaleInstance or DocumentMutationOutcome.DocumentNotFound =>
				await SyncAsync(state, cancellationToken).ConfigureAwait(false)
					?? new ChangeReviewResult(ChangeReviewOutcome.Rebased, state.DocumentUri),

			DocumentMutationOutcome.Canceled => new ChangeReviewResult(ChangeReviewOutcome.Canceled, state.DocumentUri),
			_ => new ChangeReviewResult(ChangeReviewOutcome.Failed, state.DocumentUri)
			{
				StoreOutcome = result.Outcome,
			},
		};
	}

	// The session changes a state only while it holds its gate, so the handler reports and leaves the follow-up to the host's refresh.
	private void HandleAttachedDocumentChanged(object? sender, AttachedDocumentChangedEventArgs e)
	{
		if (e.Kind is not (AttachedDocumentChangeKind.ContentChanged or AttachedDocumentChangeKind.Renamed or AttachedDocumentChangeKind.Closed))
			return;

		ReviewedState? state = _states.Find(candidate => candidate.DocumentKey == e.Snapshot.DocumentKey);

		if (state is null || state.IsEnded || (e.Kind == AttachedDocumentChangeKind.ContentChanged && state.Knows(e.Snapshot.Content)))
			return;

		ReviewedDocumentChanged?.Invoke(this, new ReviewedDocumentChangedEventArgs(state.DocumentUri));
	}
}
