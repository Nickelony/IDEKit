namespace Nickelony.CodeKit.Editor.Overview;

/// <summary>Selects on which side of the text the minimap sits in the overview ruler that the host places beside it.</summary>
/// <remarks>The set is closed because the ruler sits at the right or at the left of the text.</remarks>
public enum MinimapSideMode
{
	/// <summary>
	/// The ruler sits at the right of the text: the minimap is at its left edge, next to the text, and the strip of marks
	/// at its right edge.
	/// </summary>
	Right = 0,

	/// <summary>
	/// The ruler sits at the left of the text: the strip of marks is at its left edge, and the minimap at its right edge,
	/// next to the text.
	/// </summary>
	Left = 1,
}
