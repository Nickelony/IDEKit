namespace Nickelony.CodeKit.Documents.Views.Tabs;

/// <summary>Two parts of an editor area side by side or one above the other, which a host lays out as a pair of panes.</summary>
/// <remarks>
/// The layout replaces a split when a group splits or closes, so a host that draws the arrangement redraws
/// it after each <see cref="EditorLayout.Changed"/>.
/// </remarks>
public sealed class EditorSplit : EditorLayoutNode
{
	internal EditorSplit(EditorSplitKind kind, EditorLayoutNode first, EditorLayoutNode second)
	{
		Kind = kind;
		First = first;
		Second = second;
	}

	/// <summary>Whether the parts are columns (<see cref="EditorSplitKind.Right"/>) or rows (<see cref="EditorSplitKind.Down"/>).</summary>
	public EditorSplitKind Kind { get; }

	/// <summary>The left part of a pair of columns, or the upper part of a pair of rows.</summary>
	public EditorLayoutNode First { get; internal set; }

	/// <summary>The right part of a pair of columns, or the lower part of a pair of rows.</summary>
	public EditorLayoutNode Second { get; internal set; }
}
