namespace Nickelony.CodeKit.Editor.Diff;

/// <summary>Selects how a diff view arranges the two texts.</summary>
/// <remarks>The set is closed because a diff view shows its two texts side by side or in one column.</remarks>
public enum DiffLayoutMode
{
	/// <summary>The original text on the left and the modified text on the right, each in its own editor.</summary>
	SideBySide = 0,

	/// <summary>
	/// One read-only editor that shows the modified text with the removed lines above the lines that replace them.
	/// </summary>
	Inline = 1,
}
