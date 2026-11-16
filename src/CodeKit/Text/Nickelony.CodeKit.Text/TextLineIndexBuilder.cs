using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Text;

/// <summary>Builds the per-line start offsets and lengths for a text string.</summary>
/// <remarks>
/// Shared so every line-shaped consumer recognizes the same LF, CRLF, and lone CR terminators and exposes
/// consistent line shapes. An empty text yields a single empty line.
/// </remarks>
internal static class TextLineIndexBuilder
{
	/// <summary>Builds the ascending line start offsets and the line lengths for the supplied text.</summary>
	/// <param name="text">The text to split into lines.</param>
	/// <param name="mode">The mode whose terminators end a line.</param>
	/// <returns>The start offset and the length of each line, excluding line terminators.</returns>
	/// <remarks>
	/// The text is scanned once to count lines and once to fill exact-size arrays, so no list growth or array copying
	/// is needed.
	/// </remarks>
	internal static (int[] StartOffsets, int[] Lengths) Build(string text, LineTerminatorMode mode = LineTerminatorMode.Standard)
	{
		int lineCount = CountLines(text, mode);

		int[] startOffsets = new int[lineCount];
		int[] lengths = new int[lineCount];

		var enumerator = new TextLineEnumerator(text, mode);
		int index = 0;

		while (enumerator.MoveNext())
		{
			startOffsets[index] = enumerator.StartOffset;
			lengths[index] = enumerator.Content.Length;

			index++;
		}

		return (startOffsets, lengths);
	}

	/// <summary>Counts the lines in the supplied text.</summary>
	/// <param name="text">The text to count the lines of.</param>
	/// <param name="mode">The mode whose terminators end a line.</param>
	/// <returns>The number of logical lines.</returns>
	internal static int CountLines(string text, LineTerminatorMode mode = LineTerminatorMode.Standard)
	{
		int lineCount = 0;
		var enumerator = new TextLineEnumerator(text, mode);

		while (enumerator.MoveNext())
			lineCount++;

		return lineCount;
	}
}
