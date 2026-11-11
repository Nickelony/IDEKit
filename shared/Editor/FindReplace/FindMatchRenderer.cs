using System.Collections.ObjectModel;
using Nickelony.CodeKit.Editor.FindReplace;
using Nickelony.CodeKit.Text;
#if AVALONIAEDIT
using Avalonia;
using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Brush = Avalonia.Media.IBrush;
#else
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Media;
using System.Windows;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.FindReplace;

#else

namespace Nickelony.CodeKit.Editor.Wpf.FindReplace;

#endif

/// <summary>Highlights the matches of a <see cref="FindController"/> in a text view and marks its current match.</summary>
/// <remarks>
/// The renderer reads the match list on every pass and paints only the matches in the visible lines, so the cost
/// follows the screen and not the document. It draws below the selection, so the selected current match shows through the selection brush.
/// The matches are offsets of the text the controller holds, and a pass clamps them to the document, so a match list that lags behind an edit
/// paints at most a stale highlight until the controller evaluates again. Both brushes start as a sample; assign brushes that match the host's theme,
/// and invalidate the view after a brush changes. The renderer is single-threaded, so call its members from the thread that owns the view.
/// </remarks>
public sealed class FindMatchRenderer : IBackgroundRenderer
{
	private static readonly Brush s_sampleMatchBrush = BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 96, r: 226, g: 165, b: 44));
	private static readonly Brush s_sampleCurrentMatchBrush = BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 176, r: 245, g: 130, b: 32));

	private readonly FindController _controller;
	private readonly TextView _textView;
	private readonly TextSegment _segment = new();

	private Brush _matchBrush = s_sampleMatchBrush;
	private Brush _currentMatchBrush = s_sampleCurrentMatchBrush;

	/// <param name="controller">The controller whose matches the renderer paints.</param>
	/// <param name="textView">The text view the renderer redraws when the controller changes.</param>
	/// <exception cref="ArgumentNullException"><paramref name="controller"/> or <paramref name="textView"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The constructor subscribes to <see cref="FindController.Changed"/> and does not add the renderer to the view, so the host adds
	/// it to <c>BackgroundRenderers</c> once. A host that drops the renderer also drops the controller, which releases the subscription.
	/// </remarks>
	public FindMatchRenderer(FindController controller, TextView textView)
	{
		ArgumentNullException.ThrowIfNull(controller);
		ArgumentNullException.ThrowIfNull(textView);

		_controller = controller;
		_textView = textView;

		controller.Changed += (_, _) => _textView.InvalidateLayer(Layer);
	}

	/// <summary>The brush that fills every match.</summary>
	/// <exception cref="ArgumentNullException">The assigned brush is <see langword="null"/>.</exception>
	/// <remarks>
	/// The default is a sample brush; hosts should assign a theme-appropriate brush. Changing the brush does not redraw the view by itself.
	/// </remarks>
	public Brush MatchBrush
	{
		get => _matchBrush;
		set
		{
			ArgumentNullException.ThrowIfNull(value);
			_matchBrush = value;
		}
	}

	/// <summary>The brush that fills the current match instead of <see cref="MatchBrush"/>.</summary>
	/// <exception cref="ArgumentNullException">The assigned brush is <see langword="null"/>.</exception>
	/// <remarks>
	/// The default is a sample brush that reads stronger than the sample match brush.
	/// </remarks>
	public Brush CurrentMatchBrush
	{
		get => _currentMatchBrush;
		set
		{
			ArgumentNullException.ThrowIfNull(value);
			_currentMatchBrush = value;
		}
	}

	/// <summary>The layer the renderer draws in.</summary>
	public KnownLayer Layer => KnownLayer.Background;

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textView"/> or <paramref name="drawingContext"/> is <see langword="null"/>.
	/// </exception>
	public void Draw(TextView textView, DrawingContext drawingContext)
	{
		ArgumentNullException.ThrowIfNull(textView);
		ArgumentNullException.ThrowIfNull(drawingContext);

		IReadOnlyList<TextRange> matches = _controller.Matches;

		if (matches.Count == 0 || !textView.VisualLinesValid || textView.Document is not TextDocument document)
			return;

		ReadOnlyCollection<VisualLine> visualLines = textView.VisualLines;

		if (visualLines.Count == 0)
			return;

		int visibleStartOffset = visualLines[0].FirstDocumentLine.Offset;
		int visibleEndOffset = visualLines[^1].LastDocumentLine.EndOffset;
		int currentIndex = _controller.CurrentIndex;

		for (int index = FirstIndexEndingAfter(matches, visibleStartOffset); index < matches.Count; index++)
		{
			TextRange match = matches[index];

			if (match.Offset > visibleEndOffset)
				break;

			int start = Math.Min(match.Offset, document.TextLength);
			int end = Math.Min(match.EndOffset, document.TextLength);

			if (end <= start)
				continue;

			_segment.StartOffset = start;
			_segment.EndOffset = end;

			Brush brush = index == currentIndex ? _currentMatchBrush : _matchBrush;

			foreach (Rect rect in BackgroundGeometryBuilder.GetRectsForSegment(textView, _segment, false))
				drawingContext.DrawRectangle(brush, null, rect);
		}
	}

	// The first match whose end lies after the offset, which is the first one that can reach the visible lines.
	private static int FirstIndexEndingAfter(IReadOnlyList<TextRange> matches, int offset)
	{
		int low = 0;
		int high = matches.Count;

		while (low < high)
		{
			int middle = low + ((high - low) / 2);

			if (matches[middle].EndOffset <= offset)
				low = middle + 1;
			else
				high = middle;
		}

		return low;
	}
}
