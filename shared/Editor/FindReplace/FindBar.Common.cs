using System.Globalization;
using Nickelony.CodeKit.Editor.FindReplace;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
#if AVALONIAEDIT
using Avalonia.Input;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia.Editing;
#else
using System.Windows.Input;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.Editor.Wpf.Editing;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.FindReplace;

#else

namespace Nickelony.CodeKit.Editor.Wpf.FindReplace;

#endif

/// <summary>A find and replace bar for one editor: a query box, a replace box, match toggles, a match counter and the match highlights.</summary>
/// <remarks>
/// <para>
/// The host places the bar over or beside the editor, for example in the top-right corner of a grid that holds the editor. The bar is hidden
/// until <see cref="Open"/> shows it, and it lives as long as its editor: it subscribes to the editor and adds a <see cref="FindMatchRenderer"/>
/// to its text view. The matching is the exact matching of <see cref="FindController"/>, and a malformed or runaway regular expression shows
/// in the counter instead of throwing.
/// </para>
/// <para>
/// While the bar is open, Enter and Shift+Enter in the query box select the next and the previous match,
/// Enter in the replace box replaces the current match, Ctrl+Alt+Enter replaces every match, Esc closes the bar, and Alt+C, Alt+W, Alt+R,
/// Alt+P and Alt+L toggle match case, whole word, regular expression, preserve case and the selection scope. With <see cref="HandlesEditorKeys"/>,
/// Ctrl+F and Ctrl+H open the bar, F3 and Shift+F3 select the next and the previous match, and Esc closes the bar while the editor has the focus.
/// A replacement is one edit batch, so it is one undo step and anchors in the document move per match.
/// </para>
/// <para>
/// While the bar is open with a query typed, a burst of edits reads the whole text and evaluates the query over it once, at background priority,
/// so the cost grows with the document: a text of tens of millions of characters pays a copy of it and several milliseconds of matching
/// after each burst. Close the bar to stop that cost.
/// </para>
/// <para>
/// The bar paints with its <c>Background</c>, <c>BorderBrush</c> and <see cref="Foreground"/>, which an <c>EditorVisualPalette</c> sets in one call.
/// The call members run on the thread that owns the editor.
/// </para>
/// </remarks>
public partial class FindBar
{
	private readonly TextEditor _editor;
	private readonly FindController _controller = new();
	private readonly FindMatchRenderer _renderer;

	private TextAnchor? _scopeStart;
	private TextAnchor? _scopeEnd;

	private int _searchOrigin;

	private bool _isOpen;
	private bool _isSelecting;
	private bool _isAssigning;
	private bool _isRefreshPending;

	/// <param name="editor">The editor whose text the bar searches.</param>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	public FindBar(TextEditor editor)
	{
		ArgumentNullException.ThrowIfNull(editor);

		_editor = editor;
		_renderer = new FindMatchRenderer(_controller, editor.TextArea.TextView);

		editor.TextArea.TextView.BackgroundRenderers.Add(_renderer);

		BuildContent();
		ShowBar(false);

		_controller.Changed += (_, _) => UpdateSummary();

		editor.TextChanged += (_, _) => HandleTextChanged();
		editor.DocumentChanged += (_, _) => HandleDocumentChanged();
		editor.TextArea.SelectionChanged += (_, _) => HandleSelectionChanged();

		AttachKeyHandlers();
	}

	/// <summary>Whether Ctrl+F, Ctrl+H, F3 and Shift+F3 act while the editor has the focus; the default is <see langword="true"/>.</summary>
	/// <remarks>
	/// A host that routes those strokes itself, for example through a key
	/// binding service that lets a person rebind them, sets this to <see langword="false"/> and calls <see cref="Open"/>,
	/// <see cref="FindNext"/> and <see cref="FindPrevious"/>. Esc still closes the open bar.
	/// </remarks>
	public bool HandlesEditorKeys { get; set; } = true;

