using System.IO;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.Commands;

namespace Nickelony.Samples;

// The query commands read what an agent cannot see on the screen: the text of a document, its selection and its diagnostics. Each takes the
// document as an optional path, which defaults to the active one, and answers a record that serializes to JSON, so a client sees what it
// changed. A query opens no undo step, and the palette hides it.
internal sealed partial class SampleWorkbench
{
	private IReadOnlyList<CommandDescriptor> CreateQueryCommands()
	{
		return
		[
			CommandDescriptor
				.Create<ReadDocumentArguments, DocumentReading>(SampleCommandIds.ReadDocument, CommandKind.Query, (arguments, _, _) => ReadDocumentAsync(arguments))
				.WithTitle("Read document")
				.WithCategory("Read")
				.WithDescription(
					"Reads an open document: its path, language, version, unsaved state and text. Call it before an edit, because the version it returns is what "
						+ "edit.replaceText and edit.replaceRange check. The answer is read-only. Offsets into the text are zero-based UTF-16 code units."
				),

			CommandDescriptor
				.Create<ReadSelectionArguments, SelectionReading>(
					SampleCommandIds.ReadSelection,
					CommandKind.Query,
					(arguments, _, _) => Task.FromResult(ReadSelection(arguments))
				)
				.WithTitle("Read selection")
				.WithCategory("Read")
				.WithDescription(
					"Reads the selection of an open document and the caret, to learn what the person selected. The answer is read-only. Coordinates in the answer are "
						+ "zero-based: an offset counts UTF-16 code units from the start of the text, so the first character is offset 0; lineIndex counts lines from 0; "
						+ "character counts UTF-16 code units from the start of its line, from 0. The end of a range is exclusive. An empty selection has length 0 and "
						+ "offset equal to caretOffset."
				),

			CommandDescriptor
				.Create<ReadDiagnosticsArguments, DiagnosticsReading>(
					SampleCommandIds.ReadDiagnostics,
					CommandKind.Query,
					(arguments, _, _) => Task.FromResult(ReadDiagnostics(arguments))
				)
				.WithTitle("Read diagnostics")
				.WithCategory("Read")
				.WithDescription(
					"Reads the diagnostics the editor shows for an open document, in document order, with the range each one covers in the text as it is now. Call "
						+ "it after an edit to check the result. The answer is read-only, and a diagnostic can lag a recent edit by a moment. Coordinates in the "
						+ "answer are zero-based: an offset counts UTF-16 code units from the start of the text, so the first character is offset 0; lineIndex counts "
						+ "lines from 0; character counts UTF-16 code units from the start of its line, from 0. The end of a range is exclusive."
				),
		];
	}

	// The document store holds the text the views published, and a view publishes once typing pauses, so the read asks for the text that is held
	// back first. The version and the dirty state then describe the text that the answer carries.
	private async Task<DocumentReading> ReadDocumentAsync(ReadDocumentArguments arguments)
	{
		SamplePane pane = RequireDocument(arguments.Path);
		RequireNonNegative(arguments.MaxTextLength, "maxTextLength");

		await _documents.PublishAsync(pane.FilePath);

		string text = pane.Editor.Text;

		return new DocumentReading(
			pane.FilePath,
			pane.Title,
			pane.Session.Kind,
			_documents.TryGetVersion(pane.FilePath, out long version) ? version : null,
			_documents.IsDirty(pane.FilePath),
			TextLineMap.Build(text).LineCount,
			text.Length,
			Cut(text, arguments.MaxTextLength, out bool truncated),
			truncated
		);
	}

	private SelectionReading ReadSelection(ReadSelectionArguments arguments)
	{
		SamplePane pane = RequireDocument(arguments.Path);
		RequireNonNegative(arguments.MaxTextLength, "maxTextLength");

		string text = pane.Editor.Text;
		int caret = Math.Clamp(pane.Editor.CaretOffset, 0, text.Length);
		int length = Math.Clamp(pane.Editor.SelectionLength, 0, text.Length);
		int offset = length == 0 ? caret : Math.Clamp(pane.Editor.SelectionStart, 0, text.Length - length);

		var map = TextLineMap.Build(text);

		return new SelectionReading(
			pane.FilePath,
			offset,
			length,
			caret,
			PositionAt(map, offset),
			PositionAt(map, offset + length),
			Cut(text.Substring(offset, length), arguments.MaxTextLength, out bool truncated),
			truncated
		);
	}

	private DiagnosticsReading ReadDiagnostics(ReadDiagnosticsArguments arguments)
	{
		SamplePane pane = RequireDocument(arguments.Path);
		RequireNonNegative(arguments.MaxCount, "maxCount");

		DiagnosticsController controller =
			pane.Session.Language.Diagnostics ?? throw new CommandUnavailableException($"{pane.Title} has no diagnostics.");

		string text = pane.Editor.Text;
		var map = TextLineMap.Build(text);
		List<DiagnosticReading> readings = [];

		for (int index = 0; index < controller.Current.Count; index++)
		{
			// The producer reported the range for the text it saw, so the range is the one the editor shows now, and a diagnostic whose text an
			// edit removed is left out.
			if (!controller.TryGetShownRange(index, out TextRange shown) || TextRange.Normalize(shown, text.Length) is not { } range)
				continue;

			var diagnostic = controller.Current[index];

			readings.Add(
				new DiagnosticReading(
					diagnostic.Severity,
					diagnostic.Code,
					diagnostic.Source,
					diagnostic.Message,
					range.Offset,
					range.Length,
					PositionAt(map, range.Offset),
					PositionAt(map, range.EndOffset)
				)
			);
		}

		DiagnosticReading[] ordered = [.. readings.OrderBy(reading => reading.Offset).ThenBy(reading => reading.Length)];

		return new DiagnosticsReading(pane.FilePath, ordered.Length, ordered.Length > arguments.MaxCount, [.. ordered.Take(arguments.MaxCount)]);
	}

	// A path names an open document, and no path means the active one. A document that is not open has no editor text to read. A relative path
	// starts at the open folder, because the working folder of the process means nothing to a caller.
	private SamplePane RequireDocument(string? path)
	{
		if (string.IsNullOrWhiteSpace(path))
			return RequirePane();

		string fullPath;

		try
		{
			fullPath = Path.GetFullPath(path, Files.Root);
		}
		catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
		{
			throw new CommandUnavailableException($"{path} is not a valid path.");
		}

		return FindPane(fullPath) ?? throw new CommandUnavailableException($"{fullPath} is not open. Open it with {SampleCommandIds.OpenFile} first.");
	}

	private static void RequireNonNegative(int value, string name)
	{
		if (value < 0)
			throw new CommandUnavailableException($"{name} must not be negative.");
	}

	private static SamplePosition PositionAt(TextLineMap map, int offset)
	{
		TextPosition position = map.GetPosition(offset);

		return new SamplePosition(position.Line, position.Character);
	}

	// The cut never splits a surrogate pair, so the text stays valid.
	private static string Cut(string text, int maxLength, out bool truncated)
	{
		truncated = text.Length > maxLength;

		if (!truncated)
			return text;

		int length = maxLength > 0 && char.IsHighSurrogate(text[maxLength - 1]) ? maxLength - 1 : maxLength;

		return text[..length];
	}
}
