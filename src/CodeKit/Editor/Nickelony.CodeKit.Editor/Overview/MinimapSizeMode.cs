namespace Nickelony.CodeKit.Editor.Overview;

/// <summary>Selects how much of its height a minimap uses for the lines of a document.</summary>
/// <remarks>
/// The set is closed because a minimap keeps the size of its lines, stretches to its height, or does so only
/// when the document is long.
/// </remarks>
public enum MinimapSizeMode
{
	/// <summary>
	/// Every line keeps its size, so a document taller than the minimap shows a window that scrolls with the editor.
	/// </summary>
	Proportional = 0,

	/// <summary>
	/// The whole document fits the height of the minimap: a long document shows every n-th line, and a short one
	/// spaces its lines out.
	/// </summary>
	Fill = 1,

	/// <summary>
	/// A document taller than the minimap shows every n-th line so that all of it fits, and a short document keeps
	/// the size of its lines, so the minimap is never larger than <see cref="Proportional"/>.
	/// </summary>
	Fit = 2,
}
