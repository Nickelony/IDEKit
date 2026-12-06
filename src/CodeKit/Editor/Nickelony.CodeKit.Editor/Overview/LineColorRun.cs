using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.CodeKit.Editor.Overview;

/// <summary>A run of characters of one line that a code minimap paints in one color.</summary>
/// <param name="Range">
/// The characters of the run, as a range in UTF-16 code units of its line, whose offset is the zero-based index of the
/// first character of the run in that line, not in the whole document.
/// </param>
/// <param name="Color">The color of the run.</param>
public readonly record struct LineColorRun(TextRange Range, ArgbColor Color);
