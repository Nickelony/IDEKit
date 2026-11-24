using System.Globalization;
using Nickelony.CodeKit.Editor.FindReplace;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
#if AVALONIA
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia.Editing;

namespace Nickelony.CodeKit.Editor.Avalonia.FindReplace;

#else
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.Editor.Wpf.Editing;

namespace Nickelony.CodeKit.Editor.Wpf.FindReplace;

#endif // AVALONIA

/// <summary>
/// A find and replace bar for one editor: a query box, a replace box, match toggles, a match counter
/// and the match highlights.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The host places the bar over or beside the editor, for example in the top-right corner of a grid that holds
/// the editor.
/// </description>
/// </item>
/// <item>
/// <description>
/// The bar is hidden until <see cref="Open"/> shows it, and it lives as long as its editor: it subscribes to the editor
/// and adds a <see cref="FindMatchRenderer"/> to its text view.
/// </description>
/// </item>
/// <item>
/// <description>
/// The matching is the exact matching of <see cref="FindController"/>, and a malformed or runaway regular expression
/// shows in the counter instead of throwing.
/// </description>
/// </item>
/// <item>
/// <description>
/// While the bar is open, Enter and Shift+Enter in the query box select the next and the previous match,
/// and Enter in the replace box replaces the current match. Enter on a focused button presses that button.
/// </description>
/// </item>
/// <item>
/// <description>
/// While the bar is open, Ctrl+Alt+Enter replaces every match, and Alt+C, Alt+W, Alt+R, Alt+P and Alt+L
/// toggle match case, whole word, regular expression, preserve case and the selection scope.
/// </description>
/// </item>
/// <item>
/// <description>
/// Esc closes the bar, whether the bar or the editor has the focus, and whether or not <see cref="HandlesEditorKeys"/>
/// is set.
/// </description>
/// </item>
/// <item>
/// <description>
/// With <see cref="HandlesEditorKeys"/>, Ctrl+F and Ctrl+H open the bar, and F3 and Shift+F3 select the next
/// and the previous match, while the editor has the focus.
/// </description>
/// </item>
/// <item>
/// <description>
/// A replacement is one edit batch, so it is one undo step, and anchors in the document move per match.
/// </description>
/// </item>
/// <item>
/// <description>
/// While the bar is open with a query typed, a burst of edits reads the whole text and evaluates the query
/// over it once, at background priority.
/// </description>
/// </item>
/// <item>
/// <description>
/// The cost grows with the document: a text of tens of millions of characters pays a copy of it and several
/// milliseconds of matching after each burst. Close the bar to stop that cost.
/// </description>
/// </item>
/// <item><description>The bar is a lookless control.</description></item>
/// <item>
/// <description>
/// Its default template names the text boxes <c>PART_FindInput</c> and <c>PART_ReplaceInput</c>,
/// the toggle buttons <c>PART_MatchCase</c>, <c>PART_MatchWholeWord</c>, <c>PART_UseRegex</c>, <c>PART_PreserveCase</c>,
/// <c>PART_SelectionScope</c> and <c>PART_ReplaceToggle</c>,
/// and the buttons <c>PART_Previous</c>, <c>PART_Next</c>, <c>PART_Close</c>,
/// <c>PART_Replace</c> and <c>PART_ReplaceAll</c>.
/// </description>
/// </item>
/// <item>
/// <description>
/// The template also names <c>PART_Summary</c>, a text block that the bar makes a polite live region.
/// A template that lacks a part leaves its behavior off.
/// </description>
/// </item>
/// <item>
/// <description>
/// The query, the replacement text and the switches live in the bar while the template lacks their parts,
/// and move into the parts when the template is applied.
/// </description>
/// </item>
/// <item>
/// <description>
/// The look is a key of <see cref="EditorResourceKeys"/> or a property of the control, and the states
/// are <see cref="IsReplaceVisible"/> and <see cref="HasProblem"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// The names, tooltips, placeholders and counter texts come from <see cref="Labels"/>, and a change of it applies
/// while the bar is shown.
/// </description>
/// </item>
/// <item>
/// <description>
/// The counter reads <c>No results</c> while no match exists, <c>3 of 12</c> with the position of the current match,
/// and <c>?</c> while a search runs or no match is current. It is red for a query that finds nothing, and its live
/// region announces the results of the query only, never an empty query or the <c>?</c> of a running search. The previous
/// and next buttons are disabled while no match exists, and keep their state while a search runs, the replace buttons while
/// the query is empty, and the selection scope switch while nothing is selected and the scope is off, as in the find
/// widget of Visual Studio Code.
/// </description>
/// </item>
/// <item>
/// <description>
/// Tab moves the focus in the order of that find widget: the chevron, the query box, the replace box, the three match
/// switches, the preserve-case switch, the previous and next buttons, the selection scope switch, the close
/// button, and the replace buttons. A disabled or hidden control is skipped, and a Tab past either end returns the focus
/// to the editor.
/// </description>
/// </item>
/// <item><description>The call members run on the thread that owns the editor.</description></item>
/// </list>
/// </remarks>
public partial class FindBar
{
	internal const string FindInputPartName = "PART_FindInput";
	internal const string ReplaceInputPartName = "PART_ReplaceInput";
	internal const string MatchCasePartName = "PART_MatchCase";
	internal const string MatchWholeWordPartName = "PART_MatchWholeWord";
	internal const string UseRegexPartName = "PART_UseRegex";
	internal const string PreserveCasePartName = "PART_PreserveCase";
	internal const string SelectionScopePartName = "PART_SelectionScope";
	internal const string ReplaceTogglePartName = "PART_ReplaceToggle";
	internal const string SummaryPartName = "PART_Summary";
	internal const string PreviousPartName = "PART_Previous";
	internal const string NextPartName = "PART_Next";
	internal const string ClosePartName = "PART_Close";
	internal const string ReplacePartName = "PART_Replace";
	internal const string ReplaceAllPartName = "PART_ReplaceAll";

