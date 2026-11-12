using System.Text.RegularExpressions;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.FindReplace;

/// <summary>Holds the state of a find box over a text: its matches, the current match, and the edits that replace them.</summary>
/// <remarks>
/// <para>
/// The controller matches exactly, over the text a host assigns to <see cref="Text"/>, and reports a malformed or runaway
/// regular expression through <see cref="FailureKind"/> instead of throwing. Every change of the query, the scope, the text or the current match
/// raises <see cref="Changed"/> once. A host that shows a counter reads <see cref="Matches"/> and <see cref="CurrentIndex"/>.
/// </para>
/// <para>
/// A host keeps the controller in step with its editor: it assigns the text after an edit,
/// reports the selection through <see cref="UpdateSelection"/>, selects what <see cref="MoveToNext"/> and <see cref="MoveToPrevious"/> return,
/// and applies <see cref="GetReplaceCurrentEdit"/> or <see cref="GetReplaceAllEdits"/> as one batch, so a replace-all is one undo step and moves
/// anchors per match. The class is not thread-safe.
/// </para>
/// </remarks>
public sealed class FindController
{
	private const string TimedOutMessage = "The search took too long. Use a simpler pattern.";

	private static readonly IReadOnlyList<TextIncrementalEdit> s_noEdits = [];

	private readonly List<TextRange> _matches = [];

	private FindQuery _query = FindQuery.Empty;

	private string _text = string.Empty;

	private TextRange? _scope;
	private TimeSpan _matchTimeout = TimeSpan.FromSeconds(1);

	private int _currentIndex = -1;

	/// <summary>Raised after the matches, the current match or the failure changed.</summary>
	public event EventHandler? Changed;

	/// <summary>The most matches the controller lists; a text with more reports <see cref="HasMoreMatches"/>.</summary>
	/// <remarks>
	/// The bound keeps a match list and its highlights cheap on a large text. A replace-all is not bound by it.
	/// </remarks>
	public static int MaxMatchCount { get; } = 20_000;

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
	/// Assigning a text evaluates the query again. The current match stays when a match still starts at its offset, and is cleared otherwise.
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

	/// <summary>The range that matches must lie inside, or <see langword="null"/> to search the whole text.</summary>
	/// <remarks>
	/// A range past the end of the text is clamped to it. The scope is a range of the assigned text, so a host that edits the text assigns the moved
	/// scope before the text.
	/// </remarks>
	public TextRange? Scope
	{
		get => _scope;
		set
		{
			if (value == _scope)
				return;

			_scope = value;
			Evaluate();
		}
	}

	/// <summary>The longest time one match attempt may take; a longer attempt reports <see cref="FindFailureKind.TimedOut"/>.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned time is zero or negative.</exception>
	/// <remarks>
	/// The default is one second. The setting applies from the next evaluation.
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

	/// <summary>The ranges of the matches in text order, at most <see cref="MaxMatchCount"/> of them.</summary>
	public IReadOnlyList<TextRange> Matches => _matches;

	/// <summary>Whether the text holds more matches than <see cref="Matches"/> lists.</summary>
	public bool HasMoreMatches { get; private set; }

	/// <summary>The zero-based index in <see cref="Matches"/> of the current match, or <c>-1</c> when none is current.</summary>
	public int CurrentIndex => _currentIndex;

	/// <summary>The current match, or <see langword="null"/> when none is current.</summary>
	public TextRange? CurrentMatch => _currentIndex < 0 ? null : _matches[_currentIndex];

	/// <summary>Why the last evaluation found nothing, or <see cref="FindFailureKind.None"/> when it ran.</summary>
	public FindFailureKind FailureKind { get; private set; }

	/// <summary>The reason for <see cref="FailureKind"/>, or <see langword="null"/> when the find ran.</summary>
	public string? FailureMessage { get; private set; }

