using Nickelony.CodeKit.Text;
#if AVALONIA
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia;

#else
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf;

#endif // AVALONIA

/// <summary>Reads the lines that a text area shows, for the features that ask a provider about the viewport.</summary>
internal static class ViewportLocator
{
	/// <summary>
	/// The range of the lines the text view built visual lines for, widened by <paramref name="marginLines"/> lines
	/// above and below, or <see langword="null"/> when the view has not been laid out or shows nothing.
	/// </summary>
	/// <param name="textArea">The text area whose lines are read.</param>
	/// <param name="marginLines">The number of lines to add above and below the shown lines.</param>
	internal static TextRange? GetRange(TextArea textArea, int marginLines)
	{
		TextDocument? document = textArea.Document;
		TextView textView = textArea.TextView;

		if (document is null || !textView.VisualLinesValid || textView.VisualLines.Count == 0)
			return null;

		int firstLine = Math.Max(1, textView.VisualLines[0].FirstDocumentLine.LineNumber - marginLines);
		int lastLine = Math.Min(document.LineCount, textView.VisualLines[^1].LastDocumentLine.LineNumber + marginLines);

		return TextRange.FromBounds(document.GetLineByNumber(firstLine).Offset, document.GetLineByNumber(lastLine).EndOffset);
	}
}
