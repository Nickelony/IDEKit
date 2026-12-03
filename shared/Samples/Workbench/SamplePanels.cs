using System.Diagnostics;
using System.IO;
using Nickelony.CodeKit.Editor.Problems;
using Nickelony.CodeKit.Editor.Tasks;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Hierarchy;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Hierarchy;
using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.FileSearch;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.Tasks;
#if AVALONIA
using AvaloniaEdit.Document;
#else
using ICSharpCode.AvalonEdit.Document;
#endif

namespace Nickelony.Samples;

/// <summary>
/// The rows of the lists of a window: the outline and the problems of the active pane, and what the last
/// searches found.
/// </summary>
/// <remarks>
/// Each window shows the rows in list controls of its toolkit and hands a chosen
/// row to <see cref="SampleTabs.NavigateToAsync"/>, which opens the file of a row that no tab shows.
/// </remarks>
internal sealed class SamplePanels
{
	private static readonly TimeSpan s_searchPublishInterval = TimeSpan.FromMilliseconds(100);

	private readonly string _rootFolderPath;
	private readonly List<SampleLocation> _searchMatches = [];
	private readonly List<(string Path, SampleLocation Header, List<SampleLocation> Rows)> _searchGroups = [];
	private readonly Dictionary<string, TextLineMap> _searchLines = new(SampleDocuments.PathComparer);
	private readonly Stopwatch _searchPublishClock = Stopwatch.StartNew();

	private TimeSpan _lastSearchPublish;
	private Func<string, string?>? _hierarchyReadText;

	private readonly ProblemTracker _problemTracker = new(
		new ProblemTrackerOptions { Grouping = [ProblemGroupKind.Source, ProblemGroupKind.Document], IdentityPolicy = SampleDocuments.IdentityPolicy }
	);

	private readonly Dictionary<string, TextLineMap> _problemLines = new(SampleDocuments.PathComparer);
	private readonly Dictionary<string, TextLineMap> _taskProblemLines = new(SampleDocuments.PathComparer);

	private readonly HashSet<string> _taskNames = new(StringComparer.Ordinal);
	private readonly HashSet<string> _workspaceProblemPaths = new(SampleDocuments.PathComparer);

	private SamplePane? _active;
	private string _outlineFilter = string.Empty;

	/// <param name="rootFolderPath">The sample folder, which the rows name their files relative to.</param>
	internal SamplePanels(string rootFolderPath) => _rootFolderPath = rootFolderPath;

	/// <summary>Raised after <see cref="Outline"/> changed.</summary>
	internal event EventHandler? OutlineChanged;

	/// <summary>Raised after <see cref="Problems"/> changed.</summary>
	internal event EventHandler? ProblemsChanged;

	/// <summary>Raised after <see cref="References"/> changed.</summary>
	internal event EventHandler? ReferencesChanged;

	/// <summary>Raised after <see cref="Hierarchy"/> changed.</summary>
	internal event EventHandler? HierarchyChanged;

	/// <summary>Raised after <see cref="SearchResults"/> changed.</summary>
	internal event EventHandler? SearchResultsChanged;

	/// <summary>The symbols of the active pane, a child indented below its parent.</summary>
	internal IReadOnlyList<SampleLocation> Outline { get; private set; } = [];

	/// <summary>
	/// The diagnostics of the active pane and those a language server reported for files that no tab shows.
	/// </summary>
	/// <remarks>They are grouped by source and file in the order of <see cref="ProblemTracker"/> and cut by its filter.</remarks>
	internal IReadOnlyList<SampleLocation> Problems { get; private set; } = [];

	/// <summary>
	/// The tab title of the problems list: its counts of errors and warnings, and the number it shows
	/// of all when the filter hides some.
	/// </summary>
	internal string ProblemsTitle
	{
		get
		{
			ProblemCounts shown = _problemTracker.ShownCounts;
			int total = _problemTracker.TotalCounts.Total;

			if (total == 0)
				return "Problems";

			string counts =
				$"{shown.Errors} {(shown.Errors == 1 ? "error" : "errors")}, {shown.Warnings} {(shown.Warnings == 1 ? "warning" : "warnings")}";

			return shown.Total == total ? $"Problems ({counts})" : $"Problems ({counts}; {shown.Total} of {total} shown)";
		}
	}