	private readonly TextEditor _editor;
	private readonly List<IDisposable> _partSubscriptions = [];

	private ToggleButton? _matchWholeWord;
	private ToggleButton? _useRegex;
	private ToggleButton? _preserveCase;
	private ToggleButton? _selectionScope;
	private ToggleButton? _replaceToggle;

	private PartSet? _parts;

	// The state of the boxes and the switches while the template lacks their parts; the parts take it over when the template is applied.
	private string _findText = string.Empty;
	private string _replaceInput = string.Empty;

	private bool _matchCaseOn;
	private bool _matchWholeWordOn;
	private bool _useRegexOn;
	private bool _preserveCaseOn;
	private bool _selectionScopeOn;

	private string? _summaryToolTip;

	private TextAnchor? _scopeStart;
	private TextAnchor? _scopeEnd;

	private int _searchOrigin;

	private bool _isSelecting;
	private bool _isAssigning;
	private bool _isRefreshPending;
	private bool _isSelectNearestPending;

	/// <param name="editor">The editor whose text the bar searches.</param>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	public FindBar(TextEditor editor)
	{
		ArgumentNullException.ThrowIfNull(editor);

		_editor = editor;

		// A search that runs past its budget continues off the thread of the editor, and its end comes back there.
		Controller = new FindController(editor.GetCodeEditor().Dispatcher);
		Renderer = new FindMatchRenderer(Controller, editor.TextArea.TextView);

		editor.TextArea.TextView.BackgroundRenderers.Add(Renderer);

		ShowBar(false);

		Controller.Changed += (_, _) => HandleControllerChanged();

		editor.TextChanged += (_, _) => HandleTextChanged();
		editor.DocumentChanged += (_, _) => HandleDocumentChanged();
		editor.TextArea.SelectionChanged += (_, _) => HandleSelectionChanged();

		AttachKeyHandlers();
	}

	/// <summary>
	/// Whether Ctrl+F, Ctrl+H, F3 and Shift+F3 act while the editor has the focus;
	/// the default is <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// A host that routes those strokes itself, for example through a key binding
	/// service that lets the user rebind them, sets this to <see langword="false"/> and calls <see cref="Open"/>,
	/// <see cref="FindNext"/> and <see cref="FindPrevious"/>. Esc still closes the open bar.
	/// </remarks>
	public bool HandlesEditorKeys { get; set; } = true;

	/// <summary>The controller that holds the matches the bar shows.</summary>
	public FindController Controller { get; }

	/// <summary>The renderer that highlights the matches in the text view of the editor.</summary>
	public FindMatchRenderer Renderer { get; }

	/// <summary>Whether the bar is shown.</summary>
	public bool IsOpen { get; private set; }

	/// <summary>The text of the match counter, which the template shows in its summary part.</summary>
	internal string SummaryText { get; private set; } = string.Empty;

	/// <summary>The number of times the counter asked assistive technology to announce its text.</summary>
	internal int SummaryAnnouncementCount { get; private set; }

	/// <summary>The query box, or <see langword="null"/> while the template lacks it.</summary>
	internal TextBox? FindBoxPart { get; private set; }

	/// <summary>The replace box, or <see langword="null"/> while the template lacks it.</summary>
	internal TextBox? ReplaceBoxPart { get; private set; }

	/// <summary>The switch that matches case, or <see langword="null"/> while the template lacks it.</summary>
	internal ToggleButton? MatchCasePart { get; private set; }

	/// <summary>The text block of the match counter, or <see langword="null"/> while the template lacks it.</summary>
	internal TextBlock? SummaryPart { get; private set; }

