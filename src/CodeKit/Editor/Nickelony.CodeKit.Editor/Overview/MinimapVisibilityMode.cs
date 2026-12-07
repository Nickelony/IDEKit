namespace Nickelony.CodeKit.Editor.Overview;

/// <summary>Selects whether a minimap hides when its editor is narrow.</summary>
/// <remarks>The set is closed because a minimap either hides in a narrow editor or stays.</remarks>
public enum MinimapVisibilityMode
{
	/// <summary>
	/// The minimap shrinks with a narrow editor and hides when the editor leaves it fewer than 24 pixels of width.
	/// </summary>
	Automatic = 0,

	/// <summary>The minimap stays at 24 pixels, or at what the editor can spare, whatever its width.</summary>
	Always = 1,
}
