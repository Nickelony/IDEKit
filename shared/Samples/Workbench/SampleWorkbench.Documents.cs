using System.IO;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.Toolkit.Commands;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.Samples;

// Saving, reverting and the reaction to a change on disk, which keep the editors and the document store in step.
internal sealed partial class SampleWorkbench
{
	/// <summary>Writes the pane's text to its file and makes it the baseline of the change markers.</summary>
	/// <param name="pane">The pane whose document is saved.</param>
	/// <param name="format">The encoding and the byte-order mark to save with, or <see langword="null"/> to keep those of the document.</param>
	/// <returns><see langword="true"/> when the file was written; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// Saving the settings file applies its values. A save that fails reports the outcome and the failure code of the store.
	/// </remarks>
	internal async Task<bool> SaveAsync(SamplePane? pane, TextFileFormat? format = null)
	{
		if (pane is null)
			return false;

		if (await WriteAsync(pane, format) is not { } failure)
			return true;

		Report(failure);

		return false;
	}

	// Answers why the file was not written, or null when it was, so a caller chooses how the failure reaches the user.
	private async Task<string?> WriteAsync(SamplePane pane, TextFileFormat? format = null)
	{
		// A Markdown line that ends in two spaces breaks, so the trimming leaves Markdown alone.
		if (_settings.TrimTrailingWhitespace && pane.Session.Kind != SampleDocumentKind.Markdown)
			pane.Session.Editing.TrimTrailingWhitespace();

		DocumentCommitResult? committed = await _documents.CommitAsync(pane.FilePath, format);

		if (committed is not { Outcome: DocumentCommitOutcome.Committed, Snapshot: { } written })
		{
			string reason = Describe(committed?.Outcome, committed?.Failure);

			FormatChanged?.Invoke(this, EventArgs.Empty);

			return format is { } failedFormat
				? $"Could not save {pane.Title} as {failedFormat.EncodingDisplayName}: {reason}"
				: $"Could not save {pane.Title}: {reason}";
		}

		string text = written.Content;

		foreach (SamplePane view in PanesOf(pane.FilePath))
			view.Session.LineStatus.MarkSaved(text);

		if (SampleDocuments.PathComparer.Equals(pane.FilePath, Files.SettingsPath) && SampleSettings.FromJson(text) is { } settings)
		{
			ApplySettings(settings);
			_settings = settings;
			SetTheme(settings.Theme);
		}

		Report(format is { } savedFormat ? $"Saved {pane.Title} as {savedFormat.EncodingDisplayName}" : $"Saved {pane.Title}");
		FormatChanged?.Invoke(this, EventArgs.Empty);

		return null;
	}

	/// <summary>Saves every document with unsaved changes, and answers the files it wrote.</summary>
	/// <exception cref="CommandUnavailableException">A file was not written. The others were, and the message names each failure.</exception>
	internal async Task<IReadOnlyList<string>> SaveAllAsync()
	{
		List<string> written = [];
		List<string> failures = [];

		foreach (SamplePane pane in _panes.Where(pane => pane.View.IsDirty).DistinctBy(pane => pane.FilePath, SampleDocuments.PathComparer).ToList())
		{
			if (await WriteAsync(pane) is { } failure)
				failures.Add(failure);
			else
				written.Add(pane.FilePath);
		}

		return failures.Count == 0 ? written : throw new CommandUnavailableException(string.Join(" ", failures));
	}

	// Drops the unsaved changes of a document, in every tab that shows it, and answers the document as it is on disk.
	private async Task<ChangedDocument> RevertDocumentAsync(DocumentArguments arguments)
	{
		SamplePane pane = RequireDocument(arguments.Path);

		if (!await _documents.RevertAsync(pane.FilePath))
			throw new CommandUnavailableException($"Could not revert {pane.Title}.");

		Report($"Reverted {pane.Title}");

		return new ChangedDocument(pane.FilePath, VersionOf(pane), pane.Editor.Document.TextLength);
	}

	private async Task ApplyEditAsync(WorkspaceEdit edit)
	{
		int changed = await _documents.ApplyEditAsync(edit);
		Report($"The action changed {changed} document(s)");
	}

	// The outcome and the failure code of a store result, or the reason a view gave no result: a view held back its text, or the document is not tracked.
	private static string Describe(object? outcome, DocumentOperationFailure? failure)
	{
		return outcome is null ? "a view holds back its text"
			: failure is null ? outcome.ToString()!
			: $"{outcome} ({failure.Code})";
	}

	private void MarkWritten(string path, string text)
	{
		// The editor text is on disk now, so it is the new baseline of the change markers unless the user typed meanwhile.
		foreach (SamplePane pane in PanesOf(path).Where(pane => !_isDisposed && pane.Editor.Text == text))
			pane.Session.LineStatus.MarkSaved(text);
	}

	private void ApplyDiskText(string path, string text)
	{
		if (_isDisposed || FindPane(path) is not { } pane)
			return;

		// The view already put the text in the editor. Text typed after the reload read the editor differs from it and is not on disk yet.
		if (pane.Editor.Text != text)
		{
			Report($"{pane.Title} changed on disk; the editor kept the text typed meanwhile");
			return;
		}

		foreach (SamplePane view in PanesOf(path))
			view.Session.LineStatus.MarkSaved(text);

		Report($"{pane.Title} changed on disk and was reloaded");
		FormatChanged?.Invoke(this, EventArgs.Empty);
	}

	private void ApplySettings(SampleSettings settings)
	{
		foreach (SamplePane pane in _panes)
		{
			pane.Editor.FontSize = settings.FontSize;
			pane.Session.Editing.DetectIndentation(settings.TabSize);
			pane.Session.ApplyHoverDelay(settings.HoverDelay);
		}

		// The tab size is the default of every tab that shows no indentation, so each tab detects again.
		IndentationChanged?.Invoke(this, EventArgs.Empty);
	}
}
