namespace Nickelony.CodeKit.Editor.Diagnostics;

/// <summary>Identifies the shape of the line that underlines a diagnostic.</summary>
public enum UnderlineShapeKind
{
	/// <summary>A zig-zag wave along the bottom of the text.</summary>
	Squiggle = 0,

	/// <summary>A straight line along the bottom of the text, which a dashed pen turns into a dotted line.</summary>
	Straight = 1,
}
