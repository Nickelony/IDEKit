using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;

namespace Nickelony.CodeKit.Editor.Wpf.Gutter;

internal sealed partial class ActiveLineNumberMargin : LineNumberMargin
{
	private partial Brush GetNumberBrush() => (Brush)GetValue(Control.ForegroundProperty);

	// A margin is a plain element, which has no peer unless it makes one, so its name would never reach automation.
	protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

	/// <inheritdoc/>
	protected override void OnRender(DrawingContext drawingContext)
	{
		if (TextView is not { VisualLinesValid: true } textView)
			return;

		double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;

		foreach (VisualLine line in textView.VisualLines)
		{
			int lineNumber = line.FirstDocumentLine.LineNumber;

			var text = new FormattedText(
				textToFormat: lineNumber.ToString(CultureInfo.CurrentCulture),
				culture: CultureInfo.CurrentCulture,
				flowDirection: FlowDirection.LeftToRight,
				typeface,
				emSize,
				foreground: GetBrush(lineNumber),
				numberSubstitution: null,
				textFormattingMode: TextOptions.GetTextFormattingMode(this),
				pixelsPerDip
			);

			double y = line.GetTextLineVisualYPosition(line.TextLines[0], VisualYPosition.TextTop);

			drawingContext.DrawText(text, new Point(RenderSize.Width - text.Width, y - textView.VerticalOffset));
		}
	}

	/// <inheritdoc/>
	protected override void OnTextViewChanged(TextView oldTextView, TextView newTextView)
	{
		if (oldTextView is not null)
			ConnectCaret(isConnected: false);

		base.OnTextViewChanged(oldTextView, newTextView);

		if (newTextView is not null)
			ConnectCaret(isConnected: true);
	}
}
