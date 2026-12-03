namespace Nickelony.Toolkit.TreeList;

/// <summary>What a source reports to the controller.</summary>
public enum TreeListChangeKind
{
	/// <summary>
	/// The whole tree changed; the controller reloads the roots and keeps the state of the keys that survive.
	/// </summary>
	Reset = 0,

	/// <summary>
	/// The children of one item changed; the controller reloads them and keeps the state of the keys that survive.
	/// </summary>
	Invalidated = 1,

	/// <summary>
	/// An item got a new key, as a rename does; its expand state, selection and current row follow the new key.
	/// </summary>
	Replaced = 2,
}
