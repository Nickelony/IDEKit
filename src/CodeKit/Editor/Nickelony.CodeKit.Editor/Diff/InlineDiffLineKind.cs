namespace Nickelony.CodeKit.Editor.Diff;

/// <summary>Says where one line of an <see cref="InlineDiffDocument"/> came from.</summary>
/// <remarks>
/// The set is closed because a line of the merged text is in both texts, only in the original, or only in the modified
/// text, so a <see langword="switch"/> over it needs no default branch.
/// </remarks>
public enum InlineDiffLineKind
{
	/// <summary>The line is in both texts.</summary>
	Unchanged = 0,

	/// <summary>The line is in the original text only.</summary>
	Removed = 1,

	/// <summary>The line is in the modified text only.</summary>
	Added = 2,
}
