namespace Nickelony.CodeKit.Documents.Views.Layout;

/// <summary>A part of an <see cref="EditorAreaArrangement"/>: a group, or a split of nodes.</summary>
/// <remarks>
/// A group node sets <see cref="GroupId"/> and nothing else. A split node sets <see cref="Orientation"/>
/// and at least two <see cref="Children"/>, and may set <see cref="Sizes"/>.
/// </remarks>
public sealed record EditorArrangementNode
{
	/// <summary>The <see cref="EditorGroup.Id"/> of the group that a group node places.</summary>
	public string? GroupId { get; init; }

	/// <summary>How a split node stands its children.</summary>
	public EditorSplitOrientation? Orientation { get; init; }

	/// <summary>The children of a split node, in order.</summary>
	public IReadOnlyList<EditorArrangementNode>? Children { get; init; }

	/// <summary>
	/// The share of each child of a split node, positive and finite, which the layout scales to sum to 1;
	/// <see langword="null"/> for equal shares.
	/// </summary>
	public IReadOnlyList<double>? Sizes { get; init; }
}
