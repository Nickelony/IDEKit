using Nickelony.Toolkit.Localization;

namespace Nickelony.CodeKit.Editor.FindReplace;

/// <summary>The texts of a find bar and of its controller, which a host replaces to translate them.</summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the texts needed with a <c>with</c> expression; each text rejects
/// <see langword="null"/> when it is assigned, and a composite format also rejects a string that is no composite format
/// or that names an argument past the ones its call supplies. The bar adds the key text of a control to its tooltip
/// through <see cref="TooltipWithKeyFormat"/>, so a translation holds the words and the names of the keys.
/// </remarks>
public sealed record FindBarLabels
{
	private string _automationName = "Find and replace";
	private string _findBoxName = "Find";
	private string _findBoxTooltip = "Find";
	private string _replaceBoxName = "Replace";
	private string _replaceBoxTooltip = "Replace";
	private string _findBoxPlaceholder = "Find";
	private string _replaceBoxPlaceholder = "Replace";
	private string _matchCaseName = "Match Case";
	private string _matchCaseTooltip = "Match Case";
	private string _matchWholeWordName = "Match Whole Word";
	private string _matchWholeWordTooltip = "Match Whole Word";
	private string _useRegexName = "Use Regular Expression";
	private string _useRegexTooltip = "Use Regular Expression";
	private string _preserveCaseName = "Preserve Case";
	private string _preserveCaseTooltip = "Preserve Case";
	private string _selectionScopeName = "Find in Selection";
	private string _selectionScopeTooltip = "Find in Selection";
	private string _replaceToggleName = "Toggle Replace";
	private string _replaceToggleTooltip = "Toggle Replace";
	private string _previousName = "Find Previous";
	private string _previousTooltip = "Find Previous";
	private string _nextName = "Find Next";
	private string _nextTooltip = "Find Next";
	private string _closeName = "Close";
	private string _closeTooltip = "Close";
	private string _replaceName = "Replace Next";
	private string _replaceTooltip = "Replace Next";
	private string _replaceAllName = "Replace All";
	private string _replaceAllTooltip = "Replace All";
	private string _searching = "Searching...";
	private string _tooSlow = "Too slow";
	private string _tooLarge = "Too large";
	private string _invalidPattern = "Invalid pattern";
	private string _noResults = "No results";
	private string _matchPositionFormat = "{0} of {1}";
	private string _searchTimedOut = "The search took too long. Use a simpler pattern.";
	private string _replaceTooLargeFormat = "Replace All would make the text longer than {0:N0} characters, so nothing was replaced.";
	private string _tooltipWithKeyFormat = "{0} ({1})";
	private string _matchCaseKeyText = "Alt+C";
	private string _matchWholeWordKeyText = "Alt+W";
	private string _useRegexKeyText = "Alt+R";
	private string _preserveCaseKeyText = "Alt+P";
	private string _selectionScopeKeyText = "Alt+L";
	private string _previousKeyText = "Shift+F3";
	private string _nextKeyText = "F3";
	private string _closeKeyText = "Escape";
	private string _replaceKeyText = "Enter";
	private string _replaceAllKeyText = "Ctrl+Alt+Enter";
	private string _unknownPosition = "?";
	private string _moreMatchesSuffix = "+";
	private string _findNextMenuName = "Find Next options";
	private string _findAllName = "Find All";
	private string _findAllTooltip = "Find All";
	private string _findAllKeyText = "";
	private string _clearName = "Clear";
	private string _clearTooltip = "Clear";
	private string _findHistoryName = "Search history";
	private string _findHistoryTooltip = "Recent searches";
	private string _replaceHistoryName = "Replace history";
	private string _replaceHistoryTooltip = "Recent replacements";
	private string _historyKeyText = "Alt+Down";
	private string _scopeName = "Search scope";
	private string _scopeTooltip = "Search scope";
	private string _scopeBlockFormat = "Current block ({0})";
	private string _scopeSelectionText = "Selection";
	private string _scopeDocumentText = "Current document";
	private string _scopeOpenDocumentsText = "All open documents";
	private string _scopeProjectText = "Current project";
	private string _resizeName = "Resize the find widget";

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

