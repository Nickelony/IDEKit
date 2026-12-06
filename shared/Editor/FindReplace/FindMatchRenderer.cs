using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Editor.FindReplace;
using Nickelony.CodeKit.Text;
#if AVALONIA
using Avalonia;
using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.Toolkit.Theming.Avalonia;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.Editor.Avalonia.FindReplace;

#else
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.Toolkit.Theming.Wpf;
using System.Windows;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;

namespace Nickelony.CodeKit.Editor.Wpf.FindReplace;

#endif // AVALONIA

/// <summary>
/// Highlights the matches of a <see cref="FindController"/> in a text view and marks its current match.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The renderer reads the match list on every pass and paints only the matches in the visible lines, so the cost
/// follows the screen and not the document.
/// </description>
/// </item>
/// <item>
/// <description>
/// It draws below the selection, so the selected current match shows through the selection brush.
/// </description>
/// </item>
/// <item>
/// <description>
/// The matches are offsets of the text the controller holds, and a pass clamps them to the document. A match list
/// that lags behind an edit therefore paints at most a stale highlight until the controller evaluates again.
/// </description>
/// </item>
/// <item>
/// <description>
/// Both fills come from the keys <see cref="EditorResourceKeys.FindMatchRendererMatchBrush"/>
/// and <see cref="EditorResourceKeys.FindMatchRendererMatchBrushCurrent"/>, which the text view resolves, so a theme
/// variant switch repaints the view.
/// </description>
/// </item>
/// <item><description>A brush that the host assigns outranks its key.</description></item>
/// <item>
/// <description>The renderer is single-threaded, so call its members from the thread that owns the view.</description>
/// </item>
/// <item>
/// <description>
/// The renderer has no <c>Dispose</c>, so its host or its factory, such as <c>FindBar</c>, adds it to the background
/// renderers of the text view.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class FindMatchRenderer : IBackgroundRenderer
{
	private static readonly Brush s_fallbackMatchBrush = BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 96, r: 226, g: 165, b: 44));
	private static readonly Brush s_fallbackCurrentMatchBrush = BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 176, r: 245, g: 130, b: 32));

	private readonly FindController _controller;
	private readonly TextView _textView;
	private readonly TextSegment _segment = new();

	private readonly ThemeResourceSource<Brush> _matchSource;
	private readonly ThemeResourceSource<Brush> _currentMatchSource;

	private Brush? _matchBrush;
	private Brush? _currentMatchBrush;

	/// <param name="textView">The text view the renderer redraws when the controller changes.</param>
	/// <param name="controller">The controller whose matches the renderer paints.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textView"/> or <paramref name="controller"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The constructor subscribes to <see cref="FindController.Changed"/> and does not add
	/// the renderer to the view, so the host adds it to <c>BackgroundRenderers</c> once. A host that drops the renderer
	/// also drops the controller, which releases the subscription.
	/// </remarks>
	public FindMatchRenderer(TextView textView, FindController controller)
	{
		ArgumentNullException.ThrowIfNull(textView);
		ArgumentNullException.ThrowIfNull(controller);

		_controller = controller;
		_textView = textView;

		_matchSource = new ThemeResourceSource<Brush>(textView, EditorResourceKeys.FindMatchRendererMatchBrush, s_fallbackMatchBrush);

		_currentMatchSource = new ThemeResourceSource<Brush>(
			textView,
			EditorResourceKeys.FindMatchRendererMatchBrushCurrent,
			s_fallbackCurrentMatchBrush
		);

		controller.Changed += (_, _) => _textView.InvalidateLayer(Layer);
		_matchSource.Changed += (_, _) => _textView.InvalidateLayer(Layer);
		_currentMatchSource.Changed += (_, _) => _textView.InvalidateLayer(Layer);
	}

	/// <summary>The brush that fills every match.</summary>
	/// <remarks>
	/// The getter returns
	/// the brush the host assigned, or the brush of <see cref="EditorResourceKeys.FindMatchRendererMatchBrush"/>.
	/// Assigning <see langword="null"/> returns to the key, and an assignment redraws the layer of the renderer.
	/// </remarks>
	[AllowNull]
	public Brush MatchBrush
	{
		get => _matchBrush ?? _matchSource.Value;
		set
		{
			_matchBrush = value;
			_textView.InvalidateLayer(Layer);
		}
	}

	/// <summary>The brush that fills the current match instead of <see cref="MatchBrush"/>.</summary>
	/// <remarks>
	/// The getter returns the brush
	/// the host assigned, or the brush of <see cref="EditorResourceKeys.FindMatchRendererMatchBrushCurrent"/>.
	/// Assigning <see langword="null"/> returns to the key, and an assignment redraws the layer of the renderer.
	/// </remarks>
	[AllowNull]
	public Brush CurrentMatchBrush
	{
		get => _currentMatchBrush ?? _currentMatchSource.Value;
		set
		{
			_currentMatchBrush = value;
			_textView.InvalidateLayer(Layer);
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

			Brush brush = index == currentIndex ? CurrentMatchBrush : MatchBrush;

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
