namespace Nickelony.CodeKit.Documents.Views.Tabs;

/// <summary>A part of the arrangement of an editor area: one <see cref="EditorGroup"/>, or an <see cref="EditorSplit"/> of two parts.</summary>
public abstract class EditorLayoutNode
{
	private protected EditorLayoutNode() { }

	/// <summary>The split that holds the node, or <see langword="null"/> for the root of the arrangement.</summary>
	public EditorSplit? Parent { get; internal set; }
}