	/// <summary>
	/// The number of times the template was applied, which stays at one while the bar opens, searches and closes.
	/// </summary>
	internal int TemplateApplyCount { get; private set; }

	private string FindText
	{
		get => FindBoxPart is null ? _findText : FindBoxPart.Text ?? string.Empty;
		set
		{
			_findText = value;

			if (FindBoxPart is not null)
				FindBoxPart.Text = value;
		}
	}

	private string ReplaceInput
	{
		get => ReplaceBoxPart is null ? _replaceInput : ReplaceBoxPart.Text ?? string.Empty;
		set
		{
			_replaceInput = value;

			if (ReplaceBoxPart is not null)
				ReplaceBoxPart.Text = value;
		}
	}

	private bool MatchCaseOn
	{
		get => MatchCasePart is null ? _matchCaseOn : MatchCasePart.IsChecked == true;
		set => SetSwitch(MatchCasePart, ref _matchCaseOn, value);
	}

	private bool MatchWholeWordOn
	{
		get => _matchWholeWord is null ? _matchWholeWordOn : _matchWholeWord.IsChecked == true;
		set => SetSwitch(_matchWholeWord, ref _matchWholeWordOn, value);
	}

	private bool UseRegexOn
	{
		get => _useRegex is null ? _useRegexOn : _useRegex.IsChecked == true;
		set => SetSwitch(_useRegex, ref _useRegexOn, value);
	}

	private bool PreserveCaseOn
	{
		get => _preserveCase is null ? _preserveCaseOn : _preserveCase.IsChecked == true;
		set => SetSwitch(_preserveCase, ref _preserveCaseOn, value);
	}

	private bool SelectionScopeOn
	{
		get => _selectionScope is null ? _selectionScopeOn : _selectionScope.IsChecked == true;
		set => SetSwitch(_selectionScope, ref _selectionScopeOn, value);
	}

	private static void SetSwitch(ToggleButton? part, ref bool state, bool value)
	{
		state = value;

		if (part is not null)
			part.IsChecked = value;
	}

	// Takes the parts of a template. The boxes and the switches take the state the bar kept, and the bar takes the clicks and the edits of the parts.
	private void AttachParts(PartSet parts)
	{
		DetachParts();

		TemplateApplyCount++;

		FindBoxPart = parts.FindBox;
		ReplaceBoxPart = parts.ReplaceBox;
		MatchCasePart = parts.MatchCase;

		_matchWholeWord = parts.MatchWholeWord;
		_useRegex = parts.UseRegex;
		_preserveCase = parts.PreserveCase;
		_selectionScope = parts.SelectionScope;
		_replaceToggle = parts.ReplaceToggle;

		SummaryPart = parts.Summary;

		_parts = parts;

		Assign(() =>
		{
			FindText = _findText;
			ReplaceInput = _replaceInput;
			MatchCaseOn = _matchCaseOn;
			MatchWholeWordOn = _matchWholeWordOn;
			UseRegexOn = _useRegexOn;
			PreserveCaseOn = _preserveCaseOn;
			SelectionScopeOn = _selectionScopeOn;
		});

		// The live setting comes before the text, so the change of the text is announced by its own state.
		PublishSummaryToAutomation(announce: false);

		if (SummaryPart is not null)
			SummaryPart.Text = SummaryText;

		SetSummaryToolTip(_summaryToolTip);
		DescribeParts();

		if (_replaceToggle is not null)
			_replaceToggle.IsChecked = IsReplaceVisible;

		UpdateStates();

		SubscribeText(FindBoxPart, HandleQueryEdited);
		SubscribeText(ReplaceBoxPart, HandleReplaceEdited);

		// A switch acts on its checked state, because a toggle through assistive technology raises no click.
		// A click also returns the focus to the query box.
		foreach (ToggleButton? toggle in new[] { MatchCasePart, _matchWholeWord, _useRegex, _preserveCase })
		{
			SubscribeToggle(toggle, HandleQueryEdited);
			SubscribeClick(toggle, () => FocusQueryBox(selectAll: false));
		}

		SubscribeToggle(_selectionScope, HandleScopeToggled);
		SubscribeToggle(_replaceToggle, () => ShowReplaceRow(_replaceToggle?.IsChecked == true));

		SubscribeClick(_selectionScope, () => FocusQueryBox(selectAll: false));
		SubscribeClick(parts.Previous, () => HandleStepClicked(forward: false));
		SubscribeClick(parts.Next, () => HandleStepClicked(forward: true));
		SubscribeClick(parts.Close, Close);
		SubscribeClick(parts.Replace, () => HandleReplaceClicked(all: false));
		SubscribeClick(parts.ReplaceAll, () => HandleReplaceClicked(all: true));
	}

