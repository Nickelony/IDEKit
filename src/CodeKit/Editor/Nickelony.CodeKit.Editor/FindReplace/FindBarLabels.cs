using Nickelony.Toolkit.Localization;

namespace Nickelony.CodeKit.Editor.FindReplace;

/// <summary>The texts of a find bar and of its controller, which a host replaces to translate them.</summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the texts needed with a <c>with</c> expression; each text rejects
/// <see langword="null"/> when it is assigned, and a composite format also rejects a string that names an argument its
/// call does not supply. The bar adds the key text of a control to its tooltip through <see cref="TooltipWithKeyFormat"/>,
/// so a translation holds the words and the names of the keys.
/// </remarks>
public sealed record FindBarLabels
{
	private string _automationName = "Find and replace";
	private string _findBoxName = "Find";
	private string _findBoxTooltip = "Find";
	private string _replaceBoxName = "Replace with";
	private string _replaceBoxTooltip = "Replace";
	private string _matchCaseName = "Match case";
	private string _matchCaseTooltip = "Match case";
	private string _matchWholeWordName = "Match whole word";
	private string _matchWholeWordTooltip = "Match whole word";
	private string _useRegexName = "Use regular expression";
	private string _useRegexTooltip = "Use regular expression";
	private string _preserveCaseName = "Preserve case";
	private string _preserveCaseTooltip = "Preserve case";
	private string _selectionScopeName = "Find in selection";
	private string _selectionScopeTooltip = "Find in selection";
	private string _replaceToggleName = "Show replace";
	private string _replaceToggleTooltip = "Show replace";
	private string _previousName = "Previous match";
	private string _previousTooltip = "Previous match";
	private string _nextName = "Next match";
	private string _nextTooltip = "Next match";
	private string _closeName = "Close";
	private string _closeTooltip = "Close";
	private string _replaceName = "Replace";
	private string _replaceTooltip = "Replace";
	private string _replaceAllName = "Replace all";
	private string _replaceAllTooltip = "Replace all";
	private string _searching = "Searching...";
	private string _tooSlow = "Too slow";
	private string _tooLarge = "Too large";
	private string _invalidPattern = "Invalid pattern";
	private string _noResults = "No results";
	private string _matchPositionFormat = "{0} of {1}";
	private string _searchTimedOut = "The search took too long. Use a simpler pattern.";
	private string _replaceTooLargeFormat = "Replace All would make the text longer than {0:N0} characters, so nothing was replaced.";
	private string _replaceCaption = "Replace";
	private string _replaceAllCaption = "All";
	private string _selectionScopeCaption = "Sel";
	private string _tooltipWithKeyFormat = "{0} ({1})";
	private string _matchCaseKeyText = "Alt+C";
	private string _matchWholeWordKeyText = "Alt+W";
	private string _useRegexKeyText = "Alt+R";
	private string _preserveCaseKeyText = "Alt+P";
	private string _selectionScopeKeyText = "Alt+L";
	private string _previousKeyText = "Shift+Enter";
	private string _nextKeyText = "Enter";
	private string _closeKeyText = "Esc";
	private string _replaceKeyText = "Enter";
	private string _replaceAllKeyText = "Ctrl+Alt+Enter";
	private string _unknownPosition = "?";
	private string _moreMatchesSuffix = "+";

	/// <summary>The English texts.</summary>
	public static FindBarLabels Default { get; } = new();

	/// <summary>
	/// The name that assistive technology reads for the bar when the host set none; defaults to <c>Find and replace</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string AutomationName
	{
		get => _automationName;
		init => _automationName = value ?? throw new ArgumentNullException(nameof(AutomationName));
	}

	/// <summary>The name that assistive technology reads for the query box; defaults to <c>Find</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string FindBoxName
	{
		get => _findBoxName;
		init => _findBoxName = value ?? throw new ArgumentNullException(nameof(FindBoxName));
	}

