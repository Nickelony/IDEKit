namespace Nickelony.Samples;

/// <summary>What the query command that reads a selection answers: where it is and what it selects.</summary>
/// <param name="Path">The full path of the document.</param>
/// <param name="Offset">
/// The zero-based offset of the first selected character, which is the caret offset when nothing is selected.
/// </param>
/// <param name="Length">The number of selected UTF-16 code units; 0 when nothing is selected.</param>
/// <param name="CaretOffset">
/// The zero-based offset of the caret, which is the start or the end of the selection.
/// </param>
/// <param name="Start">The position of <paramref name="Offset"/>.</param>
/// <param name="End">The position of the end of the selection, which is exclusive.</param>
/// <param name="Text">The selected text, cut to the requested length.</param>
/// <param name="TextTruncated">Whether <paramref name="Text"/> is shorter than the selection.</param>
internal sealed record SelectionReading(
	string Path,
	int Offset,
	int Length,
	int CaretOffset,
	SamplePosition Start,
	SamplePosition End,
	string Text,
	bool TextTruncated
);
