namespace Nickelony.CodeKit.Editor.Diff;

/// <summary>Names what the icon of a hunk in a diff view does.</summary>
/// <remarks>
/// The enum can grow as a diff view offers another action on a hunk, so a host that switches over it keeps a default
/// branch.
/// </remarks>
public enum DiffHunkActionKind
{
	/// <summary>Copies the modified lines of the hunk into the original text.</summary>
	Stage,

	/// <summary>Gives the lines of the hunk their original text back in the modified text.</summary>
	Revert,
}