	/// <summary>The text that the empty query box shows in place of a query; defaults to <c>Find</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string FindBoxPlaceholder
	{
		get => _findBoxPlaceholder;
		init => _findBoxPlaceholder = value ?? throw new ArgumentNullException(nameof(FindBoxPlaceholder));
	}

	/// <summary>The text that the empty replace box shows in place of a replacement; defaults to <c>Replace</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceBoxPlaceholder
	{
		get => _replaceBoxPlaceholder;
		init => _replaceBoxPlaceholder = value ?? throw new ArgumentNullException(nameof(ReplaceBoxPlaceholder));
	}

	/// <summary>The name that assistive technology reads for the replace box; defaults to <c>Replace</c>.</summary>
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
	/// The name that assistive technology reads for the match case switch; defaults to <c>Match Case</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string MatchCaseName
	{
		get => _matchCaseName;
		init => _matchCaseName = value ?? throw new ArgumentNullException(nameof(MatchCaseName));
	}

	/// <summary>
	/// The tooltip of the match case switch, to which the bar appends its key, as in "Match Case (Alt+C)"; defaults to
	/// <c>Match Case</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string MatchCaseTooltip
	{
		get => _matchCaseTooltip;
		init => _matchCaseTooltip = value ?? throw new ArgumentNullException(nameof(MatchCaseTooltip));
	}

	/// <summary>
	/// The name that assistive technology reads for the whole word switch; defaults to <c>Match Whole Word</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string MatchWholeWordName
	{
		get => _matchWholeWordName;
		init => _matchWholeWordName = value ?? throw new ArgumentNullException(nameof(MatchWholeWordName));
	}

	/// <summary>
	/// The tooltip of the whole word switch, to which the bar appends its key, as in "Match Whole Word (Alt+W)"; defaults
	/// to <c>Match Whole Word</c>.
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
	/// The tooltip of the regular expression switch, to which the bar appends its key, as in "Use Regular Expression
	/// (Alt+R)"; defaults to <c>Use Regular Expression</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string UseRegexTooltip
	{
		get => _useRegexTooltip;
		init => _useRegexTooltip = value ?? throw new ArgumentNullException(nameof(UseRegexTooltip));
	}

	/// <summary>
	/// The name that assistive technology reads for the preserve case switch; defaults to <c>Preserve Case</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string PreserveCaseName
	{
		get => _preserveCaseName;
		init => _preserveCaseName = value ?? throw new ArgumentNullException(nameof(PreserveCaseName));
	}

	/// <summary>
	/// The tooltip of the preserve case switch, to which the bar appends its key, as in "Preserve Case (Alt+P)"; defaults
	/// to <c>Preserve Case</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string PreserveCaseTooltip
	{
		get => _preserveCaseTooltip;
		init => _preserveCaseTooltip = value ?? throw new ArgumentNullException(nameof(PreserveCaseTooltip));
	}

	/// <summary>
	/// The name that assistive technology reads for the selection scope switch; defaults to <c>Find in Selection</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string SelectionScopeName
	{
		get => _selectionScopeName;
		init => _selectionScopeName = value ?? throw new ArgumentNullException(nameof(SelectionScopeName));
	}

	/// <summary>
	/// The tooltip of the selection scope switch, to which the bar appends its key, as in "Find in Selection (Alt+L)";
	/// defaults to <c>Find in Selection</c>.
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

	/// <summary>The tooltip of the switch that shows the replace row; defaults to <c>Toggle Replace</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceToggleTooltip
	{
		get => _replaceToggleTooltip;
		init => _replaceToggleTooltip = value ?? throw new ArgumentNullException(nameof(ReplaceToggleTooltip));
	}

	/// <summary>
	/// The name that assistive technology reads for the previous match button; defaults to <c>Find Previous</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string PreviousName
	{
		get => _previousName;
		init => _previousName = value ?? throw new ArgumentNullException(nameof(PreviousName));
	}

