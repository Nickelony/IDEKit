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
/// A find and replace bar for one editor, in the layout of the find widget of Visual Studio: a query box with a clear button
/// and the recent queries, a split button whose main part finds the next match and whose menu finds the previous match and every match,
/// a replace row, the match switches, a list of scopes and a match counter, and the match highlights.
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
/// The bar is hidden until <see cref="Open(bool)"/> shows it, and it lives as long as its editor: it subscribes to the
/// editor and adds a <see cref="FindMatchRenderer"/> to its text view.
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
/// While the bar is open, Enter in the query box selects the match in the direction that the split button shows, Shift+Enter always selects the
/// previous match, and Enter in the replace box replaces the current match. Enter on a focused button presses that button.
/// </description>
/// </item>
/// <item>
/// <description>
/// The main part of the split button repeats the last step, and Enter in the query box does the same. After Find Previous from the menu,
/// Shift+Enter, Shift+F3 or <see cref="FindPrevious"/> the button shows the previous icon, is named Find Previous, and the button and Enter
/// step backward, until a step forward (Find Next from the menu, F3 or <see cref="FindNext"/>) makes them find the next match again.
/// <see cref="StepsBackward"/> reports the direction, and a bar that opens starts forward.
/// </description>
/// </item>
/// <item>
/// <description>
/// While the bar is open, Ctrl+Alt+Enter replaces every match, and Alt+C, Alt+W, Alt+R, Alt+P and Alt+L
/// toggle match case, whole word, regular expression, preserve case and the selection scope. Alt+Down and F4 open the recent
/// queries from a box and the menu of the split button from the find next button; a list of scopes opens with them as any list does.
/// </description>
/// </item>
/// <item>
/// <description>
/// Esc closes the bar, whether the bar or the editor has the focus, and whether or not <see cref="HandleEditorKeys"/>
/// is set.
/// </description>
/// </item>
/// <item>
/// <description>
/// With <see cref="HandleEditorKeys"/>, Ctrl+F and Ctrl+H open the bar, and F3 and Shift+F3 select the next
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
/// the toggle buttons <c>PART_MatchCase</c>, <c>PART_MatchWholeWord</c>, <c>PART_UseRegex</c>, <c>PART_PreserveCase</c>
/// and <c>PART_ReplaceToggle</c>,
/// the buttons <c>PART_Next</c>, <c>PART_NextMenu</c>, <c>PART_Close</c>, <c>PART_ClearFind</c>,
/// <c>PART_FindHistory</c>, <c>PART_ReplaceHistory</c>, <c>PART_Replace</c> and <c>PART_ReplaceAll</c>,
/// the list <c>PART_Scope</c>, and the grip <c>PART_ResizeGrip</c>.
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
/// The scope is one of <see cref="ScopeItems"/>: the block around the caret and the scopes that span documents come from the
/// <see cref="Host"/> of the bar, the selection exists while lines are selected, and the document is always there. A scope that
/// spans documents makes a step past the last match of the document ask the host for the next document with a match
/// (<see cref="FindNextAsync"/>), and makes <see cref="FindAllAsync"/> and <see cref="ReplaceAllAsync"/> the host's work.
/// A bar opens on the document, or on the selection when several lines are selected.
/// </description>
/// </item>
/// <item>
/// <description>
/// While the editor is read-only the bar hides its replace row whichever way it was opened, Ctrl+H opens the find row only,
/// and the replace keys and buttons of the bar do nothing. The public <see cref="ReplaceCurrent"/>, <see cref="ReplaceAll"/>,
/// <see cref="ReplaceCurrentAsync"/> and <see cref="ReplaceAllAsync"/> keep writing when a host calls them, because the read-only state
/// of the editor blocks the path of the user and a programmatic call is the host's own decision, as the document API of the
/// engine behaves.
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
/// region announces the results of the query only, never an empty query or the <c>?</c> of a running search. The find next
/// button is disabled while no match exists and no scope spans documents, and keeps its state while a search runs; the
/// replace buttons are disabled while the query is empty or the replace row is hidden, the clear button while the query box
/// is empty, and the Find All item of the menu while the bar has no query or no host.
/// </description>
/// </item>
/// <item>
/// <description>
/// Tab moves the focus in the order of the find widget of Visual Studio: the query box, the find next button, the close
/// button, the replace box, the replace buttons, the match switches, the list of scopes, and the chevron. A disabled or hidden
/// control is skipped, and a Tab past either end returns the focus to the editor.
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
	internal const string ResizeGripPartName = "PART_ResizeGrip";

	// The width that the bar has when no theme sets the key; it is the width of the bar of the layout before the replace row, the scopes and the grip.
	private const double DefaultMinBarWidth = 460.0;

	// The gap between the right edge of the bar and the left edge of the area that it may cover, beside the margins of the bar.
	private const double EdgeGap = 16.0;
	internal const string ReplaceTogglePartName = "PART_ReplaceToggle";
	internal const string SummaryPartName = "PART_Summary";

	internal const string NextPartName = "PART_Next";
	internal const string ClosePartName = "PART_Close";
	internal const string ReplacePartName = "PART_Replace";
	internal const string ReplaceAllPartName = "PART_ReplaceAll";
	internal const string NextMenuPartName = "PART_NextMenu";
	internal const string ClearFindPartName = "PART_ClearFind";
	internal const string FindHistoryPartName = "PART_FindHistory";
	internal const string ReplaceHistoryPartName = "PART_ReplaceHistory";
	internal const string ScopePartName = "PART_Scope";

	private readonly TextEditor _editor;
	private readonly List<IDisposable> _partSubscriptions = [];

	private ToggleButton? _matchWholeWord;
	private ToggleButton? _useRegex;
	private ToggleButton? _preserveCase;

	private ToggleButton? _replaceToggle;
	private ComboBox? _scopeBox;

	private PartSet? _parts;

	private FindHistory _findHistory = new();
	private FindHistory _replaceHistory = new();
	private readonly HistoryChangeForwarder _historyForwarder;
	private bool _isHostCallRunning;
	private CancellationTokenSource? _hostCallSource;
	private IFindHost? _host;
	private List<FindScopeItem> _scopeItems = [];

	private double _requestedWidth = double.NaN;

	// The scope other than the selection, which a switch holds: a block or a scope past the document, or the document.
	private FindScopeKind _scopeKind = FindScopeKind.CurrentDocument;
	private string _blockName = string.Empty;
	private bool _isSyncingScope;

	// The state of the boxes and the switches while the template lacks their parts; the parts take it over when the template is applied.
	private string _findText = string.Empty;
	private string _replaceInput = string.Empty;

	private bool _matchCaseOn;
	private bool _matchWholeWordOn;
	private bool _useRegexOn;
	private bool _preserveCaseOn;

	private string? _summaryToolTip;

	private TextAnchor? _scopeStart;
	private TextAnchor? _scopeEnd;

	private int _searchOrigin;

	private bool _isSelecting;
	private bool _isAssigning;
	private bool _isRefreshPending;
	private bool _isSelectNearestPending;
	private bool? _edgePending;

	/// <param name="editor">The editor whose text the bar searches.</param>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	public FindBar(TextEditor editor)
	{
		ArgumentNullException.ThrowIfNull(editor);

		_editor = editor;

		// A search that runs past its budget continues off the thread of the editor, and its end comes back there.
		Controller = new FindController(editor.GetCodeEditor().Dispatcher);
		Renderer = new FindMatchRenderer(editor.TextArea.TextView, Controller);

		editor.TextArea.TextView.BackgroundRenderers.Add(Renderer);

		ShowBar(false);

		_historyForwarder = new HistoryChangeForwarder(this);
		_findHistory.Changed += _historyForwarder.Handle;
		_replaceHistory.Changed += _historyForwarder.Handle;

		Controller.Changed += (_, _) => HandleControllerChanged();

		editor.TextChanged += (_, _) => HandleTextChanged();
		editor.DocumentChanged += (_, _) => HandleDocumentChanged();
		editor.TextArea.SelectionChanged += (_, _) => HandleSelectionChanged();
		editor.TextArea.Caret.PositionChanged += (_, _) => RefreshScopeItems();

		AttachKeyHandlers();
		AttachEngine();
	}

	/// <summary>
	/// Whether Ctrl+F, Ctrl+H, F3 and Shift+F3 act while the editor has the focus;
	/// the default is <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// A host that routes those strokes itself, for example through a key binding
	/// service that lets the user rebind them, sets this to <see langword="false"/> and calls <see cref="Open(bool)"/>,
	/// <see cref="FindNextAsync"/> and <see cref="FindPreviousAsync"/>, which go on in another document as F3 does when the
	/// scope spans documents. Esc still closes the open bar.
	/// </remarks>
	public bool HandleEditorKeys { get; set; } = true;

	/// <summary>
	/// Whether opening the bar with nothing selected puts the word at the caret into the query box, as the find widget of Visual Studio does;
	/// the default is <see langword="false"/>, and a selection of one line seeds the query either way.
	/// </summary>
	public bool SeedFromWordAtCaret { get; set; }

	/// <summary>The controller that holds the matches the bar shows.</summary>
	/// <remarks>
	/// The bar creates the controller and keeps it for the lifetime of its editor, so a host does not dispose it.
	/// </remarks>
	public FindController Controller { get; }

	/// <summary>The renderer that highlights the matches in the text view of the editor.</summary>
	public FindMatchRenderer Renderer { get; }

	/// <summary>Whether the bar is shown.</summary>
	public bool IsOpen { get; private set; }

	/// <summary>The text of the match counter, which the template shows in its summary part.</summary>
	internal string SummaryText { get; private set; } = string.Empty;

	/// <summary>The number of times the counter asked assistive technology to announce its text.</summary>
	internal int SummaryAnnouncementCount { get; private set; }

	/// <summary>The recent queries, newest first; a host shares one history among its bars and keeps it.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public FindHistory FindHistory
	{
		get => _findHistory;
		set
		{
			ArgumentNullException.ThrowIfNull(value);
			ChangeHistory(ref _findHistory, value);
		}
	}

	/// <summary>The recent replacements, newest first; a host shares one history among its bars and keeps it.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public FindHistory ReplaceHistory
	{
		get => _replaceHistory;
		set
		{
			ArgumentNullException.ThrowIfNull(value);
			ChangeHistory(ref _replaceHistory, value);
		}
	}

	/// <summary>The application around the bar, which answers for the blocks of the language and the scopes that span documents.</summary>
	/// <remarks>Without a host the bar lists the selection and the document as scopes, and has nothing to find all in.</remarks>
	public IFindHost? Host
	{
		get => _host;
		set
		{
			// A call that the replaced host runs no longer matches the bar, so it is canceled; the same host again keeps its call.
			if (!ReferenceEquals(value, _host))
				CancelHostCall();

			_host = value;

			if (Scope.SpansDocuments() && value?.Supports(Scope) != true)
				ChooseScope(FindScopeKind.CurrentDocument);

			RefreshScopeItems();
			UpdateStates();
		}
	}

	/// <summary>The scopes that the list of the bar offers now, in the order of <see cref="FindScopeKind"/>.</summary>
	public IReadOnlyList<FindScopeItem> ScopeItems => _scopeItems;

	/// <summary>Raised after <see cref="ScopeItems"/> changed: the caret entered another block, or lines were selected or deselected.</summary>
	public event EventHandler? ScopeItemsChanged;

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

	// The lines that the selection scope holds are the scope while it is on.
	private bool SelectionScopeOn { get; set; }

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

		_replaceToggle = parts.ReplaceToggle;
		_scopeBox = parts.Scope;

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
		});

		// The live setting comes before the text, so the change of the text is announced by its own state.
		PublishSummaryToAutomation(announce: false);

		if (SummaryPart is not null)
			SummaryPart.Text = SummaryText;

		SetSummaryToolTip(_summaryToolTip);
		SetPartDescriptions();

		if (_replaceToggle is not null)
			_replaceToggle.IsChecked = IsReplaceVisible;

		SetScopeBoxItems();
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

		SubscribeToggle(_replaceToggle, () => ShowReplaceRow(_replaceToggle?.IsChecked == true));

		SubscribeClick(parts.Next, () => HandleStepClicked(forward: !StepsBackward));
		SubscribeClick(parts.NextMenu, () => ShowNextMenu());
		SubscribeClick(parts.Close, Close);
		SubscribeClick(parts.ClearFind, HandleClearClicked);
		SubscribeClick(parts.FindHistoryButton, () => ShowHistory(replace: false));
		SubscribeClick(parts.ReplaceHistoryButton, () => ShowHistory(replace: true));
		SubscribeClick(parts.Replace, () => HandleReplaceClicked(all: false));
		SubscribeClick(parts.ReplaceAll, () => HandleReplaceClicked(all: true));

		SubscribeSelection(_scopeBox, HandleScopeChosen);
		AttachGrip(parts.ResizeGrip);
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

		FindBoxPart = null;
		ReplaceBoxPart = null;
		MatchCasePart = null;

		_matchWholeWord = null;
		_useRegex = null;
		_preserveCase = null;

		_replaceToggle = null;
		_scopeBox = null;

		SummaryPart = null;

		_parts = null;
	}

	// The tooltips name the keys that the bar handles, so they belong to the behavior and not to the template.
	private void SetPartDescriptions()
	{
		if (_parts is not { } parts)
			return;

		FindBarLabels labels = Labels;

		// The find next button is named for the step that it repeats, and the menu names the previous step with the same words.
		(string stepName, string stepTooltip, string stepKey) = StepsBackward
			? (labels.PreviousName, labels.PreviousName, labels.PreviousKeyText)
			: (labels.NextName, labels.NextTooltip, labels.NextKeyText);

		(Control? Part, string Name, string Tooltip)[] described =
		[
			(FindBoxPart, labels.FindBoxName, labels.FindBoxTooltip),
			(ReplaceBoxPart, labels.ReplaceBoxName, labels.ReplaceBoxTooltip),
			(MatchCasePart, labels.MatchCaseName, WithKey(labels, labels.MatchCaseTooltip, labels.MatchCaseKeyText)),
			(_matchWholeWord, labels.MatchWholeWordName, WithKey(labels, labels.MatchWholeWordTooltip, labels.MatchWholeWordKeyText)),
			(_useRegex, labels.UseRegexName, WithKey(labels, labels.UseRegexTooltip, labels.UseRegexKeyText)),
			(_preserveCase, labels.PreserveCaseName, WithKey(labels, labels.PreserveCaseTooltip, labels.PreserveCaseKeyText)),
			(_replaceToggle, labels.ReplaceToggleName, labels.ReplaceToggleTooltip),
			(parts.Next, stepName, WithKey(labels, stepTooltip, stepKey)),
			(parts.NextMenu, labels.FindNextMenuName, WithKey(labels, labels.FindNextMenuName, labels.HistoryKeyText)),
			(parts.Close, labels.CloseName, WithKey(labels, labels.CloseTooltip, labels.CloseKeyText)),
			(parts.ClearFind, labels.ClearName, labels.ClearTooltip),
			(parts.FindHistoryButton, labels.FindHistoryName, WithKey(labels, labels.FindHistoryTooltip, labels.HistoryKeyText)),
			(parts.ReplaceHistoryButton, labels.ReplaceHistoryName, WithKey(labels, labels.ReplaceHistoryTooltip, labels.HistoryKeyText)),
			(_scopeBox, labels.ScopeName, labels.ScopeTooltip),
			(parts.ResizeGrip, labels.ResizeName, labels.ResizeName),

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
			SetPlaceholderText(FindBoxPart, labels.FindBoxPlaceholder);

		if (ReplaceBoxPart is not null)
			SetPlaceholderText(ReplaceBoxPart, labels.ReplaceBoxPlaceholder);

	}

	// What an engine does for itself: it sizes the bar to its editor, reads the width of the editor and the bar and the narrowest width that the theme asks for,
	// sets the width, and drags the grip.
	partial void AttachEngine();

	private partial double ReadEditorWidth();

	private partial double ReadHorizontalMargin();

	private partial double ReadBarWidth();

	private partial double ReadMinBarWidth();

	private partial void ApplyBarWidth(double min, double max, double width);

	private partial void AttachGrip(Control? grip);

	/// <summary>
	/// The width that the user chose by dragging the grip at the bottom left corner, or the host restored; <see cref="double.NaN"/> while none was chosen,
	/// and then the bar is <see cref="MinBarWidth"/> wide.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative.</exception>
	/// <remarks>
	/// The bar is as wide as this value between <see cref="MinBarWidth"/> and <see cref="MaxBarWidth"/>, and the value itself is kept as it is, so a
	/// window that grows again gives the bar the width that the user chose. A drag of the grip stops at either bound, so it never leaves a value
	/// outside them.
	/// </remarks>
	public double RequestedWidth
	{
		get => _requestedWidth;
		set
		{
			if (!double.IsNaN(value))
				ArgumentOutOfRangeException.ThrowIfNegative(value);

			_requestedWidth = value;

			ApplyWidth();
		}
	}

	/// <summary>
	/// The narrowest width of the bar: the key <see cref="EditorResourceKeys.FindBarMinWidth"/>, which defaults to the width that the bar had before it grew a grip.
	/// </summary>
	public double MinBarWidth => ReadMinBarWidth();

	/// <summary>
	/// The widest width of the bar: the width of the editor less the margins of the bar and a gap, and never less than <see cref="MinBarWidth"/>.
	/// </summary>
	public double MaxBarWidth => Math.Max(MinBarWidth, ReadEditorWidth() - ReadHorizontalMargin() - EdgeGap);

	/// <summary>Raised after the user let go of the grip, so a host can keep <see cref="RequestedWidth"/>.</summary>
	public event EventHandler? ResizeCompleted;

	private void ApplyWidth()
	{
		double min = MinBarWidth;
		double max = MaxBarWidth;

		ApplyBarWidth(min, max, double.IsNaN(_requestedWidth) ? min : Math.Clamp(_requestedWidth, min, max));
	}

	// The grip sits at the bottom left corner of a bar that hugs the right edge of the editor, so a drag to the left makes the bar wider.
	// A drag past either bound stops at it, because the setter of the width refuses a negative value. A bound that a theme gave as NaN or as a negative
	// number counts as 0, so a bad key cannot let a drag through to the setter.
	private void DragWidth(double horizontalChange)
	{
		double min = double.IsNaN(MinBarWidth) ? 0.0 : Math.Max(0.0, MinBarWidth);
		double max = double.IsNaN(MaxBarWidth) ? min : Math.Max(min, MaxBarWidth);

		RequestedWidth = Math.Clamp(ReadBarWidth() - horizontalChange, min, max);
	}

	private void RaiseResizeCompleted() => ResizeCompleted?.Invoke(this, EventArgs.Empty);

	private static string WithKey(FindBarLabels labels, string tooltip, string key) =>
		key.Length == 0 ? tooltip : string.Format(CultureInfo.CurrentCulture, labels.TooltipWithKeyFormat, tooltip, key);

	// A change of the labels reaches what the bar set from them: the parts, the counter and the reasons of the controller.
	private void HandleLabelsChanged()
	{
		Controller.Labels = Labels;

		SetPartDescriptions();
		UpdateSummary();
		RefreshScopeItems(force: true);
	}

	// A read-only editor shows no replace row whichever way the bar was opened, because the bar offers the user a path to edit the text and the editor says
	// that the user may not. The public members that replace keep writing, as the document API of the engine does, because a call is the host's own decision.
	private bool IsEditorReadOnly => _editor.IsReadOnly;

	private void ShowReplaceRow(bool isShown)
	{
		isShown &= !IsEditorReadOnly;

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
	private void SetSummary(string text, bool isProblem, string? toolTip, bool announce)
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

	// Disables a control that has nothing to act on: the find next button needs a match or a scope that spans documents, the replace buttons
	// need a query, the clear button needs text, and a history button needs a held text.
	private void UpdateStates()
	{
		bool hasQuery = Controller.Query.Text.Length > 0;

		// An editor that became read-only takes the replace row away at the next refresh; WPF has no change event of the property to wait for without
		// a handler that would keep the bar alive, and Avalonia also reacts to its own event.
		if (IsReplaceVisible && IsEditorReadOnly)
			ShowReplaceRow(false);

		// A search that runs in the background has no count yet, and the find widget enables the steps from the count only, so the steps keep the
		// state of the last count meanwhile. A step that a keystroke disabled while it held the focus would move the focus out of the bar.
		if (!IsOpen || !Controller.IsSearching)
		{
			bool hasMatch = IsOpen && hasQuery && Controller.FailureKind == FindFailureKind.None && (Controller.Matches.Count > 0 || ScopeSpansDocuments);

			SetEnabled(_parts?.Next, hasMatch);
		}

		SetEnabled(_parts?.NextMenu, IsOpen);
		SetEnabled(_parts?.ClearFind, IsOpen && FindText.Length > 0);
		SetEnabled(_parts?.FindHistoryButton, IsOpen && FindHistory.Items.Count > 0);
		SetEnabled(_parts?.ReplaceHistoryButton, IsOpen && ReplaceHistory.Items.Count > 0);
		SetEnabled(_scopeBox, IsOpen);
		SetEnabled(_parts?.Replace, IsOpen && IsReplaceVisible && hasQuery && !IsEditorReadOnly);
		SetEnabled(_parts?.ReplaceAll, IsOpen && IsReplaceVisible && hasQuery && !IsEditorReadOnly);

	}

	private bool ScopeSpansDocuments => Scope.SpansDocuments() && Host is not null;

	// The commands that the menu of the split button offers, which the template of the engine shows.
	private bool CanStep => IsOpen && Controller.Query.Text.Length > 0 && Controller.FailureKind == FindFailureKind.None && (Controller.Matches.Count > 0 || ScopeSpansDocuments);

	private bool CanFindAll => IsOpen && Host is not null && Controller.Query.Text.Length > 0 && Controller.FailureKind == FindFailureKind.None;

	private void ChangeHistory(ref FindHistory field, FindHistory value)
	{
		field.Changed -= _historyForwarder.Handle;
		field = value;
		field.Changed += _historyForwarder.Handle;

		UpdateStates();
	}

	// A host shares one history among the bars of its editors and keeps it, so the history holds its listeners for as long as the host runs. The
	// forwarder refers to its bar weakly, so a closed editor and its bar are not kept alive by the history, and it leaves the event once the bar is gone.
	private sealed class HistoryChangeForwarder(FindBar bar)
	{
		private readonly WeakReference<FindBar> _bar = new(bar);

		internal void Handle(object? sender, EventArgs e)
		{
			if (_bar.TryGetTarget(out FindBar? target))
				target.UpdateStates();
			else if (sender is FindHistory history)
				history.Changed -= Handle;
		}
	}

	private static void SetEnabled(Control? part, bool isEnabled)
	{
		if (part is not null && part.IsEnabled != isEnabled)
			part.IsEnabled = isEnabled;
	}

	/// <summary>The query in the boxes and switches of the bar, which the bar keeps while it is closed.</summary>
	/// <exception cref="ArgumentNullException">
	/// The <see cref="FindQuery.Text"/> of the assigned query is <see langword="null"/>, for example <c>default(FindQuery)</c>.
	/// </exception>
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
			RefreshScopeItems();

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
	/// <param name="showReplace">
	/// Whether the replace box is shown too; a read-only editor shows none, so the bar opens on the find row only.
	/// </param>
	/// <remarks>
	/// A selection of one line becomes the query, and a selection over several lines becomes the scope
	/// that <see cref="LimitsToSelection"/> sets. Opening an open bar selects its query text, and shows the replace box
	/// when <paramref name="showReplace"/> is set and the editor is not read-only.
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
		else if (!IsOpen && SeedFromWordAtCaret && WordAtCaret() is { Length: > 0 } word)
			Assign(() => FindText = word);

		_searchOrigin = _editor.SelectionStart;

		if (showReplace)
			ShowReplaceRow(true);

		if (!IsOpen)
		{
			IsOpen = true;

			// A bar that opens starts a search, whose first step is the next match.
			SetStepDirection(backward: false);
			ShowBar(true);
		}

		ApplyQuery();
		RefreshScopeItems(force: true);
		UpdateStates();
	}

	// The word that the caret touches, or an empty text: what a find seeds the query box with when nothing is selected.
	private string WordAtCaret()
	{
		if (_editor.Document is not { } document)
			return string.Empty;

		DocumentLine line = document.GetLineByOffset(_editor.CaretOffset);
		string text = document.GetText(line.Offset, line.Length);
		int caret = _editor.CaretOffset - line.Offset;
		int start = caret;
		int end = caret;

		while (start > 0 && IsWordCharacter(text[start - 1]))
			start--;

		while (end < text.Length && IsWordCharacter(text[end]))
			end++;

		return text[start..end];
	}

	private static bool IsWordCharacter(char character) => char.IsLetterOrDigit(character) || character == '_';

	/// <summary>Hides the bar, clears the highlights, and returns the focus to the editor.</summary>
	public void Close()
	{
		if (!IsOpen)
			return;

		IsOpen = false;

		CancelHostCall();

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
	/// <remarks>
	/// The call acts in the document of the bar even when <see cref="Scope"/> spans documents;
	/// <see cref="FindNextAsync"/> moves on to another document.
	/// </remarks>
	public bool FindNext() => Step(forward: true);

	/// <summary>
	/// Selects the previous match before the selection of the editor, wrapping to the last, and shows the bar
	/// when it is closed.
	/// </summary>
	/// <returns><see langword="true"/> when a match was selected; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// The call acts in the document of the bar even when <see cref="Scope"/> spans documents;
	/// <see cref="FindPreviousAsync"/> moves on to another document.
	/// </remarks>
	public bool FindPrevious() => Step(forward: false);

	/// <summary>
	/// Selects the next match after the selection; when the scope spans documents and no match follows in this document,
	/// the host opens the next document that has one, and when no other document has one the search wraps in this document.
	/// </summary>
	/// <param name="cancellationToken">A token that cancels the call of the host.</param>
	/// <returns>
	/// <see langword="true"/> when a match was selected, here or in another document; otherwise, <see langword="false"/>, also
	/// while a call of the host runs, which leaves the selection alone, and when the bar ended the call itself by closing,
	/// by a change of its host or by a change of its document.
	/// </returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	public Task<bool> FindNextAsync(CancellationToken cancellationToken = default) => StepAsync(forward: true, cancellationToken);

	/// <summary>
	/// Selects the previous match before the selection, and moves to the previous document that has one as
	/// <see cref="FindNextAsync"/> moves to the next.
	/// </summary>
	/// <param name="cancellationToken">A token that cancels the call of the host.</param>
	/// <returns>
	/// <see langword="true"/> when a match was selected, here or in another document; otherwise, <see langword="false"/>, also
	/// while a call of the host runs, which leaves the selection alone, and when the bar ended the call itself.
	/// </returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	public Task<bool> FindPreviousAsync(CancellationToken cancellationToken = default) => StepAsync(forward: false, cancellationToken);

	/// <summary>Lists every match of the scope where the <see cref="Host"/> lists results.</summary>
	/// <param name="cancellationToken">A token that cancels the call of the host.</param>
	/// <returns>
	/// A task that completes when the host listed them; it completes at once while the bar has no host or no query, or while a
	/// call of the host runs, and when the bar ended the call itself.
	/// </returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	public async Task FindAllAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		if (Host is not { } host || _isHostCallRunning)
			return;

		if (!IsOpen)
			ShowAndSeed(showReplace: false);

		if (FindText.Length == 0)
			return;

		RecordSearch();
		SyncText();

		TextRange? range = Scope is FindScopeKind.CurrentBlock or FindScopeKind.Selection ? ReadScopeRange() : null;

		_ = await CallHostAsync(
				async hostToken =>
				{
					await host.FindAllAsync(Scope, State, range, hostToken).ConfigureAwait(true);

					return true;
				},

				cancellationToken
			)
			.ConfigureAwait(true);
	}

	// A call of the host can open a document or ask the user, and a key can come again meanwhile, so the bar runs one call of the host at a time
	// and drops a stroke that arrives while one runs; the members that would call the host again return at once then. The host gets a token
	// that links the one of the caller with a source that the bar cancels when it closes, when its host changes and when its document changes.
	// The cancellation of that source alone is the bar's own, so the call ends with an empty result; the one of the caller's token propagates.
	private async Task<HostCallResult<T>> CallHostAsync<T>(Func<CancellationToken, Task<T>> callAsync, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		using var source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

		_hostCallSource = source;
		_isHostCallRunning = true;

		try
		{
			return new HostCallResult<T>(IsCanceledByBar: false, await callAsync(source.Token).ConfigureAwait(true));
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && source.IsCancellationRequested)
		{
			return new HostCallResult<T>(IsCanceledByBar: true, Value: default);
		}
		finally
		{
			_isHostCallRunning = false;
			_hostCallSource = null;
		}
	}

	private void CancelHostCall() => _hostCallSource?.Cancel();

	// A key, a button or a menu item has no caller to take the fault of a call of the host, so a fault of the host reaches the unhandled-exception
	// path of the dispatcher, as the fault of an event handler does, instead of vanishing with a discarded task: the documented exception to C32,
	// because the binding has no logger and the faulting code is the host's own hook. A cancellation is no fault, though: an Esc that cancels a call
	// of the host must not end the host.
	private static async void RunFromInput(Task operation)
	{
		try
		{
			await operation.ConfigureAwait(true);
		}
		catch (OperationCanceledException)
		{
			// The bar canceled the call itself, or the host reported its own cancellation, and no caller waits for the result.
		}
	}

	private readonly record struct HostCallResult<T>(bool IsCanceledByBar, T? Value);

	/// <summary>The query, the replacement, the preserve-case switch and the scope, which a host hands to the bar of another document.</summary>
	public FindBarState State => new(ReadQuery(), ReplaceInput, PreserveCaseOn, Scope, IsReplaceVisible);

	/// <summary>Shows the bar with the state of the bar of another document and selects the first match, or the last one.</summary>
	/// <param name="state">The state to take over.</param>
	/// <param name="fromEnd">Whether to select the last match instead of the first, as a search that goes backwards does.</param>
	/// <param name="focusQueryBox">Whether the focus goes to the query box; otherwise, it goes to the editor.</param>
	/// <exception cref="ArgumentNullException"><paramref name="state"/> is <see langword="null"/>.</exception>
	public void Open(FindBarState state, bool fromEnd, bool focusQueryBox)
	{
		ArgumentNullException.ThrowIfNull(state);

		Assign(() =>
		{
			FindText = state.Query.Text;
			MatchCaseOn = state.Query.MatchCase;
			MatchWholeWordOn = state.Query.MatchWholeWord;
			UseRegexOn = state.Query.UseRegex;
			ReplaceInput = state.ReplaceText;
			PreserveCaseOn = state.PreserveCase;
		});

		ReleaseScope();

		if (state.Scope.SpansDocuments() && Host?.Supports(state.Scope) == true)
			_scopeKind = state.Scope;

		if (state.ShowReplace)
			ShowReplaceRow(true);

		if (!IsOpen)
		{
			IsOpen = true;
			ShowBar(true);
		}

		// The search that goes on here is the step of the other bar, so this bar repeats it.
		SetStepDirection(backward: fromEnd);

		ApplyQuery();
		RefreshScopeItems(force: true);
		UpdateStates();
		SelectEdge(fromEnd);

		if (focusQueryBox)
			FocusQueryBox(selectAll: false);
		else
			_editor.TextArea.Focus();
	}

	private void SelectEdge(bool fromEnd)
	{
		// A search that continues in the background has no matches yet, so the edge is selected when it ends.
		if (Controller.IsSearching)
		{
			_isSelectNearestPending = true;
			_edgePending = fromEnd;

			return;
		}

		Reveal(fromEnd ? Controller.MoveToPrevious(new TextRange(_editor.Document?.TextLength ?? 0, 0)) : Controller.MoveToNearest(0));
	}

	private async Task<bool> StepAsync(bool forward, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		// A step while the host still opens the next document would move the selection of a document that the user is leaving.
		if (_isHostCallRunning)
			return false;

		if (!IsOpen)
			ShowAndSeed(showReplace: false);

		SetStepDirection(backward: !forward);
		SyncText();
		RecordSearch();

		// Past the last match of the document, a scope that spans documents goes on in the next one that has a match.
		if (ScopeSpansDocuments && !Controller.IsSearching && Controller.Query.Text.Length > 0 && Host is { } host)
		{
			TextRange selection = ReadSelection();

			if (!(forward ? Controller.HasNext(selection) : Controller.HasPrevious(selection)))
			{
				HostCallResult<bool> call = await CallHostAsync(
						hostToken => host.TryContinueInOtherDocumentAsync(Scope, State, forward, hostToken),
						cancellationToken
					)
					.ConfigureAwait(true);

				// A bar that ended the call by closing or by a swap of its document has no selection left to move.
				if (call.IsCanceledByBar)
					return false;

				if (call.Value)
					return true;
			}
		}

		return Step(forward);
	}

	private void RecordSearch() => _ = _findHistory.Add(FindText);

	private void RecordReplace() => _ = _replaceHistory.Add(ReplaceInput);

	/// <summary>
	/// Replaces the current match, then selects the next one; with no current match, it selects the next match.
	/// </summary>
	/// <returns><see langword="true"/> when a match was replaced; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// <para>
	/// Does nothing and returns <see langword="false"/> while the bar is closed; <see cref="Open(bool)"/> shows it.
	/// </para>
	/// <para>
	/// The call acts in the document of the bar even when <see cref="Scope"/> spans documents;
	/// <see cref="ReplaceCurrentAsync"/> moves on to another document.
	/// </para>
	/// <para>
	/// The call writes also while the editor is read-only, which hides the replace row of the bar and disables its keys
	/// but leaves a call of the host to the host.
	/// </para>
	/// </remarks>
	public bool ReplaceCurrent() => ReplaceCurrentCore(advance: true);

	/// <summary>
	/// Replaces the current match as <see cref="ReplaceCurrent"/> does, and then goes on to the next match as
	/// <see cref="FindNextAsync"/> does, so a scope that spans documents moves on to the next document.
	/// </summary>
	/// <param name="cancellationToken">A token that cancels the call of the host.</param>
	/// <returns>
	/// <see langword="true"/> when a match was replaced; otherwise, <see langword="false"/>, also while a call of the host runs,
	/// which replaces nothing.
	/// </returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	/// <remarks>
	/// Does nothing and returns <see langword="false"/> while the bar is closed; <see cref="Open(bool)"/> shows it.
	/// </remarks>
	public async Task<bool> ReplaceCurrentAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		if (!IsOpen)
			return false;

		if (!ScopeSpansDocuments)
			return ReplaceCurrent();

		if (_isHostCallRunning)
			return false;

		bool replaced = ReplaceCurrentCore(advance: false);

		_ = await StepAsync(forward: true, cancellationToken).ConfigureAwait(true);

		return replaced;
	}

	private bool ReplaceCurrentCore(bool advance)
	{
		if (!IsOpen)
			return false;

		SyncText();
		RecordSearch();
		RecordReplace();

		Controller.HandleSelectionChanged(ReadSelection());

		if (Controller.GetReplaceCurrentEdit(ReplaceInput, PreserveCaseOn) is not { } edit)
		{
			if (advance)
				FindNext();

			return false;
		}

		ApplyEdits([edit]);

		int caretOffset = edit.Range.Offset + edit.NewText.Length;

		_isSelecting = true;
		_editor.Select(caretOffset, 0);
		_isSelecting = false;

		SyncText();

		if (advance)
			Reveal(Controller.MoveToNext(new TextRange(caretOffset, 0)));

		return true;
	}

	/// <summary>Replaces every match of the scope in this document as one undo step.</summary>
	/// <returns>The number of matches that were replaced; zero while the bar is closed.</returns>
	/// <remarks>
	/// <para>
	/// Does nothing and returns zero while the bar is closed; <see cref="Open(bool)"/> shows it.
	/// </para>
	/// <para>
	/// The call acts in the document of the bar even when <see cref="Scope"/> spans documents;
	/// <see cref="ReplaceAllAsync"/> replaces across them through the <see cref="Host"/>.
	/// </para>
	/// <para>
	/// The call writes also while the editor is read-only, which hides the replace row of the bar and disables its keys
	/// but leaves a call of the host to the host.
	/// </para>
	/// </remarks>
	public int ReplaceAll()
	{
		if (!IsOpen)
			return 0;

		SyncText();
		RecordSearch();
		RecordReplace();

		IReadOnlyList<TextIncrementalEdit> edits = Controller.GetReplaceAllEdits(ReplaceInput, PreserveCaseOn);

		if (edits.Count == 0)
			return 0;

		ApplyEdits(edits);
		SyncText();

		return edits.Count;
	}

	/// <summary>
	/// Replaces every match of the scope: as <see cref="ReplaceAll"/> does inside one document, and through the <see cref="Host"/> when the scope
	/// spans documents, which asks the user first.
	/// </summary>
	/// <param name="cancellationToken">A token that cancels the call of the host.</param>
	/// <returns>
	/// The number of matches that were replaced; zero while the bar is closed, while a call of the host runs, which replaces
	/// nothing, and when the bar ended the call itself.
	/// </returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	/// <remarks>
	/// Does nothing and returns zero while the bar is closed; <see cref="Open(bool)"/> shows it.
	/// </remarks>
	public async Task<int> ReplaceAllAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		if (!IsOpen)
			return 0;

		if (!ScopeSpansDocuments || Host is not { } host)
			return ReplaceAll();

		if (_isHostCallRunning)
			return 0;

		RecordSearch();
		RecordReplace();

		HostCallResult<int> call = await CallHostAsync(hostToken => host.ReplaceAllAsync(Scope, State, hostToken), cancellationToken).ConfigureAwait(true);

		return call.Value;
	}

	private bool Step(bool forward)
	{
		if (!IsOpen)
			ShowAndSeed(showReplace: false);

		SetStepDirection(backward: !forward);
		SyncText();
		RecordSearch();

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

		if (_edgePending is { } fromEnd)
		{
			_edgePending = null;
			SelectEdge(fromEnd);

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

		editor.EditTarget.Apply(TextEditKernel.Prepare(editor.CaptureSnapshot(), edits).Edits);
	}

	// Brings the controller to the text of the editor, with the scope that the anchors follow, before a query or a move reads it.
	private void SyncText() => Controller.SetText(_editor.Document?.Text ?? string.Empty, ReadScopeRange());

	private void ApplyQuery()
	{
		SyncText();
		Controller.Query = ReadQuery();
	}

	private TextRange? ReadScopeRange()
	{
		return _scopeStart is { IsDeleted: false } start && _scopeEnd is { IsDeleted: false } end && end.Offset >= start.Offset
			? new TextRange(start.Offset, end.Offset - start.Offset)
			: null;
	}

	private void ReleaseScope()
	{
		_scopeStart = null;
		_scopeEnd = null;
		_scopeKind = FindScopeKind.CurrentDocument;
		_blockName = string.Empty;

		Assign(() => SelectionScopeOn = false);
	}

	/// <summary>The scope that matches are limited to; a scope that the bar does not offer chooses the document.</summary>
	/// <remarks>
	/// The block and the selection are captured when they are chosen and follow edits of the document;
	/// the scopes that span documents belong to the <see cref="Host"/>.
	/// </remarks>
	public FindScopeKind Scope
	{
		get => SelectionScopeOn ? FindScopeKind.Selection : _scopeKind;
		set => ChooseScope(value);
	}

	private void ChooseScope(FindScopeKind kind)
	{
		FindBlock? block = null;

		if (kind == FindScopeKind.CurrentBlock)
			block = Host?.GetBlock(_editor.CaretOffset);

		bool isOffered = kind switch
		{
			FindScopeKind.CurrentBlock => block is not null,
			FindScopeKind.Selection => _editor.SelectionLength > 0,
			FindScopeKind.CurrentDocument => true,
			_ => Host?.Supports(kind) == true,
		};

		if (!isOffered)
			kind = FindScopeKind.CurrentDocument;

		TextRange selection = ReadSelection();

		ReleaseScope();

		switch (kind)
		{
			case FindScopeKind.Selection:
				Assign(() => SelectionScopeOn = true);
				CaptureScope(selection);

				break;

			case FindScopeKind.CurrentBlock when block is { } found:
				_scopeKind = kind;
				_blockName = found.Name;

				CaptureScope(found.Range);

				break;

			default:
				_scopeKind = kind;

				break;
		}

		RefreshScopeItems(force: true);
		UpdateStates();

		if (IsOpen)
		{
			ApplyQuery();
			SelectNearest();
		}
	}

	private void CaptureScope(TextRange range)
	{
		if (_editor.Document is not { } document)
			return;

		_scopeStart = document.CreateAnchor(range.Offset);
		_scopeStart.MovementType = AnchorMovementType.AfterInsertion;

		_scopeEnd = document.CreateAnchor(range.EndOffset);
		_scopeEnd.MovementType = AnchorMovementType.BeforeInsertion;
	}

	private bool HasMultiLineSelection()
	{
		if (_editor.SelectionLength == 0 || _editor.Document is not { } document)
			return false;

		int start = _editor.SelectionStart;
		int end = start + _editor.SelectionLength;

		// A swap of the document raises the caret change before the selection is cleared, so the selection can still lie
		// past the end of a shorter text.
		if (start < 0 || end > document.TextLength)
			return false;

		return document.GetLineByOffset(start).LineNumber != document.GetLineByOffset(end).LineNumber;
	}

	// The list of scopes follows the caret and the selection while the bar is open: the block around the caret names itself, and the selection is offered
	// while lines are selected. The chosen scope stays in the list as it was chosen.
	private void RefreshScopeItems(bool force = false)
	{
		if (!IsOpen && !force)
			return;

		FindBarLabels labels = Labels;
		FindScopeKind current = Scope;
		string? blockName = current == FindScopeKind.CurrentBlock ? _blockName : Host?.GetBlock(_editor.CaretOffset)?.Name;
		List<FindScopeItem> options = [];

		if (blockName is not null)
			options.Add(new FindScopeItem(FindScopeKind.CurrentBlock, string.Format(CultureInfo.CurrentCulture, labels.ScopeBlockFormat, blockName)));

		if (current == FindScopeKind.Selection || HasMultiLineSelection())
			options.Add(new FindScopeItem(FindScopeKind.Selection, labels.ScopeSelectionText));

		options.Add(new FindScopeItem(FindScopeKind.CurrentDocument, labels.ScopeDocumentText));

		if (Host?.Supports(FindScopeKind.OpenDocuments) == true)
			options.Add(new FindScopeItem(FindScopeKind.OpenDocuments, labels.ScopeOpenDocumentsText));

		if (Host?.Supports(FindScopeKind.Project) == true)
			options.Add(new FindScopeItem(FindScopeKind.Project, labels.ScopeProjectText));

		if (!force && options.SequenceEqual(_scopeItems))
		{
			SetScopeBoxItems(resetItems: false);

			return;
		}

		_scopeItems = options;

		SetScopeBoxItems(resetItems: true);

		ScopeItemsChanged?.Invoke(this, EventArgs.Empty);
	}

	private void SetScopeBoxItems(bool resetItems = true)
	{
		if (_scopeBox is null)
			return;

		bool wasSyncing = _isSyncingScope;

		_isSyncingScope = true;

		try
		{
			FindScopeKind current = Scope;

			if (resetItems)
				_scopeBox.ItemsSource = _scopeItems;

			FindScopeItem? selected = _scopeItems.FirstOrDefault(option => option.Kind == current);

			if (!Equals(_scopeBox.SelectedItem, selected))
				_scopeBox.SelectedItem = selected;
		}
		finally
		{
			_isSyncingScope = wasSyncing;
		}
	}

	private void HandleScopeChosen()
	{
		if (_isAssigning || _isSyncingScope || _scopeBox?.SelectedItem is not FindScopeItem option || option.Kind == Scope)
			return;

		ChooseScopeByUser(option.Kind);
	}

	private void ChooseScopeByUser(FindScopeKind kind)
	{
		ChooseScope(kind);

		InputChanged?.Invoke(this, EventArgs.Empty);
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

	// The find next button repeats the last step, so a step that went backward makes it step backward, and a step that went forward makes it step forward.
	private void SetStepDirection(bool backward)
	{
		if (StepsBackward == backward)
			return;

		SetStepsBackward(backward);
		SetPartDescriptions();
	}

	private void HandleStepClicked(bool forward)
	{
		RunFromInput(StepAsync(forward));
		FocusQueryBox(selectAll: false);
	}

	private void HandleReplaceClicked(bool all)
	{
		// The buttons are disabled over a read-only editor, so a click that still arrives, through automation, does nothing.
		if (IsEditorReadOnly)
			return;

		if (all)
			RunFromInput(ReplaceAllAsync());
		else
			RunFromInput(ReplaceCurrentAsync());

		FocusQueryBox(selectAll: false);
	}

	private void HandleClearClicked()
	{
		if (FindBoxPart is null)
			return;

		FindBoxPart.Text = string.Empty;

		FocusQueryBox(selectAll: false);
	}

	// A text of the recent queries or replacements goes into its box as the user's own edit would.
	private void TakeHistoryText(bool replace, string text)
	{
		TextBox? box = replace ? ReplaceBoxPart : FindBoxPart;

		if (box is null)
			return;

		box.Text = text;

		_ = box.Focus();
	}

	// The engine shows the recent texts of a box and the menu of the split button, and hands the choice back through the members above.
	partial void ShowHistory(bool replace);

	partial void ShowNextMenu();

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

	// The scope of the selected lines holds the lines that were selected; with it off and no other scope chosen, the document is the scope.
	private void UpdateScope()
	{
		if (SelectionScopeOn && _editor.SelectionLength > 0)
		{
			_scopeKind = FindScopeKind.CurrentDocument;
			_blockName = string.Empty;

			CaptureScope(ReadSelection());
		}
		else if (SelectionScopeOn || _scopeKind == FindScopeKind.CurrentDocument)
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

				Controller.HandleSelectionChanged(ReadSelection());
			}
		});
	}

	private void HandleDocumentChanged()
	{
		// A call of the host that moves on from the old document ends with the document swap.
		CancelHostCall();

		_scopeStart = null;
		_scopeEnd = null;
		_scopeKind = FindScopeKind.CurrentDocument;
		_blockName = string.Empty;

		if (IsOpen)
		{
			Assign(() => SelectionScopeOn = false);
			ApplyQuery();
			RefreshScopeItems();
		}
	}

	private void HandleSelectionChanged()
	{
		UpdateStates();
		RefreshScopeItems();

		if (!IsOpen || _isSelecting)
			return;

		_searchOrigin = _editor.SelectionStart;
		Controller.HandleSelectionChanged(ReadSelection());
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
			SetSummary(Labels.UnknownPosition, isProblem: false, Labels.SearchingTooltip, announce: false);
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

			SetSummary(summary, isProblem: true, Controller.FailureMessage, announce: true);
			return;
		}

		int count = Controller.Matches.Count;

		if (count == 0)
		{
			// An empty query has no result either, and only a query that found nothing is a problem.
			SetSummary(Labels.NoResults, isProblem: Controller.Query.Text.Length > 0, null, announce: Controller.Query.Text.Length > 0);
			return;
		}

		string countText = count.ToString(CultureInfo.InvariantCulture);
		string total = Controller.HasMoreMatches ? countText + Labels.MoreMatchesSuffix : countText;
		string current = Controller.CurrentIndex < 0 ? Labels.UnknownPosition : (Controller.CurrentIndex + 1).ToString(CultureInfo.InvariantCulture);

		// A position that is not known yet is not announced, and the position that follows it is.
		SetSummary(string.Format(CultureInfo.CurrentCulture, Labels.MatchPositionFormat, current, total), isProblem: false, null, announce: Controller.CurrentIndex >= 0);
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

			if (!HandleEditorKeys)
				return false;
		}

		if (control && !alt && !shift && (key == Key.F || key == Key.H))
		{
			Open(showReplace: key == Key.H);
			return true;
		}

		if (key == Key.F3 && !control && !alt)
		{
			RunFromInput(StepAsync(forward: !shift));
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
			// An open list of scopes closes first, as every list does; the next Escape closes the bar.
			if (_scopeBox?.IsDropDownOpen == true)
				return false;

			Close();
			return true;
		}

		if (IsDropDownKey(key, control, shift, alt) && OpenDropDownOf(source))
			return true;

		if (key == Key.Tab && !control && !alt)
			return MoveFocus(backwards: shift);

		if (key == Key.Enter && control && alt)
		{
			if (!IsEditorReadOnly)
				RunFromInput(ReplaceAllAsync());

			return true;
		}

		if (key == Key.Enter && !control && !alt)
		{
			// A focused button presses itself.
			if (source == KeySourceKind.Other)
				return false;

			if (source == KeySourceKind.ReplaceBox)
			{
				if (!IsEditorReadOnly)
					RunFromInput(ReplaceCurrentAsync());
			}
			else
			{
				// Enter repeats the direction that the split button shows, and Shift+Enter always goes back.
				RunFromInput(StepAsync(forward: !shift && !StepsBackward));
			}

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
				ChooseScopeByUser(Scope == FindScopeKind.Selection ? FindScopeKind.CurrentDocument : FindScopeKind.Selection);

				return true;

			default:
				return false;
		}

		HandleQueryEdited();

		return true;
	}

	// Alt+Down and F4 open the list of the control that has the focus, as they do in a combo box.
	internal static bool IsDropDownKey(Key key, bool control, bool shift, bool alt) => !control && !shift && ((alt && key == Key.Down) || (!alt && key == Key.F4));

	// The recent texts of a box, or the menu of the find next button. The list of scopes is a combo box, which opens itself.
	private bool OpenDropDownOf(KeySourceKind source)
	{
		switch (source)
		{
			case KeySourceKind.FindBox:
				ShowHistory(replace: false);

				return true;

			case KeySourceKind.ReplaceBox:
				ShowHistory(replace: true);

				return true;

			default:
				if (_parts?.Next is not { } next || !HasFocusWithin(next))
					return false;

				ShowNextMenu();

				return true;
		}
	}

	// The order of the find widget of Visual Studio, which neither engine's own tab order produces from the nested panels of the template: the query box and
	// the find next button, the close button, the replace box and its buttons, the switches, the list of scopes, and last the chevron. The clear button, the
	// history buttons and the arrow of the split button take the mouse and the keys above, so they are no stops. A control that is hidden or disabled is
	// skipped, so the replace controls drop out while the replace row is hidden.
	internal bool MoveFocus(bool backwards)
	{
		if (_parts is not { } parts)
			return false;

		Control?[] order =
		[
			FindBoxPart,
			parts.Next,
			parts.Close,
			ReplaceBoxPart,
			parts.Replace,
			parts.ReplaceAll,
			MatchCasePart,
			_matchWholeWord,
			_useRegex,
			_preserveCase,
			_scopeBox,
			_replaceToggle,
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

		internal ToggleButton? ReplaceToggle { get; init; }

		internal TextBlock? Summary { get; init; }

		internal Control? Next { get; init; }

		internal Control? NextMenu { get; init; }

		internal Control? Close { get; init; }

		internal Control? ClearFind { get; init; }

		internal Control? FindHistoryButton { get; init; }

		internal Control? ReplaceHistoryButton { get; init; }

		internal Control? Replace { get; init; }

		internal Control? ReplaceAll { get; init; }

		internal ComboBox? Scope { get; init; }

		internal Control? ResizeGrip { get; init; }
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
