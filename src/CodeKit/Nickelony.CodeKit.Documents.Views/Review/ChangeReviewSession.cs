using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextDiff;

namespace Nickelony.CodeKit.Documents.Views.Review;

/// <summary>Lets a person accept or reject the hunks of a proposed change to one or more tracked documents, and applies the accepted ones.</summary>
/// <remarks>
/// <para>
/// Each document has a current text, which is what the store holds, and a proposed text. The hunks between them are the pending hunks.
/// Accepting a hunk replaces the document with its current text plus that hunk through <see cref="IDocumentViewCoordinator.ReplaceAsync"/>,
/// so every view follows and an editor records one undo step. Rejecting a hunk takes it out of the proposed text and leaves the document alone.
/// </para>
/// <para>
/// Every action first has the views publish their edits and compares the store's text with the current text.
/// A document that changed since the review last saw it, because the person typed or undid an accepted hunk, is diffed again and the action
/// does nothing and reports <see cref="ChangeReviewOutcome.Rebased"/>, so a hunk never lands on text it was not computed for. The actions run
/// one at a time, and they are safe to call from any thread.
/// </para>
/// </remarks>
public sealed class ChangeReviewSession : IDisposable
{
	private readonly IDocumentViewCoordinator _coordinator;
	private readonly DocumentUriComparer _comparer;
	private readonly SemaphoreSlim _gate = new(1, 1);
	private readonly List<ReviewedState> _states;

	private volatile IReadOnlyList<ChangeReviewDocument> _documents;
	private bool _isDisposed;

	private ChangeReviewSession(IDocumentViewCoordinator coordinator, List<ReviewedState> states)
	{
		_coordinator = coordinator;
		_comparer = coordinator.Documents.Options.DocumentIdentity.Comparer;
		_states = states;
		_documents = [.. states.Select(state => state.ToDocument())];

		_coordinator.AttachedDocumentChanged += HandleAttachedDocumentChanged;
	}

	/// <summary>
	/// Raised, on the thread of the coordinator's dispatcher, after the text of a reviewed document changed without an action of this session,
	/// so a host that shows the review calls <see cref="RefreshAsync"/>.
	/// </summary>
	public event EventHandler<ReviewedDocumentChangedEventArgs>? ReviewedDocumentChanged;

	/// <summary>The reviewed documents in the order of the proposals, as they stand after the latest action.</summary>
	public IReadOnlyList<ChangeReviewDocument> Documents => _documents;

	/// <summary>Whether no document has a pending hunk.</summary>
	public bool IsResolved => _documents.All(document => document.IsResolved);

	/// <summary>Starts a review of the proposals against the text the documents hold now.</summary>
	/// <param name="coordinator">The coordinator whose store holds the documents and whose views follow an accepted hunk.</param>
	/// <param name="proposals">The proposed text of each document; each document appears once.</param>
	/// <param name="cancellationToken">A token that can cancel the start.</param>
	/// <returns>The review, with the hunks between the text of each document and its proposal.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="coordinator"/> or <paramref name="proposals"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="proposals"/> is empty, names a document twice, or names a document the store does not track.
	/// </exception>
	/// <exception cref="InvalidOperationException">A view of a document holds edits it cannot publish, or a conflict.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	/// <remarks>
	/// The documents must be open, because a document that no view shows would take an accepted hunk where nobody sees it.
	/// </remarks>
	public static async Task<ChangeReviewSession> StartAsync(
		IDocumentViewCoordinator coordinator,
		IEnumerable<ChangeProposal> proposals,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(coordinator);
		ArgumentNullException.ThrowIfNull(proposals);

		ChangeProposal[] list = [.. proposals];

		if (list.Length == 0)
			throw new ArgumentException("A review needs at least one proposal.", nameof(proposals));

		DocumentUriComparer comparer = coordinator.Documents.Options.DocumentIdentity.Comparer;

		var seen = new HashSet<DocumentUri>(comparer);
		var states = new List<ReviewedState>(list.Length);

		foreach (ChangeProposal proposal in list)
		{
			if (!seen.Add(proposal.DocumentUri))
				throw new ArgumentException($"The proposals name {proposal.DocumentUri} twice.", nameof(proposals));

			if (!coordinator.Documents.TryGetSnapshot(proposal.DocumentUri, out DocumentSnapshot? tracked))
				throw new ArgumentException($"The store does not track {proposal.DocumentUri}.", nameof(proposals));

			DocumentViewCoordinatorPublicationResult published = await coordinator
				.PublishPendingEditsAsync(tracked.DocumentUri, cancellationToken)
				.ConfigureAwait(false);

			if (published.Snapshot is not { } snapshot)
				throw new InvalidOperationException($"A view of {proposal.DocumentUri} holds edits it cannot publish, or a conflict.");

			states.Add(new ReviewedState(proposal.DocumentUri, snapshot, proposal.ProposedText));
		}

		return new ChangeReviewSession(coordinator, states);
	}

