namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;

/// <summary>
/// Finds the close brace of each braced snippet construct, reading a range once however many constructs open in it.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A scan skips escaped characters, nested <c>${</c> constructs, and well-formed choice segments,
/// whose text may contain <c>}</c>.
/// </description>
/// </item>
/// <item>
/// <description>
/// It mirrors the expansion path. A choice whose text is not terminated by <c>|}</c>, or that contains a <c>|</c>
/// without a following <c>}</c>, is not a construct and does not consume braces. A digit run followed by <c>|</c>
/// is a choice head whatever its value, so a construct that opens with a head the expansion path cannot use as a choice
/// is scanned past in the same way.
/// </description>
/// </item>
/// <item>
/// <description>
/// A body that opens with a variable name or a digit run and then <c>/</c> is a transform. It closes at the first
/// <c>}</c> after the regular expression, the format and the options, which are cut at the first two unescaped slashes.
/// So a <c>}</c> in the regular expression, such as the quantifier of <c>\d{2}</c>, does not close it.
/// </description>
/// </item>
/// <item>
/// <description>
/// The format skips nested constructs. A transform without a part, or with a character other than a letter,
/// digit or underscore in its options, is scanned like any other body.
/// </description>
/// </item>
/// </list>
/// <para>
/// Where a construct closes depends only on the position its body starts at. The first ask
/// about a range reads the range once, from its end back to the asked position, and keeps the answer for every position
/// on the way. The asks about the constructs of that range therefore cost time linear in its length together,
/// whichever position they name and whether or not a scan that answered an earlier ask passed it.
/// </para>
/// </remarks>
internal sealed class SnippetConstructScanner(string snippet)
{
	private readonly Dictionary<int, CloseIndexTable> _tables = [];

	/// <summary>Finds the close brace of the construct whose body starts at the supplied index.</summary>
	/// <param name="contentStartIndex">
	/// The index of the first construct body character, at most <paramref name="endIndex"/>.
	/// </param>
	/// <param name="endIndex">The exclusive end of the enclosing range.</param>
	/// <param name="hasCloseBrace">
	/// Receives whether the scanned range contains any <c>}</c> character,
	/// including characters that were skipped as escapes. When this value is <see langword="false"/>,
	/// no construct in the remainder of the range can close, so the caller need not ask about another one.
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

		int closeIndex = FindBodyEnd(table, contentStartIndex);

