using Nickelony.CodeKit.Editor.Diff;
using Nickelony.CodeKit.Text;
#if AVALONIA
using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.Toolkit.Theming.Avalonia;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.Editor.Avalonia.Diff;

#else
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.Toolkit.Theming.Wpf;
using Brush = System.Windows.Media.Brush;

namespace Nickelony.CodeKit.Editor.Wpf.Diff;

#endif // AVALONIA

/// <summary>
/// Paints runs of whole lines behind the text of a text view, each run in the brush of the state of its conflict.
/// </summary>
/// <remarks>
/// A run covers the lines that hold its offsets, including the last line terminator,
/// so every tinted line extends to the full width. The renderer draws in <see cref="KnownLayer.Background"/>,
/// so the text and the selection cover it. A conflict with no decision
/// takes the brush of <see cref="EditorResourceKeys.MergePanelConflictLineBrush"/> and every other state takes
/// the brush of <see cref="EditorResourceKeys.MergePanelResolvedLineBrush"/>, which the text view resolves, so a switch
/// of the theme variant redraws the view.
/// </remarks>
internal sealed class MergeRegionRenderer : IBackgroundRenderer
{
	private static readonly Brush s_fallbackConflictBrush = BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 0x40, r: 0xD2, g: 0x99, b: 0x22));
	private static readonly Brush s_fallbackResolvedBrush = BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 0x28, r: 0x1F, g: 0x6F, b: 0xEB));

	private readonly TextView _textView;

	private readonly ThemeResourceSource<Brush> _conflict;
	private readonly ThemeResourceSource<Brush> _resolved;

	private IReadOnlyList<(TextRange Range, MergeConflictState State)> _regions = [];

	internal MergeRegionRenderer(TextView textView)
	{
		_textView = textView;

		_conflict = new ThemeResourceSource<Brush>(textView, EditorResourceKeys.MergePanelConflictLineBrush, s_fallbackConflictBrush);
		_resolved = new ThemeResourceSource<Brush>(textView, EditorResourceKeys.MergePanelResolvedLineBrush, s_fallbackResolvedBrush);

		_conflict.Changed += HandleBrushChanged;
		_resolved.Changed += HandleBrushChanged;
	}

	/// <summary>
	/// The runs to paint, in document order, with the state of the conflict
	/// that each belongs to. Assigning them redraws the view.
	/// </summary>
	internal IReadOnlyList<(TextRange Range, MergeConflictState State)> Regions
	{
		get => _regions;
		set
		{
			_regions = value;
			_textView.InvalidateLayer(KnownLayer.Background);
		}
	}

	/// <summary>The fill of the lines of a conflict with no decision that the text view resolves now.</summary>
	internal Brush ConflictBrush => _conflict.Value;

	/// <summary>The fill of the lines of a conflict with a decision that the text view resolves now.</summary>
	internal Brush ResolvedBrush => _resolved.Value;

	KnownLayer IBackgroundRenderer.Layer => KnownLayer.Background;

	void IBackgroundRenderer.Draw(TextView textView, DrawingContext drawingContext)
	{
		if (!textView.VisualLinesValid || textView.Document is not { } document || textView.VisualLines.Count == 0)
			return;

		int firstOffset = textView.VisualLines[0].FirstDocumentLine.Offset;
		int lastOffset = textView.VisualLines[^1].LastDocumentLine.EndOffset;

		foreach ((TextRange range, MergeConflictState state) in _regions)
		{
			if (range.IsEmpty || range.EndOffset < firstOffset || range.Offset > lastOffset)
				continue;

			var builder = new BackgroundGeometryBuilder { AlignToWholePixels = true, ExtendToFullWidthAtLineEnd = true };

			builder.AddSegment(
				textView,

				new TextSegment
				{
					StartOffset = Math.Min(range.Offset, document.TextLength),
					EndOffset = Math.Min(range.EndOffset, document.TextLength),
				}
			);

			Geometry? geometry = builder.CreateGeometry();

			if (geometry is not null)
				drawingContext.DrawGeometry(state == MergeConflictState.Unresolved ? ConflictBrush : ResolvedBrush, null, geometry);
		}
	}

	private void HandleBrushChanged(object? sender, EventArgs e) => _textView.InvalidateLayer(KnownLayer.Background);
}
