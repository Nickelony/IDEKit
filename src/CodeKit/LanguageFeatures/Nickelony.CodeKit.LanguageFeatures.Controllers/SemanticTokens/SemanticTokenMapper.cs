using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.SemanticTokens;

/// <summary>
/// Maps semantic tokens through the changes made to a text, and drops the tokens that no change leaves naming
/// the same text.
/// </summary>
/// <remarks>
/// <para>
/// A change before the span moves it, and a change after it leaves it. A change that crosses
/// the span's boundary, replaces the whole span, or splits it drops it, because the token would name text that is gone.
/// A deletion inside the span shrinks it.
/// </para>
/// <para>
/// Text typed inside the span, or at its end,
/// extends it only when the change <see cref="TextChange.InsertsWordCharacters"/>, so the color follows a word
/// being typed and stops at the punctuation that ends it. Text typed at the start moves the span after the typed text.
/// </para>
/// </remarks>
public static class SemanticTokenMapper
{
	/// <summary>Carries a token set computed for an earlier version of a text through the changes made since.</summary>
	/// <param name="tokens">The tokens, whose ranges address the text as it was at <paramref name="version"/>.</param>
	/// <param name="version">
	/// The <see cref="ChangeTracker.Version"/> of <paramref name="changes"/> when the text matched the tokens.
	/// </param>
	/// <param name="changes">The changes of the text, which the host records as they happen.</param>
	/// <param name="textLength">The length of the text now.</param>
	/// <param name="maxChanges">
	/// The most changes since <paramref name="version"/> that the carry maps the tokens through.
	/// </param>
	/// <param name="carried">
	/// The tokens at the positions they have in the text now, which are <paramref name="tokens"/>
	/// themselves when no change was made since; an empty list when the set cannot be carried.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the tokens were carried; <see langword="false"/> when the tracker
	/// does not hold the changes since <paramref name="version"/>, or more than <paramref name="maxChanges"/>
	/// were made since, so the tokens wait for a fresh set.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="tokens"/> or <paramref name="changes"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="textLength"/> or <paramref name="maxChanges"/> is negative.
	/// </exception>
	/// <remarks>
	/// A token that a change since the version crosses is left out of <paramref name="carried"/>.
	/// The length of the text at the version follows from <paramref name="textLength"/> and the changes, so a token
	/// that reaches past that text is clipped as the colorizer clips it.
	/// </remarks>
	public static bool TryCarry(
		IReadOnlyList<SemanticToken> tokens,
		long version,
		ChangeTracker changes,
		int textLength,
		int maxChanges,
		out IReadOnlyList<SemanticToken> carried
	)
	{
		ArgumentNullException.ThrowIfNull(tokens);
		ArgumentNullException.ThrowIfNull(changes);

		ArgumentOutOfRangeException.ThrowIfNegative(textLength);
		ArgumentOutOfRangeException.ThrowIfNegative(maxChanges);

		carried = [];

		if (!changes.TryGetChangesSince(version, out IReadOnlyList<TextChange>? since) || since.Count > maxChanges)
			return false;

		if (since.Count == 0)
		{
			carried = tokens;
			return true;
		}

		long earlierLength = textLength;

		foreach (TextChange change in since)
			earlierLength -= change.InsertedLength - change.RemovedLength;

		if (earlierLength is < 0 or > int.MaxValue)
			return false;

		var set = new SemanticTokenSet(tokens, (int)earlierLength);

		foreach (TextChange change in since)
			set.Apply(change);

		carried = set.ToTokens();

		return true;
	}

	/// <summary>Moves a span through one change.</summary>
	/// <param name="start">The offset of the first character of the span, which the call moves.</param>
	/// <param name="end">The offset after the last character of the span, which the call moves.</param>
	/// <param name="change">The change, whose offset addresses the text the span addresses.</param>
	/// <returns>
	/// <see langword="true"/> when the span still names text, at the moved offsets; otherwise, <see langword="false"/>.
	/// </returns>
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