	/// <summary>
	/// The tooltip of the previous match button, to which the bar appends its key, as in "Find Previous (Shift+F3)";
	/// defaults to <c>Find Previous</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string PreviousTooltip
	{
		get => _previousTooltip;
		init => _previousTooltip = value ?? throw new ArgumentNullException(nameof(PreviousTooltip));
	}

	/// <summary>
	/// The name that assistive technology reads for the next match button; defaults to <c>Find Next</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string NextName
	{
		get => _nextName;
		init => _nextName = value ?? throw new ArgumentNullException(nameof(NextName));
	}

	/// <summary>
	/// The tooltip of the next match button, to which the bar appends its key, as in "Find Next (F3)"; defaults to
	/// <c>Find Next</c>.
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
	/// The tooltip of the close button, to which the bar appends its key, as in "Close (Escape)"; defaults to <c>Close</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string CloseTooltip
	{
		get => _closeTooltip;
		init => _closeTooltip = value ?? throw new ArgumentNullException(nameof(CloseTooltip));
	}

	/// <summary>
	/// The name that assistive technology reads for the replace button, to which the bar appends <see cref="ReplaceKeyText"/>
	/// through <see cref="TooltipWithKeyFormat"/>, so the button and the replace box hold two names; defaults to <c>Replace Next</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceName
	{
		get => _replaceName;
		init => _replaceName = value ?? throw new ArgumentNullException(nameof(ReplaceName));
	}

	/// <summary>
	/// The tooltip of the replace button, to which the bar appends its key, as in "Replace Next (Enter)"; defaults to
	/// <c>Replace Next</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceTooltip
	{
		get => _replaceTooltip;
		init => _replaceTooltip = value ?? throw new ArgumentNullException(nameof(ReplaceTooltip));
	}

	/// <summary>
	/// The name that assistive technology reads for the replace all button, to which the bar appends
	/// <see cref="ReplaceAllKeyText"/> through <see cref="TooltipWithKeyFormat"/>; defaults to <c>Replace All</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceAllName
	{
		get => _replaceAllName;
		init => _replaceAllName = value ?? throw new ArgumentNullException(nameof(ReplaceAllName));
	}

	/// <summary>
	/// The tooltip of the replace all button, to which the bar appends its key, as in "Replace All (Ctrl+Alt+Enter)";
	/// defaults to <c>Replace All</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceAllTooltip
	{
		get => _replaceAllTooltip;
		init => _replaceAllTooltip = value ?? throw new ArgumentNullException(nameof(ReplaceAllTooltip));
	}

	/// <summary>The tooltip of the counter while a search runs in the background; defaults to <c>Searching...</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>The counter itself shows <see cref="UnknownPosition"/> meanwhile.</remarks>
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
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks>
	/// <c>{0}</c> is the one-based index of the current match, or <see cref="UnknownPosition"/> while none is current.
	/// <c>{1}</c> is the number of matches, followed by <see cref="MoreMatchesSuffix"/> when the text holds more.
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
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks><c>{0}</c> is the longest result in characters, formatted with the current culture.</remarks>
	public string ReplaceTooLargeFormat
	{
		get => _replaceTooLargeFormat;
		init => _replaceTooLargeFormat = CompositeFormatValidation.Require(value ?? throw new ArgumentNullException(nameof(ReplaceTooLargeFormat)), nameof(ReplaceTooLargeFormat), 1);
	}

	/// <summary>
	/// The composite format that adds the key of a control to its tooltip; defaults to <c>{0} ({1})</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	/// <remarks>
	/// <c>{0}</c> is the tooltip of the control, and <c>{1}</c> is its key text, such as <see cref="NextKeyText"/>. A control
	/// whose key text is empty keeps its tooltip as it is, without the format.
	/// </remarks>
	public string TooltipWithKeyFormat
	{
		get => _tooltipWithKeyFormat;
		init => _tooltipWithKeyFormat = CompositeFormatValidation.Require(value ?? throw new ArgumentNullException(nameof(TooltipWithKeyFormat)), nameof(TooltipWithKeyFormat), 2);
	}