	// Gives the state of the parts back to the bar before a new template replaces them.
	private void DetachParts()
	{
		foreach (IDisposable subscription in _partSubscriptions)
			subscription.Dispose();

		_partSubscriptions.Clear();

		_findText = FindText;
		_replaceInput = ReplaceInput;
		_matchCaseOn = MatchCaseOn;
		_matchWholeWordOn = MatchWholeWordOn;
		_useRegexOn = UseRegexOn;
		_preserveCaseOn = PreserveCaseOn;
		_selectionScopeOn = SelectionScopeOn;

		FindBoxPart = null;
		ReplaceBoxPart = null;
		MatchCasePart = null;

		_matchWholeWord = null;
		_useRegex = null;
		_preserveCase = null;
		_selectionScope = null;
		_replaceToggle = null;

		SummaryPart = null;

		_parts = null;
	}

	// The tooltips name the keys that the bar handles, so they belong to the behavior and not to the template.
	private void DescribeParts()
	{
		if (_parts is not { } parts)
			return;

		FindBarLabels labels = Labels;

		(Control? Part, string Name, string Tooltip)[] described =
		[
			(FindBoxPart, labels.FindBoxName, labels.FindBoxTooltip),
			(ReplaceBoxPart, labels.ReplaceBoxName, labels.ReplaceBoxTooltip),
			(MatchCasePart, labels.MatchCaseName, WithKey(labels, labels.MatchCaseTooltip, labels.MatchCaseKeyText)),
			(_matchWholeWord, labels.MatchWholeWordName, WithKey(labels, labels.MatchWholeWordTooltip, labels.MatchWholeWordKeyText)),
			(_useRegex, labels.UseRegexName, WithKey(labels, labels.UseRegexTooltip, labels.UseRegexKeyText)),
			(_preserveCase, labels.PreserveCaseName, WithKey(labels, labels.PreserveCaseTooltip, labels.PreserveCaseKeyText)),
			(_selectionScope, labels.SelectionScopeName, WithKey(labels, labels.SelectionScopeTooltip, labels.SelectionScopeKeyText)),
			(_replaceToggle, labels.ReplaceToggleName, labels.ReplaceToggleTooltip),
			(parts.Previous, labels.PreviousName, WithKey(labels, labels.PreviousTooltip, labels.PreviousKeyText)),
			(parts.Next, labels.NextName, WithKey(labels, labels.NextTooltip, labels.NextKeyText)),
			(parts.Close, labels.CloseName, WithKey(labels, labels.CloseTooltip, labels.CloseKeyText)),

			// The buttons are named with their keys, as the find widget names them, so the replace box and the Replace button hold two names.
			(parts.Replace, WithKey(labels, labels.ReplaceName, labels.ReplaceKeyText), WithKey(labels, labels.ReplaceTooltip, labels.ReplaceKeyText)),
			(parts.ReplaceAll, WithKey(labels, labels.ReplaceAllName, labels.ReplaceAllKeyText), WithKey(labels, labels.ReplaceAllTooltip, labels.ReplaceAllKeyText)),
		];

		// A part shows a glyph or a short word, so the name that assistive technology reads is the label of the part, and the tooltip adds the key.
		foreach ((Control? part, string name, string tooltip) in described)
		{
			if (part is not null)
				SetPartDescription(part, name, tooltip);
		}

		if (FindBoxPart is not null)
			ApplyPlaceholder(FindBoxPart, labels.FindBoxPlaceholder);

		if (ReplaceBoxPart is not null)
			ApplyPlaceholder(ReplaceBoxPart, labels.ReplaceBoxPlaceholder);
	}

	private static string WithKey(FindBarLabels labels, string tooltip, string key) =>
		key.Length == 0 ? tooltip : string.Format(CultureInfo.CurrentCulture, labels.TooltipWithKeyFormat, tooltip, key);

	// A change of the labels reaches what the bar set from them: the parts, the counter and the reasons of the controller.
	private void HandleLabelsChanged()
	{
		Controller.Labels = Labels;

		DescribeParts();
		UpdateSummary();
	}

	private void ShowReplaceRow(bool isShown)
	{
		SetReplaceVisible(isShown);
		UpdateStates();

		if (_replaceToggle is not null)
			Assign(() => _replaceToggle.IsChecked = isShown);
	}

	private void FocusQueryBox(bool selectAll)
	{
		if (FindBoxPart is null)
			return;

		FindBoxPart.Focus();

		if (selectAll)
			FindBoxPart.SelectAll();
	}

