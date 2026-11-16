namespace Nickelony.CodeKit.Editor.Brackets;

/// <summary>
/// One bracket character that <see cref="BracketOperations"/> found in code, with its nesting depth and its partner.
/// </summary>
/// <param name="Offset">The zero-based offset of the character.</param>
/// <param name="Character">The bracket character.</param>
/// <param name="IsOpening">
/// <see langword="true"/> for an opening bracket, <see langword="false"/> for a closing one.
/// </param>
/// <param name="Depth">
/// The number of brackets that enclose this one; a bracket and its partner have the same depth.
/// </param>
/// <param name="PartnerOffset">The offset of the matching bracket, or <c>-1</c> when the bracket has none.</param>
public readonly record struct BracketToken(int Offset, char Character, bool IsOpening, int Depth, int PartnerOffset)
{
	/// <summary>Whether the bracket has a matching bracket.</summary>
	public bool IsMatched => PartnerOffset >= 0;
}
