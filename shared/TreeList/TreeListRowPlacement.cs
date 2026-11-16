#if AVALONIA
namespace Nickelony.Toolkit.TreeList.Avalonia;

#else

namespace Nickelony.Toolkit.TreeList.Wpf;

#endif

/// <summary>Where the element of a row stands in the tree of the elements that assistive technology reads.</summary>
internal sealed class TreeListRowPlacement
{
	/// <summary>
	/// The element of the row that this row nests under, or <see langword="null"/> when it stands directly
	/// under the list.
	/// </summary>
	internal TreeListRowElement? Parent { get; private set; }

	/// <summary>The elements of the rows that nest directly under this row, in the order of the rows.</summary>
	internal IReadOnlyList<TreeListRowElement> Rows { get; private set; } = [];

	/// <summary>Places the row in the tree of the elements.</summary>
	/// <param name="parent">
	/// The element this row nests under, or <see langword="null"/> for a row under the list.
	/// </param>
	/// <param name="rows">The elements that nest directly under this row.</param>
	/// <returns>
	/// <see langword="true"/> when the rows under this one changed, so its peer tells assistive technology.
	/// </returns>
	internal bool Set(TreeListRowElement? parent, IReadOnlyList<TreeListRowElement> rows)
	{
		Parent = parent;

		if (Rows.SequenceEqual(rows))
			return false;

		Rows = rows;
		return true;
	}
}