	// The counter is a live region, and it announces a result of the query only: an empty query at each open and the question mark of a search that
	// runs say nothing a user needs. Avalonia announces from the change of the text, so the live setting of the new state is set before the text.
	private void ShowSummary(string text, bool isProblem, string? toolTip, bool announce)
	{
		SummaryText = text;
		_summaryToolTip = toolTip;

		PublishSummaryToAutomation(announce);

		if (SummaryPart is not null)
			SummaryPart.Text = text;

		if (announce)
			SummaryAnnouncementCount++;

		SetSummaryToolTip(toolTip);
		RaiseSummaryChanged(announce);
		SetHasProblem(isProblem);
		UpdateStates();
	}

	// Raises the live region event of the counter once its text is set. Avalonia has no implementation, because it raises the event itself, from
	// the change of the name of the peer.
	partial void RaiseSummaryChanged(bool announce);

	// Disables a control that has nothing to act on, by the rules of the find widget of Visual Studio Code: the steps need a match, the replace
	// buttons need a query, and the selection scope switch needs a selection to limit to or a scope to take off.
	private void UpdateStates()
	{
		bool hasQuery = Controller.Query.Text.Length > 0;

		// A search that runs in the background has no count yet, and the find widget enables the steps from the count only, so the steps keep the
		// state of the last count meanwhile. A step that a keystroke disabled while it held the focus would move the focus out of the bar.
		if (!IsOpen || !Controller.IsSearching)
		{
			bool hasMatch = IsOpen && hasQuery && Controller.FailureKind == FindFailureKind.None && Controller.Matches.Count > 0;

			SetEnabled(_parts?.Previous, hasMatch);
			SetEnabled(_parts?.Next, hasMatch);
		}

		SetEnabled(_parts?.Replace, IsOpen && IsReplaceVisible && hasQuery);
		SetEnabled(_parts?.ReplaceAll, IsOpen && IsReplaceVisible && hasQuery);
		SetEnabled(_selectionScope, IsOpen && (SelectionScopeOn || _editor.SelectionLength > 0));
	}

	private static void SetEnabled(Control? part, bool isEnabled)
	{
		if (part is not null && part.IsEnabled != isEnabled)
			part.IsEnabled = isEnabled;
	}

	/// <summary>The query in the boxes and switches of the bar, which the bar keeps while it is closed.</summary>
	/// <remarks>
	/// Assigning a query fills the query box and the switches
	/// without raising <see cref="InputChanged"/>, and, when the bar is open, finds from the selection of the editor.
	/// </remarks>
	public FindQuery Query
	{
		get => ReadQuery();
		set
		{
			ArgumentNullException.ThrowIfNull(value.Text);

			Assign(() =>
			{
				FindText = value.Text;
				MatchCaseOn = value.MatchCase;
				MatchWholeWordOn = value.MatchWholeWord;
				UseRegexOn = value.UseRegex;
			});

			if (IsOpen)
			{
				ApplyQuery();
				SelectNearest();
			}
		}
	}

	/// <summary>The text in the replace box.</summary>
	/// <exception cref="ArgumentNullException">The assigned text is <see langword="null"/>.</exception>
	public string ReplaceText
	{
		get => ReplaceInput;
		set
		{
			ArgumentNullException.ThrowIfNull(value);
			Assign(() => ReplaceInput = value);
		}
	}

	/// <summary>
	/// Whether a replacement takes the case shape of the match it replaces,
	/// as <c>preserveCase</c> of <see cref="FindController.GetReplaceCurrentEdit"/> says.
	/// </summary>
	public bool PreserveCase
	{
		get => PreserveCaseOn;
		set => Assign(() => PreserveCaseOn = value);
	}

	/// <summary>Whether matches are limited to the text that was selected when the switch was set.</summary>
	/// <remarks>
	/// Setting it with a non-empty selection limits the search to that selection, which follows edits.
	/// Setting it with an empty selection does not limit the search.
	/// </remarks>
	public bool LimitsToSelection
	{
		get => SelectionScopeOn;
		set
		{
			Assign(() => SelectionScopeOn = value);
			UpdateScope();

			if (IsOpen)
			{
				ApplyQuery();
				SelectNearest();
			}
		}
	}

	/// <summary>Raised after the user changed the query, the replacement text or a switch of the bar.</summary>
	public event EventHandler? InputChanged;

	/// <summary>Shows the bar and moves the focus to its query box.</summary>
	/// <param name="showReplace">Whether the replace box is shown too.</param>
	/// <remarks>
	/// A selection of one line becomes the query, and a selection over several lines becomes the scope
	/// that <see cref="LimitsToSelection"/> sets. Opening an open bar selects its query text, and shows the replace box
	/// when <paramref name="showReplace"/> is set.
	/// </remarks>
	public void Open(bool showReplace)
	{
		ShowAndSeed(showReplace);
		FocusQueryBox(selectAll: true);
		SelectNearest();
	}

