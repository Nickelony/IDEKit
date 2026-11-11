using Nickelony.CodeKit.Editor.Diff;
using Nickelony.Toolkit.TextDiff;
#if AVALONIAEDIT
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Highlighting;
using Brush = Avalonia.Media.IBrush;
#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Highlighting;
using Brush = System.Windows.Media.Brush;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.Diff;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Diff;

#endif

/// <summary>Merges two edits of one text in editors: the incoming and the current side above, the base on request, and the result below.</summary>
/// <remarks>
/// <para>
/// <see cref="Load(string, string, string)"/> merges the three texts with <see cref="ThreeWayMerger"/>. The result editor starts
/// with the merged text, and each conflict shows the conflict markers until it has a decision. The sides tint the lines and the words each changed
/// against the base like a <see cref="DiffPanel"/> does, and a gutter icon beside each conflict of a side takes that side for the result.
/// </para>
/// <para>
/// <see cref="Resolve(MergeSegment, MergeResolution)"/> settles a conflict
/// as one change of the result, so one undo step reopens it. The result editor is the source of truth: a manual edit that removes the conflict
/// markers makes the conflict <see cref="MergeConflictState.Edited"/>, an edit that restores a rendering the panel knows restores that state,
/// and <see cref="ResultText"/> holds exactly what the editor shows. Edits outside a conflict never settle anything.
/// </para>
/// <para>
/// The panel configures its editors only for the merge, so a host sets the syntax highlighting of all of them with <see cref="SyntaxHighlighting"/>
/// and the font and the other editor options with <see cref="ConfigureEditors"/>.
/// </para>
/// </remarks>
public sealed class MergePanel : Grid
{
	private const string AcceptIconData = "M 3,0 L 7,0 L 7,5 L 10,5 L 5,10 L 0,5 L 3,5 Z";

	private static readonly DiffOptions s_sideOptions = new() { MaxComputationTime = TimeSpan.FromSeconds(1) };

	private readonly TextEditor _baseEditor = new();
	private readonly TextEditor _currentEditor = new();
	private readonly TextEditor _incomingEditor = new();
	private readonly TextEditor _resultEditor = new();

	private readonly TextBlock _baseTitle = new() { Text = "Base" };
	private readonly TextBlock _currentTitle = new() { Text = "Current" };
	private readonly TextBlock _incomingTitle = new() { Text = "Incoming" };
	private readonly TextBlock _resultTitle = new() { Text = "Result" };

	private readonly ColumnDefinition _baseColumn = new() { Width = new GridLength(0.0) };
	private readonly Grid _basePane;
	private readonly GridSplitter _baseSplitter = new();

	private readonly MergeRegionRenderer _currentRegions;
	private readonly MergeRegionRenderer _incomingRegions;
	private readonly MergeRegionRenderer _resultRegions;

	private readonly DiffHighlightRenderer _currentWords;
	private readonly DiffHighlightRenderer _incomingWords;

	private readonly MergeConflictMargin _currentMargin;
	private readonly MergeConflictMargin _incomingMargin;

	private DiffTheme _theme = DiffTheme.Default;
	private MergeSession _session = new(ThreeWayMerger.Merge(string.Empty, string.Empty, string.Empty));

	private bool _isApplyingEdit;
	private bool _isLoading;

