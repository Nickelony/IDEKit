using System.IO;
using System.Runtime.CompilerServices;
using Nickelony.CodeKit.Editor.FindReplace;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.FileSearch;

namespace Nickelony.Samples;

/// <summary>
/// Finds and replaces text in the active document and in the files of the folder, with the options of the find bar.
/// </summary>
internal sealed class SampleFindAndReplace
{
	private readonly SampleFiles _files;
	private readonly SampleDocuments _documents;
	private readonly SampleTabs _tabs;
	private readonly SamplePanels _panels;
	private readonly SampleStatusBar _statusBar;
	private readonly SampleEdits _edits;
	private readonly SampleQueries _queries;
	private readonly ConditionalWeakTable<SamplePane, object> _followed = [];

	private CancellationTokenSource? _filesSearch;

	/// <param name="files">The open folder that a search over the files covers, without its state folder.</param>
	/// <param name="documents">The store that a replacement in the files changes.</param>
	/// <param name="tabs">Holds the document a search runs in and the text of the open ones.</param>
	/// <param name="panels">Lists the matches of a search.</param>
	/// <param name="statusBar">Receives what each search found.</param>
	/// <param name="edits">Publishes the text that a replacement changed.</param>
	/// <param name="queries">Reads the selection that a find leaves.</param>
	internal SampleFindAndReplace(
		SampleFiles files,
		SampleDocuments documents,
		SampleTabs tabs,
		SamplePanels panels,
		SampleStatusBar statusBar,
		SampleEdits edits,
		SampleQueries queries
	)
	{
		_files = files;
		_documents = documents;
		_tabs = tabs;
		_panels = panels;
		_statusBar = statusBar;
		_edits = edits;
		_queries = queries;

		// A pane that opens later brings a find bar of its own, which edits the search every command takes.
		tabs.TabsChanged += (_, _) => FollowBars();
	}

	/// <summary>
	/// What the find commands look for when a run names no search, which the find bar of a pane edits.
	/// </summary>
	internal SampleSearchOptions Search { get; set; } = new(string.Empty);

	/// <summary>The text that replaces every match when a run names none.</summary>
	internal string ReplaceText { get; set; } = string.Empty;

	/// <summary>
	/// Asks whether to replace in the listed number of files; the window shows the question,
	/// and without one every replacement goes ahead.
	/// </summary>
	/// <remarks>
	/// The parameters are the number of files and the number of matches. Only a replacement that takes its search
	/// and its replacement from the find bar asks.
	/// </remarks>
	internal Func<int, int, Task<bool>> ConfirmReplaceInFilesAsync { get; set; } = (_, _) => Task.FromResult(true);

	/// <summary>
	/// Opens the find bar of the active pane on <see cref="Search"/>, and shows its replace box for a replacement.
	/// </summary>
	internal void OpenBar(bool showReplace) => _tabs.RequirePane().Session.Search.OpenBar(Search, ReplaceText, showReplace);

	/// <summary>
	/// Selects the next match of <see cref="Search"/> in the active pane and reports whether one exists.
	/// </summary>
	internal bool FindNext() => _tabs.ActivePane is { } pane && SelectMatch(pane, Search, forward: true);

	/// <summary>
	/// Selects the previous match of <see cref="Search"/> in the active pane and reports whether one exists.
	/// </summary>
	internal bool FindPrevious() => _tabs.ActivePane is { } pane && SelectMatch(pane, Search, forward: false);

	/// <summary>
	/// Lists every match of <see cref="Search"/> in the active pane in <see cref="SamplePanels.SearchResults"/>.
	/// </summary>
	internal void FindAll()
	{
		if (_tabs.ActivePane is { } pane)
			ListMatches(pane, Search);
	}

	/// <summary>
	/// Lists every match of <see cref="Search"/> in every file of the folder, reading an open document from its editor.
	/// </summary>
	internal async Task FindInFilesAsync()
	{
		if (Search.FindText.Length == 0)
			_statusBar.Report("Type what to find in the find bar first");
		else
			await ListMatchesInFilesAsync(Search, include: null, exclude: null);
	}

	/// <summary>
	/// Replaces every match of <see cref="Search"/> in every file of the folder with <see cref="ReplaceText"/>
	/// after the user confirmed, and leaves an open document unsaved.
	/// </summary>
	internal async Task ReplaceInFilesAsync()
	{
		if (Search.FindText.Length == 0)
			_statusBar.Report("Type what to find in the find bar first");
		else
			await ReplaceInFilesAsync(new ReplaceInFilesArguments());
	}

