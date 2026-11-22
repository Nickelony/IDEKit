using System.Globalization;

namespace Nickelony.CodeKit.Editor.FindReplace;

/// <summary>The texts of a find bar and of its controller, which a host replaces to translate them.</summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the texts needed with a <c>with</c> expression; each text rejects
/// <see langword="null"/> when it is assigned, and a composite format also rejects a string that is no format. The bar
/// appends the key of a tooltip itself, so a translation holds the words only.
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

	/// <summary>The English texts.</summary>
	public static FindBarLabels Default { get; } = new();

	/// <summary>
	/// The name that assistive technology reads for the bar when the host set none; the default is "Find and replace".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string AutomationName
	{
		get => _automationName;
		init => _automationName = value ?? throw new ArgumentNullException(nameof(AutomationName));
	}

	/// <summary>The name that assistive technology reads for the query box; the default is "Find".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string FindBoxName
	{
		get => _findBoxName;
		init => _findBoxName = value ?? throw new ArgumentNullException(nameof(FindBoxName));
	}

	/// <summary>The tooltip of the query box; the default is "Find".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string FindBoxTooltip
	{
		get => _findBoxTooltip;
		init => _findBoxTooltip = value ?? throw new ArgumentNullException(nameof(FindBoxTooltip));
	}

	/// <summary>The name that assistive technology reads for the replace box; the default is "Replace with".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceBoxName
	{
		get => _replaceBoxName;
		init => _replaceBoxName = value ?? throw new ArgumentNullException(nameof(ReplaceBoxName));
	}

	/// <summary>The tooltip of the replace box; the default is "Replace".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceBoxTooltip
	{
		get => _replaceBoxTooltip;
		init => _replaceBoxTooltip = value ?? throw new ArgumentNullException(nameof(ReplaceBoxTooltip));
	}

	/// <summary>The name that assistive technology reads for the match case switch; the default is "Match case".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string MatchCaseName
	{
		get => _matchCaseName;
		init => _matchCaseName = value ?? throw new ArgumentNullException(nameof(MatchCaseName));
	}

	/// <summary>
	/// The tooltip of the match case switch, to which the bar appends its key, as in "Match case (Alt+C)"; the default is
	/// "Match case".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string MatchCaseTooltip
	{
		get => _matchCaseTooltip;
		init => _matchCaseTooltip = value ?? throw new ArgumentNullException(nameof(MatchCaseTooltip));
	}

	/// <summary>
	/// The name that assistive technology reads for the whole word switch; the default is "Match whole word".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string MatchWholeWordName
	{
		get => _matchWholeWordName;
		init => _matchWholeWordName = value ?? throw new ArgumentNullException(nameof(MatchWholeWordName));
	}

	/// <summary>
	/// The tooltip of the whole word switch, to which the bar appends its key, as in "Match whole word (Alt+W)"; the
	/// default is "Match whole word".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string MatchWholeWordTooltip
	{
		get => _matchWholeWordTooltip;
		init => _matchWholeWordTooltip = value ?? throw new ArgumentNullException(nameof(MatchWholeWordTooltip));
	}

	/// <summary>
	/// The name that assistive technology reads for the regular expression switch; the default is "Use regular
	/// expression".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string UseRegexName
	{
		get => _useRegexName;
		init => _useRegexName = value ?? throw new ArgumentNullException(nameof(UseRegexName));
	}

	/// <summary>
	/// The tooltip of the regular expression switch, to which the bar appends its key, as in "Use regular expression
	/// (Alt+R)"; the default is "Use regular expression".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string UseRegexTooltip
	{
		get => _useRegexTooltip;
		init => _useRegexTooltip = value ?? throw new ArgumentNullException(nameof(UseRegexTooltip));
	}

	/// <summary>
	/// The name that assistive technology reads for the preserve case switch; the default is "Preserve case".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string PreserveCaseName
	{
		get => _preserveCaseName;
		init => _preserveCaseName = value ?? throw new ArgumentNullException(nameof(PreserveCaseName));
	}

	/// <summary>
	/// The tooltip of the preserve case switch, to which the bar appends its key, as in "Preserve case (Alt+P)"; the
	/// default is "Preserve case".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string PreserveCaseTooltip
	{
		get => _preserveCaseTooltip;
		init => _preserveCaseTooltip = value ?? throw new ArgumentNullException(nameof(PreserveCaseTooltip));
	}

	/// <summary>
	/// The name that assistive technology reads for the selection scope switch; the default is "Find in selection".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string SelectionScopeName
	{
		get => _selectionScopeName;
		init => _selectionScopeName = value ?? throw new ArgumentNullException(nameof(SelectionScopeName));
	}

	/// <summary>
	/// The tooltip of the selection scope switch, to which the bar appends its key, as in "Find in selection (Alt+L)"; the
	/// default is "Find in selection".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string SelectionScopeTooltip
	{
		get => _selectionScopeTooltip;
		init => _selectionScopeTooltip = value ?? throw new ArgumentNullException(nameof(SelectionScopeTooltip));
	}

	/// <summary>
	/// The name that assistive technology reads for the switch that shows the replace row; the default is "Show replace".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceToggleName
	{
		get => _replaceToggleName;
		init => _replaceToggleName = value ?? throw new ArgumentNullException(nameof(ReplaceToggleName));
	}

	/// <summary>The tooltip of the switch that shows the replace row; the default is "Show replace".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceToggleTooltip
	{
		get => _replaceToggleTooltip;
		init => _replaceToggleTooltip = value ?? throw new ArgumentNullException(nameof(ReplaceToggleTooltip));
	}

	/// <summary>
	/// The name that assistive technology reads for the previous match button; the default is "Previous match".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string PreviousName
	{
		get => _previousName;
		init => _previousName = value ?? throw new ArgumentNullException(nameof(PreviousName));
	}

	/// <summary>
	/// The tooltip of the previous match button, to which the bar appends its key, as in "Previous match (Shift+Enter)";
	/// the default is "Previous match".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string PreviousTooltip
	{
		get => _previousTooltip;
		init => _previousTooltip = value ?? throw new ArgumentNullException(nameof(PreviousTooltip));
	}

	/// <summary>The name that assistive technology reads for the next match button; the default is "Next match".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string NextName
	{
		get => _nextName;
		init => _nextName = value ?? throw new ArgumentNullException(nameof(NextName));
	}

	/// <summary>
	/// The tooltip of the next match button, to which the bar appends its key, as in "Next match (Enter)"; the default is
	/// "Next match".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string NextTooltip
	{
		get => _nextTooltip;
		init => _nextTooltip = value ?? throw new ArgumentNullException(nameof(NextTooltip));
	}

	/// <summary>The name that assistive technology reads for the close button; the default is "Close".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string CloseName
	{
		get => _closeName;
		init => _closeName = value ?? throw new ArgumentNullException(nameof(CloseName));
	}

	/// <summary>
	/// The tooltip of the close button, to which the bar appends its key, as in "Close (Esc)"; the default is "Close".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string CloseTooltip
	{
		get => _closeTooltip;
		init => _closeTooltip = value ?? throw new ArgumentNullException(nameof(CloseTooltip));
	}

	/// <summary>The name that assistive technology reads for the replace button; the default is "Replace".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceName
	{
		get => _replaceName;
		init => _replaceName = value ?? throw new ArgumentNullException(nameof(ReplaceName));
	}

	/// <summary>
	/// The tooltip of the replace button, to which the bar appends its key, as in "Replace (Enter)"; the default is
	/// "Replace".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceTooltip
	{
		get => _replaceTooltip;
		init => _replaceTooltip = value ?? throw new ArgumentNullException(nameof(ReplaceTooltip));
	}

	/// <summary>
	/// The name that assistive technology reads for the replace all button; the default is "Replace all".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceAllName
	{
		get => _replaceAllName;
		init => _replaceAllName = value ?? throw new ArgumentNullException(nameof(ReplaceAllName));
	}

	/// <summary>
	/// The tooltip of the replace all button, to which the bar appends its key, as in "Replace all (Ctrl+Alt+Enter)"; the
	/// default is "Replace all".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceAllTooltip
	{
		get => _replaceAllTooltip;
		init => _replaceAllTooltip = value ?? throw new ArgumentNullException(nameof(ReplaceAllTooltip));
	}

	/// <summary>The counter text while a search runs in the background; the default is "Searching...".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string Searching
	{
		get => _searching;
		init => _searching = value ?? throw new ArgumentNullException(nameof(Searching));
	}

	/// <summary>The counter text of a search that ran past its time cap; the default is "Too slow".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string TooSlow
	{
		get => _tooSlow;
		init => _tooSlow = value ?? throw new ArgumentNullException(nameof(TooSlow));
	}

	/// <summary>The counter text of a replace all whose result would be too large; the default is "Too large".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string TooLarge
	{
		get => _tooLarge;
		init => _tooLarge = value ?? throw new ArgumentNullException(nameof(TooLarge));
	}

	/// <summary>The counter text of a regular expression that does not parse; the default is "Invalid pattern".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string InvalidPattern
	{
		get => _invalidPattern;
		init => _invalidPattern = value ?? throw new ArgumentNullException(nameof(InvalidPattern));
	}

	/// <summary>The counter text of a query that matches nothing; the default is "No results".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string NoResults
	{
		get => _noResults;
		init => _noResults = value ?? throw new ArgumentNullException(nameof(NoResults));
	}

	/// <summary>The composite format of the counter text of a query with matches; the default is "{0} of {1}".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks>
	/// <c>{0}</c> is the one-based index of the current match, or "?" while none is current. <c>{1}</c> is the number of
	/// matches, followed by "+" when the text holds more.
	/// </remarks>
	public string MatchPositionFormat
	{
		get => _matchPositionFormat;
		init => _matchPositionFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(MatchPositionFormat)), nameof(MatchPositionFormat));
	}

	/// <summary>
	/// The reason that the controller reports for a search that ran past its time cap; the default is "The search took too
	/// long. Use a simpler pattern.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string SearchTimedOut
	{
		get => _searchTimedOut;
		init => _searchTimedOut = value ?? throw new ArgumentNullException(nameof(SearchTimedOut));
	}

	/// <summary>
	/// The composite format of the reason that the controller reports for a replace all whose result is too long; the
	/// default is "Replace All would make the text longer than {0:N0} characters, so nothing was replaced.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is no composite format string.</exception>
	/// <remarks><c>{0}</c> is the longest result in characters, formatted with the current culture.</remarks>
	public string ReplaceTooLargeFormat
	{
		get => _replaceTooLargeFormat;
		init => _replaceTooLargeFormat = RequireFormat(value ?? throw new ArgumentNullException(nameof(ReplaceTooLargeFormat)), nameof(ReplaceTooLargeFormat));
	}

	/// <summary>The caption of the replace button in the default template; the default is "Replace".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceCaption
	{
		get => _replaceCaption;
		init => _replaceCaption = value ?? throw new ArgumentNullException(nameof(ReplaceCaption));
	}

	/// <summary>The caption of the replace all button in the default template; the default is "All".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ReplaceAllCaption
	{
		get => _replaceAllCaption;
		init => _replaceAllCaption = value ?? throw new ArgumentNullException(nameof(ReplaceAllCaption));
	}

	/// <summary>The caption of the selection scope switch in the default template; the default is "Sel".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string SelectionScopeCaption
	{
		get => _selectionScopeCaption;
		init => _selectionScopeCaption = value ?? throw new ArgumentNullException(nameof(SelectionScopeCaption));
	}

	private static string RequireFormat(string value, string propertyName)
	{
		try
		{
			_ = string.Format(CultureInfo.InvariantCulture, value, 0L, 0L);
		}
		catch (FormatException exception)
		{
			throw new ArgumentException("The text is no composite format string.", propertyName, exception);
		}

		return value;
	}
}