	private void ShowAndSeed(bool showReplace)
	{
		string selected = _editor.SelectedText;

		if (selected.Contains('\n') || selected.Contains('\r'))
			LimitsToSelection = true;
		else if (selected.Length > 0)
			Assign(() => FindText = selected);

		_searchOrigin = _editor.SelectionStart;

		if (showReplace)
			ShowReplaceRow(true);

		if (!IsOpen)
		{
			IsOpen = true;
			ShowBar(true);
		}

		ApplyQuery();
		UpdateStates();
	}

	/// <summary>Hides the bar, clears the highlights, and returns the focus to the editor.</summary>
	public void Close()
	{
		if (!IsOpen)
			return;

		IsOpen = false;

		ShowBar(false);
		ReleaseScope();
		UpdateStates();

		Controller.Query = FindQuery.Empty;

		_editor.TextArea.Focus();
	}

	/// <summary>
	/// Selects the next match after the selection of the editor, wrapping to the first, and shows the bar
	/// when it is closed.
	/// </summary>
	/// <returns><see langword="true"/> when a match was selected; otherwise, <see langword="false"/>.</returns>
	public bool FindNext() => Step(forward: true);

	/// <summary>
	/// Selects the previous match before the selection of the editor, wrapping to the last, and shows the bar
	/// when it is closed.
	/// </summary>
	/// <returns><see langword="true"/> when a match was selected; otherwise, <see langword="false"/>.</returns>
	public bool FindPrevious() => Step(forward: false);

	/// <summary>
	/// Replaces the current match, then selects the next one; with no current match, it selects the next match.
	/// </summary>
	/// <returns><see langword="true"/> when a match was replaced; otherwise, <see langword="false"/>.</returns>
	public bool ReplaceCurrent()
	{
		if (!IsOpen)
			return false;

		SyncText();

		Controller.UpdateSelection(ReadSelection());

		if (Controller.GetReplaceCurrentEdit(ReplaceInput, PreserveCaseOn) is not { } edit)
		{
			FindNext();
			return false;
		}

		ApplyEdits([edit]);

		int caretOffset = edit.Range.Offset + edit.NewText.Length;

		_isSelecting = true;
		_editor.Select(caretOffset, 0);
		_isSelecting = false;

		SyncText();
		Reveal(Controller.MoveToNext(new TextRange(caretOffset, 0)));

		return true;
	}

	/// <summary>Replaces every match inside the scope as one undo step.</summary>
	/// <returns>The number of matches that were replaced.</returns>
	public int ReplaceAll()
	{
		if (!IsOpen)
			return 0;

		SyncText();

		IReadOnlyList<TextIncrementalEdit> edits = Controller.GetReplaceAllEdits(ReplaceInput, PreserveCaseOn);

		if (edits.Count == 0)
			return 0;

		ApplyEdits(edits);
		SyncText();

		return edits.Count;
	}

	private bool Step(bool forward)
	{
		if (!IsOpen)
			ShowAndSeed(showReplace: false);

		SyncText();

		TextRange selection = ReadSelection();
		TextRange? match = forward ? Controller.MoveToNext(selection) : Controller.MoveToPrevious(selection);

		Reveal(match);

		return match is not null;
	}

	private void SelectNearest()
	{
		// A search that continues in the background has no matches yet, so the nearest one is selected when it ends.
		if (Controller.IsSearching)
		{
			_isSelectNearestPending = true;
			return;
		}

		Reveal(Controller.MoveToNearest(_searchOrigin));
	}

	private void Reveal(TextRange? match)
	{
		if (match is not { } range)
			return;

		_isSelecting = true;

		try
		{
			_editor.Select(range.Offset, range.Length);
			_editor.ScrollToLine(_editor.Document.GetLineByOffset(range.Offset).LineNumber);
		}
		finally
		{
			_isSelecting = false;
		}

		_searchOrigin = range.Offset;
	}

	private TextRange ReadSelection() => new(_editor.SelectionStart, _editor.SelectionLength);

	private FindQuery ReadQuery() => new(Text: FindText, MatchCase: MatchCaseOn, MatchWholeWord: MatchWholeWordOn, UseRegex: UseRegexOn);

	private void ApplyEdits(IReadOnlyList<TextIncrementalEdit> edits)
	{
		if (edits.Count == 0)
			return;

		CodeEditor editor = _editor.GetCodeEditor();

		editor.EditTarget.Apply(TextEditKernel.Prepare(editor.CreateSnapshot(), edits).Edits);
	}

	// Brings the controller to the text of the editor, with the scope that the anchors follow, before a query or a move reads it.
	private void SyncText()
	{
		Controller.Scope = ReadScope();
		Controller.Text = _editor.Document?.Text ?? string.Empty;
	}

	private void ApplyQuery()
	{
		SyncText();
		Controller.Query = ReadQuery();
	}

