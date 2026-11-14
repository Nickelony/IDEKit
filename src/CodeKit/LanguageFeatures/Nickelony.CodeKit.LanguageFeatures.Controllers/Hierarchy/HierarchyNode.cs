using Nickelony.CodeKit.LanguageFeatures.Hierarchy;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Hierarchy;

/// <summary>
/// One row of a <see cref="HierarchyTree"/>: an item, the places where its parent calls it, and the children the tree loaded for it.
/// </summary>
/// <remarks>
/// A node holds no children until the tree expands it, and the tree asks the provider for them once. Instances belong to the tree that created them.
/// </remarks>
public sealed class HierarchyNode
{
	private IReadOnlyList<HierarchyNode>? _children;

	internal HierarchyNode(HierarchyNode? parent, HierarchyItem item, IReadOnlyList<TextPositionRange> callRanges)
	{
		Parent = parent;
		Item = item;
		CallRanges = callRanges;
		Depth = parent is null ? 0 : parent.Depth + 1;
	}

	/// <summary>The node this one is listed below, or <see langword="null"/> for a root.</summary>
	public HierarchyNode? Parent { get; }

	/// <summary>The symbol of the node.</summary>
	public HierarchyItem Item { get; }

	/// <summary>
	/// The ranges where the call between this node and its parent is made, which lie in the document of the caller of the two, and an empty list
	/// for a root and for a type hierarchy.
	/// </summary>
	public IReadOnlyList<TextPositionRange> CallRanges { get; }

	/// <summary>The number of parents above the node; a root has depth zero.</summary>
	public int Depth { get; }

	/// <summary>The children the tree loaded, or <see langword="null"/> until the first expansion has an answer.</summary>
	/// <remarks>
	/// An empty list means the provider answered and the item has nothing below it.
	/// </remarks>
	public IReadOnlyList<HierarchyNode>? Children
	{
		get => _children;
		internal set => _children = value;
	}

	/// <summary>Indicates whether the children of the node are shown.</summary>
	public bool IsExpanded { get; internal set; }

	/// <summary>Indicates whether the tree is waiting for the answer that lists the children.</summary>
	public bool IsLoading => PendingLoad is not null;

	internal Task<bool>? PendingLoad { get; set; }
}
