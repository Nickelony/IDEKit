using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>Creates the command that proposes edits to documents and waits while the host lets the person review them.</summary>
internal sealed class ProposeChangeCommandFactory(EditorPathResolver paths, EditorCommandHooks hooks)
{
	private const string ProposeChange = "editor.proposeChange";

	internal IEnumerable<CommandDescriptor> Create()
	{
		if (hooks.ReviewChangeAsync is { } review && hooks.ReadTextAsync is { } readText)
		{
			yield return CommandDescriptor
				.Create<ProposeChangeArguments, ProposedChangeReading>(
					ProposeChange,
					CommandKind.Action,
					(arguments, _, cancellationToken) => ProposeAsync(review, readText, arguments, cancellationToken)
				)
				.WithTitle("Propose change")
				.WithCategory("Editor")
				.WithDescription(
					"Proposes edits to one or more documents and waits while the person reviews them: each edit finds its old text, which must occur exactly "
						+ "once, and the person accepts or rejects each changed hunk in a diff. Nothing changes until the person accepts a hunk, and an accepted hunk is "
						+ "one undo step that leaves the document unsaved. The answer says how many hunks were accepted and rejected for each document. Prefer it to an "
						+ "edit that applies at once when the person should see the change before it happens."
				);
		}
	}

	private async Task<ProposedChangeReading> ProposeAsync(
		Func<ChangeReviewRequest, CancellationToken, Task<IReadOnlyList<DocumentReviewDecision>>> review,
		Func<DocumentUri, CancellationToken, Task<string?>> readText,
		ProposeChangeArguments arguments,
		CancellationToken cancellationToken
	)
	{
		if (arguments.Edits is not { Count: > 0 })
			throw new CommandInvalidArgumentsException("A change needs at least one edit.");

		List<ProposedDocument> documents = [];

		foreach (IGrouping<DocumentUri, ProposedEdit> group in arguments.Edits.GroupBy(edit => paths.ResolveGivenUri(edit.Path), paths.DocumentComparer))
		{
			string path = EditorPathResolver.PathOf(group.Key);

			string text = await readText(group.Key, cancellationToken).ConfigureAwait(true) ?? throw new CommandUnavailableException($"{path} cannot be read.");
			string proposed = ProposedTextBuilder.Build(text, group, Path.GetFileName(path));

			if (!string.Equals(proposed, text, StringComparison.Ordinal))
				documents.Add(new ProposedDocument(group.Key, proposed));
		}

		if (documents.Count == 0)
			return new ProposedChangeReading([], Resolved: true, "The proposal changes nothing, so there is nothing to review.");

		string title = string.IsNullOrWhiteSpace(arguments.Description) ? "Review the proposed change" : arguments.Description.Trim();

		IReadOnlyList<DocumentReviewDecision> decisions = await review(new ChangeReviewRequest(title, documents), cancellationToken).ConfigureAwait(true);

		return Describe(decisions);
	}

	private static ProposedChangeReading Describe(IReadOnlyList<DocumentReviewDecision> decisions)
	{
		ReviewedDocumentReading[] files =
		[
			.. decisions.Select(decision => new ReviewedDocumentReading(Path: EditorPathResolver.PathOf(decision.DocumentUri), Accepted: decision.Accepted, Rejected: decision.Rejected, Pending: decision.Pending)),
		];

		int accepted = files.Sum(file => file.Accepted);
		int rejected = files.Sum(file => file.Rejected);
		int pending = files.Sum(file => file.Pending);

		return new ProposedChangeReading(
			files,
			Resolved: pending == 0,
			$"The person accepted {accepted} hunk(s) and rejected {rejected}; {pending} hunk(s) stayed undecided and were not applied."
		);
	}
}
