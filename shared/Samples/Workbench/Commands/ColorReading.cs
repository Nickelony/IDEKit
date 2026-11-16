namespace Nickelony.Samples;

/// <summary>What the command that changes a color answers: the color it found and the ways to write it.</summary>
/// <param name="Path">The full path of the document.</param>
/// <param name="Offset">
/// The zero-based offset of the first character of the color, as the text was before the command.
/// </param>
/// <param name="Length">The number of UTF-16 code units of the color.</param>
/// <param name="Text">The text that stood for the color before the command.</param>
/// <param name="Presentations">The labels of the presentations, in the order the provider prefers.</param>
/// <param name="Applied">Whether the command wrote a presentation, as opposed to opening the list.</param>
internal sealed record ColorReading(string Path, int Offset, int Length, string Text, IReadOnlyList<string> Presentations, bool Applied);