	/// <summary>
	/// Replaces every match of <see cref="Search"/> in the active pane with <see cref="ReplaceText"/> as one undo step.
	/// </summary>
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

				Search = new SampleSearchOptions(
					FindText: query.Text,
					UseRegex: query.UseRegex,
					MatchCase: query.MatchCase,
					MatchWholeWord: query.MatchWholeWord
				);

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

		SampleQueries.ValidateNonNegative(arguments.MaxCount, "maxCount");

		return SampleQueries.ReadLocations(ListMatches(pane, search), _panels.SearchResultLines, arguments.MaxCount);
	}

	internal async Task<LocationsReading> FindInFilesAsync(FindInFilesArguments arguments)
	{
		SampleSearchOptions search = RequireSearch(arguments.Search);
		SampleQueries.ValidateNonNegative(arguments.MaxCount, "maxCount");

		IReadOnlyList<SampleLocation> rows = await ListMatchesInFilesAsync(search, arguments.Include, arguments.Exclude);

		return SampleQueries.ReadLocations(rows, _panels.SearchResultLines, arguments.MaxCount);
	}

	/// <summary>
	/// Replaces every match in the files of the folder, one change for each file through the document store.
	/// </summary>
	/// <remarks>
	/// An open document is replaced in its editor as one undo step and stays unsaved, and a file that no tab shows is saved.
	/// A run that passes neither the search nor the replacement takes both from the find bar
	/// and asks first, because the user starts it from a menu; a run that passes either was approved with the command,
	/// as the agent bridge asks. A search that stopped at one of its limits, or that left out a file because a match
	/// attempt ran past its time limit, refuses the replacement, because those files would stay as they were.
	/// </remarks>
	internal async Task<ReplacedInFiles> ReplaceInFilesAsync(ReplaceInFilesArguments arguments)
	{
		SampleSearchOptions search = RequireSearch(arguments.Search);
		string replacement = arguments.ReplacementText ?? ReplaceText;
		FileSearchQuery query = CreateQuery(search, arguments.Include, arguments.Exclude);

		FileSearchHandle handle = FileSearchOperations.StartSearch(_files.RootFolderPath, query, CreateOptions());
		List<FileSearchFileMatch> found = [];

		await foreach (FileSearchFileMatch file in handle.Files)
			found.Add(file);

		FileSearchResult result = await handle.Completion;

		// A search that stopped at a limit lists only the files it reached, so a replacement over them would leave the others as they were
		// while the confirmation and the report count the files found.
		if (result.Truncated)
		{
			throw new CommandUnavailableException(
				$"The search for '{search.FindText}' stopped at its limit of {query.MaxMatches} matches or {query.MaxMatchedFiles} files, so a replacement would miss files. Narrow the search with include globs."
			);
		}

		// Truncated covers only the two limits: a file that a match attempt timed out in is left out of the list too.
		if (result.Progress.FilesTimedOut > 0)
		{
			throw new CommandUnavailableException(
				$"The search for '{search.FindText}' ran past its time limit in {result.Progress.FilesTimedOut} file(s), so a replacement would miss them. Simplify the pattern or narrow the search with include globs."
			);
		}

		FileSearchFileMatch[] files = [.. found.OrderBy(file => file.FilePath, StringComparer.Ordinal)];
		int matches = files.Sum(file => file.Matches.Count);

		if (files.Length == 0)
		{
			_statusBar.Report($"No match for '{search.FindText}' in the files");
			return new ReplacedInFiles(FileCount: 0, Replacements: 0);
		}

		if (arguments.Search is null && arguments.ReplacementText is null && !await ConfirmReplaceInFilesAsync(files.Length, matches))
		{
			_statusBar.Report("Replace in files canceled");
			return new ReplacedInFiles(FileCount: 0, Replacements: 0, Canceled: true);
		}

		List<TextDocumentEdit> documentEdits = [];

		foreach (FileSearchFileMatch file in files)
		{
			// The store holds the text a view published, and the plan addresses that text, so a view that holds typed text publishes it first.
			await _documents.PublishAsync(file.FilePath);

			string text = await _documents.OpenAsync(file.FilePath);

			IReadOnlyList<FileSearchEdit> edits = FileSearchOperations.PlanReplacement(text, query, replacement);

			if (edits.Count > 0)
			{
				documentEdits.Add(
					new TextDocumentEdit(
						SampleDocuments.UriOf(file.FilePath),

						[
							.. edits.Select(edit => new TextEdit(
								new TextPositionRange(new TextPosition(edit.Line, edit.Character), new TextPosition(edit.EndLine, edit.EndCharacter)),
								edit.NewText
							)),
						]
					)
				);
			}
		}

		int changed = documentEdits.Count > 0 ? await _documents.ApplyEditAsync(new WorkspaceEdit(documentEdits)) : 0;

		// A file that was opened only to plan keeps no tracking when nothing changed it.
		foreach (FileSearchFileMatch file in files)
			await _documents.CloseAsync(file.FilePath);

		int replacements = documentEdits.Sum(documentEdit => documentEdit.TextEdits.Count);

		_statusBar.Report($"Replaced {replacements} match(es) in {changed} file(s)");

		return new ReplacedInFiles(FileCount: changed, replacements);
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

	private async Task<IReadOnlyList<SampleLocation>> ListMatchesInFilesAsync(
		SampleSearchOptions search,
		IReadOnlyList<string>? include,
		IReadOnlyList<string>? exclude
	)
	{
		FileSearchQuery query = CreateQuery(search, include, exclude);

		// A newer search replaces this one, so its rows never mix into the list of the newer search.
		_filesSearch?.Cancel();
		using var cancellation = new CancellationTokenSource();
		_filesSearch = cancellation;
		List<FileSearchFileMatch> found = [];

		_panels.BeginSearchResults();
		_statusBar.Report($"Searching '{search.FindText}'...");

		FileSearchResult result;

		try
		{
			FileSearchHandle handle = FileSearchOperations.StartSearch(
				rootFolderPath: _files.RootFolderPath,
				query,
				options: CreateOptions(),
				cancellationToken: cancellation.Token
			);

			// The loop runs on the UI thread, so the panel and the status bar need no marshaling, and a file the search found before a newer
			// search canceled it is dropped here and never reaches the list of the newer one.
			await foreach (FileSearchFileMatch file in handle.Files)
			{
				cancellation.Token.ThrowIfCancellationRequested();

				found.Add(file);

				_panels.AddSearchFile(file);
				FileSearchProgress totals = handle.Progress;

				_statusBar.Report(
					$"Searching '{search.FindText}': {totals.Matches} match(es) in {totals.MatchedFiles} file(s), {totals.FilesSearched} searched"
				);
			}

			result = await handle.Completion;
		}
		catch (OperationCanceledException)
		{
			return _panels.SearchResults;
		}
		finally
		{
			if (ReferenceEquals(_filesSearch, cancellation))
				_filesSearch = null;
		}

		_panels.BeginSearchResults();

		foreach (FileSearchFileMatch file in found.OrderBy(file => file.FilePath, StringComparer.Ordinal))
			_panels.AddSearchFile(file);

		_panels.EndSearchResults(_tabs.Panes.ReadText);

		int matches = result.Progress.Matches;

		_statusBar.Report(
			$"{matches} match(es) for '{search.FindText}' in {result.Progress.MatchedFiles} file(s){(result.Truncated ? ", the search stopped at its limit" : string.Empty)}"
		);

		return _panels.SearchResults;
	}

	// The state folder changes with every save of the sample's own state, and .git holds objects, so neither is searched by default.
	private FileSearchQuery CreateQuery(SampleSearchOptions search, IReadOnlyList<string>? include, IReadOnlyList<string>? exclude)
	{
		var query = new FileSearchQuery(search.FindText)
		{
			UseRegex = search.UseRegex,
			MatchCase = search.MatchCase,
			MatchWholeWord = search.MatchWholeWord,
			IncludeGlobs = include ?? [],
			ExcludeGlobs = exclude ?? [".git", SampleFiles.StateFolderName],
			PathComparison = SampleDocuments.PathComparison,
		};

		if (query.Validate() is { } reason)
			throw new CommandUnavailableException($"The search pattern is not valid: {reason}");

		return query;
	}

	// An editor allows its text only on the UI thread, so the text of every open document is copied before the search starts on a pool thread.
	private FileSearchOptions CreateOptions()
	{
		var texts = new Dictionary<string, string>(SampleDocuments.PathComparer);

		foreach (SamplePane pane in _tabs.Panes)
			texts.TryAdd(pane.FilePath, pane.Editor.Text);

		return new FileSearchOptions { GetUnsavedText = path => texts.GetValueOrDefault(path), NoBomEncodings = SampleEncodings.Candidates };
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
}
