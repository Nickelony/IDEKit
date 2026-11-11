using Nickelony.CodeKit.Editor.Diff;
using Nickelony.Toolkit.TextDiff;
#if AVALONIAEDIT
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Editing;
#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Editing;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.Diff;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Diff;

#endif

/// <summary>Shows two texts and the difference between them in editors: side by side, or inline in one read-only editor.</summary>
/// <remarks>
/// <para>
/// The original text is read-only, the modified text is editable unless <see cref="IsModifiedReadOnly"/> is set, and a change to either text
/// computes the diff again after a short pause. The changed lines and words are tinted, and a gutter beside each editor offers one icon per hunk:
/// the modified side reverts the hunk to the original lines, and the original side stages it, which copies the modified lines into the original text.
/// The two editors scroll together by the line mapping of the diff.
/// </para>
/// <para>
/// A revert or a stage is one change of the document, so one undo step undoes it. The panel configures its editors only for the diff,
/// so a host sets the syntax highlighting of all of them with <see cref="SyntaxHighlighting"/> and the font and the other editor options
/// with <see cref="ConfigureEditors"/>.
/// </para>
/// </remarks>
public sealed class DiffPanel : Grid
{
	private const string RevertIconData = "M 0,5 L 5,0 L 5,3 L 10,3 L 10,7 L 5,7 L 5,10 Z";
	private const string StageIconData = "M 10,5 L 5,0 L 5,3 L 0,3 L 0,7 L 5,7 L 5,10 Z";

	private static readonly TimeSpan s_refreshDelay = TimeSpan.FromMilliseconds(200);

	private readonly TextEditor _originalEditor = new();
	private readonly TextEditor _modifiedEditor = new();
	private readonly TextEditor _inlineEditor = new();

	private readonly GridSplitter _splitter = new();

	private readonly DiffHighlightRenderer _originalRenderer;
	private readonly DiffHighlightRenderer _modifiedRenderer;
	private readonly DiffHighlightRenderer _inlineRenderer;

	private readonly DiffHunkMargin _stageMargin;
	private readonly DiffHunkMargin _revertMargin;

	private readonly DispatcherTimer _refreshTimer = new() { Interval = s_refreshDelay };

	private DiffOptions _options = new() { MaxComputationTime = TimeSpan.FromSeconds(1) };
	private DiffTheme _theme = DiffTheme.Default;
	private DiffLayoutMode _layout;
	private DiffResult _result = LineDiffer.Compare(string.Empty, string.Empty);
	private List<int> _inlineChangeStarts = [];
	private bool _isSyncingScroll;

	/// <summary>Creates a panel that shows two empty texts.</summary>
	public DiffPanel()
	{
		DiffEditorOperations.Configure(_originalEditor, isReadOnly: true);
		DiffEditorOperations.Configure(_modifiedEditor, isReadOnly: false);
		DiffEditorOperations.Configure(_inlineEditor, isReadOnly: true);

		_originalRenderer = AttachRenderer(_originalEditor);
		_modifiedRenderer = AttachRenderer(_modifiedEditor);
		_inlineRenderer = AttachRenderer(_inlineEditor);

		_stageMargin = new DiffHunkMargin(Geometry.Parse(StageIconData), static hunk => hunk.Original, hunk => RequestHunkAction(DiffHunkActionKind.Stage, hunk));
		_revertMargin = new DiffHunkMargin(Geometry.Parse(RevertIconData), static hunk => hunk.Modified, hunk => RequestHunkAction(DiffHunkActionKind.Revert, hunk));

		_originalEditor.TextArea.LeftMargins.Add(_stageMargin);
		_modifiedEditor.TextArea.LeftMargins.Add(_revertMargin);

		ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
		ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

		_splitter.Width = 5.0;
		_splitter.HorizontalAlignment = HorizontalAlignment.Stretch;
		_splitter.VerticalAlignment = VerticalAlignment.Stretch;

		SetColumn(_originalEditor, 0);
		SetColumn(_splitter, 1);
		SetColumn(_modifiedEditor, 2);
		SetColumn(_inlineEditor, 0);

		SetColumnSpan(_inlineEditor, 3);

		Children.Add(_originalEditor);
		Children.Add(_splitter);
		Children.Add(_modifiedEditor);
		Children.Add(_inlineEditor);

		_originalEditor.Document.TextChanged += HandleOriginalTextChanged;
		_modifiedEditor.Document.TextChanged += HandleModifiedTextChanged;

		_originalEditor.TextArea.TextView.ScrollOffsetChanged += (_, _) => SyncScroll(_originalEditor, _modifiedEditor, sourceIsOriginal: true);
		_modifiedEditor.TextArea.TextView.ScrollOffsetChanged += (_, _) => SyncScroll(_modifiedEditor, _originalEditor, sourceIsOriginal: false);

		_refreshTimer.Tick += (_, _) => Refresh();

		ApplyLayout();
		ApplyTheme();
	}