	/// <summary>Makes the match that follows a selection current, wrapping to the first match after the last.</summary>
	/// <param name="selection">The selection of the editor; the search starts at its end.</param>
	/// <returns>The new current match, or <see langword="null"/> when the text has no match.</returns>
	/// <remarks>
	/// A selection that is the current match is left behind, so repeated calls walk through the matches. An empty selection is a caret, and a match
	/// that starts at the caret is the next match.
	/// </remarks>
	public TextRange? MoveToNext(TextRange selection)
	{
		if (_matches.Count == 0)
			return Settle(-1);

		int index = FirstIndexAtOrAfter(selection.EndOffset);

		if (index >= 0 && index == _currentIndex && _matches[index] == selection)
			index++;

		return Settle(index < 0 || index >= _matches.Count ? 0 : index);
	}

	/// <summary>Makes the match that precedes a selection current, wrapping to the last match before the first.</summary>
	/// <param name="selection">The selection of the editor; the search ends at its start.</param>
	/// <returns>The new current match, or <see langword="null"/> when the text has no match.</returns>
	public TextRange? MoveToPrevious(TextRange selection)
	{
		if (_matches.Count == 0)
			return Settle(-1);

		int index = LastIndexEndingAtOrBefore(selection.Offset);

		if (index >= 0 && index == _currentIndex && _matches[index] == selection)
			index--;

		return Settle(index < 0 ? _matches.Count - 1 : index);
	}

	/// <summary>Makes the first match that starts at or after an offset current, wrapping to the first match of the text.</summary>
	/// <param name="offset">The zero-based offset to search from, such as the start of the selection while a person types a query.</param>
	/// <returns>The new current match, or <see langword="null"/> when the text has no match.</returns>
	public TextRange? MoveToNearest(int offset)
	{
		if (_matches.Count == 0)
			return Settle(-1);

		int index = FirstIndexAtOrAfter(offset);

		return Settle(index < 0 ? 0 : index);
	}

	/// <summary>Makes the match that the selection covers current, or clears the current match when the selection covers none.</summary>
	/// <param name="selection">The selection of the editor.</param>
	public void UpdateSelection(TextRange selection)
	{
		int index = FirstIndexAtOrAfter(selection.Offset);
		int found = index >= 0 && _matches[index] == selection ? index : -1;

		if (found != _currentIndex)
			Settle(found);
	}

	/// <summary>Builds the edit that replaces the current match.</summary>
	/// <param name="replacement">
	/// The text that replaces the match; in a regular-expression query it is a substitution pattern, so <c>$1</c> inserts a group.
	/// </param>
	/// <param name="preserveCase">
	/// Whether the replacement takes the case shape of the match: upper case over an upper-case match, lower case over a lower-case match,
	/// and a capital first letter over a match that starts with a capital.
	/// </param>
	/// <returns>The edit, or <see langword="null"/> when no match is current or the find failed.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="replacement"/> is <see langword="null"/>.</exception>
	public TextIncrementalEdit? GetReplaceCurrentEdit(string replacement, bool preserveCase = false)
	{
		ArgumentNullException.ThrowIfNull(replacement);

		if (_currentIndex < 0 || FailureKind != FindFailureKind.None)
			return null;

		TextRange range = _matches[_currentIndex];

		try
		{
			Match? match = FindReplaceOperations.FindNextMatch(_text, range.Offset, CreateSearchQuery());

			return match is not null && match.Index == range.Offset && match.Length == range.Length
				? new TextIncrementalEdit(range, ReplacementFor(match, replacement, preserveCase))
				: null;
		}
		catch (RegexMatchTimeoutException)
		{
			Fail(FindFailureKind.TimedOut, TimedOutMessage);
			return null;
		}
	}