	/// <summary>The tooltip of the query box; defaults to <c>Find</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string FindBoxTooltip
	{
		get => _findBoxTooltip;
		init => _findBoxTooltip = value ?? throw new ArgumentNullException(nameof(FindBoxTooltip));
	}

	/// <summary>The name that assistive technology reads for the replace box; defaults to <c>Replace with</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceBoxName
	{
		get => _replaceBoxName;
		init => _replaceBoxName = value ?? throw new ArgumentNullException(nameof(ReplaceBoxName));
	}

	/// <summary>The tooltip of the replace box; defaults to <c>Replace</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceBoxTooltip
	{
		get => _replaceBoxTooltip;
		init => _replaceBoxTooltip = value ?? throw new ArgumentNullException(nameof(ReplaceBoxTooltip));
	}

	/// <summary>
	/// The name that assistive technology reads for the match case switch; defaults to <c>Match case</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string MatchCaseName
	{
		get => _matchCaseName;
		init => _matchCaseName = value ?? throw new ArgumentNullException(nameof(MatchCaseName));
	}

	/// <summary>
	/// The tooltip of the match case switch, to which the bar appends its key, as in "Match case (Alt+C)"; defaults to
	/// <c>Match case</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string MatchCaseTooltip
	{
		get => _matchCaseTooltip;
		init => _matchCaseTooltip = value ?? throw new ArgumentNullException(nameof(MatchCaseTooltip));
	}

	/// <summary>
	/// The name that assistive technology reads for the whole word switch; defaults to <c>Match whole word</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string MatchWholeWordName
	{
		get => _matchWholeWordName;
		init => _matchWholeWordName = value ?? throw new ArgumentNullException(nameof(MatchWholeWordName));
	}

	/// <summary>
	/// The tooltip of the whole word switch, to which the bar appends its key, as in "Match whole word (Alt+W)"; defaults
	/// to <c>Match whole word</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string MatchWholeWordTooltip
	{
		get => _matchWholeWordTooltip;
		init => _matchWholeWordTooltip = value ?? throw new ArgumentNullException(nameof(MatchWholeWordTooltip));
	}

	/// <summary>
	/// The name that assistive technology reads for the regular expression switch; defaults to <c>Use regular
	/// expression</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string UseRegexName
	{
		get => _useRegexName;
		init => _useRegexName = value ?? throw new ArgumentNullException(nameof(UseRegexName));
	}

	/// <summary>
	/// The tooltip of the regular expression switch, to which the bar appends its key, as in "Use regular expression
	/// (Alt+R)"; defaults to <c>Use regular expression</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string UseRegexTooltip
	{
		get => _useRegexTooltip;
		init => _useRegexTooltip = value ?? throw new ArgumentNullException(nameof(UseRegexTooltip));
	}

	/// <summary>
	/// The name that assistive technology reads for the preserve case switch; defaults to <c>Preserve case</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string PreserveCaseName
	{
		get => _preserveCaseName;
		init => _preserveCaseName = value ?? throw new ArgumentNullException(nameof(PreserveCaseName));
	}

	/// <summary>
	/// The tooltip of the preserve case switch, to which the bar appends its key, as in "Preserve case (Alt+P)"; defaults
	/// to <c>Preserve case</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string PreserveCaseTooltip
	{
		get => _preserveCaseTooltip;
		init => _preserveCaseTooltip = value ?? throw new ArgumentNullException(nameof(PreserveCaseTooltip));
	}

	/// <summary>
	/// The name that assistive technology reads for the selection scope switch; defaults to <c>Find in selection</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string SelectionScopeName
	{
		get => _selectionScopeName;
		init => _selectionScopeName = value ?? throw new ArgumentNullException(nameof(SelectionScopeName));
	}

	/// <summary>
	/// The tooltip of the selection scope switch, to which the bar appends its key, as in "Find in selection (Alt+L)";
	/// defaults to <c>Find in selection</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string SelectionScopeTooltip
	{
		get => _selectionScopeTooltip;
		init => _selectionScopeTooltip = value ?? throw new ArgumentNullException(nameof(SelectionScopeTooltip));
	}

