#if AVALONIA
using Avalonia;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

#else
using System.Windows;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

#endif // AVALONIA

/// <summary>
/// Computes where a completion popup sits against the line that holds the start of the replaced text.
/// </summary>
/// <remarks>
/// The functions work on plain geometry, so a test checks them without a screen. The anchor holds the whole line,
/// so a popup that the engine flips above it clears the line.
/// </remarks>
internal static class CompletionPopupPlacement
{
	/// <summary>
	/// Builds the rectangle of the line that holds the start of the replaced text, in the coordinates of the text view.
	/// </summary>
	/// <param name="lineTop">
	/// The top of the line in the visual coordinates of the document, where the start of the replaced text is.
	/// </param>
	/// <param name="lineBottom">The bottom of the line in the same coordinates.</param>
	/// <param name="scrollOffset">The scroll offset of the text view.</param>
	/// <returns>
	/// A rectangle one unit wide that spans the whole line, so a popup that flips above it clears the line
	/// instead of covering it.
	/// </returns>
	internal static Rect GetAnchor(Point lineTop, Point lineBottom, Vector scrollOffset)
	{
		double height = Math.Max(1.0, lineBottom.Y - lineTop.Y);
		return new Rect(lineTop - scrollOffset, new Size(1.0, height));
	}

	/// <summary>
	/// Reports whether the line that holds the start of the replaced text is at least partly in the visible area
	/// of the text view.
	/// </summary>
	/// <param name="lineTop">The top of the line in the visual coordinates of the document.</param>
	/// <param name="lineBottom">The bottom of the line in the same coordinates.</param>
	/// <param name="visibleArea">The area of the document that the text view shows, in the same coordinates.</param>
	/// <returns>
	/// <see langword="true"/> when the top or the bottom of the line
	/// is in <paramref name="visibleArea"/>; otherwise, <see langword="false"/>.
	/// </returns>
	internal static bool IsInView(Point lineTop, Point lineBottom, Rect visibleArea) =>
		visibleArea.Contains(lineTop) || visibleArea.Contains(lineBottom);

#if !AVALONIA
	/// <summary>Chooses the top-left corner of a popup against an anchor, inside a work area.</summary>
	/// <param name="anchor">The line that holds the start of the replaced text.</param>
	/// <param name="popupSize">The size of the popup.</param>
	/// <param name="workArea">The work area of the monitor that holds the anchor.</param>
	/// <returns>
	/// The corner that puts the popup below the anchor with its left edge on the anchor; above the anchor
	/// when it does not fit below; shifted left when it passes the right edge of <paramref name="workArea"/>;
	/// and no further left or higher than the area itself.
	/// </returns>
	/// <remarks>
	/// The anchor, the popup size and the work area use one coordinate space. A popup that fits
	/// neither below nor above sits above, pinned to the top of the work area.
	/// </remarks>
	internal static Point Place(Rect anchor, Size popupSize, Rect workArea)
	{
		double left = anchor.Left;

		if (left + popupSize.Width > workArea.Right)
			left = workArea.Right - popupSize.Width;

		left = Math.Max(left, workArea.Left);

		double top = anchor.Bottom + popupSize.Height <= workArea.Bottom ? anchor.Bottom : Math.Max(anchor.Top - popupSize.Height, workArea.Top);

		return new Point(left, top);
	}
#endif // !AVALONIA
}
