using Nickelony.CodeKit.Editor.Diff;
using Nickelony.Toolkit.TextDiff;
#if AVALONIA
using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Editing;

namespace Nickelony.CodeKit.Editor.Avalonia.Diff;

#else
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Editing;

namespace Nickelony.CodeKit.Editor.Wpf.Diff;

#endif // AVALONIA

/// <summary>
/// Shows two texts and the difference between them in editors: side by side, or inline in one read-only editor.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The original text is read-only, the modified text is editable unless <see cref="IsModifiedReadOnly"/> is set,
/// and a change to either text computes the diff again after a short pause.
/// </description>
/// </item>
/// <item>
/// <description>
/// The changed lines and words are tinted. A gutter beside each editor offers one icon per hunk: the modified side
/// reverts the hunk to the original lines, and the original side stages it, which copies the modified lines
/// into the original text.
/// </description>
/// </item>
/// <item><description>The two editors scroll together by the line mapping of the diff.</description></item>
/// <item>
/// <description>A revert or a stage is one change of the document, so one undo step undoes it.</description>
/// </item>
/// <item>
/// <description>
/// The panel configures its editors only for the diff, so a host sets the syntax
/// highlighting of all of them with <see cref="SyntaxHighlighting"/> and the font and the other editor options
/// with <see cref="ConfigureEditors"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// The panel is a lookless control and creates its three editors itself, so a test or a host configures
/// them without a template.
/// </description>
/// </item>
/// <item>
/// <description>
/// The default template shows each editor in a content presenter named <c>PART_OriginalEditorHost</c>,
/// <c>PART_ModifiedEditorHost</c> and <c>PART_InlineEditorHost</c>. A template that lacks a part shows no editor there.
/// </description>
/// </item>
/// <item>
/// <description>
/// The state is <see cref="Layout"/>: a WPF template triggers on the value <c>Inline</c>, and an Avalonia theme selects
/// the pseudo-class <c>:inline</c>.
/// </description>
/// </item>
/// <item>
/// <description>
/// The look is a key of <see cref="EditorResourceKeys"/> that starts with <c>DiffPanel</c>, or a standard property
/// of the control.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed partial class DiffPanel
{
	internal const string OriginalEditorHostPartName = "PART_OriginalEditorHost";
	internal const string ModifiedEditorHostPartName = "PART_ModifiedEditorHost";
	internal const string InlineEditorHostPartName = "PART_InlineEditorHost";

	private const string RevertIconData = "M 0,5 L 5,0 L 5,3 L 10,3 L 10,7 L 5,7 L 5,10 Z";
	private const string StageIconData = "M 10,5 L 5,0 L 5,3 L 0,3 L 0,7 L 5,7 L 5,10 Z";

	private static readonly TimeSpan s_refreshDebounceDelay = TimeSpan.FromMilliseconds(200);

	private readonly DiffHighlightRenderer _originalRenderer;
	private readonly DiffHighlightRenderer _modifiedRenderer;
	private readonly DiffHighlightRenderer _inlineRenderer;

	private readonly DiffHunkMargin _stageMargin;
	private readonly DiffHunkMargin _revertMargin;

	private readonly DispatcherTimer _refreshTimer = new() { Interval = s_refreshDebounceDelay };

	private ContentPresenter? _originalHost;
	private ContentPresenter? _modifiedHost;
	private ContentPresenter? _inlineHost;

	private DiffOptions _options = new() { MaxComputationTime = TimeSpan.FromSeconds(1) };
	private List<int> _inlineChangeStarts = [];
	private bool _isSyncingScroll;

	/// <summary>Creates a panel that shows two empty texts.</summary>
	public DiffPanel()
	{
		DiffEditorOperations.Configure(OriginalEditor, isReadOnly: true);
		DiffEditorOperations.Configure(ModifiedEditor, isReadOnly: false);
		DiffEditorOperations.Configure(InlineEditor, isReadOnly: true);

		_originalRenderer = AttachRenderer(OriginalEditor);
		_modifiedRenderer = AttachRenderer(ModifiedEditor);
		_inlineRenderer = AttachRenderer(InlineEditor);

		_stageMargin = new DiffHunkMargin(
			Geometry.Parse(StageIconData),
			static hunk => hunk.Original,
			hunk => RequestHunkAction(DiffHunkActionKind.Stage, hunk)
		);

		_revertMargin = new DiffHunkMargin(
			Geometry.Parse(RevertIconData),
			static hunk => hunk.Modified,
			hunk => RequestHunkAction(DiffHunkActionKind.Revert, hunk)
		);

		OriginalEditor.TextArea.LeftMargins.Add(_stageMargin);
		ModifiedEditor.TextArea.LeftMargins.Add(_revertMargin);

		HandleLabelsChanged();

		OriginalEditor.Document.TextChanged += HandleOriginalTextChanged;
		ModifiedEditor.Document.TextChanged += HandleModifiedTextChanged;

		OriginalEditor.TextArea.TextView.ScrollOffsetChanged += (_, _) => SyncScroll(OriginalEditor, ModifiedEditor, sourceIsOriginal: true);
		ModifiedEditor.TextArea.TextView.ScrollOffsetChanged += (_, _) => SyncScroll(ModifiedEditor, OriginalEditor, sourceIsOriginal: false);

		_refreshTimer.Tick += (_, _) => Refresh();
	}

	/// <summary>Raised after the original text changed, whether by the host or by a stage.</summary>
	public event EventHandler? OriginalTextChanged;

	/// <summary>Raised after the modified text changed, whether by the host, by the user or by a revert.</summary>
	public event EventHandler? ModifiedTextChanged;

	/// <summary>Raised after the diff was computed again.</summary>
	public event EventHandler<DiffUpdatedEventArgs>? DiffUpdated;

	/// <summary>Raised when the user clicks the icon of a hunk, before the panel acts on it.</summary>
	/// <remarks>
	/// A handler that performs the action itself, such as one that applies a hunk
	/// to a document, sets <see cref="HunkActionRequestedEventArgs.Handled"/>, and the panel leaves its texts alone.
	/// <see cref="StageHunk"/> and <see cref="RevertHunk"/> raise nothing.
	/// </remarks>
	public event EventHandler<HunkActionRequestedEventArgs>? HunkActionRequested;

	/// <summary>The read-only editor of the original text in the side-by-side layout.</summary>
	public TextEditor OriginalEditor { get; } = new();

	/// <summary>The editor of the modified text in the side-by-side layout.</summary>
	public TextEditor ModifiedEditor { get; } = new();

	/// <summary>
	/// The read-only editor of the inline layout, which holds the unified text and not either source text.
	/// </summary>
	public TextEditor InlineEditor { get; } = new();

	/// <summary>The latest diff between the two texts, which is empty until the first text is assigned.</summary>
	public DiffResult Result { get; private set; } = LineDiffer.Compare(string.Empty, string.Empty);

	/// <summary>The original text, such as the saved text of a file or the text in the index.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <remarks>
	/// Assigning it clears the undo history of that editor and computes the diff at once.
	/// </remarks>
	public string OriginalText
	{
		get => OriginalEditor.Document.Text;
		set => ReplaceText(OriginalEditor, value ?? throw new ArgumentNullException(nameof(value)));
	}

	/// <summary>The modified text, such as the text in the editor.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <remarks>
	/// Assigning it clears the undo history of that editor and computes the diff at once.
	/// </remarks>
	public string ModifiedText
	{
		get => ModifiedEditor.Document.Text;
		set => ReplaceText(ModifiedEditor, value ?? throw new ArgumentNullException(nameof(value)));
	}

	/// <summary>
	/// Whether the modified editor refuses input; a revert icon then only raises <see cref="HunkActionRequested"/>
	/// and leaves the text alone; defaults to <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// The switch applies to the input of the user and to the icon. A direct call of <see cref="RevertHunk"/> still
	/// reverts, because a call of the host is its own decision.
	/// </remarks>
	public bool IsModifiedReadOnly
	{
		get => ModifiedEditor.IsReadOnly;
		set => ModifiedEditor.IsReadOnly = value;
	}

	/// <summary>
	/// The options of the diff; defaults to comparing exactly, allowing one second and finding the changed words.
	/// </summary>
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

	/// <summary>
	/// The syntax highlighting of <see cref="OriginalEditor"/>,
	/// <see cref="ModifiedEditor"/> and <see cref="InlineEditor"/>.
	/// </summary>
	/// <remarks>
	/// Assigning it sets the highlighting of every editor of the panel. A highlighting that is not a definition,
	/// such as a TextMate session, is installed with <see cref="ConfigureEditors"/>.
	/// </remarks>
	public IHighlightingDefinition? SyntaxHighlighting
	{
		get => ModifiedEditor.SyntaxHighlighting;
		set
		{
			OriginalEditor.SyntaxHighlighting = value;
			ModifiedEditor.SyntaxHighlighting = value;
			InlineEditor.SyntaxHighlighting = value;
		}
	}

	/// <summary>
	/// The number of times the template was applied, which stays at one while the panel shows other texts
	/// and other layouts.
	/// </summary>
	internal int TemplateApplyCount { get; private set; }

	/// <summary>
	/// The part that shows <see cref="OriginalEditor"/>, or <see langword="null"/> while the template lacks it.
	/// </summary>
	internal ContentPresenter? OriginalHostPart => _originalHost;

	/// <summary>
	/// The part that shows <see cref="ModifiedEditor"/>, or <see langword="null"/> while the template lacks it.
	/// </summary>
	internal ContentPresenter? ModifiedHostPart => _modifiedHost;

	/// <summary>
	/// The part that shows <see cref="InlineEditor"/>, or <see langword="null"/> while the template lacks it.
	/// </summary>
	internal ContentPresenter? InlineHostPart => _inlineHost;

	/// <summary>
	/// Runs an action once for each of <see cref="OriginalEditor"/>,
	/// <see cref="ModifiedEditor"/> and <see cref="InlineEditor"/>.
	/// </summary>
	/// <param name="configure">Sets the font, the options or the highlighting of the editor it receives.</param>
	/// <exception cref="ArgumentNullException"><paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The documents of the editors stay the same for the life of the panel, so a highlighting that binds to a document
	/// survives <see cref="OriginalText"/> and <see cref="ModifiedText"/> assignments.
	/// </remarks>
	public void ConfigureEditors(Action<TextEditor> configure)
	{
		ArgumentNullException.ThrowIfNull(configure);

		configure(OriginalEditor);
		configure(ModifiedEditor);
		configure(InlineEditor);
	}

	/// <summary>Computes the diff now and repaints, instead of after the pause that follows an edit.</summary>
	public void Refresh()
	{
		_refreshTimer.Stop();

		Result = LineDiffer.Compare(OriginalEditor.Document.Text, ModifiedEditor.Document.Text, _options);

		_originalRenderer.Highlights = DiffHighlightMap.ForOriginal(Result);
		_modifiedRenderer.Highlights = DiffHighlightMap.ForModified(Result);

		_stageMargin.SetHunks(Result.Hunks);
		_revertMargin.SetHunks(Result.Hunks);

		if (Layout == DiffLayoutMode.Inline)
			SetInlineDocument();

		DiffUpdated?.Invoke(this, new DiffUpdatedEventArgs(Result));
	}

	/// <summary>
	/// Gives the lines of <paramref name="hunk"/> their original text back, in one undo step of the modified editor.
	/// </summary>
	/// <param name="hunk">A hunk of <see cref="Result"/>.</param>
	/// <returns>
	/// <see langword="true"/> when the lines were given back; <see langword="false"/> when the call fell in the pause after an
	/// edit and only computed the diff, so the caller reads <see cref="Result"/> again and decides.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="hunk"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="hunk"/> is not a hunk of <see cref="Result"/>, such as a hunk of an older diff or of another panel,
	/// whose lines may still lie inside the texts.
	/// </exception>
	/// <remarks>
	/// <para>
	/// A call during the pause after an edit computes the diff and does nothing else, because the hunk may describe
	/// older text.
	/// </para>
	/// <para>
	/// The call writes the modified text also while <see cref="IsModifiedReadOnly"/> is set, which applies to the input
	/// of the user and to the revert icon. A programmatic call is the decision of the host, as <see cref="StageHunk"/>
	/// writes the original text, which no user edits.
	/// </para>
	/// </remarks>
	public bool RevertHunk(DiffHunk hunk)
	{
		ArgumentNullException.ThrowIfNull(hunk);

		ThrowIfNotAHunkOfResult(hunk);

		if (!TryUseCurrentDiff())
			return false;

		DiffEdit edit = Result.GetRevertEdit(hunk);
		ModifiedEditor.Document.Replace(edit.Start, edit.Length, edit.NewText);

		Refresh();

		return true;
	}

	/// <summary>
	/// Copies the modified lines of <paramref name="hunk"/> into the original text, so the two texts agree on the hunk.
	/// </summary>
	/// <param name="hunk">A hunk of <see cref="Result"/>.</param>
	/// <returns>
	/// <see langword="true"/> when the lines were copied; <see langword="false"/> when the call fell in the pause after an
	/// edit and only computed the diff, so the caller reads <see cref="Result"/> again and decides.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="hunk"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="hunk"/> is not a hunk of <see cref="Result"/>, such as a hunk of an older diff or of another panel,
	/// whose lines may still lie inside the texts.
	/// </exception>
	/// <remarks>
	/// A host that keeps the original text elsewhere, such as an index,
	/// reads <see cref="OriginalText"/> when <see cref="OriginalTextChanged"/> is raised.
	/// </remarks>
	public bool StageHunk(DiffHunk hunk)
	{
		ArgumentNullException.ThrowIfNull(hunk);

		ThrowIfNotAHunkOfResult(hunk);

		if (!TryUseCurrentDiff())
			return false;

		DiffEdit edit = Result.GetStageEdit(hunk);
		OriginalEditor.Document.Replace(edit.Start, edit.Length, edit.NewText);

		Refresh();

		return true;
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

	// An editor has one parent, so the host of an earlier template lets it go before the host of the new template takes it.
	private static void Host(ref ContentPresenter? current, ContentPresenter? next, TextEditor editor)
	{
		if (current is not null)
			current.Content = null;

		current = next;

		if (next is not null)
			next.Content = editor;
	}

	private void CountTemplate() => TemplateApplyCount++;

	private void AttachParts(ContentPresenter? originalHost, ContentPresenter? modifiedHost, ContentPresenter? inlineHost)
	{
		Host(ref _originalHost, originalHost, OriginalEditor);
		Host(ref _modifiedHost, modifiedHost, ModifiedEditor);
		Host(ref _inlineHost, inlineHost, InlineEditor);
	}

	// The gutters are built inside the panel, so the panel gives them the names of its labels.
	private void HandleLabelsChanged()
	{
		AutomationProperties.SetName(_stageMargin, Labels.StageMarginName);
		AutomationProperties.SetName(_revertMargin, Labels.RevertMarginName);
	}

	private void RequestHunkAction(DiffHunkActionKind action, DiffHunk hunk)
	{
		var request = new HunkActionRequestedEventArgs(hunk, action);

		HunkActionRequested?.Invoke(this, request);

		if (request.Handled)
			return;

		if (action == DiffHunkActionKind.Stage)
			StageHunk(hunk);
		else if (!IsModifiedReadOnly)
			RevertHunk(hunk);
	}

	private void ReplaceText(TextEditor editor, string text)
	{
		DiffEditorOperations.ReplaceText(editor, text);
		Refresh();
	}

	// A hunk of another diff may still fall inside the texts and then act on the wrong lines, so the actions take only a hunk of the current result.
	private void ThrowIfNotAHunkOfResult(DiffHunk hunk)
	{
		if (!Result.Hunks.Contains(hunk))
			throw new ArgumentException("The hunk is not a hunk of Result.", nameof(hunk));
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

	// The template shows the editors that the layout names, so the panel only fills the inline editor when the layout needs it.
	private void HandleLayoutChanged()
	{
		if (Layout == DiffLayoutMode.Inline)
			SetInlineDocument();
	}

	private void SetInlineDocument()
	{
		InlineDiffDocument document = InlineDiffDocumentBuilder.Build(Result);

		int caretOffset = InlineEditor.CaretOffset;

		InlineEditor.Document.Text = document.Text;
		InlineEditor.Document.UndoStack.ClearAll();

		InlineEditor.CaretOffset = Math.Min(caretOffset, document.Text.Length);
		_inlineRenderer.Highlights = document.Highlights;

		_inlineChangeStarts = FindInlineChangeStarts(document);
	}

	// The first line of each run of added and removed lines is where the caret goes for a next or previous change.
	private static List<int> FindInlineChangeStarts(InlineDiffDocument document)
	{
		var starts = new List<int>();

		for (int lineIndex = 0; lineIndex < document.Lines.Count; lineIndex++)
		{
			bool changed = document.Lines[lineIndex].Kind != InlineDiffLineKind.Unchanged;

			if (changed && (lineIndex == 0 || document.Lines[lineIndex - 1].Kind == InlineDiffLineKind.Unchanged))
				starts.Add(lineIndex);
		}

		return starts;
	}

	private bool MoveToChange(bool forward)
	{
		TextEditor editor = Layout == DiffLayoutMode.Inline ? InlineEditor : ModifiedEditor;
		int caretLineIndex = editor.TextArea.Caret.Line - 1;

		int target = Layout == DiffLayoutMode.Inline ? FindInlineChange(caretLineIndex, forward) : FindModifiedChange(caretLineIndex, forward);

		if (target < 0)
			return false;

		editor.TextArea.Caret.Line = Math.Min(target, editor.Document.LineCount - 1) + 1;
		editor.TextArea.Caret.Column = 1;

		editor.ScrollToLine(editor.TextArea.Caret.Line);

		return true;
	}

	private int FindModifiedChange(int caretLineIndex, bool forward)
	{
		int index = forward ? Result.FindNextHunkIndex(caretLineIndex) : Result.FindPreviousHunkIndex(caretLineIndex);
		return index < 0 ? -1 : Result.Hunks[index].Modified.Start;
	}

	private int FindInlineChange(int caretLineIndex, bool forward)
	{
		for (int index = 0; index < _inlineChangeStarts.Count; index++)
		{
			int start = forward ? _inlineChangeStarts[index] : _inlineChangeStarts[^(index + 1)];

			if (forward ? start > caretLineIndex : start < caretLineIndex)
				return start;
		}

		return -1;
	}

	// The other editor scrolls to the line that faces the first visible line of this one, at the same distance into the line.
	private void SyncScroll(TextEditor source, TextEditor target, bool sourceIsOriginal)
	{
		TextView sourceView = source.TextArea.TextView;

		if (_isSyncingScroll || Layout != DiffLayoutMode.SideBySide || sourceView.Document is null)
			return;

		DocumentLine firstLine = sourceView.GetDocumentLineByVisualTop(sourceView.VerticalOffset);

		int sourceLineIndex = firstLine.LineNumber - 1;
		int targetLineIndex = sourceIsOriginal ? Result.MapOriginalLineToModified(sourceLineIndex) : Result.MapModifiedLineToOriginal(sourceLineIndex);

		targetLineIndex = Math.Clamp(targetLineIndex, 0, target.Document.LineCount - 1);

		double offset =
			target.TextArea.TextView.GetVisualTopByDocumentLine(targetLineIndex + 1)
			+ (sourceView.VerticalOffset - sourceView.GetVisualTopByDocumentLine(firstLine.LineNumber));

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
