using System.Globalization;
#if AVALONIAEDIT
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using EngineBrush = Avalonia.Media.IBrush;
#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using EngineBrush = System.Windows.Media.Brush;
#endif // AVALONIAEDIT

namespace Nickelony.Samples;

/// <summary>The line-number margin of the modern look: the number of the caret's line takes a stronger color than the others.</summary>
internal sealed class SampleLineNumberMargin : LineNumberMargin
{
	private readonly TextArea _textArea;

	private EngineBrush? _activeForeground;

	/// <param name="textArea">The text area whose caret line the margin marks.</param>
	internal SampleLineNumberMargin(TextArea textArea)
	{
		_textArea = textArea;
		_textArea.Caret.PositionChanged += HandleCaretMoved;
	}

	/// <summary>The color of the number of the caret's line, or <see langword="null"/> to draw it like the others.</summary>
	internal EngineBrush? ActiveForeground
	{
		get => _activeForeground;
		set
		{
			_activeForeground = value;
			InvalidateVisual();
		}
	}

	/// <summary>Stops following the caret, which the margin does before it leaves the text area.</summary>
	internal void Detach() => _textArea.Caret.PositionChanged -= HandleCaretMoved;

	private void HandleCaretMoved(object? sender, EventArgs e) => InvalidateVisual();

#if AVALONIAEDIT
	/// <inheritdoc/>
	public override void Render(DrawingContext drawingContext)
	{
		if (TextView is not { VisualLinesValid: true } textView)
			return;

		IBrush? foreground = GetValue(TextBlock.ForegroundProperty);
		int caretLine = _textArea.Caret.Line;

		foreach (VisualLine line in textView.VisualLines)
		{
			int lineNumber = line.FirstDocumentLine.LineNumber;
			IBrush? brush = lineNumber == caretLine ? ActiveForeground ?? foreground : foreground;

			var text = new FormattedText(
				textToFormat: lineNumber.ToString(CultureInfo.CurrentCulture),
				culture: CultureInfo.CurrentCulture,
				flowDirection: FlowDirection.LeftToRight,
				Typeface,
				EmSize,
				foreground: brush
			);

			double y = line.GetTextLineVisualYPosition(line.TextLines[0], VisualYPosition.TextTop);
			drawingContext.DrawText(text, new Point(Bounds.Width - text.Width, y - textView.VerticalOffset));
		}
	}
#else
	/// <inheritdoc/>
	protected override void OnRender(DrawingContext drawingContext)
	{
		if (TextView is not { VisualLinesValid: true } textView)
			return;

		var foreground = (Brush)GetValue(Control.ForegroundProperty);

		int caretLine = _textArea.Caret.Line;
		double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;

		foreach (VisualLine line in textView.VisualLines)
		{
			int lineNumber = line.FirstDocumentLine.LineNumber;
			Brush brush = lineNumber == caretLine ? ActiveForeground ?? foreground : foreground;

			var text = new FormattedText(
				textToFormat: lineNumber.ToString(CultureInfo.CurrentCulture),
				culture: CultureInfo.CurrentCulture,
				flowDirection: FlowDirection.LeftToRight,
				typeface,
				emSize,
				foreground: brush,
				numberSubstitution: null,
				textFormattingMode: TextOptions.GetTextFormattingMode(this),
				pixelsPerDip
			);

			double y = line.GetTextLineVisualYPosition(line.TextLines[0], VisualYPosition.TextTop);
			drawingContext.DrawText(text, new Point(RenderSize.Width - text.Width, y - textView.VerticalOffset));
		}
	}
#endif // AVALONIAEDIT
}
