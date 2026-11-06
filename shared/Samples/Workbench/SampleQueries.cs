using Nickelony.CodeKit.LanguageFeatures.Controllers.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.Commands;

namespace Nickelony.Samples;

/// <summary>Reads what an agent cannot see on the screen: the text of a document, its selection, its diagnostics and the rows of a list.</summary>
/// <remarks>
/// Each query command takes the document as an optional path, which defaults to the active one, and answers a record that serializes to JSON,
/// so a client sees what it changed. A query opens no undo step, and the palette hides it.
/// </remarks>
internal sealed class SampleQueries
{
	private readonly SampleTabs _tabs;
	private readonly SampleDocuments _documents;

	/// <param name="tabs">Resolves the document a query reads.</param>
	/// <param name="documents">Holds the version and the unsaved state that a reading carries.</param>
	internal SampleQueries(SampleTabs tabs, SampleDocuments documents)
	{
		_tabs = tabs;
		_documents = documents;
	}

	internal IReadOnlyList<CommandDescriptor> CreateCommands()
	{
		return
		[
			CommandDescriptor
				.Create<ReadDocumentArguments, DocumentReading>(
					SampleCommandIds.ReadDocument,
					CommandKind.Query,
					(arguments, _, _) => ReadDocumentAsync(arguments)
				)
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

	/// <summary>Reads the selection of a document and its caret, with the coordinates of each end.</summary>
	internal SelectionReading ReadSelection(ReadSelectionArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);
		RequireNonNegative(arguments.MaxTextLength, "maxTextLength");

		string text = pane.Editor.Text;

		int caret = Math.Clamp(pane.Editor.CaretOffset, 0, text.Length);
		int length = Math.Clamp(pane.Editor.SelectionLength, 0, text.Length);
		int offset = length == 0 ? caret : Math.Clamp(pane.Editor.SelectionStart, 0, text.Length - length);

		var map = TextLineMap.Build(text);

		return new SelectionReading(
			Path: pane.FilePath,
			offset,
			length,
			CaretOffset: caret,
			Start: PositionAt(map, offset),
			End: PositionAt(map, offset + length),
			Text: Cut(text.Substring(offset, length), arguments.MaxTextLength, out bool truncated),
			TextTruncated: truncated
		);
	}

	/// <summary>
	/// Reads the rows of a list of the window back as the answer of the command that filled the list, each with its position and its line.
	/// </summary>
	/// <param name="rows">The rows of the list.</param>
	/// <param name="lines">
	/// The line map of the text each row's position was found in, keyed by document id, so the reading never maps an offset through text that changed
	/// after the search.
	/// </param>
	/// <param name="maxCount">The number of rows to read at most.</param>
	internal static LocationsReading ReadLocations(IReadOnlyList<SampleLocation> rows, IReadOnlyDictionary<string, TextLineMap> lines, int maxCount)
	{
		List<LocationReading> readings = [];

		foreach (SampleLocation row in rows.Take(maxCount))
		{
			TextLineMap map = lines[row.DocumentId];
			SamplePosition start = PositionAt(map, row.Range.Offset);

			readings.Add(
				new LocationReading(
					Path: row.DocumentId,
					Offset: row.Range.Offset,
					Length: row.Range.Length,
					start,
					End: PositionAt(map, row.Range.EndOffset),
					Line: map.GetLineText(start.LineIndex).Trim()
				)
			);
		}

		return new LocationsReading(
			Total: rows.Count,
			FileCount: rows.Select(row => row.DocumentId).Distinct(SampleDocuments.PathComparer).Count(),
			Truncated: rows.Count > maxCount,
			Locations: readings
		);
	}

	internal static void RequireNonNegative(int value, string name)
	{
		if (value < 0)
			throw new CommandInvalidArgumentsException($"{name} must not be negative.");
	}

	internal static SamplePosition PositionAt(TextLineMap map, int offset)
	{
		TextPosition position = map.GetPosition(offset);
		return new SamplePosition(position.Line, position.Character);
	}

	// The document store holds the text the views published, and a view publishes once typing pauses, so the read asks for the text that is held
	// back first. The version and the dirty state then describe the text that the answer carries.
	private async Task<DocumentReading> ReadDocumentAsync(ReadDocumentArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);
		RequireNonNegative(arguments.MaxTextLength, "maxTextLength");

		await _documents.PublishAsync(pane.FilePath);

		string text = pane.Editor.Text;

		return new DocumentReading(
			Path: pane.FilePath,
			Title: pane.Title,
			Language: pane.Session.Kind,
			Version: _documents.GetVersion(pane.FilePath),
			IsDirty: _documents.IsDirty(pane.FilePath),
			LineCount: TextLineMap.Build(text).LineCount,
			TextLength: text.Length,
			Text: Cut(text, arguments.MaxTextLength, out bool truncated),
			TextTruncated: truncated
		);
	}

	private DiagnosticsReading ReadDiagnostics(ReadDiagnosticsArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);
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
					Severity: diagnostic.Severity,
					Code: diagnostic.Code,
					Source: diagnostic.Source,
					Message: diagnostic.Message,
					Offset: range.Offset,
					Length: range.Length,
					Start: PositionAt(map, range.Offset),
					End: PositionAt(map, range.EndOffset)
				)
			);
		}

		DiagnosticReading[] ordered = [.. readings.OrderBy(reading => reading.Offset).ThenBy(reading => reading.Length)];

		return new DiagnosticsReading(
			Path: pane.FilePath,
			Total: ordered.Length,
			Truncated: ordered.Length > arguments.MaxCount,
			Diagnostics: [.. ordered.Take(arguments.MaxCount)]
		);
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
