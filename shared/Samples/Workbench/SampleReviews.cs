using System.IO;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views.Review;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Samples;

/// <summary>
/// Lets the person review a change to documents: a proposal that an agent or the person's choice of a file puts forward, and a write
/// of another program to the file of an open document.
/// </summary>
/// <remarks>
/// A change becomes a <see cref="ChangeReviewSession"/> over the open documents. A proposal appears in a window, and the command
/// that proposed it waits for the person to close the window, so an agent learns what was kept. A write of another program appears inline in the tabs
/// of the document, where the editor shows the new text already and the person undoes a hunk. A document that changes during the review is diffed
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
				.Create<ProposeChangeArguments, ProposedChangeResult>(
					SampleCommandIds.ProposeChange,
					CommandKind.Action,
					(arguments, _, cancellationToken) => ProposeAsync(arguments, cancellationToken)
				)
				.WithTitle("Propose change")
				.WithCategory("Edit")
				.WithDescription(
					"Proposes edits to one or more files and waits while the person reviews them: each edit finds its old text, which must occur exactly once, and "
						+ "the person accepts or rejects each changed hunk in a diff. Nothing changes until the person accepts a hunk, and an accepted hunk is one undo "
						+ "step that leaves the file unsaved. The answer says how many hunks were accepted and rejected for each file. Prefer it to edit.replaceText "
						+ "when the person should see the change before it happens."
				),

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
	internal SampleOutsideReview? FindOutsideReview(string path) =>
		_outsideReviews.GetValueOrDefault(SampleDocuments.UriOf(path));

	public void Dispose()
	{
		foreach (SampleOutsideReview? review in _outsideReviews.Values)
			review?.Dispose();

		_outsideReviews.Clear();
	}

	/// <summary>Reviews the text of a file as a change to the active document, hunk by hunk.</summary>
	/// <param name="sourcePath">The file whose text is proposed.</param>
	/// <returns>What the person decided.</returns>
	/// <exception cref="CommandUnavailableException">No document is active, or the review cannot start.</exception>
	internal async Task<ProposedChangeResult> ReviewFileAsync(string sourcePath)
	{
		SamplePane pane = _tabs.RequirePane();
		string text = await File.ReadAllTextAsync(sourcePath);

		return await ReviewAsync(
			[(pane.FilePath, ToDocumentTerminators(pane.FilePath, text))],
			title: $"Review {Path.GetFileName(sourcePath)} as a change to {pane.Title}",
			CancellationToken.None
		);
	}

	/// <summary>Reviews the text of the active document with a code block inserted at its caret, hunk by hunk.</summary>
	/// <param name="code">The code to insert.</param>
	/// <returns>What the person decided.</returns>
	/// <exception cref="CommandUnavailableException">No document is active, or the review cannot start.</exception>
	internal async Task<ProposedChangeResult> ProposeInsertionAsync(string code)
	{
		SamplePane pane = _tabs.RequirePane();

		await _documents.PublishAsync(pane.FilePath);

		string text = pane.Editor.Text;
		int caret = Math.Clamp(pane.Editor.CaretOffset, 0, text.Length);
		string proposed = text.Insert(caret, ToDocumentTerminators(pane.FilePath, code + "\n"));

		return await ReviewAsync([(pane.FilePath, proposed)], title: $"Review the code block inserted into {pane.Title}", CancellationToken.None);
	}

	private static string ToLineFeeds(string text) => LineTerminatorNormalizer.NormalizeToLineFeeds(text);

	// The file of an open document with no unsaved changes was replaced, so the editors already show the new text and the review lets the person undo
	// a hunk. A write while the review is open reaches the session through its document, which diffs the new text again.
	private async Task ReviewOutsideWriteAsync(OutsideWriteAppliedEventArgs e)
	{
		string name = Path.GetFileName(SampleDocuments.PathOf(e.DocumentUri));

		// The key is taken before the first await, so a second write that arrives meanwhile starts nothing.
		if (!_outsideReviews.TryAdd(e.DocumentUri, null))
			return;

		ChangeReviewSession session;

		try
		{
			session = await _documents.StartAppliedReviewAsync(e.DocumentUri, e.TextBefore);
		}
		catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
		{
			_outsideReviews.Remove(e.DocumentUri);
			_statusBar.Report($"{name} changed on disk, and the change cannot be reviewed: {exception.Message}");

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

		ChangeReviewDocument document = review.Session.Documents[0];

		review.Dispose();

		_statusBar.Report($"{name}: {document.AcceptedHunkCount} change(s) kept, {document.RejectedHunkCount} undone, {document.Diff.Hunks.Count} left as the file has them");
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

	private async Task<ProposedChangeResult> ProposeAsync(ProposeChangeArguments arguments, CancellationToken cancellationToken)
	{
		if (arguments.Edits is not { Count: > 0 })
			throw new CommandInvalidArgumentsException("A change needs at least one edit.");

		List<(string Path, string Text)> proposals = [];

		foreach (IGrouping<string, ProposedEdit> group in arguments.Edits.GroupBy(edit => _tabs.ResolvePath(edit.Path), SampleDocuments.PathComparer))
		{
			await _tabs.OpenAsync(group.Key, activate: false);
			await _documents.PublishAsync(group.Key);

			proposals.Add((group.Key, ApplyEdits(group.Key, [.. group])));
		}

		string title = string.IsNullOrWhiteSpace(arguments.Description) ? "Review the proposed change" : arguments.Description.Trim();

		return await ReviewAsync(proposals, title, cancellationToken);
	}

	// A document with CRLF terminators is edited as LF text, so an agent's old text and new text match whichever style it wrote, and the result
	// goes back to the style of the document. The other styles are edited as they are.
	private string ApplyEdits(string path, IReadOnlyList<ProposedEdit> edits)
	{
		SamplePane pane = _tabs.RequireDocument(path);
		bool crlf = _documents.TryGetFormat(path, out TextFileFormat format) && format.LineTerminatorStyle == LineTerminatorStyle.CrLf;

		string text = crlf ? ToLineFeeds(pane.Editor.Text) : pane.Editor.Text;

		foreach (ProposedEdit edit in edits)
		{
			string oldText = crlf ? ToLineFeeds(edit.OldText) : edit.OldText;
			string newText = crlf ? ToLineFeeds(edit.NewText) : edit.NewText;

			int offset = oldText.Length == 0 ? -1 : text.IndexOf(oldText, StringComparison.Ordinal);

			if (offset < 0)
				throw new CommandUnavailableException($"{pane.Title} does not contain the text to replace. Read it again.");

			if (text.IndexOf(oldText, offset + 1, StringComparison.Ordinal) >= 0)
				throw new CommandUnavailableException($"{pane.Title} contains the text to replace more than once. Include more of its surroundings.");

			text = string.Concat(text.AsSpan(0, offset), newText, text.AsSpan(offset + oldText.Length));
		}

		return crlf ? text.Replace("\n", "\r\n", StringComparison.Ordinal) : text;
	}

	private string ToDocumentTerminators(string path, string text)
	{
		bool crlf = _documents.TryGetFormat(path, out TextFileFormat format) && format.LineTerminatorStyle == LineTerminatorStyle.CrLf;
		return crlf ? ToLineFeeds(text).Replace("\n", "\r\n", StringComparison.Ordinal) : text;
	}

	private async Task<ProposedChangeResult> ReviewAsync(IReadOnlyList<(string Path, string Text)> proposals, string title, CancellationToken cancellationToken)
	{
		if (ReviewRequested is null)
			throw new CommandUnavailableException("No window is open to show the review.");

		ChangeReviewSession session;

		try
		{
			session = await _documents.StartReviewAsync(proposals.Select(proposal => (proposal.Path, proposal.Text)));
		}
		catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
		{
			throw new CommandUnavailableException($"The review cannot start: {exception.Message}", exception);
		}

		using (session)
		{
			if (session.IsResolved)
				return Describe(session, "The proposal changes nothing, so there is nothing to review.");

			var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			ReviewRequested.Invoke(this, new ReviewRequestedEventArgs(session, title, closed));
			await closed.Task.WaitAsync(cancellationToken);
			ProposedChangeResult result = Describe(session, message: null);
			_statusBar.Report(result.Message);

			return result;
		}
	}

	private static ProposedChangeResult Describe(ChangeReviewSession session, string? message)
	{
		ReviewedFile[] files =
		[
			.. session.Documents.Select(document => new ReviewedFile(
				Path: SampleDocuments.PathOf(document.DocumentUri),
				Accepted: document.AcceptedHunkCount,
				Rejected: document.RejectedHunkCount,
				Pending: document.Diff.Hunks.Count
			)),
		];

		int accepted = files.Sum(file => file.Accepted);
		int rejected = files.Sum(file => file.Rejected);
		int pending = files.Sum(file => file.Pending);

		return new ProposedChangeResult(
			files,
			Resolved: pending == 0,
			message ?? $"The person accepted {accepted} hunk(s) and rejected {rejected}; {pending} hunk(s) stayed undecided and were not applied."
		);
	}
}
