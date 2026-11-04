using System.IO;
using System.Text;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
#if AVALONIAEDIT
using Nickelony.CodeKit.Editor.Avalonia.Editing;
#else
using Nickelony.CodeKit.Editor.Wpf.Editing;
#endif

namespace Nickelony.Samples;

// The encoding, the line terminators and the indentation of the active document, as the status bar shows and changes them.
internal sealed partial class SampleWorkbench
{
	/// <summary>The numbers of columns per level that the status bar offers for the indentation.</summary>
	internal static IReadOnlyList<int> IndentationSizes { get; } = [1, 2, 3, 4, 5, 6, 7, 8];

	/// <summary>
	/// The indentation of the active pane as the status bar shows it, such as "Spaces: 4" or "Tab Size: 4", or an empty text when no tab is open.
	/// </summary>
	internal string IndentationDescription => ActivePane?.Session.Editing.DescribeIndentation() ?? string.Empty;

	/// <summary>
	/// Says whether the style and the size of the active pane were detected or are the defaults, for the tooltip of the status bar item.
	/// </summary>
	internal string IndentationToolTip => ActivePane?.Session.Editing.DescribeIndentationSource() ?? string.Empty;

	/// <summary>The commands that convert the indentation of the active pane, in menu order.</summary>
	internal IReadOnlyList<SampleCommand> IndentationCommands =>
		[
			.. Commands.Where(command =>
				command.Id
					is SampleCommandIds.ConvertIndentationToSpaces
						or SampleCommandIds.ConvertIndentationToTabs
						or SampleCommandIds.ReindentSpaces
			),
		];

	/// <summary>The formats the status bar offers to reopen or save the active pane with, which name an encoding and a byte-order mark.</summary>
	internal static IReadOnlyList<TextFileFormat> EncodingFormats => SampleEncodings.Formats;

	/// <summary>The line terminator styles the status bar offers to convert the active pane to.</summary>
	internal static IReadOnlyList<LineTerminatorStyle> LineTerminatorStyles { get; } = [LineTerminatorStyle.Lf, LineTerminatorStyle.CrLf];

	/// <summary>
	/// The encoding of the active pane's document as the status bar shows it, such as "UTF-8 with BOM", or an empty text when no tab is open.
	/// </summary>
	internal string EncodingDescription => TryGetActiveFormat(out TextFileFormat format) ? format.EncodingDisplayName : string.Empty;

	/// <summary>Explains the encoding item of the status bar.</summary>
	internal string EncodingToolTip =>
		TryGetActiveFormat(out TextFileFormat format)
			? $"{format.EncodingDisplayName}: click to reopen the file or save it with another encoding"
			: string.Empty;

	/// <summary>
	/// The line terminators of the active pane's document as the status bar shows them: "LF", "CRLF", "CR" or "Mixed", or an empty text when no tab
	/// is open.
	/// </summary>
	internal string LineTerminatorDescription =>
		TryGetActiveFormat(out TextFileFormat format) ? format.LineTerminatorStyle.GetDisplayName() : string.Empty;

	/// <summary>
	/// Explains the line terminator item of the status bar, and says what a text without a line terminator or with mixed ones gets.
	/// </summary>
	internal string LineTerminatorToolTip =>
		!TryGetActiveFormat(out TextFileFormat format)
			? string.Empty
			: format.LineTerminatorStyle switch
			{
				LineTerminatorStyle.None =>
					$"The text has no line terminator yet, so the editor inserts {format.LineTerminatorStyle.GetDisplayName()} for the first new line",

				LineTerminatorStyle.Mixed => "The line terminators differ: click to convert them to one style",
				_ => $"{format.LineTerminatorStyle.GetDisplayName()}: click to convert the line terminators",
			};

	/// <summary>Shows a file in a tab read with one encoding, or reads the file again with it when a tab shows the file already.</summary>
	/// <param name="path">The file to show.</param>
	/// <param name="encoding">The encoding to read the file with.</param>
	/// <remarks>
	/// A file that no candidate encoding decodes opens this way, because the one encoding replaces the candidates for that file.
	/// </remarks>
	internal Task OpenWithEncodingAsync(string path, TextEncoding encoding) => RunSafelyAsync(() => OpenWithEncodingCoreAsync(path, encoding));

	/// <summary>Converts the line terminators of the active pane to one style as one undo step, and has the document record the style.</summary>
	/// <param name="style">The style every line terminator takes.</param>
	/// <remarks>
	/// The view publishes the converted text with the style it shows, so the document needs no call beyond the publication
	/// that this member asks for. A text without a line terminator has nothing to convert, and the editor inserts its platform's terminator
	/// for the first new line.
	/// </remarks>
	internal Task UseLineTerminatorAsync(LineTerminatorStyle style) => RunSafelyAsync(() => UseLineTerminatorCoreAsync(style));

	/// <summary>Reads the active pane's file again with another encoding, asking what to do with unsaved changes first.</summary>
	/// <param name="format">
	/// The format that names the encoding; its byte-order mark is ignored, because a mark in the file decides the encoding.
	/// </param>
	internal Task ReopenWithEncodingAsync(TextFileFormat format) => RunSafelyAsync(() => ReopenCoreAsync(format.Encoding));

	/// <summary>Saves the active pane's document in another encoding.</summary>
	/// <param name="format">The encoding and the byte-order mark to write with.</param>
	internal Task SaveWithEncodingAsync(TextFileFormat format) => RunSafelyAsync(async () => await SaveAsync(ActivePane, format));

