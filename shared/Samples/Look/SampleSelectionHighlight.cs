using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using EngineBrush = Avalonia.Media.IBrush;
#else
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Media;
using EngineBrush = System.Windows.Media.Brush;
#endif // AVALONIA

namespace Nickelony.Samples;

/// <summary>
/// Marks the other occurrences of the selected word in the lines on screen,
/// as Monaco does with its selection highlight.
/// </summary>
/// <remarks>
/// The engines highlight nothing but the selection itself. A background renderer on the selection layer finds
/// the other matches in the visible lines only, so the cost follows the screen and never the length of the document.
/// A selection that is a whole word matches whole words.
/// </remarks>
internal sealed class SampleSelectionHighlight : IBackgroundRenderer, IDisposable
{
	private const int MinSelectionCharacters = 2;
	private const int MaxSelectionCharacters = 200;

	private const double CornerRadius = 2.0;
	private const KnownLayer Layer = KnownLayer.Selection;

	private readonly TextArea _textArea;

	private EngineBrush? _brush;

	/// <param name="editor">The editor whose selection is searched for in its visible lines.</param>
	internal SampleSelectionHighlight(TextEditor editor)
	{
		_textArea = editor.TextArea;

		_textArea.TextView.BackgroundRenderers.Add(this);
		_textArea.SelectionChanged += HandleSelectionChanged;
	}

	/// <inheritdoc/>
	KnownLayer IBackgroundRenderer.Layer => Layer;

	/// <summary>Takes the color of the marks from the accent of a theme.</summary>
	internal void ApplyTheme(SampleTheme theme)
	{
		_brush = (theme.Keyword with { A = 0x30 }).ToBrush();
		_textArea.TextView.InvalidateLayer(Layer);
	}

	public void Dispose()
	{
		_textArea.SelectionChanged -= HandleSelectionChanged;
		_textArea.TextView.BackgroundRenderers.Remove(this);
		_textArea.TextView.InvalidateLayer(Layer);
	}

	/// <inheritdoc/>
	void IBackgroundRenderer.Draw(TextView textView, DrawingContext drawingContext)
	{
		if (_brush is null || _textArea.Document is not { } document || !textView.VisualLinesValid)
			return;

		if (!TryReadSelectedText(document, out string selected, out ISegment? selection))
			return;

		bool wholeWord = IsWord(selected);
		var builder = new BackgroundGeometryBuilder { CornerRadius = CornerRadius };

		foreach (VisualLine visualLine in textView.VisualLines)
		{
			DocumentLine line = visualLine.FirstDocumentLine;
			string text = document.GetText(line.Offset, line.Length);

			for (
				int index = text.IndexOf(selected, StringComparison.Ordinal);
				index >= 0;
				index = text.IndexOf(selected, index + selected.Length, StringComparison.Ordinal)
			)
			{
				int offset = line.Offset + index;

				if (offset == selection.Offset || (wholeWord && !IsWholeWordAt(text, index, selected.Length)))
					continue;

				builder.AddSegment(textView, new TextSegment { StartOffset = offset, Length = selected.Length });
			}
		}

		if (builder.CreateGeometry() is { } geometry)
			drawingContext.DrawGeometry(_brush, pen: null, geometry);
	}

	private void HandleSelectionChanged(object? sender, EventArgs e) => _textArea.TextView.InvalidateLayer(Layer);

	private bool TryReadSelectedText(TextDocument document, out string selected, out ISegment selection)
	{
		selected = string.Empty;
		selection = _textArea.Selection.SurroundingSegment;

		if (_textArea.Selection.IsEmpty || _textArea.Selection.IsMultiline || selection.Length is < MinSelectionCharacters or > MaxSelectionCharacters)
			return false;

		selected = document.GetText(selection);

		return !selected.Any(char.IsWhiteSpace);
	}

	private static bool IsWord(string text) => text.All(IsWordCharacter);

	private static bool IsWordCharacter(char value) => char.IsLetterOrDigit(value) || value == '_';

	private static bool IsWholeWordAt(string text, int index, int length) =>
		(index == 0 || !IsWordCharacter(text[index - 1])) && (index + length == text.Length || !IsWordCharacter(text[index + length]));
}
