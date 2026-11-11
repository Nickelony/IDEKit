using System.IO;
using System.Runtime.CompilerServices;
using Nickelony.CodeKit.Editor.FindReplace;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.Commands;

namespace Nickelony.Samples;

/// <summary>Finds and replaces text in the active document and in the files of the folder, with the options of the find bar.</summary>
internal sealed class SampleFindAndReplace
{
	private readonly SampleFiles _files;
	private readonly SampleTabs _tabs;
	private readonly SamplePanels _panels;
	private readonly SampleStatusBar _statusBar;
	private readonly SampleEdits _edits;
	private readonly SampleQueries _queries;
	private readonly ConditionalWeakTable<SamplePane, object> _followed = new();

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

		// A pane that opens later brings a find bar of its own, which edits the search every command takes.
		tabs.TabsChanged += (_, _) => FollowBars();
	}

	/// <summary>What the find commands look for when a run names no search, which the find bar of a pane edits.</summary>
	internal SampleSearchOptions Search { get; set; } = new(string.Empty);

	/// <summary>The text that replaces every match when a run names none.</summary>
	internal string ReplaceText { get; set; } = string.Empty;

	/// <summary>Opens the find bar of the active pane on <see cref="Search"/>, and shows its replace box for a replacement.</summary>
	internal void OpenBar(bool showReplace) => _tabs.RequirePane().Session.Search.OpenBar(Search, ReplaceText, showReplace);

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
			_statusBar.Report("Type what to find in the find bar first");
		else
			ListMatchesInFiles(Search);
	}

	/// <summary>Replaces every match of <see cref="Search"/> in the active pane with <see cref="ReplaceText"/> as one undo step.</summary>
	internal void ReplaceAll()
	{
		if (_tabs.ActivePane is { } pane)
			ReplaceMatches(pane, Search, ReplaceText);
	}

	private void FollowBars()
	{
		foreach (SamplePane pane in _tabs.Panes.Where(pane => _followed.TryAdd(pane, pane)))
		{
			var bar = pane.Session.Search.Bar;

			bar.InputChanged += (_, _) =>
			{
				FindQuery query = bar.Query;

				Search = new SampleSearchOptions(FindText: query.Text, UseRegex: query.UseRegex, MatchCase: query.MatchCase, MatchWholeWord: query.MatchWholeWord);
				ReplaceText = bar.ReplaceText;
			};
		}
	}

	internal SelectionReading FindNext(FindArguments arguments) => SelectMatch(arguments, forward: true);

	internal SelectionReading FindPrevious(FindArguments arguments) => SelectMatch(arguments, forward: false);

	internal LocationsReading FindAll(FindAllArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);
		SampleSearchOptions search = RequireSearch(arguments.Search);

		SampleQueries.RequireNonNegative(arguments.MaxCount, "maxCount");

		return SampleQueries.ReadLocations(ListMatches(pane, search), _panels.SearchResultLines, arguments.MaxCount);
	}

	internal LocationsReading FindInFiles(FindInFilesArguments arguments)
	{
		SampleSearchOptions search = RequireSearch(arguments.Search);
		SampleQueries.RequireNonNegative(arguments.MaxCount, "maxCount");

		return SampleQueries.ReadLocations(ListMatchesInFiles(search), _panels.SearchResultLines, arguments.MaxCount);
	}

	internal async Task<ReplacedText> ReplaceAllAsync(ReplaceAllArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);
		SampleSearchOptions search = RequireSearch(arguments.Search);
		string replacement = arguments.ReplacementText ?? ReplaceText;

		int count = ReplaceMatches(pane, search, replacement);
		ChangedDocument changed = await _edits.PublishChangeAsync(pane);

		return new ReplacedText(Path: changed.Path, Replacements: count, Version: changed.Version, TextLength: changed.TextLength);
	}

	private SelectionReading SelectMatch(FindArguments arguments, bool forward)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);
		SampleSearchOptions search = RequireSearch(arguments.Search);

		if (!SelectMatch(pane, search, forward))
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

	// A run that names no search takes the one of the find bar, and a search for no text finds nothing, so it is refused.
	private SampleSearchOptions RequireSearch(SampleSearchOptions? requested)
	{
		SampleSearchOptions search = requested ?? Search;

		if (search.FindText.Length == 0)
			throw new CommandUnavailableException("There is nothing to find. Pass search.findText, or type the text in the find bar.");

		return search;
	}

	private static bool IsSearchable(string path) =>
		SampleFiles.KindOf(path) != SampleDocumentKind.PlainText || Path.GetExtension(path).Equals(".txt", StringComparison.OrdinalIgnoreCase);
}
