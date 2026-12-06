namespace Nickelony.Toolkit.EditorGroups;

/// <summary>Says how the children of an <see cref="EditorSplit"/> stand in relation to each other.</summary>
/// <remarks>
/// The set is closed because the children of a split stand in a row or in a column, so a <see langword="switch"/> over
/// it needs no default branch.
/// </remarks>
public enum EditorSplitOrientation
{
	/// <summary>The children stand side by side, from left to right.</summary>
	Columns = 1,

	/// <summary>The children stand one above the other, from top to bottom.</summary>
	Rows = 2,
}
