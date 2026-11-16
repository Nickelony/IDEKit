namespace Nickelony.CodeKit.Documents.Views.Layout;

/// <summary>
/// A part of the arrangement of an editor area: one <see cref="EditorGroup"/>, or an <see cref="EditorSplit"/> of two
/// or more parts.
/// </summary>
public abstract class EditorLayoutNode
{
	private protected EditorLayoutNode() { }

	/// <summary>The split that holds the node, or <see langword="null"/> for the root of its area.</summary>
	public EditorSplit? Parent { get; internal set; }
}
