using System.IO;
using System.Text.RegularExpressions;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.Commands;

namespace Nickelony.Samples;

/// <summary>Finds and replaces text in the active document and in the files of the folder, with the options of the find and replace window.</summary>
internal sealed class SampleFindAndReplace
{
	private readonly SampleFiles _files;
	private readonly SampleTabs _tabs;
	private readonly SamplePanels _panels;
	private readonly SampleStatusBar _statusBar;
	private readonly SampleEdits _edits;
	private readonly SampleQueries _queries;

	/// <param name="files">The open folder that a search over the files covers, without its state folder.</param>
	/// <param name="tabs">Holds the document a search runs in and the text of the open ones.</param>
	/// <param name="panels">Lists the matches of a search.</param>
	/// <param name="statusBar">Receives what each search found.</param>
	/// <param name="edits">Publishes the text that a replacement changed.</param>
	/// <param name="queries">Reads the selection that a find leaves.</param>
	internal SampleFindAndReplace(
		SampleFiles files,
		SampleTabs tabs,
		SamplePanels panels,
		SampleStatusBar statusBar,
		SampleEdits edits,
		SampleQueries queries
	)
	{
		_files = files;
		_tabs = tabs;
		_panels = panels;
		_statusBar = statusBar;
		_edits = edits;
		_queries = queries;
	}

	/// <summary>What the find commands look for when a run names no search, which the find and replace window edits.</summary>
	internal SampleSearchOptions Search { get; set; } = new(string.Empty);

	/// <summary>The text that replaces every match when a run names none.</summary>
	internal string ReplaceText { get; set; } = string.Empty;

	/// <summary>Selects the next match of <see cref="Search"/> in the active pane and reports whether one exists.</summary>
	internal bool FindNext() => _tabs.ActivePane is { } pane && SelectMatch(pane, Search, forward: true);

	/// <summary>Selects the previous match of <see cref="Search"/> in the active pane and reports whether one exists.</summary>
	internal bool FindPrevious() => _tabs.ActivePane is { } pane && SelectMatch(pane, Search, forward: false);

	/// <summary>Lists every match of <see cref="Search"/> in the active pane in <see cref="SamplePanels.SearchResults"/>.</summary>
	internal void FindAll()
	{
		if (_tabs.ActivePane is { } pane)
			ListMatches(pane, Search);
	}

	/// <summary>Lists every match of <see cref="Search"/> in every file of the folder, reading an open document from its editor.</summary>
	internal void FindInFiles()
	{
		if (Search.FindText.Length == 0)
			_statusBar.Report("Type what to find in the find and replace window first");
		else
			ListMatchesInFiles(Search);
	}

	/// <summary>Replaces every match of <see cref="Search"/> in the active pane with <see cref="ReplaceText"/> as one undo step.</summary>
	internal void ReplaceAll()
	{
		if (_tabs.ActivePane is { } pane)
			ReplaceMatches(pane, Search, ReplaceText);
	}

	internal SelectionReading FindNext(FindArguments arguments) => SelectMatch(arguments, forward: true);

	internal SelectionReading FindPrevious(FindArguments arguments) => SelectMatch(arguments, forward: false);

	internal LocationsReading FindAll(FindAllArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);
		SampleSearchOptions search = RequireSearch(arguments.Search);

		SampleQueries.RequireNonNegative(arguments.MaxCount, "maxCount");

		return SampleQueries.ReadLocations(Searching(() => ListMatches(pane, search)), _panels.SearchResultLines, arguments.MaxCount);
	}

	internal LocationsReading FindInFiles(FindInFilesArguments arguments)
	{
		SampleSearchOptions search = RequireSearch(arguments.Search);
		SampleQueries.RequireNonNegative(arguments.MaxCount, "maxCount");

		return SampleQueries.ReadLocations(Searching(() => ListMatchesInFiles(search)), _panels.SearchResultLines, arguments.MaxCount);
	}

	internal async Task<ReplacedText> ReplaceAllAsync(ReplaceAllArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);
		SampleSearchOptions search = RequireSearch(arguments.Search);
		string replacement = arguments.ReplacementText ?? ReplaceText;

		int count = Searching(() => ReplaceMatches(pane, search, replacement));
		ChangedDocument changed = await _edits.PublishChangeAsync(pane);

		return new ReplacedText(Path: changed.Path, Replacements: count, Version: changed.Version, TextLength: changed.TextLength);
	}

	private SelectionReading SelectMatch(FindArguments arguments, bool forward)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);
		SampleSearchOptions search = RequireSearch(arguments.Search);

		if (!Searching(() => SelectMatch(pane, search, forward)))
			throw new CommandUnavailableException($"No match for '{search.FindText}' in {pane.Title}.");

		return _queries.ReadSelection(new ReadSelectionArguments(pane.FilePath));
	}

	private bool SelectMatch(SamplePane pane, SampleSearchOptions search, bool forward)
	{
		bool found = forward ? pane.Session.Search.FindNext(search) : pane.Session.Search.FindPrevious(search);

		_statusBar.Report(found ? $"Found '{search.FindText}'" : $"No match for '{search.FindText}'");

		return found;
	}

	private IReadOnlyList<SampleLocation> ListMatches(SamplePane pane, SampleSearchOptions search)
	{
		IReadOnlyList<TextRange> matches = pane.Session.Search.FindAll(search);

		_panels.ShowSearchResults([(pane.FilePath, pane.Editor.Text, matches)]);
		_statusBar.Report($"{matches.Count} match(es) for '{search.FindText}'");

		return _panels.SearchResults;
	}

	private IReadOnlyList<SampleLocation> ListMatchesInFiles(SampleSearchOptions search)
	{
		List<(string Path, string Text, IReadOnlyList<TextRange> Matches)> files = [];

		foreach (
			string path in Directory
				.EnumerateFiles(_files.Root, "*", SearchOption.AllDirectories)
				.Where(path => IsSearchable(path) && !_files.IsInStateFolder(path))
				.Order(StringComparer.Ordinal)
		)
		{
			if (_tabs.Panes.ReadText(path) is not { } text)
				continue;

			IReadOnlyList<TextRange> matches = SampleSearch.FindAll(text, search);

			if (matches.Count > 0)
				files.Add((path, text, matches));
		}

		_panels.ShowSearchResults(files);
		_statusBar.Report($"{files.Sum(file => file.Matches.Count)} match(es) for '{search.FindText}' in {files.Count} file(s)");

		return _panels.SearchResults;
	}

	private int ReplaceMatches(SamplePane pane, SampleSearchOptions search, string replacement)
	{
		int count = pane.Session.Search.ReplaceAll(search, replacement);

		_statusBar.Report($"Replaced {count} match(es)");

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

	private static bool IsSearchable(string path) =>
		SampleFiles.KindOf(path) != SampleDocumentKind.PlainText || Path.GetExtension(path).Equals(".txt", StringComparison.OrdinalIgnoreCase);
}
