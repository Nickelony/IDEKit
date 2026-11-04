namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;

/// <summary>Finds the close brace of each braced snippet construct, scanning a range once however many constructs open in it.</summary>
/// <remarks>
/// <para>
/// A scan skips escaped characters, nested <c>${</c> constructs, and well-formed choice segments (whose text may contain <c>}</c>). It mirrors the
/// expansion path: a choice whose text is not terminated by <c>|}</c>, or that contains a <c>|</c> without a following <c>}</c>, is not a construct
/// and does not consume braces.
/// </para>
/// <para>
/// What the scan finds after a position does not depend on where the scan started, so one pass that opens at a construct also settles every
/// construct that opens inside it. The scanner keeps those answers per range, which turns the later ask for any of them into a lookup and keeps a
/// run of unterminated <c>${</c> before a trailing <c>}</c> from rescanning the rest of the snippet once for each.
/// </para>
/// </remarks>
internal sealed class SnippetConstructScanner(string snippet)
{
	private readonly Dictionary<(int ContentStartIndex, int EndIndex), ConstructEnd> _ends = [];

	/// <summary>Finds the close brace of the construct whose body starts at the supplied index.</summary>
	/// <param name="contentStartIndex">The index of the first construct body character.</param>
	/// <param name="endIndex">The exclusive end of the enclosing range.</param>
	/// <param name="hasCloseBrace">
	/// Receives whether the scanned range contains any <c>}</c> character, including characters that were skipped as escapes. When this value is
	/// <see langword="false"/>, no construct in the remainder of the range can close, so the caller can process the remainder in one pass.
	/// </param>
	/// <returns>The index of the matching close brace, or <c>-1</c> when the construct is unterminated.</returns>
	internal int FindEnd(int contentStartIndex, int endIndex, out bool hasCloseBrace)
	{
		if (!_ends.TryGetValue((contentStartIndex, endIndex), out ConstructEnd end))
		{
			Scan(contentStartIndex, endIndex);
			end = _ends[(contentStartIndex, endIndex)];
		}

		hasCloseBrace = end.HasCloseBrace;
		return end.CloseIndex;
	}

	/// <summary>Scans from a construct body to its close brace, or to the end of the range, and records the answer of every construct on the way.</summary>
	/// <param name="contentStartIndex">The index of the first body character of the construct the scan starts at.</param>
	/// <param name="endIndex">The exclusive end of the enclosing range.</param>
	private void Scan(int contentStartIndex, int endIndex)
	{
		// The body start of each construct that is open at the scan position, innermost last; the first entry is the construct the scan started at.
		List<int> open = [contentStartIndex];

		// The index of the last token that held a close brace. A construct that never closed saw one when that index lies inside its body.
		int lastCloseBraceIndex = -1;
		int index = contentStartIndex;

		while (index < endIndex)
		{
			if (SnippetSyntaxProbe.IsEscapeAt(snippet, index, endIndex))
			{
				if (SnippetSyntaxProbe.EscapesCloseBrace(snippet, index))
					lastCloseBraceIndex = index;

				index += 2;
				continue;
			}

			if (SnippetSyntaxProbe.IsBraceOpenAt(snippet, index, endIndex))
			{
				// A choice nested in the construct is skipped as a unit because its text may
				// contain '}' that must not count as a close brace.
				if (SnippetSyntaxProbe.IsChoiceHeadAt(snippet, contentStartIndex: index + 2, endIndex, out int digitEndIndex))
				{
					int terminatorIndex = FindChoiceTerminator(startIndex: digitEndIndex + 1, endIndex, hasCloseBrace: out bool choiceSawCloseBrace);

					if (choiceSawCloseBrace)
						lastCloseBraceIndex = index;

					if (terminatorIndex >= 0)
					{
						index = terminatorIndex + 2;
						continue;
					}

					// An unterminated choice is not a construct boundary: the '$' is plain text and
					// scanning resumes at the '{', mirroring the expansion path so both agree on
					// where the enclosing construct ends.
					index++;
					continue;
				}

				// A nested construct opens another level; a literal { is plain text.
				open.Add(index + 2);
				index += 2;
				continue;
			}

			if (snippet[index] == '}')
			{
				lastCloseBraceIndex = index;

				int closedContentStartIndex = open[^1];

				open.RemoveAt(open.Count - 1);
				_ends[(closedContentStartIndex, endIndex)] = new(index, HasCloseBrace: true);

				if (open.Count == 0)
					return;
			}

			index++;
		}

		foreach (int unterminatedContentStartIndex in open)
			_ends[(unterminatedContentStartIndex, endIndex)] = new(-1, HasCloseBrace: lastCloseBraceIndex >= unterminatedContentStartIndex);
	}

	/// <summary>
	/// Finds the <c>|</c> of the first unescaped <c>|}</c> terminator in a choice body. The expansion path rejects a choice whose first unescaped
	/// <c>|</c> is not followed by <c>}</c> as malformed, so this scan reports no terminator in that case as well.
	/// </summary>
	/// <param name="startIndex">The index of the first choice character.</param>
	/// <param name="endIndex">The exclusive end of the enclosing range.</param>
	/// <param name="hasCloseBrace">
	/// Receives whether the scanned range contains any <c>}</c> character, including characters that were skipped as escapes.
	/// </param>
	/// <returns>The index of the terminating <c>|</c>, or <c>-1</c> when the choice is unterminated.</returns>
	private int FindChoiceTerminator(int startIndex, int endIndex, out bool hasCloseBrace)
	{
		int index = startIndex;
		bool sawCloseBrace = false;

		while (index < endIndex)
		{
			if (SnippetSyntaxProbe.IsEscapeAt(snippet, index, endIndex))
			{
				if (SnippetSyntaxProbe.EscapesCloseBrace(snippet, index))
					sawCloseBrace = true;

				index += 2;
				continue;
			}

			if (snippet[index] == '|')
			{
				if (SnippetSyntaxProbe.IsChoiceTerminatorAt(snippet, index, endIndex))
				{
					hasCloseBrace = true;
					return index;
				}

				hasCloseBrace = sawCloseBrace;
				return -1;
			}

			if (snippet[index] == '}')
				sawCloseBrace = true;

			index++;
		}

		hasCloseBrace = sawCloseBrace;
		return -1;
	}

	private readonly record struct ConstructEnd(int CloseIndex, bool HasCloseBrace);
}
