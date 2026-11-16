namespace Nickelony.Samples;

/// <summary>A place in a document as a query command reports it: a zero-based line and a zero-based column.</summary>
/// <param name="LineIndex">The zero-based index of the line, so the first line is 0.</param>
/// <param name="Character">
/// The zero-based number of UTF-16 code units from the start of the line, so the start of a line is 0.
/// </param>
internal sealed record SamplePosition(int LineIndex, int Character);