	/// <summary>
	/// The text a problem must hold, ignoring case, to stay in <see cref="Problems"/>: in its message, code,
	/// source or file name.
	/// </summary>
	internal string ProblemFilterText
	{
		get => _problemTracker.Filter.Text ?? string.Empty;
		set
		{
			_problemTracker.SetFilter(new ProblemFilter { Text = value });
			RebuildProblems();
		}
	}

	/// <summary>The references the last search found, in open tabs and in files on disk.</summary>
	internal IReadOnlyList<SampleLocation> References { get; private set; } = [];

	/// <summary>The rows of the hierarchy the last hierarchy command opened, each child below its parent.</summary>
	internal IReadOnlyList<SampleLocation> Hierarchy { get; private set; } = [];

	/// <summary>The nodes behind the rows of <see cref="Hierarchy"/>, in the same order.</summary>
	internal IReadOnlyList<HierarchyNode> HierarchyNodes { get; private set; } = [];

	/// <summary>The rows of <see cref="Hierarchy"/> as a command reports them.</summary>
	internal HierarchyReading HierarchyReading { get; private set; } = new(0, []);

	/// <summary>The hierarchy the rows show, or <see langword="null"/> before a hierarchy command opened one.</summary>
	internal HierarchyTree? HierarchyTree { get; private set; }

	/// <summary>The matches the last find-all or find-in-files search found, one row for each match.</summary>
	internal IReadOnlyList<SampleLocation> SearchResults { get; private set; } = [];

	/// <summary>
	/// The rows a window lists for <see cref="SearchResults"/>: a header row for each file with its match count,
	/// and below it a row for each match of that file.
	/// </summary>
	internal IReadOnlyList<SampleLocation> SearchRows { get; private set; } = [];

	/// <summary>
	/// The line map of the text each row of <see cref="References"/> was found in, keyed by document id.
	/// </summary>
	internal IReadOnlyDictionary<string, TextLineMap> ReferenceLines { get; private set; } = new Dictionary<string, TextLineMap>();

	/// <summary>
	/// The line map of the text each row of <see cref="SearchResults"/> was found in, keyed by document id.
	/// </summary>
	internal IReadOnlyDictionary<string, TextLineMap> SearchResultLines { get; private set; } = new Dictionary<string, TextLineMap>();

	/// <summary>The text a symbol name must contain, ignoring case, to stay in <see cref="Outline"/>.</summary>
	internal string OutlineFilter
	{
		get => _outlineFilter;
		set
		{
			_outlineFilter = value;

			if (_active is not null)
				_active.Session.Language.Outline.Filter = value;
		}
	}

	/// <summary>
	/// Follows the outline and the problems of a new pane, and those of each language session it gets later.
	/// </summary>
	internal void Watch(SamplePane pane)
	{
		WatchLanguage(pane);

		// An edit moves the underlines, so the rows follow them to where their text is now.
		pane.Editor.TextChanged += (_, _) => RefreshProblemsOf(pane);

		// A new language session brings a new outline and new diagnostics, which the lists follow from then on.
		pane.Session.LanguageReplaced += (_, _) =>
		{
			WatchLanguage(pane);
			pane.Session.Language.Outline.Filter = _outlineFilter;
			RefreshProblemsOf(pane);
		};
	}

	/// <summary>
	/// Makes the lists show the outline and the problems of another pane, or nothing when no tab is open.
	/// </summary>
	internal void Follow(SamplePane? pane)
	{
		// The pane that stops being active lists its problems no more: a server's report names it again only while no tab shows it.
		if (_active is { } previous && previous != pane)
			_ = _problemTracker.RemoveDocumentProblems(SampleDocuments.UriOf(previous.FilePath));

		_active = pane;

		if (pane is null)
		{
			Outline = [];

			OutlineChanged?.Invoke(this, EventArgs.Empty);
			RebuildProblems();

			return;
		}

		// The filter applies to whichever outline is shown, and setting it raises the outline's change.
		pane.Session.Language.Outline.Filter = _outlineFilter;
		RefreshOutlineOf(pane);
		RefreshProblemsOf(pane);
	}

