using System.Globalization;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using ICSharpCode.AvalonEdit.Rendering;
using EditorControl = ICSharpCode.AvalonEdit.TextEditor;

namespace Nickelony.CodeKit.Markdown.Wpf;

internal static partial class MarkdownCodeBlockFactory
{
	private static readonly DependencyProperty[] s_fontProperties =
	[
		TextElement.FontFamilyProperty,
		TextElement.FontSizeProperty,
		TextElement.FontStyleProperty,
		TextElement.FontWeightProperty,
		TextElement.FontStretchProperty,
	];

	// A text view inherits its font from the editor only once the editor is templated, so one in an editor that no window shows
	// yet still has the default font and reports that font's line height and extent.
	private static partial object[] ApplyEditorFontToTextView(EditorControl editor)
	{
		TextView textView = editor.TextArea.TextView;
		object[] previous = [.. s_fontProperties.Select(textView.ReadLocalValue)];

		TextElement.SetFontFamily(textView, editor.FontFamily);
		TextElement.SetFontSize(textView, editor.FontSize);
		TextElement.SetFontStyle(textView, editor.FontStyle);
		TextElement.SetFontWeight(textView, editor.FontWeight);
		TextElement.SetFontStretch(textView, editor.FontStretch);

		return previous;
	}

	private static partial void RestoreTextViewFont(EditorControl editor, object[] previous)
	{
		TextView textView = editor.TextArea.TextView;

		for (int index = 0; index < s_fontProperties.Length; index++)
		{
			if (previous[index] == DependencyProperty.UnsetValue)
				textView.ClearValue(s_fontProperties[index]);
			else
				textView.SetValue(s_fontProperties[index], previous[index]);
		}
	}

	private static double GetFallbackLineHeight(EditorControl editor)
	{
		var typeface = new Typeface(fontFamily: editor.FontFamily, style: editor.FontStyle, weight: editor.FontWeight, stretch: editor.FontStretch);

		// Measurement follows the UI language and the live DPI so the fallback matches the metrics
		// the engine uses to render the editor.
		var formattedText = new FormattedText(
			textToFormat: "Ag",
			culture: CultureInfo.CurrentUICulture,
			flowDirection: editor.FlowDirection,
			typeface,
			emSize: editor.FontSize,
			foreground: Brushes.Transparent,
			pixelsPerDip: VisualTreeHelper.GetDpi(editor).PixelsPerDip
		);

		return Math.Ceiling(Math.Max(1.0, formattedText.Height));
	}

	private static void SuppressPassiveSelection(EditorControl editor) => editor.PreviewMouseLeftButtonDown += HandleMouseLeftButtonDown;

	private static void HandleMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
	{
		// A press on the block's own scroll bar (the editor template hosts one) must reach the bar, so an
		// overflowing block stays scrollable; only a press on the text surface is suppressed.
		if (IsWithinScrollBar(e.OriginalSource as DependencyObject))
			return;

		e.Handled = true;
	}

	private static bool IsWithinScrollBar(DependencyObject? source)
	{
		for (DependencyObject? current = source; current is not null; current = GetVisualOrLogicalParent(current))
		{
			if (current is ScrollBar)
				return true;
		}

		return false;
	}

	private static DependencyObject? GetVisualOrLogicalParent(DependencyObject element) =>
		element is Visual or Visual3D ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
}
