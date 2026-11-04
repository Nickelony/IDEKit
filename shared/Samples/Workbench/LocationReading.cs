namespace Nickelony.Samples;

/// <summary>One place in a document as a command that lists matches or references reports it.</summary>
/// <param name="Path">The full path of the document.</param>
/// <param name="Offset">The zero-based offset of the first character of the range.</param>
/// <param name="Length">The number of UTF-16 code units the range covers; 0 marks a position.</param>
/// <param name="Start">The position of <paramref name="Offset"/>.</param>
/// <param name="End">The position of the end of the range, which is exclusive.</param>
/// <param name="Line">The text of the line that holds the start of the range, without the whitespace around it.</param>
internal sealed record LocationReading(string Path, int Offset, int Length, SamplePosition Start, SamplePosition End, string Line);
