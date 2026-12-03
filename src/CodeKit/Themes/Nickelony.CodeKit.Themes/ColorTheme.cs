using Nickelony.CodeKit.TextMate;
using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.CodeKit.ColorThemes;

/// <summary>
/// A color theme read from a file: its token rules, its semantic token styles and its colors keyed by theme
/// resource key.
/// </summary>
/// <param name="Name">
/// The <c>name</c> of the file, or the file name without its extension when the file has none, or an empty string.
/// </param>
/// <param name="Kind">
/// The kind that the host passed or the <c>type</c> of the file names, or else the kind that the luminance
/// of the editor background shows, which is <see cref="ColorThemeKind.Dark"/> when the file sets no background.
/// </param>
/// <param name="TokenTheme">
/// The TextMate rules of the <c>tokenColors</c> of the file, in the order that the file and its includes give them.
/// </param>
/// <param name="SemanticTokenStyles">
/// The styles of the <c>semanticTokenColors</c> of the file, which a host resolves a semantic token through.
/// </param>
/// <param name="Colors">The colors of the <c>colors</c> of the file, keyed by the name of a theme resource key.</param>
/// <remarks>
/// <para>
/// <see cref="Colors"/> holds the name of each theme resource key that the reader maps,
/// such as <c>EditorSurfaceBackground</c>, so a host writes each color to the resource of that name.
/// A key of the editor that the file leaves out holds the color of the Dark or the Light theme of the package
/// that owns the key, chosen by <see cref="Kind"/>. A key of the breadcrumb bar, the sticky scroll strip, the popups,
/// the inline decorations or the Markdown renderer is part of the map only when the file describes it, and a bar, a menu or a popup
/// is written whole, so a host that colors those surfaces itself keeps its colors under a theme that does not describe them. A color that the file writes with an alpha is composed
/// over the editor background when the surface it colors needs an opaque value, and keeps its alpha when the surface
/// draws over text.
/// </para>
/// <para>
/// The record compares its members by reference, as the compiler synthesizes the equality.
/// </para>
/// </remarks>
public sealed record ColorTheme(
	string Name,
	ColorThemeKind Kind,
	TextMateTokenTheme TokenTheme,
	SemanticTokenStyleSet SemanticTokenStyles,
	IReadOnlyDictionary<string, ArgbColor> Colors
);
