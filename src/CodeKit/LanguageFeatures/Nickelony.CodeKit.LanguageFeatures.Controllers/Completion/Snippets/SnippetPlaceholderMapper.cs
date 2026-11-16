using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;

/// <summary>
/// Carries the placeholders of an expanded snippet through a rewrite of its text, so a host that rewrites the text
/// keeps the tabstops.
/// </summary>
/// <remarks>
/// The mapper compares the two texts and moves each edge of a placeholder through the changes it finds.
/// Text inserted at the start of a placeholder stays in front of it, and text inserted at its end
/// stays behind it. A placeholder whose own text the rewrite changes keeps its edges around the new text.
/// </remarks>
public static class SnippetPlaceholderMapper
{
	/// <summary>Maps the placeholders of <paramref name="oldText"/> to <paramref name="newText"/>.</summary>
	/// <param name="placeholders">The placeholders, whose ranges address <paramref name="oldText"/>.</param>
	/// <param name="oldText">The text that the placeholders describe.</param>
	/// <param name="newText">The text that replaces it.</param>
	/// <returns>
	/// The placeholders in the order of <paramref name="placeholders"/>,
	/// with ranges that address <paramref name="newText"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="placeholders"/>, <paramref name="oldText"/> or <paramref name="newText"/>
	/// is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">A placeholder lies outside <paramref name="oldText"/>.</exception>
	public static IReadOnlyList<SnippetPlaceholder> Map(IReadOnlyList<SnippetPlaceholder> placeholders, string oldText, string newText)
	{
		ArgumentNullException.ThrowIfNull(placeholders);
		ArgumentNullException.ThrowIfNull(oldText);
		ArgumentNullException.ThrowIfNull(newText);

		if (string.Equals(oldText, newText, StringComparison.Ordinal))
			return placeholders;

		IReadOnlyList<TextIncrementalEdit> edits = TextIncrementalEditCalculator.ComputeHunkEdits(oldText, newText);
		var mapped = new List<SnippetPlaceholder>(placeholders.Count);

		foreach (SnippetPlaceholder placeholder in placeholders)
		{
			TextOffsetValidation.ValidateRange(
				textLength: oldText.Length,
				range: placeholder.Range,
				parameterName: nameof(placeholders),
				rangeDescription: "placeholder"
			);

			int start = MapOffset(placeholder.Range.Offset, edits, movesAfterInsertion: true);
			int end = MapOffset(placeholder.Range.EndOffset, edits, movesAfterInsertion: false);

			// An empty placeholder at an insertion lies behind it, so its start and end agree there.
			mapped.Add(placeholder with { Range = TextRange.FromBounds(start, Math.Max(start, end)) });
		}

		return mapped;
	}

	private static int MapOffset(int offset, IReadOnlyList<TextIncrementalEdit> edits, bool movesAfterInsertion)
	{
		int shift = 0;

		foreach (TextIncrementalEdit edit in edits)
		{
			int start = edit.Range.Offset;
			int end = edit.Range.EndOffset;

			bool isInsertion = edit.Range.Length == 0;

			// A placeholder that starts where replaced text ends lies behind the new text.
			if (offset > end || (offset == end && !isInsertion && movesAfterInsertion))
			{
				shift += edit.NewText.Length - edit.Range.Length;
				continue;
			}

			// A placeholder that ends where replaced text starts lies in front of the new text.
			if (offset < start || (offset == start && !isInsertion && !movesAfterInsertion))
				break;

			// The offset lies inside the replaced text or at an insertion. A placeholder holds the new text that replaces text it held, so its
			// start stands before the new text and its end after it, and an insertion at an edge stays outside.
			bool isAfterNewText = isInsertion ? movesAfterInsertion : !movesAfterInsertion;

			return start + shift + (isAfterNewText ? edit.NewText.Length : 0);
		}

		return offset + shift;
	}
}
