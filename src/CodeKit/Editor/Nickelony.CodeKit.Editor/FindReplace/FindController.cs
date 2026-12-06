using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.CodeKit.Editor.FindReplace;

/// <summary>
/// Holds the state of a find box over a text: its matches, the current match, and the edits that replace them.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The controller matches exactly over the text that a host assigns to <see cref="Text"/>, and reports a malformed
/// or runaway regular expression through <see cref="FailureKind"/> instead of throwing.
/// </description>
/// </item>
/// <item>
/// <description>
/// Every change of the query, the scope, the text or the current
/// match raises <see cref="Changed"/> once. A host that shows a counter reads <see cref="Matches"/>
/// and <see cref="CurrentIndex"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// A search that runs past <see cref="MatchBudget"/> does not hold
/// the calling thread. With a dispatcher, it continues on a pool thread under the cap of <see cref="MatchTimeout"/>,
/// <see cref="IsSearching"/> is <see langword="true"/> meanwhile, and <see cref="Changed"/> is raised on the dispatcher
/// when the search ends. A change of the query, the scope or the text ends a search that is running.
/// </description>
/// </item>
/// <item>
/// <description>
/// A host assigns the text after an edit, reports the selection through <see cref="HandleSelectionChanged"/>,
/// and selects what <see cref="MoveToNext"/> and <see cref="MoveToPrevious"/> return.
/// </description>
/// </item>
/// <item>
/// <description>
/// A host applies <see cref="GetReplaceCurrentEdit"/> or <see cref="GetReplaceAllEdits"/> as one batch,
/// so a replace-all is one undo step and moves anchors per match.
/// </description>
/// </item>
/// <item>
/// <description>
/// The controller owns the token source of a background search, so a host that ends its use disposes it:
/// <see cref="Dispose"/> ends a search that is running and makes the controller inert, because the editor raises
/// callbacks during teardown. A setter then stores its value and clears the matches, every move and replace member
/// returns its empty default, and none raises <see cref="Changed"/>.
/// </description>
/// </item>
/// <item><description>The class is not thread-safe: use it on the thread of its dispatcher.</description></item>
/// </list>
/// </remarks>
public sealed class FindController : IDisposable
{
	private static readonly IReadOnlyList<TextIncrementalEdit> s_noEdits = [];

	private static readonly TimeSpan s_shortestAttempt = TimeSpan.FromMilliseconds(1);

	private readonly IUiDispatcher? _dispatcher;
	private readonly List<TextRange> _matches = [];

	private FindBarLabels _labels = FindBarLabels.Default;

	private FindQuery _query = FindQuery.Empty;

	private string _text = string.Empty;

	private TextRange? _scopeRange;

	private TimeSpan _matchTimeout = TimeSpan.FromSeconds(5);
	private TimeSpan _matchBudget = TimeSpan.FromMilliseconds(250);

	private string? _patternFailureMessage;

	private int _generation;
	private CancellationTokenSource? _background;
	private bool _isDisposed;

	/// <summary>
	/// Creates a controller whose every search runs on the calling thread, under the cap of <see cref="MatchTimeout"/>.
	/// </summary>
	public FindController()
		: this(dispatcher: null) { }

	/// <summary>Creates a controller whose slow searches continue off the thread of a dispatcher.</summary>
	/// <param name="dispatcher">
	/// The dispatcher that the controller is used on and that receives the end of a search that ran in the background,
	/// or <see langword="null"/> to run every search on the calling thread.
	/// </param>
	public FindController(IUiDispatcher? dispatcher) => _dispatcher = dispatcher;

	/// <summary>The texts of <see cref="FailureMessage"/>; defaults to <see cref="FindBarLabels.Default"/>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>The setting applies to a failure that is already reported, and it raises no <see cref="Changed"/>.</remarks>
	public FindBarLabels Labels
	{
		get => _labels;
		set
		{
			ArgumentNullException.ThrowIfNull(value);
			_labels = value;
		}
	}

	/// <summary>Raised after the matches, the current match or the failure changed.</summary>
	/// <remarks>
	/// <para>
	/// A setter, a move or a replace member raises it synchronously on the calling thread before the member returns, and
	/// a handler may call the controller again: a move then returns <see cref="CurrentMatch"/> as the handlers left it.
	/// </para>
	/// <para>
	/// With a dispatcher, a search that went to the background raises it again later, posted to the dispatcher thread,
	/// when the search completes.
	/// </para>
	/// </remarks>
	public event EventHandler? Changed;

