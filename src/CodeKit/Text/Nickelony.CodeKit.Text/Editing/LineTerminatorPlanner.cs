using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Text.Editing;

/// <summary>Plans the edits that give every line terminator of a snapshot one terminator.</summary>
/// <remarks>
/// An edit replaces one line terminator and nothing else, so the content of the lines never changes.
/// A terminator that already is the requested one gets no edit, and a plan for a snapshot that needs no change is empty. LF,
/// CRLF and lone CR are line terminators, and CRLF counts as one.
/// </remarks>
public static class LineTerminatorPlanner
{
	/// <summary>Plans the replacement of every line terminator that differs from <paramref name="terminator"/>.</summary>
	/// <param name="snapshot">The text to plan against.</param>
	/// <param name="terminator">The terminator that every line terminator takes.</param>
	/// <returns>One edit per line terminator of another kind, in text order.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="terminator"/> is not a defined terminator.</exception>
	public static IReadOnlyList<TextIncrementalEdit> PlanConversion(ITextSnapshot snapshot, LineTerminator terminator)
	{
		ArgumentNullException.ThrowIfNull(snapshot);

		string text = LineTerminatorOperations.GetText(terminator);

		List<TextIncrementalEdit> edits = [];

		foreach (ITextLine line in snapshot.Lines)
		{
			int length = LineTerminatorProbe.GetTerminatorLength(snapshot, line.EndOffset);

			if (length == 0 || IsTerminator(snapshot, offset: line.EndOffset, length, text))
				continue;

			edits.Add(new TextIncrementalEdit(new TextRange(line.EndOffset, length), text));
		}

		return edits;
	}

	private static bool IsTerminator(ITextSnapshot snapshot, int offset, int length, string terminator)
	{
		if (length != terminator.Length)
			return false;

		for (int index = 0; index < length; index++)
		{
			if (snapshot.GetCharAt(offset + index) != terminator[index])
				return false;
		}

		return true;
	}
}