	/// <summary>Shows the references a search found and returns how many rows it shows.</summary>
	/// <param name="references">The references the language provider found.</param>
	/// <param name="readText">
	/// Returns the text of a document: the editor text of an open tab,
	/// the file on disk otherwise, or <see langword="null"/>.
	/// </param>
	internal int ShowReferences(IReadOnlyList<ReferenceLocation> references, Func<string, string?> readText)
	{
		List<SampleLocation> rows = [];
		Dictionary<string, TextLineMap> lines = new(SampleDocuments.PathComparer);

		foreach (
			IGrouping<string, ReferenceLocation> document in references.GroupBy(
				reference => reference.DocumentUri.LocalPath ?? reference.DocumentUri.ToString(),
				SampleDocuments.PathComparer
			)
		)
		{
			if (readText(document.Key) is not { } text)
				continue;

			var lineMap = TextLineMap.Build(text);

			foreach (ReferenceLocation reference in document)
			{
				if (lineMap.TryGetOffsetRange(reference.Range, out TextRange range))
				{
					rows.Add(CreateLineRow(document.Key, lineMap, range));
					lines[document.Key] = lineMap;
				}
			}
		}

		References = rows;
		ReferenceLines = lines;

		ReferencesChanged?.Invoke(this, EventArgs.Empty);

		return rows.Count;
	}

	/// <summary>Shows the matches of one search over texts the caller holds, grouped by the file they are in.</summary>
	internal void ShowSearchResults(IReadOnlyList<(string Path, string Text, IReadOnlyList<TextRange> Matches)> files)
	{
		BeginSearchResults();

		foreach ((string path, string text, IReadOnlyList<TextRange> matches) in files)
		{
			var lineMap = TextLineMap.Build(text);

			AddSearchFile(
				path,
				[.. matches.Select(match => (match, lineMap.GetPosition(match.Offset), lineMap.GetLineText(lineMap.GetPosition(match.Offset).Line)))],
				lineMap
			);
		}

		EndSearchResults(readText: _ => null);
	}

	/// <summary>Clears the search results, so a search that streams its files starts from an empty list.</summary>
	internal void BeginSearchResults()
	{
		_searchMatches.Clear();
		_searchGroups.Clear();
		_searchLines.Clear();

		PublishSearchResults();
	}

	/// <summary>
	/// Adds the matches a search streamed for one file; the windows are told at most every 100 milliseconds.
	/// </summary>
	internal void AddSearchFile(FileSearchFileMatch file)
	{
		AddSearchFile(
			file.FilePath,

			[
				.. file.Matches.Select(
					(FileSearchMatch match) =>
						(new TextRange(match.Offset, match.Length), new TextPosition(match.Line, match.Character), match.Preview)
				),
			],

			lines: null
		);

		if (_searchPublishClock.Elapsed - _lastSearchPublish >= s_searchPublishInterval)
			PublishSearchResults();
	}

	/// <summary>
	/// Ends a search: it gives every file the line map of its text, which commands that read positions need,
	/// and tells the windows.
	/// </summary>
	/// <param name="readText">
	/// Returns the text of a file that streamed its matches, or <see langword="null"/> when it cannot be read.
	/// </param>
	internal void EndSearchResults(Func<string, string?> readText)
	{
		foreach (string path in _searchGroups.Select(group => group.Path))
		{
			if (!_searchLines.ContainsKey(path) && readText(path) is { } text)
				_searchLines[path] = TextLineMap.Build(text);
		}

		PublishSearchResults();
	}

	private void AddSearchFile(string path, IReadOnlyList<(TextRange Range, TextPosition Start, string Preview)> matches, TextLineMap? lines)
	{
		if (lines is not null)
			_searchLines[path] = lines;

		List<SampleLocation> rows = [];
		string name = DisplayName(path);

		foreach ((TextRange range, TextPosition start, string preview) in matches)
		{
			string text = preview.Trim();

			_searchMatches.Add(new SampleLocation($"{name}:{start.Line + 1}:{start.Character + 1}  {text}", path, range));
			rows.Add(new SampleLocation($"    {start.Line + 1}:{start.Character + 1}  {text}", path, range));
		}

		_searchGroups.Add((path, new SampleLocation($"{name}  ({matches.Count})", path, default), rows));
	}