	/// <summary>The most matches the controller lists; a text with more reports <see cref="HasMoreMatches"/>.</summary>
	/// <remarks>
	/// The bound keeps a match list and its highlights cheap on a large text. A replace-all is not bound by it.
	/// </remarks>
	public static int MaxMatches { get; } = 20_000;

	/// <summary>
	/// The most characters that the text may have after a replace-all; a replacement past it is refused.
	/// </summary>
	/// <remarks>
	/// A pattern that matches often, with a long replacement, would otherwise build a text that no editor holds.
	/// <see cref="GetReplaceAllEdits"/> reports <see cref="FindFailureKind.ResultTooLarge"/> and returns no edit.
	/// </remarks>
	public static long MaxReplaceResultCharacters { get; } = 100_000_000;

	/// <summary>What is searched for; the empty query finds nothing.</summary>
	/// <exception cref="ArgumentNullException">The assigned query carries no text.</exception>
	public FindQuery Query
	{
		get => _query;
		set
		{
			ArgumentNullException.ThrowIfNull(value.Text);

			if (value == _query)
				return;

			_query = value;
			Evaluate();
		}
	}

	/// <summary>The text that is searched.</summary>
	/// <exception cref="ArgumentNullException">The assigned text is <see langword="null"/>.</exception>
	/// <remarks>
	/// Assigning a text evaluates the query again. The current match stays when a match still starts at its offset,
	/// and is cleared otherwise.
	/// </remarks>
	public string Text
	{
		get => _text;
		set
		{
			ArgumentNullException.ThrowIfNull(value);

			if (string.Equals(value, _text, StringComparison.Ordinal))
				return;

			_text = value;
			Evaluate();
		}
	}

	/// <summary>
	/// Assigns the text and the range that matches must lie inside together, and evaluates the query once.
	/// </summary>
	/// <param name="text">The text to search.</param>
	/// <param name="scopeRange">
	/// The range that matches must lie inside, in <paramref name="text"/>, or <see langword="null"/> to search the whole
	/// text.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Two setters would evaluate the whole text twice, and the first evaluation would pair the old text with the new
	/// range, or the new text with the old range. This member changes nothing, and raises no <see cref="Changed"/>, when
	/// both values are already assigned.
	/// </remarks>
	public void SetText(string text, TextRange? scopeRange)
	{
		ArgumentNullException.ThrowIfNull(text);

		if (string.Equals(text, _text, StringComparison.Ordinal) && scopeRange == _scopeRange)
			return;

		_text = text;
		_scopeRange = scopeRange;

		Evaluate();
	}

	/// <summary>The range that matches must lie inside, or <see langword="null"/> to search the whole text.</summary>
	/// <remarks>
	/// A range past the end of the text is clamped to it. The range belongs to the assigned text, so a host that edits
	/// the text assigns the moved range and the new text together with <see cref="SetText"/>, which evaluates once.
	/// </remarks>
	public TextRange? ScopeRange
	{
		get => _scopeRange;
		set
		{
			if (value == _scopeRange)
				return;

			_scopeRange = value;
			Evaluate();
		}
	}

