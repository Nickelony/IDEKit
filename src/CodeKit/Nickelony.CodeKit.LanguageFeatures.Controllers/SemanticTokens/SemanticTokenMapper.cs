using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.SemanticTokens;

/// <summary>
/// Maps the span of a semantic token through a change of the text, or drops it when the change leaves no span that names the same text.
/// </summary>
/// <remarks>
/// <para>
/// A change before the span moves it, and a change after it leaves it. A change that crosses the span's boundary, replaces the whole span,
/// or splits it drops it, because the token would name text that is gone. A deletion inside the span shrinks it.
/// </para>
/// <para>
/// Text typed inside the span, or at its end, extends it only when the change <see cref="TextChange.InsertsWordCharacters"/>, so the color follows
/// a word being typed and stops at the punctuation that ends it. Text typed at the start moves the span after the typed text.
/// </para>
/// </remarks>
internal static class SemanticTokenMapper
{
	/// <summary>Moves a span through one change.</summary>
	/// <param name="start">The offset of the first character of the span, which the call moves.</param>
	/// <param name="end">The offset after the last character of the span, which the call moves.</param>
	/// <param name="change">The change, whose offset addresses the text the span addresses.</param>
	/// <returns><see langword="true"/> when the span still names text, at the moved offsets; otherwise, <see langword="false"/>.</returns>
	internal static bool TryMap(ref int start, ref int end, TextChange change)
	{
		int removedEnd = change.Offset + change.RemovedLength;
		int delta = change.InsertedLength - change.RemovedLength;

		if (change.RemovedLength == 0)
			return TryMapInsertion(ref start, ref end, change);

		// The change ends where the span starts or before it, so the span moves with the text after the change.
		if (removedEnd <= start)
		{
			start += delta;
			end += delta;

			return true;
		}

		if (change.Offset >= end)
			return true;

		// The change overlaps the span; unless it lies inside the span, it crosses a boundary or covers the span.
		if (change.Offset < start || removedEnd > end || (change.Offset == start && removedEnd == end))
			return false;

		if (change.InsertedLength == 0 || change.InsertsWordCharacters)
		{
			end += delta;
			return true;
		}

		return false;
	}

	private static bool TryMapInsertion(ref int start, ref int end, TextChange change)
	{
		if (change.Offset <= start)
		{
			start += change.InsertedLength;
			end += change.InsertedLength;

			return true;
		}

		if (change.Offset > end || change.InsertedLength == 0)
			return true;

		if (change.InsertsWordCharacters)
		{
			end += change.InsertedLength;
			return true;
		}

		// Typing that is no word character leaves the span when it lands at the span's end, and splits the span when it lands inside.
		return change.Offset == end;
	}
}
