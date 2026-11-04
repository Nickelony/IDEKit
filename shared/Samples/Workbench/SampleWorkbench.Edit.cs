using System.IO;
using Nickelony.CodeKit.LanguageFeatures.Formatting;
using Nickelony.Toolkit.Commands;
using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.Samples;

// The commands that change the text of a document: trimming, formatting, commenting and re-indenting.
internal sealed partial class SampleWorkbench
{
	private static bool HasLineComments(SamplePane pane) => pane.Session.Kind is SampleDocumentKind.Lua or SampleDocumentKind.CSharp or SampleDocumentKind.VisualBasic;

	private static string? FindLineCommentsReason(SamplePane pane) => HasLineComments(pane) ? null : $"{pane.Title} has no line comments.";

	private async Task<ChangedDocument> ToggleCommentAsync(DocumentArguments arguments)
	{
		SamplePane pane = RequireDocument(arguments.Path);

		// The check of the descriptor refuses a run without arguments, and a run that sends arguments reaches this line.
		if (FindLineCommentsReason(pane) is { } reason)
			throw new CommandUnavailableException(reason);

		pane.Session.Editing.ToggleLineComment();

		return await PublishChangeAsync(pane);
	}

	private async Task<ChangedDocument> TrimWhitespaceAsync(DocumentArguments arguments)
	{
		SamplePane pane = RequireDocument(arguments.Path);

		pane.Session.Editing.TrimTrailingWhitespace();

		return await PublishChangeAsync(pane);
	}

	private async Task<ChangedDocument> FormatDocumentAsync(DocumentArguments arguments)
	{
		SamplePane pane = RequireDocument(arguments.Path);
		SampleFormatting formatting = pane.Session.Language.Formatting;

		if (!formatting.CanFormat)
		{
			// Only a language server answers formatting requests, so without one the command trims the trailing whitespace.
			pane.Session.Editing.TrimTrailingWhitespace();
			Report("No formatting provider is configured: trimmed the trailing whitespace");

			return await PublishChangeAsync(pane);
		}

		FormattingOutcome outcome = await formatting.FormatAsync();

		Report($"Format: {outcome}");

		// The outcomes that applied no edit because something went wrong end the run as unavailable, so the reason does not stay in the status line.
		string? refusal = outcome switch
		{
			FormattingOutcome.Applied or FormattingOutcome.NothingToApply => null,
			FormattingOutcome.Stale => $"{pane.Title} changed while it was formatted, so no edit was applied. Run the command again.",
			FormattingOutcome.Rejected => $"The edits of the formatter for {pane.Title} cannot be applied together, so none was applied.",
			_ => $"The formatting of {pane.Title} ended as {outcome}, so no edit was applied.",
		};

		return refusal is null ? await PublishChangeAsync(pane) : throw new CommandUnavailableException(refusal);
	}

	private async Task<ChangedDocument> ChangeIndentationAsync(
		DocumentArguments arguments,
		Func<SampleEditingFeatures, bool> change,
		string changed,
		string unchanged
	)
	{
		SamplePane pane = RequireDocument(arguments.Path);

		Report(change(pane.Session.Editing) ? changed : unchanged);
		ShareIndentation(pane);
		IndentationChanged?.Invoke(this, EventArgs.Empty);

		return await PublishChangeAsync(pane);
	}
}
