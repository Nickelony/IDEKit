#if AVALONIA
namespace Nickelony.Toolkit.TreeList.Avalonia;

#else

namespace Nickelony.Toolkit.TreeList.Wpf;

#endif

/// <summary>
/// Works out which row on screen nests under which, so that assistive technology derives the level of a row
/// from the tree of its peers.
/// </summary>
internal static class TreeListNestingCalculator
{
	/// <summary>
	/// Returns the position of the parent of each row, which is the nearest row above it with a smaller depth.
	/// </summary>
	/// <param name="depths">The depth of each row on screen, in the order of the rows.</param>
	/// <returns>
	/// For each row, the position of its parent among <paramref name="depths"/>, or -1 when no row
	/// above it is shallower, because its parent scrolled out of the viewport or it is at the root.
	/// </returns>
	/// <remarks>
	/// Every row between a row and its parent is a descendant of that parent and no shallower than the row,
	/// so the nearest shallower row above is the parent whenever the parent is on screen. The peers of a view
	/// therefore form a tree, and a row whose parent is not on screen stays under the list.
	/// </remarks>
	internal static int[] GetParents(IReadOnlyList<int> depths)
	{
		int[] parents = new int[depths.Count];
		Stack<int> ancestors = new();

		for (int index = 0; index < depths.Count; index++)
		{
			while (ancestors.Count > 0 && depths[ancestors.Peek()] >= depths[index])
				_ = ancestors.Pop();

			parents[index] = ancestors.Count > 0 ? ancestors.Peek() : -1;
			ancestors.Push(index);
		}

		return parents;
	}
}
