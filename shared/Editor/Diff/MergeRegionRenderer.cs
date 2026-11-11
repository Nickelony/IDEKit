using Nickelony.CodeKit.Text;
#if AVALONIAEDIT
using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Brush = Avalonia.Media.IBrush;
#else
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Brush = System.Windows.Media.Brush;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.Diff;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Diff;

#endif

/// <summary>Paints runs of whole lines behind the text of a text view, each run in its own brush.</summary>
/// <remarks>
/// A run covers the lines that hold its offsets, including the last line terminator, so every tinted line extends to the full width.
/// The renderer draws in <see cref="KnownLayer.Background"/>, so the text and the selection cover it.
/// </remarks>
internal sealed class MergeRegionRenderer : IBackgroundRenderer
{
	private readonly TextView _textView;

	private IReadOnlyList<(TextRange Range, Brush Brush)> _regions = [];

	internal MergeRegionRenderer(TextView textView) => _textView = textView;

	/// <summary>The runs to paint, in document order. Assigning them redraws the view.</summary>
	internal IReadOnlyList<(TextRange Range, Brush Brush)> Regions
	{
		get => _regions;
		set
		{
			_regions = value;
			_textView.InvalidateLayer(KnownLayer.Background);
		}
	}

	KnownLayer IBackgroundRenderer.Layer => KnownLayer.Background;

	void IBackgroundRenderer.Draw(TextView textView, DrawingContext drawingContext)
	{
		if (!textView.VisualLinesValid || textView.Document is not { } document || textView.VisualLines.Count == 0)
			return;

		int firstOffset = textView.VisualLines[0].FirstDocumentLine.Offset;
		int lastOffset = textView.VisualLines[^1].LastDocumentLine.EndOffset;

		foreach ((TextRange range, Brush brush) in _regions)
		{
			if (range.IsEmpty || range.EndOffset < firstOffset || range.Offset > lastOffset)
				continue;

			var builder = new BackgroundGeometryBuilder { AlignToWholePixels = true, ExtendToFullWidthAtLineEnd = true };

			builder.AddSegment(
				textView,
				new TextSegment { StartOffset = Math.Min(range.Offset, document.TextLength), EndOffset = Math.Min(range.EndOffset, document.TextLength) }
			);

			Geometry? geometry = builder.CreateGeometry();

			if (geometry is not null)
				drawingContext.DrawGeometry(brush, null, geometry);
		}
	}
}
