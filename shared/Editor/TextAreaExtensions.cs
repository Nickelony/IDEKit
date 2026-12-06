#if AVALONIA
using Avalonia;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using PointOrigin = Avalonia.Visual;

namespace Nickelony.CodeKit.Editor.Avalonia;

#else
using System.Windows;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using PointOrigin = System.Windows.UIElement;

namespace Nickelony.CodeKit.Editor.Wpf;

#endif // AVALONIA

/// <summary>Provides helpers that map a point of the text area to a document offset.</summary>
/// <remarks>
/// The helpers translate the point through the layout of the text view, which belongs to the engine,
/// so they extend <see cref="TextArea"/> and are bound to the engine. The helpers that read the document alone,
/// such as a navigation location, extend the editor contract of the editor package. They run on the text area's thread,
/// and a host with a <see cref="TextEditor"/> passes <c>editor.TextArea</c>.
/// </remarks>
public static class TextAreaExtensions
{
	/// <summary>Tries to map a point in the text area to a zero-based document offset.</summary>
	/// <param name="textArea">The text area to inspect.</param>
	/// <param name="point">
	/// The point to map, relative to the text area, such as <c>e.GetPosition(textArea)</c> of a pointer event.
	/// A point relative to the editor that holds the text area belongs to the overload of
	/// <see cref="Navigation.TextEditorNavigationExtensions.TryGetOffsetFromPoint"/>.
	/// </param>
	/// <param name="offset">
	/// The mapped document offset when the method returns <see langword="true"/>; otherwise, <c>0</c>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the point maps to the document; otherwise, <see langword="false"/>,
	/// which includes a text area without a document and one whose text view was never loaded.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="textArea"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The point is translated into the text view and offset by the view's scroll position, so the mapping follows
	/// what the view renders. The column is clamped to the line's bounds, so a point past the end of a line maps
	/// to that line's end, and a point outside the rendered document yields <see langword="false"/>.
	/// </remarks>
	public static bool TryGetOffsetFromPoint(this TextArea textArea, Point point, out int offset)
	{
		ArgumentNullException.ThrowIfNull(textArea);
		return TryMapPointToOffset(textArea, origin: textArea, point, overTextOnly: false, out offset);
	}

	/// <summary>
	/// Tries to map a point over the text of a line in the text area to the zero-based document offset under it.
	/// </summary>
	/// <param name="textArea">The text area to inspect.</param>
	/// <param name="point">
	/// The point to map, relative to the text area, such as <c>e.GetPosition(textArea)</c> of a pointer event.
	/// </param>
	/// <param name="offset">
	/// The mapped document offset when the method returns <see langword="true"/>; otherwise, <c>0</c>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the point lies over the text of a line; otherwise, <see langword="false"/>,
	/// which includes the blank space past the end of a row, a margin left of the text, and the failures
	/// of <see cref="TryGetOffsetFromPoint"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="textArea"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Pointer gestures that act on a symbol, such as a hover or a Ctrl+click,
	/// use it instead of <see cref="TryGetOffsetFromPoint"/>, whose clamping would pick the last word of a line
	/// from the empty space after it. A wrapped line ends at the width of each of its rows.
	/// </remarks>
	public static bool TryGetOffsetOverText(this TextArea textArea, Point point, out int offset)
	{
		ArgumentNullException.ThrowIfNull(textArea);
		return TryMapPointToOffset(textArea, origin: textArea, point, overTextOnly: true, out offset);
	}

	/// <summary>
	/// Tries to map a point in the coordinate space of <paramref name="origin"/> to a zero-based document offset.
	/// </summary>
	/// <param name="textArea">The text area whose text view resolves the point.</param>
	/// <param name="origin">
	/// The element whose coordinate space <paramref name="point"/> is in: the text area or an element that contains it.
	/// </param>
	/// <param name="point">The point to map.</param>
	/// <param name="overTextOnly">
	/// Whether a point in the blank space past the end of a row fails instead of mapping to the row's end.
	/// </param>
	/// <param name="offset">
	/// The mapped document offset when the method returns <see langword="true"/>; otherwise, <c>0</c>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the point maps to the document; otherwise, <see langword="false"/>.
	/// The guards of <see cref="TryGetOffsetFromPoint"/> apply.
	/// </returns>
	internal static bool TryMapPointToOffset(TextArea textArea, PointOrigin origin, Point point, bool overTextOnly, out int offset)
	{
		offset = 0;

		TextDocument? document = textArea.Document;
		TextView textView = textArea.TextView;

		if (document is null)
			return false;

		if (!textView.VisualLinesValid)
		{
			// A redraw, such as a semantic-token update, clears the visual lines until the next layout pass, and a hover result can complete in
			// between, so a loaded view rebuilds them on demand. A view that was never loaded has nothing to map against.
			if (!textView.IsLoaded)
				return false;

			textView.EnsureVisualLines();
		}

#if AVALONIA
		if (origin.TranslatePoint(point, textView) is not { } viewPoint)
			return false;
#else
		Point viewPoint = origin.TranslatePoint(point, textView);
#endif

		Point visualPoint = viewPoint + textView.ScrollOffset;
		TextViewPosition? position = textView.GetPosition(visualPoint);

		if (position is null)
			return false;

		// A wrapped line has a row per wrap, and the point lies over text only up to the width of the row it is in. A point left of the
		// text view lies over a margin, such as the line numbers, which the view maps to the start of the line.
		if (
			overTextOnly
			&& (
				viewPoint.X < 0
				|| textView.GetVisualLineFromVisualTop(visualPoint.Y) is not { } visualLine
				|| visualPoint.X > visualLine.GetTextLineByVisualYPosition(visualPoint.Y).WidthIncludingTrailingWhitespace
			)
		)
		{
			return false;
		}

		// The document clamps the column to the line's bounds, so the offset is always within the document.
		offset = document.GetOffset(position.Value.Line, position.Value.Column);
		return true;
	}
}
