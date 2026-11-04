using System.IO;
using System.Text.RegularExpressions;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.Commands;
using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.Samples;

// Find and replace over the active document and over the files of the folder.
internal sealed partial class SampleWorkbench
{
	/// <summary>What the find commands look for when a run names no search, which the find and replace window edits.</summary>
	internal SampleSearchOptions Search { get; set; } = new(string.Empty);

	/// <summary>The text that replaces every match when a run names none.</summary>
	internal string ReplaceText { get; set; } = string.Empty;

	/// <summary>Selects the next match of <see cref="Search"/> in the active pane and reports whether one exists.</summary>
	internal bool FindNext() => ActivePane is { } pane && SelectMatch(pane, Search, forward: true);

	/// <summary>Selects the previous match of <see cref="Search"/> in the active pane and reports whether one exists.</summary>
	internal bool FindPrevious() => ActivePane is { } pane && SelectMatch(pane, Search, forward: false);

	/// <summary>Lists every match of <see cref="Search"/> in the active pane in <see cref="SamplePanels.SearchResults"/>.</summary>
	internal void FindAll()
	{
		if (ActivePane is { } pane)
			ListMatches(pane, Search);
	}

	/// <summary>Lists every match of <see cref="Search"/> in every file of the folder, reading an open document from its editor.</summary>
	internal void FindInFiles()
	{
		if (Search.FindText.Length == 0)
			Report("Type what to find in the find and replace window first");
		else
			ListMatchesInFiles(Search);
	}

	/// <summary>Replaces every match of <see cref="Search"/> in the active pane with <see cref="ReplaceText"/> as one undo step.</summary>
	internal void ReplaceAll()
	{
		if (ActivePane is { } pane)
			ReplaceMatches(pane, Search, ReplaceText);
	}

	private SelectionReading FindNext(FindArguments arguments) => SelectMatch(arguments, forward: true);

	private SelectionReading FindPrevious(FindArguments arguments) => SelectMatch(arguments, forward: false);

	private SelectionReading SelectMatch(FindArguments arguments, bool forward)
	{
		SamplePane pane = RequireDocument(arguments.Path);
		SampleSearchOptions search = RequireSearch(arguments.Search);

		if (!Searching(() => SelectMatch(pane, search, forward)))
			throw new CommandUnavailableException($"No match for '{search.FindText}' in {pane.Title}.");

		return ReadSelection(new ReadSelectionArguments(pane.FilePath));
	}

	private LocationsReading FindAll(FindAllArguments arguments)
	{
		SamplePane pane = RequireDocument(arguments.Path);
		SampleSearchOptions search = RequireSearch(arguments.Search);
		RequireNonNegative(arguments.MaxCount, "maxCount");

		return ReadLocations(Searching(() => ListMatches(pane, search)), arguments.MaxCount);
	}

	private LocationsReading FindInFiles(FindInFilesArguments arguments)
	{
		SampleSearchOptions search = RequireSearch(arguments.Search);
		RequireNonNegative(arguments.MaxCount, "maxCount");

		return ReadLocations(Searching(() => ListMatchesInFiles(search)), arguments.MaxCount);
	}

	private async Task<ReplacedText> ReplaceAllAsync(ReplaceAllArguments arguments)
	{
		SamplePane pane = RequireDocument(arguments.Path);
		SampleSearchOptions search = RequireSearch(arguments.Search);
		string replacement = arguments.ReplacementText ?? ReplaceText;

		int count = Searching(() => ReplaceMatches(pane, search, replacement));
		ChangedDocument changed = await PublishChangeAsync(pane);

		return new ReplacedText(changed.Path, count, changed.Version, changed.TextLength);
	}

	private bool SelectMatch(SamplePane pane, SampleSearchOptions search, bool forward)
	{
		bool found = forward ? pane.Session.Search.FindNext(search) : pane.Session.Search.FindPrevious(search);

		Report(found ? $"Found '{search.FindText}'" : $"No match for '{search.FindText}'");

		return found;
	}

	private IReadOnlyList<SampleLocation> ListMatches(SamplePane pane, SampleSearchOptions search)
	{
		IReadOnlyList<TextRange> matches = pane.Session.Search.FindAll(search);

		Panels.ShowSearchResults([(pane.FilePath, pane.Editor.Text, matches)]);
		Report($"{matches.Count} match(es) for '{search.FindText}'");

		return Panels.SearchResults;
	}

	private IReadOnlyList<SampleLocation> ListMatchesInFiles(SampleSearchOptions search)
	{
		List<(string Path, string Text, IReadOnlyList<TextRange> Matches)> files = [];

		foreach (
			string path in Directory.EnumerateFiles(Files.Root, "*", SearchOption.AllDirectories).Where(IsSearchable).Order(StringComparer.Ordinal)
		)
		{
			if (ReadText(path) is not { } text)
				continue;

			IReadOnlyList<TextRange> matches = SampleSearch.FindAll(text, search);

			if (matches.Count > 0)
				files.Add((path, text, matches));
		}

		Panels.ShowSearchResults(files);
		Report($"{files.Sum(file => file.Matches.Count)} match(es) for '{search.FindText}' in {files.Count} file(s)");

		return Panels.SearchResults;
	}

	private int ReplaceMatches(SamplePane pane, SampleSearchOptions search, string replacement)
	{
		int count = pane.Session.Search.ReplaceAll(search, replacement);

		Report($"Replaced {count} match(es)");

		return count;
	}

	// A run that names no search takes the one of the find and replace window, and a search for no text finds nothing, so it is refused.
	private SampleSearchOptions RequireSearch(SampleSearchOptions? requested)
	{
		SampleSearchOptions search = requested ?? Search;

		if (search.FindText.Length == 0)
			throw new CommandUnavailableException("There is nothing to find. Pass search.findText, or type the text in the find and replace window.");

		return search;
	}

	// A pattern that backtracks past the timeout of the search ends the run as unavailable with the reason, and not as a fault of the sample.
	private static T Searching<T>(Func<T> search)
	{
		try
		{
			return search();
		}
		catch (RegexMatchTimeoutException)
		{
			throw new CommandUnavailableException("The search took too long. Use a simpler pattern.");
		}
	}

	// The rows of a list of the window, read back as the answer of the command that filled the list, each with its position and its line.
	private LocationsReading ReadLocations(IReadOnlyList<SampleLocation> rows, int maxCount)
	{
		Dictionary<string, TextLineMap> maps = new(SampleDocuments.PathComparer);
		List<LocationReading> readings = [];

		foreach (SampleLocation row in rows.Take(maxCount))
		{
			if (!maps.TryGetValue(row.DocumentId, out TextLineMap? map))
				maps[row.DocumentId] = map = TextLineMap.Build(ReadText(row.DocumentId));

			SamplePosition start = PositionAt(map, row.Range.Offset);

			readings.Add(
				new LocationReading(
					row.DocumentId,
					row.Range.Offset,
					row.Range.Length,
					start,
					PositionAt(map, row.Range.EndOffset),
					map.GetLineText(start.LineIndex).Trim()
				)
			);
		}

		return new LocationsReading(rows.Count, rows.Select(row => row.DocumentId).Distinct(SampleDocuments.PathComparer).Count(), rows.Count > maxCount, readings);
	}

	private static bool IsSearchable(string path) =>
		SampleFiles.KindOf(path) != SampleDocumentKind.PlainText || Path.GetExtension(path).Equals(".txt", StringComparison.OrdinalIgnoreCase);
}
