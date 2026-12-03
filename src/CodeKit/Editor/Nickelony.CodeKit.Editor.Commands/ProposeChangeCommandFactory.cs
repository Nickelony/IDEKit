using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>
/// Creates the command that proposes edits to documents and waits while the host lets the user review them.
/// </summary>
/// <remarks>
/// A review can last minutes, and a client that sent a progress token gives up on silence, so the command reports
/// that it waits when the review opens and again at each notice interval until the review closes.
/// </remarks>
internal sealed class ProposeChangeCommandFactory(EditorPathResolver paths, EditorCommandHooks hooks, TimeSpan noticeInterval)
{
	private const string ProposeChange = "editor.proposeChange";

	internal IEnumerable<CommandDescriptor> Create()
	{
		if (hooks.ReviewChangeAsync is { } reviewAsync && hooks.ReadTextAsync is { } readTextAsync)
		{
			yield return CommandDescriptor
				.Create<ProposeChangeArguments, ProposedChangeReading>(
					ProposeChange,
					CommandKind.Action,
					(arguments, context, cancellationToken) => ProposeAsync(reviewAsync, readTextAsync, arguments, context, cancellationToken)
				)
				.WithTitle("Propose change")
				.WithCategory("Editor")
				.WithDescription(
					"Proposes edits to one or more documents and waits while the user reviews them: each edit finds its old text, which must occur exactly "
						+ "once, and the user accepts or rejects each changed hunk in a diff. Nothing changes until the user accepts a hunk, and an accepted hunk is "
						+ "one undo step that leaves the document unsaved. The answer says how many hunks were accepted and rejected for each document, and the version of "
						+ "the text after them, which a diagnostics answer names once the analysis has caught up. Prefer it to an "
						+ "edit that applies at once when the user should see the change before it happens. The call returns only when the review closes, which can "
						+ "take minutes, and the application runs one action at a time, so every other action waits for it."
				);
		}
	}

	private async Task<ProposedChangeReading> ProposeAsync(
		Func<ChangeReviewRequest, CancellationToken, Task<IReadOnlyList<DocumentReviewDecision>>> reviewAsync,
		Func<DocumentUri, CancellationToken, Task<string?>> readTextAsync,
		ProposeChangeArguments arguments,
		CommandContext context,
		CancellationToken cancellationToken
	)
	{
		if (arguments.Edits is not { Count: > 0 })
			throw new CommandInvalidArgumentsException("A change needs at least one edit.");

		List<ProposedDocument> documents = [];

		foreach (
			IGrouping<DocumentUri, ProposedEdit> group in arguments.Edits.GroupBy(edit => paths.ResolveGivenUri(edit.Path), paths.DocumentComparer)
		)
		{
			string path = EditorPathResolver.PathOf(group.Key);

			string text =
				await readTextAsync(group.Key, cancellationToken).ConfigureAwait(true) ?? throw new CommandUnavailableException($"{path} cannot be read.");

			string proposed = ProposedTextBuilder.Build(text, group, Path.GetFileName(path));

			if (!string.Equals(proposed, text, StringComparison.Ordinal))
				documents.Add(new ProposedDocument(group.Key, proposed));
		}

		if (documents.Count == 0)
			return new ProposedChangeReading([], Resolved: true, "The proposal changes nothing, so there is nothing to review.");

		string title = string.IsNullOrWhiteSpace(arguments.Description) ? "Review the proposed change" : arguments.Description.Trim();

		using var stopNotices = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

		Task notices = ReportWaitAsync(context, documents.Count, stopNotices.Token);

		IReadOnlyList<DocumentReviewDecision> decisions;

		try
		{
			decisions = await reviewAsync(new ChangeReviewRequest(title, documents), cancellationToken).ConfigureAwait(true);
		}
		finally
		{
			await stopNotices.CancelAsync().ConfigureAwait(true);
			await notices.ConfigureAwait(true);
		}

		return await ToReadingAsync(decisions, cancellationToken).ConfigureAwait(true);
	}

	private async Task ReportWaitAsync(CommandContext context, int documentCount, CancellationToken cancellationToken)
	{
		string message =
			documentCount == 1
				? "Waiting for the user to review the proposed change to 1 document."
				: $"Waiting for the user to review the proposed change to {documentCount} documents.";

		try
		{
			while (!cancellationToken.IsCancellationRequested)
			{
				context.Report(null, message);
				await Task.Delay(noticeInterval, cancellationToken).ConfigureAwait(true);
			}
		}
		catch (OperationCanceledException)
		{
			// The review closed, or the call was canceled, which is how the notices end.
		}
	}

	private async Task<ProposedChangeReading> ToReadingAsync(IReadOnlyList<DocumentReviewDecision> decisions, CancellationToken cancellationToken)
	{
		List<ReviewedDocumentReading> reviewed = [];

		foreach (DocumentReviewDecision decision in decisions)
		{
			// The version is read after the review, so it numbers the text with the hunks that the user accepted.
			long? version = hooks.GetDocumentVersionAsync is { } getVersionAsync
				? await getVersionAsync(decision.DocumentUri, cancellationToken).ConfigureAwait(true)
				: null;

			reviewed.Add(
				new ReviewedDocumentReading(
					Path: EditorPathResolver.PathOf(decision.DocumentUri),
					version,
					Accepted: decision.AcceptedCount,
					Rejected: decision.RejectedCount,
					Pending: decision.PendingCount
				)
			);
		}

		ReviewedDocumentReading[] files = [.. reviewed];

		int accepted = files.Sum(file => file.Accepted);
		int rejected = files.Sum(file => file.Rejected);
		int pending = files.Sum(file => file.Pending);

		return new ProposedChangeReading(
			files,
			Resolved: pending == 0,
			$"The user accepted {accepted} hunk(s) and rejected {rejected}; {pending} hunk(s) stayed undecided and were not applied."
		);
	}
}