	/// <summary>Accepts one hunk: the document takes its lines in one undo step.</summary>
	/// <param name="documentUri">The reviewed document.</param>
	/// <param name="hunk">A pending hunk of <see cref="ChangeReviewDocument.Diff"/>, found by its line runs.</param>
	/// <param name="cancellationToken">A token that can cancel the action before it changes the document.</param>
	/// <returns>How the action ended.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> or <paramref name="hunk"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The session was disposed.</exception>
	public Task<ChangeReviewResult> AcceptHunkAsync(DocumentUri documentUri, DiffHunk hunk, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(hunk);

		return RunAsync(
			async () =>
			{
				if (!TryFind(documentUri, out ReviewedState? state))
					return new ChangeReviewResult(ChangeReviewOutcome.UnknownDocument, documentUri);

				if (await SyncAsync(state, cancellationToken).ConfigureAwait(false) is { } stopped)
					return stopped;

				if (state.FindHunk(hunk) is not { } pending)
					return new ChangeReviewResult(ChangeReviewOutcome.UnknownHunk, state.DocumentUri);

				string text = state.Diff.GetStageEdit(pending).ApplyTo(state.Current);

				return await ReplaceCurrentAsync(state, text, accepted: 1, cancellationToken).ConfigureAwait(false);
			},

			cancellationToken
		);
	}

	/// <summary>Rejects one hunk: the proposal drops it and the document stays as it is.</summary>
	/// <param name="documentUri">The reviewed document.</param>
	/// <param name="hunk">A pending hunk of <see cref="ChangeReviewDocument.Diff"/>, found by its line runs.</param>
	/// <param name="cancellationToken">A token that can cancel the action.</param>
	/// <returns>How the action ended.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> or <paramref name="hunk"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The session was disposed.</exception>
	public Task<ChangeReviewResult> RejectHunkAsync(DocumentUri documentUri, DiffHunk hunk, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(hunk);

		return RunAsync(
			async () =>
			{
				if (!TryFind(documentUri, out ReviewedState? state))
					return new ChangeReviewResult(ChangeReviewOutcome.UnknownDocument, documentUri);

				if (await SyncAsync(state, cancellationToken).ConfigureAwait(false) is { } stopped)
					return stopped;

				if (state.FindHunk(hunk) is not { } pending)
					return new ChangeReviewResult(ChangeReviewOutcome.UnknownHunk, state.DocumentUri);

				state.Reject(state.Diff.GetRevertEdit(pending).ApplyTo(state.Proposed), rejected: 1);

				return Complete();
			},

			cancellationToken
		);
	}

