using System.Buffers;
using Nickelony.CodeKit.Editor.Scanning;

namespace Nickelony.CodeKit.Editor.CharacterMarks;

/// <summary>
/// Finds the characters of a text that make source read differently from how it compiles, and looks the marks
/// up by offset.
/// </summary>
/// <remarks>
/// <para>
/// A scan returns only the kinds that its options enable, so a kind that a later release adds reaches no host
/// that did not turn it on.
/// </para>
/// <para>
/// A byte order mark at the start of the text is the signature of the file and is not marked; one anywhere else is.
/// </para>
/// <para>
/// The scan reads the comment syntax only when an option leaves out comments or strings, so a text without a marked
/// character costs one search.
/// </para>
/// </remarks>
public static class CharacterMarkOperations
{
	// One search per set of enabled kinds, indexed by a bit per kind; index 0 is the empty set, which finds nothing.
	private static readonly SearchValues<char>?[] s_searches = CreateSearches();

	/// <summary>Finds the marked characters of the text.</summary>
	/// <param name="text">The text to scan. May contain multiple lines.</param>
	/// <param name="options">The kinds to mark and the scopes to leave out.</param>
	/// <param name="syntax">
	/// The comment syntax that tells a comment and a string from code;
	/// a <see langword="default"/> syntax has neither, so nothing is left out.
	/// </param>
	/// <returns>The marks in text order.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	public static IReadOnlyList<CharacterMark> Scan(ReadOnlySpan<char> text, CharacterMarkOptions options, CommentSyntax syntax = default)
	{
		ArgumentNullException.ThrowIfNull(options);

		if (text.IsEmpty || s_searches[GetKindBits(options)] is not { } search)
			return [];

		bool leavesOutScopes = !options.MarkInComments || !options.MarkInStrings;
		CommentScanner scanner = leavesOutScopes ? new CommentScanner(text, syntax) : default;

		var marks = new List<CharacterMark>();
		int searched = 0;

		while (searched < text.Length)
		{
			int found = text[searched..].IndexOfAny(search);

			if (found < 0)
				break;

			int offset = searched + found;
			char character = text[offset];

			searched = offset + 1;

			// The signature of a file that starts with a byte order mark is no character of its text.
			if (character == '\uFEFF' && offset == 0)
				continue;

			if (leavesOutScopes && IsLeftOut(ref scanner, offset, options))
				continue;

			if (CharacterMarkTable.Find(character) is { } entry)
				marks.Add(new CharacterMark(offset, character, entry.Kind));
		}

		return marks;
	}

	/// <summary>Returns the index of the first mark at or after an offset.</summary>
	/// <param name="marks">The marks of a text, in text order.</param>
	/// <param name="offset">The zero-based offset to search from.</param>
	/// <returns>
	/// The index of the mark, or the number of marks when none lies at or after <paramref name="offset"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="marks"/> is <see langword="null"/>.</exception>
	public static int FindFirstAtOrAfter(IReadOnlyList<CharacterMark> marks, int offset)
	{
		ArgumentNullException.ThrowIfNull(marks);

		int low = 0;
		int high = marks.Count;

		while (low < high)
		{
			int middle = low + ((high - low) / 2);

			if (marks[middle].Offset < offset)
				low = middle + 1;
			else
				high = middle;
		}

		return low;
	}

	/// <summary>Finds the mark of the character at an offset.</summary>
	/// <param name="marks">The marks of a text, in text order.</param>
	/// <param name="offset">The zero-based offset of the character.</param>
	/// <returns>
	/// The mark, or <see langword="null"/> when the character at <paramref name="offset"/> carries none.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="marks"/> is <see langword="null"/>.</exception>
	public static CharacterMark? FindAt(IReadOnlyList<CharacterMark> marks, int offset)
	{
		int index = FindFirstAtOrAfter(marks, offset);
		return index < marks.Count && marks[index].Offset == offset ? marks[index] : null;
	}

	/// <summary>Tells whether the character at an offset sits in a scope that the options leave out.</summary>
	/// <remarks>
	/// The scanner advances to the move that consumed the character, and the offsets of one scan only grow,
	/// so it never walks back.
	/// </remarks>
	private static bool IsLeftOut(ref CommentScanner scanner, int offset, CharacterMarkOptions options)
	{
		while (scanner.CurrentIndex < offset)
		{
			if (!scanner.MoveNext())
				break;
		}

		return (scanner.IsInComment && !options.MarkInComments) || (scanner.IsInString && !options.MarkInStrings);
	}

	private static int GetKindBits(CharacterMarkOptions options)
	{
		int bits = 0;

		if (options.MarkBidirectionalControls)
			bits |= 1 << (int)CharacterMarkKind.BidirectionalControl;

		if (options.MarkInvisibleCharacters)
			bits |= 1 << (int)CharacterMarkKind.Invisible;

		if (options.MarkNoBreakSpaces)
			bits |= 1 << (int)CharacterMarkKind.NoBreakSpace;

		return bits;
	}

	private static SearchValues<char>?[] CreateSearches()
	{
		int kindCount = Enum.GetValues<CharacterMarkKind>().Length;
		var searches = new SearchValues<char>?[1 << kindCount];

		for (int bits = 1; bits < searches.Length; bits++)
		{
			char[] characters = [.. CharacterMarkTable.Entries.Where(entry => (bits & (1 << (int)entry.Kind)) != 0).Select(entry => entry.Character)];
			searches[bits] = SearchValues.Create(characters);
		}

		return searches;
	}
}
