using System.ComponentModel;
using System.Text.Json.Serialization;

namespace Nickelony.Toolkit.EditorGroups;

/// <summary>A part of an <see cref="EditorAreaArrangement"/>: a group, or a split of nodes.</summary>
/// <remarks>
/// A group node sets <see cref="GroupId"/> and nothing else. A split node sets <see cref="Orientation"/>
/// and at least two <see cref="Children"/>, and may set <see cref="Shares"/>.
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
	public IReadOnlyList<double>? Shares { get; init; }

	/// <summary>
	/// The former name of <see cref="Shares"/>, which a layout file saved before the rename still holds;
	/// <see cref="EditorLayout.Restore"/> reads it whenever it is present.
	/// A save never writes it.
	/// </summary>
	[EditorBrowsable(EditorBrowsableState.Never)]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public IReadOnlyList<double>? Sizes { get; init; }

	// What a restore reads: the shares that a file saved under the former name holds, or else the shares of this node.
	internal IReadOnlyList<double>? ReadShares() => Sizes ?? Shares;
}
