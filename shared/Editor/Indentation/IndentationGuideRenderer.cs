using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Editor.Indentation;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia;
using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using AvaloniaEdit.Utils;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Themes;
using Brush = Avalonia.Media.IBrush;
using Pen = Avalonia.Media.IPen;

namespace Nickelony.CodeKit.Editor.Avalonia.Indentation;

#else
using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using ICSharpCode.AvalonEdit.Utils;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.CodeKit.Editor.Wpf.Themes;
using Brush = System.Windows.Media.Brush;
using Pen = System.Windows.Media.Pen;

namespace Nickelony.CodeKit.Editor.Wpf.Indentation;

#endif // AVALONIA

/// <summary>Renders a vertical guide at each indentation level of the visible lines in a text view.</summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A guide sits at every level that the leading whitespace of a line reaches, counted in the columns
/// of the editor's indentation size, so a tab advances to the next level. The guides end before the line's own text,
/// and a wrapped visual line keeps them on every row.
/// </description>
/// </item>
/// <item>
/// <description>
/// A whitespace-only line takes its guides from the nearest content lines,
/// by the rule of <see cref="IndentationOperations.CountBlankLineGuides"/>. The search covers a bounded
/// number of lines, so a line in a long run of blank lines can draw no guides.
/// </description>
/// </item>
/// <item>
/// <description>
/// A renderer made with a text area also marks the guide of the caret's
/// scope with <see cref="ActivePen"/>: the block that the caret line opens, or else the block it sits in, by the rule
/// of <see cref="IndentationOperations.GetActiveGuideLevel"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// The mark spans the lines around the caret that stay deeper than that guide. The renderer redraws the view
/// when the caret changes line, and disposing the renderer stops that.
/// </description>
/// </item>
/// <item>
/// <description>The renderer is single-threaded, so call its members from the thread that owns the view.</description>
/// </item>
/// <item>
/// <description>
/// The pens are the keys <see cref="EditorResourceKeys.IndentationGuideRendererBrush"/>
/// and <see cref="EditorResourceKeys.IndentationGuideRendererThickness"/> for a guide, and the keys that end
/// in <c>Active</c> for the guide of the caret's scope. The text view resolves them, so a switch of the theme variant
/// repaints the view. A pen that the host assigns outranks its keys.
/// </description>
/// </item>
/// <item>
/// <description>
/// The renderer adds itself to the background renderers of the text view in its constructor and removes itself in
/// <see cref="Dispose"/>, as <c>BracketPairColorizer</c> and <c>CharacterMarkRenderer</c> attach and detach
/// theirs, so a host that adds it again draws the guides twice. A renderer without a <c>Dispose</c>, such as
/// <c>DiagnosticsRenderer</c>, is added by its host or factory.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class IndentationGuideRenderer : IBackgroundRenderer, IDisposable
{
	/// <summary>
	/// The number of document lines that a whitespace-only line searches in each direction for a content line.
	/// </summary>
	/// <remarks>
	/// The bound keeps the work of one draw pass small, so a long run of blank lines can leave its middle lines
	/// without guides.
	/// </remarks>
	private const int MaxNeighborScanLines = 64;

	/// <summary>
	/// The number of document lines that the search for the extent of the active guide reads on each side
	/// of the caret line.
	/// </summary>
	/// <remarks>
	/// The bound keeps the work for one caret line small, so a block that reaches further than the bound from the caret
	/// to the edge of the view shows no mark on that side.
	/// </remarks>
	private const int MaxActiveScanLines = 20000;

	private const double FallbackThickness = 1.0;

	private static readonly Brush s_fallbackBrush = new ArgbColor(A: 0x70, R: 0x80, G: 0x80, B: 0x80).ToBrush();
	private static readonly Brush s_fallbackActiveBrush = new ArgbColor(A: 0xC0, R: 0x80, G: 0x80, B: 0x80).ToBrush();

	private readonly TextArea? _textArea;
	private readonly TextView _textView;

	private readonly ThemePenSource _penSource;
	private readonly ThemePenSource _activePenSource;

	// A pen that the host assigned, which outranks the pen of the keys.
	private Pen? _pen;
	private Pen? _activePen;

	private ActiveScope? _scope;
	private int _markedCaretLineNumber;
	private bool _isDisposed;

	/// <summary>Creates a renderer that draws the guides alone, and adds it to the background renderers of the text view.</summary>
	/// <param name="textView">
	/// The text view whose resources give the guides their pens, and whose layer the renderer redraws when they change.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="textView"/> is <see langword="null"/>.</exception>
	public IndentationGuideRenderer(TextView textView)
	{
		ArgumentNullException.ThrowIfNull(textView);

		_textView = textView;

		_penSource = new ThemePenSource(
			owner: textView,
			brushKey: EditorResourceKeys.IndentationGuideRendererBrush,
			fallbackBrush: s_fallbackBrush,
			thicknessKey: EditorResourceKeys.IndentationGuideRendererThickness,
			FallbackThickness
		);

		_activePenSource = new ThemePenSource(
			owner: textView,
			brushKey: EditorResourceKeys.IndentationGuideRendererBrushActive,
			fallbackBrush: s_fallbackActiveBrush,
			thicknessKey: EditorResourceKeys.IndentationGuideRendererThicknessActive,
			FallbackThickness
		);

		_penSource.Changed += (_, _) => _textView.InvalidateLayer(Layer);
		_activePenSource.Changed += (_, _) => _textView.InvalidateLayer(Layer);

		_textView.BackgroundRenderers.Add(this);
	}

	/// <summary>
	/// Creates a renderer that also marks the guide of the caret's scope, and adds it to the background renderers of the
	/// text view of the text area.
	/// </summary>
	/// <param name="textArea">
	/// The text area whose caret decides the scope, and whose text view the renderer redraws.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="textArea"/> is <see langword="null"/>.</exception>
	public IndentationGuideRenderer(TextArea textArea)
		: this(textArea?.TextView ?? throw new ArgumentNullException(nameof(textArea)))
	{
		_textArea = textArea;
		_markedCaretLineNumber = textArea.Caret.Line;

		textArea.Caret.PositionChanged += HandleCaretPositionChanged;
	}

	/// <summary>The pen that draws the guides.</summary>
	/// <remarks>
	/// The getter returns
	/// the pen the host assigned, or a pen of the keys <see cref="EditorResourceKeys.IndentationGuideRendererBrush"/>
	/// and <see cref="EditorResourceKeys.IndentationGuideRendererThickness"/>.
	/// Assigning <see langword="null"/> returns to the keys, and an assignment redraws the layer of the renderer.
	/// </remarks>
	[AllowNull]
	public Pen Pen
	{
		get => _pen ?? _penSource.Value;
		set
		{
			_pen = value;
			_textView.InvalidateLayer(Layer);
		}
	}

	/// <summary>
	/// The pen that draws the guide of the caret's scope, which a renderer made without a text area never marks.
	/// </summary>
	/// <remarks>
	/// The getter returns the pen
	/// the host assigned, or a pen of the keys <see cref="EditorResourceKeys.IndentationGuideRendererBrushActive"/>
	/// and <see cref="EditorResourceKeys.IndentationGuideRendererThicknessActive"/>.
	/// Assigning <see langword="null"/> returns to the keys, and an assignment redraws the layer of the renderer.
	/// </remarks>
	[AllowNull]
	public Pen ActivePen
	{
		get => _activePen ?? _activePenSource.Value;
		set
		{
			_activePen = value;
			_textView.InvalidateLayer(Layer);
		}
	}

	/// <summary>The layer the renderer draws in.</summary>
	/// <remarks>
	/// The guides draw in <see cref="KnownLayer.Background"/>, so the text and the selection cover them.
	/// </remarks>
	public KnownLayer Layer => KnownLayer.Background;

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textView"/> or <paramref name="drawingContext"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A view that has not laid out its visual lines, or has no document, draws nothing.
	/// </remarks>
	public void Draw(TextView textView, DrawingContext drawingContext)
	{
		ArgumentNullException.ThrowIfNull(textView);
		ArgumentNullException.ThrowIfNull(drawingContext);

		if (!textView.VisualLinesValid || textView.Document is not { } document)
			return;

		ReadOnlyCollection<VisualLine> visualLines = textView.VisualLines;
		double columnWidth = textView.WideSpaceWidth;

		// A view that has not measured its font, or has no visible line, has no column to draw a guide against.
		if (visualLines.Count == 0 || !(columnWidth > 0.0))
			return;

		int indentationSize = Math.Clamp(textView.Options.IndentationSize, 1, IndentationOperations.MaxSize);
		Vector scrollOffset = textView.ScrollOffset;
		Size pixelSize = PixelSnapHelpers.GetPixelSize(textView);

		Pen pen = Pen;
		Pen activePen = ActivePen;

		ActiveGuideSpan? active = FindActiveGuide(document, indentationSize, visualLines);

		foreach (VisualLine visualLine in visualLines)
		{
			int guideCount = GetGuideCount(document, visualLine.FirstDocumentLine, indentationSize);

			if (guideCount == 0)
				continue;

			double top = visualLine.VisualTop - scrollOffset.Y;
			double bottom = top + visualLine.Height;

			int lineNumber = visualLine.FirstDocumentLine.LineNumber;

			for (int level = 0; level < guideCount; level++)
			{
				double offset = (level * indentationSize * columnWidth) - scrollOffset.X;
				double x = PixelSnapHelpers.PixelAlign(offset, pixelSize.Width);

				bool isActive = active is { } scope && level == scope.Level && lineNumber >= scope.FirstLineNumber && lineNumber <= scope.LastLineNumber;

				drawingContext.DrawLine(isActive ? activePen : pen, new Point(x, top), new Point(x, bottom));
			}
		}
	}

	/// <summary>
	/// Removes the renderer from the background renderers of the text view, stops following the caret of a renderer made
	/// with a text area, and redraws the view.
	/// </summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		if (_textArea is not null)
			_textArea.Caret.PositionChanged -= HandleCaretPositionChanged;

		_textView.BackgroundRenderers.Remove(this);
		_textView.InvalidateLayer(Layer);
	}

	private void HandleCaretPositionChanged(object? sender, EventArgs e)
	{
		if (_textArea is null || _textArea.Caret.Line == _markedCaretLineNumber)
			return;

		// The scope depends on the line of the caret alone, so a move along the line leaves the mark where it is.
		_markedCaretLineNumber = _textArea.Caret.Line;
		_textArea.TextView.InvalidateLayer(Layer);
	}

	/// <summary>Finds the guide of the caret's scope and the lines of the view that it spans.</summary>
	private ActiveGuideSpan? FindActiveGuide(TextDocument document, int indentationSize, ReadOnlyCollection<VisualLine> visualLines)
	{
		if (_textArea is null || document.LineCount == 0)
			return null;

		int caretLineNumber = Math.Clamp(_textArea.Caret.Line, 1, document.LineCount);

		// The scope depends on the text, the caret line and the indentation size alone, so a scroll draws from the lines that the scope read
		// before and reads only the lines that the view has newly reached.
		if (_scope is not { } scope || !scope.IsFor(document, caretLineNumber, indentationSize))
			_scope = scope = StartScope(document, caretLineNumber, indentationSize);

		if (scope.Level < 0)
			return null;

		int firstVisible = visualLines[0].FirstDocumentLine.LineNumber;
		int lastVisible = visualLines[^1].LastDocumentLine.LineNumber;

		while (scope.IsOpenAbove && scope.First > firstVisible)
		{
			bool isDeeper = false;

			if (scope.RemainingReadsAbove > 0)
			{
				scope.RemainingReadsAbove--;
				isDeeper = IsDeeperThanScope(scope, document, lineNumber: scope.First - 1, indentationSize);
			}

			if (isDeeper)
				scope.First--;
			else
				scope.IsOpenAbove = false;
		}

		while (scope.IsOpenBelow && scope.Last < lastVisible)
		{
			bool isDeeper = false;

			if (scope.RemainingReadsBelow > 0)
			{
				scope.RemainingReadsBelow--;
				isDeeper = IsDeeperThanScope(scope, document, lineNumber: scope.Last + 1, indentationSize);
			}

			if (isDeeper)
				scope.Last++;
			else
				scope.IsOpenBelow = false;
		}

		return new ActiveGuideSpan(scope.Level, scope.First, scope.Last);
	}

	private static ActiveScope StartScope(TextDocument document, int caretLineNumber, int indentationSize)
	{
		int lineGuides = GetGuideCount(document, document.GetLineByNumber(caretLineNumber), indentationSize);
		int nextLineGuides = caretLineNumber < document.LineCount ? GetGuideCount(document, document.GetLineByNumber(caretLineNumber + 1), indentationSize) : 0;

		if (IndentationOperations.GetActiveGuideLevel(lineGuides, nextLineGuides) is not { } level)
			return new ActiveScope(document, caretLineNumber, indentationSize, level: -1, anchor: caretLineNumber);

		// A line that opens a block starts the scope at the next line, and any other line is inside it.
		return new ActiveScope(document, caretLineNumber, indentationSize, level, anchor: lineGuides > level ? caretLineNumber : caretLineNumber + 1);
	}

	private static bool IsDeeperThanScope(ActiveScope scope, TextDocument document, int lineNumber, int indentationSize) =>
		GetGuideCount(document, document.GetLineByNumber(lineNumber), indentationSize) > scope.Level;

	private static int GetGuideCount(TextDocument document, DocumentLine line, int indentationSize)
	{
		if (HasTextAfterIndentation(document, line, indentationSize, out int columns))
			return IndentationOperations.CountGuides(columns, indentationSize);

		int? above = FindNeighborColumns(document, line, direction: -1, indentationSize);
		int? below = FindNeighborColumns(document, line, direction: 1, indentationSize);

		return IndentationOperations.CountBlankLineGuides(above, below, indentationSize);
	}

	private static int? FindNeighborColumns(TextDocument document, DocumentLine line, int direction, int indentationSize)
	{
		int lineNumber = line.LineNumber;

		for (int scanned = 0; scanned < MaxNeighborScanLines; scanned++)
		{
			lineNumber += direction;

			if (lineNumber < 1 || lineNumber > document.LineCount)
				return null;

			DocumentLine neighbor = document.GetLineByNumber(lineNumber);

			if (HasTextAfterIndentation(document, line: neighbor, indentationSize, out int columns))
				return columns;
		}

		return null;
	}

	/// <summary>
	/// Counts the columns of the leading whitespace of a line, and says whether the line holds text after it.
	/// </summary>
	/// <param name="document">The document that holds the line.</param>
	/// <param name="line">The line whose leading whitespace is counted.</param>
	/// <param name="indentationSize">The number of columns between two tab stops.</param>
	/// <param name="columns">The indentation columns the leading whitespace reaches.</param>
	/// <returns>
	/// <see langword="true"/> when the line holds text after the whitespace; otherwise, <see langword="false"/>.
	/// </returns>
	private static bool HasTextAfterIndentation(TextDocument document, DocumentLine line, int indentationSize, out int columns)
	{
		columns = 0;

		for (int offset = line.Offset; offset < line.EndOffset; offset++)
		{
			char character = document.GetCharAt(offset);

			if (character is not (' ' or '\t'))
				return true;

			columns = IndentationOperations.AdvanceColumn(columns, character, indentationSize);
		}

		return false;
	}

	/// <summary>The guide that marks the caret's scope, and the document lines it spans within the view.</summary>
	private readonly record struct ActiveGuideSpan(int Level, int FirstLineNumber, int LastLineNumber);

	/// <summary>
	/// The scope of one caret line in one version of the text, with the reach and the read budget of each side.
	/// </summary>
	private sealed class ActiveScope(TextDocument document, int caretLineNumber, int indentationSize, int level, int anchor)
	{
		private readonly ITextSourceVersion _version = document.Version;

		/// <summary>The level of the guide, or <c>-1</c> when the caret has no scope.</summary>
		internal int Level { get; } = level;

		internal int First { get; set; } = anchor;
		internal int Last { get; set; } = anchor;

		// A side is open until a line that is not deeper than the guide, or the end of the reads that remain on that side, closes it.
		internal bool IsOpenAbove { get; set; } = true;
		internal bool IsOpenBelow { get; set; } = true;

		internal int RemainingReadsAbove { get; set; } = MaxActiveScanLines;
		internal int RemainingReadsBelow { get; set; } = MaxActiveScanLines;

		internal bool IsFor(TextDocument other, int lineNumber, int size) =>
			ReferenceEquals(document, other) && ReferenceEquals(_version, other.Version) && caretLineNumber == lineNumber && indentationSize == size;
	}
}
