namespace Nickelony.CodeKit.Editor.Overview;

/// <summary>Selects whether a minimap hides when its editor is narrow.</summary>
/// <remarks>The set is closed because a minimap either hides in a narrow editor or stays.</remarks>
public enum MinimapVisibilityMode
{
	/// <summary>
	/// The minimap shrinks with a narrow editor and hides when the editor leaves it too few columns to paint.
	/// </summary>
	Automatic = 0,

	/// <summary>The minimap stays at the fewest columns it paints, whatever the width of the editor.</summary>
	Always = 1,
}
