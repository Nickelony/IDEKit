using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>
/// Holds a <see cref="NavigationHistory"/> with the documents a test navigates in, and plays the host:
/// it reports caret moves, edits and navigations the way an editor binding does.
/// </summary>
/// <remarks>
/// Every line of a test document is nine characters wide (<c>line 000</c> and a line feed), so the offset of line
/// <c>n</c> is <c>9 * n</c> and a line distance reads straight off the offsets.
/// </remarks>
internal sealed class NavigationHistoryTestHost
{
	internal const int LineWidth = 9;

	private readonly Dictionary<DocumentUri, string> _texts = [];

	internal NavigationHistoryTestHost(NavigationHistoryOptions? options = null)
	{
		History = new NavigationHistory(options);
		History.AvailabilityChanged += (_, _) => AvailabilityChangedCount++;
	}

	internal NavigationHistory History { get; }

	internal int AvailabilityChangedCount { get; private set; }

	/// <summary>The folder that holds the files of the test documents.</summary>
	internal static string Folder { get; } = Path.Combine(Path.GetTempPath(), "navigation-history-tests");

	/// <summary>Creates a file document of the given number of lines and returns its URI.</summary>
	internal DocumentUri Open(string name, int lineCount = 200) => Add(DocumentUri.FromLocalPath(Path.Combine(Folder, name)), lineCount);

	/// <summary>Creates a document that has no file yet and returns its URI.</summary>
	internal DocumentUri OpenUntitled(string name, int lineCount = 200) => Add(DocumentUri.Untitled(name), lineCount);

	/// <summary>
	/// Moves the text of a document to the URI that a rename or a move gave it, and tells the history.
	/// </summary>
	internal void Rename(DocumentUri oldDocumentUri, DocumentUri newDocumentUri)
	{
		_texts[newDocumentUri] = _texts[oldDocumentUri];
		_texts.Remove(oldDocumentUri);

		History.HandleDocumentRenamed(oldDocumentUri, newDocumentUri);
	}

	/// <summary>
	/// Creates a document whose single line is as long as asked, to move the caret far in characters but not in lines.
	/// </summary>
	internal DocumentUri OpenLongLine(string name, int length)
	{
		var documentUri = DocumentUri.FromLocalPath(Path.Combine(Folder, name));
		_texts[documentUri] = new string('x', length);

		return documentUri;
	}

	internal ITextSnapshot Snapshot(DocumentUri documentUri) => new StringTextSnapshot(_texts[documentUri]);

	/// <summary>The location of a column in a line of a document, with no selection.</summary>
	internal static NavigationLocation At(DocumentUri documentUri, int line, int column = 0) => AtOffset(documentUri, (line * LineWidth) + column);

	internal static NavigationLocation AtOffset(DocumentUri documentUri, int offset) =>
		new(documentUri, CaretOffset: offset, Selection: new TextRange(offset, 0), PreferredLineNumber: null);

	/// <summary>Moves the caret the way the person does: the binding reports the new location.</summary>
	internal void MoveTo(DocumentUri documentUri, int line, int column = 0) => MoveToOffset(documentUri, (line * LineWidth) + column);

	internal void MoveToOffset(DocumentUri documentUri, int offset) => History.Observe(AtOffset(documentUri, offset), Snapshot(documentUri));

	/// <summary>
	/// Types text at an offset: the document changes, and the history is told, as an editor binding tells it.
	/// </summary>
	internal void Insert(DocumentUri documentUri, int offset, string text, bool recordsEdit = false)
	{
		string before = _texts[documentUri];
		_texts[documentUri] = before.Insert(offset, text);

		History.HandleTextChanged(documentUri, new TextChange(offset, RemovedLength: 0, InsertedLength: text.Length));

		if (recordsEdit)
			History.RecordEdit(AtOffset(documentUri, offset + text.Length), Snapshot(documentUri));
	}

	/// <summary>Removes text: the document changes, and the history is told.</summary>
	internal void Remove(DocumentUri documentUri, int offset, int length)
	{
		_texts[documentUri] = _texts[documentUri].Remove(offset, length);
		History.HandleTextChanged(documentUri, new TextChange(offset, RemovedLength: length, InsertedLength: 0));
	}

	/// <summary>
	/// Overwrites the first character of a line, so the edit list gets a place one character into the line,
	/// and no other offset of the text moves.
	/// </summary>
	internal void Edit(DocumentUri documentUri, int line)
	{
		int offset = line * LineWidth;

		_texts[documentUri] = _texts[documentUri].Remove(offset, 1).Insert(offset, "x");

		History.HandleTextChanged(documentUri, new TextChange(offset, RemovedLength: 1, InsertedLength: 1));
		History.RecordEdit(AtOffset(documentUri, offset + 1), Snapshot(documentUri));
	}

	/// <summary>Runs Back from a location and completes the step, as a host does once it showed the place.</summary>
	/// <returns>The place that Back led to, or <see langword="null"/> when there was none.</returns>
	internal NavigationLocation? GoBack(NavigationLocation here) => Complete(History.BeginBack(here));

	internal NavigationLocation? GoForward(NavigationLocation here) => Complete(History.BeginForward(here));

	internal NavigationLocation? GoToPreviousEdit(NavigationLocation here) => Complete(History.BeginPreviousEdit(here, Snapshot(here.DocumentUri!)));

	internal NavigationLocation? GoToNextEdit(NavigationLocation here) => Complete(History.BeginNextEdit(here, Snapshot(here.DocumentUri!)));

	/// <summary>Goes back as far as the history goes, and lists the places it passed.</summary>
	internal List<NavigationLocation> GoBackToTheEnd(NavigationLocation here)
	{
		List<NavigationLocation> places = [];

		while (GoBack(here) is { } place)
		{
			places.Add(place);
			here = place;
		}

		return places;
	}

	private DocumentUri Add(DocumentUri documentUri, int lineCount)
	{
		_texts[documentUri] = string.Concat(Enumerable.Range(0, lineCount).Select(line => $"line {line:000}\n"));
		return documentUri;
	}

	private static NavigationLocation? Complete(NavigationStep? step)
	{
		if (step is null)
			return null;

		using (step)
		{
			NavigationLocation? target = step.Target;
			step.Complete();

			return target;
		}
	}
}
