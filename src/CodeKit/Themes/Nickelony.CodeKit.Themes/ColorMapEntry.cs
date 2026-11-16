using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.CodeKit.Themes;

/// <summary>
/// One theme resource key, the keys of a theme file that color it, and its colors in the Dark and Light themes.
/// </summary>
/// <param name="Key">The name of the theme resource key.</param>
/// <param name="Sources">
/// The keys of the file that color it, in order of preference; the first that the file sets wins.
/// </param>
/// <param name="Dark">The color of the key in the Dark theme of its package.</param>
/// <param name="Light">The color of the key in the Light theme of its package.</param>
/// <param name="KeepsAlpha">
/// Whether a color of the file keeps its alpha; otherwise, a color with an alpha is composed
/// over the editor background.
/// </param>
internal sealed record ColorMapEntry(string Key, string[] Sources, ArgbColor Dark, ArgbColor Light, bool KeepsAlpha);