	/// <summary>The key text that the tooltip of the match case switch names; defaults to <c>Alt+C</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string MatchCaseKeyText
	{
		get => _matchCaseKeyText;
		init => _matchCaseKeyText = value ?? throw new ArgumentNullException(nameof(MatchCaseKeyText));
	}

	/// <summary>The key text that the tooltip of the match whole word switch names; defaults to <c>Alt+W</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string MatchWholeWordKeyText
	{
		get => _matchWholeWordKeyText;
		init => _matchWholeWordKeyText = value ?? throw new ArgumentNullException(nameof(MatchWholeWordKeyText));
	}

	/// <summary>The key text that the tooltip of the regular expression switch names; defaults to <c>Alt+R</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string UseRegexKeyText
	{
		get => _useRegexKeyText;
		init => _useRegexKeyText = value ?? throw new ArgumentNullException(nameof(UseRegexKeyText));
	}

	/// <summary>The key text that the tooltip of the preserve case switch names; defaults to <c>Alt+P</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string PreserveCaseKeyText
	{
		get => _preserveCaseKeyText;
		init => _preserveCaseKeyText = value ?? throw new ArgumentNullException(nameof(PreserveCaseKeyText));
	}

	/// <summary>The key text that the tooltip of the selection scope switch names; defaults to <c>Alt+L</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string SelectionScopeKeyText
	{
		get => _selectionScopeKeyText;
		init => _selectionScopeKeyText = value ?? throw new ArgumentNullException(nameof(SelectionScopeKeyText));
	}

	/// <summary>
	/// The key text that the tooltip of the previous match button names; defaults to <c>Shift+F3</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string PreviousKeyText
	{
		get => _previousKeyText;
		init => _previousKeyText = value ?? throw new ArgumentNullException(nameof(PreviousKeyText));
	}

	/// <summary>The key text that the tooltip of the next match button names; defaults to <c>F3</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string NextKeyText
	{
		get => _nextKeyText;
		init => _nextKeyText = value ?? throw new ArgumentNullException(nameof(NextKeyText));
	}

	/// <summary>The key text that the tooltip of the close button names; defaults to <c>Escape</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string CloseKeyText
	{
		get => _closeKeyText;
		init => _closeKeyText = value ?? throw new ArgumentNullException(nameof(CloseKeyText));
	}

	/// <summary>The key text that the tooltip of the replace button names; defaults to <c>Enter</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceKeyText
	{
		get => _replaceKeyText;
		init => _replaceKeyText = value ?? throw new ArgumentNullException(nameof(ReplaceKeyText));
	}

	/// <summary>
	/// The key text that the tooltip of the replace all button names; defaults to <c>Ctrl+Alt+Enter</c>.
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
	/// <summary>The name that assistive technology reads for the arrow of the split button that holds the find next, find previous and find all commands; defaults to <c>Find Next options</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string FindNextMenuName
	{
		get => _findNextMenuName;
		init => _findNextMenuName = value ?? throw new ArgumentNullException(nameof(FindNextMenuName));
	}

	/// <summary>The name that assistive technology reads for the find all command of the split button menu; defaults to <c>Find All</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string FindAllName
	{
		get => _findAllName;
		init => _findAllName = value ?? throw new ArgumentNullException(nameof(FindAllName));
	}

	/// <summary>The tooltip of the find all command of the split button menu; defaults to <c>Find All</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string FindAllTooltip
	{
		get => _findAllTooltip;
		init => _findAllTooltip = value ?? throw new ArgumentNullException(nameof(FindAllTooltip));
	}

	/// <summary>The key text that the tooltip of the find all command names; empty for a command that has no key; defaults to an empty text.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string FindAllKeyText
	{
		get => _findAllKeyText;
		init => _findAllKeyText = value ?? throw new ArgumentNullException(nameof(FindAllKeyText));
	}

	/// <summary>The name that assistive technology reads for the button that clears the query; defaults to <c>Clear</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ClearName
	{
		get => _clearName;
		init => _clearName = value ?? throw new ArgumentNullException(nameof(ClearName));
	}

