using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;

namespace Nickelony.CodeKit.Editor.Avalonia.Gutter;

internal sealed partial class ActiveLineNumberMargin : LineNumberMargin
{
	private partial IBrush GetTextBrush() => TextView?.GetValue(TextElement.ForegroundProperty) ?? GetNumberBrush();

	private partial IBrush GetNumberBrush() => GetValue(TextBlock.ForegroundProperty) ?? Brushes.Gray;

	/// <inheritdoc/>
	public override void Render(DrawingContext drawingContext)
	{
		if (TextView is not { VisualLinesValid: true } textView)
			return;

		foreach (VisualLine line in textView.VisualLines)
		{
			int lineNumber = line.FirstDocumentLine.LineNumber;

			var text = new FormattedText(
				textToFormat: lineNumber.ToString(CultureInfo.CurrentCulture),
				culture: CultureInfo.CurrentCulture,
				flowDirection: FlowDirection.LeftToRight,
				Typeface,
				EmSize,
				foreground: GetBrush(lineNumber)
			);

			double y = line.GetTextLineVisualYPosition(line.TextLines[0], VisualYPosition.TextTop);

			drawingContext.DrawText(text, new Point(Bounds.Width - text.Width, y - textView.VerticalOffset));
		}
	}

	/// <inheritdoc/>
	protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
	{
		base.OnPropertyChanged(change);

		if (change.Property == TextBlock.ForegroundProperty)
			InvalidateVisual();
	}

	/// <inheritdoc/>
	protected override void OnTextViewChanged(TextView? oldTextView, TextView? newTextView)
	{
		if (oldTextView is not null)
			ConnectCaret(isConnected: false);

		base.OnTextViewChanged(oldTextView, newTextView);

		if (newTextView is not null)
			ConnectCaret(isConnected: true);
	}
}
