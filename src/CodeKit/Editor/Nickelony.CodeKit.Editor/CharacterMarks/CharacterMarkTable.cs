namespace Nickelony.CodeKit.Editor.CharacterMarks;

/// <summary>
/// The characters that <see cref="CharacterMarkOperations"/> can mark, with the kind, the label and the Unicode name
/// of each.
/// </summary>
internal static class CharacterMarkTable
{
	/// <summary>
	/// The marked characters, each with the label that the marks draw and the name that Unicode gives it.
	/// </summary>
	internal static readonly Entry[] Entries =
	[
		new(Character: '\u202A', Kind: CharacterMarkKind.BidirectionalControl, Label: "LRE", Name: "LEFT-TO-RIGHT EMBEDDING"),
		new(Character: '\u202B', Kind: CharacterMarkKind.BidirectionalControl, Label: "RLE", Name: "RIGHT-TO-LEFT EMBEDDING"),
		new(Character: '\u202C', Kind: CharacterMarkKind.BidirectionalControl, Label: "PDF", Name: "POP DIRECTIONAL FORMATTING"),
		new(Character: '\u202D', Kind: CharacterMarkKind.BidirectionalControl, Label: "LRO", Name: "LEFT-TO-RIGHT OVERRIDE"),
		new(Character: '\u202E', Kind: CharacterMarkKind.BidirectionalControl, Label: "RLO", Name: "RIGHT-TO-LEFT OVERRIDE"),
		new(Character: '\u2066', Kind: CharacterMarkKind.BidirectionalControl, Label: "LRI", Name: "LEFT-TO-RIGHT ISOLATE"),
		new(Character: '\u2067', Kind: CharacterMarkKind.BidirectionalControl, Label: "RLI", Name: "RIGHT-TO-LEFT ISOLATE"),
		new(Character: '\u2068', Kind: CharacterMarkKind.BidirectionalControl, Label: "FSI", Name: "FIRST STRONG ISOLATE"),
		new(Character: '\u2069', Kind: CharacterMarkKind.BidirectionalControl, Label: "PDI", Name: "POP DIRECTIONAL ISOLATE"),
		new(Character: '\u200B', Kind: CharacterMarkKind.Invisible, Label: "ZWSP", Name: "ZERO WIDTH SPACE"),
		new(Character: '\u200C', Kind: CharacterMarkKind.Invisible, Label: "ZWNJ", Name: "ZERO WIDTH NON-JOINER"),
		new(Character: '\u200D', Kind: CharacterMarkKind.Invisible, Label: "ZWJ", Name: "ZERO WIDTH JOINER"),
		new(Character: '\u2060', Kind: CharacterMarkKind.Invisible, Label: "WJ", Name: "WORD JOINER"),
		new(Character: '\uFEFF', Kind: CharacterMarkKind.Invisible, Label: "BOM", Name: "ZERO WIDTH NO-BREAK SPACE"),
		new(Character: '\u00A0', Kind: CharacterMarkKind.NoBreakSpace, Label: "NBSP", Name: "NO-BREAK SPACE"),
		new(Character: '\u202F', Kind: CharacterMarkKind.NoBreakSpace, Label: "NNBSP", Name: "NARROW NO-BREAK SPACE"),
	];

	/// <summary>Finds the entry of a character.</summary>
	/// <returns>The entry, or <see langword="null"/> when the character is not one that the operations mark.</returns>
	internal static Entry? Find(char character)
	{
		foreach (Entry entry in Entries)
		{
			if (entry.Character == character)
				return entry;
		}

		return null;
	}

	/// <summary>One marked character.</summary>
	/// <param name="Character">The character.</param>
	/// <param name="Kind">The kind that enables it.</param>
	/// <param name="Label">The short name that a mark draws in place of the character.</param>
	/// <param name="Name">The name that Unicode gives the character.</param>
	internal readonly record struct Entry(char Character, CharacterMarkKind Kind, string Label, string Name);
}
