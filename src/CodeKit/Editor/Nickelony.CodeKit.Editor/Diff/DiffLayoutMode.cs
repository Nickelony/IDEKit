namespace Nickelony.CodeKit.Editor.Diff;

/// <summary>Selects how a diff view arranges the two texts.</summary>
public enum DiffLayoutMode
{
	/// <summary>The original text on the left and the modified text on the right, each in its own editor.</summary>
	SideBySide = 0,

	/// <summary>
	/// One read-only editor that shows the modified text with the removed lines above the lines that replace them.
	/// </summary>
	Inline = 1,
}
