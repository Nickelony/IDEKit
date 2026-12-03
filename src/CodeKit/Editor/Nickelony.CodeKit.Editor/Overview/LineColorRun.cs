using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.CodeKit.Editor.Overview;

/// <summary>A run of characters of one line that a code minimap paints in one color.</summary>
/// <param name="StartCharacter">The zero-based index of the first character of the run in its line.</param>
/// <param name="Length">The number of characters in the run.</param>
/// <param name="Color">The color of the run.</param>
public readonly record struct LineColorRun(int StartCharacter, int Length, ArgbColor Color);