	/// <summary>
	/// The name that assistive technology reads for the switch that shows the replace row; defaults to <c>Show
	/// replace</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceToggleName
	{
		get => _replaceToggleName;
		init => _replaceToggleName = value ?? throw new ArgumentNullException(nameof(ReplaceToggleName));
	}

	/// <summary>The tooltip of the switch that shows the replace row; defaults to <c>Show replace</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceToggleTooltip
	{
		get => _replaceToggleTooltip;
		init => _replaceToggleTooltip = value ?? throw new ArgumentNullException(nameof(ReplaceToggleTooltip));
	}

	/// <summary>
	/// The name that assistive technology reads for the previous match button; defaults to <c>Previous match</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string PreviousName
	{
		get => _previousName;
		init => _previousName = value ?? throw new ArgumentNullException(nameof(PreviousName));
	}

	/// <summary>
	/// The tooltip of the previous match button, to which the bar appends its key, as in "Previous match (Shift+Enter)";
	/// defaults to <c>Previous match</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string PreviousTooltip
	{
		get => _previousTooltip;
		init => _previousTooltip = value ?? throw new ArgumentNullException(nameof(PreviousTooltip));
	}

	/// <summary>
	/// The name that assistive technology reads for the next match button; defaults to <c>Next match</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string NextName
	{
		get => _nextName;
		init => _nextName = value ?? throw new ArgumentNullException(nameof(NextName));
	}

	/// <summary>
	/// The tooltip of the next match button, to which the bar appends its key, as in "Next match (Enter)"; defaults to
	/// <c>Next match</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string NextTooltip
	{
		get => _nextTooltip;
		init => _nextTooltip = value ?? throw new ArgumentNullException(nameof(NextTooltip));
	}

	/// <summary>The name that assistive technology reads for the close button; defaults to <c>Close</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string CloseName
	{
		get => _closeName;
		init => _closeName = value ?? throw new ArgumentNullException(nameof(CloseName));
	}

	/// <summary>
	/// The tooltip of the close button, to which the bar appends its key, as in "Close (Esc)"; defaults to <c>Close</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string CloseTooltip
	{
		get => _closeTooltip;
		init => _closeTooltip = value ?? throw new ArgumentNullException(nameof(CloseTooltip));
	}

	/// <summary>The name that assistive technology reads for the replace button; defaults to <c>Replace</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceName
	{
		get => _replaceName;
		init => _replaceName = value ?? throw new ArgumentNullException(nameof(ReplaceName));
	}

	/// <summary>
	/// The tooltip of the replace button, to which the bar appends its key, as in "Replace (Enter)"; defaults to
	/// <c>Replace</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceTooltip
	{
		get => _replaceTooltip;
		init => _replaceTooltip = value ?? throw new ArgumentNullException(nameof(ReplaceTooltip));
	}

	/// <summary>
	/// The name that assistive technology reads for the replace all button; defaults to <c>Replace all</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceAllName
	{
		get => _replaceAllName;
		init => _replaceAllName = value ?? throw new ArgumentNullException(nameof(ReplaceAllName));
	}

	/// <summary>
	/// The tooltip of the replace all button, to which the bar appends its key, as in "Replace all (Ctrl+Alt+Enter)";
	/// defaults to <c>Replace all</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceAllTooltip
	{
		get => _replaceAllTooltip;
		init => _replaceAllTooltip = value ?? throw new ArgumentNullException(nameof(ReplaceAllTooltip));
	}

	/// <summary>The counter text while a search runs in the background; defaults to <c>Searching...</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string Searching
	{
		get => _searching;
		init => _searching = value ?? throw new ArgumentNullException(nameof(Searching));
	}

	/// <summary>The counter text of a search that ran past its time cap; defaults to <c>Too slow</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string TooSlow
	{
		get => _tooSlow;
		init => _tooSlow = value ?? throw new ArgumentNullException(nameof(TooSlow));
	}