	/// <summary>Accepts every pending hunk of the documents, each document in one undo step.</summary>
	/// <param name="cancellationToken">A token that can cancel the action before it changes the next document.</param>
	/// <returns>
	/// How the action ended. A document that stopped it keeps its pending hunks, and the documents before it keep the change they took.
	/// </returns>
	/// <exception cref="ObjectDisposedException">The session was disposed.</exception>
	public Task<ChangeReviewResult> AcceptAllAsync(CancellationToken cancellationToken = default)
	{
		return RunAsync(
			async () =>
			{
				foreach (ReviewedState state in _states)
				{
					if (await SyncAsync(state, cancellationToken).ConfigureAwait(false) is { } stopped)
						return stopped;

					if (!state.Diff.HasChanges)
						continue;

					ChangeReviewResult replaced = await ReplaceCurrentAsync(state, text: state.Proposed, accepted: state.Diff.Hunks.Count, cancellationToken)
						.ConfigureAwait(false);

					if (!replaced.Succeeded)
						return replaced;
				}

				return Complete();
			},

			cancellationToken
		);
	}

	/// <summary>Rejects every pending hunk of the documents, which leaves the documents as they are.</summary>
	/// <param name="cancellationToken">A token that can cancel the action.</param>
	/// <returns>How the action ended; a document that stopped it keeps its pending hunks.</returns>
	/// <exception cref="ObjectDisposedException">The session was disposed.</exception>
	public Task<ChangeReviewResult> RejectAllAsync(CancellationToken cancellationToken = default)
	{
		return RunAsync(
			async () =>
			{
				foreach (ReviewedState state in _states)
				{
					if (await SyncAsync(state, cancellationToken).ConfigureAwait(false) is { } stopped)
						return stopped;

					state.Reject(state.Current, rejected: state.Diff.Hunks.Count);
				}

				return Complete();
			},

			cancellationToken
		);
	}

	/// <summary>
	/// Gives every document the text it held when the review started or last diffed it again, so the accepted hunks become pending hunks again.
	/// </summary>
	/// <param name="cancellationToken">A token that can cancel the action before it changes the next document.</param>
	/// <returns>
	/// How the action ended. A document that changed meanwhile is diffed again and keeps its text, so no change of the person is overwritten.
	/// </returns>
	/// <exception cref="ObjectDisposedException">The session was disposed.</exception>
	/// <remarks>
	/// A rejected hunk stays rejected, and each document is restored in one undo step.
	/// </remarks>
	public Task<ChangeReviewResult> RevertAcceptedAsync(CancellationToken cancellationToken = default)
	{
		return RunAsync(
			async () =>
			{
				foreach (ReviewedState state in _states)
				{
					if (await SyncAsync(state, cancellationToken).ConfigureAwait(false) is { } stopped)
						return stopped;

					if (string.Equals(state.Current, state.Original, StringComparison.Ordinal))
						continue;

					ChangeReviewResult replaced = await ReplaceCurrentAsync(state, text: state.Original, accepted: 0, cancellationToken)
						.ConfigureAwait(false);

					if (!replaced.Succeeded)
						return replaced;

					state.ForgetAccepted();
				}

				return Complete();
			},

			cancellationToken
		);
	}

	/// <summary>Compares each document with the text the review addressed and diffs the ones that changed again.</summary>
	/// <param name="cancellationToken">A token that can cancel the action.</param>
	/// <returns>
	/// <see cref="ChangeReviewOutcome.Rebased"/> when at least one document changed, and <see cref="ChangeReviewOutcome.Completed"/> when none did.
	/// </returns>
	/// <exception cref="ObjectDisposedException">The session was disposed.</exception>
	public Task<ChangeReviewResult> RefreshAsync(CancellationToken cancellationToken = default)
	{
		return RunAsync(
			async () =>
			{
				ChangeReviewResult? rebased = null;

				foreach (ReviewedState state in _states)
				{
					ChangeReviewResult? stopped = await SyncAsync(state, cancellationToken).ConfigureAwait(false);

					if (stopped is { Outcome: not ChangeReviewOutcome.Rebased })
						return stopped;

					rebased ??= stopped;
				}

				return rebased ?? Complete();
			},

			cancellationToken
		);
	}

	/// <summary>Stops watching the documents. The documents keep the hunks that were accepted.</summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;
		_coordinator.AttachedDocumentChanged -= HandleAttachedDocumentChanged;

