namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;

/// <summary>Finds the close brace of each braced snippet construct, reading a range once however many constructs open in it.</summary>
/// <remarks>
/// <para>
/// A scan skips escaped characters, nested <c>${</c> constructs, and well-formed choice segments (whose text may contain <c>}</c>).
/// It mirrors the expansion path: a choice whose text is not terminated by <c>|}</c>, or that contains a <c>|</c> without a following <c>}</c>,
/// is not a construct and does not consume braces. A digit run followed by <c>|</c> is a choice head whatever its value, so a construct that opens
/// with a head the expansion path cannot use as a choice is scanned past in the same way.
/// </para>
/// <para>
/// Where a construct closes depends only on the position its body starts at. The first ask about a range reads the range once, from its end
/// back to the asked position, and keeps the answer for every position on the way. The asks about the constructs of that range therefore cost time
/// linear in its length together, whichever position they name and whether or not a scan that answered an earlier ask passed it.
/// </para>
/// </remarks>
internal sealed class SnippetConstructScanner(string snippet)
{
	private readonly Dictionary<int, CloseIndexTable> _tables = [];

	/// <summary>Finds the close brace of the construct whose body starts at the supplied index.</summary>
	/// <param name="contentStartIndex">The index of the first construct body character, at most <paramref name="endIndex"/>.</param>
	/// <param name="endIndex">The exclusive end of the enclosing range.</param>
	/// <param name="hasCloseBrace">
	/// Receives whether the scanned range contains any <c>}</c> character, including characters that were skipped as escapes.
	/// When this value is <see langword="false"/>, no construct in the remainder of the range can close, so the caller need not ask
	/// about another one.
	/// </param>
	/// <returns>The index of the matching close brace, or <c>-1</c> when the construct is unterminated.</returns>
	internal int FindEnd(int contentStartIndex, int endIndex, out bool hasCloseBrace)
	{
		if (!_tables.TryGetValue(endIndex, out CloseIndexTable? table))
		{
			table = new(endIndex);
			_tables[endIndex] = table;
		}

		if (contentStartIndex < table.StartIndex)
			ReadBackTo(table, contentStartIndex);

		int closeIndex = table.CloseIndexAt(contentStartIndex);

		hasCloseBrace = closeIndex >= 0 || table.LastCloseBraceIndex >= contentStartIndex;
		return closeIndex;
	}

	/// <summary>Adds the answer of each position of a range below the lowest one already answered, down to the supplied index.</summary>
	/// <param name="table">The table of the range to extend.</param>
	/// <param name="startIndex">The lowest index to answer.</param>
	private void ReadBackTo(CloseIndexTable table, int startIndex)
	{
		for (int index = table.StartIndex - 1; index >= startIndex; index--)
		{
			if (table.LastCloseBraceIndex < 0 && snippet[index] == '}')
				table.LastCloseBraceIndex = index;

			table.Add(FindEndAt(table, index));
		}
	}

	/// <summary>
	/// Finds where the scan that starts at a position reaches the first close brace that no construct opened after that position owns.
	/// </summary>
	/// <param name="table">The table of the range, which already holds the answer of every position after <paramref name="index"/>.</param>
	/// <param name="index">The position the scan starts at.</param>
	/// <returns>The index of that close brace, or <c>-1</c> when the scan reaches the end of the range without one.</returns>
	private int FindEndAt(CloseIndexTable table, int index)
	{
		int endIndex = table.EndIndex;

		if (SnippetSyntaxProbe.IsEscapeAt(snippet, index, endIndex))
			return table.CloseIndexAt(index + 2);

		if (SnippetSyntaxProbe.IsBraceOpenAt(snippet, index, endIndex))
		{
			// A choice nested in the construct is skipped as a unit because its text may
			// contain '}' that must not count as a close brace.
			if (SnippetSyntaxProbe.IsChoiceHeadAt(snippet, contentStartIndex: index + 2, endIndex, out int digitEndIndex))
			{
				int terminatorIndex = FindChoiceTerminator(startIndex: digitEndIndex + 1, endIndex);

				// An unterminated choice is not a construct boundary: the '$' is plain text and
				// scanning resumes at the '{', mirroring the expansion path so both agree on
				// where the enclosing construct ends.
				return table.CloseIndexAt(terminatorIndex >= 0 ? terminatorIndex + 2 : index + 1);
			}

			// A nested construct opens another level; the scan goes on after its close brace.
			int nestedCloseIndex = table.CloseIndexAt(index + 2);

			return nestedCloseIndex < 0 ? -1 : table.CloseIndexAt(nestedCloseIndex + 1);
		}

		return snippet[index] == '}' ? index : table.CloseIndexAt(index + 1);
	}

	/// <summary>
	/// Finds the <c>|</c> of the first unescaped <c>|}</c> terminator in a choice body. The expansion path rejects a choice whose first unescaped
	/// <c>|</c> is not followed by <c>}</c> as malformed, so this scan reports no terminator in that case as well.
	/// </summary>
	/// <param name="startIndex">The index of the first choice character.</param>
	/// <param name="endIndex">The exclusive end of the enclosing range.</param>
	/// <returns>The index of the terminating <c>|</c>, or <c>-1</c> when the choice is unterminated.</returns>
	private int FindChoiceTerminator(int startIndex, int endIndex)
	{
		int index = startIndex;

		while (index < endIndex)
		{
			if (SnippetSyntaxProbe.IsEscapeAt(snippet, index, endIndex))
			{
				index += 2;
				continue;
			}

			if (snippet[index] == '|')
				return SnippetSyntaxProbe.IsChoiceTerminatorAt(snippet, index, endIndex) ? index : -1;

			index++;
		}

		return -1;
	}

	/// <summary>
	/// The close brace of the scan that starts at each position of a range, from the lowest position read so far to the end of the range.
	/// </summary>
	/// <param name="endIndex">The exclusive end of the range.</param>
	private sealed class CloseIndexTable(int endIndex)
	{
		// The answer of the position endIndex - k is at k, so reading further down the range appends. The end itself starts no construct.
		private readonly List<int> _closeIndexes = [-1];

		internal int EndIndex => endIndex;

		internal int StartIndex => endIndex - _closeIndexes.Count + 1;

		/// <summary>Gets the index of the last <c>}</c> character at or after <see cref="StartIndex"/>, or <c>-1</c> when there is none.</summary>
		internal int LastCloseBraceIndex { get; set; } = -1;

		internal int CloseIndexAt(int index) => _closeIndexes[endIndex - index];

		internal void Add(int closeIndex) => _closeIndexes.Add(closeIndex);
	}
}
