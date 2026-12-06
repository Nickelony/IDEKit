using System.IO;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Editor.Editing;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Samples;

/// <summary>
/// The encoding, the line terminators and the indentation of the active document, as the status bar shows
/// and changes them.
/// </summary>
internal sealed class SampleDocumentFormat
{
	private readonly SampleTabs _tabs;
	private readonly SampleDocuments _documents;
	private readonly SampleStatusBar _statusBar;
	private readonly SampleDocumentPersister _operations;

	/// <param name="tabs">Holds the active pane whose format the status bar shows.</param>
	/// <param name="documents">The store that records the format of each document and reads a file again.</param>
	/// <param name="statusBar">Receives the outcome of each change and the signal that the format changed.</param>
	/// <param name="operations">Saves a document before it is read again with another encoding.</param>
	internal SampleDocumentFormat(SampleTabs tabs, SampleDocuments documents, SampleStatusBar statusBar, SampleDocumentPersister operations)
	{
		_tabs = tabs;
		_documents = documents;
		_statusBar = statusBar;
		_operations = operations;
	}

	/// <summary>The numbers of columns per level that the status bar offers for the indentation.</summary>
	internal static IReadOnlyList<int> IndentationSizes { get; } = [1, 2, 3, 4, 5, 6, 7, 8];

	/// <summary>The line terminators the status bar offers to convert the active pane to.</summary>
	internal static IReadOnlyList<LineTerminator> LineTerminators { get; } = [LineTerminator.Lf, LineTerminator.CrLf];

	/// <summary>Returns the label of a terminator, as the status bar names the style of a text that uses it.</summary>
	/// <param name="terminator">The terminator to name.</param>
	internal static string GetLabel(LineTerminator terminator)
	{
		LineTerminatorStyle style = terminator switch
		{
			LineTerminator.Lf => LineTerminatorStyle.Lf,
			LineTerminator.CrLf => LineTerminatorStyle.CrLf,
			LineTerminator.Cr => LineTerminatorStyle.Cr,
			_ => throw new ArgumentOutOfRangeException(nameof(terminator), terminator, "The terminator is not defined."),
		};

		return style.GetDisplayName();
	}

	/// <summary>
	/// The indentation of the active pane as the status bar shows it, such as "Spaces: 4" or "Tab Size: 4", or an empty
	/// text when no tab is open.
	/// </summary>
	internal string IndentationDescription => _tabs.ActivePane?.Session.Editing.DescribeIndentation() ?? string.Empty;

	/// <summary>
	/// Says whether the style and the size of the active pane were detected or are the defaults, for the tooltip
	/// of the status bar item.
	/// </summary>
	internal string IndentationToolTip => _tabs.ActivePane?.Session.Editing.DescribeIndentationSource() ?? string.Empty;

	/// <summary>
	/// The encoding of the active pane's document as the status bar shows it, such as "UTF-8 with BOM", or an empty
	/// text when no tab is open.
	/// </summary>
	internal string EncodingDescription => TryGetActiveFormat(out TextFileFormat format) ? format.EncodingDisplayName : string.Empty;

	/// <summary>Explains the encoding item of the status bar.</summary>
	internal string EncodingToolTip =>
		TryGetActiveFormat(out TextFileFormat format)
			? $"{format.EncodingDisplayName}: click to reopen the file or save it with another encoding"
			: string.Empty;

	/// <summary>
	/// The line terminators of the active pane's document as the status bar shows them: "LF", "CRLF", "CR" or "Mixed",
	/// or an empty text when no tab is open.
	/// </summary>
	internal string LineTerminatorDescription =>
		TryGetActiveFormat(out TextFileFormat format) ? format.LineTerminatorStyle.GetDisplayName() : string.Empty;

