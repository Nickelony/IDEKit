namespace Nickelony.Toolkit.TreeList;

/// <summary>What a row of the flattened list stands for.</summary>
/// <remarks>
/// The enum can grow as the list shows another kind of row, so a host that switches over it keeps a default branch.
/// </remarks>
public enum TreeListRowKind
{
	/// <summary>An item of the source.</summary>
	Item = 0,

	/// <summary>The row of a new item, where the user types the name.</summary>
	Placeholder = 1,

	/// <summary>The row below a node whose children are loading.</summary>
	Loading = 2,

	/// <summary>The row below a node whose children failed to load.</summary>
	Error = 3,
}
