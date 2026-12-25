using Nickelony.CodeKit.Editor.LineEditing;
using Nickelony.CodeKit.LanguageFeatures.Formatting;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.Undo;

namespace Nickelony.Samples;

/// <summary>
/// Changes the text of the documents of the tabs: trimming, formatting, commenting, re-indenting and replacing.
/// </summary>
/// <remarks>
/// The commands that take a document as an argument answer with data, so a caller with no window reads
/// what they did. Every command an agent reaches carries a description that says what it does and when to prefer it.
/// </remarks>
internal sealed class SampleEdits
{
	private readonly SampleTabs _tabs;
	private readonly SampleDocuments _documents;
	private readonly SampleStatusBar _statusBar;
	private readonly SampleQueries _queries;

	/// <param name="tabs">Resolves the document a command edits.</param>
	/// <param name="documents">Holds the text that an edit publishes.</param>
	/// <param name="statusBar">Receives the outcome of an edit.</param>
	/// <param name="queries">Reads the selection that a command sets.</param>
	internal SampleEdits(SampleTabs tabs, SampleDocuments documents, SampleStatusBar statusBar, SampleQueries queries)
	{
		_tabs = tabs;
		_documents = documents;
		_statusBar = statusBar;
		_queries = queries;
	}

	internal static string? FindLineCommentsReason(SamplePane pane) => HasLineComments(pane) ? null : $"{pane.Title} has no line comments.";

	internal IReadOnlyList<CommandDescriptor> CreateCommands()
	{
		return
		[
			CommandDescriptor
				.Create<ReplaceTextArguments, ChangedDocument>(
					SampleCommandIds.ReplaceText,
					CommandKind.Action,
					(arguments, _, _) => ReplaceTextAsync(arguments)
				)
				.WithTitle("Replace text")
				.WithCategory("Edit")
				.WithDescription(
					"The safe way to edit an open document: replaces one occurrence of a text as one undo step and leaves the file unsaved. The text to find must "
						+ "occur exactly once, so the edit needs no offsets and cannot land on other text. Prefer it to edit.replaceRange."
				),

			CommandDescriptor
				.Create<ReplaceRangeArguments, ChangedDocument>(
					SampleCommandIds.ReplaceRange,
					CommandKind.Action,
					(arguments, _, _) => ReplaceRangeAsync(arguments)
				)
				.WithTitle("Replace range")
				.WithCategory("Edit")
				.WithDescription(
					"Replaces a range of an open document by offsets, as one undo step, and leaves the file unsaved. Prefer edit.replaceText, which needs no "
						+ "offsets: an offset that is wrong but in range replaces other text with no error. Use this only for a range that no unique text names, "
						+ "and pass expectedVersion from document.read. Offsets are zero-based UTF-16 code units."
				),

			CommandDescriptor
				.Create<DocumentArguments, ChangedDocument>(
					SampleCommandIds.UndoDocument,
					CommandKind.Action,
					(arguments, _, _) => UndoAsync(arguments)
				)
				.WithTitle("Undo document")
				.WithCategory("Edit")
				.WithDescription(
					"Undoes the last step of the history of one open document, such as the last edit.replaceText, when the document has the newest step of the "
						+ "workspace. One command run is one undo step, and the file stays unsaved. Prefer edit.undo, which undoes the step of the history that has the focus."
				),

			CommandDescriptor
				.Create<SetSelectionArguments, SelectionReading>(
					SampleCommandIds.SetSelection,
					CommandKind.Action,
					(arguments, _, _) => Task.FromResult(SetSelection(arguments))
				)
				.WithTitle("Set selection")
				.WithCategory("Edit")
				.WithDescription(
					"Selects a range of an open document and leaves the caret at its end, to show the user a range or to aim a command that acts on the "
						+ "selection. It changes no text. Offsets are zero-based UTF-16 code units, as document.read reports them."
				),
		];
	}