	/// <summary>The tooltip of the button that clears the query; defaults to <c>Clear</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ClearTooltip
	{
		get => _clearTooltip;
		init => _clearTooltip = value ?? throw new ArgumentNullException(nameof(ClearTooltip));
	}

	/// <summary>The name that assistive technology reads for the button that opens the recent queries; defaults to <c>Search history</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string FindHistoryName
	{
		get => _findHistoryName;
		init => _findHistoryName = value ?? throw new ArgumentNullException(nameof(FindHistoryName));
	}

	/// <summary>The tooltip of the button that opens the recent queries; defaults to <c>Recent searches</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string FindHistoryTooltip
	{
		get => _findHistoryTooltip;
		init => _findHistoryTooltip = value ?? throw new ArgumentNullException(nameof(FindHistoryTooltip));
	}

	/// <summary>The name that assistive technology reads for the button that opens the recent replacements; defaults to <c>Replace history</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceHistoryName
	{
		get => _replaceHistoryName;
		init => _replaceHistoryName = value ?? throw new ArgumentNullException(nameof(ReplaceHistoryName));
	}

	/// <summary>The tooltip of the button that opens the recent replacements; defaults to <c>Recent replacements</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceHistoryTooltip
	{
		get => _replaceHistoryTooltip;
		init => _replaceHistoryTooltip = value ?? throw new ArgumentNullException(nameof(ReplaceHistoryTooltip));
	}

	/// <summary>The key text that the tooltip of a history button names; defaults to <c>Alt+Down</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string HistoryKeyText
	{
		get => _historyKeyText;
		init => _historyKeyText = value ?? throw new ArgumentNullException(nameof(HistoryKeyText));
	}

	/// <summary>The name that assistive technology reads for the list of scopes; defaults to <c>Search scope</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ScopeName
	{
		get => _scopeName;
		init => _scopeName = value ?? throw new ArgumentNullException(nameof(ScopeName));
	}

	/// <summary>The tooltip of the list of scopes; defaults to <c>Search scope</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ScopeTooltip
	{
		get => _scopeTooltip;
		init => _scopeTooltip = value ?? throw new ArgumentNullException(nameof(ScopeTooltip));
	}

	/// <summary>The composite format of the scope of the block around the caret, where <c>{0}</c> is the name of the block; defaults to <c>Current block ({0})</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The assigned value is no composite format string, or it names an argument past the ones its call supplies.
	/// </exception>
	public string ScopeBlockFormat
	{
		get => _scopeBlockFormat;
		init => _scopeBlockFormat = CompositeFormatValidation.Require(value ?? throw new ArgumentNullException(nameof(ScopeBlockFormat)), nameof(ScopeBlockFormat), 1);
	}

	/// <summary>The text of the scope of the selected lines; defaults to <c>Selection</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ScopeSelectionText
	{
		get => _scopeSelectionText;
		init => _scopeSelectionText = value ?? throw new ArgumentNullException(nameof(ScopeSelectionText));
	}

	/// <summary>The text of the scope of the whole document; defaults to <c>Current document</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ScopeDocumentText
	{
		get => _scopeDocumentText;
		init => _scopeDocumentText = value ?? throw new ArgumentNullException(nameof(ScopeDocumentText));
	}

	/// <summary>The text of the scope of every open document; defaults to <c>All open documents</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ScopeOpenDocumentsText
	{
		get => _scopeOpenDocumentsText;
		init => _scopeOpenDocumentsText = value ?? throw new ArgumentNullException(nameof(ScopeOpenDocumentsText));
	}

	/// <summary>The text of the scope of the files of the project; defaults to <c>Current project</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ScopeProjectText
	{
		get => _scopeProjectText;
		init => _scopeProjectText = value ?? throw new ArgumentNullException(nameof(ScopeProjectText));
	}

	/// <summary>The name that assistive technology reads for the grip that sets the width of the bar; defaults to <c>Resize the find widget</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ResizeName
	{
		get => _resizeName;
		init => _resizeName = value ?? throw new ArgumentNullException(nameof(ResizeName));
	}
}
