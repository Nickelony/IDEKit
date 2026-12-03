using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.Commands;

namespace Nickelony.Samples;

/// <summary>
/// Reads what an agent cannot see on the screen: the text of a document, its selection and the rows of a list.
/// </summary>
/// <remarks>
/// Each query command takes the document as an optional path, which defaults to the active one, and answers a record
/// that serializes to JSON, so a client sees what it changed. A query opens no undo step, and the palette hides it.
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
					"Reads the selection of an open document and the caret, to learn what the user selected. The answer is read-only. Coordinates in the answer are "
						+ "zero-based: an offset counts UTF-16 code units from the start of the text, so the first character is offset 0; lineIndex counts lines from 0; "
						+ "character counts UTF-16 code units from the start of its line, from 0. The end of a range is exclusive. An empty selection has length 0 and "
						+ "offset equal to caretOffset."
				),
		];
	}

	/// <summary>Reads the selection of a document and its caret, with the coordinates of each end.</summary>
	internal SelectionReading ReadSelection(ReadSelectionArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);
		ValidateNonNegative(arguments.MaxTextCharacters, "maxTextCharacters");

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
			Text: Cut(text.Substring(offset, length), arguments.MaxTextCharacters, out bool truncated),
			TextTruncated: truncated
		);
	}

	/// <summary>
	/// Reads the rows of a list of the window back as the answer of the command that filled the list,
	/// each with its position and its line.
	/// </summary>
	/// <param name="rows">The rows of the list.</param>
	/// <param name="lines">
	/// The line map of the text each row's position was found in, keyed by document id, so the reading never maps
	/// an offset through text that changed after the search.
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

	internal static void ValidateNonNegative(int value, string name)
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
		ValidateNonNegative(arguments.MaxTextCharacters, "maxTextCharacters");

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
			Text: Cut(text, arguments.MaxTextCharacters, out bool truncated),
			TextTruncated: truncated
		);
	}

	// The cut never splits a surrogate pair, so the text stays valid.
	private static string Cut(string text, int maxCharacters, out bool truncated)
	{
		truncated = text.Length > maxCharacters;

		if (!truncated)
			return text;

		int length = maxCharacters > 0 && char.IsHighSurrogate(text[maxCharacters - 1]) ? maxCharacters - 1 : maxCharacters;

		return text[..length];
	}
}
