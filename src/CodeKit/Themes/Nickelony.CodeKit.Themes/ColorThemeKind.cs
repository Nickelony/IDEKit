namespace Nickelony.CodeKit.Themes;

/// <summary>
/// The kind of a color theme: the <c>type</c> of its file, which also chooses the colors that the file leaves out.
/// </summary>
/// <remarks>
/// A high-contrast kind takes the colors of its dark or light kind for a key the file leaves out, because the contrast
/// of a theme follows the operating system, which a host selects through the theme variants of its toolkit.
/// </remarks>
public enum ColorThemeKind
{
	/// <summary>A dark theme, the <c>dark</c> type of a file, and the kind of a file that names none.</summary>
	Dark,

	/// <summary>A light theme, the <c>light</c> type of a file.</summary>
	Light,

	/// <summary>A high-contrast theme on a dark background, the <c>hc</c> type of a file.</summary>
	HighContrast,

	/// <summary>A high-contrast theme on a light background, the <c>hcLight</c> type of a file.</summary>
	HighContrastLight,
}
