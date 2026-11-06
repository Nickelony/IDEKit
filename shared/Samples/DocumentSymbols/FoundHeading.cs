using Nickelony.CodeKit.Text;

namespace Nickelony.Samples;

/// <summary>A heading that <see cref="MarkdownHeadingScanner"/> found in a Markdown text.</summary>
/// <param name="Level">The level of the heading, which is 1 for the largest.</param>
/// <param name="Name">The text of the heading without the marks around it.</param>
/// <param name="Range">The offsets of the whole heading, which covers both lines of a Setext heading.</param>
/// <param name="NameRange">The offsets of the line that holds the name.</param>
internal sealed record FoundHeading(int Level, string Name, TextRange Range, TextRange NameRange);