	/// <summary>Creates a panel that shows a merge of three empty texts.</summary>
	public MergePanel()
	{
		DiffEditorOperations.Configure(_baseEditor, isReadOnly: true);
		DiffEditorOperations.Configure(_currentEditor, isReadOnly: true);
		DiffEditorOperations.Configure(_incomingEditor, isReadOnly: true);
		DiffEditorOperations.Configure(_resultEditor, isReadOnly: false);

		_currentRegions = AttachRegions(_currentEditor);
		_incomingRegions = AttachRegions(_incomingEditor);
		_resultRegions = AttachRegions(_resultEditor);

		_currentWords = AttachWords(_currentEditor);
		_incomingWords = AttachWords(_incomingEditor);

		Geometry icon = Geometry.Parse(AcceptIconData);

		_currentMargin = new MergeConflictMargin(icon, index => Resolve(index, MergeResolution.AcceptCurrent));
		_incomingMargin = new MergeConflictMargin(icon, index => Resolve(index, MergeResolution.AcceptIncoming));

		_currentEditor.TextArea.LeftMargins.Add(_currentMargin);
		_incomingEditor.TextArea.LeftMargins.Add(_incomingMargin);

		var sides = new Grid();

		sides.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
		sides.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		sides.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
		sides.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
		sides.ColumnDefinitions.Add(_baseColumn);

		_basePane = CreatePane(_baseTitle, _baseEditor);

		Grid incomingPane = CreatePane(_incomingTitle, _incomingEditor);
		Grid currentPane = CreatePane(_currentTitle, _currentEditor);

		GridSplitter sideSplitter = CreateVerticalSplitter(_baseSplitter);

		GridSplitter incomingSplitter = CreateVerticalSplitter(new GridSplitter());

		SetColumn(incomingPane, 0);
		SetColumn(incomingSplitter, 1);
		SetColumn(currentPane, 2);
		SetColumn(sideSplitter, 3);
		SetColumn(_basePane, 4);

		sides.Children.Add(incomingPane);
		sides.Children.Add(incomingSplitter);
		sides.Children.Add(currentPane);
		sides.Children.Add(sideSplitter);
		sides.Children.Add(_basePane);

		RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.0, GridUnitType.Star) });
		RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
		RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.0, GridUnitType.Star) });

		var horizontalSplitter = new GridSplitter
		{
			Height = 5.0,
			HorizontalAlignment = HorizontalAlignment.Stretch,
			VerticalAlignment = VerticalAlignment.Stretch,
		};

		Grid resultPane = CreatePane(_resultTitle, _resultEditor);

		SetRow(sides, 0);
		SetRow(horizontalSplitter, 1);
		SetRow(resultPane, 2);

		Children.Add(sides);
		Children.Add(horizontalSplitter);
		Children.Add(resultPane);

		DiffEditorOperations.SetVisible(_baseSplitter, false);
		DiffEditorOperations.SetVisible(_basePane, false);

		_resultEditor.Document.Changed += HandleResultChanged;
		_resultEditor.Document.TextChanged += (_, _) => ResultTextChanged?.Invoke(this, EventArgs.Empty);

		ApplyTheme();
		Load(_session.Result);
	}

	/// <summary>Raised after the result text changed, whether by a load, by an action or by the user.</summary>
	public event EventHandler? ResultTextChanged;

	/// <summary>Raised after a merge was loaded, or after a conflict changed its state by an action, by an edit or by an undo.</summary>
	public event EventHandler<ResolutionChangedEventArgs>? ResolutionChanged;

	/// <summary>The read-only editor of the common ancestor, which is hidden until <see cref="ShowBase"/> is set.</summary>
	public TextEditor BaseEditor => _baseEditor;

	/// <summary>The read-only editor of the current side, which a text merge calls ours.</summary>
	public TextEditor CurrentEditor => _currentEditor;

	/// <summary>The read-only editor of the incoming side, which a text merge calls theirs.</summary>
	public TextEditor IncomingEditor => _incomingEditor;

	/// <summary>The editor of the result, which the user edits.</summary>
	public TextEditor ResultEditor => _resultEditor;

	/// <summary>The merge with the decisions taken so far.</summary>
	public MergeResult Result => _session.Result;

	/// <summary>The text of the result editor, with the conflict markers of every conflict that has no decision.</summary>
	public string ResultText => _resultEditor.Document.Text;

	/// <summary>The number of conflicts that have no decision.</summary>
	public int UnresolvedCount => _session.UnresolvedCount;

	/// <summary>Whether every conflict has a decision, so the result text holds none of the markers of this merge.</summary>
	public bool IsResolved => _session.IsResolved;

	/// <summary>The conflict that holds the caret of the result editor, or <see langword="null"/> when the caret is outside every conflict.</summary>
	public MergeSegment? ConflictAtCaret => FindConflict(_resultEditor.CaretOffset);

	/// <summary>Whether the base shows as a third editor beside the two sides. The default is <see langword="false"/>.</summary>
	public bool ShowBase
	{
		get => _baseColumn.Width.Value > 0.0;
		set
		{
			_baseColumn.Width = value ? new GridLength(1.0, GridUnitType.Star) : new GridLength(0.0);

			DiffEditorOperations.SetVisible(_baseSplitter, value);
			DiffEditorOperations.SetVisible(_basePane, value);
		}
	}

	/// <summary>The caption above the incoming editor. The default is "Incoming".</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public string IncomingTitle
	{
		get => _incomingTitle.Text ?? string.Empty;
		set => _incomingTitle.Text = value ?? throw new ArgumentNullException(nameof(value));
	}

	/// <summary>The caption above the current editor. The default is "Current".</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public string CurrentTitle
	{
		get => _currentTitle.Text ?? string.Empty;
		set => _currentTitle.Text = value ?? throw new ArgumentNullException(nameof(value));
	}

	/// <summary>The caption above the base editor. The default is "Base".</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public string BaseTitle
	{
		get => _baseTitle.Text ?? string.Empty;
		set => _baseTitle.Text = value ?? throw new ArgumentNullException(nameof(value));
	}

	/// <summary>The caption above the result editor. The default is "Result".</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public string ResultTitle
	{
		get => _resultTitle.Text ?? string.Empty;
		set => _resultTitle.Text = value ?? throw new ArgumentNullException(nameof(value));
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

	/// <summary>The syntax highlighting of the base, current, incoming and result editors.</summary>
	/// <remarks>
	/// Assigning it sets the highlighting of every editor of the panel. A highlighting that is not a definition, such as a TextMate session,
	/// is installed with <see cref="ConfigureEditors"/>.
	/// </remarks>
	public IHighlightingDefinition? SyntaxHighlighting
	{
		get => _resultEditor.SyntaxHighlighting;
		set
		{
			_baseEditor.SyntaxHighlighting = value;
			_currentEditor.SyntaxHighlighting = value;
			_incomingEditor.SyntaxHighlighting = value;
			_resultEditor.SyntaxHighlighting = value;
		}
	}

	/// <summary>Runs an action once for each of the base, current, incoming and result editors.</summary>
	/// <param name="configure">Sets the font, the options or the highlighting of the editor it receives.</param>
	/// <exception cref="ArgumentNullException"><paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The documents of the editors stay the same for the life of the panel, so a highlighting that binds to a document survives a load.
	/// </remarks>
	public void ConfigureEditors(Action<TextEditor> configure)
	{
		ArgumentNullException.ThrowIfNull(configure);

		configure(_baseEditor);
		configure(_currentEditor);
		configure(_incomingEditor);
		configure(_resultEditor);
	}

	/// <summary>Merges two edits of a base text and shows the merge, with every conflict undecided.</summary>
	/// <param name="baseText">The common ancestor.</param>
	/// <param name="currentText">The text of the current side, which a text merge calls ours.</param>
	/// <param name="incomingText">The text of the incoming side, which a text merge calls theirs.</param>
	/// <exception cref="ArgumentNullException">A text is <see langword="null"/>.</exception>
	/// <remarks>
	/// Loading clears the undo history of every editor and raises <see cref="ResolutionChanged"/>.
	/// </remarks>
	public void Load(string baseText, string currentText, string incomingText) =>
		Load(ThreeWayMerger.Merge(baseText, currentText, incomingText));

	/// <summary>Shows a merge, with the decisions it already holds applied to the result text.</summary>
	/// <param name="result">The merge, such as one a host settled with <see cref="MergeResult.DecideAll"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="result"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Loading clears the undo history of every editor and raises <see cref="ResolutionChanged"/>.
	/// </remarks>
	public void Load(MergeResult result)
	{
		ArgumentNullException.ThrowIfNull(result);

		_session = new MergeSession(result);
		_isLoading = true;

		try
		{
			DiffEditorOperations.ReplaceText(_baseEditor, _session.GetSideText(MergeSide.Base));
			DiffEditorOperations.ReplaceText(_currentEditor, _session.GetSideText(MergeSide.Current));
			DiffEditorOperations.ReplaceText(_incomingEditor, _session.GetSideText(MergeSide.Incoming));
			DiffEditorOperations.ReplaceText(_resultEditor, _session.InitialText);
		}
		finally
		{
			_isLoading = false;
		}

		string baseText = _session.GetSideText(MergeSide.Base);

		_currentWords.Highlights = DiffHighlightMap.ForModified(LineDiffer.Compare(baseText, _session.GetSideText(MergeSide.Current), s_sideOptions));
		_incomingWords.Highlights = DiffHighlightMap.ForModified(LineDiffer.Compare(baseText, _session.GetSideText(MergeSide.Incoming), s_sideOptions));

		_currentMargin.SetConflicts(CreateConflicts(MergeSide.Current));
		_incomingMargin.SetConflicts(CreateConflicts(MergeSide.Incoming));

		RefreshRegions();
		RaiseResolutionChanged();
	}

	/// <summary>Returns how a conflict stands.</summary>
	/// <param name="conflict">A conflict of <see cref="Result"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="conflict"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="conflict"/> belongs to another merge or is no conflict.</exception>
	public MergeConflictState GetState(MergeSegment conflict)
	{
		ArgumentNullException.ThrowIfNull(conflict);
		return _session.GetState(GetConflictIndex(conflict));
	}

	/// <summary>Writes the lines of a resolution into the result for a conflict.</summary>
	/// <param name="conflict">A conflict of <see cref="Result"/>.</param>
	/// <param name="resolution">The lines to write.</param>
	/// <exception cref="ArgumentNullException"><paramref name="conflict"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="conflict"/> belongs to another merge or is no conflict.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="resolution"/> is not a defined value.</exception>
	/// <remarks>
	/// A conflict that already has a decision, or that the user edited, takes the new lines. The change is one undo step of the result editor.
	/// </remarks>
	public void Resolve(MergeSegment conflict, MergeResolution resolution)
	{
		ArgumentNullException.ThrowIfNull(conflict);
		Resolve(GetConflictIndex(conflict), resolution);
	}

	/// <summary>Writes the lines of a resolution into the result for the conflict that holds the caret of the result editor.</summary>
	/// <param name="resolution">The lines to write.</param>
	/// <returns><see langword="true"/> when the caret is in a conflict; otherwise, <see langword="false"/> and nothing changes.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="resolution"/> is not a defined value.</exception>
	public bool ResolveAtCaret(MergeResolution resolution)
	{
		int index = _session.FindConflictAt(_resultEditor.CaretOffset);

		if (index < 0)
			return false;

		Resolve(index, resolution);
		return true;
	}

	/// <summary>Moves the caret to the next conflict that has no decision, and shows the same conflict in the other editors.</summary>
	/// <returns><see langword="true"/> when a conflict has no decision; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// The search starts after the caret line of the result and continues from the top of the text, so it finds a conflict while any is left.
	/// </remarks>
	public bool GoToNextConflict() => GoTo(_session.FindNextUnresolved(_resultEditor.CaretOffset));

	/// <summary>Moves the caret to the previous conflict that has no decision, and shows the same conflict in the other editors.</summary>
	/// <returns><see langword="true"/> when a conflict has no decision; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// The search starts before the caret line of the result and continues from the bottom of the text, so it finds a conflict while any is left.
	/// </remarks>
	public bool GoToPreviousConflict() => GoTo(_session.FindPreviousUnresolved(_resultEditor.CaretOffset));

	private static MergeRegionRenderer AttachRegions(TextEditor editor)
	{
		var renderer = new MergeRegionRenderer(editor.TextArea.TextView);
		editor.TextArea.TextView.BackgroundRenderers.Add(renderer);

		return renderer;
	}

	private static DiffHighlightRenderer AttachWords(TextEditor editor)
	{
		var renderer = new DiffHighlightRenderer(editor.TextArea.TextView);
		editor.TextArea.TextView.BackgroundRenderers.Add(renderer);

		return renderer;
	}

	private static Grid CreatePane(TextBlock title, TextEditor editor)
	{
		var pane = new Grid();

		pane.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
		pane.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.0, GridUnitType.Star) });

		title.Margin = new Thickness(left: 6.0, top: 2.0, right: 6.0, bottom: 2.0);

		SetRow(title, 0);
		SetRow(editor, 1);

		pane.Children.Add(title);
		pane.Children.Add(editor);

		return pane;
	}

	private static GridSplitter CreateVerticalSplitter(GridSplitter splitter)
	{
		splitter.Width = 5.0;
		splitter.HorizontalAlignment = HorizontalAlignment.Stretch;
		splitter.VerticalAlignment = VerticalAlignment.Stretch;

		return splitter;
	}

	private int GetConflictIndex(MergeSegment conflict)
	{
		IReadOnlyList<MergeSegment> segments = _session.Result.Segments;

		if (conflict.Index < 0 || conflict.Index >= segments.Count || !segments[conflict.Index].IsConflict || segments[conflict.Index] != conflict)
			throw new ArgumentException("The segment is no conflict of the merge that the panel shows.", nameof(conflict));

		return conflict.Index;
	}

	private MergeSegment? FindConflict(int offset)
	{
		int index = _session.FindConflictAt(offset);
		return index < 0 ? null : _session.Result.Segments[index];
	}

	private void Resolve(int segmentIndex, MergeResolution resolution)
	{
		DiffEdit edit = _session.Resolve(segmentIndex, resolution);

		_isApplyingEdit = true;

		try
		{
			_resultEditor.Document.Replace(edit.Start, edit.Length, edit.NewText);
		}
		finally
		{
			_isApplyingEdit = false;
		}

		RefreshRegions();
		RaiseResolutionChanged();
	}

	private void HandleResultChanged(object? sender, DocumentChangeEventArgs e)
	{
		if (_isApplyingEdit || _isLoading)
			return;

		TextDocument document = _resultEditor.Document;
		bool changed = _session.ApplyChange(offset: e.Offset, removedLength: e.RemovalLength, insertedLength: e.InsertionLength, readText: range => document.GetText(range.Offset, range.Length));

		RefreshRegions();

		if (changed)
			RaiseResolutionChanged();
	}

	private bool GoTo(int segmentIndex)
	{
		if (segmentIndex < 0)
			return false;

		_resultEditor.CaretOffset = _session.GetResultRange(segmentIndex).Offset;
		_resultEditor.ScrollToLine(_resultEditor.TextArea.Caret.Line);

		ShowConflictIn(_currentEditor, segmentIndex, MergeSide.Current);
		ShowConflictIn(_incomingEditor, segmentIndex, MergeSide.Incoming);
		ShowConflictIn(_baseEditor, segmentIndex, MergeSide.Base);

		return true;
	}

	private void ShowConflictIn(TextEditor editor, int segmentIndex, MergeSide side)
	{
		int offset = Math.Min(_session.GetSideRange(segmentIndex, side).Offset, editor.Document.TextLength);
		editor.ScrollToLine(editor.Document.GetLineByOffset(offset).LineNumber);
	}

	private IReadOnlyList<(int SegmentIndex, int Offset)> CreateConflicts(MergeSide side) =>
		[.. _session.Result.Conflicts.Select(conflict => (conflict.Index, _session.GetSideRange(conflict.Index, side).Offset))];

	private Brush GetBrush(MergeConflictState state) => state == MergeConflictState.Unresolved ? _theme.ConflictLineBrush : _theme.ResolvedLineBrush;

	private void RefreshRegions()
	{
		IReadOnlyList<MergeRegion> regions = _session.GetConflictRegions();

		_resultRegions.Regions = [.. regions.Select(region => (region.Range, GetBrush(region.State)))];

		_currentRegions.Regions = [.. regions.Select(region => (_session.GetSideRange(region.SegmentIndex, MergeSide.Current), GetBrush(region.State)))];
		_incomingRegions.Regions = [.. regions.Select(region => (_session.GetSideRange(region.SegmentIndex, MergeSide.Incoming), GetBrush(region.State)))];
	}

	private void ApplyTheme()
	{
		_currentWords.Theme = _theme;
		_incomingWords.Theme = _theme;

		_currentMargin.IconBrush = _theme.ActionIconBrush;
		_incomingMargin.IconBrush = _theme.ActionIconBrush;

		RefreshRegions();
	}

	private void RaiseResolutionChanged() => ResolutionChanged?.Invoke(this, new ResolutionChangedEventArgs(_session.Result));
}
