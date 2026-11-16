namespace Nickelony.CodeKit.Documents.Views.Layout;

/// <summary>Says how the children of an <see cref="EditorSplit"/> stand in relation to each other.</summary>
public enum EditorSplitOrientation
{
	/// <summary>The children stand side by side, from left to right.</summary>
	Columns = 1,

	/// <summary>The children stand one above the other, from top to bottom.</summary>
	Rows = 2,
}