	private TextRange? ReadScope()
	{
		return _scopeStart is { IsDeleted: false } start && _scopeEnd is { IsDeleted: false } end && end.Offset >= start.Offset
			? new TextRange(start.Offset, end.Offset - start.Offset)
			: null;
	}

	private void ReleaseScope()
	{
		_scopeStart = null;
		_scopeEnd = null;

		Assign(() => SelectionScopeOn = false);
	}

	// Runs a change of the controls that must not count as an edit of the user.
	private void Assign(Action assignment)
	{
		bool wasAssigning = _isAssigning;

		_isAssigning = true;

		try
		{
			assignment();
		}
		finally
		{
			_isAssigning = wasAssigning;
		}
	}

	private void HandleStepClicked(bool forward)
	{
		_ = Step(forward);
		FocusQueryBox(selectAll: false);
	}

	private void HandleReplaceClicked(bool all)
	{
		if (all)
			_ = ReplaceAll();
		else
			_ = ReplaceCurrent();

		FocusQueryBox(selectAll: false);
	}

	private void HandleReplaceEdited()
	{
		if (!_isAssigning)
			InputChanged?.Invoke(this, EventArgs.Empty);
	}

	private void HandleQueryEdited()
	{
		if (!IsOpen || _isAssigning)
			return;

		ApplyQuery();
		SelectNearest();

		InputChanged?.Invoke(this, EventArgs.Empty);
	}

	private void HandleScopeToggled()
	{
		if (_isAssigning)
			return;

		UpdateScope();
		HandleQueryEdited();
	}

	private void UpdateScope()
	{
		if (SelectionScopeOn && _editor.SelectionLength > 0 && _editor.Document is { } document)
		{
			_scopeStart = document.CreateAnchor(_editor.SelectionStart);
			_scopeStart.MovementType = AnchorMovementType.AfterInsertion;

			_scopeEnd = document.CreateAnchor(_editor.SelectionStart + _editor.SelectionLength);
			_scopeEnd.MovementType = AnchorMovementType.BeforeInsertion;
		}
		else
		{
			ReleaseScope();
		}
	}

	private void HandleTextChanged()
	{
		if (!IsOpen || _isRefreshPending)
			return;

		_isRefreshPending = true;

		PostRefresh(() =>
		{
			_isRefreshPending = false;

			if (IsOpen)
			{
				// With no query there is nothing to match, so the text is read when a query or a move needs it.
				if (Controller.Query.Text.Length > 0)
					SyncText();

				Controller.UpdateSelection(ReadSelection());
			}
		});
	}

	private void HandleDocumentChanged()
	{
		_scopeStart = null;
		_scopeEnd = null;

		if (IsOpen)
		{
			Assign(() => SelectionScopeOn = false);
			ApplyQuery();
		}
	}

	private void HandleSelectionChanged()
	{
		UpdateStates();

		if (!IsOpen || _isSelecting)
			return;

		_searchOrigin = _editor.SelectionStart;
		Controller.UpdateSelection(ReadSelection());
	}

	private void HandleControllerChanged()
	{
		UpdateSummary();

		if (_isSelectNearestPending && !Controller.IsSearching)
		{
			_isSelectNearestPending = false;
			SelectNearest();
		}
	}

	private void UpdateSummary()
	{
		if (Controller.IsSearching)
		{
			// The text of the find widget is a question mark while the position is unknown, and the tooltip says why.
			ShowSummary(Labels.UnknownPosition, isProblem: false, Labels.Searching, announce: false);
			return;
		}

		if (Controller.FailureKind != FindFailureKind.None)
		{
			string summary = Controller.FailureKind switch
			{
				FindFailureKind.TimedOut => Labels.TooSlow,
				FindFailureKind.ResultTooLarge => Labels.TooLarge,
				_ => Labels.InvalidPattern,
			};

			ShowSummary(summary, isProblem: true, Controller.FailureMessage, announce: true);
			return;
		}

		int count = Controller.Matches.Count;

		if (count == 0)
		{
			// An empty query has no result either, and only a query that found nothing is a problem.
			ShowSummary(Labels.NoResults, isProblem: Controller.Query.Text.Length > 0, null, announce: Controller.Query.Text.Length > 0);
			return;
		}

		string countText = count.ToString(CultureInfo.InvariantCulture);
		string total = Controller.HasMoreMatches ? countText + Labels.MoreMatchesSuffix : countText;
		string current = Controller.CurrentIndex < 0 ? Labels.UnknownPosition : (Controller.CurrentIndex + 1).ToString(CultureInfo.InvariantCulture);

		// A position that is not known yet is not announced, and the position that follows it is.
		ShowSummary(string.Format(CultureInfo.CurrentCulture, Labels.MatchPositionFormat, current, total), isProblem: false, null, announce: Controller.CurrentIndex >= 0);
	}