	/// <summary>
	/// Explains the line terminator item of the status bar, and says what a text without a line terminator
	/// or with mixed ones gets.
	/// </summary>
	internal string LineTerminatorToolTip =>
		!TryGetActiveFormat(out TextFileFormat format)
			? string.Empty
			: format.LineTerminatorStyle switch
			{
				LineTerminatorStyle.None =>
					$"The text has no line terminator yet, so the editor inserts {format.LineTerminatorStyle.GetDisplayName()} for the first new line, or the style chosen in this menu",

				LineTerminatorStyle.Mixed => "The line terminators differ: click to convert them to one style",
				_ => $"{format.LineTerminatorStyle.GetDisplayName()}: click to convert the line terminators",
			};

	/// <summary>
	/// Shows a file in a tab read with one encoding, or reads the file again with it when a tab shows the file already.
	/// </summary>
	/// <param name="path">The file to show.</param>
	/// <param name="encoding">The encoding to read the file with.</param>
	/// <remarks>
	/// A file that no candidate encoding decodes opens this way, because the one encoding replaces the candidates
	/// for that file.
	/// </remarks>
	internal Task OpenWithEncodingAsync(string path, TextEncoding encoding) => RunSafelyAsync(() => OpenWithEncodingCoreAsync(path, encoding));

	/// <summary>
	/// Converts the line terminators of the active pane to one style as one undo step, and has the document record
	/// the style.
	/// </summary>
	/// <param name="style">The style every line terminator takes.</param>
	/// <remarks>
	/// The view publishes the converted text with the style it shows, so the document needs no call
	/// beyond the publication that this member asks for. A text without a line terminator has nothing to convert,
	/// and the editor inserts its platform's terminator for the first new line.
	/// </remarks>
	internal Task UseLineTerminatorAsync(LineTerminator terminator) => RunSafelyAsync(() => UseLineTerminatorCoreAsync(terminator));

	/// <summary>
	/// Reads the active pane's file again with another encoding, asking what to do with unsaved changes first.
	/// </summary>
	/// <param name="format">
	/// The format that names the encoding; its byte-order mark is ignored, because a mark in the file decides
	/// the encoding.
	/// </param>
	internal Task ReopenWithEncodingAsync(TextFileFormat format) => RunSafelyAsync(() => ReopenCoreAsync(format.Encoding));

	/// <summary>Saves the active pane's document in another encoding.</summary>
	/// <param name="format">The encoding and the byte-order mark to write with.</param>
	internal Task SaveWithEncodingAsync(TextFileFormat format) => RunSafelyAsync(async () => await _operations.SaveAsync(_tabs.ActivePane, format));

	/// <summary>
	/// Whether the document of the active pane records the line terminator style of the terminator, which the status bar
	/// marks in its list.
	/// </summary>
	internal bool UsesLineTerminator(LineTerminator terminator) =>
		TryGetActiveFormat(out TextFileFormat format) && format.LineTerminatorStyle.ToTerminator() == terminator;

	/// <summary>
	/// Whether the document of the active pane is read with the encoding, which the status bar marks in its list
	/// for a reopen.
	/// </summary>
	internal bool UsesEncoding(TextEncoding encoding) => TryGetActiveFormat(out TextFileFormat active) && active.Encoding == encoding;

	/// <summary>
	/// Whether the document of the active pane is saved with the encoding and the byte-order mark, which the status bar
	/// marks in its list for a save.
	/// </summary>
	internal bool UsesFormat(TextFileFormat format) =>
		TryGetActiveFormat(out TextFileFormat active) && active.Encoding == format.Encoding && active.HasBom == format.HasBom;

	/// <summary>Whether the active pane indents as given, which the status bar marks in its list of sizes.</summary>
	internal bool UsesIndentation(bool insertSpaces, int size) => _tabs.ActivePane?.Session.Editing.UsesIndentation(insertSpaces, size) == true;

	/// <summary>
	/// Makes the active pane indent with spaces or with a tab at the given number of columns per level,
	/// and leaves its text alone.
	/// </summary>
	internal void UseIndentation(bool insertSpaces, int size)
	{
		if (_tabs.ActivePane is not { } pane)
			return;

		pane.Session.Editing.UseIndentation(insertSpaces, size);
		_tabs.ShareIndentation(pane);

		_statusBar.Report(
			insertSpaces
				? $"Indent using spaces: {size} per level; the text is unchanged"
				: $"Indent using tabs: a tab is {size} wide; the text is unchanged"
		);

		_statusBar.NotifyIndentationChanged();
	}

