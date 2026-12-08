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
/// The width of the place of the chevron that expands a row, which grows with the size of the chevron
/// and is never less than the width of a chevron at the default size.
/// </param>
/// <param name="RowInset">
/// The width of the left border of a row, which shifts everything the row draws to the right.
/// </param>
internal readonly record struct TreeListViewLayout(
	double RowHeight,
	double IndentWidth,
	double Width,
	double ExpanderWidth = TreeListRowElement.ExpanderWidth,
	double RowInset = TreeListRowElement.DefaultRowInset
);
