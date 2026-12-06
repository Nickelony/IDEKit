using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Problems;

/// <summary>
/// Holds the problems of the documents of a workspace, grouped by source, project and document with counts,
/// and filtered.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A host sets the problems of one document at a time, as a language server publishes them, and the tracker
/// keeps the rest. A tool that reports problems in many documents at once, such as a build,
/// sets them by its source instead, and each set replaces the earlier one of that source as a whole.
/// </description>
/// </item>
/// <item>
/// <description>
/// Between two sets, <see cref="HandleTextChanged"/> moves the problems of a document with its edits, so a row stays
/// on its text while the user types and the tool has not answered yet.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="Groups"/> holds
/// the problems that pass <see cref="Filter"/>, grouped as <see cref="ProblemTrackerOptions.Grouping"/> says.
/// <see cref="ShownCounts"/> and <see cref="TotalCounts"/> follow the same problems,
/// and <see cref="TotalCounts"/> ignores the filter. The tracker never merges a problem of a source set with a problem of a
/// document set, so a build and an analysis that report one problem count it twice in the groups and in the counts; a host that
/// wants them merged merges before it sets.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="Entries"/> and <see cref="GetEntries"/> list the problems flat, whatever the filter, for a host that walks
/// them without the groups.
/// </description>
/// </item>
/// <item>
/// <description>
/// The tracker is safe to call from any thread, and it raises <see cref="Changed"/> on the thread that changed it.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class ProblemTracker
{
	private readonly IReadOnlyList<ProblemGroupKind> _grouping;
	private readonly DocumentUriComparer _identity;
	private readonly object _syncRoot = new();
	private readonly Dictionary<DocumentUri, ProblemEntry[]> _documents;
	private readonly Dictionary<string, ProblemEntry[]> _sources = new(StringComparer.Ordinal);

	private ProblemFilter _filter = ProblemFilter.None;
	private IReadOnlyList<ProblemGroup>? _groups;
	private IReadOnlyList<ProblemEntry>? _entries;

	/// <param name="options">
	/// The grouping and the identity policy, or <see langword="null"/> for <see cref="ProblemTrackerOptions.Default"/>.
	/// </param>
	public ProblemTracker(ProblemTrackerOptions? options = null)
	{
		options ??= ProblemTrackerOptions.Default;

		_grouping = options.Grouping;
		_identity = options.IdentityPolicy.Comparer;
		_documents = new Dictionary<DocumentUri, ProblemEntry[]>(_identity);
	}

	/// <summary>Raised after the problems or the filter changed, so a view lists the groups again.</summary>
	public event EventHandler? Changed;

	/// <summary>
	/// The filter that <see cref="Groups"/> applies; <see cref="ProblemFilter.None"/> until <see cref="SetFilter"/>
	/// sets another.
	/// </summary>
	public ProblemFilter Filter
	{
		get
		{
			lock (_syncRoot)
				return _filter;
		}
	}

	/// <summary>The problems that pass the filter, grouped as the options say, in a stable order.</summary>
	/// <remarks>
	/// A group sorts by its label ignoring case, and the problems of a document by severity, line and character.
	/// The list is a copy that a later change leaves as it was.
	/// </remarks>
	public IReadOnlyList<ProblemGroup> Groups
	{
		get
		{
			lock (_syncRoot)
				return _groups ??= BuildGroups(0, ShownEntries());
		}
	}

	/// <summary>Every problem, whatever the filter, in the order that <see cref="Groups"/> lists them.</summary>
	/// <remarks>
	/// The list holds the problems of the document sets and of the source sets together, in the order that a walk of the
	/// groups of an empty filter visits them, so it follows <see cref="ProblemTrackerOptions.Grouping"/>. The list is a copy
	/// that a later change leaves as it was.
	/// </remarks>
	public IReadOnlyList<ProblemEntry> Entries
	{
		get
		{
			lock (_syncRoot)
				return _entries ??= [.. Flatten(BuildGroups(0, [.. AllEntries()]))];
		}
	}

	/// <summary>The counts of every problem, whatever the filter.</summary>
	public ProblemCounts TotalCounts
	{
		get
		{
			lock (_syncRoot)
				return Count(AllEntries());
		}
	}

	/// <summary>The counts of the problems that pass the filter.</summary>
	public ProblemCounts ShownCounts
	{
		get
		{
			lock (_syncRoot)
				return Count(ShownEntries());
		}
	}

	/// <summary>Lists the problems of one document, whatever the filter.</summary>
	/// <param name="documentUri">The document the problems are in.</param>
	/// <returns>
	/// The problems of the document under the identity policy of the tracker, the ones of the document set and of
	/// the source sets together, ordered by severity, line and character; empty when the document has none. The list is a copy
	/// that a later change leaves as it was.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	public IReadOnlyList<ProblemEntry> GetEntries(DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		lock (_syncRoot)
			return [.. Order(AllEntries().Where(entry => _identity.Equals(entry.DocumentUri, documentUri)))];
	}

	/// <summary>Replaces the problems of one document with the ones given.</summary>
	/// <param name="documentUri">The document the problems are in.</param>
	/// <param name="problems">The problems of the document; an empty list removes the document.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="problems"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A problem names its own document, and the tracker files it under <paramref name="documentUri"/>
	/// whatever that names.
	/// </remarks>
	public void SetDocumentProblems(DocumentUri documentUri, IReadOnlyList<ProblemEntry> problems)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(problems);

		lock (_syncRoot)
		{
			if (!Replace(documentUri, problems))
				return;

			Invalidate();
		}

		Changed?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>Replaces the problems of every document listed, under one lock, and raises <see cref="Changed"/> once.</summary>
	/// <param name="problemsByDocument">
	/// The problems of each document, which an empty list removes; a document that is not listed keeps its problems.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="problemsByDocument"/>, a key or a list of it is <see langword="null"/>; the tracker changes nothing then.
	/// </exception>
	/// <remarks>
	/// <para>
	/// A workspace analysis that publishes many documents at once calls this instead of
	/// <see cref="SetDocumentProblems(DocumentUri, IReadOnlyList{ProblemEntry})"/> for each, so a view lists the groups once.
	/// Each document is replaced as that member replaces it. <see cref="Changed"/> is raised once when any document changed, and
	/// not at all when no document had problems to remove and none is added, or when the dictionary is empty.
	/// </para>
	/// <para>
	/// Two keys that the identity policy treats as one document name that document twice, and the one that the dictionary
	/// enumerates last wins.
	/// </para>
	/// </remarks>
	public void SetDocumentProblems(IReadOnlyDictionary<DocumentUri, IReadOnlyList<ProblemEntry>> problemsByDocument)
	{
		ArgumentNullException.ThrowIfNull(problemsByDocument);

		foreach ((DocumentUri documentUri, IReadOnlyList<ProblemEntry> problems) in problemsByDocument)
		{
			ArgumentNullException.ThrowIfNull(documentUri);
			ArgumentNullException.ThrowIfNull(problems);
		}

		lock (_syncRoot)
		{
			bool changed = false;

			foreach ((DocumentUri documentUri, IReadOnlyList<ProblemEntry> problems) in problemsByDocument)
				changed |= Replace(documentUri, problems);

			if (!changed)
				return;

			Invalidate();
		}

		Changed?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>Replaces every problem that one source reported, in whatever documents, with the ones given.</summary>
	/// <param name="source">
	/// The tool that reported the problems, such as the name of a build task; each problem takes
	/// it as its <see cref="ProblemEntry.Source"/>.
	/// </param>
	/// <param name="problems">
	/// The problems of the source, each naming its own document; an empty list removes the source.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="source"/> or <paramref name="problems"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException"><paramref name="source"/> is blank.</exception>
	/// <remarks>
	/// The problems of a source live beside the problems that <see cref="SetDocumentProblems(DocumentUri, IReadOnlyList{ProblemEntry})"/>
	/// sets and never replace them: a build and a language server can both report on one document.
	/// <see cref="RemoveDocumentProblems"/> leaves the problems of a source alone, and <see cref="Clear"/> removes
	/// them. The tracker never merges a problem of a source with a problem of a document, so <see cref="Groups"/>,
	/// <see cref="TotalCounts"/> and <see cref="ShownCounts"/> count a copy that a build reported and a copy that an
	/// analysis reported of one problem twice. A host that wants them merged merges before it sets: the identity of a
	/// duplicate, which fields must match, is the host's choice.
	/// </remarks>
	public void SetSourceProblems(string source, IReadOnlyList<ProblemEntry> problems)
	{
		ArgumentNullException.ThrowIfNull(source);
		ArgumentNullException.ThrowIfNull(problems);

		if (string.IsNullOrWhiteSpace(source))
			throw new ArgumentException("The source must not be blank.", nameof(source));

		lock (_syncRoot)
		{
			if (problems.Count == 0)
			{
				if (!_sources.Remove(source))
					return;
			}
			else
			{
				_sources[source] = [.. problems.Select(problem => problem with { Source = source })];
			}

			Invalidate();
		}

		Changed?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>
	/// Removes the problems that <see cref="SetDocumentProblems(DocumentUri, IReadOnlyList{ProblemEntry})"/> set for one document, as a host
	/// does when the document is deleted.
	/// </summary>
	/// <param name="documentUri">The document whose problems go.</param>
	/// <returns><see langword="true"/> when the document had problems; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	public bool RemoveDocumentProblems(DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		lock (_syncRoot)
		{
			if (!_documents.Remove(documentUri))
				return false;

			Invalidate();
		}

		Changed?.Invoke(this, EventArgs.Empty);
		return true;
	}

	/// <summary>Removes every problem, those of the documents and those of the sources.</summary>
	public void Clear()
	{
		lock (_syncRoot)
		{
			if (_documents.Count == 0 && _sources.Count == 0)
				return;

			_documents.Clear();
			_sources.Clear();

			Invalidate();
		}

		Changed?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>Chooses which problems <see cref="Groups"/> shows.</summary>
	/// <param name="filter">The filter to apply; one equal to <see cref="Filter"/> changes nothing.</param>
	/// <exception cref="ArgumentNullException"><paramref name="filter"/> is <see langword="null"/>.</exception>
	public void SetFilter(ProblemFilter filter)
	{
		ArgumentNullException.ThrowIfNull(filter);

		lock (_syncRoot)
		{
			if (_filter.Equals(filter))
				return;

			_filter = filter;
			_groups = null;
		}

		Changed?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>Moves the problems of a document with an edit of its text.</summary>
	/// <param name="documentUri">The document that changed.</param>
	/// <param name="beforeText">The text the problems were positioned in.</param>
	/// <param name="changes">
	/// The changes in the order they were made, each in the text that the changes before it left.
	/// </param>
	/// <param name="afterText">The text after the last change.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <remarks>
	/// A start moves right with text inserted at it and an end stays put when text
	/// is inserted at it, so typing at the edge of a problem does not grow it. An edit inside a problem stretches
	/// or shrinks it, an edit across an edge moves that edge to the front or the back of the replacement, and an edit
	/// that deletes all of its text leaves an empty range where the text was. The problems of the document move
	/// whether a document set or a source set holds them, and a document without problems changes nothing.
	/// </remarks>
	public void HandleTextChanged(DocumentUri documentUri, string beforeText, IReadOnlyList<TextChange> changes, string afterText)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(beforeText);
		ArgumentNullException.ThrowIfNull(changes);
		ArgumentNullException.ThrowIfNull(afterText);

		lock (_syncRoot)
		{
			_ = _documents.TryGetValue(documentUri, out ProblemEntry[]? entries);

			string[] movedSources =
			[
				.. _sources.Where(pair => pair.Value.Any(entry => _identity.Equals(entry.DocumentUri, documentUri))).Select(static pair => pair.Key),
			];

			if (entries is null && movedSources.Length == 0)
				return;

			var before = TextLineMap.Build(beforeText);
			var after = TextLineMap.Build(afterText);

			if (entries is not null)
				_documents[documentUri] = [.. entries.Select(entry => entry with { Range = Move(range: entry.Range, before, changes, after) })];

			foreach (string source in movedSources)
			{
				_sources[source] =
				[
					.. _sources[source]
						.Select(entry =>
							_identity.Equals(entry.DocumentUri, documentUri)
								? entry with
								{
									Range = Move(range: entry.Range, before, changes, after),
								}
								: entry
						),
				];
			}

			Invalidate();
		}

		Changed?.Invoke(this, EventArgs.Empty);
	}

	private bool Replace(DocumentUri documentUri, IReadOnlyList<ProblemEntry> problems)
	{
		if (problems.Count == 0)
			return _documents.Remove(documentUri);

		_documents[documentUri] = [.. problems.Select(problem => problem with { DocumentUri = documentUri })];

		return true;
	}

	private void Invalidate()
	{
		_groups = null;
		_entries = null;
	}

	private static TextPositionRange Move(TextPositionRange range, TextLineMap before, IReadOnlyList<TextChange> changes, TextLineMap after)
	{
		int start = before.GetOffset(range.Start);
		int end = before.GetOffset(range.End);

		foreach (TextChange change in changes)
		{
			start = MapOffset(start, isEnd: false, change);
			end = MapOffset(end, isEnd: true, change);
		}

		start = Math.Clamp(start, 0, after.TextLength);
		end = Math.Clamp(end, start, after.TextLength);

		return new TextPositionRange(after.GetPosition(start), after.GetPosition(end));
	}

	private static int MapOffset(int offset, bool isEnd, TextChange change)
	{
		int removedEnd = change.Offset + change.RemovedLength;

		if (isEnd ? offset <= change.Offset : offset < change.Offset)
			return offset;

		if (offset >= removedEnd)
			return offset + change.InsertedLength - change.RemovedLength;

		// The offset lies inside the replaced text: a start moves to the front of the replacement and an end to its back.
		return isEnd ? change.Offset + change.InsertedLength : change.Offset;
	}

	private List<ProblemEntry> ShownEntries()
	{
		string? text = string.IsNullOrWhiteSpace(_filter.Text) ? null : _filter.Text;
		return [.. AllEntries().Where(entry => Passes(entry, _filter.Severities, text))];
	}

	private IEnumerable<ProblemEntry> AllEntries() =>
		_documents.Values.SelectMany(static entries => entries).Concat(_sources.Values.SelectMany(static entries => entries));

	private static bool Passes(ProblemEntry entry, IReadOnlySet<DiagnosticSeverity>? severities, string? text)
	{
		if (severities is not null && !severities.Contains(entry.Severity))
			return false;

		if (text is null)
			return true;

		return Holds(entry.Message, text)
			|| Holds(entry.Code, text)
			|| Holds(entry.Source, text)
			|| Holds(entry.Project, text)
			|| Holds(Describe(entry.DocumentUri), text);
	}

	private static bool Holds(string? value, string text) => value is not null && value.Contains(text, StringComparison.OrdinalIgnoreCase);

	private IReadOnlyList<ProblemGroup> BuildGroups(int level, IEnumerable<ProblemEntry> entries)
	{
		ProblemGroupKind kind = _grouping[level];
		bool isLast = level == _grouping.Count - 1;

		List<ProblemGroup> groups = [];

		foreach ((string key, IEnumerable<ProblemEntry> group) in Partition(kind, entries))
		{
			ProblemEntry[] members = [.. Order(group)];

			groups.Add(
				new ProblemGroup(
					kind,
					key,
					Label: LabelOf(kind, members[0]),
					Counts: Count(members),
					Children: isLast ? [] : BuildGroups(level + 1, members),
					Entries: isLast ? members : []
				)
			);
		}

		return
		[
			.. groups
				.OrderBy(static group => group.Label, StringComparer.OrdinalIgnoreCase)
				.ThenBy(static group => group.Key, StringComparer.Ordinal),
		];
	}

	// The problems of a group sort by severity, line and character, and then by message.
	private static IOrderedEnumerable<ProblemEntry> Order(IEnumerable<ProblemEntry> entries) =>
		entries
			.OrderBy(static entry => entry.Severity == DiagnosticSeverity.None ? int.MaxValue : (int)entry.Severity)
			.ThenBy(static entry => entry.Range.Start)
			.ThenBy(static entry => entry.Message, StringComparer.Ordinal);

	private static IEnumerable<ProblemEntry> Flatten(IReadOnlyList<ProblemGroup> groups) =>
		groups.SelectMany(static group => group.Children.Count > 0 ? Flatten(group.Children) : group.Entries);

	// A document is one group whatever spelling of its URI a problem carries, because a source set files its problems under the URIs of the tool.
	private IEnumerable<(string Key, IEnumerable<ProblemEntry> Members)> Partition(ProblemGroupKind kind, IEnumerable<ProblemEntry> entries)
	{
		if (kind == ProblemGroupKind.Document)
			return entries.GroupBy(entry => entry.DocumentUri, _identity).Select(group => (group.Key.ToString(), (IEnumerable<ProblemEntry>)group));

		return entries
			.GroupBy(entry => kind == ProblemGroupKind.Source ? entry.Source ?? string.Empty : entry.Project ?? string.Empty, StringComparer.Ordinal)
			.Select(group => (group.Key, (IEnumerable<ProblemEntry>)group));
	}

	private static string LabelOf(ProblemGroupKind kind, ProblemEntry entry)
	{
		return kind switch
		{
			ProblemGroupKind.Source => entry.Source ?? "(no source)",
			ProblemGroupKind.Project => entry.Project ?? "(no project)",
			_ => Describe(entry.DocumentUri),
		};
	}

	private static string Describe(DocumentUri documentUri)
	{
		return documentUri.LocalPath is { } path
			? Path.GetFileName(path)
			: Uri.UnescapeDataString(documentUri.ToString()[(documentUri.Scheme.Length + 1)..]);
	}

	private static ProblemCounts Count(IEnumerable<ProblemEntry> entries)
	{
		int errors = 0;
		int warnings = 0;
		int information = 0;
		int hints = 0;

		foreach (ProblemEntry entry in entries)
		{
			switch (entry.Severity)
			{
				case DiagnosticSeverity.Error:
					errors++;
					break;

				case DiagnosticSeverity.Warning:
					warnings++;
					break;

				case DiagnosticSeverity.Information:
					information++;
					break;

				default:
					hints++;
					break;
			}
		}

		return new ProblemCounts(errors, warnings, information, hints);
	}
}