	internal async Task QuickFixAsync()
	{
		if (_tabs.ActivePane?.Session.Language.CodeActions is not { } codeActions || !await codeActions.OpenMenuAsync())
			_statusBar.Report("No quick fix here");
	}

	internal async Task<ChangedDocument> ToggleCommentAsync(DocumentArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);

		// The check of the descriptor refuses a run without arguments, and a run that sends arguments reaches this line.
		if (FindLineCommentsReason(pane) is { } reason)
			throw new CommandUnavailableException(reason);

		pane.Session.Editing.ToggleLineComment();

		return await PublishChangeAsync(pane);
	}

	internal async Task<ChangedDocument> ToggleBlockCommentAsync(DocumentArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);

		if (FindLineCommentsReason(pane) is { } reason)
			throw new CommandUnavailableException(reason);

		pane.Session.Editing.ToggleBlockComment();

		return await PublishChangeAsync(pane);
	}

	internal async Task<ChangedDocument> EditLinesAsync(DocumentArguments arguments, LineEditKind kind, string unchanged)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);

		if (!pane.Session.Editing.EditLines(kind))
			_statusBar.Report(unchanged);

		return await PublishChangeAsync(pane);
	}

	internal async Task<ChangedDocument> CutToLineEndAsync(DocumentArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);

		if (!pane.Session.Editing.CutToLineEnd())
			_statusBar.Report("There is nothing to cut to the end of the line");

		return await PublishChangeAsync(pane);
	}

	internal async Task<ChangedDocument> TrimWhitespaceAsync(DocumentArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);

		pane.Session.Editing.TrimTrailingWhitespace();

		return await PublishChangeAsync(pane);
	}

	internal async Task<ChangedDocument> FormatDocumentAsync(DocumentArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);
		SampleFormatting formatting = pane.Session.Language.Formatting;

		if (!formatting.CanFormat)
		{
			// Only a language server answers formatting requests, so without one the command trims the trailing whitespace.
			pane.Session.Editing.TrimTrailingWhitespace();
			_statusBar.Report("No formatting provider is configured: trimmed the trailing whitespace");

			return await PublishChangeAsync(pane);
		}

		FormattingOutcome outcome = await formatting.FormatAsync();

		_statusBar.Report($"Format: {outcome}");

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

	/// <summary>Formats the selection of a document with the range formatting provider of its language.</summary>
	/// <exception cref="CommandUnavailableException">
	/// The language has no range formatting provider, nothing is selected, or the formatting applied no edit
	/// because something went wrong.
	/// </exception>
	internal async Task<ChangedDocument> FormatSelectionAsync(DocumentArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);
		SampleFormatting formatting = pane.Session.Language.Formatting;

		if (!formatting.CanFormatSelection)
			throw new CommandUnavailableException($"No language server formats a range of {pane.Title}.");

		if (pane.Editor.SelectionLength == 0)
			throw new CommandUnavailableException($"Select the text of {pane.Title} to format first.");

		FormattingOutcome outcome = await formatting.FormatSelectionAsync();

		_statusBar.Report($"Format selection: {outcome}");

		string? refusal = outcome switch
		{
			FormattingOutcome.Applied or FormattingOutcome.NothingToApply => null,
			FormattingOutcome.Stale => $"{pane.Title} changed while it was formatted, so no edit was applied. Run the command again.",
			FormattingOutcome.Rejected => $"The edits of the formatter for {pane.Title} cannot be applied together, so none was applied.",
			_ => $"The formatting of {pane.Title} ended as {outcome}, so no edit was applied.",
		};

		return refusal is null ? await PublishChangeAsync(pane) : throw new CommandUnavailableException(refusal);
	}

	internal async Task<ChangedDocument> ChangeIndentationAsync(
		DocumentArguments arguments,
		Func<SampleEditingFeatures, bool> change,
		string changed,
		string unchanged
	)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);

		_statusBar.Report(change(pane.Session.Editing) ? changed : unchanged);
		_tabs.ShareIndentation(pane);
		_statusBar.NotifyIndentationChanged();

		return await PublishChangeAsync(pane);
	}

	/// <summary>
	/// Has the views of a document publish their text, then reads the document back as the answer of the command
	/// that changed it.
	/// </summary>
	internal async Task<ChangedDocument> PublishChangeAsync(SamplePane pane)
	{
		await _documents.PublishAsync(pane.FilePath);
		return new ChangedDocument(pane.FilePath, _documents.GetVersion(pane.FilePath), pane.Editor.Document.TextLength);
	}

	private static bool HasLineComments(SamplePane pane) =>
		pane.Session.Kind is SampleDocumentKind.Lua or SampleDocumentKind.CSharp or SampleDocumentKind.VisualBasic;

	private static void ValidateRange(SamplePane pane, int offset, int length)
	{
		int textLength = pane.Editor.Document.TextLength;

		if (offset < 0 || length < 0 || offset > textLength || length > textLength - offset)
		{
			throw new CommandUnavailableException(
				$"The range at {offset} with length {length} is outside {pane.Title}, which has {textLength} characters."
			);
		}
	}

	private async Task<ChangedDocument> ReplaceTextAsync(ReplaceTextArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);

		await ValidateVersionAsync(pane, arguments.ExpectedVersion);

		string text = pane.Editor.Text;
		int offset = arguments.OldText.Length == 0 ? -1 : text.IndexOf(arguments.OldText, StringComparison.Ordinal);

		if (offset < 0)
			throw new CommandUnavailableException($"{pane.Title} does not contain that text. Read it again.");

		if (text.IndexOf(arguments.OldText, offset + 1, StringComparison.Ordinal) >= 0)
			throw new CommandUnavailableException($"{pane.Title} contains that text more than once. Include more of its surroundings.");

		return await ReplaceAsync(pane, offset, length: arguments.OldText.Length, text: arguments.NewText);
	}

	private async Task<ChangedDocument> ReplaceRangeAsync(ReplaceRangeArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);

		await ValidateVersionAsync(pane, arguments.ExpectedVersion);
		ValidateRange(pane, arguments.Offset, arguments.Length);

		return await ReplaceAsync(pane, offset: arguments.Offset, length: arguments.Length, text: arguments.Text);
	}

	private async Task<ChangedDocument> ReplaceAsync(SamplePane pane, int offset, int length, string text)
	{
		pane.Editor.Document.Replace(offset, length, text);
		return await PublishChangeAsync(pane);
	}

	private async Task<ChangedDocument> UndoAsync(DocumentArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);
		UndoHistory history = _documents.Undo.GetOrCreateHistory(SampleDocuments.UriOf(pane.FilePath));

		if (history.NextUndo is null)
			throw new CommandUnavailableException($"{pane.Title} has nothing to undo.");

		UndoResult undone = await _documents.Undo.UndoAsync(history);

		if (undone.Outcome is not (UndoOutcome.Applied or UndoOutcome.Incomplete))
			throw new CommandUnavailableException($"{pane.Title} cannot undo: {undone.Message}");

		return await PublishChangeAsync(pane);
	}

	// The check needs the store to hold what the editor shows, or it would compare the text from before the last pause in typing.
	private async Task ValidateVersionAsync(SamplePane pane, long? expected)
	{
		await _documents.PublishAsync(pane.FilePath);

		if (expected is { } wanted && _documents.GetVersion(pane.FilePath) is { } version && version != wanted)
			throw new CommandUnavailableException($"{pane.Title} is at version {version}, not {wanted}. Read it again.");
	}

	private SelectionReading SetSelection(SetSelectionArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);

		ValidateRange(pane, arguments.Offset, arguments.Length);
		pane.Editor.Select(arguments.Offset, arguments.Length);

		return _queries.ReadSelection(new ReadSelectionArguments(pane.FilePath));
	}
}