	private bool HandleKey(Key key, bool control, bool shift, bool alt, KeySourceKind source)
	{
		if (source == KeySourceKind.Editor)
		{
			if (key == Key.Escape && IsOpen)
			{
				Close();
				return true;
			}

			if (!HandlesEditorKeys)
				return false;
		}

		if (control && !alt && !shift && (key == Key.F || key == Key.H))
		{
			Open(showReplace: key == Key.H);
			return true;
		}

		if (key == Key.F3 && !control && !alt)
		{
			_ = Step(forward: !shift);
			return true;
		}

		if (source == KeySourceKind.Editor)
			return false;

		return HandleBarKey(key, control, shift, alt, source);
	}

	// The part that holds the focus decides what Enter does: the query box steps, the replace box replaces, and a button takes the key itself.
	private KeySourceKind SourceOfBarKey()
	{
		if (ReplaceBoxPart?.IsKeyboardFocusWithin == true)
			return KeySourceKind.ReplaceBox;

		return FindBoxPart is null || FindBoxPart.IsKeyboardFocusWithin ? KeySourceKind.FindBox : KeySourceKind.Other;
	}

	private bool HandleBarKey(Key key, bool control, bool shift, bool alt, KeySourceKind source)
	{
		if (key == Key.Escape)
		{
			Close();
			return true;
		}

		if (key == Key.Tab && !control && !alt)
			return MoveFocus(backwards: shift);

		if (key == Key.Enter && control && alt)
		{
			_ = ReplaceAll();
			return true;
		}

		if (key == Key.Enter && !control && !alt)
		{
			// A focused button presses itself.
			if (source == KeySourceKind.Other)
				return false;

			if (source == KeySourceKind.ReplaceBox)
				_ = ReplaceCurrent();
			else
				_ = Step(forward: !shift);

			return true;
		}

		if (!alt || control || shift)
			return false;

		switch (key)
		{
			case Key.C:
				Assign(() => MatchCaseOn = !MatchCaseOn);
				break;

			case Key.W:
				Assign(() => MatchWholeWordOn = !MatchWholeWordOn);
				break;

			case Key.R:
				Assign(() => UseRegexOn = !UseRegexOn);
				break;

			case Key.P:
				Assign(() => PreserveCaseOn = !PreserveCaseOn);
				break;

			case Key.L:
				Assign(() => SelectionScopeOn = !SelectionScopeOn);
				HandleScopeToggled();

				return true;

			default:
				return false;
		}

		HandleQueryEdited();

		return true;
	}

	// The order of the find widget of Visual Studio Code, which neither engine's own tab order produces from the nested panels of the template.
	// A control that is hidden or disabled is skipped, so the replace controls drop out while the replace row is hidden.
	internal bool MoveFocus(bool backwards)
	{
		if (_parts is not { } parts)
			return false;

		Control?[] order =
		[
			_replaceToggle,
			FindBoxPart,
			ReplaceBoxPart,
			MatchCasePart,
			_matchWholeWord,
			_useRegex,
			_preserveCase,
			parts.Previous,
			parts.Next,
			_selectionScope,
			parts.Close,
			parts.Replace,
			parts.ReplaceAll,
		];

		List<Control> reachable = [.. order.OfType<Control>().Where(CanTakeFocus)];
		int current = reachable.FindIndex(HasFocusWithin);

		if (current < 0)
			return false;

		int target = current + (backwards ? -1 : 1);

		// A step past either end leaves the bar for the editor, as the focus leaves the find widget. A focus that no control takes leaves the Tab
		// to the engine, so it is not reported as handled.
		return TakeFocus(target < 0 || target >= reachable.Count ? _editor.TextArea : reachable[target]);
	}

	/// <summary>The parts of one template, each <see langword="null"/> where the template lacks it.</summary>
	private sealed class PartSet
	{
		internal TextBox? FindBox { get; init; }

		internal TextBox? ReplaceBox { get; init; }

		internal ToggleButton? MatchCase { get; init; }

		internal ToggleButton? MatchWholeWord { get; init; }

		internal ToggleButton? UseRegex { get; init; }

		internal ToggleButton? PreserveCase { get; init; }

		internal ToggleButton? SelectionScope { get; init; }

		internal ToggleButton? ReplaceToggle { get; init; }

		internal TextBlock? Summary { get; init; }

		internal Control? Previous { get; init; }

		internal Control? Next { get; init; }

		internal Control? Close { get; init; }

		internal Control? Replace { get; init; }

		internal Control? ReplaceAll { get; init; }
	}

	/// <summary>The control a key stroke reached, which decides what Enter does.</summary>
	private enum KeySourceKind
	{
		Editor,
		FindBox,
		ReplaceBox,
		Other,
	}
}