	/// <summary>Builds one edit per match of the query inside the scope.</summary>
	/// <param name="replacement">The text that replaces each match, read as <see cref="GetReplaceCurrentEdit"/> reads it.</param>
	/// <param name="preserveCase">Whether each replacement takes the case shape of its match, as <see cref="GetReplaceCurrentEdit"/> says.</param>
	/// <returns>The edits in text order, which do not overlap; empty when the query finds nothing or the find failed.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="replacement"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The edits cover every match, also those past <see cref="MaxMatchCount"/>. A host applies them as one batch, so the replacement
	/// is one undo step.
	/// </remarks>
	public IReadOnlyList<TextIncrementalEdit> GetReplaceAllEdits(string replacement, bool preserveCase = false)
	{
		ArgumentNullException.ThrowIfNull(replacement);

		if (_query.Text.Length == 0 || FailureKind != FindFailureKind.None)
			return s_noEdits;

		List<TextIncrementalEdit> edits = [];

		try
		{
			EnumerateMatches(
				match => edits.Add(new TextIncrementalEdit(new TextRange(match.Index, match.Length), ReplacementFor(match, replacement, preserveCase))),
				limit: int.MaxValue
			);
		}
		catch (RegexMatchTimeoutException)
		{
			Fail(FindFailureKind.TimedOut, TimedOutMessage);
			return s_noEdits;
		}

		return edits;
	}

	private SearchQuery CreateSearchQuery()
	{
		return new(
			FindReplaceOperations.BuildPattern(_query.Text, _query.UseRegex, _query.MatchWholeWord),
			FindReplaceOperations.BuildRegexOptions(_query.MatchCase),
			_matchTimeout
		);
	}

	// Runs the query again over the text and keeps the current match when a match still starts at its offset.
	private void Evaluate()
	{
		int currentOffset = _currentIndex < 0 ? -1 : _matches[_currentIndex].Offset;

		_matches.Clear();

		HasMoreMatches = false;
		FailureKind = FindFailureKind.None;
		FailureMessage = null;

		_currentIndex = -1;

		if (_query.Text.Length > 0)
		{
			try
			{
				EnumerateMatches(match => _matches.Add(new TextRange(match.Index, match.Length)), limit: MaxMatchCount);
			}
			catch (RegexMatchTimeoutException)
			{
				DiscardMatches(FindFailureKind.TimedOut, TimedOutMessage);
			}
			catch (ArgumentException exception)
			{
				DiscardMatches(FindFailureKind.InvalidPattern, exception.Message);
			}
		}

		if (currentOffset >= 0)
		{
			int index = FirstIndexAtOrAfter(currentOffset);

			if (index >= 0 && _matches[index].Offset == currentOffset)
				_currentIndex = index;
		}

		Changed?.Invoke(this, EventArgs.Empty);
	}

	private void DiscardMatches(FindFailureKind kind, string message)
	{
		_matches.Clear();

		HasMoreMatches = false;
		FailureKind = kind;
		FailureMessage = message;
	}

	// Calls the action for each match inside the scope in text order, and sets HasMoreMatches when the limit ended the walk early.
	private void EnumerateMatches(Action<Match> action, int limit)
	{
		SearchQuery searchQuery = CreateSearchQuery();

		int position = _scope is { } scope ? Math.Min(scope.Offset, _text.Length) : 0;
		int end = _scope is { } bound ? Math.Min(bound.EndOffset, _text.Length) : _text.Length;
		int count = 0;

		while (position <= end)
		{
			Match? match = FindReplaceOperations.FindNextMatch(_text, position, searchQuery);

			if (match is null || match.Index + match.Length > end)
				return;

			if (count == limit)
			{
				HasMoreMatches = true;
				return;
			}

			action(match);
			count++;

			position = match.Length == 0 ? match.Index + 1 : match.Index + match.Length;
		}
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
		_currentIndex = index;
		Changed?.Invoke(this, EventArgs.Empty);

		return CurrentMatch;
	}

	private void Fail(FindFailureKind kind, string message)
	{
		FailureKind = kind;
		FailureMessage = message;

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