	/// <summary>The controller that holds the matches the bar shows.</summary>
	public FindController Controller => _controller;

	/// <summary>The renderer that highlights the matches in the text view of the editor.</summary>
	public FindMatchRenderer Renderer => _renderer;

	/// <summary>Whether the bar is shown.</summary>
	public bool IsOpen => _isOpen;

	/// <summary>The query in the boxes and switches of the bar, which the bar keeps while it is closed.</summary>
	/// <remarks>
	/// Assigning a query fills the query box and the switches without raising <see cref="InputChanged"/>, and, when the bar is open,
	/// finds from the selection of the editor.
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

			if (_isOpen)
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
	/// Setting it with a non-empty selection limits the search to that selection, which follows edits. Setting it with an empty selection
	/// does not limit the search.
	/// </remarks>
	public bool LimitsToSelection
	{
		get => SelectionScopeOn;
		set
		{
			SelectionScopeOn = value;
			HandleScopeToggled();
		}
	}

	/// <summary>Raised after a person changed the query, the replacement text or a switch of the bar.</summary>
	public event EventHandler? InputChanged;

	/// <summary>Shows the bar and moves the focus to its query box.</summary>
	/// <param name="showReplace">Whether the replace box is shown too.</param>
	/// <remarks>
	/// A selection of one line becomes the query, and a selection over several lines becomes the scope that <see cref="LimitsToSelection"/> sets.
	/// Opening an open bar selects its query text, and shows the replace box when <paramref name="showReplace"/> is set.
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

		if (!_isOpen)
		{
			_isOpen = true;
			ShowBar(true);
		}

