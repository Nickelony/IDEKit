using Nickelony.Toolkit.FuzzyMatching;

namespace Nickelony.Toolkit.QuickPick;

/// <summary>Cuts the text of a row into the bold and plain runs that its highlight ranges mark, for a host that draws its own list.</summary>
public static class HighlightSplitter
{
	/// <summary>Cuts a text into runs at the edges of the highlight ranges, each run marked bold or not.</summary>
	/// <param name="text">The text to cut.</param>
	/// <param name="highlights">The ranges to draw bold, ascending, such as <see cref="QuickPickItem.LabelHighlights"/>.</param>
	/// <returns>The runs in order, which together hold the whole text. An empty text has no run.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="highlights"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A range that starts before the end of the previous one or runs past the end of the text is clamped, and a range that is empty after clamping
	/// adds no run.
	/// </remarks>
	public static IReadOnlyList<(string Text, bool IsBold)> Split(string text, IReadOnlyList<MatchRange> highlights)
	{
		ArgumentNullException.ThrowIfNull(text);
		ArgumentNullException.ThrowIfNull(highlights);

		List<(string Text, bool IsBold)> runs = [];
		int position = 0;

		foreach (MatchRange range in highlights)
		{
			int start = Math.Clamp(range.Offset, position, text.Length);
			int end = Math.Clamp(range.EndOffset, start, text.Length);

			if (start > position)
				runs.Add((text[position..start], false));

			if (end > start)
				runs.Add((text[start..end], true));

			position = end;
		}

		if (position < text.Length)
			runs.Add((text[position..], false));

		return runs;
	}
}
