namespace Nickelony.CodeKit.Editor.Overview;

/// <summary>Selects when a minimap shows the slider that marks the part of the document that the editor shows.</summary>
/// <remarks>The set is closed because the slider is always there or there only while the pointer is.</remarks>
public enum MinimapSliderVisibilityMode
{
	/// <summary>The slider shows whenever the minimap does.</summary>
	Always = 0,

	/// <summary>The slider shows while the pointer is over the minimap or a drag of the minimap runs.</summary>
	MouseOver = 1,
}
