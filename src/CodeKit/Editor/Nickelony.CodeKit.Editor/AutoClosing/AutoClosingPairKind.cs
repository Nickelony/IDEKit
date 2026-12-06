namespace Nickelony.CodeKit.Editor.AutoClosing;

/// <summary>
/// Classifies an auto-closing pair for the resolution rules that differ between bracket-like and quote-like pairs.
/// </summary>
/// <remarks>
/// Configured explicitly per pair, not inferred from the token shape, so a pair whose closing text merely
/// starts with its opening token is not misclassified. The token-run rule - a token typed directly after the same token
/// is left to normal text input so runs can be built - applies to quote-like pairs and to any pair whose opening token
/// and closing text coincide.
/// The set is closed because the resolution rules tell a bracket-like pair from a quote-like pair and know no third
/// shape.
/// </remarks>
public enum AutoClosingPairKind
{
	/// <summary>
	/// A bracket-like pair, whose opening token typed before an unmatched closing text later on the line is left
	/// to normal text input.
	/// </summary>
	/// <remarks>
	/// The unmatched closing text is checked as <see cref="AutoClosingPair.CheckUnmatchedClosingText"/> describes.
	/// The pair uses the bracket character set as its default auto-close-before gate.
	/// </remarks>
	Bracket = 0,

	/// <summary>A quote-like pair; typing its opening token over existing closing text can skip that text.</summary>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>Typing the opening token directly after itself is left to normal text input.</description>
	/// </item>
	/// <item>
	/// <description>
	/// <see cref="AutoClosingPair.SuppressAfterWordCharacter"/> can suppress the pair after a word character.
	/// </description>
	/// </item>
	/// <item>
	/// <description>The pair uses the quote character set as its default auto-close-before gate.</description>
	/// </item>
	/// </list>
	/// </remarks>
	Quote = 1,
}
