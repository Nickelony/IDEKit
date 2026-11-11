namespace Nickelony.Toolkit.TreeList;

/// <summary>Which edit the inline box serves.</summary>
public enum TreeListEditKind
{
	/// <summary>The box renames an existing item.</summary>
	Rename = 0,

	/// <summary>The box names a new item on a placeholder row.</summary>
	Create = 1,
}