	/// <summary>Raised after the original text changed, whether by the host, by a stage or by the pause that follows an edit.</summary>
	public event EventHandler? OriginalTextChanged;

	/// <summary>Raised after the modified text changed, whether by the host, by the user or by a revert.</summary>
	public event EventHandler? ModifiedTextChanged;

	/// <summary>Raised after the diff was computed again.</summary>
	public event EventHandler<DiffUpdatedEventArgs>? DiffUpdated;

	/// <summary>Raised when the user clicks the icon of a hunk, before the panel acts on it.</summary>
	/// <remarks>
	/// A handler that performs the action itself, such as one that applies
	/// a hunk to a document, sets <see cref="HunkActionRequestedEventArgs.Handled"/>, and the panel leaves its texts alone.
	/// <see cref="StageHunk"/> and <see cref="RevertHunk"/> raise nothing.
	/// </remarks>
	public event EventHandler<HunkActionRequestedEventArgs>? HunkActionRequested;

	/// <summary>The read-only editor of the original text in the side-by-side layout.</summary>
	public TextEditor OriginalEditor => _originalEditor;

	/// <summary>The editor of the modified text in the side-by-side layout.</summary>
	public TextEditor ModifiedEditor => _modifiedEditor;

	/// <summary>The read-only editor of the inline layout, which holds the unified text and not either source text.</summary>
	public TextEditor InlineEditor => _inlineEditor;

	/// <summary>The latest diff between the two texts. It is empty until the first text is assigned.</summary>
	public DiffResult Result => _result;

	/// <summary>The original text, such as the saved text of a file or the text in the index.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <remarks>
	/// Assigning it clears the undo history of that editor and computes the diff at once.
	/// </remarks>
	public string OriginalText
	{
		get => _originalEditor.Document.Text;
		set => ReplaceText(_originalEditor, value ?? throw new ArgumentNullException(nameof(value)));
	}

	/// <summary>The modified text, such as the text in the editor.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <remarks>
	/// Assigning it clears the undo history of that editor and computes the diff at once.
	/// </remarks>
	public string ModifiedText
	{
		get => _modifiedEditor.Document.Text;
		set => ReplaceText(_modifiedEditor, value ?? throw new ArgumentNullException(nameof(value)));
	}

	/// <summary>Whether the modified editor refuses input, which also turns off the revert icons. The default is <see langword="false"/>.</summary>
	public bool IsModifiedReadOnly
	{
		get => _modifiedEditor.IsReadOnly;
		set => _modifiedEditor.IsReadOnly = value;
	}

	/// <summary>How the two texts are arranged. The default is <see cref="DiffLayoutMode.SideBySide"/>.</summary>
	public DiffLayoutMode Layout
	{
		get => _layout;
		set
		{
			if (_layout == value)
				return;

			_layout = value;
			ApplyLayout();
		}
	}

	/// <summary>The options of the diff. The default compares exactly, allows one second and finds the changed words.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public DiffOptions Options
	{
		get => _options;
		set
		{
			_options = value ?? throw new ArgumentNullException(nameof(value));
			Refresh();
		}
	}

	/// <summary>The colors of the tints and the icons.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public DiffTheme DiffTheme
	{
		get => _theme;
		set
		{
			_theme = value ?? throw new ArgumentNullException(nameof(value));
			ApplyTheme();
		}
	}

	/// <summary>The syntax highlighting of <see cref="OriginalEditor"/>, <see cref="ModifiedEditor"/> and <see cref="InlineEditor"/>.</summary>
	/// <remarks>
	/// Assigning it sets the highlighting of every editor of the panel. A highlighting that is not a definition, such as a TextMate session,
	/// is installed with <see cref="ConfigureEditors"/>.
	/// </remarks>
	public IHighlightingDefinition? SyntaxHighlighting
	{
		get => _modifiedEditor.SyntaxHighlighting;
		set
		{
			_originalEditor.SyntaxHighlighting = value;
			_modifiedEditor.SyntaxHighlighting = value;
			_inlineEditor.SyntaxHighlighting = value;
		}
	}

