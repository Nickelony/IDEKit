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
/// A change becomes a <see cref="ChangeReviewSession"/> over the open documents and a window that shows it. The command that proposed
/// a change waits for the person to close the window, so an agent learns what was kept. A document that changes during the review is diffed
/// again and never overwritten blindly.
/// </remarks>
internal sealed class SampleReviews
{
	private readonly SampleTabs _tabs;
	private readonly SampleDocuments _documents;
	private readonly SampleStatusBar _statusBar;
	private readonly HashSet<DocumentUri> _outsideReviews = new(SampleDocuments.UriComparer);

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
		];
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

		if (ReviewRequested is null || !_outsideReviews.Add(e.DocumentUri))
			return;

		try
		{
			using ChangeReviewSession session = await _documents.StartAppliedReviewAsync(e.DocumentUri, e.TextBefore);

			if (session.IsResolved)
				return;

			var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

			_statusBar.Report($"{name} changed on disk: {session.Documents[0].Diff.Hunks.Count} change(s) to review");
			ReviewRequested.Invoke(this, new ReviewRequestedEventArgs(session, $"{name} changed on disk", closed));

			await closed.Task;

			ChangeReviewDocument document = session.Documents[0];

			_statusBar.Report(
				$"{name}: {document.AcceptedHunkCount} change(s) kept, {document.RejectedHunkCount} undone, {document.Diff.Hunks.Count} left as the file has them"
			);
		}
		catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
		{
			_statusBar.Report($"{name} changed on disk, and the change cannot be reviewed: {exception.Message}");
		}
		finally
		{
			_outsideReviews.Remove(e.DocumentUri);
		}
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
