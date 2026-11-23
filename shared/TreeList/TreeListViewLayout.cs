#if AVALONIA
namespace Nickelony.Toolkit.TreeList.Avalonia;

#else

namespace Nickelony.Toolkit.TreeList.Wpf;

#endif

/// <summary>The measures of a list that its rows are drawn and hit-tested with.</summary>
/// <param name="RowHeight">The height of every row.</param>
/// <param name="IndentWidth">The indent of each level.</param>
/// <param name="Width">The width of a row, which is the width of the list less its scroll bar.</param>
/// <param name="ExpanderWidth">
/// The width of the place of the triangle that expands a row, which grows with the font size of the triangle
/// and is never less than the width of a triangle at the default size.
/// </param>
/// <param name="ExpanderFontSize">
/// The font size of the triangle, which the place is sized for, or <see langword="null"/> to leave the triangle
/// on the font that its row gives it.
/// </param>
internal readonly record struct TreeListViewLayout(
	double RowHeight,
	double IndentWidth,
	double Width,
	double ExpanderWidth = TreeListRowElement.ExpanderWidth,
	double? ExpanderFontSize = null
);