		ApplyQuery();
	}

	/// <summary>Hides the bar, clears the highlights, and returns the focus to the editor.</summary>
	public void Close()
	{
		if (!_isOpen)
			return;

		_isOpen = false;

		ShowBar(false);
		ReleaseScope();

		_controller.Query = FindQuery.Empty;

		_editor.TextArea.Focus();
	}

	/// <summary>Selects the next match after the selection of the editor, wrapping to the first, and shows the bar when it is closed.</summary>
	/// <returns><see langword="true"/> when a match was selected; otherwise, <see langword="false"/>.</returns>
	public bool FindNext() => Step(forward: true);

	/// <summary>Selects the previous match before the selection of the editor, wrapping to the last, and shows the bar when it is closed.</summary>
	/// <returns><see langword="true"/> when a match was selected; otherwise, <see langword="false"/>.</returns>
	public bool FindPrevious() => Step(forward: false);

	/// <summary>Replaces the current match, then selects the next one; with no current match, it selects the next match.</summary>
	/// <returns><see langword="true"/> when a match was replaced; otherwise, <see langword="false"/>.</returns>
	public bool ReplaceCurrent()
	{
		if (!_isOpen)
			return false;

		SyncText();

		_controller.UpdateSelection(ReadSelection());

		if (_controller.GetReplaceCurrentEdit(ReplaceInput, PreserveCaseOn) is not { } edit)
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
		Reveal(_controller.MoveToNext(new TextRange(caretOffset, 0)));

		return true;
	}

	/// <summary>Replaces every match inside the scope as one undo step.</summary>
	/// <returns>The number of matches that were replaced.</returns>
	public int ReplaceAll()
	{
		if (!_isOpen)
			return 0;

		SyncText();

		IReadOnlyList<TextIncrementalEdit> edits = _controller.GetReplaceAllEdits(ReplaceInput, PreserveCaseOn);

		if (edits.Count == 0)
			return 0;

		ApplyEdits(edits);
		SyncText();

		return edits.Count;
	}

	private bool Step(bool forward)
	{
		if (!_isOpen)
			ShowAndSeed(showReplace: false);

		SyncText();

		TextRange selection = ReadSelection();
		TextRange? match = forward ? _controller.MoveToNext(selection) : _controller.MoveToPrevious(selection);

		Reveal(match);

		return match is not null;
	}

	private void SelectNearest() => Reveal(_controller.MoveToNearest(_searchOrigin));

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
		_controller.Scope = ReadScope();
		_controller.Text = _editor.Document?.Text ?? string.Empty;
	}

	private void ApplyQuery()
	{
		SyncText();
		_controller.Query = ReadQuery();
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

		SelectionScopeOn = false;
	}

	// Runs a change of the controls that must not count as an edit of the person.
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

	private void HandleToggleClicked()
	{
		HandleQueryEdited();
		FocusQueryBox(selectAll: false);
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
		if (!_isOpen || _isAssigning)
			return;

		ApplyQuery();
		SelectNearest();

		InputChanged?.Invoke(this, EventArgs.Empty);
	}

	private void HandleScopeToggled()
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

		HandleQueryEdited();
	}

	private void HandleTextChanged()
	{
		if (!_isOpen || _isRefreshPending)
			return;

		_isRefreshPending = true;

		PostRefresh(() =>
		{
			_isRefreshPending = false;

			if (_isOpen)
			{
				// With no query there is nothing to match, so the text is read when a query or a move needs it.
				if (_controller.Query.Text.Length > 0)
					SyncText();

				_controller.UpdateSelection(ReadSelection());
			}
		});
	}

	private void HandleDocumentChanged()
	{
		_scopeStart = null;
		_scopeEnd = null;

		if (_isOpen)
		{
			SelectionScopeOn = false;
			ApplyQuery();
		}
	}

	private void HandleSelectionChanged()
	{
		if (!_isOpen || _isSelecting)
			return;

		_searchOrigin = _editor.SelectionStart;
		_controller.UpdateSelection(ReadSelection());
	}

	private void UpdateSummary()
	{
		if (_controller.FailureKind != FindFailureKind.None)
		{
			ShowSummary(_controller.FailureKind == FindFailureKind.TimedOut ? "Too slow" : "Invalid pattern", isProblem: true, _controller.FailureMessage);
			return;
		}

		if (_controller.Query.Text.Length == 0)
		{
			ShowSummary(string.Empty, isProblem: false, null);
			return;
		}

		int count = _controller.Matches.Count;

		if (count == 0)
		{
			ShowSummary("No results", isProblem: true, null);
			return;
		}

		string total = _controller.HasMoreMatches ? $"{count}+" : count.ToString(CultureInfo.InvariantCulture);
		string current = _controller.CurrentIndex < 0 ? "?" : (_controller.CurrentIndex + 1).ToString(CultureInfo.InvariantCulture);

		ShowSummary($"{current} of {total}", isProblem: false, null);
	}

	private bool HandleKey(Key key, bool control, bool shift, bool alt, KeySourceKind source)
	{
		if (source == KeySourceKind.Editor)
		{
			if (key == Key.Escape && _isOpen)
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

	private bool HandleBarKey(Key key, bool control, bool shift, bool alt, KeySourceKind source)
	{
		if (key == Key.Escape)
		{
			Close();
			return true;
		}

		if (key == Key.Enter && control && alt)
		{
			_ = ReplaceAll();
			return true;
		}

		if (key == Key.Enter && !control && !alt)
		{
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
				MatchCaseOn = !MatchCaseOn;
				break;

			case Key.W:
				MatchWholeWordOn = !MatchWholeWordOn;
				break;

			case Key.R:
				UseRegexOn = !UseRegexOn;
				break;

			case Key.P:
				PreserveCaseOn = !PreserveCaseOn;
				break;

			case Key.L:
				SelectionScopeOn = !SelectionScopeOn;
				HandleScopeToggled();

				return true;

			default:
				return false;
		}

		HandleQueryEdited();

		return true;
	}

	/// <summary>The control a key stroke reached, which decides what Enter does.</summary>
	private enum KeySourceKind
	{
		Editor,
		FindBox,
		ReplaceBox,
	}
}
