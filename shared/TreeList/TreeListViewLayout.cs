#if AVALONIATREELIST
namespace Nickelony.Toolkit.TreeList.Avalonia;

#else

namespace Nickelony.Toolkit.TreeList.Wpf;

#endif

/// <summary>The measures of a list that its rows are drawn and hit-tested with.</summary>
/// <param name="RowHeight">The height of every row.</param>
/// <param name="IndentWidth">The indent of each level.</param>
/// <param name="Width">The width of a row, which is the width of the list less its scroll bar.</param>
internal readonly record struct TreeListViewLayout(double RowHeight, double IndentWidth, double Width);