	private bool TryGetActiveFormat(out TextFileFormat format)
	{
		if (_tabs.ActivePane is { } pane)
			return _documents.TryGetFormat(pane.FilePath, out format);

		format = default;
		return false;
	}

	private async Task UseLineTerminatorCoreAsync(LineTerminator terminator)
	{
		if (_tabs.ActivePane is not { } pane)
			return;

		string label = GetLabel(terminator);

		if (pane.CodeEditor.ConvertLineTerminators(terminator))
		{
			// The view publishes once typing pauses, so the document records the style at once only when asked.
			await _documents.PublishAsync(pane.FilePath);
			_statusBar.Report($"Converted the line terminators to {label}; one undo step restores them");
		}
		else if (pane.Editor.Document.LineCount == 1)
		{
			// The choice lasts as long as the editor, so the handle needs no owner.
			_ = pane.CodeEditor.UseLineTerminator(terminator);
			_statusBar.Report($"The text has no line terminator yet; the editor inserts {label} for the first new line");
		}
		else
		{
			_statusBar.Report($"Every line terminator is {label} already");
		}

		_statusBar.NotifyFormatChanged();
	}

	private async Task OpenWithEncodingCoreAsync(string path, TextEncoding encoding)
	{
		path = Path.GetFullPath(path);

		if (_tabs.Panes.Find(path) is { } shown)
		{
			_tabs.ActivePane = shown;
			await ReopenCoreAsync(encoding);

			return;
		}

		SamplePane pane = await _tabs.OpenAsync(path, encoding: encoding);
		_statusBar.Report($"Opened {pane.Title} with {encoding.DisplayName}");
		_statusBar.NotifyFormatChanged();
	}

	private async Task ReopenCoreAsync(TextEncoding encoding)
	{
		if (_tabs.ActivePane is not { } pane)
			return;

		string name = encoding.DisplayName;
		DocumentReloadResult? reloaded = await _documents.ReopenAsync(pane.FilePath, encoding);

		// The store re-reads no document that has unsaved changes, because the text would replace them, so the user decides what happens to them.
		if (reloaded?.Outcome == DocumentReloadOutcome.UnsavedChanges)
		{
			_statusBar.Report($"{pane.Title} has unsaved changes ({reloaded.Outcome}): save or discard them to reopen it with {name}");

			switch (await _operations.DecideSaveAsync(pane))
			{
				case SampleSaveDecision.Cancel:
					_statusBar.Report($"Reopen with {name} canceled: {pane.Title} keeps its unsaved changes");
					return;

				case SampleSaveDecision.Save:
					if (!await _operations.SaveAsync(pane))
						return;

					break;

				default:
					if (!await _documents.RevertAsync(pane.FilePath))
					{
						_statusBar.Report($"Could not discard the changes of {pane.Title}");
						return;
					}

					break;
			}

			reloaded = await _documents.ReopenAsync(pane.FilePath, encoding);
		}

		switch (reloaded)
		{
			case { Outcome: DocumentReloadOutcome.Reloaded }:
				_statusBar.Report($"Reopened {pane.Title} with {name}");
				break;

			case { Outcome: DocumentReloadOutcome.Unchanged }:
				_statusBar.Report($"{pane.Title} reads the same with {name}");
				break;

			default:
				_statusBar.Report($"Reopen with {name} failed: {SampleDocumentPersister.Describe(reloaded?.Outcome, reloaded?.Failure)}");
				break;
		}

		_statusBar.NotifyFormatChanged();
	}

	private async Task RunSafelyAsync(Func<Task> workAsync)
	{
		try
		{
			await workAsync();
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			_statusBar.Report($"Failed: {exception.Message}");
		}
	}
}
