using Nickelony.CodeKit.Editor.Diff;
using Nickelony.Toolkit.TextDiff;
#if AVALONIA
using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Highlighting;

namespace Nickelony.CodeKit.Editor.Avalonia.Diff;

#else
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Highlighting;

namespace Nickelony.CodeKit.Editor.Wpf.Diff;

#endif // AVALONIA

/// <summary>
/// Merges two edits of one text in editors: the incoming and the current side above, the base on request,
/// and the result below.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// <see cref="SetMerge(string, string, string)"/> merges the three texts with <see cref="ThreeWayMerger"/>.
/// The result editor starts with the merged text, and each conflict shows the conflict markers until it has a decision.
/// </description>
/// </item>
/// <item>
/// <description>
/// The sides tint the lines and the words that each changed against the base,
/// as a <see cref="DiffPanel"/> does. A gutter icon beside each conflict of a side takes that side for the result.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="Resolve(MergeSegment, MergeResolution)"/> settles a conflict as one change of the result, so one undo
/// step reopens it.
/// </description>
/// </item>
/// <item>
/// <description>
/// The result editor is the source of truth. A manual edit that removes the conflict markers
/// makes the conflict <see cref="MergeConflictState.Edited"/>, and an edit that restores a rendering the panel knows
/// restores that state. <see cref="ResultText"/> holds exactly what the editor shows, and edits outside a conflict
/// never settle anything.
/// </description>
/// </item>
/// <item>
/// <description>
/// The panel configures its editors only for the merge, so a host sets the syntax
/// highlighting of all of them with <see cref="SyntaxHighlighting"/> and the font and the other editor options
/// with <see cref="ConfigureEditors"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// The panel is a lookless control and creates its four editors itself, so a test or a host configures
/// them without a template. A template that lacks a part shows no editor there.
/// </description>
/// </item>
/// <item>
/// <description>
/// The default template
/// shows each editor in a content presenter named <c>PART_IncomingEditorHost</c>, <c>PART_CurrentEditorHost</c>,
/// <c>PART_BaseEditorHost</c> and <c>PART_ResultEditorHost</c>.
/// </description>
/// </item>
/// <item>
/// <description>
/// The grid that holds the sides is <c>PART_Sides</c>. Its fifth column holds the base, which the panel widens
/// while <see cref="ShowBase"/> is set.
/// </description>
/// </item>
/// <item>
/// <description>
/// The captions are properties that the template binds. The state is <see cref="ShowBase"/>: a WPF template
/// triggers on it, and an Avalonia theme selects <c>:show-base</c>.
/// </description>
/// </item>
/// <item>
/// <description>
/// The look is a key of <see cref="EditorResourceKeys"/> that starts with <c>MergePanel</c>, or a standard property
/// of the control.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed partial class MergePanel
{
	internal const string IncomingEditorHostPartName = "PART_IncomingEditorHost";
	internal const string CurrentEditorHostPartName = "PART_CurrentEditorHost";
	internal const string BaseEditorHostPartName = "PART_BaseEditorHost";
	internal const string ResultEditorHostPartName = "PART_ResultEditorHost";
	internal const string SidesPartName = "PART_Sides";

	/// <summary>The index of the column of the base editor in the grid of <c>PART_Sides</c>.</summary>
	internal const int BaseColumnIndex = 4;

	private const string AcceptIconData = "M 3,0 L 7,0 L 7,5 L 10,5 L 5,10 L 0,5 L 3,5 Z";

	private static readonly DiffOptions s_sideOptions = new() { MaxComputationTime = TimeSpan.FromSeconds(1) };
	private static readonly MergeOptions s_mergeOptions = new() { MaxComputationTime = TimeSpan.FromSeconds(1) };

	private readonly MergeRegionRenderer _currentRegions;
	private readonly MergeRegionRenderer _incomingRegions;
	private readonly MergeRegionRenderer _resultRegions;

	private readonly DiffHighlightRenderer _currentWords;
	private readonly DiffHighlightRenderer _incomingWords;

	private readonly MergeConflictMargin _currentMargin;
	private readonly MergeConflictMargin _incomingMargin;

	private ContentPresenter? _incomingHost;
	private ContentPresenter? _currentHost;
	private ContentPresenter? _baseHost;
	private ContentPresenter? _resultHost;

	private MergeSession _session = new(ThreeWayMerger.Merge(string.Empty, string.Empty, string.Empty));

	private bool _isApplyingEdit;
	private bool _isReplacingText;

	/// <summary>Creates a panel that shows a merge of three empty texts.</summary>
	public MergePanel()
	{
		DiffEditorOperations.Configure(BaseEditor, isReadOnly: true);
		DiffEditorOperations.Configure(CurrentEditor, isReadOnly: true);
		DiffEditorOperations.Configure(IncomingEditor, isReadOnly: true);
		DiffEditorOperations.Configure(ResultEditor, isReadOnly: false);

		_currentRegions = AttachRegions(CurrentEditor);
		_incomingRegions = AttachRegions(IncomingEditor);
		_resultRegions = AttachRegions(ResultEditor);

		_currentWords = AttachWords(CurrentEditor);
		_incomingWords = AttachWords(IncomingEditor);

		var icon = Geometry.Parse(AcceptIconData);

		_currentMargin = new MergeConflictMargin(icon, index => Resolve(index, MergeResolution.AcceptCurrent));
		_incomingMargin = new MergeConflictMargin(icon, index => Resolve(index, MergeResolution.AcceptIncoming));

		CurrentEditor.TextArea.LeftMargins.Add(_currentMargin);
		IncomingEditor.TextArea.LeftMargins.Add(_incomingMargin);

		HandleLabelsChanged();

		ResultEditor.Document.Changed += HandleResultChanged;
		ResultEditor.Document.TextChanged += (_, _) => ResultTextChanged?.Invoke(this, EventArgs.Empty);

		SetMerge(_session.Result);
	}

	/// <summary>
	/// Raised after the result text changed, whether by setting a merge, by an action or by the user.
	/// </summary>
	public event EventHandler? ResultTextChanged;

	/// <summary>
	/// Raised after a merge was set, or after a conflict changed its state by an action, by an edit or by an undo.
	/// </summary>
	public event EventHandler<ResolutionChangedEventArgs>? ResolutionChanged;

	/// <summary>
	/// The read-only editor of the common ancestor, which is hidden until <see cref="ShowBase"/> is set.
	/// </summary>
	public TextEditor BaseEditor { get; } = new();

	/// <summary>The read-only editor of the current side, which a text merge calls ours.</summary>
	public TextEditor CurrentEditor { get; } = new();

	/// <summary>The read-only editor of the incoming side, which a text merge calls theirs.</summary>
	public TextEditor IncomingEditor { get; } = new();

	/// <summary>The editor of the result, which the user edits.</summary>
	public TextEditor ResultEditor { get; } = new();

	/// <summary>The merge with the decisions taken so far.</summary>
	public MergeResult Result => _session.Result;

	/// <summary>
	/// The text of the result editor, with the conflict markers of every conflict that has no decision.
	/// </summary>
	public string ResultText => ResultEditor.Document.Text;

	/// <summary>The number of conflicts that have no decision.</summary>
	public int UnresolvedCount => _session.UnresolvedCount;

	/// <summary>
	/// Whether every conflict has a decision, so the result text holds none of the markers of this merge.
	/// </summary>
	public bool IsResolved => _session.IsResolved;

	/// <summary>
	/// The conflict that holds the caret of the result editor, or <see langword="null"/> when the caret
	/// is outside every conflict.
	/// </summary>
	public MergeSegment? ConflictAtCaret => FindConflict(ResultEditor.CaretOffset);

	/// <summary>
	/// The number of times the template was applied, which stays at one while the panel sets merges
	/// and resolves conflicts.
	/// </summary>
	internal int TemplateApplyCount { get; private set; }

	/// <summary>
	/// The part that shows <see cref="IncomingEditor"/>, or <see langword="null"/> while the template lacks it.
	/// </summary>
	internal ContentPresenter? IncomingHostPart => _incomingHost;

	/// <summary>
	/// The part that shows <see cref="CurrentEditor"/>, or <see langword="null"/> while the template lacks it.
	/// </summary>
	internal ContentPresenter? CurrentHostPart => _currentHost;

	/// <summary>
	/// The part that shows <see cref="BaseEditor"/>, or <see langword="null"/> while the template lacks it.
	/// </summary>
	internal ContentPresenter? BaseHostPart => _baseHost;

	/// <summary>
	/// The part that shows <see cref="ResultEditor"/>, or <see langword="null"/> while the template lacks it.
	/// </summary>
	internal ContentPresenter? ResultHostPart => _resultHost;

	/// <summary>
	/// The grid that holds the sides above the result, or <see langword="null"/> while the template lacks it.
	/// </summary>
	internal Grid? SidesPart { get; private set; }

	/// <summary>The syntax highlighting of the base, current, incoming and result editors.</summary>
	/// <remarks>
	/// Assigning it sets the highlighting of every editor of the panel. A highlighting that is not a definition,
	/// such as a TextMate session, is installed with <see cref="ConfigureEditors"/>.
	/// </remarks>
	public IHighlightingDefinition? SyntaxHighlighting
	{
		get => ResultEditor.SyntaxHighlighting;
		set
		{
			BaseEditor.SyntaxHighlighting = value;
			CurrentEditor.SyntaxHighlighting = value;
			IncomingEditor.SyntaxHighlighting = value;
			ResultEditor.SyntaxHighlighting = value;
		}
	}

	/// <summary>Runs an action once for each of the base, current, incoming and result editors.</summary>
	/// <param name="configure">Sets the font, the options or the highlighting of the editor it receives.</param>
	/// <exception cref="ArgumentNullException"><paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The documents of the editors stay the same for the life of the panel, so a highlighting that binds to a document
	/// survives setting a merge.
	/// </remarks>
	public void ConfigureEditors(Action<TextEditor> configure)
	{
		ArgumentNullException.ThrowIfNull(configure);

		configure(BaseEditor);
		configure(CurrentEditor);
		configure(IncomingEditor);
		configure(ResultEditor);
	}

	/// <summary>Merges two edits of a base text and shows the merge, with every conflict undecided.</summary>
	/// <param name="baseText">The common ancestor.</param>
	/// <param name="currentText">The text of the current side, which a text merge calls ours.</param>
	/// <param name="incomingText">The text of the incoming side, which a text merge calls theirs.</param>
	/// <exception cref="ArgumentNullException">A text is <see langword="null"/>.</exception>
	/// <remarks>
	/// Setting a merge clears the undo history of every editor and raises <see cref="ResolutionChanged"/>.
	/// The diff of each side against the base may run for one second, so a text too large for the budget shows
	/// larger conflicts, and <see cref="MergeResult.HitTimeout"/> of <see cref="Result"/> says so.
	/// </remarks>
	public void SetMerge(string baseText, string currentText, string incomingText)
		=> SetMerge(ThreeWayMerger.Merge(baseText, currentText, incomingText, s_mergeOptions));

	/// <summary>Shows a merge, with the decisions it already holds applied to the result text.</summary>
	/// <param name="result">The merge, such as one a host settled with <see cref="MergeResult.DecideAll"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="result"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Setting a merge clears the undo history of every editor and raises <see cref="ResolutionChanged"/>.
	/// </remarks>
	public void SetMerge(MergeResult result)
	{
		ArgumentNullException.ThrowIfNull(result);

		_session = new MergeSession(result);
		_isReplacingText = true;

		try
		{
			DiffEditorOperations.ReplaceText(BaseEditor, _session.GetSideText(MergeSide.Base));
			DiffEditorOperations.ReplaceText(CurrentEditor, _session.GetSideText(MergeSide.Current));
			DiffEditorOperations.ReplaceText(IncomingEditor, _session.GetSideText(MergeSide.Incoming));
			DiffEditorOperations.ReplaceText(ResultEditor, _session.InitialText);
		}
		finally
		{
			_isReplacingText = false;
		}

		string baseText = _session.GetSideText(MergeSide.Base);

		_currentWords.Highlights = DiffHighlightMap.ForModified(LineDiffer.Compare(baseText, _session.GetSideText(MergeSide.Current), s_sideOptions));

		_incomingWords.Highlights = DiffHighlightMap.ForModified(
			LineDiffer.Compare(baseText, _session.GetSideText(MergeSide.Incoming), s_sideOptions)
		);

		_currentMargin.SetConflicts(CreateConflicts(MergeSide.Current));
		_incomingMargin.SetConflicts(CreateConflicts(MergeSide.Incoming));

		RefreshRegions();
		RaiseResolutionChanged();
	}

	/// <summary>Returns how a conflict stands.</summary>
	/// <param name="conflict">A conflict of <see cref="Result"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="conflict"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="conflict"/> belongs to another merge or is no conflict.
	/// </exception>
	public MergeConflictState GetState(MergeSegment conflict)
	{
		ArgumentNullException.ThrowIfNull(conflict);
		return _session.GetState(GetConflictIndex(conflict));
	}

	/// <summary>Writes the lines of a resolution into the result for a conflict.</summary>
	/// <param name="conflict">A conflict of <see cref="Result"/>.</param>
	/// <param name="resolution">The lines to write.</param>
	/// <exception cref="ArgumentNullException"><paramref name="conflict"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="conflict"/> belongs to another merge or is no conflict.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="resolution"/> is not a defined value.</exception>
	/// <remarks>
	/// A conflict that already has a decision, or that the user edited, takes the new lines. The change is one undo
	/// step of the result editor.
	/// </remarks>
	public void Resolve(MergeSegment conflict, MergeResolution resolution)
	{
		ArgumentNullException.ThrowIfNull(conflict);
		Resolve(GetConflictIndex(conflict), resolution);
	}

	/// <summary>
	/// Writes the lines of a resolution into the result for the conflict that holds the caret of the result editor.
	/// </summary>
	/// <param name="resolution">The lines to write.</param>
	/// <returns>
	/// <see langword="true"/> when the caret is in a conflict; otherwise, <see langword="false"/> and nothing changes.
	/// </returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="resolution"/> is not a defined value.</exception>
	public bool ResolveAtCaret(MergeResolution resolution)
	{
		int index = _session.FindConflictAt(ResultEditor.CaretOffset);

		if (index < 0)
			return false;

		Resolve(index, resolution);
		return true;
	}

	/// <summary>
	/// Moves the caret to the next conflict that has no decision, and shows the same conflict in the other editors.
	/// </summary>
	/// <returns><see langword="true"/> when a conflict has no decision; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// The search starts after the caret line of the result and continues from the top of the text, so it finds
	/// a conflict while any is left.
	/// </remarks>
	public bool GoToNextConflict() => GoTo(_session.FindNextUnresolved(ResultEditor.CaretOffset));

	/// <summary>
	/// Moves the caret to the previous conflict that has no decision, and shows the same conflict in the other editors.
	/// </summary>
	/// <returns><see langword="true"/> when a conflict has no decision; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// The search starts before the caret line of the result and continues from the bottom of the text, so it finds
	/// a conflict while any is left.
	/// </remarks>
	public bool GoToPreviousConflict() => GoTo(_session.FindPreviousUnresolved(ResultEditor.CaretOffset));

	// An editor has one parent, so the host of an earlier template lets it go before the host of the new template takes it.
	private static void Host(ref ContentPresenter? current, ContentPresenter? next, TextEditor editor)
	{
		if (current is not null)
			current.Content = null;

		current = next;

		if (next is not null)
			next.Content = editor;
	}

	// The gutters are built inside the panel, so the panel gives them the names of its labels.
	private void HandleLabelsChanged()
	{
		AutomationProperties.SetName(_currentMargin, Labels.CurrentMarginName);
		AutomationProperties.SetName(_incomingMargin, Labels.IncomingMarginName);
	}

	private void CountTemplate() => TemplateApplyCount++;

	private void AttachParts(
		ContentPresenter? incomingHost,
		ContentPresenter? currentHost,
		ContentPresenter? baseHost,
		ContentPresenter? resultHost,
		Grid? sides
	)
	{
		Host(ref _incomingHost, incomingHost, IncomingEditor);
		Host(ref _currentHost, currentHost, CurrentEditor);
		Host(ref _baseHost, baseHost, BaseEditor);
		Host(ref _resultHost, resultHost, ResultEditor);

		SidesPart = sides;

		UpdateBaseColumn();
	}

	// The base takes an equal share of the width beside the two sides while it shows, and none while it does not.
	private void UpdateBaseColumn()
	{
		if (SidesPart is { } sides && sides.ColumnDefinitions.Count > BaseColumnIndex)
			sides.ColumnDefinitions[BaseColumnIndex].Width = ShowBase ? new GridLength(1.0, GridUnitType.Star) : new GridLength(0.0);
	}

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
			ResultEditor.Document.Replace(edit.Start, edit.Length, edit.NewText);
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
		if (_isApplyingEdit || _isReplacingText)
			return;

		TextDocument document = ResultEditor.Document;

		bool changed = _session.HandleTextChanged(
			offset: e.Offset,
			removedLength: e.RemovalLength,
			insertedLength: e.InsertionLength,
			readText: range => document.GetText(range.Offset, range.Length)
		);

		RefreshRegions();

		if (changed)
			RaiseResolutionChanged();
	}

	private bool GoTo(int segmentIndex)
	{
		if (segmentIndex < 0)
			return false;

		ResultEditor.CaretOffset = _session.GetResultRange(segmentIndex).Offset;
		ResultEditor.ScrollToLine(ResultEditor.TextArea.Caret.Line);

		ShowConflictIn(CurrentEditor, segmentIndex, MergeSide.Current);
		ShowConflictIn(IncomingEditor, segmentIndex, MergeSide.Incoming);
		ShowConflictIn(BaseEditor, segmentIndex, MergeSide.Base);

		return true;
	}

	private void ShowConflictIn(TextEditor editor, int segmentIndex, MergeSide side)
	{
		int offset = Math.Min(_session.GetSideRange(segmentIndex, side).Offset, editor.Document.TextLength);
		editor.ScrollToLine(editor.Document.GetLineByOffset(offset).LineNumber);
	}

	private IReadOnlyList<(int SegmentIndex, int Offset)> CreateConflicts(MergeSide side) =>
		[.. _session.Result.Conflicts.Select(conflict => (conflict.Index, _session.GetSideRange(conflict.Index, side).Offset))];

	private void RefreshRegions()
	{
		IReadOnlyList<MergeRegion> regions = _session.GetConflictRegions();

		_resultRegions.Regions = [.. regions.Select(region => (region.Range, region.State))];

		_currentRegions.Regions = [.. regions.Select(region => (_session.GetSideRange(region.SegmentIndex, MergeSide.Current), region.State))];
		_incomingRegions.Regions = [.. regions.Select(region => (_session.GetSideRange(region.SegmentIndex, MergeSide.Incoming), region.State))];
	}

	private void RaiseResolutionChanged() => ResolutionChanged?.Invoke(this, new ResolutionChangedEventArgs(_session.Result));
}
