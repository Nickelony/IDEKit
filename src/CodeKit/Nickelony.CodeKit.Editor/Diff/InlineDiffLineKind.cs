namespace Nickelony.CodeKit.Editor.Diff;

/// <summary>Says where one line of an <see cref="InlineDiffDocument"/> came from.</summary>
public enum InlineDiffLineKind
{
	/// <summary>The line is in both texts.</summary>
	Unchanged = 0,

	/// <summary>The line is in the original text only.</summary>
	Removed = 1,

	/// <summary>The line is in the modified text only.</summary>
	Added = 2,
}