		hasCloseBrace = closeIndex >= 0 || table.LastCloseBraceIndex >= contentStartIndex;
		return closeIndex;
	}

	/// <summary>
	/// Adds the answer of each position of a range below the lowest one already answered, down to the supplied index.
	/// </summary>
	/// <param name="table">The table of the range to extend.</param>
	/// <param name="startIndex">The lowest index to answer.</param>
	private void ReadBackTo(CloseIndexTable table, int startIndex)
	{
		for (int index = table.StartIndex - 1; index >= startIndex; index--)
		{
			if (table.LastCloseBraceIndex < 0 && snippet[index] == '}')
				table.LastCloseBraceIndex = index;

			table.Add(EntryAt(table, index));
		}
	}

	/// <summary>
	/// Finds where the construct whose body starts at a position closes: as a transform when the body opens
	/// one that is well formed, otherwise as a plain body.
	/// </summary>
	/// <param name="table">
	/// The table of the range, which already holds the answer of every position
	/// from <paramref name="bodyStartIndex"/> on.
	/// </param>
	/// <param name="bodyStartIndex">The index of the first body character.</param>
	/// <returns>The index of the close brace, or <c>-1</c> when the construct is unterminated.</returns>
	private int FindBodyEnd(CloseIndexTable table, int bodyStartIndex)
	{
		if (SnippetSyntaxProbe.TryReadTransformHead(snippet, contentStartIndex: bodyStartIndex, endIndex: table.EndIndex, out int regexStartIndex))
		{
			int transformCloseIndex = table.At(regexStartIndex).InRegex;

			if (transformCloseIndex >= 0)
				return transformCloseIndex;
		}

		return table.At(bodyStartIndex).Plain;
	}

	/// <summary>
	/// Finds where the scan continues after the <c>${</c> at a position, which is past the construct it opens.
	/// </summary>
	/// <param name="table">
	/// The table of the range, which already holds the answer of every position after <paramref name="index"/>.
	/// </param>
	/// <param name="index">The index of the <c>$</c>.</param>
	/// <returns>
	/// The index the scan continues at, or <c>-1</c> when the construct is unterminated, so nothing after it can close
	/// an enclosing one.
	/// </returns>
	private int FindContinuation(CloseIndexTable table, int index)
	{
		int endIndex = table.EndIndex;

		// A choice nested in the construct is skipped as a unit because its text may
		// contain '}' that must not count as a close brace.
		if (SnippetSyntaxProbe.IsChoiceHeadAt(snippet, contentStartIndex: index + 2, endIndex, out int digitEndIndex))
		{
			int terminatorIndex = FindChoiceTerminator(startIndex: digitEndIndex + 1, endIndex);

			// An unterminated choice is not a construct boundary: the '$' is plain text and
			// scanning resumes at the '{', mirroring the expansion path so both agree on
			// where the enclosing construct ends.
			return terminatorIndex >= 0 ? terminatorIndex + 2 : index + 1;
		}

		// A nested construct opens another level; the scan goes on after its close brace.
		int nestedCloseIndex = FindBodyEnd(table, index + 2);

		return nestedCloseIndex < 0 ? -1 : nestedCloseIndex + 1;
	}

	/// <summary>
	/// Finds where the scans that start at a position reach the close brace of their construct,
	/// one answer for each part of a construct the scan can start in.
	/// </summary>
	/// <param name="table">
	/// The table of the range, which already holds the answer of every position after <paramref name="index"/>.
	/// </param>
	/// <param name="index">The position the scans start at.</param>
	private CloseIndexEntry EntryAt(CloseIndexTable table, int index)
	{
		int endIndex = table.EndIndex;
		int inOptions = SnippetSyntaxProbe.IsOptionCharAt(snippet, index) ? table.At(index + 1).InOptions : (snippet[index] == '}' ? index : -1);

		if (SnippetSyntaxProbe.IsEscapeAt(snippet, index, endIndex))
		{
			CloseIndexEntry afterEscape = table.At(index + 2);
			return new(Plain: afterEscape.Plain, InRegex: afterEscape.InRegex, InFormat: afterEscape.InFormat, inOptions);
		}

		if (SnippetSyntaxProbe.IsBraceOpenAt(snippet, index, endIndex))
		{
			int continuation = FindContinuation(table, index);

			return continuation < 0
				? new(Plain: -1, InRegex: table.At(index + 1).InRegex, InFormat: -1, inOptions)
				: new(
					Plain: table.At(continuation).Plain,
					InRegex: table.At(index + 1).InRegex,
					InFormat: table.At(continuation).InFormat,
					inOptions
				);
		}

		CloseIndexEntry next = table.At(index + 1);

		return snippet[index] switch
		{
			'}' => new(Plain: index, InRegex: next.InRegex, InFormat: next.InFormat, inOptions),
			'/' => new(Plain: next.Plain, InRegex: next.InFormat, InFormat: next.InOptions, inOptions),
			_ => new(Plain: next.Plain, InRegex: next.InRegex, InFormat: next.InFormat, inOptions),
		};
	}

	/// <summary>Finds the <c>|</c> of the first unescaped <c>|}</c> terminator in a choice body.</summary>
	/// <param name="startIndex">The index of the first choice character.</param>
	/// <param name="endIndex">The exclusive end of the enclosing range.</param>
	/// <returns>The index of the terminating <c>|</c>, or <c>-1</c> when the choice is unterminated.</returns>
	/// <remarks>
	/// The expansion path rejects a choice whose first unescaped <c>|</c> is not followed by <c>}</c> as malformed,
	/// and this scan reports no terminator for it.
	/// </remarks>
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
	/// The close brace of the scan that starts at a position, by the part of a construct the scan starts in.
	/// </summary>
	/// <param name="Plain">The close brace of a body that is not a transform.</param>
	/// <param name="InRegex">The close brace of a transform whose scan starts in its regular expression.</param>
	/// <param name="InFormat">The close brace of a transform whose scan starts in its format.</param>
	/// <param name="InOptions">
	/// The close brace of a transform whose scan starts in its options, or <c>-1</c> when they hold another character.
	/// </param>
	private readonly record struct CloseIndexEntry(int Plain, int InRegex, int InFormat, int InOptions);

	/// <summary>
	/// The entry of the scan that starts at each position of a range, from the lowest position read so far to the end
	/// of the range.
	/// </summary>
	/// <param name="endIndex">The exclusive end of the range.</param>
	private sealed class CloseIndexTable(int endIndex)
	{
		// The answer of the position endIndex - k is at k, so reading further down the range appends. The end itself starts no construct.
		private readonly List<CloseIndexEntry> _entries = [new(Plain: -1, InRegex: -1, InFormat: -1, InOptions: -1)];

		internal int EndIndex => endIndex;

		internal int StartIndex => endIndex - _entries.Count + 1;

		/// <summary>
		/// The index of the last <c>}</c> character at or after <see cref="StartIndex"/>,
		/// or <c>-1</c> when there is none.
		/// </summary>
		internal int LastCloseBraceIndex { get; set; } = -1;

		internal CloseIndexEntry At(int index) => _entries[endIndex - index];

		internal void Add(CloseIndexEntry entry) => _entries.Add(entry);
	}
}