	/// <summary>Runs an action once for each of <see cref="OriginalEditor"/>, <see cref="ModifiedEditor"/> and <see cref="InlineEditor"/>.</summary>
	/// <param name="configure">Sets the font, the options or the highlighting of the editor it receives.</param>
	/// <exception cref="ArgumentNullException"><paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The documents of the editors stay the same for the life of the panel, so a highlighting that binds to a document survives
	/// <see cref="OriginalText"/> and <see cref="ModifiedText"/> assignments.
	/// </remarks>
	public void ConfigureEditors(Action<TextEditor> configure)
	{
		ArgumentNullException.ThrowIfNull(configure);

		configure(_originalEditor);
		configure(_modifiedEditor);
		configure(_inlineEditor);
	}

	/// <summary>Computes the diff now and repaints, instead of after the pause that follows an edit.</summary>
	public void Refresh()
	{
		_refreshTimer.Stop();

		_result = LineDiffer.Compare(_originalEditor.Document.Text, _modifiedEditor.Document.Text, _options);

		_originalRenderer.Highlights = DiffHighlightMap.ForOriginal(_result);
		_modifiedRenderer.Highlights = DiffHighlightMap.ForModified(_result);

		_stageMargin.SetHunks(_result.Hunks);
		_revertMargin.SetHunks(_result.Hunks);

		if (_layout == DiffLayoutMode.Inline)
			ShowInlineDocument();

		DiffUpdated?.Invoke(this, new DiffUpdatedEventArgs(_result));
	}

	/// <summary>Gives the lines of <paramref name="hunk"/> their original text back, in one undo step of the modified editor.</summary>
	/// <param name="hunk">A hunk of <see cref="Result"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="hunk"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A call during the pause after an edit computes the diff and does nothing else, because the hunk may describe older text.
	/// </remarks>
	public void RevertHunk(DiffHunk hunk)
	{
		ArgumentNullException.ThrowIfNull(hunk);

		if (!TryUseCurrentDiff())
			return;

		DiffEdit edit = _result.GetRevertEdit(hunk);
		_modifiedEditor.Document.Replace(edit.Start, edit.Length, edit.NewText);

		Refresh();
	}

	/// <summary>Copies the modified lines of <paramref name="hunk"/> into the original text, so the two texts agree on the hunk.</summary>
	/// <param name="hunk">A hunk of <see cref="Result"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="hunk"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A host that keeps the original text elsewhere, such as an index, reads <see cref="OriginalText"/> when <see cref="OriginalTextChanged"/>
	/// is raised.
	/// </remarks>
	public void StageHunk(DiffHunk hunk)
	{
		ArgumentNullException.ThrowIfNull(hunk);

		if (!TryUseCurrentDiff())
			return;

		DiffEdit edit = _result.GetStageEdit(hunk);
		_originalEditor.Document.Replace(edit.Start, edit.Length, edit.NewText);

		Refresh();
	}

	/// <summary>Moves the caret to the first line of the next hunk after the caret line.</summary>
	/// <returns><see langword="true"/> when a hunk follows the caret; otherwise, <see langword="false"/>.</returns>
	public bool GoToNextChange() => MoveToChange(forward: true);

	/// <summary>Moves the caret to the first line of the nearest hunk before the caret line.</summary>
	/// <returns><see langword="true"/> when a hunk precedes the caret; otherwise, <see langword="false"/>.</returns>
	public bool GoToPreviousChange() => MoveToChange(forward: false);

	private static DiffHighlightRenderer AttachRenderer(TextEditor editor)
	{
		var renderer = new DiffHighlightRenderer(editor.TextArea.TextView);
		editor.TextArea.TextView.BackgroundRenderers.Add(renderer);

		return renderer;
	}

	private void RequestHunkAction(DiffHunkActionKind action, DiffHunk hunk)
	{
		var request = new HunkActionRequestedEventArgs(hunk, action);

		HunkActionRequested?.Invoke(this, request);

		if (request.Handled)
			return;

		if (action == DiffHunkActionKind.Stage)
			StageHunk(hunk);
		else
			RevertHunk(hunk);
	}

	private void ReplaceText(TextEditor editor, string text)
	{
		DiffEditorOperations.ReplaceText(editor, text);
		Refresh();
	}

	// A hunk of an older diff may not describe the text, so an action waits for the diff of the text on screen.
	private bool TryUseCurrentDiff()
	{
		if (!_refreshTimer.IsEnabled)
			return true;

		Refresh();
		return false;
	}

	private void HandleOriginalTextChanged(object? sender, EventArgs e)
	{
		_refreshTimer.Stop();
		_refreshTimer.Start();

		OriginalTextChanged?.Invoke(this, EventArgs.Empty);
	}

