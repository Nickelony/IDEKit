using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.CodeKit.ColorThemes;

/// <summary>
/// One theme resource key, the keys of a theme file that color it, and its colors in the Dark and Light themes.
/// </summary>
/// <param name="Key">The name of the theme resource key.</param>
/// <param name="Sources">
/// The keys of the file that color it, in order of preference; the first that the file sets wins.
/// </param>
/// <param name="Dark">The color of the key in the Dark theme of its package.</param>
/// <param name="Light">The color of the key in the Light theme of its package.</param>
/// <param name="KeepAlpha">
/// Whether a color of the file keeps its alpha; otherwise, a color with an alpha is composed
/// over the editor background.
/// </param>
/// <param name="OnlyWhenNamed">
/// Whether the key is part of the result only when the file describes it or its surface, so a file that leaves it out
/// does not replace the color that a host maps to the surface. <paramref name="Dark"/> and <paramref name="Light"/>
/// then only state the values of the theme files, which a guard compares and which the reader never returns.
/// </param>
internal sealed record ColorMapEntry(string Key, string[] Sources, ArgbColor Dark, ArgbColor Light, bool KeepAlpha, bool OnlyWhenNamed = false);
