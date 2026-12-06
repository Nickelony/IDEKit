namespace Nickelony.CodeKit.ColorThemes;

/// <summary>The kind of a color theme, which also chooses the colors that the file leaves out.</summary>
/// <remarks>
/// The kind that the host names wins. Otherwise, the <c>type</c> of the file decides,
/// and then the luminance of its <c>editor.background</c> does, which is dark when the file sets no background.
/// The luminance matters because the light themes that Visual Studio Code ships have no <c>type</c>:
/// the editor takes the kind from the <c>uiTheme</c> of the extension that contributes the file. A high-contrast kind
/// takes the colors of its dark or light kind for a key the file leaves out, because the contrast of a theme follows
/// the operating system, which a host selects through the theme variants of its toolkit.
/// The set is closed because a theme is dark or light, each in a normal and a high-contrast form, so a
/// <see langword="switch"/> over it needs no default branch.
/// </remarks>
public enum ColorThemeKind
{
	/// <summary>A dark theme, the <c>dark</c> type of a file.</summary>
	Dark,

	/// <summary>
	/// A light theme, the <c>light</c> type of a file, or the kind of a file with a light editor background.
	/// </summary>
	Light,

	/// <summary>A high-contrast theme on a dark background, the <c>hc</c> type of a file.</summary>
	HighContrast,

	/// <summary>A high-contrast theme on a light background, the <c>hcLight</c> type of a file.</summary>
	HighContrastLight,
}
