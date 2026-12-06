using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.Output;

/// <summary>A link in a line of output: where it lies in the line, and where it leads.</summary>
/// <param name="Range">
/// The characters of the link, as a range in UTF-16 code units of the scanned line, whose offset is the zero-based
/// index of the first character of the link in that line, not in the whole output.
/// </param>
/// <param name="Target">The place the link leads to.</param>
public readonly record struct OutputLink(TextRange Range, OutputLinkTarget Target);