	/// <summary>The counter text of a replace all whose result would be too large; defaults to <c>Too large</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string TooLarge
	{
		get => _tooLarge;
		init => _tooLarge = value ?? throw new ArgumentNullException(nameof(TooLarge));
	}

	/// <summary>
	/// The counter text of a regular expression that does not parse; defaults to <c>Invalid pattern</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string InvalidPattern
	{
		get => _invalidPattern;
		init => _invalidPattern = value ?? throw new ArgumentNullException(nameof(InvalidPattern));
	}

	/// <summary>The counter text of a query that matches nothing; defaults to <c>No results</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string NoResults
	{
		get => _noResults;
		init => _noResults = value ?? throw new ArgumentNullException(nameof(NoResults));
	}

	/// <summary>The composite format of the counter text of a query with matches; defaults to <c>{0} of {1}</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks>
	/// <c>{0}</c> is the one-based index of the current match, or "?" while none is current. <c>{1}</c> is the number of
	/// matches, followed by "+" when the text holds more.
	/// </remarks>
	public string MatchPositionFormat
	{
		get => _matchPositionFormat;
		init => _matchPositionFormat = CompositeFormatValidation.Require(value ?? throw new ArgumentNullException(nameof(MatchPositionFormat)), nameof(MatchPositionFormat), 2);
	}

	/// <summary>
	/// The reason that the controller reports for a search that ran past its time cap; defaults to <c>The search took too
	/// long. Use a simpler pattern.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string SearchTimedOut
	{
		get => _searchTimedOut;
		init => _searchTimedOut = value ?? throw new ArgumentNullException(nameof(SearchTimedOut));
	}

	/// <summary>
	/// The composite format of the reason that the controller reports for a replace all whose result is too long; defaults
	/// to <c>Replace All would make the text longer than {0:N0} characters, so nothing was replaced.</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the longest result in characters, formatted with the current culture.</remarks>
	public string ReplaceTooLargeFormat
	{
		get => _replaceTooLargeFormat;
		init => _replaceTooLargeFormat = CompositeFormatValidation.Require(value ?? throw new ArgumentNullException(nameof(ReplaceTooLargeFormat)), nameof(ReplaceTooLargeFormat), 1);
	}

	/// <summary>The caption of the replace button in the default template; defaults to <c>Replace</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceCaption
	{
		get => _replaceCaption;
		init => _replaceCaption = value ?? throw new ArgumentNullException(nameof(ReplaceCaption));
	}

	/// <summary>The caption of the replace all button in the default template; defaults to <c>All</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceAllCaption
	{
		get => _replaceAllCaption;
		init => _replaceAllCaption = value ?? throw new ArgumentNullException(nameof(ReplaceAllCaption));
	}

	/// <summary>The caption of the selection scope switch in the default template; defaults to <c>Sel</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string SelectionScopeCaption
	{
		get => _selectionScopeCaption;
		init => _selectionScopeCaption = value ?? throw new ArgumentNullException(nameof(SelectionScopeCaption));
	}
	/// <summary>
	/// The composite format that adds the key of a control to its tooltip; defaults to <c>{0} ({1})</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the tooltip of the control, and <c>{1}</c> is its key text, such as <see cref="NextKeyText"/>.</remarks>
	public string TooltipWithKeyFormat
	{
		get => _tooltipWithKeyFormat;
		init => _tooltipWithKeyFormat = CompositeFormatValidation.Require(value ?? throw new ArgumentNullException(nameof(TooltipWithKeyFormat)), nameof(TooltipWithKeyFormat), 2);
	}

	/// <summary>
	/// The key text that the tooltip of the match case switch names; defaults to <c>Alt+C</c>. An empty text leaves the
	/// tooltip as it is.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string MatchCaseKeyText
	{
		get => _matchCaseKeyText;
		init => _matchCaseKeyText = value ?? throw new ArgumentNullException(nameof(MatchCaseKeyText));
	}