		_gate.Dispose();
	}

	private static ChangeReviewResult Complete() => new(ChangeReviewOutcome.Completed);

	private bool TryFind(DocumentUri documentUri, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ReviewedState? state)
	{
		state = _states.Find(candidate => _comparer.Equals(candidate.DocumentUri, documentUri));
		return state is not null;
	}

	private async Task<ChangeReviewResult> RunAsync(Func<Task<ChangeReviewResult>> action, CancellationToken cancellationToken)
	{
		ObjectDisposedException.ThrowIf(_isDisposed, this);

		try
		{
			await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			return new ChangeReviewResult(ChangeReviewOutcome.Canceled);
		}

		try
		{
			return await action().ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return new ChangeReviewResult(ChangeReviewOutcome.Canceled);
		}
		finally
		{
			_documents = [.. _states.Select(state => state.ToDocument())];
			_gate.Release();
		}
	}

	// Has the views publish, then compares the store's text with the text the review addressed. Null means the document is as the review saw it.
	private async Task<ChangeReviewResult?> SyncAsync(ReviewedState state, CancellationToken cancellationToken)
	{
		DocumentViewCoordinatorPublicationResult published = await _coordinator
			.PublishPendingEditsAsync(state.DocumentUri, cancellationToken)
			.ConfigureAwait(false);

		if (published.ViewSynchronization.Outcome == DocumentViewSynchronizationOutcome.Canceled)
			return new ChangeReviewResult(ChangeReviewOutcome.Canceled, state.DocumentUri);

		if (published.Snapshot is not { } snapshot)
		{
			bool blocked = published.ViewSynchronization.Outcome == DocumentViewSynchronizationOutcome.Blocked;
			return new ChangeReviewResult(blocked ? ChangeReviewOutcome.Blocked : ChangeReviewOutcome.Failed, state.DocumentUri);
		}

		return state.Observe(snapshot) ? new ChangeReviewResult(ChangeReviewOutcome.Rebased, state.DocumentUri) : null;
	}

	// Replaces the document through the coordinator, so the views follow, and takes the stored text as the new current text.
	private async Task<ChangeReviewResult> ReplaceCurrentAsync(ReviewedState state, string text, int accepted, CancellationToken cancellationToken)
	{
		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced;

		state.Writing = text;

		try
		{
			replaced = await _coordinator
				.ReplaceAsync(new DocumentReplaceRequest(state.Snapshot.Identity, text, state.Snapshot.FileFormat), cancellationToken)
				.ConfigureAwait(false);
		}
		finally
		{
			state.Writing = null;
		}

		if (replaced.StoreResult is not { } result)
			return new ChangeReviewResult(ChangeReviewOutcome.Blocked, state.DocumentUri);

		switch (result.Outcome)
		{
			case DocumentMutationOutcome.Changed or DocumentMutationOutcome.NoChange when result.Snapshot is { } stored:
				state.Accept(stored, accepted);
				return Complete();

			case DocumentMutationOutcome.StaleDocument or DocumentMutationOutcome.StaleDocumentInstance:
				// The document moved on between the check and the replacement, so the review looks at it again.
				return await SyncAsync(state, cancellationToken).ConfigureAwait(false)
					?? new ChangeReviewResult(ChangeReviewOutcome.Rebased, state.DocumentUri);

			case DocumentMutationOutcome.Canceled:
				return new ChangeReviewResult(ChangeReviewOutcome.Canceled, state.DocumentUri);

			default:
				return new ChangeReviewResult(ChangeReviewOutcome.Failed, state.DocumentUri);
		}
	}

	private void HandleAttachedDocumentChanged(object? sender, AttachedDocumentChangedEventArgs e)
	{
		if (e.Kind != AttachedDocumentChangeKind.ContentChanged)
			return;

		ReviewedState? state = _states.Find(candidate => _comparer.Equals(candidate.DocumentUri, e.Snapshot.DocumentUri));

		if (state is null || state.Knows(e.Snapshot.Content))
			return;

		ReviewedDocumentChanged?.Invoke(this, new ReviewedDocumentChangedEventArgs(state.DocumentUri));
	}
}
