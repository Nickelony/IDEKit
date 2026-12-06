namespace Nickelony.Toolkit.FileOperations;

/// <summary>What happens to an item that would land on an existing one.</summary>
/// <remarks>
/// The enum can grow as the operations learn another way to settle a conflict, and an existing value keeps its meaning.
/// </remarks>
public enum FileConflictPolicy
{
	/// <summary>
	/// The item lands beside the existing one under the next free name of "name copy.ext", "name copy 2.ext".
	/// </summary>
	KeepBoth = 0,

	/// <summary>The item stays where it was.</summary>
	Skip = 1,

	/// <summary>
	/// The existing item is replaced, and a replaced folder keeps nothing of its old content, for a copy as for a move;
	/// the operation cannot be undone.
	/// </summary>
	Overwrite = 2,

	/// <summary>The whole operation is canceled before anything changes.</summary>
	Cancel = 3,
}