	/// <summary>Whether the document of the active pane records the line terminator style, which the status bar marks in its list.</summary>
	internal bool UsesLineTerminator(LineTerminatorStyle style) =>
		TryGetActiveFormat(out TextFileFormat format) && format.LineTerminatorStyle == style;

	/// <summary>Whether the document of the active pane is read with the encoding, which the status bar marks in its list for a reopen.</summary>
	internal bool UsesEncoding(TextEncoding encoding) => TryGetActiveFormat(out TextFileFormat active) && active.Encoding == encoding;

	/// <summary>
	/// Whether the document of the active pane is saved with the encoding and the byte-order mark, which the status bar marks in its list for a save.
	/// </summary>
	internal bool UsesFormat(TextFileFormat format) =>
		TryGetActiveFormat(out TextFileFormat active) && active.Encoding == format.Encoding && active.HasBom == format.HasBom;

	/// <summary>Whether the active pane indents as given, which the status bar marks in its list of sizes.</summary>
	internal bool UsesIndentation(bool insertSpaces, int size) => ActivePane?.Session.Editing.UsesIndentation(insertSpaces, size) == true;

	/// <summary>Makes the active pane indent with spaces or with a tab at the given number of columns per level, and leaves its text alone.</summary>
	internal void UseIndentation(bool insertSpaces, int size)
	{
		if (ActivePane is not { } pane)
			return;

		pane.Session.Editing.UseIndentation(insertSpaces, size);
		ShareIndentation(pane);

		Report(
			insertSpaces
				? $"Indent using spaces: {size} per level; the text is unchanged"
				: $"Indent using tabs: a tab is {size} wide; the text is unchanged"
		);

		IndentationChanged?.Invoke(this, EventArgs.Empty);
	}

	// The other views of the document receive the converted text from the store, but each editor has options of its own, so they follow
	// the indentation of the view that changed it.
	private void ShareIndentation(SamplePane pane)
	{
		foreach (SamplePane other in PanesOf(pane.FilePath).Where(other => other != pane))
			other.Session.Editing.FollowIndentation(pane.Session.Editing);
	}

	private bool TryGetActiveFormat(out TextFileFormat format)
	{
		if (ActivePane is { } pane)
			return _documents.TryGetFormat(pane.FilePath, out format);

		format = default;
		return false;
	}

	private async Task UseLineTerminatorCoreAsync(LineTerminatorStyle style)
	{
		if (ActivePane is not { } pane)
			return;

		string label = style.GetDisplayName();

		if (pane.Editor.ConvertLineTerminators(style))
		{
			// The view publishes once typing pauses, so the document records the style at once only when asked.
			await _documents.PublishAsync(pane.FilePath);
			Report($"Converted the line terminators to {label}; one undo step restores them");
		}
		else if (pane.Editor.Document.LineCount == 1)
		{
			Report($"The text has no line terminator yet; the editor inserts {LineTerminatorStyle.None.GetDisplayName()} for the first new line");
		}
		else
		{
			Report($"Every line terminator is {label} already");
		}

		FormatChanged?.Invoke(this, EventArgs.Empty);
	}

	private async Task OpenWithEncodingCoreAsync(string path, TextEncoding encoding)
	{
		path = Path.GetFullPath(path);

		if (FindPane(path) is { } shown)
		{
			ActivePane = shown;
			await ReopenCoreAsync(encoding);
			return;
		}

		SamplePane pane = await OpenAsync(path, encoding: encoding);
		Report($"Opened {pane.Title} with {encoding.DisplayName}");
		FormatChanged?.Invoke(this, EventArgs.Empty);
	}

	private async Task ReopenCoreAsync(TextEncoding encoding)
	{
		if (ActivePane is not { } pane)
			return;

		string name = encoding.DisplayName;
		DocumentReloadResult? reloaded = await _documents.ReopenAsync(pane.FilePath, encoding);

		// The store re-reads no document that has unsaved changes, because the text would replace them, so the user decides what happens to them.
		if (reloaded?.Outcome == DocumentReloadOutcome.UnsavedChanges)
		{
			Report($"{pane.Title} has unsaved changes ({reloaded.Outcome}): save or discard them to reopen it with {name}");

			switch (await DecideSaveAsync(pane))
			{
				case SampleSaveDecision.Cancel:
					Report($"Reopen with {name} canceled: {pane.Title} keeps its unsaved changes");
					return;

				case SampleSaveDecision.Save:
					if (!await SaveAsync(pane))
						return;

					break;

				default:
					if (!await _documents.RevertAsync(pane.FilePath))
					{
						Report($"Could not discard the changes of {pane.Title}");
						return;
					}

					break;
			}

			reloaded = await _documents.ReopenAsync(pane.FilePath, encoding);
		}

		switch (reloaded)
		{
			case { Outcome: DocumentReloadOutcome.Reloaded, Snapshot: { } snapshot }:
				MarkWritten(pane.FilePath, snapshot.Content);
				Report($"Reopened {pane.Title} with {name}");
				break;

			case { Outcome: DocumentReloadOutcome.Unchanged }:
				Report($"{pane.Title} reads the same with {name}");
				break;

			default:
				Report($"Reopen with {name} failed: {Describe(reloaded?.Outcome, reloaded?.Failure)}");
				break;
		}

		FormatChanged?.Invoke(this, EventArgs.Empty);
	}

	private async Task RunSafelyAsync(Func<Task> work)
	{
		try
		{
			await work();
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			Report($"Failed: {exception.Message}");
		}
	}
}
