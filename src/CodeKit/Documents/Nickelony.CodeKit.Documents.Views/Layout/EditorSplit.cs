using System.Collections.ObjectModel;

namespace Nickelony.CodeKit.Documents.Views.Layout;

/// <summary>
/// Two or more parts of an editor area side by side or one above the other, which a host lays out with a splitter
/// between neighbors.
/// </summary>
/// <remarks>
/// <para>
/// A split never holds a split of its own orientation, so three columns are one split of three children,
/// and it never holds fewer than two children. The lists are live views that the layout replaces in place,
/// so a host that draws the arrangement redraws it after each <see cref="EditorLayout.Changed"/> and copies a list
/// before it changes the layout while it reads it.
/// </para>
/// </remarks>
public sealed class EditorSplit : EditorLayoutNode
{
	internal EditorSplit(EditorSplitOrientation orientation)
	{
		Orientation = orientation;
		Children = new ReadOnlyCollection<EditorLayoutNode>(ChildList);
		Sizes = new ReadOnlyCollection<double>(SizeList);
	}

	/// <summary>Whether the children are columns or rows.</summary>
	public EditorSplitOrientation Orientation { get; }

	/// <summary>The children from left to right for columns and from top to bottom for rows.</summary>
	public IReadOnlyList<EditorLayoutNode> Children { get; }

	/// <summary>
	/// The share of the split that each child takes, in the order of <see cref="Children"/>, which sum to 1.
	/// </summary>
	public IReadOnlyList<double> Sizes { get; }

	internal List<EditorLayoutNode> ChildList { get; } = [];

	internal List<double> SizeList { get; } = [];
}
