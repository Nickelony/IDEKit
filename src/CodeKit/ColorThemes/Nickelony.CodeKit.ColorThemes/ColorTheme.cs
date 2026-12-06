using System.Collections.ObjectModel;
using Nickelony.CodeKit.TextMate;
using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.CodeKit.ColorThemes;

/// <summary>
/// A color theme read from a file: its token rules, its semantic token styles, its colors keyed by theme
/// resource key, and the raw workbench colors of the file.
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
/// <param name="EditorColors">
/// The colors of the editor, resolved from the <c>colors</c> of the file and keyed by the name of a theme resource key.
/// </param>
/// <remarks>
/// <para>
/// <see cref="EditorColors"/> holds the name of each theme resource key that the reader maps,
/// such as <c>EditorSurfaceBackground</c>, so a host writes each color to the resource of that name.
/// A key of the editor that the file leaves out holds the color of the Dark or the Light theme of the package
/// that owns the key, chosen by <see cref="Kind"/>. A key of the breadcrumb bar, the sticky scroll strip, the popups,
/// the inline decorations or the Markdown renderer is part of the map only when the file describes it, and a bar, a menu or a popup
/// is written whole, so a host that colors those surfaces itself keeps its colors under a theme that does not describe them. A color that the file writes with an alpha is composed
/// over the editor background when the surface it colors needs an opaque value, and keeps its alpha when the surface
/// draws over text.
/// </para>
/// <para>
/// <see cref="WorkbenchColors"/> holds the other half of the same <c>colors</c> of the file: every entry that parses as a
/// color, keyed by the key of Visual Studio Code exactly as the file writes it, such as <c>list.hoverBackground</c>,
/// whether or not an editor surface reads it.
/// <see cref="EditorColors"/> is the editor's own map, resolved and composed;
/// <see cref="WorkbenchColors"/> is the raw map, for a host that themes its own shell from the same file.
/// </para>
/// <para>
/// The record equality is the one the compiler synthesizes: <see cref="Name"/> and <see cref="Kind"/>
/// compare by value, <see cref="SemanticTokenStyles"/>, <see cref="EditorColors"/>,
/// and <see cref="WorkbenchColors"/> by reference, and <see cref="TokenTheme"/> by its own record equality,
/// which compares its rules by reference. Two themes read from the same file are therefore not equal.
/// </para>
/// </remarks>
public sealed record ColorTheme(
	string Name,
	ColorThemeKind Kind,
	TextMateTokenTheme TokenTheme,
	SemanticTokenStyleSet SemanticTokenStyles,
	IReadOnlyDictionary<string, ArgbColor> EditorColors
)
{
	private static readonly IReadOnlyDictionary<string, ArgbColor> s_noWorkbenchColors = new ReadOnlyDictionary<string, ArgbColor>(
		new Dictionary<string, ArgbColor>(StringComparer.Ordinal)
	);

	private readonly IReadOnlyDictionary<string, ArgbColor> _workbenchColors = s_noWorkbenchColors;

	/// <summary>
	/// The <c>colors</c> of the file as written, keyed by the key of Visual Studio Code, such as <c>list.hoverBackground</c>,
	/// or an empty dictionary when the theme was built by hand and not by <see cref="ColorThemeReader"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The map holds the file merged with the files it includes, and the including file wins a key. Each value is parsed as
	/// the file writes it, so a value with an alpha keeps the alpha and is not composed over any background. An entry
	/// whose value is no color is left out. The keys compare by their ordinal spelling.
	/// </para>
	/// <para>
	/// The property is not a positional parameter, so the constructor and <c>Deconstruct</c> keep their shape. It is
	/// never <see langword="null"/>: a theme that is built by hand holds one shared empty dictionary.
	/// </para>
	/// </remarks>
	/// <exception cref="ArgumentNullException">The assigned dictionary is <see langword="null"/>.</exception>
	public IReadOnlyDictionary<string, ArgbColor> WorkbenchColors
	{
		get => _workbenchColors;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_workbenchColors = value;
		}
	}
}
