using System.IO;
using Nickelony.CodeKit.Documents.Views.Review;
using Nickelony.CodeKit.Editor.Commands;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Samples;

/// <summary>
/// Lets the user review a change to documents.
/// </summary>
/// <remarks>
/// A change is a proposal that an agent or the user's choice of a file puts forward, or a write of another program to the file of an
/// open document.
/// A change becomes a <see cref="ChangeReviewSession"/> over the open documents. A proposal appears
/// in a window, and the command that proposed it waits for the user to close the window, so an agent
/// learns what was kept. A write of another program appears inline in the tabs of the document, where the editor
/// shows the new text already and the user undoes a hunk. A document that changes during the review is diffed
/// again and never overwritten blindly.
/// </remarks>
internal sealed class SampleReviews : IDisposable
{
	private readonly SampleTabs _tabs;
	private readonly SampleDocuments _documents;
	private readonly SampleStatusBar _statusBar;
	private readonly Dictionary<DocumentUri, SampleOutsideReview?> _outsideReviews = new(SampleDocuments.UriComparer);

	/// <param name="tabs">Shows the documents a proposal changes.</param>
	/// <param name="documents">Starts the review over the documents of the store.</param>
	/// <param name="statusBar">Receives what the review decided.</param>
	internal SampleReviews(SampleTabs tabs, SampleDocuments documents, SampleStatusBar statusBar)
	{
		_tabs = tabs;
		_documents = documents;
		_statusBar = statusBar;

		documents.OutsideWriteApplied += (_, e) => _ = ReviewOutsideWriteAsync(e);
	}

	/// <summary>Raised on the UI thread when a proposal needs the window to show its review.</summary>
	internal event EventHandler<ReviewRequestedEventArgs>? ReviewRequested;

	internal IReadOnlyList<CommandDescriptor> CreateCommands()
	{
		return
		[
			CommandDescriptor
				.CreateWithoutResult(SampleCommandIds.AcceptOutsideChanges, CommandKind.Action, (_, _) => DecideOutsideAsync(accept: true))
				.WithTitle("Keep changes made outside")
				.WithCategory("Edit")
				.WithDescription(
					"Keeps every change that another program made to the active document, which the editor shows inline until it is decided. "
						+ "The document keeps the text it holds. Unavailable when the active document has no change to decide."
				),

			CommandDescriptor
				.CreateWithoutResult(SampleCommandIds.RejectOutsideChanges, CommandKind.Action, (_, _) => DecideOutsideAsync(accept: false))
				.WithTitle("Undo changes made outside")
				.WithCategory("Edit")
				.WithDescription(
					"Gives the active document the text it held before another program changed its file, as one undo step that leaves the document unsaved. "
						+ "Unavailable when the active document has no change to decide."
				),
		];
	}

	/// <summary>The review of an outside write to a file, or <see langword="null"/> when none is under way.</summary>
	/// <remarks>
	/// A review is kept under the URI the document had when the write came, and a rename gives
	/// the document another one, so the lookup asks each review whether it holds the document now.
	/// </remarks>
	internal SampleOutsideReview? FindOutsideReview(string path)
	{
		DocumentUri documentUri = SampleDocuments.UriOf(path);
		return _outsideReviews.Values.FirstOrDefault(review => review?.HoldsDocument(documentUri) == true);
	}

	public void Dispose()
	{
		foreach (SampleOutsideReview? review in _outsideReviews.Values)
			review?.Dispose();

		_outsideReviews.Clear();
	}

	/// <summary>Reviews the text of a file as a change to the active document, hunk by hunk.</summary>
	/// <param name="sourcePath">The file whose text is proposed.</param>
	/// <exception cref="CommandUnavailableException">No document is active, or the review cannot start.</exception>
	internal async Task ReviewFileAsync(string sourcePath)
	{
		SamplePane pane = _tabs.RequirePane();
		string text = await File.ReadAllTextAsync(sourcePath);

		await ReviewAsync(
			[(pane.FilePath, ToDocumentTerminators(pane.FilePath, text))],
			title: $"Review {Path.GetFileName(sourcePath)} as a change to {pane.Title}",
			CancellationToken.None
		);
	}

	/// <summary>
	/// Reviews the text of the active document with a code block inserted at its caret, hunk by hunk.
	/// </summary>
	/// <param name="code">The code to insert.</param>
	/// <exception cref="CommandUnavailableException">No document is active, or the review cannot start.</exception>
	internal async Task ProposeInsertionAsync(string code)
	{
		SamplePane pane = _tabs.RequirePane();

		await _documents.PublishAsync(pane.FilePath);

		string text = pane.Editor.Text;
		int caret = Math.Clamp(pane.Editor.CaretOffset, 0, text.Length);
		string proposed = text.Insert(caret, ToDocumentTerminators(pane.FilePath, code + "\n"));

		await ReviewAsync([(pane.FilePath, proposed)], title: $"Review the code block inserted into {pane.Title}", CancellationToken.None);
	}

	/// <summary>
	/// Shows the change that an agent proposes through the editor commands and waits for the user to close
	/// the review.
	/// </summary>
	/// <param name="request">The documents the change alters, with the text each would have.</param>
	/// <param name="cancellationToken">A token that can cancel the wait for the user.</param>
	/// <returns>What the user decided for each document.</returns>
	/// <exception cref="CommandUnavailableException">
	/// No window is open to show the review, or the review cannot start.
	/// </exception>
	internal async Task<IReadOnlyList<DocumentReviewDecision>> ReviewChangeAsync(ChangeReviewRequest request, CancellationToken cancellationToken)
	{
		List<(string Path, string Text)> proposals = [];

		foreach (ProposedDocument document in request.Documents)
		{
			string path = SampleDocuments.PathOf(document.DocumentUri);

			// The review diffs the proposal against the document of the store, which a tab publishes.
			await _tabs.OpenAsync(path, activate: false);
			await _documents.PublishAsync(path);

			proposals.Add((path, document.Text));
		}

		return await ReviewAsync(proposals, request.Title, cancellationToken);
	}