	private void PublishSearchResults()
	{
		SearchResults = [.. _searchMatches];
		SearchRows = [.. _searchGroups.SelectMany(group => group.Rows.Prepend(group.Header))];
		SearchResultLines = new Dictionary<string, TextLineMap>(_searchLines, SampleDocuments.PathComparer);

		_lastSearchPublish = _searchPublishClock.Elapsed;

		SearchResultsChanged?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>Shows a hierarchy and keeps the rows in step with it as its nodes load, expand and collapse.</summary>
	/// <param name="tree">The hierarchy to show, which replaces the one shown before.</param>
	/// <param name="readText">
	/// Returns the text of a document: the editor text of an open tab,
	/// the file on disk otherwise, or <see langword="null"/>.
	/// </param>
	/// <returns>The number of rows the panel shows.</returns>
	internal int ShowHierarchy(HierarchyTree tree, Func<string, string?> readText)
	{
		if (HierarchyTree is { } previous)
			previous.Changed -= OnHierarchyChanged;

		HierarchyTree = tree;

		_hierarchyReadText = readText;
		tree.Changed += OnHierarchyChanged;

		RefreshHierarchy();

		return Hierarchy.Count;
	}

	private void OnHierarchyChanged(object? sender, EventArgs e) => RefreshHierarchy();

	private void RefreshHierarchy()
	{
		if (HierarchyTree is not { } tree || _hierarchyReadText is not { } readText)
			return;

		List<SampleLocation> rows = [];
		List<HierarchyNode> nodes = [];
		List<HierarchyRowReading> readings = [];
		Dictionary<string, TextLineMap> lines = new(SampleDocuments.PathComparer);

		foreach (HierarchyNode node in tree.VisibleNodes)
		{
			(DocumentUri uri, TextPositionRange position) = HierarchyTarget(tree, node);
			string path = uri.LocalPath ?? uri.ToString();

			if (!lines.ContainsKey(path) && readText(path) is { } text)
				lines[path] = TextLineMap.Build(text);

			TextRange range = default;

			if (lines.TryGetValue(path, out TextLineMap? lineMap))
				lineMap.TryGetOffsetRange(position, out range);

			string state = HierarchyState(node);

			string? detail =
				node.Item.Detail is { Length: > 0 } detailText && !detailText.Contains(node.Item.Name, StringComparison.Ordinal) ? detailText : null;

			string mark = state switch
			{
				"expanded" => "[-]",
				"collapsed" => "[+]",
				"loading" => "[~]",
				_ => "[ ]",
			};

			rows.Add(
				new SampleLocation(
					$"{new string(' ', node.Depth * 3)}{mark} {node.Item.Name}{(detail is null ? string.Empty : $" {detail}")}  {DisplayName(path)}:{position.Start.Line + 1}",
					path,
					range
				)
			);

			nodes.Add(node);

			readings.Add(
				new HierarchyRowReading(
					Index: readings.Count,
					Depth: node.Depth,
					Name: node.Item.Name,
					detail,
					state,
					path,
					Start: new SamplePosition(position.Start.Line, position.Start.Character)
				)
			);
		}

		Hierarchy = rows;
		HierarchyNodes = nodes;
		HierarchyReading = new HierarchyReading(rows.Count, readings);

		HierarchyChanged?.Invoke(this, EventArgs.Empty);
	}

	// A call opens at its first call site, which lies in the document of the caller, and a node without a call opens at its name.
	private static (DocumentUri Document, TextPositionRange Range) HierarchyTarget(HierarchyTree tree, HierarchyNode node)
	{
		if (node.CallRanges.Count == 0)
			return (node.Item.DocumentUri, node.Item.SelectionRange);

		DocumentUri caller = tree.Direction == HierarchyDirection.OutgoingCalls && node.Parent is { } parent ? parent.Item.DocumentUri : node.Item.DocumentUri;

		return (caller, node.CallRanges[0]);
	}

	private static string HierarchyState(HierarchyNode node)
	{
		if (node.IsLoading)
			return "loading";

		if (node.Children is null)
			return "collapsed";

		return node.Children.Count == 0 ? "leaf"
			: node.IsExpanded ? "expanded"
			: "collapsed";
	}

	// A row that points into a line shows where it lies and the text of that line, the way a references list does.
	private SampleLocation CreateLineRow(string path, TextLineMap lineMap, TextRange range)
	{
		TextPosition start = lineMap.GetPosition(range.Offset);
		string line = lineMap.GetLineText(start.Line).Trim();

		return new SampleLocation($"{DisplayName(path)}:{start.Line + 1}:{start.Character + 1}  {line}", path, range);
	}

	// A file outside the sample folder keeps its full path.
	private string DisplayName(string path)
	{
		if (SampleDocuments.IsUntitled(path))
			return SampleDocuments.DisplayNameOf(path);

		return LocalPath.TryGetRelativePathWithSlashes(
			normalizedPath: path,
			normalizedFolder: _rootFolderPath,
			pathComparison: SampleDocuments.PathComparison,
			out string relativePath
		)
			? relativePath
			: path;
	}

	private void WatchLanguage(SamplePane pane)
	{
		pane.Session.Language.Outline.Changed += (_, _) => RefreshOutlineOf(pane);

		if (pane.Session.Language.Diagnostics is { } diagnostics)
			diagnostics.Changed += (_, _) => RefreshProblemsOf(pane);
	}

	private void RefreshOutlineOf(SamplePane pane)
	{
		if (pane != _active)
			return;

		List<SampleLocation> rows = [];
		AddSymbols(rows, pane, symbols: pane.Session.Language.Outline.Symbols, depth: 0);

		Outline = rows;
		OutlineChanged?.Invoke(this, EventArgs.Empty);
	}

	private void RefreshProblemsOf(SamplePane pane)
	{
		if (pane != _active)
			return;

		DocumentUri documentUri = SampleDocuments.UriOf(pane.FilePath);
		TextLineMap? lineMap = null;
		List<ProblemEntry> entries = [];

		if (pane.Session.Language.Diagnostics is { } diagnostics)
		{
			// Each row takes the range its underline shows now, and a diagnostic whose text was deleted has no row until the next set.
			for (int index = 0; index < diagnostics.Current.Count; index++)
			{
				if (!diagnostics.TryGetShownRange(index, out TextRange range))
					continue;

				// A document with no problem needs no line map, so typing in it copies no text.
				lineMap ??= TextLineMap.Build(pane.Editor.Text);
				Diagnostic diagnostic = diagnostics.Current[index];

				entries.Add(
					new ProblemEntry(documentUri, Severity: diagnostic.Severity, Message: diagnostic.Message, Range: lineMap.GetPositionRange(range))
					{
						Source = diagnostic.Source,
						Code = diagnostic.Code,
						CodeLink = diagnostic.CodeLink,
						Tags = diagnostic.Tags,
						RelatedInformation = ProblemRelatedInformationOf(diagnostic.RelatedInformation),
					}
				);
			}
		}

		if (lineMap is not null)
			_problemLines[SampleDocuments.PathOf(documentUri)] = lineMap;

		_problemTracker.SetDocumentProblems(documentUri, entries);

		RebuildProblems();
	}

	/// <summary>
	/// Lists the problems that a language server reported for files that no tab shows, with those of the active pane.
	/// </summary>
	/// <param name="files">The diagnostics by the path of each file.</param>
	/// <param name="readText">Returns the text of a file, or <see langword="null"/> when it cannot be read.</param>
	/// <param name="isShown">Tells whether a tab shows the file, which then lists its own problems.</param>
	/// <remarks>
	/// The server numbers lines and characters, and the list converts them to offsets with the text of the file,
	/// so a row opens its file at the problem. A file that cannot be read has no row.
	/// </remarks>
	internal void ShowWorkspaceProblems(
		IReadOnlyList<(string Path, IReadOnlyList<WorkspaceDiagnostic> Diagnostics)> files,
		Func<string, string?> readText,
		Func<string, bool> isShown
	)
	{
		foreach (string path in _workspaceProblemPaths)
			_ = _problemTracker.RemoveDocumentProblems(SampleDocuments.UriOf(path));

		_workspaceProblemPaths.Clear();

		foreach ((string path, IReadOnlyList<WorkspaceDiagnostic> diagnostics) in files.OrderBy(file => file.Path, SampleDocuments.PathComparer))
		{
			if (isShown(path) || readText(path) is not { } text)
				continue;

			DocumentUri documentUri = SampleDocuments.UriOf(path);

			_problemLines[SampleDocuments.PathOf(documentUri)] = TextLineMap.Build(text);
			_workspaceProblemPaths.Add(path);

			_problemTracker.SetDocumentProblems(
				documentUri,

				[
					.. diagnostics.Select(diagnostic => new ProblemEntry(
						documentUri,
						Severity: diagnostic.Severity,
						Message: diagnostic.Message,
						Range: diagnostic.Range
					)
					{
						Source = diagnostic.Source,
						Code = diagnostic.Code,
						CodeLink = diagnostic.CodeLink,
						Tags = diagnostic.Tags,
						RelatedInformation = ProblemRelatedInformationOf(diagnostic.RelatedInformation),
					}),
				]
			);
		}

		if (_active is not null)
		{
			RefreshProblemsOf(_active);
			return;
		}

		RebuildProblems();
	}

	/// <summary>
	/// Lists the problems that one run of a task found, which replace the problems that the task listed before.
	/// </summary>
	/// <param name="problems">The problems of the task, which a run or a pass of a watch task published.</param>
	/// <param name="readText">Returns the text of a file, or <see langword="null"/> when it cannot be read.</param>
	/// <remarks>
	/// The tool counted the lines and the columns of the file it read, and the list converts them to offsets
	/// with the text of the file, so a row opens its file at the problem. A problem in a file that cannot be read,
	/// and a problem that names no file, count in the title and have no row.
	/// </remarks>
	internal void ShowTaskProblems(TaskProblemSet problems, Func<string, string?> readText)
	{
		_ = _taskNames.Add(problems.TaskName);

		foreach (string path in problems.Problems.Select(static problem => problem.FilePath).OfType<string>().Distinct(SampleDocuments.PathComparer))
		{
			if (readText(path) is { } text)
				_taskProblemLines[path] = TextLineMap.Build(text);
		}

		_problemTracker.SetTaskProblems(problems);

		RebuildProblems();
	}

	private static ProblemRelatedInformation[] ProblemRelatedInformationOf(IReadOnlyList<DiagnosticRelatedInformation> related) =>
		[.. related.Select(static place => new ProblemRelatedInformation(place.DocumentUri, place.Range, place.Message))];

	// The rows follow the groups of the tracker, source by source and file by file, so the list shows what the filter lets through in one order.
	private void RebuildProblems()
	{
		List<SampleLocation> rows = [];

		foreach (ProblemGroup source in _problemTracker.Groups)
		{
			foreach (ProblemEntry entry in source.Children.SelectMany(static file => file.Entries))
			{
				string path = SampleDocuments.PathOf(entry.DocumentUri);
				bool isTaskProblem = entry.Source is { } name && _taskNames.Contains(name);
				Dictionary<string, TextLineMap> lines = isTaskProblem ? _taskProblemLines : _problemLines;

				if (!lines.TryGetValue(path, out TextLineMap? lineMap) || !lineMap.TryGetOffsetRange(entry.Range, out TextRange range))
					continue;

				TextPosition start = entry.Range.Start;
				string origin = isTaskProblem ? $"  [{entry.Source}{(entry.Code is { } code ? $" {code}" : string.Empty)}]" : string.Empty;

				rows.Add(
					new SampleLocation(
						$"{entry.Severity}  {DisplayName(path)}:{start.Line + 1}:{start.Character + 1}  {entry.Message}{origin}",
						path,
						range
					)
				);
			}
		}

		Problems = rows;
		ProblemsChanged?.Invoke(this, EventArgs.Empty);
	}

	private static void AddSymbols(List<SampleLocation> rows, SamplePane pane, IReadOnlyList<DocumentSymbol> symbols, int depth)
	{
		foreach (DocumentSymbol symbol in symbols)
		{
			// The selection range is the name, which is where a click on the row puts the caret.
			TextRange range = symbol.SelectionRange ?? symbol.Range ?? default;

			// A server such as Roslyn repeats the name as the detail, which then adds nothing to the row.
			string detail =
				symbol.Detail is { Length: > 0 } text && !symbol.Name.Contains(text, StringComparison.Ordinal) ? $" {text}" : string.Empty;

			rows.Add(new SampleLocation($"{new string(' ', depth * 3)}{symbol.Name}{detail}  [{symbol.Kind}]", pane.FilePath, range));
			AddSymbols(rows, pane, symbols: symbol.Children, depth: depth + 1);
		}
	}
}
