namespace Nickelony.CodeKit.Editor.Output;

/// <summary>A link in a line of output: where it starts in the line, how long it is, and where it leads.</summary>
/// <param name="Start">The zero-based index of the first character of the link in the line.</param>
/// <param name="Length">The number of characters of the link.</param>
/// <param name="Target">The place the link leads to.</param>
public readonly record struct OutputLink(int Start, int Length, OutputLinkTarget Target);