	/// <summary>
	/// The key text that the tooltip of the match whole word switch names; defaults to <c>Alt+W</c>. An empty text leaves
	/// the tooltip as it is.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string MatchWholeWordKeyText
	{
		get => _matchWholeWordKeyText;
		init => _matchWholeWordKeyText = value ?? throw new ArgumentNullException(nameof(MatchWholeWordKeyText));
	}

	/// <summary>
	/// The key text that the tooltip of the regular expression switch names; defaults to <c>Alt+R</c>. An empty text
	/// leaves the tooltip as it is.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string UseRegexKeyText
	{
		get => _useRegexKeyText;
		init => _useRegexKeyText = value ?? throw new ArgumentNullException(nameof(UseRegexKeyText));
	}

	/// <summary>
	/// The key text that the tooltip of the preserve case switch names; defaults to <c>Alt+P</c>. An empty text leaves the
	/// tooltip as it is.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string PreserveCaseKeyText
	{
		get => _preserveCaseKeyText;
		init => _preserveCaseKeyText = value ?? throw new ArgumentNullException(nameof(PreserveCaseKeyText));
	}

	/// <summary>
	/// The key text that the tooltip of the selection scope switch names; defaults to <c>Alt+L</c>. An empty text leaves
	/// the tooltip as it is.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string SelectionScopeKeyText
	{
		get => _selectionScopeKeyText;
		init => _selectionScopeKeyText = value ?? throw new ArgumentNullException(nameof(SelectionScopeKeyText));
	}

	/// <summary>
	/// The key text that the tooltip of the previous match button names; defaults to <c>Shift+Enter</c>. An empty text
	/// leaves the tooltip as it is.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string PreviousKeyText
	{
		get => _previousKeyText;
		init => _previousKeyText = value ?? throw new ArgumentNullException(nameof(PreviousKeyText));
	}

	/// <summary>
	/// The key text that the tooltip of the next match button names; defaults to <c>Enter</c>. An empty text leaves the
	/// tooltip as it is.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string NextKeyText
	{
		get => _nextKeyText;
		init => _nextKeyText = value ?? throw new ArgumentNullException(nameof(NextKeyText));
	}

	/// <summary>
	/// The key text that the tooltip of the close button names; defaults to <c>Esc</c>. An empty text leaves the tooltip
	/// as it is.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string CloseKeyText
	{
		get => _closeKeyText;
		init => _closeKeyText = value ?? throw new ArgumentNullException(nameof(CloseKeyText));
	}

	/// <summary>
	/// The key text that the tooltip of the replace button names; defaults to <c>Enter</c>. An empty text leaves the
	/// tooltip as it is.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceKeyText
	{
		get => _replaceKeyText;
		init => _replaceKeyText = value ?? throw new ArgumentNullException(nameof(ReplaceKeyText));
	}

	/// <summary>
	/// The key text that the tooltip of the replace all button names; defaults to <c>Ctrl+Alt+Enter</c>. An empty text
	/// leaves the tooltip as it is.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceAllKeyText
	{
		get => _replaceAllKeyText;
		init => _replaceAllKeyText = value ?? throw new ArgumentNullException(nameof(ReplaceAllKeyText));
	}

	/// <summary>
	/// The text that <c>{0}</c> of <see cref="MatchPositionFormat"/> shows while no match is current; defaults to
	/// <c>?</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string UnknownPosition
	{
		get => _unknownPosition;
		init => _unknownPosition = value ?? throw new ArgumentNullException(nameof(UnknownPosition));
	}

	/// <summary>
	/// The text that follows the number of matches in <c>{1}</c> of <see cref="MatchPositionFormat"/> when the text holds
	/// more; defaults to <c>+</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string MoreMatchesSuffix
	{
		get => _moreMatchesSuffix;
		init => _moreMatchesSuffix = value ?? throw new ArgumentNullException(nameof(MoreMatchesSuffix));
	}
}