	private void HandleModifiedTextChanged(object? sender, EventArgs e)
	{
		_refreshTimer.Stop();
		_refreshTimer.Start();

		ModifiedTextChanged?.Invoke(this, EventArgs.Empty);
	}

	private void ApplyLayout()
	{
		bool isInline = _layout == DiffLayoutMode.Inline;

		DiffEditorOperations.SetVisible(_originalEditor, !isInline);
		DiffEditorOperations.SetVisible(_splitter, !isInline);
		DiffEditorOperations.SetVisible(_modifiedEditor, !isInline);
		DiffEditorOperations.SetVisible(_inlineEditor, isInline);

		if (isInline)
			ShowInlineDocument();
	}

	private void ApplyTheme()
	{
		_originalRenderer.Theme = _theme;
		_modifiedRenderer.Theme = _theme;
		_inlineRenderer.Theme = _theme;

		_stageMargin.IconBrush = _theme.ActionIconBrush;
		_revertMargin.IconBrush = _theme.ActionIconBrush;
	}

	private void ShowInlineDocument()
	{
		InlineDiffDocument document = InlineDiffDocumentBuilder.Build(_result);

		int caretOffset = _inlineEditor.CaretOffset;

		_inlineEditor.Document.Text = document.Text;
		_inlineEditor.CaretOffset = Math.Min(caretOffset, document.Text.Length);
		_inlineRenderer.Highlights = document.Highlights;

		_inlineChangeStarts = FindInlineChangeStarts(document);
	}

	// The first line of each run of added and removed lines is where the caret goes for a next or previous change.
	private static List<int> FindInlineChangeStarts(InlineDiffDocument document)
	{
		var starts = new List<int>();

		for (int line = 0; line < document.Lines.Count; line++)
		{
			bool changed = document.Lines[line].Kind != InlineDiffLineKind.Unchanged;

			if (changed && (line == 0 || document.Lines[line - 1].Kind == InlineDiffLineKind.Unchanged))
				starts.Add(line);
		}

		return starts;
	}

	private bool MoveToChange(bool forward)
	{
		TextEditor editor = _layout == DiffLayoutMode.Inline ? _inlineEditor : _modifiedEditor;
		int caretLine = editor.TextArea.Caret.Line - 1;

		int target = _layout == DiffLayoutMode.Inline ? FindInlineChange(caretLine, forward) : FindModifiedChange(caretLine, forward);

		if (target < 0)
			return false;

		editor.TextArea.Caret.Line = Math.Min(target, editor.Document.LineCount - 1) + 1;
		editor.TextArea.Caret.Column = 1;

		editor.ScrollToLine(editor.TextArea.Caret.Line);

		return true;
	}

	private int FindModifiedChange(int caretLine, bool forward)
	{
		int index = forward ? _result.FindNextHunkIndex(caretLine) : _result.FindPreviousHunkIndex(caretLine);
		return index < 0 ? -1 : _result.Hunks[index].Modified.Start;
	}

	private int FindInlineChange(int caretLine, bool forward)
	{
		for (int index = 0; index < _inlineChangeStarts.Count; index++)
		{
			int start = forward ? _inlineChangeStarts[index] : _inlineChangeStarts[^(index + 1)];

			if (forward ? start > caretLine : start < caretLine)
				return start;
		}

		return -1;
	}

	// The other editor scrolls to the line that faces the first visible line of this one, at the same distance into the line.
	private void SyncScroll(TextEditor source, TextEditor target, bool sourceIsOriginal)
	{
		TextView sourceView = source.TextArea.TextView;

		if (_isSyncingScroll || _layout != DiffLayoutMode.SideBySide || sourceView.Document is null)
			return;

		DocumentLine firstLine = sourceView.GetDocumentLineByVisualTop(sourceView.VerticalOffset);

		int sourceLine = firstLine.LineNumber - 1;
		int targetLine = sourceIsOriginal ? _result.MapOriginalLineToModified(sourceLine) : _result.MapModifiedLineToOriginal(sourceLine);

		targetLine = Math.Clamp(targetLine, 0, target.Document.LineCount - 1);

		double offset = target.TextArea.TextView.GetVisualTopByDocumentLine(targetLine + 1) + (sourceView.VerticalOffset - sourceView.GetVisualTopByDocumentLine(firstLine.LineNumber));

		_isSyncingScroll = true;

		try
		{
			ScrollOffsetRestorer.Restore(target, target.TextArea.TextView.ScrollOffset.X, offset);
		}
		finally
		{
			_isSyncingScroll = false;
		}
	}
}