	/// <summary>
	/// The cap of a search: the longest time one match attempt may take, and about the longest the walk
	/// over the matches may take.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned time is zero or negative.</exception>
	/// <remarks>
	/// A search that runs past the cap reports <see cref="FindFailureKind.TimedOut"/>. The default is five seconds,
	/// and the setting applies from the next evaluation.
	/// </remarks>
	public TimeSpan MatchTimeout
	{
		get => _matchTimeout;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero);
			_matchTimeout = value;
		}
	}

	/// <summary>How long a search may hold the calling thread before it continues in the background.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned time is zero or negative.</exception>
	/// <remarks>
	/// The default is 250 milliseconds. A controller without a dispatcher, and one whose budget
	/// is not shorter than <see cref="MatchTimeout"/>, run the whole search on the calling thread. The setting applies
	/// from the next evaluation.
	/// </remarks>
	public TimeSpan MatchBudget
	{
		get => _matchBudget;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero);
			_matchBudget = value;
		}
	}

	/// <summary>
	/// Whether a search runs in the background, so <see cref="Matches"/> is empty until <see cref="Changed"/>
	/// is raised again.
	/// </summary>
	public bool IsSearching { get; private set; }

	/// <summary>The ranges of the matches in text order, at most <see cref="MaxMatches"/> of them.</summary>
	/// <remarks>
	/// The list is empty while <see cref="IsSearching"/> is <see langword="true"/>, and when the query is empty. It is also
	/// empty for <see cref="FindFailureKind.InvalidPattern"/> and for a <see cref="FindFailureKind.TimedOut"/> of an
	/// evaluation, but a <see cref="FindFailureKind.ResultTooLarge"/> or a <see cref="FindFailureKind.TimedOut"/> of a
	/// replace leaves the matches of the last evaluation in place.
	/// </remarks>
	public IReadOnlyList<TextRange> Matches => _matches;

	/// <summary>Whether the text holds more matches than <see cref="Matches"/> lists.</summary>
	public bool HasMoreMatches { get; private set; }

	/// <summary>
	/// The zero-based index in <see cref="Matches"/> of the current match, or <c>-1</c> when none is current.
	/// </summary>
	public int CurrentIndex { get; private set; } = -1;

	/// <summary>The current match, or <see langword="null"/> when none is current.</summary>
	public TextRange? CurrentMatch => CurrentIndex < 0 ? null : _matches[CurrentIndex];

	/// <summary>
	/// Why the last evaluation or replace could not run, or <see cref="FindFailureKind.None"/>.
	/// </summary>
	/// <remarks>
	/// A failure stays until the next evaluation, which is a change of the query, the scope or the text. See
	/// <see cref="Matches"/> for what each failure leaves in the match list.
	/// </remarks>
	public FindFailureKind FailureKind { get; private set; }

	/// <summary>
	/// The reason for <see cref="FailureKind"/>, in the words of <see cref="Labels"/>, or <see langword="null"/> when
	/// the find ran.
	/// </summary>
	/// <remarks>
	/// The reason of <see cref="FindFailureKind.InvalidPattern"/> is the message of the regular expression parser,
	/// which <see cref="Labels"/> does not translate.
	/// </remarks>
	public string? FailureMessage =>
		FailureKind switch
		{
			FindFailureKind.TimedOut => _labels.SearchTimedOut,
			FindFailureKind.ResultTooLarge => string.Format(CultureInfo.CurrentCulture, _labels.ReplaceTooLargeFormat, MaxReplaceResultCharacters),
			FindFailureKind.InvalidPattern => _patternFailureMessage,
			_ => null,
		};

	/// <summary>Ends a search that runs in the background and makes the controller inert.</summary>
	/// <remarks>
	/// <para>
	/// A late result of the ended search is dropped. The matches, the current match and the failure of the last evaluation
	/// stay readable until a setter is used. After the call a setter stores its value, clears the matches and does not
	/// search, <see cref="MoveToNext"/>, <see cref="MoveToPrevious"/>, <see cref="MoveToNearest"/> and
	/// <see cref="GetReplaceCurrentEdit"/> return <see langword="null"/>, <see cref="HasNext"/> and
	/// <see cref="HasPrevious"/> return <see langword="false"/>, <see cref="GetReplaceAllEdits"/> returns no edit and
	/// <see cref="HandleSelectionChanged"/> does nothing, and none of them raises <see cref="Changed"/>. The editor
	/// raises its callbacks while a host tears down, so a late call is no error. Calling <see cref="Dispose"/> again
	/// does nothing.
	/// </para>
	/// </remarks>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		EndBackgroundSearch();
	}

	/// <summary>Makes the match that follows a selection current, wrapping to the first match after the last.</summary>
	/// <param name="selection">The selection of the editor; the search starts at its end.</param>
	/// <returns>The new current match, or <see langword="null"/> when the text has no match.</returns>
	/// <remarks>
	/// A selection that is the current match is left behind, so repeated calls walk through the matches.
	/// An empty selection is a caret, and a match that starts at the caret is the next match.
	/// </remarks>
	public TextRange? MoveToNext(TextRange selection)
	{
		if (_isDisposed)
			return null;

		if (_matches.Count == 0)
			return Settle(-1);

		int index = FirstIndexAtOrAfter(selection.EndOffset);

		if (index >= 0 && index == CurrentIndex && _matches[index] == selection)
			index++;

		return Settle(index < 0 || index >= _matches.Count ? 0 : index);
	}

	/// <summary>
	/// Makes the match that precedes a selection current, wrapping to the last match before the first.
	/// </summary>
	/// <param name="selection">The selection of the editor; the search ends at its start.</param>
	/// <returns>The new current match, or <see langword="null"/> when the text has no match.</returns>
	public TextRange? MoveToPrevious(TextRange selection)
	{
		if (_isDisposed)
			return null;

		if (_matches.Count == 0)
			return Settle(-1);

		int index = LastIndexEndingAtOrBefore(selection.Offset);

		if (index >= 0 && index == CurrentIndex && _matches[index] == selection)
			index--;

		return Settle(index < 0 ? _matches.Count - 1 : index);
	}

	/// <summary>Tells whether <see cref="MoveToNext"/> would select a match after a selection without wrapping.</summary>
	/// <param name="selection">The selection of the editor.</param>
	/// <returns><see langword="false"/> when no match follows the selection, so the next step wraps or leaves the text.</returns>
	public bool HasNext(TextRange selection)
	{
		if (_isDisposed)
			return false;

		int index = FirstIndexAtOrAfter(selection.EndOffset);

		if (index >= 0 && index == CurrentIndex && _matches[index] == selection)
			index++;

		return index >= 0 && index < _matches.Count;
	}

	/// <summary>Tells whether <see cref="MoveToPrevious"/> would select a match before a selection without wrapping.</summary>
	/// <param name="selection">The selection of the editor.</param>
	/// <returns><see langword="false"/> when no match precedes the selection, so the next step wraps or leaves the text.</returns>
	public bool HasPrevious(TextRange selection)
	{
		if (_isDisposed)
			return false;

		int index = LastIndexEndingAtOrBefore(selection.Offset);

		if (index >= 0 && index == CurrentIndex && _matches[index] == selection)
			index--;

		return index >= 0;
	}

	/// <summary>
	/// Makes the first match that starts at or after an offset current, wrapping to the first match of the text.
	/// </summary>
	/// <param name="offset">
	/// The zero-based offset to search from, such as the start of the selection while the user types a query.
	/// </param>
	/// <returns>The new current match, or <see langword="null"/> when the text has no match.</returns>
	public TextRange? MoveToNearest(int offset)
	{
		if (_isDisposed)
			return null;

		if (_matches.Count == 0)
			return Settle(-1);

		int index = FirstIndexAtOrAfter(offset);

		return Settle(index < 0 ? 0 : index);
	}

	/// <summary>
	/// Makes the match that the selection covers current, or clears the current match when the selection covers none.
	/// </summary>
	/// <param name="selection">The selection of the editor.</param>
	public void HandleSelectionChanged(TextRange selection)
	{
		if (_isDisposed)
			return;

		int index = FirstIndexAtOrAfter(selection.Offset);
		int found = index >= 0 && _matches[index] == selection ? index : -1;

		if (found != CurrentIndex)
			Settle(found);
	}

	/// <summary>Builds the edit that replaces the current match.</summary>
	/// <param name="replacement">
	/// The text that replaces the match; in a regular-expression query it is a substitution pattern,
	/// so <c>$1</c> inserts a group.
	/// </param>
	/// <param name="preserveCase">
	/// Whether the replacement takes the case shape of the match: upper case over an upper-case match,
	/// lower case over a lower-case match, and a capital first letter over a match that starts with a capital.
	/// </param>
	/// <returns>The edit, or <see langword="null"/> when no match is current or the find failed.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="replacement"/> is <see langword="null"/>.</exception>
	public TextIncrementalEdit? GetReplaceCurrentEdit(string replacement, bool preserveCase = false)
	{
		ArgumentNullException.ThrowIfNull(replacement);

		if (_isDisposed || CurrentIndex < 0 || BlocksReplacement)
			return null;

		TextRange range = _matches[CurrentIndex];

		try
		{
			Match? match = FindReplaceOperations.FindNextMatch(_text, range.Offset, CreateRegexQuery());

			return match is not null && match.Index == range.Offset && match.Length == range.Length
				? new TextIncrementalEdit(range, ReplacementFor(match, replacement, preserveCase))
				: null;
		}
		catch (RegexMatchTimeoutException)
		{
			Fail(FindFailureKind.TimedOut);
			return null;
		}
	}

	/// <summary>Builds one edit per match of the query inside the scope.</summary>
	/// <param name="replacement">
	/// The text that replaces each match, read as <see cref="GetReplaceCurrentEdit"/> reads it.
	/// </param>
	/// <param name="preserveCase">
	/// Whether each replacement takes the case shape of its match, as <see cref="GetReplaceCurrentEdit"/> says.
	/// </param>
	/// <returns>
	/// The edits in text order, which do not overlap; empty when the query finds nothing, the find failed,
	/// a search is still running, or the result would be longer than <see cref="MaxReplaceResultCharacters"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="replacement"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The edits cover every match, also those past <see cref="MaxMatches"/>. A host applies them as one batch,
	/// so the replacement is one undo step.
	/// </para>
	/// <para>
	/// A result past <see cref="MaxReplaceResultCharacters"/> is refused with
	/// <see cref="FindFailureKind.ResultTooLarge"/> and a reason in <see cref="FailureMessage"/>. The refusal leaves
	/// the matches and the current match alone, so a replacement of the current match still works. The walk over the
	/// matches runs under the cap of <see cref="MatchTimeout"/> on the calling thread.
	/// </para>
	/// </remarks>
	public IReadOnlyList<TextIncrementalEdit> GetReplaceAllEdits(string replacement, bool preserveCase = false)
	{
		ArgumentNullException.ThrowIfNull(replacement);

		if (_isDisposed || _query.Text.Length == 0 || IsSearching || BlocksReplacement)
			return s_noEdits;

		List<TextIncrementalEdit> edits = [];
		long resultLength = _text.Length;
		bool isTooLarge = false;

		try
		{
			Walk(
				text: _text,
				scope: _scopeRange,
				regexQuery: CreateRegexQuery(),
				budget: _matchTimeout,
				maxMatches: int.MaxValue,

				visit: match =>
				{
					string replaced = ReplacementFor(match, replacement, preserveCase);

					resultLength += replaced.Length - match.Length;
					isTooLarge = resultLength > MaxReplaceResultCharacters;

					if (!isTooLarge)
						edits.Add(new TextIncrementalEdit(new TextRange(match.Index, match.Length), replaced));

					return !isTooLarge;
				},

				cancellationToken: CancellationToken.None
			);
		}
		catch (RegexMatchTimeoutException)
		{
			Fail(FindFailureKind.TimedOut);
			return s_noEdits;
		}

		if (!isTooLarge)
			return edits;

		Fail(FindFailureKind.ResultTooLarge);

		return s_noEdits;
	}

	// An invalid pattern and a timeout leave no matches to replace, while a refused replace-all leaves them.
	private bool BlocksReplacement => FailureKind is FindFailureKind.InvalidPattern or FindFailureKind.TimedOut;

	private RegexFindQuery CreateRegexQuery() => CreateRegexQuery(_query, _matchTimeout);

	// A regular expression takes no timeout shorter than a millisecond.
	private static RegexFindQuery CreateRegexQuery(FindQuery query, TimeSpan attemptTimeout) =>
		RegexFindQuery.From(query, attemptTimeout < s_shortestAttempt ? s_shortestAttempt : attemptTimeout);

	// Runs the query again over the text and keeps the current match when a match still starts at its offset.
	private void Evaluate()
	{
		EndBackgroundSearch();

		// A disposed controller searches nothing and raises nothing, and its setters leave no matches of the old text.
		if (_isDisposed)
		{
			_matches.Clear();

			HasMoreMatches = false;
			FailureKind = FindFailureKind.None;
			_patternFailureMessage = null;

			CurrentIndex = -1;

			return;
		}

		int currentOffset = CurrentIndex < 0 ? -1 : _matches[CurrentIndex].Offset;

		_matches.Clear();

		HasMoreMatches = false;
		FailureKind = FindFailureKind.None;
		_patternFailureMessage = null;

		CurrentIndex = -1;

		if (_query.Text.Length > 0)
		{
			bool movesOffThread = _dispatcher is not null && _matchBudget < _matchTimeout;
			TimeSpan limit = movesOffThread ? _matchBudget : _matchTimeout;

			SearchResult result = Search(
				text: _text,
				scope: _scopeRange,
				query: _query,
				attemptTimeout: limit,
				budget: limit,
				expiresSoftly: movesOffThread,
				cancellationToken: CancellationToken.None
			);

			if (result.IsOverBudget && _dispatcher is { } dispatcher)
			{
				StartBackgroundSearch(dispatcher, currentOffset);
				Changed?.Invoke(this, EventArgs.Empty);

				return;
			}

			Apply(result);
		}

		RestoreCurrent(currentOffset);

		Changed?.Invoke(this, EventArgs.Empty);
	}

	// A search that ran past the budget continues on a pool thread under the cap, and its end comes back through the dispatcher.
	private void StartBackgroundSearch(IUiDispatcher dispatcher, int currentOffset)
	{
		var source = new CancellationTokenSource();

		_background = source;
		IsSearching = true;

		// The token is read here because the source is disposed when the search ends, which can happen before the pool thread starts.
		CancellationToken token = source.Token;

		int generation = _generation;
		string text = _text;
		TextRange? scope = _scopeRange;
		FindQuery query = _query;
		TimeSpan cap = _matchTimeout;

		_ = Task.Run(() =>
		{
			SearchResult result;

			try
			{
				result = Search(text, scope, query, attemptTimeout: cap, budget: cap, expiresSoftly: false, cancellationToken: token);
			}
			catch (OperationCanceledException)
			{
				return;
			}

			try
			{
				dispatcher.Post(() => CompleteBackgroundSearch(generation, currentOffset, result));
			}
			catch (OperationCanceledException)
			{
				// The dispatcher has shut down, so nobody is left to show the result to.
			}
			catch (InvalidOperationException)
			{
				// The dispatcher is shutting down.
			}
		});
	}

	private void CompleteBackgroundSearch(int generation, int currentOffset, SearchResult result)
	{
		// A change of the query, the scope or the text ended this search, and the search that replaced it reports for itself.
		if (generation != _generation)
			return;

		_background?.Dispose();
		_background = null;
		IsSearching = false;

		Apply(result);
		RestoreCurrent(currentOffset);

		Changed?.Invoke(this, EventArgs.Empty);
	}

	private void EndBackgroundSearch()
	{
		_generation++;
		_background?.Cancel();
		_background?.Dispose();
		_background = null;

		IsSearching = false;
	}

	private void Apply(SearchResult result)
	{
		if (result.FailureKind != FindFailureKind.None)
		{
			FailureKind = result.FailureKind;
			_patternFailureMessage = result.PatternFailureMessage;

			return;
		}

		_matches.AddRange(result.Matches);

		HasMoreMatches = result.HasMoreMatches;
	}

	private void RestoreCurrent(int currentOffset)
	{
		if (currentOffset < 0)
			return;

		int index = FirstIndexAtOrAfter(currentOffset);

		if (index >= 0 && _matches[index].Offset == currentOffset)
			CurrentIndex = index;
	}

	// Lists the matches inside the scope, up to the limit. A search that runs past the budget, or whose match attempt runs past the timeout, either
	// reports IsOverBudget, which lets the caller continue elsewhere, or fails as TimedOut. The method reads no state of the controller, so it runs
	// on any thread.
	private static SearchResult Search(
		string text,
		TextRange? scope,
		FindQuery query,
		TimeSpan attemptTimeout,
		TimeSpan budget,
		bool expiresSoftly,
		CancellationToken cancellationToken
	)
	{
		List<TextRange> matches = [];
		bool hasMore = false;

		try
		{
			hasMore = Walk(
				text,
				scope,
				regexQuery: CreateRegexQuery(query, attemptTimeout),
				budget,
				maxMatches: MaxMatches,

				visit: match =>
				{
					matches.Add(new TextRange(match.Index, match.Length));
					return true;
				},

				cancellationToken
			);
		}
		catch (RegexMatchTimeoutException)
		{
			return expiresSoftly ? SearchResult.OverBudget : SearchResult.Failed(FindFailureKind.TimedOut, patternMessage: null);
		}
		catch (ArgumentException exception)
		{
			return SearchResult.Failed(FindFailureKind.InvalidPattern, exception.Message);
		}

		return new SearchResult(matches, HasMoreMatches: hasMore, FailureKind: FindFailureKind.None, PatternFailureMessage: null, IsOverBudget: false);
	}

	// Calls the visitor for each match inside the scope in text order, and stops when it answers false. Answers whether the limit ended the walk
	// early, and throws RegexMatchTimeoutException when the walk runs past the budget.
	private static bool Walk(
		string text,
		TextRange? scope,
		RegexFindQuery regexQuery,
		TimeSpan budget,
		int maxMatches,
		Func<Match, bool> visit,
		CancellationToken cancellationToken
	)
	{
		int position = scope is { } range ? Math.Min(range.Offset, text.Length) : 0;
		int end = scope is { } bound ? Math.Min(bound.EndOffset, text.Length) : text.Length;
		int count = 0;

		var watch = Stopwatch.StartNew();

		while (position <= end)
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (watch.Elapsed > budget)
				throw new RegexMatchTimeoutException();

			Match? match = FindReplaceOperations.FindNextMatch(text, position, regexQuery);

			if (match is null || match.Index + match.Length > end)
				return false;

			if (count == maxMatches)
				return true;

			if (!visit(match))
				return false;

			count++;

			position = match.Length == 0 ? match.Index + 1 : match.Index + match.Length;
		}

		return false;
	}

	private readonly record struct SearchResult(
		List<TextRange> Matches,
		bool HasMoreMatches,
		FindFailureKind FailureKind,
		string? PatternFailureMessage,
		bool IsOverBudget
	)
	{
		internal static SearchResult OverBudget =>
			new(Matches: [], HasMoreMatches: false, FailureKind: FindFailureKind.None, PatternFailureMessage: null, IsOverBudget: true);

		internal static SearchResult Failed(FindFailureKind kind, string? patternMessage) =>
			new(Matches: [], HasMoreMatches: false, FailureKind: kind, PatternFailureMessage: patternMessage, IsOverBudget: false);
	}

	private string ReplacementFor(Match match, string replacement, bool preserveCase)
	{
		string text = _query.UseRegex ? match.Result(replacement) : replacement;
		return preserveCase ? ApplyCaseOf(match.Value, text) : text;
	}

	private static string ApplyCaseOf(string matched, string replacement)
	{
		if (replacement.Length == 0 || !matched.Any(char.IsLetter))
			return replacement;

		if (string.Equals(matched, matched.ToUpperInvariant(), StringComparison.Ordinal))
			return replacement.ToUpperInvariant();

		if (string.Equals(matched, matched.ToLowerInvariant(), StringComparison.Ordinal))
			return replacement.ToLowerInvariant();

		return char.IsUpper(matched[0]) ? char.ToUpperInvariant(replacement[0]) + replacement[1..] : replacement;
	}

	private TextRange? Settle(int index)
	{
		CurrentIndex = index;
		Changed?.Invoke(this, EventArgs.Empty);

		return CurrentMatch;
	}

	private void Fail(FindFailureKind kind)
	{
		FailureKind = kind;

		Changed?.Invoke(this, EventArgs.Empty);
	}

	// The first match that starts at or after the offset, or -1 when every match starts before it.
	private int FirstIndexAtOrAfter(int offset)
	{
		int low = 0;
		int high = _matches.Count;

		while (low < high)
		{
			int middle = low + ((high - low) / 2);

			if (_matches[middle].Offset < offset)
				low = middle + 1;
			else
				high = middle;
		}

		return low < _matches.Count ? low : -1;
	}

	// The last match that ends at or before the offset, or -1 when every match ends after it.
	private int LastIndexEndingAtOrBefore(int offset)
	{
		int low = 0;
		int high = _matches.Count;

		while (low < high)
		{
			int middle = low + ((high - low) / 2);

			if (_matches[middle].EndOffset <= offset)
				low = middle + 1;
			else
				high = middle;
		}

		return low - 1;
	}
}