	private static string ToLineFeeds(string text) => LineTerminatorNormalizer.NormalizeToLineFeeds(text);

	// The file of an open document with no unsaved changes was replaced, so the editors already show the new text and the review lets the user undo
	// a hunk. A write while the review is open reaches the session through its document, which diffs the new text again.
	private async Task ReviewOutsideWriteAsync(OutsideWriteAppliedEventArgs e)
	{
		string name = Path.GetFileName(SampleDocuments.PathOf(e.DocumentUri));

		// A second write extends the review that exists, and the key is taken before the first await so a write that arrives meanwhile starts nothing.
		if (FindOutsideReview(SampleDocuments.PathOf(e.DocumentUri)) is not null || !_outsideReviews.TryAdd(e.DocumentUri, null))
			return;

		ChangeReviewStartResult started = await _documents.StartAppliedReviewAsync(e.DocumentUri, e.BeforeText);

		if (started.Session is not { } session)
		{
			_outsideReviews.Remove(e.DocumentUri);
			_statusBar.Report($"{name} changed on disk, and the change cannot be reviewed: {started.Outcome}");

			return;
		}

		if (session.IsResolved || _tabs.IsStopped)
		{
			_outsideReviews.Remove(e.DocumentUri);
			session.Dispose();

			return;
		}

		var review = new SampleOutsideReview(session, documentUri: e.DocumentUri, tabs: _tabs, report: _statusBar.Report);

		_outsideReviews[e.DocumentUri] = review;
		review.Ended += (_, _) => EndOutsideReview(e.DocumentUri, name);

		// A document that no tab shows has no marks, and nobody to decide.
		if (!review.IsShown)
		{
			EndOutsideReview(e.DocumentUri, name);
			return;
		}

		_statusBar.Report($"{name} changed on disk: {session.Documents[0].Diff.Hunks.Count} change(s) to keep or undo in the gutter");
	}

	private void EndOutsideReview(DocumentUri documentUri, string name)
	{
		if (!_outsideReviews.Remove(documentUri, out SampleOutsideReview? review) || review is null)
			return;

		// A document that closed has left the review, so it has no counts to report.
		IReadOnlyList<ChangeReviewDocument> documents = review.Session.Documents;
		ChangeReviewDocument? document = documents.Count > 0 ? documents[0] : null;

		review.Dispose();

		if (document is null)
		{
			_statusBar.Report($"{name} was closed, so its review ended");
			return;
		}

		_statusBar.Report(
			$"{name}: {document.AcceptedHunkCount} change(s) kept, {document.RejectedHunkCount} undone, {document.Diff.Hunks.Count} left as the file has them"
		);
	}

	private async Task DecideOutsideAsync(bool accept)
	{
		SamplePane pane = _tabs.RequirePane();

		if (FindOutsideReview(pane.FilePath) is not { } review)
			throw new CommandUnavailableException($"{pane.Title} has no change made outside to decide.");

		ChangeReviewResult result = accept ? await review.Session.AcceptAllAsync() : await review.Session.RejectAllAsync();

		if (!result.Succeeded)
			throw new CommandUnavailableException($"{pane.Title} was not decided: {result.Outcome}.");
	}

	private string ToDocumentTerminators(string path, string text)
	{
		bool crlf = _documents.TryGetFormat(path, out TextFileFormat format) && format.LineTerminatorStyle == LineTerminatorStyle.CrLf;
		return crlf ? ToLineFeeds(text).Replace("\n", "\r\n", StringComparison.Ordinal) : text;
	}

	private async Task<IReadOnlyList<DocumentReviewDecision>> ReviewAsync(
		IReadOnlyList<(string Path, string Text)> proposals,
		string title,
		CancellationToken cancellationToken
	)
	{
		if (ReviewRequested is null)
			throw new CommandUnavailableException("No window is open to show the review.");

		ChangeReviewStartResult started;

		try
		{
			started = await _documents.StartReviewAsync(proposals.Select(proposal => (proposal.Path, proposal.Text)));
		}
		catch (ArgumentException exception)
		{
			throw new CommandUnavailableException($"The review cannot start: {exception.Message}", exception);
		}

		if (started.Session is not { } session)
			throw new CommandUnavailableException($"The review cannot start: {started.Outcome} at {started.DocumentUri}.");

		using (session)
		{
			if (session.IsResolved)
			{
				_statusBar.Report("The proposal changes nothing, so there is nothing to review");
				return ToDecisions(session);
			}

			var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			ReviewRequested.Invoke(this, new ReviewRequestedEventArgs(session, title, closed));
			await closed.Task.WaitAsync(cancellationToken);

			IReadOnlyList<DocumentReviewDecision> decisions = ToDecisions(session);

			_statusBar.Report(
				$"The user accepted {decisions.Sum(decision => decision.AcceptedCount)} hunk(s) and rejected {decisions.Sum(decision => decision.RejectedCount)}; "
					+ $"{decisions.Sum(decision => decision.PendingCount)} stayed undecided and were not applied"
			);

			return decisions;
		}
	}

	private static IReadOnlyList<DocumentReviewDecision> ToDecisions(ChangeReviewSession session)
	{
		return
		[
			.. session.Documents.Select(document => new DocumentReviewDecision(
				DocumentUri: document.DocumentUri,
				AcceptedCount: document.AcceptedHunkCount,
				RejectedCount: document.RejectedHunkCount,
				PendingCount: document.Diff.Hunks.Count
			)),
		];
	}
}
