using System.Globalization;

namespace Nickelony.CodeKit.Editor.CharacterMarks;

/// <summary>
/// One character that <see cref="CharacterMarkOperations"/> marked, with the kind of mark and the words that name
/// the character.
/// </summary>
/// <param name="Offset">The zero-based offset of the character.</param>
/// <param name="Character">The marked character, one UTF-16 code unit.</param>
/// <param name="Kind">The kind of mark, which a host enabled with an option.</param>
public readonly record struct CharacterMark(int Offset, char Character, CharacterMarkKind Kind)
{
	/// <summary>The code point in Unicode notation, such as <c>U+202E</c>.</summary>
	public string CodePoint => string.Create(CultureInfo.InvariantCulture, $"U+{(int)Character:X4}");

	/// <summary>
	/// The Unicode name of the character, or <see langword="null"/> for a character that the operations do not mark.
	/// </summary>
	public string? Name => CharacterMarkTable.Find(Character)?.Name;

	/// <summary>
	/// The short name that a mark draws in the character's place, such as <c>RLO</c>; the code point
	/// for an unmarked character.
	/// </summary>
	public string Label => CharacterMarkTable.Find(Character)?.Label ?? CodePoint;

	/// <summary>
	/// The code point and the name together, such as <c>U+202E RIGHT-TO-LEFT OVERRIDE</c>, which a hover shows.
	/// </summary>
	public string Description => Name is { } name ? $"{CodePoint} {name}" : CodePoint;
}
